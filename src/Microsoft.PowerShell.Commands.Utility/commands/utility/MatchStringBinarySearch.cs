// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

// -SkipBinary and -IncludeBinary inspect up to 8 KiB at the beginning of a seekable file.
// Explicit UTF-16 and UTF-32 encodings and their byte-order marks take precedence over zero bytes.
// Literal search checks UTF-8 and UTF-16LE at every byte offset. Regex search uses a one-to-one
// byte mapping and both alignments of UTF-16LE.
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Microsoft.PowerShell.Commands
{
    internal static class BinaryFiles
    {
        internal const int SniffLength = 8192;

        internal static bool IsBinary(SafeFileHandle handle, Encoding encoding)
        {
            int codePage = encoding?.CodePage ?? 0;
            if (codePage == 1200 || codePage == 1201 || codePage == 12000 || codePage == 12001)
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
            if (head.Length >= 2 && ((head[0] == 0xFF && head[1] == 0xFE) || (head[0] == 0xFE && head[1] == 0xFF)))
            {
                return false;
            }

            if (head.Length >= 4 && head[0] == 0 && head[1] == 0 && head[2] == 0xFE && head[3] == 0xFF)
            {
                return false;
            }

            return head.IndexOf((byte)0) >= 0;
        }
    }

    /// <summary>One hit in a binary file.</summary>
    internal readonly struct BinaryHit
    {
        public BinaryHit(long offset, int length, string encoding, int pattern, int[] groups = null)
        {
            Offset = offset;
            Length = length;
            Encoding = encoding;
            Pattern = pattern;
            Groups = groups;
        }

        /// <summary>
        /// For a regex hit, each group's start relative to the match and its length, in characters, as the search
        /// found them (start -1 for a group that did not take part). Lets the hit's Matches be checked against the
        /// search without holding the decoded text.
        /// </summary>
        public int[] Groups { get; }

        public long Offset { get; }

        public int Length { get; }

        public string Encoding { get; }

        public int Pattern { get; }
    }

    internal sealed class BinarySearcher
    {
        private const int Piece = 1 << 20;

        private readonly string[] _patterns;
        private readonly Regex[] _regexes;
        private readonly bool _caseSensitive;
        private readonly byte[][] _utf8;
        private readonly byte[][] _utf16;
        private readonly int _overlap;

        public BinarySearcher(string[] patterns, Regex[] regexes, bool caseSensitive)
        {
            _patterns = patterns;
            _regexes = regexes;
            _caseSensitive = caseSensitive;
            _utf8 = Array.ConvertAll(patterns, p => System.Text.Encoding.UTF8.GetBytes(p));
            _utf16 = Array.ConvertAll(patterns, p => System.Text.Encoding.Unicode.GetBytes(p));

            // A regex hit has no fixed length; hits are found in pieces overlapping by 4 KB, and only hits that start
            // in a piece's own part are kept, so a regex hit longer than that across a boundary can be missed.
            int longest = 0;
            for (int i = 0; i < patterns.Length; i++)
            {
                longest = Math.Max(longest, Math.Max(_utf8[i].Length, _utf16[i].Length));
            }

            _overlap = regexes != null ? 4096 : Math.Max(longest - 1, 0);
        }

        /// <summary>
        /// Hits in file order (by offset; for one offset UTF-8 before UTF-16). Stops after the first hit when
        /// <paramref name="firstOnly"/>.
        /// </summary>
        public IEnumerable<BinaryHit> Search(SafeFileHandle handle, long length, bool firstOnly, CancellationToken token)
        {
            var hits = new List<BinaryHit>();
            byte[] buffer = ArrayPool<byte>.Shared.Rent(Piece + _overlap);
            try
            {
                for (long offset = 0; offset < length; offset += Piece)
                {
                    token.ThrowIfCancellationRequested();
                    int want = (int)Math.Min(Piece + _overlap, length - offset);
                    int got = 0;
                    while (got < want)
                    {
                        int n = RandomAccess.Read(handle, buffer.AsSpan(got, want - got), offset + got);
                        if (n == 0)
                        {
                            break;
                        }

                        got += n;
                    }

                    int own = (int)Math.Min(Piece, length - offset);
                    hits.Clear();
                    var span = new ReadOnlySpan<byte>(buffer, 0, got);
                    if (_regexes == null)
                    {
                        for (int p = 0; p < _patterns.Length; p++)
                        {
                            FindBytes(span, _utf8[p], own, offset, "UTF-8", p, hits);
                            FindBytes(span, _utf16[p], own, offset, "UTF-16", p, hits);
                        }
                    }
                    else
                    {
                        FindRegex(buffer, got, own, offset, hits);
                    }

                    if (hits.Count > 1)
                    {
                        hits.Sort(HitOrder.Instance);
                    }

                    foreach (BinaryHit hit in hits)
                    {
                        yield return hit;
                        if (firstOnly)
                        {
                            yield break;
                        }
                    }

                    if (got < want)
                    {
                        break;
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private void FindBytes(ReadOnlySpan<byte> span, byte[] needle, int own, long baseOffset, string encoding, int pattern, List<BinaryHit> hits)
        {
            if (needle.Length == 0)
            {
                return;
            }

            int pos = 0;
            while (pos < own)
            {
                int i = _caseSensitive
                    ? span.Slice(pos).IndexOf(needle)
                    : IndexOfAsciiIgnoreCase(span.Slice(pos), needle, encoding == "UTF-16");
                if (i < 0 || pos + i >= own)
                {
                    return;
                }

                hits.Add(new BinaryHit(baseOffset + pos + i, needle.Length, encoding, pattern));
                pos += i + 1;
            }
        }

        // Letters A to Z match either case; every other byte must be equal.
        private static int IndexOfAsciiIgnoreCase(ReadOnlySpan<byte> span, byte[] needle, bool utf16)
        {
            byte first = needle[0];
            byte lower = (byte)(first | 0x20);
            bool letter = lower >= (byte)'a' && lower <= (byte)'z';
            int start = 0;
            while (true)
            {
                var rest = span.Slice(start);
                int i = letter ? rest.IndexOfAny(lower, (byte)(lower & ~0x20)) : rest.IndexOf(first);
                if (i < 0 || start + i + needle.Length > span.Length)
                {
                    return -1;
                }

                int at = start + i;
                if (EqualsAsciiIgnoreCase(span.Slice(at, needle.Length), needle, utf16))
                {
                    return at;
                }

                start = at + 1;
            }
        }

        private static bool EqualsAsciiIgnoreCase(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, bool utf16)
        {
            for (int i = 0; i < a.Length; i++)
            {
                byte x = a[i];
                byte y = b[i];
                if (x == y)
                {
                    continue;
                }

                // Fold only an ASCII character, never half of a non-ASCII UTF-16 code unit.
                if (utf16 && ((i & 1) != 0 || a[i + 1] != 0 || b[i + 1] != 0))
                {
                    return false;
                }

                byte lx = (byte)(x | 0x20);
                if (lx != (byte)(y | 0x20) || lx < (byte)'a' || lx > (byte)'z')
                {
                    return false;
                }
            }

            return true;
        }

        private void FindRegex(byte[] buffer, int got, int own, long baseOffset, List<BinaryHit> hits)
        {
            // UTF-8 and other single-byte text: one character per byte.
            string latin1 = System.Text.Encoding.Latin1.GetString(buffer, 0, got);
            AddRegexHits(latin1, 1, 0, own, baseOffset, "UTF-8", hits);

            // UTF-16LE text, starting at even and at odd byte offsets.
            for (int shift = 0; shift < 2; shift++)
            {
                int usable = (got - shift) & ~1;
                if (usable <= 0)
                {
                    continue;
                }

                string utf16 = System.Text.Encoding.Unicode.GetString(buffer, shift, usable);
                AddRegexHits(utf16, 2, shift, own, baseOffset, "UTF-16", hits);
            }
        }

        private void AddRegexHits(string text, int bytesPerChar, int shift, int own, long baseOffset, string encoding, List<BinaryHit> hits)
        {
            for (int p = 0; p < _regexes.Length; p++)
            {
                for (Match m = _regexes[p].Match(text); m.Success; m = m.NextMatch())
                {
                    if (m.Length == 0)
                    {
                        continue;
                    }

                    long at = shift + ((long)m.Index * bytesPerChar);
                    if (at >= own)
                    {
                        break;
                    }

                    hits.Add(new BinaryHit(baseOffset + at, m.Length * bytesPerChar, encoding, p, GroupSpans(m)));
                }
            }
        }

        /// <summary>Each group's start relative to the match and its length; start -1 if the group did not match.</summary>
        internal static int[] GroupSpans(Match m)
        {
            var spans = new int[m.Groups.Count * 2];
            for (int g = 0; g < m.Groups.Count; g++)
            {
                Group group = m.Groups[g];
                spans[2 * g] = group.Success ? group.Index - m.Index : -1;
                spans[(2 * g) + 1] = group.Success ? group.Length : 0;
            }

            return spans;
        }

        private sealed class HitOrder : IComparer<BinaryHit>
        {
            public static readonly HitOrder Instance = new();

            public int Compare(BinaryHit a, BinaryHit b)
            {
                int c = a.Offset.CompareTo(b.Offset);
                // At one offset "UTF-8" before "UTF-16" (ordinal order would put UTF-16 first).
                return c != 0 ? c : string.CompareOrdinal(b.Encoding, a.Encoding);
            }
        }
    }
}
