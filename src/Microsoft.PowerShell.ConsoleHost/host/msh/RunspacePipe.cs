// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Management.Automation;
using System.Management.Automation.Internal;
using System.Management.Automation.Runspaces;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.PowerShell
{
    internal sealed partial class ConsoleHost
    {
        internal RunspacePipeConnection RunspacePipeConnection { get; private set; }

        private void RunspacePipeLoop(string name)
        {
            string pipeName = Microsoft.PowerShell.RunspacePipeConnection.PipeNamePrefix + name;
            NamedPipeServerStream pipe;
            try
            {
                pipe = new NamedPipeServerStream(
                    pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new ConsoleHostStartupException(
                    StringUtil.Format(ConsoleHostStrings.CannotCreateRunspacePipe, pipeName), e);
            }

            using var pipeLifetime = pipe;

            bool wasServerSide = NativeCommandProcessor.IsServerSide;
            bool preservedStandardError = NativeCommandProcessor.PreserveStandardErrorStream;
            NativeCommandProcessor.IsServerSide = true;
            NativeCommandProcessor.PreserveStandardErrorStream = true;
            try
            {
                while (!ShouldEndSession)
                {
                    pipe.WaitForConnection();
                    try
                    {
                        using var connection = new RunspacePipeConnection(pipe);
                        string command = connection.ReadCommand();
                        TextWriter output = Console.Out;
                        TextWriter error = Console.Error;
                        RunspacePipeConnection = connection;
                        Console.SetOut(connection.Output);
                        Console.SetError(connection.Error);
                        try
                        {
                            int status = ExecutePipeCommand(command, connection);
                            connection.Output.Flush();
                            connection.Error.Flush();
                            connection.Complete(_setShouldExitCalled ? _exitCodeFromRunspace : status);
                        }
                        finally
                        {
                            Console.SetOut(output);
                            Console.SetError(error);
                            RunspacePipeConnection = null;
                        }
                    }
                    catch (Exception e) when (e is IOException or InvalidDataException)
                    {
                        // A disconnected or malformed client must not terminate the runspace.
                        s_tracer.TraceError("Runspace pipe client failed: {0}", e.Message);
                        Console.Error.WriteLine(e.Message);
                    }
                    finally
                    {
                        pipe.Disconnect();
                    }
                }
            }
            finally
            {
                NativeCommandProcessor.IsServerSide = wasServerSide;
                NativeCommandProcessor.PreserveStandardErrorStream = preservedStandardError;
            }
        }

        private int ExecutePipeCommand(string command, RunspacePipeConnection connection)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return 0;
            }

            var executor = new Executor(this, false, false);
            using Pipeline pipeline = executor.CreatePipeline(command, addToHistory: true);
            using var stopMonitoring = new CancellationTokenSource();
            Task monitor = connection.MonitorCancellationAsync(pipeline, stopMonitoring.Token);
            try
            {
                executor.ExecuteCommandHelper(pipeline, out Exception exception, Executor.ExecutionOptions.AddOutputter);
                if (exception is ParseException)
                {
                    ui.WriteErrorLine(exception.Message);
                }
                else if (exception != null && exception is not PipelineStoppedException)
                {
                    ReportException(exception, executor);
                }

                if (connection.Cancelled || pipeline.PipelineStateInfo.State == PipelineState.Stopped)
                {
                    return 130;
                }

                bool succeeded = RunspaceRef.Runspace.SessionStateProxy.GetVariable("?") is true;
                return exception != null || pipeline.HadErrors || connection.HadErrors || !succeeded ? 1 : 0;
            }
            finally
            {
                stopMonitoring.Cancel();
                monitor.GetAwaiter().GetResult();
            }
        }
    }

    /// <summary>
    /// One command per connection. Frames contain a type byte, a little-endian
    /// uint32 byte length, and a payload; text is UTF-8 and completion is an int32.
    /// </summary>
    internal sealed class RunspacePipeConnection : IDisposable
    {
        internal const string PipeNamePrefix = "ps7_";
        internal const int MaximumPayload = 16 * 1024 * 1024;
        private static readonly UTF8Encoding s_utf8 = new UTF8Encoding(false, true);
        private readonly Stream _pipe;
        private readonly object _writeLock = new object();
        private int _cancelled;
        private int _hadErrors;

        internal RunspacePipeConnection(Stream pipe)
        {
            _pipe = pipe;
            Output = TextWriter.Synchronized(new StreamWriter(new FrameOutputStream(this, (byte)'O'), new UTF8Encoding(false)) { AutoFlush = true });
            Error = TextWriter.Synchronized(new StreamWriter(new FrameOutputStream(this, (byte)'E'), new UTF8Encoding(false)) { AutoFlush = true });
        }

        internal TextWriter Output { get; }

        internal TextWriter Error { get; }

        internal bool Cancelled => Volatile.Read(ref _cancelled) != 0;

        internal bool HadErrors => Volatile.Read(ref _hadErrors) != 0;

        internal static bool IsValidName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 64 || name.Equals("anonymous", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            foreach (char c in name)
            {
                if (!char.IsAsciiLetterOrDigit(c) && c != '.' && c != '_' && c != '-')
                {
                    return false;
                }
            }

            if (!OperatingSystem.IsWindows())
            {
                int pathLimit = OperatingSystem.IsMacOS() ? 104 : 108;
                return Encoding.UTF8.GetByteCount(Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + PipeNamePrefix + name)) < pathLimit;
            }

            return true;
        }

        internal string ReadCommand()
        {
            (byte kind, byte[] payload) = ReadFrameAsync(CancellationToken.None).GetAwaiter().GetResult();
            if (kind != (byte)'C')
            {
                throw new InvalidDataException("Expected a runspace pipe command frame.");
            }

            try
            {
                return s_utf8.GetString(payload);
            }
            catch (DecoderFallbackException e)
            {
                throw new InvalidDataException("Runspace pipe commands must be UTF-8.", e);
            }
        }

        internal async Task MonitorCancellationAsync(Pipeline pipeline, CancellationToken cancellationToken)
        {
            try
            {
                while (true)
                {
                    (byte kind, byte[] payload) = await ReadFrameAsync(cancellationToken).ConfigureAwait(false);
                    if (kind != (byte)'K' || payload.Length != 0)
                    {
                        throw new InvalidDataException("Expected a runspace pipe cancellation frame.");
                    }

                    Interlocked.Exchange(ref _cancelled, 1);
                    pipeline.StopAsync();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The command completed; no further client frames are needed.
            }
            catch (Exception e) when (e is IOException or InvalidDataException)
            {
                Interlocked.Exchange(ref _cancelled, 1);
                pipeline.StopAsync();
                throw;
            }
        }

        internal void Complete(int status)
        {
            byte[] payload = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(payload, status);
            WriteFrame((byte)'X', payload);
        }

        private async Task<(byte Kind, byte[] Payload)> ReadFrameAsync(CancellationToken cancellationToken)
        {
            byte[] header = new byte[5];
            await _pipe.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(1));
            if (length > MaximumPayload)
            {
                throw new InvalidDataException("Runspace pipe frame exceeds the maximum size.");
            }

            byte[] payload = new byte[(int)length];
            await _pipe.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
            return (header[0], payload);
        }

        private void WriteFrame(byte kind, ReadOnlySpan<byte> payload)
        {
            lock (_writeLock)
            {
                Span<byte> header = stackalloc byte[5];
                header[0] = kind;
                BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(1), (uint)payload.Length);
                _pipe.Write(header);
                _pipe.Write(payload);
                _pipe.Flush();
            }
        }

        public void Dispose()
        {
            Output.Dispose();
            Error.Dispose();
        }

        private sealed class FrameOutputStream : Stream
        {
            private readonly RunspacePipeConnection _connection;
            private readonly byte _kind;

            internal FrameOutputStream(RunspacePipeConnection connection, byte kind)
            {
                _connection = connection;
                _kind = kind;
            }

            public override bool CanRead => false;

            public override bool CanSeek => false;

            public override bool CanWrite => true;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
            }

            public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                if (_kind == (byte)'E' && !buffer.IsEmpty)
                {
                    Interlocked.Exchange(ref _connection._hadErrors, 1);
                }

                while (!buffer.IsEmpty)
                {
                    int count = Math.Min(buffer.Length, 4096);
                    _connection.WriteFrame(_kind, buffer.Slice(0, count));
                    buffer = buffer.Slice(count);
                }
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();
        }
    }
}
