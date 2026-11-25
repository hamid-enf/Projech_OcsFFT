// =====================================================================
// ENF OcsFFT — Core / Signals / LogicTriggeredCollector.cs
// ---------------------------------------------------------------------
// A bounded, streaming logic-trigger window. The caller supplies the
// reported number of samples lost BEFORE each chunk, including an empty
// chunk. A gap is never an observed transition or pre-trigger history.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Collect one triggered digital window, or an Auto-mode tail.
    /// This class has one owner; callers synchronize it with their reader.</summary>
    public sealed class LogicTriggeredCollector
    {
        private readonly int _depth;
        private readonly int _preSamples;
        private readonly uint _mustOne, _mustZero, _riseMask, _fallMask, _eitherMask;
        private readonly ushort[] _preRing;
        private readonly ushort[] _autoRing;
        private int _preWrite, _preCount, _autoWrite, _autoCount;
        private ushort[] _triggeredWords;
        private readonly ushort[] _reservedWindow;
        private int _filled;
        private bool _hasPrevious;
        private uint _previous;

        public LogicTriggeredCollector(int depth, int preSamples, LogicPattern pattern, bool autoRollover,
            bool reserveWindowBeforeArm = false)
        {
            if (depth < 1) throw new ArgumentOutOfRangeException("depth");
            if (pattern == null) throw new ArgumentNullException("pattern");
            if (pattern.IsEmpty) throw new ArgumentException("A trigger pattern needs at least one qualifier.", "pattern");
            _depth = depth;
            _preSamples = Math.Max(0, Math.Min(preSamples, depth - 1));
            _preRing = new ushort[Math.Max(1, _preSamples)];
            _autoRing = autoRollover ? new ushort[depth] : null;
            // At high rates the first match cannot pause DMA consumption to
            // allocate/zero a multi-megabyte window; reserve it before ARM.
            _reservedWindow = reserveWindowBeforeArm ? new ushort[depth] : null;
            LogicTrigger.CompileMasks(pattern, LogicCapture.MaxLanes,
                out _mustOne, out _mustZero, out _riseMask, out _fallMask, out _eitherMask);
            TriggerSampleIndex = -1;
        }

        public bool Triggered { get { return _triggeredWords != null; } }
        public bool Complete { get { return Triggered && _filled == _depth; } }
        public bool InterruptedAfterTrigger { get; private set; }
        public int TriggerSampleIndex { get; private set; }
        public int TriggeredSampleCount { get { return _filled; } }
        public ulong ReportedDroppedSamples { get; private set; }

        /// <summary>Add one stream chunk. A nonzero dropped count marks a gap
        /// immediately before this chunk; empty gap reports are significant.
        /// After a gap during an already-triggered window, no more samples are
        /// accepted because joining them would make a false contiguous record.</summary>
        public void Append(ushort[] words, uint droppedSamples)
        {
            if (Complete || InterruptedAfterTrigger) return;
            if (droppedSamples > 0)
            {
                ReportedDroppedSamples += droppedSamples;
                if (Triggered)
                {
                    InterruptedAfterTrigger = true;
                    return;
                }
                // The prior level, pre-trigger ring and Auto tail all belong
                // to the old segment. Neither an edge nor a window crosses it.
                _hasPrevious = false;
                _previous = 0;
                _preWrite = _preCount = 0;
                _autoWrite = _autoCount = 0;
            }
            if (words == null) return;

            for (int i = 0; i < words.Length; i++)
            {
                ushort word = words[i];
                if (!Triggered && _autoRing != null)
                {
                    _autoRing[_autoWrite] = word;
                    _autoWrite = (_autoWrite + 1) % _autoRing.Length;
                    if (_autoCount < _autoRing.Length) _autoCount++;
                }

                if (!Triggered)
                {
                    // Keep the existing streaming contract: when pre > 0,
                    // at least one real pre-sample is required, not the full
                    // requested pre-count. The returned index says how many.
                    bool canTrigger = _preSamples == 0 || _preCount > 0;
                    if (canTrigger && LogicTrigger.MatchesCompiled(_previous, word, _hasPrevious,
                        _mustOne, _mustZero, _riseMask, _fallMask, _eitherMask))
                    {
                        int keep = Math.Min(_preSamples, _preCount);
                        _triggeredWords = _reservedWindow ?? new ushort[_depth];
                        int start = (_preWrite - keep + _preRing.Length) % _preRing.Length;
                        for (int p = 0; p < keep; p++)
                            _triggeredWords[p] = _preRing[(start + p) % _preRing.Length];
                        TriggerSampleIndex = keep;
                        _triggeredWords[keep] = word;
                        _filled = keep + 1;
                    }
                    else if (_preSamples > 0)
                    {
                        _preRing[_preWrite] = word;
                        _preWrite = (_preWrite + 1) % _preRing.Length;
                        if (_preCount < _preSamples) _preCount++;
                    }
                }
                else
                {
                    _triggeredWords[_filled++] = word;
                }
                _previous = word;
                _hasPrevious = true;
                if (Complete) return;
            }
        }

        /// <summary>Return the collected triggered samples after the caller
        /// has stopped appending. A partial result is not a complete window.</summary>
        public ushort[] TriggeredWords()
        {
            if (!Triggered) return new ushort[0];
            if (_filled == _triggeredWords.Length) return _triggeredWords;
            var words = new ushort[_filled];
            Array.Copy(_triggeredWords, words, _filled);
            return words;
        }

        /// <summary>The latest post-gap Auto tail; empty when Auto is disabled.</summary>
        public ushort[] AutoTail()
        {
            if (_autoRing == null || _autoCount == 0) return new ushort[0];
            var words = new ushort[_autoCount];
            int start = (_autoWrite - _autoCount + _autoRing.Length) % _autoRing.Length;
            for (int i = 0; i < words.Length; i++) words[i] = _autoRing[(start + i) % _autoRing.Length];
            return words;
        }
    }
}
