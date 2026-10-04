// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumAverager.cs
// ---------------------------------------------------------------------------
// R240: SPECTRUM AVERAGING — the complete software equivalent of FFTA's
// ffta_average.c, ported recurrence-exact in double. FFTA's five modes:
//   * None        — the input passes through;
//   * Linear      — the incremental arithmetic mean, the count capped at
//                   cfg.count (the classic stable running mean);
//   * Rms         — the root-mean-square over the same capped count
//                   (power averaging — the noise floor converges, the
//                   coherent tones stay: THE spectrum analyzer average);
//   * Exponential — the EMA alpha*input + (1-alpha)*state (no count,
//                   the eternal average with a tunable memory);
//   * PeakHold    — the per-bin maximum.
// The engine averages WHATEVER buffer it is fed (magnitudes, dB, power —
// the caller's choice, FFTA's contract); the analyzer wires it per mode.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Spectrum averaging modes (the FFTA set).</summary>
    public enum AveragingMethod
    {
        /// <summary>Pass-through.</summary>
        None = 0,
        /// <summary>Incremental arithmetic mean (capped count).</summary>
        Linear,
        /// <summary>Root-mean-square over the capped count (power averaging).</summary>
        Rms,
        /// <summary>Exponential moving average with alpha.</summary>
        Exponential,
        /// <summary>Per-bin maximum.</summary>
        PeakHold
    }

    /// <summary>The averaging configuration (FFTA's AveragingConfig).</summary>
    public struct AveragingConfig
    {
        /// <summary>The mode.</summary>
        public AveragingMethod Method;
        /// <summary>The count cap for Linear/Rms (0 = uncapped).</summary>
        public int Count;
        /// <summary>The EMA weight for Exponential (0..1).</summary>
        public double Alpha;
    }

    /// <summary>A streaming spectrum averager over one fixed-length
    /// buffer (magnitudes by convention). One instance = one context.</summary>
    public sealed class SpectrumAverager
    {
        private readonly double[] _state;
        private AveragingConfig _config;   // R282h: no longer readonly — Alpha turns LIVE
        private int _count;

        /// <summary>Create the averager for buffers of the given length.</summary>
        public SpectrumAverager(AveragingConfig config, int length)
        {
            if (length < 1) throw new ArgumentOutOfRangeException("length");
            if (config.Method == AveragingMethod.Exponential
                && (config.Alpha <= 0 || config.Alpha > 1))
            {
                throw new ArgumentOutOfRangeException("config", "Exponential averaging needs alpha in (0, 1].");
            }
            _config = config;
            _state = new double[length];
            _count = 0;
        }

        /// <summary>Blocks processed so far.</summary>
        public int Count
        {
            get { return _count; }
        }

        /// <summary>R282h (his verdict — «این ضریب بتا و آلفاس … به نظر که
        /// ایجاد میکنن» / α felt inert): the exponential average's alpha,
        /// LIVE — settable between frames WITHOUT losing the accumulated
        /// memory. The analyzer used to rebuild the averager every frame
        /// (a fresh EMA each time = no memory at all = alpha did nothing);
        /// now the knob turns the recurrence itself.</summary>
        public double Alpha
        {
            get { return _config.Alpha; }
            set
            {
                if (_config.Method != AveragingMethod.Exponential) return;
                if (value <= 0 || value > 1)
                {
                    throw new ArgumentOutOfRangeException("value",
                        "Alpha must be in (0, 1].");
                }
                _config.Alpha = value;
            }
        }

        /// <summary>Reset the state (the next Process re-seeds).</summary>
        public void Reset()
        {
            Array.Clear(_state, 0, _state.Length);
            _count = 0;
        }

        /// <summary>Process one block: output receives the averaged
        /// spectrum. FFTA's exact recurrences.</summary>
        public void Process(double[] input, double[] output)
        {
            if (input == null || output == null) throw new ArgumentNullException();
            if (input.Length != _state.Length || output.Length != _state.Length)
                throw new ArgumentException("The averager is fixed-length (" + _state.Length + ").");

            if (_config.Method == AveragingMethod.None)
            {
                Array.Copy(input, output, _state.Length);
                return;
            }

            if (_count == 0)
            {
                Array.Copy(input, _state, _state.Length);
                _count = 1;
            }
            else if (_config.Method == AveragingMethod.Linear)
            {
                _count++;
                int m = _count;
                if (_config.Count > 0 && m > _config.Count) m = _config.Count;
                for (int i = 0; i < _state.Length; i++)
                {
                    _state[i] += (input[i] - _state[i]) / m;
                }
            }
            else if (_config.Method == AveragingMethod.Rms)
            {
                _count++;
                int m = _count;
                if (_config.Count > 0 && m > _config.Count) m = _config.Count;
                for (int i = 0; i < _state.Length; i++)
                {
                    _state[i] = Math.Sqrt(((m - 1.0) * _state[i] * _state[i] + input[i] * input[i]) / m);
                }
            }
            else if (_config.Method == AveragingMethod.Exponential)
            {
                double a = _config.Alpha;
                for (int i = 0; i < _state.Length; i++)
                {
                    _state[i] = a * input[i] + (1.0 - a) * _state[i];
                }
            }
            else if (_config.Method == AveragingMethod.PeakHold)
            {
                for (int i = 0; i < _state.Length; i++)
                {
                    if (input[i] > _state[i]) _state[i] = input[i];
                }
            }

            Array.Copy(_state, output, _state.Length);
        }
    }
}
