// =====================================================================
// ENF OcsFFT — Core / Ui / KnobModel.cs
// ---------------------------------------------------------------------------
// Stage 7.0: the pure logic behind the KNOB control (the bench-instrument
// face-lift). A knob walks a fixed LADDER of values (the scope's 1-2-5
// decades): coarse steps snap rung to rung, fine steps move a tenth of
// the local span, extremes clamp (a bench knob never wraps).
//
// All semantics were verified by the Python mirror (mirror70) BEFORE this
// file existed — including the float subtlety that rungs must be built by
// ONE correctly-rounded operation (m / 10^-e) so they equal the doubles
// of the plain literals (5e-6), never 5 * 10^-6 = 4.999...e-6.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Ui
{
    /// <summary>
    /// An immutable, strictly ascending ladder of positive values (the knob's
    /// detents), e.g. the 1-2-5 scope decades 1 µs .. 1 s (19 rungs).
    /// </summary>
    public sealed class KnobLadder
    {
        private readonly double[] _values;

        /// <summary>Validate and freeze an ascending rung list (>= 2 rungs, positive, finite).</summary>
        public KnobLadder(double[] ascendingValues)
        {
            if (ascendingValues == null || ascendingValues.Length < 2)
            {
                throw new ArgumentException("A knob ladder needs at least two rungs.");
            }
            double previous = double.NegativeInfinity;
            foreach (double v in ascendingValues)
            {
                if (double.IsNaN(v) || double.IsInfinity(v) || v <= 0)
                {
                    throw new ArgumentException("Ladder rungs must be positive, finite numbers.");
                }
                if (v <= previous)
                {
                    throw new ArgumentException("Ladder rungs must be strictly ascending.");
                }
                previous = v;
            }
            _values = (double[])ascendingValues.Clone();
        }

        /// <summary>Number of rungs.</summary>
        public int Count { get { return _values.Length; } }

        /// <summary>The rung value at an index.</summary>
        public double ValueAt(int index)
        {
            if (index < 0 || index >= _values.Length)
            {
                throw new ArgumentOutOfRangeException("index");
            }
            return _values[index];
        }

        /// <summary>Index of the nearest rung; a TRUE tie keeps the earlier rung.</summary>
        public int NearestIndex(double value)
        {
            int best = 0;
            double bestDelta = double.MaxValue;
            for (int i = 0; i < _values.Length; i++)
            {
                double delta = Math.Abs(_values[i] - value);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Smallest rung strictly above the value; the top rung when none.</summary>
        public double NearestAbove(double value)
        {
            foreach (double v in _values)
            {
                if (v > value) return v;
            }
            return _values[_values.Length - 1];
        }

        /// <summary>Largest rung strictly below the value; the bottom rung when none.</summary>
        public double NearestBelow(double value)
        {
            for (int i = _values.Length - 1; i >= 0; i--)
            {
                if (_values[i] < value) return _values[i];
            }
            return _values[0];
        }

        /// <summary>
        /// The classic scope ladder: mantissas 1-2-5 across the decades from
        /// minimum to maximum (inclusive), e.g. (1e-6, 1.0) -> 19 rungs.
        /// </summary>
        public static KnobLadder FromSequence125(double minimum, double maximum)
        {
            if (double.IsNaN(minimum) || double.IsNaN(maximum) || minimum <= 0 || maximum <= minimum)
            {
                throw new ArgumentException("Sequence bounds must satisfy 0 < minimum < maximum.");
            }
            var rungs = new List<double>();
            int exponent = (int)Math.Floor(Math.Log10(minimum));
            while (Math.Pow(10.0, exponent) > minimum * (1 + 1e-9))
            {
                exponent--;
            }
            while (true)
            {
                bool done = false;
                foreach (double mantissa in new[] { 1.0, 2.0, 5.0 })
                {
                    // ONE correctly-rounded operation per rung: division for
                    // negative decades, multiplication for positive — the
                    // result equals the double of the literal "mantissa e
                    // exponent" exactly (mirror-verified).
                    double v = exponent < 0
                        ? mantissa / Math.Pow(10.0, -exponent)
                        : mantissa * Math.Pow(10.0, exponent);
                    if (v > maximum * (1 + 1e-9))
                    {
                        done = true;
                        break;
                    }
                    if (v >= minimum * (1 - 1e-9))
                    {
                        rungs.Add(v);
                    }
                }
                if (done) break;
                exponent++;
                if (exponent > 40) throw new InvalidOperationException("Unreachable decade.");
            }
            return new KnobLadder(rungs.ToArray());
        }
    }

    /// <summary>
    /// The knob's value + stepping behaviour: coarse snaps rung to rung,
    /// fine moves a tenth of the local span, extremes clamp (no wrap).
    /// </summary>
    public sealed class KnobValue
    {
        private readonly KnobLadder _ladder;
        private double _value;

        public KnobValue(KnobLadder ladder, double initial)
        {
            if (ladder == null) throw new ArgumentNullException("ladder");
            _ladder = ladder;
            _value = Clamp(initial);
        }

        /// <summary>The current value (always on/inside the ladder's span).</summary>
        public double Value { get { return _value; } }

        public double Minimum { get { return _ladder.ValueAt(0); } }
        public double Maximum { get { return _ladder.ValueAt(_ladder.Count - 1); } }
        public bool AtMinimum { get { return _value <= Minimum; } }
        public bool AtMaximum { get { return _value >= Maximum; } }
        public KnobLadder Ladder { get { return _ladder; } }

        /// <summary>Index of the nearest rung (for tick/detent display).</summary>
        public int NearestIndex()
        {
            return _ladder.NearestIndex(_value);
        }

        /// <summary>Snap to the next rung above; no-op at the top.</summary>
        public void CoarseUp()
        {
            _value = _ladder.NearestAbove(_value);
        }

        /// <summary>Snap to the next rung below; no-op at the bottom.</summary>
        public void CoarseDown()
        {
            _value = _ladder.NearestBelow(_value);
        }

        /// <summary>Move a tenth of the local rung span upward; no-op at the top.</summary>
        public void FineUp()
        {
            if (AtMaximum) return;
            double step = 0.1 * (_ladder.NearestAbove(_value) - _ladder.NearestBelow(_value));
            _value = Math.Min(_ladder.NearestAbove(_value), _value + step);
        }

        /// <summary>Move a tenth of the local rung span downward; no-op at the bottom.</summary>
        public void FineDown()
        {
            if (AtMinimum) return;
            double step = 0.1 * (_ladder.NearestAbove(_value) - _ladder.NearestBelow(_value));
            _value = Math.Max(_ladder.NearestBelow(_value), _value - step);
        }

        /// <summary>Set an arbitrary value, clamped to the ladder's span; non-finite input is ignored.</summary>
        public void SetValue(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            _value = Clamp(value);
        }

        private double Clamp(double value)
        {
            if (value < Minimum) return Minimum;
            if (value > Maximum) return Maximum;
            return value;
        }
    }

    /// <summary>Engineering-notation formatting for knob readouts (G M k _ m µ n p).</summary>
    public static class KnobFormat
    {
        /// <summary>Format a value with an SI prefix, e.g. (2e-4, "s") -> "200 µs".</summary>
        public static string Engineering(double value, string unit)
        {
            if (unit == null) unit = "";
            if (value == 0.0) return "0 " + unit;
            string sign = value < 0 ? "-" : "";
            double magnitude = Math.Abs(value);
            double[] factors = { 1e9, 1e6, 1e3, 1.0, 1e-3, 1e-6, 1e-9, 1e-12 };
            string[] prefixes = { "G", "M", "k", "", "m", "µ", "n", "p" };
            double factor = 1e-12;
            string prefix = "p";
            for (int i = 0; i < factors.Length; i++)
            {
                if (magnitude >= factors[i])
                {
                    factor = factors[i];
                    prefix = prefixes[i];
                    break;
                }
            }
            double scaled = magnitude / factor;
            string text = scaled < 10
                ? scaled.ToString("F4", CultureInfo.InvariantCulture)
                : scaled < 100
                    ? scaled.ToString("F3", CultureInfo.InvariantCulture)
                    : scaled.ToString("F2", CultureInfo.InvariantCulture);
            text = text.TrimEnd('0').TrimEnd('.');
            return sign + text + " " + (prefix.Length > 0 ? prefix + unit : unit);
        }
    }

    /// <summary>
    /// R294c (HIS CRASH): THE TRACK MAPPING FOR A SLIDER, AS A PURE FUNCTION.
    ///
    /// This maths lived inside SimulatorWindow as two private statics, which is
    /// why it crashed in his hands and could not be tested: a logarithmic track
    /// whose range starts at 0 calls Math.Log(0) = -Infinity and hands it to
    /// Slider.Value, and WPF rejects that with
    ///
    ///     '-∞' is not a valid value for property 'Value'
    ///
    /// which reached him as "An unexpected error occurred" the moment he opened
    /// the simulation board. A private static in a Window is unfalsifiable by any
    /// self-test; a pure function in Core is not, so the mapping lives here now and
    /// the window calls it.
    ///
    /// The rule that removes the whole class of bug: a logarithm has NO ZERO, so a
    /// range that includes zero is not a log range. Such a range is converted
    /// LINEARLY instead of producing an infinity -- the control stays usable, and
    /// no non-finite number ever reaches a Slider. Both directions are clamped to
    /// their ends and checked for finiteness.
    /// </summary>
    public static class TrackMapping
    {
        /// <summary>The track is normalised: 0 .. 1000, whatever the value range.</summary>
        public const double TrackSpan = 1000.0;

        /// <summary>True when this range can honestly be mapped logarithmically.
        /// A range at or below zero on either end cannot: ln is undefined there.</summary>
        public static bool IsLogDomain(double minimum, double maximum, bool logarithmic)
        {
            return logarithmic && minimum > 0.0 && maximum > minimum;
        }

        /// <summary>Real value -> track position. Never returns NaN or infinity.</summary>
        public static double ToTrack(double minimum, double maximum, double value,
            bool logarithmic)
        {
            if (!(maximum > minimum) || double.IsNaN(value)) return 0.0;
            if (!IsLogDomain(minimum, maximum, logarithmic))
            {
                double linear = (value - minimum) / (maximum - minimum) * TrackSpan;
                return Safe(linear);
            }
            double safe = value < minimum ? minimum : value;
            double logLo = Math.Log(minimum);
            double span = Math.Log(maximum) - logLo;
            if (!(span > 0.0)) return 0.0;
            return Safe((Math.Log(safe) - logLo) / span * TrackSpan);
        }

        /// <summary>Track position -> real value. Never returns NaN or infinity.</summary>
        public static double FromTrack(double minimum, double maximum, double track,
            bool logarithmic)
        {
            if (!(maximum > minimum)) return minimum;
            double fraction = track / TrackSpan;
            if (double.IsNaN(fraction) || double.IsInfinity(fraction)) fraction = 0.0;
            fraction = fraction < 0.0 ? 0.0 : fraction > 1.0 ? 1.0 : fraction;
            if (!IsLogDomain(minimum, maximum, logarithmic))
                return minimum + (maximum - minimum) * fraction;
            double logLo = Math.Log(minimum);
            double result = Math.Exp(logLo + (Math.Log(maximum) - logLo) * fraction);
            if (double.IsNaN(result) || double.IsInfinity(result)) return minimum;
            return result < minimum ? minimum : result > maximum ? maximum : result;
        }

        private static double Safe(double track)
        {
            if (double.IsNaN(track) || double.IsInfinity(track)) return 0.0;
            return track < 0.0 ? 0.0 : track > TrackSpan ? TrackSpan : track;
        }
    }
}
