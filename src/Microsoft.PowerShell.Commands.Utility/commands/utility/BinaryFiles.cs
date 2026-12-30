// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

// -SkipBinary and -IncludeBinary inspect up to 8 KiB at the beginning of a seekable file.
// Explicit UTF-16 and UTF-32 encodings and their byte-order marks take precedence over zero bytes.
using System;
using System.IO;
using System.Text;

using Microsoft.Win32.SafeHandles;

namespace Microsoft.PowerShell.Commands
{
    internal static class BinaryFiles
    {
        internal const int SniffLength = 8192;

        internal static bool IsBinary(SafeFileHandle handle, Encoding encoding)
        {
            if (encoding?.CodePage is 1200 or 1201 or 12000 or 12001)
            {
                return false;
            }

            Span<byte> head = stackalloc byte[SniffLength];
            int n = 0;
            while (n < head.Length)
            {
                int got = RandomAccess.Read(handle, head.Slice(n), n);
                if (got == 0)
                {
                    break;
                }

                n += got;
            }

            head = head.Slice(0, n);
            return !HasUnicodePreamble(head) && head.IndexOf((byte)0) >= 0;
        }

        private static bool HasUnicodePreamble(ReadOnlySpan<byte> head)
        {
            // The UTF-32LE preamble begins with the UTF-16LE preamble.
            return head is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] or [0, 0, 0xFE, 0xFF, ..];
        }
    }
}
