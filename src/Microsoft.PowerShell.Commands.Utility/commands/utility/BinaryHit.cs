// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Microsoft.PowerShell.Commands
{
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
        /// Gets the start and length of each regex group relative to the match.
        /// A start of -1 indicates a group that did not participate.
        /// </summary>
        public int[] Groups { get; }

        public long Offset { get; }

        public int Length { get; }

        public string Encoding { get; }

        public int Pattern { get; }
    }
}
