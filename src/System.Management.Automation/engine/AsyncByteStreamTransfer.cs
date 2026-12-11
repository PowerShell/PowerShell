// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

#nullable enable

using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace System.Management.Automation;

/// <summary>
/// Represents the transfer of bytes from one <see cref="Stream" /> to another
/// asynchronously.
/// </summary>
internal sealed class AsyncByteStreamTransfer : IDisposable
{
    private const int DefaultBufferSize = 16 * 1024;

    private readonly BytePipe _bytePipe;

    private readonly BytePipe _destinationPipe;

    private readonly CancellationTokenSource _cts = new();

    private Task? _readToBufferTask;

    public AsyncByteStreamTransfer(
        BytePipe bytePipe,
        BytePipe destinationPipe)
    {
        _bytePipe = bytePipe;
        _destinationPipe = destinationPipe;
    }

    public Task EOF => _readToBufferTask ?? Task.CompletedTask;

    public void BeginReadChunks()
    {
        _readToBufferTask = Task.Run(ReadBufferAsync);
    }

    public void Dispose() => _cts.Cancel();

    private async Task ReadBufferAsync()
    {
        Stream stream;
        Stream? destinationStream = null;
        byte[]? buffer = null;
        try
        {
            stream = await _bytePipe.GetStream(_cts.Token);
            destinationStream = await _destinationPipe.GetStream(_cts.Token);
            buffer = ArrayPool<byte>.Shared.Rent(DefaultBufferSize);

            bool destinationClosed = false;
            while (true)
            {
                int bytesRead = await stream.ReadAsync(buffer.AsMemory(0, DefaultBufferSize), _cts.Token);
                if (bytesRead is 0)
                {
                    break;
                }

                if (destinationClosed)
                {
                    continue;
                }

                try
                {
                    // Keep writes synchronous so an early-exiting native consumer reports a broken pipe.
                    destinationStream.Write(buffer.AsSpan(0, bytesRead));
                }
                catch (IOException)
                {
                    // Drain remaining output so the producer can exit without blocking on its stdout pipe.
                    destinationClosed = true;
                }
            }
        }
        catch (IOException)
        {
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (buffer is not null)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            destinationStream?.Close();
        }
    }
}
