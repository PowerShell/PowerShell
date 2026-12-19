// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

// Searching one large UTF-8 file on several threads with exactly the results of reading it in one pass.
//
// The file is cut into chunks that each start just after a '\n' byte. In UTF-8 that byte is never part of
// another character, so decoding each chunk alone gives the same characters as decoding the whole file, and no
// line, and no "\r\n" pair, is split between chunks. Each chunk counts its own lines; line numbers are made
// global afterwards by adding the line counts of the chunks before it. The last chunk reads to the end of the file
// as it is when that chunk reaches it, as a one-pass read would.
using System;
using System.IO;
using System.Management.Automation.Internal;
using System.Text;
using System.Threading;

using Microsoft.Win32.SafeHandles;

namespace Microsoft.PowerShell.Commands
{
    internal static class ChunkedFile
    {
        // A chunk that runs to the end of the file.
        internal const long ToEnd = long.MaxValue;

        // How far past a chunk's nominal end a line end is looked for.
        internal const long MaxProbeLength = 4L << 20;

        // Files below this are read in one pass; chunks are about this size. Tests lower both through InternalTestHooks.
        internal static long MinLength => InternalTestHooks.SelectStringSplitMinLength > 0 ? InternalTestHooks.SelectStringSplitMinLength : 64L << 20;

        internal static int ChunkLength => InternalTestHooks.SelectStringChunkLength > 0 ? InternalTestHooks.SelectStringChunkLength : 16 << 20;

        // Count scheduled searches so the tests can distinguish this path from a single pass.
        internal static int ChunksStarted => Volatile.Read(ref InternalTestHooks.SelectStringChunksStarted);

        internal static void CountChunk() => Interlocked.Increment(ref InternalTestHooks.SelectStringChunksStarted);

        /// <summary>
        /// The start of the chunk after the one starting at <paramref name="start"/>: just after the first '\n' at or
        /// past start plus the chunk length. <see cref="ToEnd"/> when the chunk at <paramref name="start"/> is the
        /// last: no '\n' before the end of the file, or within <see cref="MaxProbeLength"/> bytes of where the look
        /// starts (a file with CR-only line ends or very long lines would otherwise be read to the end before its first
        /// chunk is searched; it is then searched as one chunk). Looks 4 KB at a time, doubling up to 1 MB, and checks
        /// for cancellation before each look.
        /// </summary>
        internal static long NextStart(SafeFileHandle handle, long start, CancellationToken token)
        {
            long length = RandomAccess.GetLength(handle);
            long pos = start + ChunkLength;
            long stop = Math.Min(length, pos + MaxProbeLength);
            int probeLength = 4 * 1024;
            byte[] probe = System.Buffers.ArrayPool<byte>.Shared.Rent(1 << 20);
            try
            {
                while (pos < stop)
                {
                    token.ThrowIfCancellationRequested();
                    int n = RandomAccess.Read(handle, probe.AsSpan(0, (int)Math.Min(probeLength, stop - pos)), pos);
                    if (n == 0)
                    {
                        break;
                    }

                    int i = Array.IndexOf(probe, (byte)'\n', 0, n);
                    if (i >= 0)
                    {
                        long next = pos + i + 1;
                        return next < length ? next : ToEnd;
                    }

                    pos += n;
                    probeLength = Math.Min(probeLength * 2, 1 << 20);
                }

                return ToEnd;
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(probe);
            }
        }

        /// <summary>
        /// Whether this file may be split: the text encoding is UTF-8, replaces each invalid byte with U+FFFD, and the file does not start with a UTF-16 or UTF-32 byte-order mark (which would
        /// make StreamReader decode it as that encoding instead).
        /// </summary>
        internal static bool CanSplit(FileStream stream, Encoding encoding, out bool skipBom)
        {
            skipBom = false;

            // Only the standard replacement character: with a byte-order mark StreamReader decodes with Encoding.UTF8,
            // so a custom replacement would give different text in one pass than in chunks.
            // Only the runtime's own UTF-8 classes (UTF8Encoding and the sealed one behind Encoding.UTF8 and
            // Encoding.Default): another class derived from UTF8Encoding may define its own byte-order mark, which
            // StreamReader would recognise and the chunks would not.
            if (stream.Length < MinLength || encoding == null
                || (encoding.GetType() != typeof(UTF8Encoding) && encoding.GetType() != Encoding.UTF8.GetType())
                || encoding.DecoderFallback is not DecoderReplacementFallback { DefaultString: "�" })
            {
                return false;
            }

            Span<byte> head = stackalloc byte[4];
            int n = ReadFully(stream.SafeFileHandle, head, 0);
            if (n >= 2 && ((head[0] == 0xFF && head[1] == 0xFE) || (head[0] == 0xFE && head[1] == 0xFF)))
            {
                return false;
            }

            if (n >= 4 && head[0] == 0 && head[1] == 0 && head[2] == 0xFE && head[3] == 0xFF)
            {
                return false;
            }

            skipBom = n >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
            return true;
        }

        /// <summary>Reads until the span is full or the file ends; returns the bytes read.</summary>
        private static int ReadFully(SafeFileHandle handle, Span<byte> buffer, long offset)
        {
            int got = 0;
            while (got < buffer.Length)
            {
                int n = RandomAccess.Read(handle, buffer.Slice(got), offset + got);
                if (n == 0)
                {
                    break;
                }

                got += n;
            }

            return got;
        }
    }
}
