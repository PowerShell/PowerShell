// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

// Literal search checks UTF-8 and UTF-16LE at every byte offset. Regex search uses a one-to-one
// byte mapping and both alignments of UTF-16LE.
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

using Microsoft.Win32.SafeHandles;

namespace Microsoft.PowerShell.Commands
{
    internal sealed class BinarySearcher
    {
        private const int Piece = 1 << 20;

        // System.String.MaxLength. The narrow regex view needs one character per byte.
        private const int MaxRegexBytes = 0x3FFFFFDF;

        private readonly Regex[] _regexes;
        private readonly bool _caseSensitive;
        private readonly byte[][] _utf8;
        private readonly byte[][] _utf16;
        private readonly int _prefix;
        private readonly int _overlap;
        private readonly bool _wholeInput;

        public BinarySearcher(string[] patterns, Regex[] regexes, bool caseSensitive)
        {
            _regexes = regexes;
            _caseSensitive = caseSensitive;

            int longest = 0;
            foreach (string pattern in patterns)
            {
                if (regexes != null)
                {
                    int context = GetRegexContext(pattern);
                    if (context < 0)
                    {
                        // All patterns must share a view so the first hit and output order remain global.
                        _prefix = 0;
                        _wholeInput = true;
                        return;
                    }

                    _prefix = Math.Max(_prefix, context);
                }

                longest = Math.Max(longest, pattern.Length * 2);
            }

            if (regexes == null)
            {
                _utf8 = Array.ConvertAll(patterns, Encoding.UTF8.GetBytes);
                _utf16 = Array.ConvertAll(patterns, Encoding.Unicode.GetBytes);
                foreach (byte[] pattern in _utf8)
                {
                    longest = Math.Max(longest, pattern.Length);
                }
            }

            _overlap = Math.Max(longest - 1, _prefix);
        }

        /// <summary>
        /// Hits in byte order. Each pattern and encoding contributes only its next candidate.
        /// </summary>
        public IEnumerable<BinaryHit> Search(SafeFileHandle handle, long length, bool firstOnly, CancellationToken token)
        {
            if (_wholeInput && length > MaxRegexBytes)
            {
                throw new NotSupportedException(MatchStringStrings.BinaryRegexInputTooLong);
            }

            int piece = _wholeInput ? (int)length : Piece;
            int capacity = (int)Math.Min(length, (long)piece + _prefix + _overlap);

            bool useScratch = CanUseScratch(firstOnly);

            // Pool both buffers for common first-hit searches. When we also need whole-file strings,
            // retaining a large byte buffer slowed down match enumeration on Linux.
            bool pooled = capacity <= 4 * Piece && (useScratch || !NeedsWholeFile(length));
            byte[] buffer = pooled ? ArrayPool<byte>.Shared.Rent(capacity) : GC.AllocateUninitializedArray<byte>(capacity);
            char[] scratch = null;
            try
            {
                if (useScratch)
                {
                    scratch = pooled ? ArrayPool<char>.Shared.Rent(capacity) : GC.AllocateUninitializedArray<char>(capacity);
                }

                foreach (BinaryHit hit in SearchBlocks(handle, length, buffer, scratch, piece, firstOnly, token))
                {
                    yield return hit;
                }
            }
            finally
            {
                if (pooled)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                    if (scratch != null)
                    {
                        ArrayPool<char>.Shared.Return(scratch);
                    }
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

        internal bool NeedsWholeFile(long length) => _wholeInput && length > Piece;

        // Return a conservative byte bound on either side of a possible match start, or -1 for whole input.
        // Count even syntax as characters, sum alternatives, and include lookarounds in the bound. A repeat
        // of a group can repeat everything counted so far. Overestimates only cost extra context.
        private static int GetRegexContext(string pattern)
        {
            if (Ascii.IsValid(pattern) && Regex.Escape(pattern) == pattern)
            {
                return 0;
            }

            long bound = pattern.Length;
            for (int i = 0; i < pattern.Length; i++)
            {
                if (NeedsWholeInput(pattern.AsSpan(i)))
                {
                    return -1;
                }

                if (pattern[i] == '\\')
                {
                    // Escaped punctuation is literal. Counting the rest of an escape can only add context.
                    i++;
                }
                else if (pattern[i] == '{')
                {
                    bound = IncludeRepeat(pattern, i, bound);
                    if (bound < 0)
                    {
                        return -1;
                    }
                }

                // Keep each side within a block. Leave room for a surrogate pair and a final newline.
                if (bound > (Piece / 2) - 2)
                {
                    return -1;
                }
            }

            return ((int)bound + 2) * 2;
        }

        private static bool NeedsWholeInput(ReadOnlySpan<char> token)
        {
            // Reject unbounded repeats, backreferences (including \<name> and \'name'), \G, and
            // control escapes that consume another character. Only allow known group openers.
            // Options and comments can otherwise change the interpretation of later characters.
            return token[0] switch
            {
                '*' or '+' => true,
                '\\' => token.Length < 2 || token[1] is 'G' or 'k' or '<' or '\'' or 'c' or (>= '1' and <= '9'),
                '(' when token.Length >= 3 && token[1] == '?' => token[2] is not (':' or '=' or '!' or '<' or '>' or '\''),
                _ => false,
            };
        }

        private static long IncludeRepeat(string pattern, int index, long bound)
        {
            ReadOnlySpan<char> repeat = pattern.AsSpan(index + 1);
            if (repeat.IsEmpty || !char.IsAsciiDigit(repeat[0]))
            {
                return bound;
            }

            int end = repeat.IndexOf('}');
            if (end < 0)
            {
                return -1;
            }

            repeat = repeat.Slice(0, end);
            ReadOnlySpan<char> upper = repeat.Slice(repeat.IndexOf(',') + 1);
            if (!int.TryParse(upper, NumberStyles.None, CultureInfo.InvariantCulture, out int max))
            {
                return -1;
            }

            // Do not shrink the bound for a zero-count group. The prefix before it still matters.
            return index > 0 && pattern[index - 1] == ')' ? bound * Math.Max(1, max) : bound + max;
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

        private static int ReadBlock(SafeFileHandle handle, long offset, byte[] buffer, int want, CancellationToken token)
        {
            int got = 0;
            while (got < want)
            {
                token.ThrowIfCancellationRequested();
                int n = RandomAccess.Read(handle, buffer.AsSpan(got, Math.Min(2 * Piece, want - got)), offset + got);
                if (n == 0)
                {
                    break;
                }

                got += n;
            }

            return got;
        }

        private static void QueueRegex(Match match, int view, int p, int own, long offset, long[] resume, PriorityQueue<Match, BinaryHit> pending, CancellationToken token)
        {
            while (match.Success && match.Length == 0)
            {
                token.ThrowIfCancellationRequested();
                match = match.NextMatch();
            }

            int unit = view == 0 ? 1 : 2;
            int at = (view == 2 ? 1 : 0) + (match.Index * unit);
            if (!match.Success || at >= own)
            {
                return;
            }

            int length = match.Length * unit;
            if (resume != null)
            {
                // A match starting in this block owns its entire span. NextMatch never overlaps it.
                resume[(3 * p) + view] = offset + at + length;
            }

            pending.Enqueue(match, new BinaryHit(offset + at, length, view == 0 ? "UTF-8" : "UTF-16", p, GroupSpans(match)));
        }

        // A first hit without captures needs no Match object. Reuse decoding space across all views and blocks.
        private bool CanUseScratch(bool firstOnly) =>
            firstOnly && _regexes != null && Array.TrueForAll(_regexes, static r => r.GetGroupNumbers().Length == 1);

        private IEnumerable<BinaryHit> SearchBlocks(SafeFileHandle handle, long length, byte[] buffer, char[] scratch, int piece, bool firstOnly, CancellationToken token)
        {
            var pending = new PriorityQueue<Match, BinaryHit>(HitOrder.Instance);
            long[] resume = _regexes != null && length > piece ? new long[3 * _regexes.Length] : null;
            for (long block = 0; block < length; block += piece)
            {
                // Context is visible to the regex but only starts in this block may produce hits.
                // Both block and prefix are even, so the UTF-16 views retain their alignment.
                int prefix = (int)Math.Min(block, _prefix);
                long offset = block - prefix;
                int want = (int)Math.Min((long)prefix + piece + _overlap, length - offset);
                int got = ReadBlock(handle, offset, buffer, want, token);
                int own = Math.Min(piece + prefix, got);
                if (_regexes == null)
                {
                    StartLiterals(buffer.AsSpan(0, got), own, offset, pending, firstOnly);
                }
                else
                {
                    StartRegexes(buffer, scratch, got, prefix, own, offset, resume, pending, token);
                }

                while (pending.TryDequeue(out Match match, out BinaryHit hit))
                {
                    token.ThrowIfCancellationRequested();
                    yield return hit;
                    if (firstOnly)
                    {
                        yield break;
                    }

                    if (match == null)
                    {
                        // Literal hits may overlap. Resume one byte after the start.
                        int next = (int)(hit.Offset - offset) + 1;
                        FindBytes(buffer.AsSpan(0, got), next, own, offset, hit.Encoding, hit.Pattern, pending);
                    }
                    else
                    {
                        int view = hit.Encoding == "UTF-8" ? 0 : 1 + (int)(hit.Offset & 1);
                        QueueRegex(match.NextMatch(), view, hit.Pattern, own, offset, resume, pending, token);
                    }
                }

                if (got < want)
                {
                    break;
                }
            }
        }

        private void StartLiterals(ReadOnlySpan<byte> span, int own, long offset, PriorityQueue<Match, BinaryHit> pending, bool firstOnly)
        {
            for (int p = 0; p < _utf8.Length; p++)
            {
                FindBytes(span, 0, own, offset, "UTF-8", p, pending, firstOnly);
                FindBytes(span, 0, own, offset, "UTF-16", p, pending, firstOnly);
            }
        }

        private void FindBytes(ReadOnlySpan<byte> span, int start, int own, long offset, string encoding, int p, PriorityQueue<Match, BinaryHit> pending, bool firstOnly = false)
        {
            bool wide = encoding == "UTF-16";
            byte[] needle = wide ? _utf16[p] : _utf8[p];
            if (needle.Length == 0 || start >= own)
            {
                return;
            }

            // Later candidates cannot win. Keep enough bytes to finish a match starting at the same offset.
            if (firstOnly && pending.TryPeek(out _, out BinaryHit best))
            {
                span = span.Slice(0, (int)Math.Min(span.Length, best.Offset - offset + needle.Length));
            }

            int i = _caseSensitive
                ? span.Slice(start).IndexOf(needle)
                : IndexOfAsciiIgnoreCase(span.Slice(start), needle, wide);
            if (i >= 0 && start + i < own)
            {
                pending.Enqueue(null, new BinaryHit(offset + start + i, needle.Length, encoding, p));
            }
        }

        private void StartRegexes(byte[] buffer, char[] scratch, int got, int prefix, int own, long offset, long[] resume, PriorityQueue<Match, BinaryHit> pending, CancellationToken token)
        {
            for (int view = 0; view < 3; view++)
            {
                token.ThrowIfCancellationRequested();
                int shift = view == 2 ? 1 : 0;
                int unit = view == 0 ? 1 : 2;
                int count = (got - shift) / unit;
                int first = prefix / unit;
                if (count <= first)
                {
                    continue;
                }

                Encoding decoder = view == 0 ? Encoding.Latin1 : Encoding.Unicode;
                if (scratch != null)
                {
                    int decoded = decoder.GetChars(buffer.AsSpan(shift, count * unit), scratch);
                    QueueFirstMatches(scratch.AsSpan(0, decoded), unit, shift, first, own, offset, pending, token);
                    continue;
                }

                string text = decoder.GetString(buffer, shift, count * unit);
                for (int p = 0; p < _regexes.Length; p++)
                {
                    long from = resume?[(3 * p) + view] ?? 0;
                    int start = (int)Math.Max(first, (from - offset - shift) / unit);
                    if (start < text.Length)
                    {
                        QueueRegex(_regexes[p].Match(text, start), view, p, own, offset, resume, pending, token);
                    }
                }
            }
        }

        private void QueueFirstMatches(ReadOnlySpan<char> text, int unit, int shift, int first, int own, long offset, PriorityQueue<Match, BinaryHit> pending, CancellationToken token)
        {
            for (int p = 0; p < _regexes.Length; p++)
            {
                foreach (ValueMatch match in _regexes[p].EnumerateMatches(text, first))
                {
                    token.ThrowIfCancellationRequested();
                    if (match.Length == 0)
                    {
                        continue;
                    }

                    int at = shift + (match.Index * unit);
                    if (at < own)
                    {
                        pending.Enqueue(null, new BinaryHit(offset + at, match.Length * unit, unit == 1 ? "UTF-8" : "UTF-16", p));
                    }

                    break;
                }
            }
        }

        private sealed class HitOrder : IComparer<BinaryHit>
        {
            public static readonly HitOrder Instance = new();

            public int Compare(BinaryHit a, BinaryHit b)
            {
                int c = a.Offset.CompareTo(b.Offset);

                // At one offset "UTF-8" before "UTF-16" (ordinal order would put UTF-16 first).
                if (c == 0)
                {
                    c = string.CompareOrdinal(b.Encoding, a.Encoding);
                }

                return c != 0 ? c : a.Pattern.CompareTo(b.Pattern);
            }
        }
    }
}
