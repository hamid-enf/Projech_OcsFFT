// ENF OcsFFT — raw digital event-sequence trigger.
// D0=010 means observed levels 0, then 1, then 0 on D0. Repeated
// samples of the same level are ONE event; a reported gap resets history.
// This is a HOST condition, not an STM32 hardware trigger.
using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class LogicEventSequence
    {
        private readonly byte[] _states;
        private readonly int[] _prefix;
        private int _matched;
        private bool _hasPrevious;
        private byte _previous;
        public int Lane { get; private set; }

        public LogicEventSequence(int lane, string states, int laneCount)
        {
            if (laneCount < 1 || laneCount > LogicCapture.MaxLanes || lane < 0 || lane >= laneCount)
                throw new ArgumentOutOfRangeException("lane", "The requested lane is not present in this capture.");
            if (string.IsNullOrEmpty(states) || states.Length > 128)
                throw new ArgumentException("Use 1..128 level events (0 and 1).", "states");
            Lane = lane;
            _states = new byte[states.Length];
            _prefix = new int[states.Length];
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i] != '0' && states[i] != '1')
                    throw new ArgumentException("Only 0 and 1 are raw level events.", "states");
                _states[i] = (byte)(states[i] - '0');
                if (i > 0 && _states[i] == _states[i - 1])
                    throw new ArgumentException("Adjacent identical levels are one event, not two; use a transition or a decoded-byte condition.", "states");
                int k = i == 0 ? 0 : _prefix[i - 1];
                while (k > 0 && _states[k] != _states[i]) k = _prefix[k - 1];
                if (i > 0 && _states[k] == _states[i]) k++;
                _prefix[i] = k;
            }
        }

        public static LogicEventSequence Parse(string input, int laneCount)
        {
            string text = (input ?? "").Trim();
            if (text.Length < 4 || (text[0] != 'D' && text[0] != 'd'))
                throw new ArgumentException("Raw event format is D0=010 (channel, then changing levels).", "input");
            int separator = text.IndexOf('=');
            if (separator < 2 || separator == text.Length - 1)
                throw new ArgumentException("Raw event format is D0=010.", "input");
            int lane;
            if (!int.TryParse(text.Substring(1, separator - 1), NumberStyles.None,
                    CultureInfo.InvariantCulture, out lane))
                throw new ArgumentException("Raw event channel must be a number, for example D0.", "input");
            return new LogicEventSequence(lane, text.Substring(separator + 1), laneCount);
        }

        public void Reset()
        {
            _matched = 0;
            _hasPrevious = false;
            _previous = 0;
        }

        /// <summary>Seed the first level after a start event without allowing
        /// the end condition to fire on the very same sample.</summary>
        public void Seed(uint word)
        {
            Reset();
            _previous = (byte)((word >> Lane) & 1u);
            _hasPrevious = true;
        }

        /// <summary>Return the absolute sample index that completes the pattern,
        /// or -1. A true seam means samples were missing BEFORE this word.</summary>
        public long Feed(long index, uint word, bool seam = false)
        {
            if (index < 0) throw new ArgumentOutOfRangeException("index");
            if (seam) Reset();
            byte state = (byte)((word >> Lane) & 1u);
            if (_hasPrevious && state == _previous) return -1;
            _hasPrevious = true;
            _previous = state;
            while (_matched > 0 && _states[_matched] != state)
                _matched = _prefix[_matched - 1];
            if (_states[_matched] == state) _matched++;
            if (_matched != _states.Length) return -1;
            _matched = _prefix[_matched - 1]; // overlapping occurrences remain observable
            return index;
        }
    }

    /// <summary>Independent start/end raw event conditions. An in-range gap
    /// invalidates that window; the caller must refuse it, not stitch it.</summary>
    public sealed class LogicEventWindow
    {
        private readonly LogicEventSequence _start, _end;
        public long StartIndex { get; private set; }
        public long EndIndex { get; private set; }
        public bool Interrupted { get; private set; }
        public bool HasEndCondition { get { return _end != null; } }
        public bool Complete { get { return StartIndex >= 0 && (!HasEndCondition || EndIndex >= 0); } }

        public LogicEventWindow(LogicEventSequence start, LogicEventSequence end = null)
        {
            if (start == null) throw new ArgumentNullException("start");
            _start = start;
            _end = end;
            Reset();
        }

        public void Reset()
        {
            StartIndex = EndIndex = -1;
            Interrupted = false;
            _start.Reset();
            if (_end != null) _end.Reset();
        }

        public void Feed(long index, uint word, bool seam = false)
        {
            if (seam && StartIndex >= 0 && EndIndex < 0)
            {
                Interrupted = true;
                StartIndex = -1;
                _start.Reset();
                if (_end != null) _end.Reset();
            }
            if (Complete || Interrupted) return;
            if (StartIndex < 0)
            {
                if (_start.Feed(index, word, seam) >= 0)
                {
                    StartIndex = index;
                    if (_end != null) _end.Seed(word);
                }
            }
            else if (_end != null && _end.Feed(index, word, seam) >= 0)
            {
                EndIndex = index;
            }
        }
    }
}
