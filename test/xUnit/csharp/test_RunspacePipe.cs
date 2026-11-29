// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.IO;
using System.Text;
using Microsoft.PowerShell;
using Xunit;

namespace PSTests.Parallel
{
    public static class RunspacePipeTests
    {
        [Fact]
        public static void ReadsUnicodeCommandInFragmentedFrames()
        {
            using var stream = new FragmentedStream();
            byte[] command = Encoding.UTF8.GetBytes("$value = '\u4f60\u597d';\n$value");
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write((byte)'C');
                writer.Write(command.Length);
                writer.Write(command);
            }

            stream.Position = 0;
            using var connection = new RunspacePipeConnection(stream);
            Assert.Equal("$value = '\u4f60\u597d';\n$value", connection.ReadCommand());
        }

        [Theory]
        [InlineData(new byte[] { (byte)'C', 1, 0, 0, 1 })]
        [InlineData(new byte[] { (byte)'C', 1, 0, 0, 0, 255 })]
        [InlineData(new byte[] { (byte)'K', 0, 0, 0, 0 })]
        public static void RejectsMalformedCommands(byte[] frame)
        {
            using var stream = new MemoryStream(frame);
            using var connection = new RunspacePipeConnection(stream);
            Assert.Throws<InvalidDataException>(() => connection.ReadCommand());
        }

        [Fact]
        public static void RejectsTruncatedCommands()
        {
            using var stream = new MemoryStream(new byte[] { (byte)'C', 1, 0, 0, 0 });
            using var connection = new RunspacePipeConnection(stream);
            Assert.Throws<EndOfStreamException>(() => connection.ReadCommand());
        }

        [Fact]
        public static void FramesOutputErrorsAndCompletionSeparately()
        {
            using var stream = new MemoryStream();
            using var connection = new RunspacePipeConnection(stream);
            connection.Output.Write("output");
            connection.Error.Write("error");
            connection.Complete(130);
            stream.Position = 0;
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            Assert.Equal((byte)'O', reader.ReadByte());
            Assert.Equal("output", Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32())));
            Assert.Equal((byte)'E', reader.ReadByte());
            Assert.Equal("error", Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32())));
            Assert.Equal((byte)'X', reader.ReadByte());
            Assert.Equal(4, reader.ReadInt32());
            Assert.Equal(130, reader.ReadInt32());
            Assert.Equal(stream.Length, stream.Position);
            Assert.True(connection.HadErrors);
        }

        private sealed class FragmentedStream : MemoryStream
        {
            public override System.Threading.Tasks.ValueTask<int> ReadAsync(
                Memory<byte> buffer, System.Threading.CancellationToken cancellationToken = default)
                => base.ReadAsync(buffer.Slice(0, Math.Min(buffer.Length, 1)), cancellationToken);
        }
    }
}
