// Host-side raw event trigger. All arrays are reserved before the board is
// armed; no missing samples are spliced into a result.
using System;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class LogicEventCollector
    {
        private readonly LogicEventWindow _condition;
        private readonly ushort[] _record, _pre, _auto;
        private readonly int _preLimit;
        private int _preCount, _preWrite, _autoCount, _autoWrite, _filled;
        private long _next;
        public bool Triggered { get; private set; }
        public bool Complete { get; private set; }
        public bool EndMissing { get; private set; }
        public bool Interrupted { get; private set; }
        public int TriggerSampleIndex { get; private set; }
        public int EndSampleIndex { get; private set; }
        public ulong ReportedDroppedSamples { get; private set; }

        public LogicEventCollector(int depth, int preSamples, LogicEventSequence start,
            LogicEventSequence end, bool autoRollover)
        {
            if (depth < 1) throw new ArgumentOutOfRangeException("depth");
            if (preSamples < 0 || preSamples >= depth) throw new ArgumentOutOfRangeException("preSamples");
            _condition = new LogicEventWindow(start, end);
            _record = new ushort[depth];
            _preLimit = preSamples;
            _pre = new ushort[Math.Max(1, preSamples)];
            _auto = autoRollover ? new ushort[depth] : null;
            TriggerSampleIndex = EndSampleIndex = -1;
        }

        public void Append(ushort[] words, uint droppedSamples)
        {
            if (Complete || Interrupted || EndMissing) return;
            if (droppedSamples != 0)
            {
                ReportedDroppedSamples += droppedSamples;
                _next += droppedSamples;
                if (Triggered)
                {
                    Interrupted = true;
                    return;
                }
                _condition.Reset();
                _preCount = _preWrite = _autoCount = _autoWrite = 0;
            }
            if (words == null) return;
            for (int i = 0; i < words.Length; i++, _next++)
            {
                ushort word = words[i];
                _condition.Feed(_next, word);
                if (!Triggered)
                {
                    if (_auto != null)
                    {
                        _auto[_autoWrite] = word;
                        _autoWrite = (_autoWrite + 1) % _auto.Length;
                        if (_autoCount < _auto.Length) _autoCount++;
                    }
                    if (_condition.StartIndex == _next)
                    {
                        Triggered = true;
                        int keep = _preCount;
                        TriggerSampleIndex = keep;
                        int start = (_preWrite - keep + _pre.Length) % _pre.Length;
                        for (int p = 0; p < keep; p++)
                            _record[p] = _pre[(start + p) % _pre.Length];
                        _record[keep] = word;
                        _filled = keep + 1;
                    }
                    else if (_preLimit > 0)
                    {
                        _pre[_preWrite] = word;
                        _preWrite = (_preWrite + 1) % _pre.Length;
                        if (_preCount < _preLimit) _preCount++;
                    }
                }
                else
                {
                    _record[_filled++] = word;
                    if (_condition.EndIndex == _next) EndSampleIndex = _filled - 1;
                }
                if (EndSampleIndex >= 0 || (Triggered && _filled == _record.Length))
                {
                    EndMissing = _condition.HasEndCondition && EndSampleIndex < 0;
                    Complete = !EndMissing;
                    return;
                }
            }
        }

        public ushort[] TriggeredWords()
        {
            if (!Complete) return new ushort[0];
            if (_filled == _record.Length) return _record;
            var answer = new ushort[_filled];
            Array.Copy(_record, answer, _filled);
            return answer;
        }

        public ushort[] AutoTail()
        {
            if (_autoCount == 0) return new ushort[0];
            var answer = new ushort[_autoCount];
            int start = (_autoWrite - _autoCount + _auto.Length) % _auto.Length;
            for (int i = 0; i < answer.Length; i++) answer[i] = _auto[(start + i) % _auto.Length];
            return answer;
        }
    }
}
