// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.Win32.SafeHandles;

namespace Microsoft.PowerShell.Commands
{
    /// <summary>
    /// A hit in a binary file (-IncludeBinary). It is a MatchInfo, so it prints and pipes like one:
    /// LineNumber is 0, Line is the readable text around the hit (other bytes shown as '.'),
    /// and ByteOffset and Encoding say where the hit is and how the text was stored.
    /// </summary>
    public sealed class BinaryMatchInfo : MatchInfo
    {
        private const int Around = 40;

        private BinaryMatchInfo()
        {
        }

        private BinaryMatchInfo(IReadOnlyList<int> indexes, IReadOnlyList<int> lengths)
            : base(indexes, lengths)
        {
        }

        /// <summary>Gets the byte offset of the hit in the file.</summary>
        public long ByteOffset { get; private set; }

        /// <summary>Gets how the matched text was stored: UTF-8 or UTF-16.</summary>
        public string Encoding { get; private set; }

        internal static BinaryMatchInfo Create(SafeFileHandle handle, long length, BinaryHit hit, string path, string pattern, Regex regex, bool ignoreCase, bool emphasize)
        {
            string raw = ReadSnippet(handle, length, hit, regex, out int matchIndex, out int matchLength);

            var info = emphasize
                ? new BinaryMatchInfo(new[] { matchIndex }, new[] { matchLength })
                : new BinaryMatchInfo();
            info.Path = path;
            info.LineNumber = 0;
            info.Line = string.Create(raw.Length, raw, static (line, value) =>
            {
                for (int i = 0; i < value.Length; i++)
                {
                    line[i] = char.IsControl(value[i]) ? '.' : value[i];
                }
            });
            info.Pattern = pattern;
            info.IgnoreCase = ignoreCase;
            info.ByteOffset = hit.Offset;
            info.Encoding = hit.Encoding;

            if (regex != null && matchLength > 0)
            {
                info.SetVerifiedMatch(regex, raw, matchIndex, matchLength, hit.Groups);
            }

            return info;
        }

        private static string ReadSnippet(SafeFileHandle handle, long length, BinaryHit hit, Regex regex, out int matchIndex, out int matchLength)
        {
            int unit = hit.Encoding == "UTF-16" ? 2 : 1;
            long start = Math.Max(0, hit.Offset - (Around * unit));
            if (unit == 2 && ((hit.Offset - start) & 1) != 0)
            {
                start++;
            }

            long end = Math.Min(length, hit.Offset + hit.Length + (Around * unit));
            var bytes = new byte[end - start];
            int got = 0;
            while (got < bytes.Length)
            {
                int n = RandomAccess.Read(handle, bytes.AsSpan(got), start + got);
                if (n == 0)
                {
                    break;
                }

                got += n;
            }

            // Preserve byte offsets while mapping the highlight into the decoded snippet.
            // A regex uses one character per byte for the narrow pass, just as in BinarySearcher.
            int used = got - (got % unit);
            int startInBytes = (int)Math.Min(hit.Offset - start, used);
            int bytesMatched = Math.Min(hit.Length, used - startInBytes);
            Encoding decoder = unit == 2 ? System.Text.Encoding.Unicode
                : regex == null ? System.Text.Encoding.UTF8 : System.Text.Encoding.Latin1;
            matchIndex = decoder.GetCharCount(bytes, 0, startInBytes);
            matchLength = decoder.GetCharCount(bytes, startInBytes, bytesMatched);
            return decoder.GetString(bytes, 0, used);
        }

        // Keep the snippet's regex match only when it reproduces the original hit and captures.
        // A lookaround may need more text than the snippet contains.
        private void SetVerifiedMatch(Regex regex, string raw, int matchIndex, int matchLength, int[] groups)
        {
            Match match;
            try
            {
                match = regex.Match(raw, matchIndex);
            }
            catch (RegexMatchTimeoutException)
            {
                return;
            }

            if (match.Success && match.Index == matchIndex && match.Length == matchLength
                && (groups == null || groups.AsSpan().SequenceEqual(BinarySearcher.GroupSpans(match))))
            {
                Matches = new[] { match };
            }
        }
    }
}
