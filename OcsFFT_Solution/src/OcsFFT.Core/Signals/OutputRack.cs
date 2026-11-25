// =====================================================================
// ENF OcsFFT — Core / Signals / OutputRack.cs
// ---------------------------------------------------------------------
// R212 (SL-1, the Signal Lab epoch opens): THE OUTPUT RACK — the 16
// digital output lines of ENF's output architecture decision:
// TWO independent analog DAC channels (AO1/AO2 — the R165 coherent
// pair already drives them; the catalog now names them) plus SIXTEEN
// digital lines on the same output latch, EACH line independently
//   * LATCH — a held 0/1 level, or
//   * PWM   — frequency + duty (the PwmGenerator contract, reused
//             verbatim: the level is a pure function of the absolute
//             sample index, so chunking can never glitch a line).
//
// The engine packs the 16 line levels into ONE uint word per sample:
// bit k = line k (the LogicCapture/PatternGenerator convention — the
// same words the LA side reads, so a rack stream is decodable as-is).
//
// THE CONTRACT (the twin of tools/mirrors/mirror_r212.py — 16/16 pins
// green BEFORE this file existed):
//   * default configs are LATCH(0) — a fresh rack drives nothing;
//   * a latch map holds its word forever (bit-exact);
//   * a PWM line's bit follows the exact PwmGenerator train (the
//     fs/4, duty-25% pin: 1,0,0,0 packing);
//   * chunk continuity: 10 x 100 words == 1 x 1000 words, word-exact
//     (every line's level is a pure function of the absolute index);
//   * Reset() restores the fresh state (all PWM positions to 0);
//   * 50% duty at fs 10k over 10000 words: EXACTLY 5000 high words.
//
// Honesty rules (the data-integrity doctrine):
//   * the configs are CLONED on construction — caller-side mutation
//     cannot change a running rack (the PatternGenerator precedent);
//   * a non-positive sample rate is refused EVEN FOR an all-latch
//     rack (a knob that does nothing is a lie — the R163 lesson);
//   * PWM lines inherit PwmGenerator's own guards (frequency > 0 and
//     < fs/2, duty in (0,1) exclusive) — one validation, never two.
//
// LAW-T (the audited-test doctrine): every test of this engine runs
// on DIGITAL-SIM provenance — a declared, deterministic simulation of
// the 16-line output latch. This is exactly the word stream the
// hardware epoch will put on the wire; only the source changes.
//
// Refusals (ArgumentException, the messages exact — mirror M pins):
//   "The rack sample rate must be positive and finite."
//   "The line configurations must not be null."
//   "The output rack needs exactly 16 line configurations."
//   "A line configuration must not be null."
// =====================================================================

using System;
using Enf.OcsFFT.Core.Channels;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A digital output line's mode: a held level or a PWM train.</summary>
    public enum OutputLineMode
    {
        /// <summary>The line holds LatchLevel (0 or 1) for every sample.</summary>
        Latch = 0,

        /// <summary>The line follows a PwmGenerator train (FrequencyHz + Duty).</summary>
        Pwm = 1
    }

    /// <summary>One digital output line's configuration.</summary>
    public sealed class OutputLineConfig
    {
        /// <summary>The line's mode (Latch by default — a fresh line drives 0).</summary>
        public OutputLineMode Mode = OutputLineMode.Latch;

        /// <summary>Latch mode: the held level.</summary>
        public bool LatchLevel;

        /// <summary>PWM mode: the train frequency, Hz (&gt; 0 and &lt; fs/2).</summary>
        public double FrequencyHz = 1000;

        /// <summary>PWM mode: the duty cycle, (0,1) exclusive.</summary>
        public double Duty = 0.5;
    }

    /// <summary>
    /// The 16-line digital output rack: per-line LATCH or PWM, packed
    /// into one uint word per sample (bit k = line k). Not an
    /// ISampleSource — the rack emits uint words, and keeping the type
    /// honest beats forcing one contract (the PatternGenerator rule).
    /// </summary>
    public sealed class OutputRack
    {
        private readonly OutputLineConfig[] _configs;
        private readonly PwmGenerator[] _pwm;
        private long _wordsEmitted;

        /// <summary>The rack's sample rate, Hz.</summary>
        public double SampleRateHz { get; private set; }

        /// <summary>Total words emitted since construction or Reset.</summary>
        public long WordsEmitted
        {
            get { return _wordsEmitted; }
        }

        /// <summary>
        /// Build the rack. The configs are CLONED (later caller-side
        /// mutation changes nothing); PWM lines are validated by the
        /// PwmGenerator contract itself.
        /// </summary>
        public OutputRack(double sampleRateHz, OutputLineConfig[] lines)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentException("The rack sample rate must be positive and finite.");
            if (lines == null)
                throw new ArgumentException("The line configurations must not be null.");
            if (lines.Length != ChannelCatalog.DigitalOutputCount)
                throw new ArgumentException(
                    "The output rack needs exactly " + ChannelCatalog.DigitalOutputCount +
                    " line configurations.");

            SampleRateHz = sampleRateHz;
            _configs = new OutputLineConfig[lines.Length];
            _pwm = new PwmGenerator[lines.Length];
            for (int k = 0; k < lines.Length; k++)
            {
                OutputLineConfig cfg = lines[k];
                if (cfg == null)
                    throw new ArgumentException("A line configuration must not be null.");
                OutputLineConfig clone = new OutputLineConfig();
                clone.Mode = cfg.Mode;
                clone.LatchLevel = cfg.LatchLevel;
                clone.FrequencyHz = cfg.FrequencyHz;
                clone.Duty = cfg.Duty;
                _configs[k] = clone;
                if (clone.Mode == OutputLineMode.Pwm)
                {
                    // The guard lives in ONE place: PwmGenerator's own
                    // contract (frequency/duty refusals pass through).
                    _pwm[k] = new PwmGenerator(sampleRateHz, clone.FrequencyHz, clone.Duty);
                }
            }
            Reset();
        }

        /// <summary>
        /// Sixteen fresh LATCH(0) configurations — the empty rack.
        /// </summary>
        public static OutputLineConfig[] DefaultConfigs()
        {
            var configs = new OutputLineConfig[ChannelCatalog.DigitalOutputCount];
            for (int k = 0; k < configs.Length; k++) configs[k] = new OutputLineConfig();
            return configs;
        }

        /// <summary>
        /// The next bus words (bit k = line k). Latch lines hold their
        /// bit; PWM lines follow their train — every level a pure
        /// function of the absolute sample index, so the result is
        /// identical no matter how the stream was chunked.
        /// </summary>
        public uint[] GenerateWords(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");

            var words = new uint[count];
            for (int k = 0; k < _configs.Length; k++)
            {
                uint bit = (uint)1 << k;
                if (_pwm[k] != null)
                {
                    double[] levels = _pwm[k].Generate(count);
                    for (int i = 0; i < count; i++)
                    {
                        if (levels[i] > 0.5) words[i] |= bit;
                    }
                }
                else if (_configs[k].LatchLevel)
                {
                    for (int i = 0; i < count; i++) words[i] |= bit;
                }
            }
            _wordsEmitted += count;
            return words;
        }

        /// <summary>Return every line to its fresh state (PWM positions to 0).</summary>
        public void Reset()
        {
            for (int k = 0; k < _pwm.Length; k++)
            {
                if (_pwm[k] != null) _pwm[k].Reset();
            }
            _wordsEmitted = 0;
        }
    }
}
