// =====================================================================
// ENF OcsFFT — Core / Signals / MathEngine.cs
// ---------------------------------------------------------------------------
// Epoch 1.3 (R100): the MATH ENGINE — capture-domain channel math.
//   * FORMULAS: "CH1 + CH2", "abs(CH1 - CH2) * 2", "max(CH1, CH2)" —
//     the generalized ExpressionEvaluator (R100) resolves channel names
//     as per-sample variables; t/n/fs keep their stage-3.7 meaning, so
//     mixed expressions work; every syntax error carries its position;
//   * FILTERS: MovingAverage (centered, partial windows at the edges),
//     one-pole RC LowPass / its complement HighPass, BandPass = the
//     cascade LPF(HPF(x)). All pure array transforms — a math CHAIN is
//     calling them in sequence (documented composition).
//   * R185: THE FORMULA LANGUAGE GREW THE FILTERS — lp/hp/movavg/bandpass
//     and the new envmax/envmin envelopes are callable INSIDE a formula:
//     "lp(CH1, 1000)", "hp(CH1, 100) * 2", "lp(hp(CH1, 100), 5000)"
//     (nested: innermost expands first). Each call expands into a
//     synthetic channel (__f0, __f1, ...) and the formula is rewritten;
//     the per-point evaluator then runs UNCHANGED. The first argument
//     must be a channel name or a nested filter call; the caller's
//     dictionary is never mutated. Mirror-pinned: mirror_r185.py, 12/12.
//
// Honesty rules (the data-integrity doctrine):
//   * every channel must share ONE length — mismatch is an error, never
//     a silent truncation;
//   * channel names may not collide with the evaluator's reserved words
//     (t/n/fs/pi/e — they would be shadowed and quietly misread);
//   * IEEE honesty carries over: 1/0 = +Inf, 0/0 = NaN flow through
//     formulas unmasked;
//   * the RC filter's initial condition is y[0] = x[0] (documented, so a
//     chain of filters is reproducible); cutoffs must respect Nyquist.
//
// Goldens in MathEngineTests were derived from a Python mirror of the
// EXACT algorithms before the C# was written (the R96 rule).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Capture-domain channel math: formulas over named channels + filters.</summary>
    public static class MathEngine
    {
        /// <summary>Identifiers the evaluator always reserves (a channel of
        /// one of these names would be shadowed — rejected up front).</summary>
        public static readonly string[] ReservedNames = { "t", "n", "fs", "pi", "e" };

        // ------------------------------------------------------------------
        // Formulas
        // ------------------------------------------------------------------
        /// <summary>
        /// Evaluate a channel formula: every channel must hold the SAME
        /// number of samples; entry i evaluates with each channel's i-th
        /// sample, t = i/fs, n = i. Returns the computed trace (length =
        /// the common channel length).
        /// </summary>
        public static double[] Evaluate(string expression, Dictionary<string, double[]> channels,
            double sampleRateHz)
        {
            return Evaluate(expression, channels, sampleRateHz, false);
        }

        /// <summary>Reject non-finite evaluated samples when requested. The
        /// existing overload retains its hold-last display behavior.</summary>
        public static double[] Evaluate(string expression, Dictionary<string, double[]> channels,
            double sampleRateHz, bool rejectNonFinite)
        {
            return EvaluateAt(expression, channels, sampleRateHz, rejectNonFinite, 0, 0.0);
        }

        /// <summary>Evaluate a single uniform segment at a caller-proved
        /// sample ordinal and time origin, without changing static capture's
        /// zero-based Evaluate contract.</summary>
        public static double[] EvaluateAt(string expression, Dictionary<string, double[]> channels,
            double sampleRateHz, bool rejectNonFinite, long firstSampleIndex, double firstTimeSeconds)
        {
            if (expression == null) throw new FormatException("Expression is null.");
            if (channels == null || channels.Count == 0)
            {
                throw new ArgumentException("A math expression needs at least one channel.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }
            var names = new List<string>();
            var rows = new List<double[]>();
            int length = -1;
            foreach (KeyValuePair<string, double[]> entry in channels)
            {
                if (string.IsNullOrWhiteSpace(entry.Key))
                {
                    throw new ArgumentException("Channel names must not be blank.");
                }
                if (Array.IndexOf(ReservedNames, entry.Key) >= 0)
                {
                    throw new ArgumentException("Channel name '" + entry.Key
                        + "' is reserved (t, n, fs, pi, e).");
                }
                if (entry.Value == null || entry.Value.Length == 0)
                {
                    throw new ArgumentException("Channel '" + entry.Key + "' needs at least one sample.");
                }
                if (length < 0)
                {
                    length = entry.Value.Length;
                }
                else if (entry.Value.Length != length)
                {
                    throw new ArgumentException("Channels must share one length: '" + entry.Key
                        + "' holds " + entry.Value.Length.ToString(CultureInfo.InvariantCulture)
                        + " samples, the first channel holds "
                        + length.ToString(CultureInfo.InvariantCulture) + ".");
                }
                names.Add(entry.Key);
                rows.Add(entry.Value);
            }

            // R185: expand in-formula filter calls into synthetic channels.
            // The synthetic namespace is reserved up front so a user channel
            // can never collide with (or spoof) an expansion result.
            foreach (KeyValuePair<string, double[]> entry in channels)
            {
                if (entry.Key.StartsWith("__f", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Channel names may not start "
                        + "with __f (reserved for filter expansion).");
                }
            }
            var working = new Dictionary<string, double[]>(channels.Count + 8,
                StringComparer.Ordinal);
            foreach (KeyValuePair<string, double[]> entry in channels)
            {
                working[entry.Key] = entry.Value;
            }
            string expanded = ExpandFilterCalls(expression, working, sampleRateHz);
            if (!ReferenceEquals(expanded, expression))
            {
                names.Clear();
                rows.Clear();
                foreach (KeyValuePair<string, double[]> entry in working)
                {
                    names.Add(entry.Key);
                    rows.Add(entry.Value);
                }
            }
            return ExpressionEvaluator.SampleChannelsAt(expanded, names.ToArray(),
                rows.ToArray(), sampleRateHz, length, rejectNonFinite, firstSampleIndex, firstTimeSeconds);
        }

        /// <summary>R255-a (the math continuity law): evaluate over the
        /// COMMON PREFIX of whatever the live tick actually acquired.
        /// The strict Evaluate demands every channel present with ONE
        /// shared length — correct for static windows, fatal for a live
        /// rolling tick, where a channel's ring can be empty for a tick
        /// (its turn under the fair drain simply held no complete slice)
        /// or hold a different slice count than its partner. The rolling
        /// math channel used to feed those raw (null / unequal) arrays
        /// straight into Evaluate, and the thrown ArgumentException was
        /// caught by a handler that KILLED the formula — the user's math
        /// trace "appeared for a moment and went" (BUG-012). This entry
        /// point never throws for missing data: channels with no samples
        /// this tick are DROPPED (a formula that never names them does
        /// not miss them; a formula that does still throws its ordinary
        /// unknown-variable error, which the caller treats as transient),
        /// and the remaining channels are truncated to the shortest
        /// length so the sum CH1+CH2 is always the honest same-instant
        /// prefix. Returns an empty array when no channel has data.</summary>
        public static double[] EvaluateCommonPrefix(string expression,
            string[] names, double[][] buffers, int[] lengths, double sampleRateHz)
        {
            return EvaluateCommonPrefixAt(expression, names, buffers, lengths, sampleRateHz, 0, 0.0);
        }

        /// <summary>Like EvaluateCommonPrefix, with a caller-proved uniform
        /// segment origin for n and t. The original overload remains local.</summary>
        public static double[] EvaluateCommonPrefixAt(string expression,
            string[] names, double[][] buffers, int[] lengths, double sampleRateHz,
            long firstSampleIndex, double firstTimeSeconds)
        {
            if (names == null) throw new ArgumentNullException("names");
            if (buffers == null) throw new ArgumentNullException("buffers");
            if (lengths == null) throw new ArgumentNullException("lengths");
            if (names.Length != buffers.Length || buffers.Length != lengths.Length)
            {
                throw new ArgumentException("names, buffers and lengths must be parallel.");
            }
            int live = 0;
            int common = int.MaxValue;
            for (int i = 0; i < lengths.Length; i++)
            {
                if (names[i] == null) continue;
                if (buffers[i] == null || lengths[i] <= 0) continue;   // absent this tick
                live++;
                if (lengths[i] < common) common = lengths[i];
            }
            if (live == 0) return new double[0];
            var channels = new Dictionary<string, double[]>(live,
                StringComparer.Ordinal);
            for (int i = 0; i < lengths.Length; i++)
            {
                if (names[i] == null) continue;
                if (buffers[i] == null || lengths[i] <= 0) continue;
                // R282e (his bench census: math=-378ms(e=396736,f=392960)
                // — e AHEAD of f by 4096-common, arithmetic-exact for every
                // line he pasted: 3936/3776/3616 = 4096 minus a 1/2/3-slice
                // window): the caller's buffers are REUSED SCRATCH whose
                // .Length is the CAPACITY (4096), not the window — the old
                // zero-copy fast path handed the whole scratch to Evaluate,
                // which trusts .Length, and the engine evaluated the stale
                // tail of the previous tick BEYOND the common window: the
                // math trace appended 4096 samples per eval at the window's
                // anchor — a ghost running up to 377 ms INTO THE FUTURE,
                // every later eval appending over it again (his «دو بار
                // میفته روی چارت … دو تا سینوسی 90/180 درجه … مدام عقب
                // جلو میشه»). The window must be EXACT — a buffer longer
                // than the window is COPIED to the exact length; the stale
                // tail can never reach the engine again.
                if (lengths[i] == common && buffers[i].Length == common)
                {
                    channels[names[i]] = buffers[i];   // exact fit: zero copies
                }
                else
                {
                    var prefix = new double[common];
                    Array.Copy(buffers[i], prefix, common);
                    channels[names[i]] = prefix;
                }
            }
            return EvaluateAt(expression, channels, sampleRateHz, false, firstSampleIndex, firstTimeSeconds);
        }

        // ------------------------------------------------------------------
        // Filters (pure array transforms — chain by calling in sequence)
        // ------------------------------------------------------------------
        /// <summary>
        /// Centered moving average with partial, nonperiodic edges. The window
        /// covers [i-w/2, i+w-1-w/2]; an even width is half a sample left.
        /// O(n) for ordinary finite inputs; a conservative direct-sum fallback
        /// retains legacy IEEE overflow behavior for extreme magnitudes. NaN
        /// and infinities affect only windows containing them. The result is
        /// numerically compensated, not bit-identical to a fresh naive sum.
        /// </summary>
        public static double[] MovingAverage(double[] samples, int windowSamples)
        {
            return MovingAverageCore(samples, windowSamples, false);
        }

        /// <summary>Centered periodic moving average. The wrapped window
        /// contains 1..n samples; even widths lean half a sample left, like
        /// MovingAverage. This is a looping-table operation, not a streaming
        /// anti-alias filter.</summary>
        public static double[] MovingAveragePeriodic(double[] samples, int windowSamples)
        {
            return MovingAverageCore(samples, windowSamples, true);
        }

        private struct AverageWindow
        {
            private double _sum, _correction;
            private int _nan, _positiveInfinity, _negativeInfinity;

            public void Change(double value, int direction)
            {
                if (double.IsNaN(value)) { _nan += direction; return; }
                if (double.IsPositiveInfinity(value)) { _positiveInfinity += direction; return; }
                if (double.IsNegativeInfinity(value)) { _negativeInfinity += direction; return; }
                double term = direction > 0 ? value : -value;
                double next = _sum + term;
                // Neumaier compensation keeps small values when a much larger
                // member leaves the window (a plain rolling sum loses them).
                _correction += Math.Abs(_sum) >= Math.Abs(term)
                    ? (_sum - next) + term : (term - next) + _sum;
                _sum = next;
            }

            public double Mean(int count)
            {
                if (_nan > 0 || (_positiveInfinity > 0 && _negativeInfinity > 0)) return double.NaN;
                if (_positiveInfinity > 0) return double.PositiveInfinity;
                if (_negativeInfinity > 0) return double.NegativeInfinity;
                return (_sum + _correction) / count;
            }
        }

        private static double[] MovingAverageCore(double[] samples, int windowSamples, bool periodic)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (windowSamples < 1) throw new ArgumentException("The window must be at least 1 sample.");
            int n = samples.Length;
            if (periodic && (n == 0 || windowSamples > n))
                throw new ArgumentException("A periodic window must contain 1..n samples.");
            var result = new double[n];
            if (n == 0) return result;
            int left = windowSamples / 2, right = windowSamples - 1 - left;
            int maxCount = Math.Min(n, windowSamples);
            // Reserve one extra term for rounding/intermediate updates. For
            // pathological IEEE-scale amplitudes use direct sums: a sliding
            // overflow cannot reliably recover after a large value leaves.
            double safeMagnitude = double.MaxValue / ((double)maxCount + 1.0);
            for (int i = 0; i < n; i++)
                if (!double.IsInfinity(samples[i]) && !double.IsNaN(samples[i])
                    && Math.Abs(samples[i]) > safeMagnitude)
                    return MovingAverageExtreme(samples, windowSamples, periodic);

            var sum = new AverageWindow();
            if (periodic)
            {
                for (int k = -left; k <= right; k++) sum.Change(samples[(int)(((long)k + n) % n)], 1);
                for (int i = 0; i < n; i++)
                {
                    result[i] = sum.Mean(windowSamples);
                    if (windowSamples == n) continue; // identical complete cycle
                    int leaving = (int)(((long)i - left + n) % n);
                    int entering = (int)(((long)i + right + 1) % n);
                    sum.Change(samples[leaving], -1);
                    sum.Change(samples[entering], 1);
                }
                return result;
            }

            int lo = 0, hi = (int)Math.Min((long)n - 1, (long)right);
            for (int k = lo; k <= hi; k++) sum.Change(samples[k], 1);
            for (int i = 0; i < n; i++)
            {
                int targetLo = (int)Math.Max(0L, (long)i - left);
                int targetHi = (int)Math.Min((long)n - 1, (long)i + right);
                while (lo < targetLo) sum.Change(samples[lo++], -1);
                while (hi < targetHi) sum.Change(samples[++hi], 1);
                result[i] = sum.Mean(hi - lo + 1);
            }
            return result;
        }

        private static double[] MovingAverageExtreme(double[] samples, int windowSamples, bool periodic)
        {
            int n = samples.Length, left = windowSamples / 2, right = windowSamples - 1 - left;
            var result = new double[n];
            for (int i = 0; i < n; i++)
            {
                long lo = periodic ? (long)i - left : Math.Max(0L, (long)i - left);
                long hi = periodic ? (long)i + right : Math.Min((long)n - 1, (long)i + right);
                double sum = 0.0;
                for (long k = lo; k <= hi; k++)
                    sum += samples[periodic ? (int)((k + n) % n) : (int)k];
                result[i] = sum / (hi - lo + 1);
            }
            return result;
        }

        /// <summary>
        /// One-pole RC low-pass: a = 1 - exp(-2*pi*fc/fs), y[0] = x[0],
        /// y[i] = y[i-1] + a*(x[i] - y[i-1]). The initial condition is
        /// documented so filter chains are reproducible.
        /// </summary>
        public static double[] LowPass(double[] samples, double cutoffHz, double sampleRateHz)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            ValidateCutoff(cutoffHz, sampleRateHz);
            double a = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / sampleRateHz);
            var result = new double[samples.Length];
            if (samples.Length == 0) return result;
            result[0] = samples[0];
            for (int i = 1; i < samples.Length; i++)
            {
                result[i] = result[i - 1] + a * (samples[i] - result[i - 1]);
            }
            return result;
        }

        /// <summary>The RC high-pass: the input minus its low-pass (the
        /// exact complement — DC is removed to exactly 0).</summary>
        public static double[] HighPass(double[] samples, double cutoffHz, double sampleRateHz)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            double[] low = LowPass(samples, cutoffHz, sampleRateHz);
            var result = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                result[i] = samples[i] - low[i];
            }
            return result;
        }

        /// <summary>Band-pass = the cascade low-pass(high-pass(x)): the band
        /// (lowHz, highHz) with 0 &lt; lowHz &lt; highHz &lt; Nyquist.</summary>
        public static double[] BandPass(double[] samples, double lowHz, double highHz,
            double sampleRateHz)
        {
            if (double.IsNaN(lowHz) || double.IsNaN(highHz) || !(lowHz < highHz))
            {
                throw new ArgumentException("The band needs 0 < low cutoff < high cutoff.");
            }
            return LowPass(HighPass(samples, lowHz, sampleRateHz), highHz, sampleRateHz);
        }

        /// <summary>
        /// Centered rolling MAXIMUM (the envelope's upper rail). The window
        /// is MovingAverage's (left = w/2, right = w-1-left; partial windows
        /// at the edges, never a shorter output). Mirror-pinned (R185).
        /// </summary>
        public static double[] EnvelopeMax(double[] samples, int windowSamples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (windowSamples < 1)
            {
                throw new ArgumentException("The window must be at least 1 sample.");
            }
            int n = samples.Length;
            var result = new double[n];
            int left = windowSamples / 2;
            int right = windowSamples - 1 - left;
            for (int i = 0; i < n; i++)
            {
                int lo = i - left; if (lo < 0) lo = 0;
                int hi = i + right; if (hi > n - 1) hi = n - 1;
                double best = samples[lo];
                for (int k = lo + 1; k <= hi; k++)
                {
                    if (samples[k] > best) best = samples[k];
                }
                result[i] = best;
            }
            return result;
        }

        /// <summary>Centered rolling MINIMUM (the envelope's lower rail).</summary>
        public static double[] EnvelopeMin(double[] samples, int windowSamples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (windowSamples < 1)
            {
                throw new ArgumentException("The window must be at least 1 sample.");
            }
            int n = samples.Length;
            var result = new double[n];
            int left = windowSamples / 2;
            int right = windowSamples - 1 - left;
            for (int i = 0; i < n; i++)
            {
                int lo = i - left; if (lo < 0) lo = 0;
                int hi = i + right; if (hi > n - 1) hi = n - 1;
                double best = samples[lo];
                for (int k = lo + 1; k <= hi; k++)
                {
                    if (samples[k] < best) best = samples[k];
                }
                result[i] = best;
            }
            return result;
        }

        // ------------------------------------------------------------------
        // R185: the in-formula filter expansion (mirror_r185.py's twin).
        // R193 (A6): the DESIGNED filters join the language - fir/firhp
        // (windowed-sinc, channel + cutoff + taps + window index) and bq
        // (the RBJ biquad, channel + kind 0=lp 1=hp + fc + q), so a
        // filter designed in the Filter Designer window applies AS A
        // MATH FUNCTION (the scan's A6 words).
        // ------------------------------------------------------------------
        private static readonly string[] FilterCallNames =
            { "lp", "hp", "movavg", "bandpass", "envmax", "envmin",
              "fir", "firhp", "bq" };

        private static int FilterCallArity(string name)
        {
            if (name == "bandpass") return 3;
            if (name == "fir" || name == "firhp") return 4;
            if (name == "bq") return 4;
            return 2;
        }

        private static double[] ApplyFilterCall(string name, double[] samples,
            double[] args, double sampleRateHz)
        {
            switch (name)
            {
                case "lp": return LowPass(samples, args[0], sampleRateHz);
                case "hp": return HighPass(samples, args[0], sampleRateHz);
                case "movavg": return MovingAverage(samples, (int)args[0]);
                case "bandpass": return BandPass(samples, args[0], args[1], sampleRateHz);
                case "envmax": return EnvelopeMax(samples, (int)args[0]);
                case "envmin": return EnvelopeMin(samples, (int)args[0]);
                case "fir":
                case "firhp":
                {
                    // fir(CH1, cutoff, taps, window): the args ride AFTER
                    // the channel (the lp convention), so the window is
                    // args[2]. The window index walks the house
                    // WindowKind (0 rect .. 4 flattop).
                    int window = (int)args[2];
                    if (window < 0 || window > 4)
                    {
                        throw new ArgumentException("The FIR window must "
                            + "be a WindowKind index 0..4 (rect, hann, "
                            + "hamming, blackmanharris, flattop).");
                    }
                    var kind = (Fft.WindowKind)window;
                    double[] taps = name == "fir"
                        ? FirDesign.LowPass((int)args[1], args[0],
                            sampleRateHz, kind)
                        : FirDesign.HighPass((int)args[1], args[0],
                            sampleRateHz, kind);
                    return RationalFilter.Apply(samples, taps,
                        new[] { 1.0 });
                }
                default:
                {
                    // bq(CH1, kind, fc, q): 0 = low-pass, 1 = high-pass
                    int kindIndex = (int)args[0];
                    if (kindIndex != 0 && kindIndex != 1)
                    {
                        throw new ArgumentException("The biquad kind must "
                            + "be 0 (low-pass) or 1 (high-pass).");
                    }
                    double[] bq = kindIndex == 0
                        ? BiquadDesign.LowPass(args[1], sampleRateHz, args[2])
                        : BiquadDesign.HighPass(args[1], sampleRateHz, args[2]);
                    return RationalFilter.Apply(samples,
                        new[] { bq[0], bq[1], bq[2] },
                        new[] { 1.0, bq[3], bq[4] });
                }
            }
        }

        /// <summary>R633 (C02-b): does this expression actually NAME this
        /// channel? Whole-identifier only, so "CH1" is not found inside
        /// "CH10" and a channel named in a comment-free formula is the
        /// only kind of mention that counts.
        ///
        /// <para>The rolling math pairing needs this because it used to
        /// align over every channel that had samples queued, named or
        /// not: a channel the formula never mentions could hold the math
        /// trace back to ITS feed rate, and the project's own census
        /// already shows per-channel starvation (pull=480/470/0). Ten
        /// samples a second of asymmetry is enough to put the math trace
        /// arbitrarily far behind, forever.</para></summary>
        public static bool ReferencesName(string expression, string name)
        {
            if (string.IsNullOrEmpty(expression)) return false;
            if (string.IsNullOrEmpty(name)) return false;
            int at = expression.IndexOf(name, StringComparison.Ordinal);
            while (at >= 0)
            {
                int before = at - 1;
                int after = at + name.Length;
                bool leftClear = before < 0
                    || (!char.IsLetterOrDigit(expression[before])
                        && expression[before] != '_');
                bool rightClear = after >= expression.Length
                    || (!char.IsLetterOrDigit(expression[after])
                        && expression[after] != '_');
                if (leftClear && rightClear) return true;
                at = expression.IndexOf(name, at + 1, StringComparison.Ordinal);
            }
            return false;
        }

        private static bool IsIdentifier(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (!char.IsLetter(text[0]) && text[0] != '_') return false;
            for (int i = 1; i < text.Length; i++)
            {
                if (!char.IsLetterOrDigit(text[i]) && text[i] != '_') return false;
            }
            return true;
        }

        /// <summary>Rewrite every expandable filter call into a synthetic
        /// channel (added to the working dictionary). Innermost calls
        /// expand first; the rewrite is exact-text (ranges recomputed after
        /// every expansion).</summary>
        private static string ExpandFilterCalls(string expression,
            Dictionary<string, double[]> working, double sampleRateHz)
        {
            // R185a (catch #30): the alternation is built from FilterCallNames
            // (one list, one place; the R185 array was declared and never
            // used). The R185 literal carried a raw BACKSPACE byte where the
            // word boundary belonged (a scripted patch decoded the escape in
            // flight), so the pattern compiled and matched nothing.
            string alternation = string.Join("|", FilterCallNames);
            var callPattern = new System.Text.RegularExpressions.Regex(
                "\\b(" + alternation + ")\\s*\\(");
            var nestedPattern = new System.Text.RegularExpressions.Regex(
                "^(" + alternation + ")\\s*\\(");
            int syntheticCounter = 0;
            for (int round = 0; round < 64; round++)
            {
                bool expanded = false;
                System.Text.RegularExpressions.Match match = callPattern.Match(expression);
                while (match.Success)
                {
                    string name = match.Groups[1].Value;
                    // the balanced-paren argument scan
                    int open = expression.IndexOf('(', match.Index + match.Length - 1);
                    int depth = 1, i = open + 1;
                    var args = new List<string>();
                    var current = new System.Text.StringBuilder();
                    while (i < expression.Length && depth > 0)
                    {
                        char c = expression[i];
                        if (c == '(') { depth++; current.Append(c); }
                        else if (c == ')')
                        {
                            depth--;
                            if (depth > 0) current.Append(c);
                        }
                        else if (c == ',' && depth == 1)
                        {
                            args.Add(current.ToString().Trim());
                            current.Length = 0;
                        }
                        else
                        {
                            current.Append(c);
                        }
                        i++;
                    }
                    if (depth != 0)
                    {
                        throw new FormatException(name + "(): unbalanced parentheses.");
                    }
                    args.Add(current.ToString().Trim());

                    if (args.Count != FilterCallArity(name))
                    {
                        throw new FormatException(name + "(): expected "
                            + (FilterCallArity(name) - 1).ToString(CultureInfo.InvariantCulture)
                            + " argument(s) after the channel, got "
                            + (args.Count - 1).ToString(CultureInfo.InvariantCulture) + ".");
                    }
                    string first = args[0];
                    if (nestedPattern.IsMatch(first))
                    {
                        match = match.NextMatch();     // innermost expands first
                        continue;
                    }
                    if (!IsIdentifier(first))
                    {
                        throw new FormatException(name + "(): the first argument must "
                            + "be a channel name or a nested filter call.");
                    }
                    if (!working.ContainsKey(first))
                    {
                        throw new FormatException(name + "(): '" + first
                            + "' is not a loaded channel.");
                    }
                    var numbers = new double[args.Count - 1];
                    for (int a = 1; a < args.Count; a++)
                    {
                        if (!double.TryParse(args[a], NumberStyles.Float,
                            CultureInfo.InvariantCulture, out numbers[a - 1]))
                        {
                            throw new FormatException(name + "(): '" + args[a]
                                + "' is not a number.");
                        }
                    }
                    if (name == "movavg" || name == "envmax" || name == "envmin")
                    {
                        if (numbers[0] != Math.Floor(numbers[0]) || numbers[0] < 1)
                        {
                            throw new FormatException(name + "(): the window must "
                                + "be a whole number >= 1.");
                        }
                    }
                    string synthetic;
                    do
                    {
                        synthetic = "__f" + syntheticCounter.ToString(
                            CultureInfo.InvariantCulture);
                        syntheticCounter++;
                    } while (working.ContainsKey(synthetic));
                    working[synthetic] = ApplyFilterCall(name, working[first],
                        numbers, sampleRateHz);
                    expression = expression.Substring(0, match.Index) + synthetic
                        + expression.Substring(i);
                    expanded = true;
                    break;                          // rescan (ranges moved)
                }
                if (!expanded)
                {
                    return expression;
                }
            }
            throw new FormatException("Filter nesting too deep (64 rounds).");
        }

        // ==================================================================
        // R632 — C02(c): WHAT THE FILTER DELAYED, SAID OUT LOUD.
        //
        // His report was «پوزیشن ایکس رو ببرم روی 25 میلی» — the math
        // trace sitting 25 ms to the right of the channel it was computed
        // from. The bug row blamed movavg, "movavg(N) delays N/2 samples".
        // IT DOES NOT: MovingAverageCore centres its window
        // (left = N/2, right = N-1-left), so an odd N delays by exactly
        // zero and an even N by exactly half a sample — measured, not
        // argued, in mirror_r632_filter_delay.py.
        //
        // The delay is the RC pair. lp() is a one-pole IIR, and a one-pole
        // RC delays slow components by (1-a)/a samples, which is about
        // 1/(2*pi*fc) seconds: at fc = 6.4 Hz that is 24.8 ms, which is
        // his 25 ms almost exactly. fir()/firhp() delay too, and far more
        // visibly — a causal convolution of T taps delays by (T-1)/2.
        //
        // WHY THIS STATES RATHER THAN COMPENSATES. A linear-phase FIR can
        // honestly be shifted back by its exact (T-1)/2, and that is the
        // next step. An RC cannot: its delay is a function of FREQUENCY,
        // so one shift would be right for one component and wrong for the
        // rest, and a trace that is wrong in a way nobody can see is worse
        // than one that is late and says so. So the app says it, and the
        // number it says is checked against the real kernels by the
        // mirror rather than being a second copy of their algebra.
        // ==================================================================

        /// <summary>R632: the delay a one-pole RC low-pass imposes on
        /// components well below its cutoff, in samples. This is the
        /// centroid of its impulse response, which for h[n] = a(1-a)^n is
        /// exactly (1-a)/a.</summary>
        public static double LowPassDelaySamples(double cutoffHz, double sampleRateHz)
        {
            if (double.IsNaN(cutoffHz) || double.IsNaN(sampleRateHz)
                || cutoffHz <= 0 || sampleRateHz <= 0)
            {
                return 0.0;
            }
            double a = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / sampleRateHz);
            if (!(a > 0.0)) return 0.0;
            return (1.0 - a) / a;
        }

        /// <summary>R632: the delay of the centred rolling window the
        /// movavg/envmax/envmin family share. Zero for an odd window;
        /// exactly half a sample for an even one, because an even window
        /// cannot straddle its centre and leans left by the house
        /// convention (left = N/2, right = N-1-left).</summary>
        public static double CenteredWindowDelaySamples(int windowSamples)
        {
            if (windowSamples < 1) return 0.0;
            return (windowSamples % 2 == 0) ? 0.5 : 0.0;
        }

        /// <summary>R632: the delay a causal linear-phase FIR of this many
        /// taps imposes — exactly (taps-1)/2, the centre of a symmetric
        /// kernel that RationalFilter applies from sample zero.</summary>
        public static double FirDelaySamples(int taps)
        {
            if (taps < 1) return 0.0;
            return (taps - 1) / 2.0;
        }

        /// <summary>R632: the delay this formula's filters impose on slow
        /// in-band components, in SAMPLES, plus a sentence for the user.
        ///
        /// <para>`unstated` comes back true when the formula contains a
        /// filter whose delay this build does not claim to know — today
        /// only bq(), whose group delay is a function of frequency and of
        /// its own Q. A number that quietly omits one of the filters in
        /// the chain would be worse than no number, so the caller is told
        /// and must say so.</para></summary>
        public static double FilterDelaySamples(string formula,
            double sampleRateHz, out bool unstated)
        {
            unstated = false;
            double total = 0.0;
            var names = new List<string>();
            var argLists = new List<List<string>>();
            ParseFilterCalls(formula, names, argLists);
            for (int k = 0; k < names.Count; k++)
            {
                total += CallDelaySamples(names[k], argLists[k], sampleRateHz, ref unstated);
            }
            return total;
        }

        /// <summary>R664 (the option-audit round, row "Filter presets"):
        /// the ONE walk over a formula's filter calls. R632's delay
        /// scanner and R664's warm-up scanner answer different questions
        /// about the same calls, and a second copy of this loop would be
        /// a second truth about what a call even IS.</summary>
        private static void ParseFilterCalls(string formula,
            List<string> names, List<List<string>> argLists)
        {
            if (string.IsNullOrEmpty(formula)) return;
            string alternation = string.Join("|", FilterCallNames);
            var pattern = new System.Text.RegularExpressions.Regex(
                "\\b(" + alternation + ")\\s*\\(");
            System.Text.RegularExpressions.Match match = pattern.Match(formula);
            while (match.Success)
            {
                string name = match.Groups[1].Value;
                int open = formula.IndexOf('(', match.Index + match.Length - 1);
                var args = new List<string>();
                if (open >= 0)
                {
                    int depth = 1, i = open + 1;
                    var current = new System.Text.StringBuilder();
                    while (i < formula.Length && depth > 0)
                    {
                        char c = formula[i];
                        if (c == '(') { depth++; current.Append(c); }
                        else if (c == ')')
                        {
                            depth--;
                            if (depth > 0) current.Append(c);
                        }
                        else if (c == ',' && depth == 1)
                        {
                            args.Add(current.ToString().Trim());
                            current.Length = 0;
                        }
                        else current.Append(c);
                        i++;
                    }
                    args.Add(current.ToString().Trim());
                }
                names.Add(name);
                argLists.Add(args);
                match = match.NextMatch();
            }
        }

        /// <summary>R664 (row "Filter presets"): HOW MANY SAMPLES OF
        /// HISTORY a formula's filters must already have seen before
        /// their output is the output the law describes.
        ///
        /// <para>Every filter in the language is STATELESS between calls:
        /// LowPass starts each call at <c>result[0] = samples[0]</c>, the
        /// moving-average and envelope windows start with partial edges,
        /// and RationalFilter starts with a zero delay line. Evaluated
        /// once over a whole capture that is exactly right — the startup
        /// transient is the filter's honest beginning. Evaluated ONCE PER
        /// DRAIN TICK, which is what the rolling path does, it is a
        /// restart 125 times a second: measured, lp(CH1, 16) at 500 kS/s
        /// has a 9.95 ms pole and a tick is 8 ms, so each tick's output
        /// jumps to the input's instantaneous value and decays to 0.4475
        /// of it before the next restart — a 125 Hz sawtooth reaching
        /// 1.000 V where the steady-state law says 16.0 mV, 63x too big,
        /// and not a component of the signal at all.</para>
        ///
        /// <para>The cure is history, not a different filter: the caller
        /// re-feeds this many settled samples ahead of each tick and
        /// discards their output. One-pole stages ask for five time
        /// constants (99.3 % settled); the windowed families ask for
        /// N-1; a FIR asks for taps-1, which is exact. A call this build
        /// cannot size asks for nothing and says so by sizing 0 — the
        /// caller's cap is what keeps an absurd cutoff from asking for a
        /// million samples of history per tick.</para></summary>
        public static int FilterWarmupSamples(string formula, double sampleRateHz)
        {
            var names = new List<string>();
            var argLists = new List<List<string>>();
            ParseFilterCalls(formula, names, argLists);
            double worst = 0.0;
            for (int k = 0; k < names.Count; k++)
            {
                double need = CallWarmupSamples(names[k], argLists[k], sampleRateHz);
                if (need > worst) worst = need;
            }
            if (!(worst > 0.0)) return 0;
            if (worst > MaxFilterWarmupSamples) worst = MaxFilterWarmupSamples;
            return (int)Math.Ceiling(worst);
        }

        /// <summary>R664: the ceiling on the history one tick may re-feed.
        /// lp(CH1, 0.001) at 1 MS/s would otherwise ask for 8 x 10^8
        /// samples of warm-up; past this cap the filter is simply slower
        /// than the tick and the caller re-feeds what it can.</summary>
        public const int MaxFilterWarmupSamples = 1 << 20;

        private static double CallWarmupSamples(string name, List<string> args,
            double sampleRateHz)
        {
            double first = ArgOrNaN(args, 1);
            double second = ArgOrNaN(args, 2);
            double third = ArgOrNaN(args, 3);
            switch (name)
            {
                case "lp":
                case "hp":
                    // x - lp(x) carries the same pole, so hp warms up for
                    // exactly as long as the lp inside it.
                    return OnePoleWarmupSamples(first, sampleRateHz);
                case "bandpass":
                {
                    // the cascade: whichever of the two poles is slower
                    double lo = OnePoleWarmupSamples(first, sampleRateHz);
                    double hi = OnePoleWarmupSamples(second, sampleRateHz);
                    return lo > hi ? lo : hi;
                }
                case "movavg":
                case "envmax":
                case "envmin":
                    return double.IsNaN(first) || first < 1 ? 0.0 : first - 1.0;
                case "fir":
                case "firhp":
                    // fir(CH, cutoff, taps, window): exact, a FIR forgets
                    return double.IsNaN(second) || second < 1 ? 0.0 : second - 1.0;
                case "bq":
                    // bq(CH, kind, fc, q): a biquad's settling depends on Q
                    // as well as fc; five time constants of the fc pole is
                    // the honest floor, and Q > 0.5 rings longer than that.
                    return OnePoleWarmupSamples(third, sampleRateHz);
                default:
                    return 0.0;
            }
        }

        /// <summary>R664: five time constants of a one-pole RC at this
        /// cutoff, in samples — 99.33 % of the step settled. The pole is
        /// the SAME one LowPass builds (a = 1 - e^(-2*pi*fc/fs), tau =
        /// 1/a samples), re-derived here rather than guessed.</summary>
        public static double OnePoleWarmupSamples(double cutoffHz, double sampleRateHz)
        {
            if (double.IsNaN(cutoffHz) || double.IsNaN(sampleRateHz)
                || cutoffHz <= 0 || sampleRateHz <= 0)
            {
                return 0.0;
            }
            double a = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / sampleRateHz);
            if (!(a > 0.0)) return 0.0;
            return 5.0 / a;
        }

        private static double CallDelaySamples(string name, List<string> args,
            double sampleRateHz, ref bool unstated)
        {
            // args[0] is the channel; the numbers start at 1.
            double first = ArgOrNaN(args, 1);
            double second = ArgOrNaN(args, 2);
            switch (name)
            {
                case "lp":
                    return LowPassDelaySamples(first, sampleRateHz);
                case "bandpass":
                    // lp(high) over hp(low): the low-pass half sets the
                    // delay, the complementary half does not add one.
                    return LowPassDelaySamples(second, sampleRateHz);
                case "hp":
                    // x - lp(x). In its own passband the output IS the
                    // input, so there is nothing to subtract from the clock.
                    return 0.0;
                case "movavg":
                case "envmax":
                case "envmin":
                    return double.IsNaN(first)
                        ? 0.0 : CenteredWindowDelaySamples((int)first);
                case "fir":
                case "firhp":
                    // fir(CH, cutoff, taps, window)
                    return double.IsNaN(second) ? 0.0 : FirDelaySamples((int)second);
                default:
                    // bq(): an RBJ biquad's group delay depends on the
                    // frequency being measured and on Q. Saying nothing is
                    // honest; saying a number would not be.
                    unstated = true;
                    return 0.0;
            }
        }

        private static double ArgOrNaN(List<string> args, int index)
        {
            if (args == null || index >= args.Count) return double.NaN;
            double value;
            if (double.TryParse(args[index], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
            return double.NaN;
        }

        /// <summary>R632: the sentence the scope prints beside a filtered
        /// math trace. Empty when the formula has no filters and therefore
        /// nothing to confess.</summary>
        public static string DescribeFilterDelay(string formula, double sampleRateHz)
        {
            bool unstated;
            double samples = FilterDelaySamples(formula, sampleRateHz, out unstated);
            if (samples <= 0.0 && !unstated) return string.Empty;
            string text;
            if (samples > 0.0 && sampleRateHz > 0)
            {
                double ms = samples * 1000.0 / sampleRateHz;
                text = "MATH DELAY: the filter puts this trace "
                    + ms.ToString("0.###", CultureInfo.InvariantCulture)
                    + " ms (" + samples.ToString("0.##", CultureInfo.InvariantCulture)
                    + " samples) behind its source";
                text += " \u2014 that is the filter, not a fault";
            }
            else
            {
                text = "MATH DELAY";
            }
            if (unstated)
            {
                text += "; and bq() adds a delay that varies with frequency, "
                    + "which this build does not state";
            }
            return text;
        }

        private static void ValidateCutoff(double cutoffHz, double sampleRateHz)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }
            if (double.IsNaN(cutoffHz) || cutoffHz <= 0)
            {
                throw new ArgumentException("The cutoff must be positive.");
            }
            if (cutoffHz >= sampleRateHz / 2.0)
            {
                throw new ArgumentException("The cutoff must stay below Nyquist (fs/2 = "
                    + (sampleRateHz / 2.0).ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz).");
            }
        }
    }
}
