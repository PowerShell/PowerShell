// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.IO;
using System.Text;
using System.Threading;

using Microsoft.Win32.SafeHandles;

namespace Microsoft.PowerShell.Commands
{
    /// <summary>
    /// Reads one byte range of a file as text, as StreamReader would decode those bytes in the middle of the file:
    /// 1 MB reads into a reused buffer, decoded with the encoding's own decoder. The range may run to the end of the
    /// file (<see cref="ChunkedFile.ToEnd"/>).
    /// </summary>
    internal sealed class ChunkTextReader : TextReader
    {
        private const int ReadLength = 1 << 20;

        private readonly SafeFileHandle _handle;
        private readonly long _end;
        private readonly Decoder _decoder;
        private readonly CancellationToken _token;
        private byte[] _bytes;
        private char[] _chars;
        private long _position;
        private bool _flushed;

        // Decoded characters not yet handed out (the caller may ask for fewer than one read decodes to).
        private int _charStart;
        private int _charEnd;

        /// <param name="handle">The file.</param>
        /// <param name="start">The first byte to read (after any byte-order mark).</param>
        /// <param name="end">The byte after the last to read, or <see cref="ChunkedFile.ToEnd"/>.</param>
        /// <param name="encoding">An encoding that decodes each invalid byte to at most one character.</param>
        /// <param name="token">Checked before each read.</param>
        public ChunkTextReader(SafeFileHandle handle, long start, long end, Encoding encoding, CancellationToken token)
        {
            _handle = handle;
            _position = start;
            _end = end;
            _token = token;
            _decoder = encoding.GetDecoder();
            _bytes = System.Buffers.ArrayPool<byte>.Shared.Rent(ReadLength);
            _chars = System.Buffers.ArrayPool<char>.Shared.Rent(ReadLength);
        }

        public override int Read(char[] buffer, int index, int count)
        {
            while (_charStart == _charEnd)
            {
                if (!Decode())
                {
                    return 0;
                }
            }

            int n = Math.Min(count, _charEnd - _charStart);
            Array.Copy(_chars, _charStart, buffer, index, n);
            _charStart += n;
            return n;
        }

        public override int Read() => throw new NotSupportedException();

        public override int Peek() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                byte[] bytes = Interlocked.Exchange(ref _bytes, null);
                if (bytes != null)
                {
                    System.Buffers.ArrayPool<byte>.Shared.Return(bytes);
                }

                char[] chars = Interlocked.Exchange(ref _chars, null);
                if (chars != null)
                {
                    System.Buffers.ArrayPool<char>.Shared.Return(chars);
                }
            }

            base.Dispose(disposing);
        }

        // Reads and decodes the next piece into _chars. False at the end of the range, once the decoder is flushed.
        private bool Decode()
        {
            _token.ThrowIfCancellationRequested();
            _charStart = 0;
            _charEnd = 0;
            if (_position >= _end)
            {
                if (_flushed)
                {
                    return false;
                }

                _flushed = true;
                _charEnd = _decoder.GetChars(Array.Empty<byte>(), 0, 0, _chars, 0, flush: true);
                return true;
            }

            // A few bytes held over by the decoder can add characters; reading 16 fewer bytes keeps room for them.
            int want = (int)Math.Min(ReadLength - 16, _end - _position);
            int got = RandomAccess.Read(_handle, _bytes.AsSpan(0, want), _position);
            if (got == 0)
            {
                // The end of the file.
                _position = _end;
                return true;
            }

            _position += got;
            _charEnd = _decoder.GetChars(_bytes, 0, got, _chars, 0, flush: false);
            return true;
        }
    }
}
