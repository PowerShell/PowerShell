// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Management.Automation;
using System.Management.Automation.Internal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Win32.SafeHandles;

namespace Microsoft.PowerShell.Commands
{
    /// <summary>
    /// Context information about a match.
    /// </summary>
    public sealed class MatchInfoContext : ICloneable
    {
        internal MatchInfoContext()
        {
        }

        /// <summary>
        /// Gets or sets the lines found before a match.
        /// </summary>
        public string[] PreContext { get; set; }

        /// <summary>
        /// Gets or sets the lines found after a match.
        /// </summary>
        public string[] PostContext { get; set; }

        /// <summary>
        /// Gets or sets the lines found before a match. Does not include
        /// overlapping context and thus can be used to
        /// display contiguous match regions.
        /// </summary>
        public string[] DisplayPreContext { get; set; }

        /// <summary>
        /// Gets or sets the lines found after a match. Does not include
        /// overlapping context and thus can be used to
        /// display contiguous match regions.
        /// </summary>
        public string[] DisplayPostContext { get; set; }

        /// <summary>
        /// Produce a deep copy of this object.
        /// </summary>
        /// <returns>A new object that is a copy of this instance.</returns>
        public object Clone()
        {
            return new MatchInfoContext()
            {
                PreContext = (string[])PreContext?.Clone(),
                PostContext = (string[])PostContext?.Clone(),
                DisplayPreContext = (string[])DisplayPreContext?.Clone(),
                DisplayPostContext = (string[])DisplayPostContext?.Clone()
            };
        }
    }

    /// <summary>
    /// The object returned by select-string representing the result of a match.
    /// </summary>
    public class MatchInfo
    {
        private static readonly string s_inputStream = "InputStream";

        /// <summary>
        /// Gets or sets a value indicating whether the match was done ignoring case.
        /// </summary>
        /// <value>True if case was ignored.</value>
        public bool IgnoreCase { get; set; }

        /// <summary>
        /// Gets or sets the number of the matching line.
        /// </summary>
        /// <value>The number of the matching line.</value>
        public ulong LineNumber { get; set; }

        /// <summary>
        /// Gets or sets the text of the matching line.
        /// </summary>
        /// <value>The text of the matching line.</value>
        public string Line { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating whether the matched portion of the string is highlighted.
        /// </summary>
        /// <value>Whether the matched portion of the string is highlighted with the negative VT sequence.</value>
        private readonly bool _emphasize;

        /// <summary>
        /// Stores the starting index of each match within the line.
        /// </summary>
        private readonly IReadOnlyList<int> _matchIndexes;

        /// <summary>
        /// Stores the length of each match within the line.
        /// </summary>
        private readonly IReadOnlyList<int> _matchLengths;

        /// <summary>
        /// Initializes a new instance of the <see cref="MatchInfo"/> class with emphasis disabled.
        /// </summary>
        public MatchInfo()
        {
            this._emphasize = false;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="MatchInfo"/> class with emphasized matched text.
        /// Used when virtual terminal sequences are supported.
        /// </summary>
        /// <param name="matchIndexes">Sets the matchIndexes.</param>
        /// <param name="matchLengths">Sets the matchLengths.</param>
        public MatchInfo(IReadOnlyList<int> matchIndexes, IReadOnlyList<int> matchLengths)
        {
            this._emphasize = true;
            this._matchIndexes = matchIndexes;
            this._matchLengths = matchLengths;
        }

        /// <summary>
        /// Gets the base name of the file containing the matching line.
        /// </summary>
        /// <remarks>
        /// It will be the string "InputStream" if the object came from the input stream.
        /// This is a readonly property calculated from the path <see cref="Path"/>.
        /// </remarks>
        /// <value>The file name.</value>
        public string Filename
        {
            get
            {
                if (!_pathSet)
                {
                    return s_inputStream;
                }

                return _filename ??= System.IO.Path.GetFileName(_path);
            }
        }

        private string _filename;

        /// <summary>
        /// Gets or sets the full path of the file containing the matching line.
        /// </summary>
        /// <remarks>
        /// It will be "InputStream" if the object came from the input stream.
        /// </remarks>
        /// <value>The path name.</value>
        public string Path
        {
            get => _pathSet ? _path : s_inputStream;
            set
            {
                _path = value;
                _pathSet = true;
            }
        }

        private string _path = s_inputStream;

        private bool _pathSet;

        /// <summary>
        /// Gets or sets the pattern that was used in the match.
        /// </summary>
        /// <value>The pattern string.</value>
        public string Pattern { get; set; }

        /// <summary>
        /// Gets or sets context for the match, or null if -context was not specified.
        /// </summary>
        public MatchInfoContext Context { get; set; }

        /// <summary>
        /// Returns the path of the matching file truncated relative to the <paramref name="directory"/> parameter.
        /// </summary>
        /// <remarks>
        /// For example, if the matching path was c:\foo\bar\baz.c and the directory argument was c:\foo
        /// the routine would return bar\baz.c .
        /// </remarks>
        /// <param name="directory">The directory base the truncation on.</param>
        /// <returns>The relative path that was produced.</returns>
        public string RelativePath(string directory)
        {
            if (!_pathSet)
            {
                return this.Path;
            }

            string relPath = _path;
            if (!string.IsNullOrEmpty(directory))
            {
                if (relPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                {
                    int offset = directory.Length;
                    if (offset < relPath.Length)
                    {
                        if (directory[offset - 1] == '\\' || directory[offset - 1] == '/')
                        {
                            relPath = relPath.Substring(offset);
                        }
                        else if (relPath[offset] == '\\' || relPath[offset] == '/')
                        {
                            relPath = relPath.Substring(offset + 1);
                        }
                    }
                }
            }

            return relPath;
        }

        private const string MatchFormat = "{0}{1}:{2}:{3}";
        private const string SimpleFormat = "{0}{1}";

        // Prefixes used by formatting: Match and Context prefixes
        // are used when context-tracking is enabled, otherwise
        // the empty prefix is used.
        private const string MatchPrefix = "> ";
        private const string ContextPrefix = "  ";
        private const string EmptyPrefix = "";

        /// <summary>
        /// Returns the string representation of this object. The format
        /// depends on whether a path has been set for this object or not.
        /// </summary>
        /// <remarks>
        /// If the path component is set, as would be the case when matching
        /// in a file, ToString() would return the path, line number and line text.
        /// If path is not set, then just the line text is presented.
        /// </remarks>
        /// <returns>The string representation of the match object.</returns>
        public override string ToString()
        {
            return ToString(null);
        }

        /// <summary>
        /// Returns the string representation of the match object same format as ToString()
        /// but trims the path to be relative to the <paramref name="directory"/> argument.
        /// </summary>
        /// <param name="directory">Directory to use as the root when calculating the relative path.</param>
        /// <returns>The string representation of the match object.</returns>
        public string ToString(string directory)
        {
            return ToString(directory, Line);
        }

        /// <summary>
        /// Returns the string representation of the match object with the matched line passed
        /// in as <paramref name="line"/> and trims the path to be relative to
        /// the<paramref name="directory"/> argument.
        /// </summary>
        /// <param name="directory">Directory to use as the root when calculating the relative path.</param>
        /// <param name="line">Line that the match occurs in.</param>
        /// <returns>The string representation of the match object.</returns>
        private string ToString(string directory, string line)
        {
            string displayPath = (directory != null) ? RelativePath(directory) : _path;

            // Just return a single line if the user didn't
            // enable context-tracking.
            if (Context == null)
            {
                return FormatLine(line, this.LineNumber, displayPath, EmptyPrefix);
            }

            // Otherwise, render the full context.
            List<string> lines = new(Context.DisplayPreContext.Length + Context.DisplayPostContext.Length + 1);

            ulong displayLineNumber = this.LineNumber - (ulong)Context.DisplayPreContext.Length;
            foreach (string contextLine in Context.DisplayPreContext)
            {
                lines.Add(FormatLine(contextLine, displayLineNumber++, displayPath, ContextPrefix));
            }

            lines.Add(FormatLine(line, displayLineNumber++, displayPath, MatchPrefix));

            foreach (string contextLine in Context.DisplayPostContext)
            {
                lines.Add(FormatLine(contextLine, displayLineNumber++, displayPath, ContextPrefix));
            }

            return string.Join(System.Environment.NewLine, lines.ToArray());
        }

        /// <summary>
        /// Returns the string representation of the match object same format as ToString()
        /// and inverts the color of the matched text if virtual terminal is supported.
        /// </summary>
        /// <param name="directory">Directory to use as the root when calculating the relative path.</param>
        /// <returns>The string representation of the match object with matched text inverted.</returns>
        public string ToEmphasizedString(string directory)
        {
            if (!_emphasize)
            {
                return ToString(directory);
            }

            return ToString(directory, EmphasizeLine());
        }

        /// <summary>
        /// Surrounds the matched text with virtual terminal sequences to invert it's color. Used in ToEmphasizedString.
        /// </summary>
        /// <returns>The matched line with matched text inverted.</returns>
        private string EmphasizeLine()
        {
            string invertColorsVT100 = PSStyle.Instance.Reverse;
            string resetVT100 = PSStyle.Instance.Reset;

            char[] chars = new char[(_matchIndexes.Count * (invertColorsVT100.Length + resetVT100.Length)) + Line.Length];
            int lineIndex = 0;
            int charsIndex = 0;
            for (int i = 0; i < _matchIndexes.Count; i++)
            {
                // Adds characters before match
                Line.CopyTo(lineIndex, chars, charsIndex, _matchIndexes[i] - lineIndex);
                charsIndex += _matchIndexes[i] - lineIndex;
                lineIndex = _matchIndexes[i];

                // Adds opening vt sequence
                invertColorsVT100.CopyTo(0, chars, charsIndex, invertColorsVT100.Length);
                charsIndex += invertColorsVT100.Length;

                // Adds characters being emphasized
                Line.CopyTo(lineIndex, chars, charsIndex, _matchLengths[i]);
                lineIndex += _matchLengths[i];
                charsIndex += _matchLengths[i];

                // Adds closing vt sequence
                resetVT100.CopyTo(0, chars, charsIndex, resetVT100.Length);
                charsIndex += resetVT100.Length;
            }

            // Adds remaining characters in line
            Line.CopyTo(lineIndex, chars, charsIndex, Line.Length - lineIndex);

            return new string(chars);
        }

        /// <summary>
        /// Formats a line for use in ToString.
        /// </summary>
        /// <param name="lineStr">The line to format.</param>
        /// <param name="displayLineNumber">The line number to display.</param>
        /// <param name="displayPath">The file path, formatted for display.</param>
        /// <param name="prefix">The match prefix.</param>
        /// <returns>The formatted line as a string.</returns>
        private string FormatLine(string lineStr, ulong displayLineNumber, string displayPath, string prefix)
        {
            return _pathSet
                       ? StringUtil.Format(MatchFormat, prefix, displayPath, displayLineNumber, lineStr)
                       : StringUtil.Format(SimpleFormat, prefix, lineStr);
        }

        /// <summary>
        /// Gets or sets a list of all Regex matches on the matching line.
        /// </summary>
        public Match[] Matches { get; set; } = Array.Empty<Match>();

        /// <summary>
        /// Create a deep copy of this MatchInfo instance.
        /// </summary>
        /// <returns>A new object that is a copy of this instance.</returns>
        internal MatchInfo Clone()
        {
            // Just do a shallow copy and then deep-copy the
            // fields that need it.
            MatchInfo clone = (MatchInfo)this.MemberwiseClone();

            if (clone.Context != null)
            {
                clone.Context = (MatchInfoContext)clone.Context.Clone();
            }

            // Regex match objects are immutable, so we can get away
            // with just copying the array.
            clone.Matches = (Match[])clone.Matches.Clone();

            return clone;
        }
    }

    /// <summary>
    /// A cmdlet to search through strings and files for particular patterns.
    /// </summary>
    [Cmdlet(VerbsCommon.Select, "String", DefaultParameterSetName = ParameterSetFile, HelpUri = "https://go.microsoft.com/fwlink/?LinkID=2097119")]
    [OutputType(typeof(bool), typeof(MatchInfo), ParameterSetName = new[] { ParameterSetFile, ParameterSetObject, ParameterSetLiteralFile })]
    [OutputType(typeof(string), ParameterSetName = new[] { ParameterSetFileRaw, ParameterSetObjectRaw, ParameterSetLiteralFileRaw })]
    public sealed class SelectStringCommand : PSCmdlet
    {
        private const string ParameterSetFile = "File";
        private const string ParameterSetFileRaw = "FileRaw";
        private const string ParameterSetObject = "Object";
        private const string ParameterSetObjectRaw = "ObjectRaw";
        private const string ParameterSetLiteralFile = "LiteralFile";
        private const string ParameterSetLiteralFileRaw = "LiteralFileRaw";
        private const int FileBufferSize = 16 * 1024;

        // Bound the lookahead so a slow first file cannot queue an entire directory tree.
        private static int MaxQueued { get; } = Math.Max(256, Environment.ProcessorCount * 256);

        // At most one file search per processor.
        private static TaskFactory FileWorkers { get; } = new(new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, Environment.ProcessorCount).ConcurrentScheduler);

        // Limit parallel reads of a single cached file to about three quarters of the processors.
        private static int ChunkThreads { get; } = Math.Max(2, Environment.ProcessorCount * 3 / 4);

        private static TaskFactory ChunkWorkers { get; } = new(new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, ChunkThreads).ConcurrentScheduler);

        // Matches one file or chunk may hold until it is written, and all files of one record together. Holding many long-lived
        // MatchInfo objects forces full garbage collections (1.2 million held matches paused the process for 1.6 to
        // 1.7 s, against 0.02 s when each match is written as it is found) and could exhaust memory. A file that would
        // pass either limit is searched again on the pipeline thread, which writes each match as it is found.
        private static int MaxHeldMatches => InternalTestHooks.SelectStringMaxHeldMatches > 0 ? InternalTestHooks.SelectStringMaxHeldMatches : 20000;

        private static int MaxHeldMatchesPerRecord => InternalTestHooks.SelectStringMaxHeldMatchesPerRecord > 0 ? InternalTestHooks.SelectStringMaxHeldMatchesPerRecord : 200000;

        /// <summary>
        /// A generic circular buffer.
        /// </summary>
        /// <typeparam name="T">The type of items that are buffered.</typeparam>
        private sealed class CircularBuffer<T> : ICollection<T>
        {
            // Ring of items
            private readonly T[] _items;

            // Current length, as opposed to the total capacity
            // Current start of the list. Starts at 0, but may
            // move forwards or wrap around back to 0 due to
            // rotation.
            private int _firstIndex;

            /// <summary>
            /// Initializes a new instance of the <see cref="CircularBuffer{T}"/> class.
            /// </summary>
            /// <param name="capacity">The maximum capacity of the buffer.</param>
            /// <exception cref="ArgumentOutOfRangeException">If <paramref name="capacity"/> is negative.</exception>
            public CircularBuffer(int capacity)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(capacity);

                _items = new T[capacity];
                Clear();
            }

            /// <summary>
            /// Gets the maximum capacity of the buffer. If more items
            /// are added than the buffer has capacity for, then
            /// older items will be removed from the buffer with
            /// a first-in, first-out policy.
            /// </summary>
            public int Capacity => _items.Length;

            /// <summary>
            /// Whether or not the buffer is at capacity.
            /// </summary>
            public bool IsFull => Count == Capacity;

            /// <summary>
            /// Convert from a 0-based index to a buffer index which
            /// has been properly offset and wrapped.
            /// </summary>
            /// <param name="zeroBasedIndex">The index to wrap.</param>
            /// <exception cref="ArgumentOutOfRangeException">If <paramref name="zeroBasedIndex"/> is out of range.</exception>
            /// <returns>
            /// The actual index that <paramref name="zeroBasedIndex"/>
            /// maps to.
            /// </returns>
            private int WrapIndex(int zeroBasedIndex)
            {
                if (Capacity == 0 || zeroBasedIndex < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(zeroBasedIndex));
                }

                return (zeroBasedIndex + _firstIndex) % Capacity;
            }

            #region IEnumerable<T> implementation.
            public IEnumerator<T> GetEnumerator()
            {
                for (int i = 0; i < Count; i++)
                {
                    yield return _items[WrapIndex(i)];
                }
            }

            IEnumerator IEnumerable.GetEnumerator()
            {
                return (IEnumerator)GetEnumerator();
            }
            #endregion

            #region ICollection<T> implementation
            public int Count { get; private set; }

            public bool IsReadOnly => false;

            /// <summary>
            /// Adds an item to the buffer. If the buffer is already
            /// full, the oldest item in the list will be removed,
            /// and the new item added at the logical end of the list.
            /// </summary>
            /// <param name="item">The item to add.</param>
            public void Add(T item)
            {
                if (Capacity == 0)
                {
                    return;
                }

                int itemIndex;

                if (IsFull)
                {
                    itemIndex = _firstIndex;
                    _firstIndex = (_firstIndex + 1) % Capacity;
                }
                else
                {
                    itemIndex = _firstIndex + Count;
                    Count++;
                }

                _items[itemIndex] = item;
            }

            public void Clear()
            {
                _firstIndex = 0;
                Count = 0;
            }

            public bool Contains(T item)
            {
                throw new NotImplementedException();
            }

            public void CopyTo(T[] array, int arrayIndex)
            {
                ArgumentNullException.ThrowIfNull(array);
                ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);

                if (Count > (array.Length - arrayIndex))
                {
                    throw new ArgumentException("arrayIndex");
                }

                // Iterate through the buffer in correct order.
                foreach (T item in this)
                {
                    array[arrayIndex++] = item;
                }
            }

            public bool Remove(T item)
            {
                throw new NotImplementedException();
            }
            #endregion

            /// <summary>
            /// Create an array of the items in the buffer. Items
            /// will be in the same order they were added.
            /// </summary>
            /// <returns>The new array.</returns>
            public T[] ToArray()
            {
                T[] result = new T[Count];
                CopyTo(result, 0);
                return result;
            }

            /// <summary>
            /// Access an item in the buffer. Indexing is based off
            /// of the order items were added, rather than any
            /// internal ordering the buffer may be maintaining.
            /// </summary>
            /// <param name="index">The index of the item to access.</param>
            /// <returns>The buffered item at index <paramref name="index"/>.</returns>
            public T this[int index]
            {
                get
                {
                    if (!(index >= 0 && index < Count))
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }

                    return _items[WrapIndex(index)];
                }
            }
        }

        /// <summary>
        /// An interface to a context tracking algorithm.
        /// </summary>
        private interface IContextTracker
        {
            /// <summary>
            /// Gets matches with completed context information
            /// that are ready to be emitted into the pipeline.
            /// </summary>
            IList<MatchInfo> EmitQueue { get; }

            /// <summary>
            /// Track a non-matching line for context.
            /// </summary>
            /// <param name="line">The line to track.</param>
            void TrackLine(string line);

            /// <summary>
            /// Track a matching line.
            /// </summary>
            /// <param name="match">The line to track.</param>
            void TrackMatch(MatchInfo match);

            /// <summary>
            /// Track having reached the end of the file,
            /// giving the tracker a chance to process matches with
            /// incomplete context information.
            /// </summary>
            void TrackEOF();
        }

        /// <summary>
        /// A state machine to track display context for each match.
        /// </summary>
        private sealed class DisplayContextTracker : IContextTracker
        {
            private enum ContextState
            {
                InitialState,
                CollectPre,
                CollectPost,
            }

            private ContextState _contextState = ContextState.InitialState;
            private readonly int _preContext;
            private readonly int _postContext;

            // The context leading up to the match.
            private readonly CircularBuffer<string> _collectedPreContext;

            // The context after the match.
            private readonly List<string> _collectedPostContext;

            // Current match info we are tracking postcontext for.
            // At any given time, if set, this value will not be
            // in the emitQueue but will be the next to be added.
            private MatchInfo _matchInfo = null;

            /// <summary>
            /// Initializes a new instance of the <see cref="DisplayContextTracker"/> class.
            /// </summary>
            /// <param name="preContext">How much preContext to collect at most.</param>
            /// <param name="postContext">How much postContext to collect at most.</param>
            public DisplayContextTracker(int preContext, int postContext)
            {
                _preContext = preContext;
                _postContext = postContext;

                _collectedPreContext = new CircularBuffer<string>(preContext);
                _collectedPostContext = new List<string>(postContext);
                _emitQueue = new List<MatchInfo>();
                Reset();
            }

            #region IContextTracker implementation
            public IList<MatchInfo> EmitQueue => _emitQueue;

            private readonly List<MatchInfo> _emitQueue;

            // Track non-matching line
            public void TrackLine(string line)
            {
                switch (_contextState)
                {
                    case ContextState.InitialState:
                        break;
                    case ContextState.CollectPre:
                        _collectedPreContext.Add(line);
                        break;
                    case ContextState.CollectPost:
                        // We're not done collecting post-context.
                        _collectedPostContext.Add(line);

                        if (_collectedPostContext.Count >= _postContext)
                        {
                            // Now we're done.
                            UpdateQueue();
                        }

                        break;
                }
            }

            // Track matching line
            public void TrackMatch(MatchInfo match)
            {
                // Update the queue in case we were in the middle
                // of collecting postcontext for an older match...
                if (_contextState == ContextState.CollectPost)
                {
                    UpdateQueue();
                }

                // Update the current matchInfo.
                _matchInfo = match;

                // If postContext is set, then we need to hold
                // onto the match for a while and gather context.
                // Otherwise, immediately move the match onto the queue
                // and let UpdateQueue update our state instead.
                if (_postContext > 0)
                {
                    _contextState = ContextState.CollectPost;
                }
                else
                {
                    UpdateQueue();
                }
            }

            // Track having reached the end of the file.
            public void TrackEOF()
            {
                // If we're in the middle of collecting postcontext, we
                // already have a match and it's okay to queue it up
                // early since there are no more lines to track context
                // for.
                if (_contextState == ContextState.CollectPost)
                {
                    UpdateQueue();
                }
            }
            #endregion

            /// <summary>
            /// Moves matchInfo, if set, to the emitQueue and
            /// resets the tracking state.
            /// </summary>
            private void UpdateQueue()
            {
                if (_matchInfo != null)
                {
                    _emitQueue.Add(_matchInfo);

                    if (_matchInfo.Context != null)
                    {
                        _matchInfo.Context.DisplayPreContext = _collectedPreContext.ToArray();
                        _matchInfo.Context.DisplayPostContext = _collectedPostContext.ToArray();
                    }

                    Reset();
                }
            }

            // Reset tracking state. Does not reset the emit queue.
            private void Reset()
            {
                _contextState = (_preContext > 0)
                               ? ContextState.CollectPre
                               : ContextState.InitialState;
                _collectedPreContext.Clear();
                _collectedPostContext.Clear();
                _matchInfo = null;
            }
        }

        /// <summary>
        /// A class to track logical context for each match.
        /// </summary>
        /// <remarks>
        /// The difference between logical and display context is
        /// that logical context includes as many context lines
        /// as possible for a given match, up to the specified
        /// limit, including context lines which overlap between
        /// matches and other matching lines themselves. Display
        /// context, on the other hand, is designed to display
        /// a possibly-continuous set of matches by excluding
        /// overlapping context (lines will only appear once)
        /// and other matching lines (since they will appear
        /// as their own match entries.).
        /// </remarks>
        private sealed class LogicalContextTracker : IContextTracker
        {
            // A union: string | MatchInfo. Needed since
            // context lines could be either proper matches
            // or non-matching lines.
            private sealed class ContextEntry
            {
                public readonly string Line;
                public readonly MatchInfo Match;

                public ContextEntry(string line)
                {
                    Line = line;
                }

                public ContextEntry(MatchInfo match)
                {
                    Match = match;
                }

                public override string ToString() => Match?.Line ?? Line;
            }

            // Whether or not early entries found
            // while still filling up the context buffer
            // have been added to the emit queue.
            // Used by UpdateQueue.
            private bool _hasProcessedPreEntries;

            private readonly int _preContext;
            private readonly int _postContext;

            // A circular buffer tracking both precontext and postcontext.
            //
            // Essentially, the buffer is separated into regions:
            // | prectxt region  (older entries, length = precontext)  |
            // | match region    (length = 1)                          |
            // | postctxt region (newer entries, length = postcontext) |
            //
            // When context entries containing a match reach the "middle"
            // (the position between the pre/post context regions)
            // of this buffer, and the buffer is full, we will know
            // enough context to populate the Context properties of the
            // match. At that point, we will add the match object
            // to the emit queue.
            private readonly CircularBuffer<ContextEntry> _collectedContext;

            /// <summary>
            /// Initializes a new instance of the <see cref="LogicalContextTracker"/> class.
            /// </summary>
            /// <param name="preContext">How much preContext to collect at most.</param>
            /// <param name="postContext">How much postContext to collect at most.</param>
            public LogicalContextTracker(int preContext, int postContext)
            {
                _preContext = preContext;
                _postContext = postContext;
                _collectedContext = new CircularBuffer<ContextEntry>(preContext + postContext + 1);
                _emitQueue = new List<MatchInfo>();
            }

            #region IContextTracker implementation
            public IList<MatchInfo> EmitQueue => _emitQueue;

            private readonly List<MatchInfo> _emitQueue;

            public void TrackLine(string line)
            {
                ContextEntry entry = new(line);
                _collectedContext.Add(entry);
                UpdateQueue();
            }

            public void TrackMatch(MatchInfo match)
            {
                ContextEntry entry = new(match);
                _collectedContext.Add(entry);
                UpdateQueue();
            }

            public void TrackEOF()
            {
                // If the buffer is already full,
                // check for any matches with incomplete
                // postcontext and add them to the emit queue.
                // These matches can be identified by being past
                // the "middle" of the context buffer (still in
                // the postcontext region.
                //
                // If the buffer isn't full, then nothing will have
                // ever been emitted and everything is still waiting
                // on postcontext. So process the whole buffer.
                int startIndex = _collectedContext.IsFull ? _preContext + 1 : 0;
                EmitAllInRange(startIndex, _collectedContext.Count - 1);
            }
            #endregion

            /// <summary>
            /// Add all matches found in the specified range
            /// to the emit queue, collecting as much context
            /// as possible up to the limits specified in the constructor.
            /// </summary>
            /// <remarks>
            /// The range is inclusive; the entries at
            /// startIndex and endIndex will both be checked.
            /// </remarks>
            /// <param name="startIndex">The beginning of the match range.</param>
            /// <param name="endIndex">The ending of the match range.</param>
            private void EmitAllInRange(int startIndex, int endIndex)
            {
                for (int i = startIndex; i <= endIndex; i++)
                {
                    MatchInfo match = _collectedContext[i].Match;
                    if (match != null)
                    {
                        int preStart = Math.Max(i - _preContext, 0);
                        int postLength = Math.Min(_postContext, _collectedContext.Count - i - 1);
                        Emit(match, preStart, i - preStart, i + 1, postLength);
                    }
                }
            }

            /// <summary>
            /// Add match(es) found in the match region to the
            /// emit queue. Should be called every time an entry
            /// is added to the context buffer.
            /// </summary>
            private void UpdateQueue()
            {
                // Are we at capacity and thus have enough postcontext?
                // Is there a match in the "middle" of the buffer
                // that we know the pre/post context for?
                //
                // If this is the first time we've reached full capacity,
                // hasProcessedPreEntries will not be set, and we
                // should go through the entire context, because it might
                // have entries that never collected enough
                // precontext. Otherwise, we should just look at the
                // middle region.
                if (_collectedContext.IsFull)
                {
                    if (_hasProcessedPreEntries)
                    {
                        // Only process a potential match with exactly
                        // enough pre and post-context.
                        EmitAllInRange(_preContext, _preContext);
                    }
                    else
                    {
                        // Some of our early entries may not
                        // have enough precontext. Process them too.
                        EmitAllInRange(0, _preContext);
                        _hasProcessedPreEntries = true;
                    }
                }
            }

            /// <summary>
            /// Collects context from the specified ranges. Populates
            /// the specified match with the collected context
            /// and adds it to the emit queue.
            /// </summary>
            /// <remarks>
            /// Context ranges must be within the bounds of the context buffer.
            /// </remarks>
            /// <param name="match">The match to operate on.</param>
            /// <param name="preStartIndex">The start index of the preContext range.</param>
            /// <param name="preLength">The length of the preContext range.</param>
            /// <param name="postStartIndex">The start index of the postContext range.</param>
            /// <param name="postLength">The length of the postContext range.</param>
            private void Emit(MatchInfo match, int preStartIndex, int preLength, int postStartIndex, int postLength)
            {
                if (match.Context != null)
                {
                    match.Context.PreContext = CopyContext(preStartIndex, preLength);
                    match.Context.PostContext = CopyContext(postStartIndex, postLength);
                }

                _emitQueue.Add(match);
            }

            /// <summary>
            /// Collects context from the specified ranges.
            /// </summary>
            /// <remarks>
            /// The range must be within the bounds of the context buffer.
            /// </remarks>
            /// <param name="startIndex">The index to start at.</param>
            /// <param name="length">The length of the range.</param>
            /// <returns>String representation of the collected context at the specified range.</returns>
            private string[] CopyContext(int startIndex, int length)
            {
                string[] result = new string[length];

                for (int i = 0; i < length; i++)
                {
                    result[i] = _collectedContext[startIndex + i].ToString();
                }

                return result;
            }
        }

        /// <summary>
        /// A class to track both logical and display contexts.
        /// </summary>
        private sealed class ContextTracker : IContextTracker
        {
            private readonly IContextTracker _displayTracker;
            private readonly IContextTracker _logicalTracker;

            /// <summary>
            /// Initializes a new instance of the <see cref="ContextTracker"/> class.
            /// </summary>
            /// <param name="preContext">How much preContext to collect at most.</param>
            /// <param name="postContext">How much postContext to collect at most.</param>
            public ContextTracker(int preContext, int postContext)
            {
                _displayTracker = new DisplayContextTracker(preContext, postContext);
                _logicalTracker = new LogicalContextTracker(preContext, postContext);
                EmitQueue = new List<MatchInfo>();
            }

            #region IContextTracker implementation
            public IList<MatchInfo> EmitQueue { get; }

            public void TrackLine(string line)
            {
                _displayTracker.TrackLine(line);
                _logicalTracker.TrackLine(line);
                UpdateQueue();
            }

            public void TrackMatch(MatchInfo match)
            {
                _displayTracker.TrackMatch(match);
                _logicalTracker.TrackMatch(match);
                UpdateQueue();
            }

            public void TrackEOF()
            {
                _displayTracker.TrackEOF();
                _logicalTracker.TrackEOF();
                UpdateQueue();
            }
            #endregion

            /// <summary>
            /// Update the emit queue based on the wrapped trackers.
            /// </summary>
            private void UpdateQueue()
            {
                // Look for completed matches in the logical
                // tracker's queue. Since the logical tracker
                // will try to collect as much context as
                // possible, the display tracker will have either
                // already finished collecting its context for the
                // match or will have completed it at the same
                // time as the logical tracker, so we can
                // be sure the matches will have both logical
                // and display context already populated.
                foreach (MatchInfo match in _logicalTracker.EmitQueue)
                {
                    EmitQueue.Add(match);
                }

                _logicalTracker.EmitQueue.Clear();
                _displayTracker.EmitQueue.Clear();
            }
        }

        /// <summary>
        /// ContextTracker that does not work for the case when pre- and post context is 0.
        /// </summary>
        private sealed class NoContextTracker : IContextTracker
        {
            private readonly IList<MatchInfo> _matches = new List<MatchInfo>(1);

            IList<MatchInfo> IContextTracker.EmitQueue => _matches;

            void IContextTracker.TrackLine(string line)
            {
            }

            void IContextTracker.TrackMatch(MatchInfo match) => _matches.Add(match);

            void IContextTracker.TrackEOF()
            {
            }
        }

        /// <summary>
        /// Gets or sets a culture name.
        /// </summary>
        [Parameter]
        [ValidateSet(typeof(ValidateMatchStringCultureNamesGenerator))]
        [ValidateNotNull]
        public string Culture
        {
            get
            {
                switch (_stringComparison)
                {
                    case StringComparison.Ordinal:
                    case StringComparison.OrdinalIgnoreCase:
                        {
                            return OrdinalCultureName;
                        }

                    case StringComparison.InvariantCulture:
                    case StringComparison.InvariantCultureIgnoreCase:
                        {
                            return InvariantCultureName;
                        }

                    case StringComparison.CurrentCulture:
                    case StringComparison.CurrentCultureIgnoreCase:
                        {
                            return CurrentCultureName;
                        }

                    default:
                        {
                            break;
                        }
                }

                return _cultureName;
            }

            set
            {
                _cultureName = value;
                InitCulture();
            }
        }

        internal const string OrdinalCultureName = "Ordinal";
        internal const string InvariantCultureName = "Invariant";
        internal const string CurrentCultureName = "Current";

        private string _cultureName = CultureInfo.CurrentCulture.Name;
        private StringComparison _stringComparison = StringComparison.CurrentCultureIgnoreCase;
        private CompareOptions _compareOptions = CompareOptions.IgnoreCase;
        private bool _shouldEmphasize;
        private CompareInfo _compareInfo;
        private bool _checkBinary;
        private BinarySearcher _binarySearcher;

        private delegate int CultureInfoIndexOf(string source, string value, int startIndex, int count, CompareOptions options);

        private CultureInfoIndexOf _cultureInfoIndexOf = CultureInfo.CurrentCulture.CompareInfo.IndexOf;

        /// <summary>
        /// Return zero for a path that must be opened in its turn. Reading a pipe or device ahead can
        /// block or consume data, and a link can lead to either. Report any open error in input order.
        /// </summary>
        private static int GetReadAheadBufferSize(string path)
        {
            try
            {
#if UNIX
                // lstat describes the link itself, so a link to a pipe is never scheduled ahead.
                var stat = Platform.Unix.GetLStat(path);
                long length = stat.ItemType == Platform.Unix.ItemType.File ? stat.Size : 0;
#else
                // Windows marks links as reparse points. Checking LinkTarget as well would open every file.
                var info = new FileInfo(path);
                long length = info.Exists && (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Device)) == 0
                    ? info.Length
                    : 0;
#endif

                // Use the metadata already fetched above. This only sizes the buffers, never limits the read.
                return length > 0 ? (int)Math.Clamp(length, 1024, FileBufferSize) : 0;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                return 0;
            }
        }

        /// <summary>
        /// Whether an encoding decodes every invalid byte to at most one character and never throws, as the default
        /// (UTF-8 with replacement) does. Only then may text be decoded ahead of the line being searched.
        /// </summary>
        private static bool IsPlainDecoding(Encoding encoding)
        {
            // Only the runtime's own encoding classes: another class can report a replacement fallback while its
            // decoder throws, and the larger reads would then raise that error before lines read as before.
            if (encoding == null
                || (encoding.GetType().Assembly != typeof(Encoding).Assembly
                    && encoding.GetType().Assembly != typeof(CodePagesEncodingProvider).Assembly))
            {
                return false;
            }

            return encoding.DecoderFallback is DecoderReplacementFallback fallback && fallback.MaxCharCount <= 1;
        }

        /// <summary>
        /// Whether a path is a link (or other reparse point). A large file reached through a link is read in one pass:
        /// on Windows each chunk opens the path again, and a link can be pointed elsewhere during the search.
        /// </summary>
        private static bool IsReachedThroughLink(string path)
        {
            try
            {
                var info = new FileInfo(path);
                return (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LinkTarget != null;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                return true;
            }
        }

        private static bool IsFileReadError(Exception e)
            => e is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException;

        private static void WaitForPendingFiles(Queue<PlannedFile> queue)
        {
            // A downstream command may delete or overwrite the files as soon as we return.
            foreach (PlannedFile pending in queue)
            {
                try
                {
                    pending.Search?.Wait(CancellationToken.None);
                }
                catch (AggregateException)
                {
                    // These files are past the point where the sequential search would have stopped.
                }
            }
        }

        private void InitCulture()
        {
            _stringComparison = default;

            switch (_cultureName)
            {
                case OrdinalCultureName:
                    {
                        _stringComparison = CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                        _compareOptions = CaseSensitive ? CompareOptions.Ordinal : CompareOptions.OrdinalIgnoreCase;
                        _cultureInfoIndexOf = CultureInfo.InvariantCulture.CompareInfo.IndexOf;
                        break;
                    }

                case InvariantCultureName:
                    {
                        _stringComparison = CaseSensitive ? StringComparison.InvariantCulture : StringComparison.InvariantCultureIgnoreCase;
                        _compareOptions = CaseSensitive ? CompareOptions.None : CompareOptions.IgnoreCase;
                        _cultureInfoIndexOf = CultureInfo.InvariantCulture.CompareInfo.IndexOf;
                        break;
                    }

                case CurrentCultureName:
                    {
                        _stringComparison = CaseSensitive ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase;
                        _compareOptions = CaseSensitive ? CompareOptions.None : CompareOptions.IgnoreCase;
                        _cultureInfoIndexOf = CultureInfo.CurrentCulture.CompareInfo.IndexOf;
                        break;
                    }

                default:
                    {
                        var _cultureInfo = CultureInfo.GetCultureInfo(_cultureName);
                        _compareOptions = CaseSensitive ? CompareOptions.None : CompareOptions.IgnoreCase;
                        _cultureInfoIndexOf = _cultureInfo.CompareInfo.IndexOf;
                        break;
                    }
            }
        }

        /// <summary>
        /// Gets or sets the current pipeline object.
        /// </summary>
        [Parameter(ValueFromPipeline = true, Mandatory = true, ParameterSetName = ParameterSetObject)]
        [Parameter(ValueFromPipeline = true, Mandatory = true, ParameterSetName = ParameterSetObjectRaw)]
        [AllowNull]
        [AllowEmptyString]
        public PSObject InputObject
        {
            get => _inputObject;
            set => _inputObject = LanguagePrimitives.IsNull(value) ? PSObject.AsPSObject(string.Empty) : value;
        }

        private PSObject _inputObject = AutomationNull.Value;

        /// <summary>
        /// Gets or sets the patterns to find.
        /// </summary>
        [Parameter(Mandatory = true, Position = 0)]
        public string[] Pattern { get; set; }

        private Regex[] _regexPattern;
        private CultureInfo _regexCulture;

        /// <summary>
        /// Gets or sets files to read from.
        /// Globbing is done on these.
        /// </summary>
        [Parameter(Position = 1, Mandatory = true, ValueFromPipelineByPropertyName = true, ParameterSetName = ParameterSetFile)]
        [Parameter(Position = 1, Mandatory = true, ValueFromPipelineByPropertyName = true, ParameterSetName = ParameterSetFileRaw)]
        [FileinfoToString]
        public string[] Path { get; set; }

        /// <summary>
        /// Gets or sets literal files to read from.
        /// Globbing is not done on these.
        /// </summary>
        [Parameter(Mandatory = true, ValueFromPipelineByPropertyName = true, ParameterSetName = ParameterSetLiteralFile)]
        [Parameter(Mandatory = true, ValueFromPipelineByPropertyName = true, ParameterSetName = ParameterSetLiteralFileRaw)]
        [FileinfoToString]
        [Alias("PSPath", "LP")]
        public string[] LiteralPath
        {
            get => Path;
            set
            {
                Path = value;
                _isLiteralPath = true;
            }
        }

        private bool _isLiteralPath;

        /// <summary>
        /// Gets or sets a value indicating if only string values containing matched lines should be returned.
        /// If not (default) return MatchInfo (or bool objects, when Quiet is passed).
        /// </summary>
        [Parameter(Mandatory = true, ParameterSetName = ParameterSetObjectRaw)]
        [Parameter(Mandatory = true, ParameterSetName = ParameterSetFileRaw)]
        [Parameter(Mandatory = true, ParameterSetName = ParameterSetLiteralFileRaw)]
        public SwitchParameter Raw { get; set; }

        /// <summary>
        /// Gets or sets a value indicating if a pattern string should be matched literally.
        /// If not (default) search using pattern as a Regular Expression.
        /// </summary>
        [Parameter]
        public SwitchParameter SimpleMatch { get; set; }

        /// <summary>
        /// Gets or sets a value indicating if the search is case sensitive.If true, then do case-sensitive searches.
        /// </summary>
        [Parameter]
        public SwitchParameter CaseSensitive { get; set; }

        /// <summary>
        /// Gets or sets a value indicating if the cmdlet will stop processing at the first successful match and
        /// return true.  If both List and Quiet parameters are given, an exception is thrown.
        /// </summary>
        [Parameter(ParameterSetName = ParameterSetObject)]
        [Parameter(ParameterSetName = ParameterSetFile)]
        [Parameter(ParameterSetName = ParameterSetLiteralFile)]
        public SwitchParameter Quiet { get; set; }

        /// <summary>
        /// Gets or sets a value indicating if matching files should be listed.
        /// This is the Unix functionality this switch is intended to mimic;
        /// the actual action of this option is to stop after the first match
        /// is found and returned from any particular file.
        /// </summary>
        [Parameter]
        public SwitchParameter List { get; set; }

        /// <summary>
        /// Gets or sets a value indicating if highlighting should be disabled.
        /// </summary>
        [Parameter]
        public SwitchParameter NoEmphasis { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether to skip binary files.
        /// A zero byte in the first 8 KiB identifies a binary file unless a byte-order mark
        /// or the specified encoding identifies UTF-16 or UTF-32 text.
        /// </summary>
        [Parameter]
        public SwitchParameter SkipBinary { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether to search binary data for UTF-8 and UTF-16LE
        /// patterns and return each occurrence as a <see cref="BinaryMatchInfo"/>.
        /// </summary>
        [Parameter]
        public SwitchParameter IncludeBinary { get; set; }

        /// <summary>
        /// Gets or sets files to include. Files matching
        /// one of these (if specified) are included.
        /// </summary>
        /// <exception cref="WildcardPatternException">Invalid wildcard pattern was specified.</exception>
        [Parameter]
        [ValidateNotNullOrEmpty]
        public string[] Include
        {
            get => _includeStrings;
            set
            {
                // null check is not needed (because of ValidateNotNullOrEmpty),
                // but we have to include it to silence OACR
                _includeStrings = value ?? throw PSTraceSource.NewArgumentNullException(nameof(value));

                _include = new WildcardPattern[_includeStrings.Length];
                for (int i = 0; i < _includeStrings.Length; i++)
                {
                    _include[i] = WildcardPattern.Get(_includeStrings[i], WildcardOptions.IgnoreCase);
                }
            }
        }

        private string[] _includeStrings;

        private WildcardPattern[] _include;

        /// <summary>
        /// Gets or sets files to exclude. Files matching
        /// one of these (if specified) are excluded.
        /// </summary>
        [Parameter]
        [ValidateNotNullOrEmpty]
        public string[] Exclude
        {
            get => _excludeStrings;
            set
            {
                // null check is not needed (because of ValidateNotNullOrEmpty),
                // but we have to include it to silence OACR
                _excludeStrings = value ?? throw PSTraceSource.NewArgumentNullException("value");

                _exclude = new WildcardPattern[_excludeStrings.Length];
                for (int i = 0; i < _excludeStrings.Length; i++)
                {
                    _exclude[i] = WildcardPattern.Get(_excludeStrings[i], WildcardOptions.IgnoreCase);
                }
            }
        }

        private string[] _excludeStrings;

        private WildcardPattern[] _exclude;

        /// <summary>
        /// Gets or sets a value indicating whether to only show lines which do not match.
        /// Equivalent to grep -v/findstr -v.
        /// </summary>
        [Parameter]
        public SwitchParameter NotMatch { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the Matches property of MatchInfo should be set
        /// to the result of calling System.Text.RegularExpressions.Regex.Matches() on
        /// the corresponding line.
        /// Has no effect if -SimpleMatch is also specified.
        /// </summary>
        [Parameter]
        public SwitchParameter AllMatches { get; set; }

        /// <summary>
        /// Gets or sets the text encoding to process each file as.
        /// </summary>
        [Parameter]
        [ArgumentToEncodingTransformation]
        [ArgumentEncodingCompletions]
        [ValidateNotNullOrEmpty]
        public Encoding Encoding
        {
            get
            {
                return _encoding;
            }

            set
            {
                EncodingConversion.WarnIfObsolete(this, value);
                _encoding = value;
            }
        }

        private Encoding _encoding = Encoding.Default;

        /// <summary>
        /// Gets or sets the number of context lines to collect. If set to a
        /// single integer value N, collects N lines each of pre-
        /// and post- context. If set to a 2-tuple B,A, collects B
        /// lines of pre- and A lines of post- context.
        /// If set to a list with more than 2 elements, the
        /// excess elements are ignored.
        /// </summary>
        [Parameter]
        [ValidateNotNullOrEmpty]
        [ValidateCount(1, 2)]
        [ValidateRange(0, int.MaxValue)]
        public new int[] Context
        {
            get => _context;
            set
            {
                // null check is not needed (because of ValidateNotNullOrEmpty),
                // but we have to include it to silence OACR
                _context = value ?? throw PSTraceSource.NewArgumentNullException("value");

                if (_context.Length == 1)
                {
                    _preContext = _context[0];
                    _postContext = _context[0];
                }
                else if (_context.Length >= 2)
                {
                    _preContext = _context[0];
                    _postContext = _context[1];
                }
            }
        }

        private int[] _context;

        private int _preContext = 0;

        private int _postContext = 0;

        // When we are in Raw mode or pre- and postcontext are zero, no lines need tracking. A new tracker every time: files are searched on several threads at once, so none may share one.
        private IContextTracker GetContextTracker() => (Raw || (_preContext == 0 && _postContext == 0))
            ? new NoContextTracker()
            : new ContextTracker(_preContext, _postContext);

        // This context tracker is only used for strings which are piped
        // directly into the cmdlet. File processing doesn't need
        // to track state between calls to ProcessRecord, and so
        // allocates its own tracker. The reason we can't
        // use a single global tracker for both is that in the case of
        // a mixed list of strings and FileInfo, the context tracker
        // would get reset after each file.
        private IContextTracker _globalContextTracker;

        /// <summary>
        /// This is used to handle the case were we're done processing input objects.
        /// If true, process record will just return.
        /// </summary>
        private bool _doneProcessing;

        private ulong _inputRecordNumber;

        /// <summary>
        /// Read command line parameters.
        /// </summary>
        protected override void BeginProcessing()
        {
            if (this.MyInvocation.BoundParameters.ContainsKey(nameof(Culture)) && !this.MyInvocation.BoundParameters.ContainsKey(nameof(SimpleMatch)))
            {
                InvalidOperationException exception = new(MatchStringStrings.CannotSpecifyCultureWithoutSimpleMatch);
                ErrorRecord errorRecord = new(exception, "CannotSpecifyCultureWithoutSimpleMatch", ErrorCategory.InvalidData, null);
                this.ThrowTerminatingError(errorRecord);
            }

            InitCulture();

            string suppressVt = Environment.GetEnvironmentVariable("__SuppressAnsiEscapeSequences");
            if (!string.IsNullOrEmpty(suppressVt))
            {
                NoEmphasis = true;
            }

            if (!SimpleMatch)
            {
                RegexOptions regexOptions = CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;
                _regexCulture = CultureInfo.CurrentCulture;
                _regexPattern = new Regex[Pattern.Length];
                for (int i = 0; i < Pattern.Length; i++)
                {
                    try
                    {
                        _regexPattern[i] = new Regex(Pattern[i], regexOptions);
                    }
                    catch (Exception e)
                    {
                        this.ThrowTerminatingError(BuildErrorRecord(MatchStringStrings.InvalidRegex, Pattern[i], e.Message, "InvalidRegex", e));
                        throw;
                    }
                }
            }

            _globalContextTracker = GetContextTracker();

            // Read once here: worker threads must not touch the host. A host may have no UI.
            _shouldEmphasize = !NoEmphasis && Host?.UI?.SupportsVirtualTerminal == true;
            _compareInfo = (CompareInfo)_cultureInfoIndexOf.Target;
            InitializeBinarySearch();
        }

        private void InitializeBinarySearch()
        {
            if (SkipBinary && IncludeBinary)
            {
                InvalidOperationException exception = new(MatchStringStrings.CannotSpecifySkipBinaryWithIncludeBinary);
                ErrorRecord errorRecord = new(exception, "CannotSpecifySkipBinaryWithIncludeBinary", ErrorCategory.InvalidArgument, null);
                this.ThrowTerminatingError(errorRecord);
            }

            _checkBinary = SkipBinary || IncludeBinary;
            if (IncludeBinary)
            {
                _binarySearcher = new BinarySearcher(Pattern, SimpleMatch ? null : _regexPattern, CaseSensitive);
            }
        }

        private readonly List<string> _inputObjectFileList = new(1) { string.Empty };

        /// <summary>
        /// Process the input.
        /// </summary>
        /// <exception cref="ArgumentException">Regular expression parsing error, path error.</exception>
        /// <exception cref="FileNotFoundException">A file cannot be found.</exception>
        /// <exception cref="DirectoryNotFoundException">A file cannot be found.</exception>
        protected override void ProcessRecord()
        {
            if (_doneProcessing)
            {
                return;
            }

            // We may only have directories when we have resolved wildcards
            var expandedPathsMaybeDirectory = false;
            List<string> expandedPaths = null;
            if (Path != null)
            {
                expandedPaths = ResolveFilePaths(Path, _isLiteralPath);
                if (expandedPaths == null)
                {
                    return;
                }

                expandedPathsMaybeDirectory = true;
            }
            else
            {
                if (_inputObject.BaseObject is FileInfo fileInfo)
                {
                    _inputObjectFileList[0] = fileInfo.FullName;
                    expandedPaths = _inputObjectFileList;
                }
            }

            if (expandedPaths != null)
            {
                // Every file of this input record is searched and written before ProcessRecord returns. PowerShell gives
                // a command no chance to write after the command feeding it fails, so results must not be held back
                // across records. A record with one file (for example a FileInfo from Get-ChildItem) is searched here,
                // writing each match as it is found; several files named in one record (-Path with a list or wildcards)
                // are searched in parallel and written in order.
                bool foundMatch;
                if (expandedPaths.Count == 1)
                {
                    // see if the file is one the include exclude list...
                    foundMatch = !IsFolderToSkip(expandedPaths[0], expandedPathsMaybeDirectory)
                        && MeetsIncludeExcludeCriteria(expandedPaths[0])
                        && SearchFileHere(expandedPaths[0], expandedPathsMaybeDirectory);
                }
                else
                {
                    foundMatch = SearchFilesInParallel(expandedPaths, expandedPathsMaybeDirectory);
                }

                // No results in any files (and the command is not being stopped).
                if (Quiet && !foundMatch && !PipelineStopToken.IsCancellationRequested)
                {
                    WriteObject(List ? null : Boxed.False);
                }
            }
            else
            {
                // Set the line number in the matched object to be the record number
                _inputRecordNumber++;

                bool matched;
                MatchInfo result;
                MatchInfo matchInfo = null;
                if (_inputObject.BaseObject is string line)
                {
                    matched = DoMatch(line, out result);
                }
                else
                {
                    matchInfo = _inputObject.BaseObject as MatchInfo;
                    object objectToCheck = matchInfo ?? (object)_inputObject;
                    matched = DoMatch(objectToCheck, out result, out line);
                }

                if (matched)
                {
                    // Don't re-write the line number if it was already set...
                    if (matchInfo == null)
                    {
                        result.LineNumber = _inputRecordNumber;
                    }

                    // doMatch will have already set the pattern and line text...
                    _globalContextTracker.TrackMatch(result);
                }
                else
                {
                    _globalContextTracker.TrackLine(line);
                }

                // Emit any queued up objects...
                if (FlushTrackerQueue(_globalContextTracker))
                {
                    // If we're in quiet mode, go ahead and stop processing
                    // now.
                    if (Quiet)
                    {
                        _doneProcessing = true;
                    }
                }
            }
        }

        private bool SearchFileHere(string filename, bool maybeDirectory, RecordState record = null)
        {
            try
            {
                FileResult result = SearchFile(filename, maybeDirectory, record, writeNow: true, FileBufferSize, PipelineStopToken);
                return WriteResult(result, record);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        /// <summary>
        /// Search ahead within one input record, but emit matches and errors in input order. The first
        /// file streams on the pipeline thread so its first match reaches downstream commands promptly.
        /// </summary>
        private bool SearchFilesInParallel(List<string> files, bool maybeDirectory)
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(PipelineStopToken);
            var record = new RecordState();
            var token = cancel.Token;
            var queue = new Queue<PlannedFile>();
            int next = 0;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    // For an early -Quiet match a single wave of workers is enough.
                    int limit = Quiet && next == 0 ? Environment.ProcessorCount : MaxQueued;
                    while (next < files.Count && queue.Count < limit && !token.IsCancellationRequested)
                    {
                        PlannedFile item = PlanFile(files[next], next == 0, maybeDirectory, record, token);
                        next++;
                        queue.Enqueue(item);
                        if (item.FilterError != null)
                        {
                            // Nothing after this file will be reported.
                            next = files.Count;
                        }
                    }

                    if (token.IsCancellationRequested || !queue.TryDequeue(out PlannedFile file))
                    {
                        return false;
                    }

                    if (WritePlannedFile(file, maybeDirectory, record) && Quiet)
                    {
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                cancel.Cancel();
                WaitForPendingFiles(queue);
            }
        }

        private PlannedFile PlanFile(string name, bool first, bool maybeDirectory, RecordState record, CancellationToken token)
        {
            try
            {
                if (IsFolderToSkip(name, maybeDirectory) || !MeetsIncludeExcludeCriteria(name))
                {
                    return new PlannedFile(name, null, leftOut: true, null);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // A prior -Quiet match may still make this error irrelevant.
                return new PlannedFile(name, null, false, e);
            }

            // Context can depend on earlier matches modified by downstream commands.
            int size = first || _preContext > 0 || _postContext > 0 ? 0 : GetReadAheadBufferSize(name);
            Task<FileResult> search = size == 0 ? null
                : FileWorkers.StartNew(() => SearchFile(name, maybeDirectory, record, writeNow: false, size, token), token);
            return new PlannedFile(name, search, false, null);
        }

        private bool WritePlannedFile(PlannedFile file, bool maybeDirectory, RecordState record)
        {
            if (file.FilterError != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(file.FilterError).Throw();
            }

            if (file.LeftOut)
            {
                return false;
            }

            if (file.Search == null)
            {
                return SearchFileHere(file.Name, maybeDirectory, record);
            }

            FileResult result;
            try
            {
                result = file.Search.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                return false;
            }

            bool found = WriteResult(result, record);
            record.AddHeld(-result.Held);
            return found;
        }

        /// <summary>
        /// Whether a path from -Path is a folder that the original loop skipped before applying -Include and
        /// -Exclude. Asked only when a filter is set: without one, a folder is skipped after its open fails, with the
        /// same result and one less call to the file system for every file.
        /// </summary>
        private bool IsFolderToSkip(string path, bool maybeDirectory)
        {
            return maybeDirectory && (_include != null || _exclude != null) && Directory.Exists(path);
        }

        /// <summary>
        /// Write what a search found: its matches, then a read error, then a terminating exception. A file that had
        /// too many matches to hold is searched again here, writing each match as it is found.
        /// </summary>
        private bool WriteResult(FileResult result, RecordState record)
        {
            if (result.SearchInTurn)
            {
                return SearchFileHere(result.Filename, result.MaybeDirectory, record);
            }

            if (result.Held > 0)
            {
                WriteBatch(result.Matches);
            }

            if (result.Error != null)
            {
                WriteError(result.Error);
            }

            if (result.Fatal != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(result.Fatal).Throw();
            }

            return result.FoundMatch;
        }

        /// <summary>
        /// Write one batch of matches, as FlushTrackerQueue writes its emit queue.
        /// </summary>
        private void WriteBatch(IList<MatchInfo> batch)
        {
            if (Raw)
            {
                foreach (MatchInfo match in batch)
                {
                    WriteObject(match.Line);
                }
            }
            else if (Quiet && !List)
            {
                WriteObject(true);
            }
            else if (List)
            {
                WriteObject(batch[0]);
            }
            else
            {
                foreach (MatchInfo match in batch)
                {
                    WriteObject(match);
                }
            }
        }

        /// <summary>
        /// Workers collect their results. Only the pipeline thread can write matches or start a chunk search.
        /// </summary>
        private FileResult SearchFile(string filename, bool maybeDirectory, RecordState record, bool writeNow, int bufferSize, CancellationToken token)
        {
            var result = new FileResult { Filename = filename, MaybeDirectory = maybeDirectory };
            try
            {
                SearchFileCore(result, record, writeNow, bufferSize, token);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e) when (IsFileReadError(e))
            {
                // A resolved wildcard can include a directory. Avoid a separate check on every successful open.
                if (!(maybeDirectory && (e is IOException or UnauthorizedAccessException) && Directory.Exists(filename)))
                {
                    result.Error = BuildErrorRecord(MatchStringStrings.FileReadError, filename, e.Message, "ProcessingFile", e);
                }
            }
            catch (Exception e)
            {
                result.Fatal = e;
            }

            return result;
        }

        private void SearchFileCore(FileResult result, RecordState record, bool writeNow, int bufferSize, CancellationToken token)
        {
            RecordState hold = writeNow ? null : record;
            IContextTracker tracker;
            using (var stream = new FileStream(result.Filename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan))
            {
                // A pipe must deliver its first line without waiting for a sample. Check seekable
                // files before dispatching chunks, including files reopened on the pipeline thread.
                if (IsBinaryFile(stream))
                {
                    if (SkipBinary || NotMatch)
                    {
                        return;
                    }

                    // Context lines do not apply to byte offsets.
                    tracker = new NoContextTracker();

                    SearchBinary(stream, tracker, result, hold, token);
                }
                else
                {
                    tracker = GetContextTracker();

                    // Preserve the original read boundaries for pipes and for decoders that can throw or expand
                    // invalid bytes. Reading ahead in those cases could block or hide an earlier match.
                    bool readLine = !IsPlainDecoding(Encoding) || !stream.CanSeek;
                    if (!readLine && tracker is NoContextTracker && TrySearchChunks(stream, result, record, writeNow, token))
                    {
                        return;
                    }

                    using StreamReader text = readLine ? new(stream, Encoding) : new(stream, Encoding, true, bufferSize);
                    using var reader = new LineReader(text, readLine, token);
                    SearchLines(reader, tracker, result, hold, _regexPattern);
                }
            }

            // Close the file before publishing a -List or -Quiet result, including a match pending at EOF.
            if (!result.SearchInTurn)
            {
                tracker.TrackEOF();
                EmitMatches(tracker, result, hold);
            }
        }

        private bool IsBinaryFile(FileStream stream)
        {
            return _checkBinary && stream.CanSeek && BinaryFiles.IsBinary(stream.SafeFileHandle, Encoding);
        }

        private bool TrySearchChunks(FileStream stream, FileResult result, RecordState record, bool writeNow, CancellationToken token)
        {
            if (Quiet || List || !ChunkedFile.CanSplit(stream, Encoding, out bool skipBom) || IsReachedThroughLink(result.Filename))
            {
                return false;
            }

            // A worker defers the file until its turn. The pipeline thread can reuse the open handle.
            if (writeNow)
            {
                WriteChunked(result, stream.SafeFileHandle, skipBom, record, token);
            }
            else
            {
                result.SearchInTurn = true;
            }

            return true;
        }

        private void SearchBinary(FileStream stream, IContextTracker tracker, FileResult result, RecordState record, CancellationToken token)
        {
            long length = stream.Length;
            if (record != null && _binarySearcher.NeedsWholeFile(length))
            {
                // Only the pipeline thread should hold a large regex input. Reopen it in file order.
                result.SearchInTurn = true;
                return;
            }

            SafeFileHandle handle = stream.SafeFileHandle;
            foreach (BinaryHit hit in _binarySearcher.Search(handle, length, Quiet || List, token))
            {
                token.ThrowIfCancellationRequested();
                tracker.TrackMatch(BinaryMatchInfo.Create(
                    handle,
                    length,
                    hit,
                    result.Filename,
                    Pattern[hit.Pattern],
                    SimpleMatch ? null : _regexPattern[hit.Pattern],
                    !CaseSensitive,
                    _shouldEmphasize));

                if (Quiet || List)
                {
                    // SearchFileCore emits this match after closing the file.
                    return;
                }

                EmitMatches(tracker, result, record);
                if (result.SearchInTurn)
                {
                    return;
                }
            }
        }

        private ulong SearchLines(LineReader reader, IContextTracker tracker, FileResult result, RecordState record, Regex[] filters, ulong offset = 0)
        {
            bool testInPlace = tracker is NoContextTracker;
            ulong lineNo = 0;
            while (reader.ReadLine(out ReadOnlySpan<char> span))
            {
                lineNo++;
                if (testInPlace && MayMatch(span, filters) == NotMatch)
                {
                    continue;
                }

                string line = span.ToString();
                if (DoMatch(line, out MatchInfo match))
                {
                    match.Path = result.Filename;
                    match.LineNumber = offset + lineNo;
                    tracker.TrackMatch(match);
                }
                else
                {
                    tracker.TrackLine(line);
                }

                if (tracker.EmitQueue.Count > 0)
                {
                    if (Quiet || List)
                    {
                        break;
                    }

                    EmitMatches(tracker, result, record);
                    if (result.SearchInTurn)
                    {
                        break;
                    }
                }
            }

            return lineNo;
        }

        /// <summary>
        /// Keep a bounded window of chunks in flight. Only the pipeline thread writes matches and
        /// converts chunk-local line numbers to file line numbers.
        /// </summary>
        private void WriteChunked(FileResult result, SafeFileHandle file, bool skipBom, RecordState record, CancellationToken token)
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            using var filters = SimpleMatch ? null : new ThreadLocal<Regex[]>(CreateChunkFilters);
            var search = new ChunkSearch(result.Filename, file, skipBom ? Encoding.UTF8 : Encoding, skipBom, record ?? new RecordState(), cancel.Token)
            {
                Filters = filters,
            };

            long start = 0;
            ulong before = 0;
            try
            {
                while (start != ChunkedFile.ToEnd || search.Pending.Count > 0)
                {
                    while (start != ChunkedFile.ToEnd && search.Pending.Count < ChunkThreads * 2)
                    {
                        start = QueueChunk(search, start);
                    }

                    var (from, to, task) = search.Pending.Dequeue();
                    FileResult chunk = task.GetAwaiter().GetResult();
                    if (chunk.SearchInTurn)
                    {
                        // The match limit was reached. Stream this chunk directly with its final offset.
                        chunk = SearchChunk(search, from, to, before);
                    }

                    WriteChunk(chunk, before, search.Held);
                    result.FoundMatch |= chunk.FoundMatch;
                    before += chunk.Lines;
                }
            }
            finally
            {
                // Stop on downstream early exit as well as on a read error. All handles must be
                // closed and all reservations returned before the next file can be processed.
                cancel.Cancel();
                search.WaitForPendingChunks();
            }
        }

        // Regex caches a single runner. Sharing it for every line makes concurrent scans repeatedly
        // allocate new runners. Reuse a set of filters per worker for the lifetime of this file.
        private Regex[] CreateChunkFilters()
        {
            // Case-insensitive regexes bind their culture at construction. Never change that choice.
            if (!ReferenceEquals(_regexCulture, CultureInfo.CurrentCulture))
            {
                return _regexPattern;
            }

            return Array.ConvertAll(_regexPattern, static regex => new Regex(regex.ToString(), regex.Options, regex.MatchTimeout));
        }

        private long QueueChunk(ChunkSearch search, long start)
        {
            search.Token.ThrowIfCancellationRequested();
            long end;
            try
            {
                end = ChunkedFile.NextStart(search.File, start, search.Token);
            }
            catch (Exception e) when (IsFileReadError(e))
            {
                // A failed lookahead must not hide lines before the error. Read to EOF in order.
                end = ChunkedFile.ToEnd;
            }

            ChunkedFile.CountChunk();
            Task<FileResult> task = ChunkWorkers.StartNew(() => SearchChunk(search, start, end), search.Token);
            search.Pending.Enqueue((start, end, task));
            return end;
        }

        private void WriteChunk(FileResult chunk, ulong before, RecordState held)
        {
            if (chunk.Held > 0)
            {
                try
                {
                    foreach (MatchInfo match in chunk.Matches)
                    {
                        match.LineNumber += before;
                    }

                    WriteBatch(chunk.Matches);
                }
                finally
                {
                    held.AddHeld(-chunk.Held);
                }
            }

            if (chunk.Fatal != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(chunk.Fatal).Throw();
            }
        }

        /// <summary>
        /// Workers collect local matches. A retry on the pipeline thread supplies a line offset and
        /// writes each match immediately, so even a very dense chunk uses bounded memory.
        /// </summary>
        private FileResult SearchChunk(ChunkSearch search, long start, long end, ulong? offset = null)
        {
            var chunk = new FileResult { Filename = search.Filename };
            try
            {
                using SafeFileHandle owned = OperatingSystem.IsWindows()
                    ? File.OpenHandle(search.Filename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.SequentialScan)
                    : null;
                long from = start == 0 && search.SkipBom ? 3 : start;
                using var text = new ChunkTextReader(owned ?? search.File, from, end, search.DecodeAs, search.Token);
                using var reader = new LineReader(text, false, search.Token);
                chunk.Lines = SearchLines(
                    reader,
                    new NoContextTracker(),
                    chunk,
                    offset.HasValue ? null : search.Held,
                    search.Filters?.Value,
                    offset.GetValueOrDefault());
            }
            catch (OperationCanceledException)
            {
                search.Held.AddHeld(-chunk.Held);
                throw;
            }
            catch (Exception e)
            {
                // Publish any matches before raising the failure in this chunk's turn.
                chunk.Fatal = e;
            }

            return chunk;
        }

        private void EmitMatches(IContextTracker tracker, FileResult result, RecordState record)
        {
            if (tracker.EmitQueue.Count == 0)
            {
                return;
            }

            result.FoundMatch = true;
            if (record == null)
            {
                FlushTrackerQueue(tracker);
            }
            else
            {
                result.HoldMatches(tracker.EmitQueue, record);
            }
        }

        /// <summary>
        /// The same yes or no answer DoMatchWorker gives for a line when -NotMatch is not set,
        /// computed on the line in place.
        /// </summary>
        private bool MayMatch(ReadOnlySpan<char> line, Regex[] filters)
        {
            if (!SimpleMatch)
            {
                foreach (Regex r in filters)
                {
                    if (r.IsMatch(line))
                    {
                        return true;
                    }
                }

                return false;
            }

            foreach (string pat in Pattern)
            {
                if (_compareInfo.IndexOf(line, pat, _compareOptions) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Emit any objects which have been queued up, and clear the queue.
        /// </summary>
        /// <param name="contextTracker">The context tracker to operate on.</param>
        /// <returns>Whether or not any objects were emitted.</returns>
        private bool FlushTrackerQueue(IContextTracker contextTracker)
        {
            // Do we even have any matches to emit?
            if (contextTracker.EmitQueue.Count < 1)
            {
                return false;
            }

            WriteBatch(contextTracker.EmitQueue);
            contextTracker.EmitQueue.Clear();
            return true;
        }

        /// <summary>
        /// Complete processing. Emits any objects which have been queued up
        /// due to -context tracking.
        /// </summary>
        protected override void EndProcessing()
        {
            // Check for a leftover match that was still tracking context.
            _globalContextTracker.TrackEOF();
            if (!_doneProcessing)
            {
                FlushTrackerQueue(_globalContextTracker);
            }
        }

        private bool DoMatch(string operandString, out MatchInfo matchResult)
        {
            return DoMatchWorker(operandString, null, out matchResult);
        }

        private bool DoMatch(object operand, out MatchInfo matchResult, out string operandString)
        {
            MatchInfo matchInfo = operand as MatchInfo;
            if (matchInfo != null)
            {
                // We're operating in filter mode. Match
                // against the provided MatchInfo's line.
                // If the user has specified context tracking,
                // inform them that it is not allowed in filter
                // mode and disable it. Also, reset the global
                // context tracker used for processing pipeline
                // objects to use the new settings.
                operandString = matchInfo.Line;

                if (_preContext > 0 || _postContext > 0)
                {
                    _preContext = 0;
                    _postContext = 0;
                    _globalContextTracker = new ContextTracker(_preContext, _postContext);
                    WarnFilterContext();
                }
            }
            else
            {
                operandString = (string)LanguagePrimitives.ConvertTo(operand, typeof(string), CultureInfo.InvariantCulture);
            }

            return DoMatchWorker(operandString, matchInfo, out matchResult);
        }

        /// <summary>
        /// Check the operand and see if it matches, if this.quiet is not set, then
        /// return a partially populated MatchInfo object with Line, Pattern, IgnoreCase set.
        /// </summary>
        /// <param name="operandString">The result of converting operand to a string.</param>
        /// <param name="matchInfo">The input object in filter mode.</param>
        /// <param name="matchResult">The match info object - this will be null if this.quiet is set.</param>
        /// <returns>True if the input object matched.</returns>
        private bool DoMatchWorker(string operandString, MatchInfo matchInfo, out MatchInfo matchResult)
        {
            bool gotMatch = false;
            Match[] matches = null;
            int patternIndex = 0;
            matchResult = null;

            List<int> indexes = null;
            List<int> lengths = null;

            bool shouldEmphasize = _shouldEmphasize;

            // If Emphasize is set and VT is supported,
            // the lengths and starting indexes of regex matches
            // need to be passed in to the matchInfo object.
            if (shouldEmphasize)
            {
                indexes = new List<int>();
                lengths = new List<int>();
            }

            if (!SimpleMatch)
            {
                while (patternIndex < Pattern.Length)
                {
                    Regex r = _regexPattern[patternIndex];

                    // Only honor allMatches if notMatch is not set,
                    // since it's a fairly expensive operation and
                    // notMatch takes precedent over allMatch.
                    if (AllMatches && !NotMatch)
                    {
                        MatchCollection mc = r.Matches(operandString);
                        if (mc.Count > 0)
                        {
                            matches = new Match[mc.Count];
                            ((ICollection)mc).CopyTo(matches, 0);

                            if (shouldEmphasize)
                            {
                                foreach (Match match in matches)
                                {
                                    indexes.Add(match.Index);
                                    lengths.Add(match.Length);
                                }
                            }

                            gotMatch = true;
                        }
                    }
                    else
                    {
                        Match match = r.Match(operandString);
                        gotMatch = match.Success;

                        if (match.Success)
                        {
                            if (shouldEmphasize)
                            {
                                indexes.Add(match.Index);
                                lengths.Add(match.Length);
                            }

                            matches = new Match[] { match };
                        }
                    }

                    if (gotMatch)
                    {
                        break;
                    }

                    patternIndex++;
                }
            }
            else
            {
                while (patternIndex < Pattern.Length)
                {
                    string pat = Pattern[patternIndex];

                    int index = _cultureInfoIndexOf(operandString, pat, 0, operandString.Length, _compareOptions);
                    if (index >= 0)
                    {
                        if (shouldEmphasize)
                        {
                            indexes.Add(index);
                            lengths.Add(pat.Length);
                        }

                        gotMatch = true;
                        break;
                    }

                    patternIndex++;
                }
            }

            if (NotMatch)
            {
                gotMatch = !gotMatch;

                // If notMatch was specified with multiple
                // patterns, then *none* of the patterns
                // matched and any pattern could be picked
                // to report in MatchInfo. However, that also
                // means that patternIndex will have been
                // incremented past the end of the pattern array.
                // So reset it to select the first pattern.
                patternIndex = 0;
            }

            if (gotMatch)
            {
                // if we were passed a MatchInfo object as the operand,
                // we're operating in filter mode.
                if (matchInfo != null)
                {
                    // If the original MatchInfo was tracking context,
                    // we need to copy it and disable display context,
                    // since we can't guarantee it will be displayed
                    // correctly when filtered.
                    if (matchInfo.Context != null)
                    {
                        matchResult = matchInfo.Clone();
                        matchResult.Context.DisplayPreContext = Array.Empty<string>();
                        matchResult.Context.DisplayPostContext = Array.Empty<string>();
                    }
                    else
                    {
                        // Otherwise, just pass the object as is.
                        matchResult = matchInfo;
                    }

                    return true;
                }

                // otherwise construct and populate a new MatchInfo object
                matchResult = shouldEmphasize
                    ? new MatchInfo(indexes, lengths)
                    : new MatchInfo();
                matchResult.IgnoreCase = !CaseSensitive;
                matchResult.Line = operandString;
                matchResult.Pattern = Pattern[patternIndex];

                if (_preContext > 0 || _postContext > 0)
                {
                    matchResult.Context = new MatchInfoContext();
                }

                // Matches should be an empty list, rather than null,
                // in the cases of notMatch and simpleMatch.
                matchResult.Matches = matches ?? Array.Empty<Match>();

                return true;
            }

            return false;
        }

        /// <summary>
        /// Get a list or resolved file paths.
        /// </summary>
        /// <param name="filePaths">The filePaths to resolve.</param>
        /// <param name="isLiteralPath">True if the wildcard resolution should not be attempted.</param>
        /// <returns>The resolved (absolute) paths.</returns>
        private List<string> ResolveFilePaths(string[] filePaths, bool isLiteralPath)
        {
            List<string> allPaths = new();

            foreach (string path in filePaths)
            {
                Collection<string> resolvedPaths;
                ProviderInfo provider;
                if (isLiteralPath)
                {
                    resolvedPaths = new Collection<string>();
                    string resolvedPath = SessionState.Path.GetUnresolvedProviderPathFromPSPath(path, out provider, out _);
                    resolvedPaths.Add(resolvedPath);
                }
                else
                {
                    resolvedPaths = GetResolvedProviderPathFromPSPath(path, out provider);
                }

                if (!provider.NameEquals(base.Context.ProviderNames.FileSystem))
                {
                    // "The current provider ({0}) cannot open a file"
                    WriteError(BuildErrorRecord(MatchStringStrings.FileOpenError, provider.FullName, "ProcessingFile", null));
                    continue;
                }

                allPaths.AddRange(resolvedPaths);
            }

            return allPaths;
        }

        private static ErrorRecord BuildErrorRecord(string messageId, string argument, string errorId, Exception innerException)
        {
            return BuildErrorRecord(messageId, new object[] { argument }, errorId, innerException);
        }

        private static ErrorRecord BuildErrorRecord(string messageId, string arg0, string arg1, string errorId, Exception innerException)
        {
            return BuildErrorRecord(messageId, new object[] { arg0, arg1 }, errorId, innerException);
        }

        private static ErrorRecord BuildErrorRecord(string messageId, object[] arguments, string errorId, Exception innerException)
        {
            string fmtedMsg = StringUtil.Format(messageId, arguments);
            ArgumentException e = new(fmtedMsg, innerException);
            return new ErrorRecord(e, errorId, ErrorCategory.InvalidArgument, null);
        }

        private void WarnFilterContext()
        {
            string msg = MatchStringStrings.FilterContextWarning;
            WriteWarning(msg);
        }

        /// <summary>
        /// Magic class that works around the limitations on ToString() for FileInfo.
        /// </summary>
        private sealed class FileinfoToStringAttribute : ArgumentTransformationAttribute
        {
            public override object Transform(EngineIntrinsics engineIntrinsics, object inputData)
            {
                object result = inputData;

                if (result is PSObject mso)
                {
                    result = mso.BaseObject;
                }

                FileInfo fileInfo;

                // Handle an array of elements...
                if (result is IList argList)
                {
                    object[] resultList = new object[argList.Count];

                    for (int i = 0; i < argList.Count; i++)
                    {
                        object element = argList[i];

                        mso = element as PSObject;
                        if (mso != null)
                        {
                            element = mso.BaseObject;
                        }

                        fileInfo = element as FileInfo;
                        resultList[i] = fileInfo?.FullName ?? element;
                    }

                    return resultList;
                }

                // Handle the singleton case...
                fileInfo = result as FileInfo;
                if (fileInfo != null)
                {
                    return fileInfo.FullName;
                }

                return inputData;
            }
        }

        /// <summary>
        /// Check whether the supplied name meets the include/exclude criteria.
        /// That is - it's on the include list if there is one and not on
        /// the exclude list if there was one of those.
        /// </summary>
        /// <param name="filename">The filename to test.</param>
        /// <returns>True if the filename is acceptable.</returns>
        private bool MeetsIncludeExcludeCriteria(string filename)
        {
            bool ok = false;

            // see if the file is on the include list...
            if (_include != null)
            {
                foreach (WildcardPattern patternItem in _include)
                {
                    if (patternItem.IsMatch(filename))
                    {
                        ok = true;
                        break;
                    }
                }
            }
            else
            {
                ok = true;
            }

            if (!ok)
            {
                return false;
            }

            // now see if it's on the exclude list...
            if (_exclude != null)
            {
                foreach (WildcardPattern patternItem in _exclude)
                {
                    if (patternItem.IsMatch(filename))
                    {
                        ok = false;
                        break;
                    }
                }
            }

            return ok;
        }

        /// <summary>
        /// One file of a record, as planned for searching: searched ahead on a worker (Search set), searched in its
        /// turn on the pipeline thread (Search null), left out by -Include/-Exclude, or a filter error to raise in
        /// its turn.
        /// </summary>
        private readonly struct PlannedFile
        {
            public PlannedFile(string name, Task<FileResult> search, bool leftOut, Exception filterError)
            {
                Name = name;
                Search = search;
                LeftOut = leftOut;
                FilterError = filterError;
            }

            public string Name { get; }

            public Task<FileResult> Search { get; }

            public bool LeftOut { get; }

            public Exception FilterError { get; }
        }

        /// <summary>
        /// The state shared by the searches of one input record's files.
        /// </summary>
        private sealed class RecordState
        {
            private int _held;

            /// <summary>Adds to the number of matches held by this record's searches and returns the new total.</summary>
            public int AddHeld(int count) => Interlocked.Add(ref _held, count);
        }

        /// <summary>
        /// The state of one large file's chunked search, shared by its chunk tasks.
        /// </summary>
        private sealed class ChunkSearch
        {
            public ChunkSearch(string filename, SafeFileHandle file, Encoding encoding, bool skipBom, RecordState held, CancellationToken token)
            {
                Filename = filename;
                File = file;
                DecodeAs = encoding;
                SkipBom = skipBom;
                Held = held;
                Token = token;
            }

            public string Filename { get; }

            // Held open for the whole search. On Windows nothing can rename or replace the file meanwhile (it is open
            // without delete sharing), so chunks may open it again by name; elsewhere the chunks read through this
            // handle, since positioned reads on one handle run concurrently there.
            public SafeFileHandle File { get; }

            public Encoding DecodeAs { get; }

            public bool SkipBom { get; }

            // Matches held until they are written, shared with the other searches of the same input record.
            public RecordState Held { get; }

            public CancellationToken Token { get; }

            public ThreadLocal<Regex[]> Filters { get; init; }

            public Queue<(long Start, long End, Task<FileResult> Task)> Pending { get; } = new();

            public void WaitForPendingChunks()
            {
                foreach (var pending in Pending)
                {
                    try
                    {
                        FileResult chunk = pending.Task.GetAwaiter().GetResult();
                        Held.AddHeld(-chunk.Held);
                    }
                    catch (OperationCanceledException)
                    {
                        // A canceled search returns its own reservation.
                    }
                }
            }
        }

        private sealed class FileResult
        {
            public List<MatchInfo> Matches { get; private set; }

            public ErrorRecord Error { get; set; }

            public Exception Fatal { get; set; }

            public bool FoundMatch { get; set; }

            // A large file must wait for its turn. A file or chunk with too many matches must stream.
            public bool SearchInTurn { get; set; }

            public ulong Lines { get; set; }

            public int Held => Matches?.Count ?? 0;

            public string Filename { get; init; }

            public bool MaybeDirectory { get; init; }

            public void HoldMatches(IList<MatchInfo> matches, RecordState record)
            {
                // Workers have no context and -List and -Quiet stop at the first match. All their
                // matches can therefore share one list, allocated only on the first hit.
                int count = Held + matches.Count;
                int recordHeld = record.AddHeld(matches.Count);
                if (count > MaxHeldMatches || recordHeld > MaxHeldMatchesPerRecord)
                {
                    record.AddHeld(-count);
                    Matches = null;
                    SearchInTurn = true;
                    return;
                }

                Matches ??= new List<MatchInfo>();
                Matches.AddRange(matches);
                matches.Clear();
            }
        }

        /// <summary>
        /// Splits text into lines exactly as StreamReader.ReadLine does (a line ends at \r, \n or \r\n; a last
        /// line without an end is returned when it is not empty) without making a string for each line.
        /// The returned span is valid until the next call.
        /// </summary>
        private sealed class LineReader : IDisposable
        {
            private readonly TextReader _reader;
            private readonly bool _readAsBefore;
            private readonly CancellationToken _token;

            // Reused between files; buffers of 85 KB or more go to the large-object heap, which only a full
            // collection frees, and one per file made the search several times slower.
            private char[] _buffer;

            private int _start;
            private int _end;
            private bool _eof;
            private int _linesSinceCheck;

            /// <param name="reader">The text to split.</param>
            /// <param name="readAsBefore">Read with TextReader.ReadLine, line by line, as the original loop did.</param>
            /// <param name="token">Checked on every read, so a stopped search ends promptly.</param>
            public LineReader(TextReader reader, bool readAsBefore, CancellationToken token)
            {
                _reader = reader;
                _readAsBefore = readAsBefore;
                _token = token;
                if (!readAsBefore)
                {
                    _buffer = System.Buffers.ArrayPool<char>.Shared.Rent(16 * 1024);
                }
            }

            public void Dispose()
            {
                char[] buffer = _buffer;
                _buffer = null;
                if (buffer != null)
                {
                    System.Buffers.ArrayPool<char>.Shared.Return(buffer);
                }
            }

            public bool ReadLine(out ReadOnlySpan<char> line)
            {
                if (_readAsBefore)
                {
                    if (++_linesSinceCheck == 1024)
                    {
                        _linesSinceCheck = 0;
                        _token.ThrowIfCancellationRequested();
                    }

                    string text = _reader.ReadLine();
                    line = text;
                    return text != null;
                }

                // Characters after _start already looked at and known not to hold a line end.
                int scanned = 0;
                while (true)
                {
                    int i = _buffer.AsSpan(_start + scanned, _end - _start - scanned).IndexOfAny('\r', '\n');
                    if (i >= 0)
                    {
                        int pos = _start + scanned + i;
                        if (_buffer[pos] == '\r' && pos + 1 == _end && !_eof)
                        {
                            // A \r at the end of what has been read: the next character decides whether it is \r\n.
                            scanned = pos - _start;
                            Fill();
                            continue;
                        }

                        line = _buffer.AsSpan(_start, pos - _start);
                        int next = pos + 1;
                        if (_buffer[pos] == '\r' && next < _end && _buffer[next] == '\n')
                        {
                            next++;
                        }

                        _start = next;
                        return true;
                    }

                    scanned = _end - _start;
                    if (_eof || !Fill())
                    {
                        if (_end > _start)
                        {
                            line = _buffer.AsSpan(_start, _end - _start);
                            _start = _end;
                            return true;
                        }

                        line = default;
                        return false;
                    }
                }
            }

            // Moves unread text to the front, grows the buffer when one line fills it, and reads more.
            private bool Fill()
            {
                _token.ThrowIfCancellationRequested();
                if (_start > 0)
                {
                    Array.Copy(_buffer, _start, _buffer, 0, _end - _start);
                    _end -= _start;
                    _start = 0;
                }

                if (_end == _buffer.Length)
                {
                    // One line fills the buffer: take a larger one from the pool.
                    // Doubling past Array.MaxLength would overflow; a line longer than that cannot be held as before.
                    if (_buffer.Length >= Array.MaxLength)
                    {
                        throw new OutOfMemoryException();
                    }

                    char[] larger = System.Buffers.ArrayPool<char>.Shared.Rent((int)Math.Min((long)_buffer.Length * 2, Array.MaxLength));
                    Array.Copy(_buffer, larger, _end);
                    System.Buffers.ArrayPool<char>.Shared.Return(_buffer);
                    _buffer = larger;
                }

                int n = _reader.Read(_buffer, _end, _buffer.Length - _end);
                if (n == 0)
                {
                    _eof = true;
                    return false;
                }

                _end += n;
                return true;
            }
        }
    }

    /// <summary>
    /// Get list of valid culture names for ValidateSet attribute.
    /// </summary>
    public class ValidateMatchStringCultureNamesGenerator : IValidateSetValuesGenerator
    {
        string[] IValidateSetValuesGenerator.GetValidValues()
        {
            var cultures = CultureInfo.GetCultures(CultureTypes.AllCultures);
            var result = new List<string>(cultures.Length + 3);
            result.Add(SelectStringCommand.OrdinalCultureName);
            result.Add(SelectStringCommand.InvariantCultureName);
            result.Add(SelectStringCommand.CurrentCultureName);
            foreach (var cultureInfo in cultures)
            {
                result.Add(cultureInfo.Name);
            }

            return result.ToArray();
        }
    }
}
