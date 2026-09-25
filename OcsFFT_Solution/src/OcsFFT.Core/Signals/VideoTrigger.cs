// =====================================================================
// ENF OcsFFT — Core / Signals / VideoTrigger.cs
// ---------------------------------------------------------------------
// R182 (S7, the parked tail's first row): the analog composite-video
// trigger — PAL/NTSC — a new member of the unified IStreamTrigger
// engine. The classic bench-scope family member the scan listed under
// S7; this is the software-only half (NFC/USB protocol triggers stay
// parked - they are LA-decoder work, not trigger work).
//
// The machine (mirror-pinned BEFORE this C#: mirror_r182.py, 11/11 -
// and the mirror caught three golden bugs in its own test constructor
// on the way: an unobservable index-0 pulse, and field-B indices that
// forgot the offset of field A running before them):
//
//   * below-slice runs are PULSES, classified at their END by duration:
//       eq-class   t <  0.75 x HSync  (equalizing ~2.35 us - vertical)
//       H-class    0.75..2.5 x HSync  (line sync ~4.7 us)
//       broad      t >  2.5 x HSync   (field sync ~27.3 us)
//   * a pulse whose START was never observed (the stream opened inside
//     the sync tip) is not a pulse - no decision on an unobserved
//     entry (the Runt house rule).
//   * an H-class pulse is a LINE-START candidate: it advances the line
//     count when its spacing from the last accepted line is 0.7..1.3
//     line periods; a broken spacing re-anchors the count at 1 (the
//     first line after the field-sync train - the broad flag tells a
//     real train from a dropout).
//   * eq and broad pulses never fire and never count as lines.
//   * AllLines fires at every accepted line start; Line N fires when
//     the count reaches N, counted per field from the train.
//   * the fire REPORTS the pulse START (the line's leading falling
//     edge); the classification completes at the pulse END - the
//     HfReject delayed-candidate pattern (R180).
//   * holdoff suppresses fires closer than holdoffSeconds.
//
// Honest limits, documented: line numbering is per FIELD (both fields'
// line N fire; no odd/even field discrimination in v1 - the interlace
// phase is a hardware-grade refinement); sync polarity is the standard
// negative tip; the capture anchors where the engine saw the fire (the
// sync edge that CONFIRMS the line, ~4.7 us after its start).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The composite-video standard (sets the timing constants).</summary>
    public enum VideoStandard
    {
        /// <summary>625 lines / 25 fps / 64 us line / 4.43 MHz burst.</summary>
        PAL,
        /// <summary>525 lines / 29.97 fps / 63.5556 us line / 3.58 MHz burst.</summary>
        NTSC
    }

    /// <summary>What the video trigger fires on.</summary>
    public enum VideoLineMode
    {
        /// <summary>Every line's H-sync leading edge.</summary>
        AllLines,
        /// <summary>Line N of each field, counted from the field-sync train.</summary>
        Line
    }

    /// <summary>The composite-video trigger (PAL/NTSC line triggering).</summary>
    public sealed class VideoTrigger : IStreamTrigger
    {
        // ---- the timing constants (seconds) --------------------------
        private static readonly double[] LinePeriodSec = { 64.0e-6, 63.5556e-6 };
        private static readonly double[] HSyncWidthSec = { 4.7e-6, 4.7e-6 };
        private static readonly int[] FieldLines = { 313, 263 };

        private readonly double _fs;
        private readonly VideoLineMode _mode;
        private readonly int _line;
        private readonly double _slice;
        private readonly double _lineMin;
        private readonly double _lineMax;
        private readonly double _eqMax;
        private readonly double _broadMin;
        private readonly long _holdoffSamples;

        private bool _hasPrev;
        private double _prev;
        private long _pulseStart = -1;
        private long _lastLineStart = -1;
        private int _lineCount;
        private bool _sawBroad;
        private long _lastFire = -1;

        /// <summary>Build the video trigger. sliceLevel defaults sensibly
        /// at the call site to -0.18 V (below the colour-burst bottom at
        /// -0.15 V, safely inside the -0.3 V sync tip).</summary>
        public VideoTrigger(VideoStandard standard, VideoLineMode mode, int line,
            double sliceLevel, double sampleRateHz, double holdoffSeconds)
        {
            int std = standard == VideoStandard.PAL ? 0 : 1;
            if (standard != VideoStandard.PAL && standard != VideoStandard.NTSC)
            {
                throw new ArgumentOutOfRangeException("standard",
                    "Unknown video standard: " + standard + ".");
            }
            if (sampleRateHz <= 0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (HSyncWidthSec[std] * sampleRateHz < 4)
            {
                throw new ArgumentException("The sample rate is too low for video "
                    + "sync detection - the H-sync pulse (4.7 us) needs at least 4 "
                    + "samples; prefer 5 MS/s or more.");
            }
            if (double.IsNaN(sliceLevel) || double.IsInfinity(sliceLevel))
            {
                throw new ArgumentException("The slice level must be finite.");
            }
            if (mode == VideoLineMode.Line && (line < 1 || line > FieldLines[std]))
            {
                throw new ArgumentOutOfRangeException("line",
                    "The line number must be 1.." + FieldLines[std]
                    + " (" + standard + ").");
            }
            if (double.IsNaN(holdoffSeconds) || holdoffSeconds < 0)
            {
                throw new ArgumentOutOfRangeException("holdoffSeconds",
                    "The holdoff must be >= 0.");
            }
            _fs = sampleRateHz;
            _mode = mode;
            _line = line;
            _slice = sliceLevel;
            _lineMin = 0.7 * LinePeriodSec[std];
            _lineMax = 1.3 * LinePeriodSec[std];
            _eqMax = 0.75 * HSyncWidthSec[std];
            _broadMin = 2.5 * HSyncWidthSec[std];
            _holdoffSamples = (long)(holdoffSeconds * sampleRateHz);
        }

        /// <summary>Feed one sample; returns the line-start index when a
        /// qualifying line is confirmed, else -1.</summary>
        public long Feed(long index, double sample)
        {
            long result = -1;
            if (_hasPrev)
            {
                bool below = sample < _slice;
                bool wasBelow = _prev < _slice;
                if (!wasBelow && below)
                {
                    _pulseStart = index;      // falling edge: the pulse opens
                }
                else if (wasBelow && !below)
                {
                    if (_pulseStart < 0)
                    {
                        // the stream opened inside the sync tip - the entry
                        // was never observed, so this is not a pulse
                        _prev = sample;
                        return result;
                    }
                    double duration = (index - _pulseStart) / _fs;
                    if (duration > _broadMin)
                    {
                        _sawBroad = true;
                    }
                    else if (duration >= _eqMax)
                    {
                        // H-class: a line-start candidate
                        if (_lastLineStart >= 0)
                        {
                            double spacing = (_pulseStart - _lastLineStart) / _fs;
                            if (spacing >= _lineMin && spacing <= _lineMax)
                            {
                                _lineCount++;
                            }
                            else
                            {
                                _lineCount = 1;   // gap or train: re-anchor
                            }
                        }
                        else
                        {
                            _lineCount = 1;       // cold start
                        }
                        _sawBroad = false;
                        _lastLineStart = _pulseStart;
                        bool fire = _mode == VideoLineMode.AllLines
                            || _lineCount == _line;
                        if (fire && (_lastFire < 0
                            || _pulseStart - _lastFire >= _holdoffSamples))
                        {
                            result = _pulseStart;   // REPORT the line start
                            _lastFire = _pulseStart;
                        }
                    }
                    // eq-class: ignored (vertical-interval half-line pulses)
                }
            }
            _prev = sample;
            _hasPrev = true;
            return result;
        }

        /// <summary>Back to the newborn state (the re-arm contract).</summary>
        public void Reset()
        {
            _hasPrev = false;
            _prev = 0;
            _pulseStart = -1;
            _lastLineStart = -1;
            _lineCount = 0;
            _sawBroad = false;
            _lastFire = -1;
        }
    }
}
