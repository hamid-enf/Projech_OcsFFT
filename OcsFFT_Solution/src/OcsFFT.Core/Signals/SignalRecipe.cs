// =====================================================================
// ENF OcsFFT — Core / Signals / SignalRecipe.cs
// ---------------------------------------------------------------------------
// The standardized signal definition ("Create Signal"). A recipe fully and
// reproducibly describes a signal: kind + parameters + sample rate + seed.
// Recipes round-trip through JSON (ConfigStore patterns), so a signal built
// in the UI is stored, shared and regenerated bit-identically later —
// the standardized-create requirement from the ENF brief.
//
// SignalFactory turns a validated recipe into a live ISampleSource (or a
// PwmGenerator for the digital PWM kind — also an ISampleSource).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R183: one arbitrary-kind signal layer in a channel's multi-kind mixer stack.
    /// Every layer holds a full SignalRecipe (FM, ASK, Sweep, Pulse, Tones, Harmonics, BPSK, etc.)
    /// with independent mute/enable and linear mixing weight.</summary>
    public sealed class SignalLayerRecipe
    {
        public string Name;
        public bool Enabled;
        public double Gain;
        public SignalRecipe Recipe;

        public SignalLayerRecipe()
        {
            Name = "";
            Enabled = true;
            Gain = 1.0;
        }

        public Dictionary<string, object> ToDict()
        {
            var d = new Dictionary<string, object>
            {
                { "name", Name ?? "" },
                { "enabled", Enabled },
                { "gain", Gain }
            };
            if (Recipe != null) d["recipe"] = Recipe.ToDict();
            return d;
        }

        public static SignalLayerRecipe FromDict(object raw)
        {
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return null;
            object inner = Dicts.Get(dict, "recipe");
            if (!(inner is IDictionary<string, object>)) return null;
            var layer = new SignalLayerRecipe();
            layer.Name = Dicts.AsString(dict, "name", "");
            layer.Enabled = Dicts.AsBool(dict, "enabled", true);
            layer.Gain = Dicts.AsDouble(dict, "gain", 1.0);
            layer.Recipe = SignalRecipe.FromDict(inner);
            return layer;
        }
    }

    /// <summary>R183: sample-synchronous superposition of a base ISampleSource
    /// plus N arbitrary-kind weighted ISampleSource layers.</summary>
    public sealed class LayeredSampleSource : ISampleSource
    {
        private readonly ISampleSource _baseSource;
        private readonly ISampleSource[] _layers;
        private readonly double[] _gains;
        private readonly double _baseGain;

        public double SampleRateHz { get { return _baseSource.SampleRateHz; } }
        public long SamplesEmitted { get; private set; }

        public LayeredSampleSource(ISampleSource baseSource, ISampleSource[] layers, double[] gains, double baseGain = 1.0)
        {
            if (baseSource == null) throw new ArgumentNullException("baseSource");
            _baseSource = baseSource;
            _layers = layers ?? new ISampleSource[0];
            _gains = gains ?? new double[0];
            _baseGain = baseGain;
        }

        public void Reset()
        {
            _baseSource.Reset();
            for (int i = 0; i < _layers.Length; i++)
            {
                if (_layers[i] != null) _layers[i].Reset();
            }
            SamplesEmitted = 0;
        }

        public double[] Generate(int count)
        {
            double[] acc = _baseSource.Generate(count);
            int n = acc.Length;
            if (_baseGain != 1.0)
            {
                if (_baseGain == 0.0)
                {
                    Array.Clear(acc, 0, n);
                }
                else
                {
                    for (int i = 0; i < n; i++) acc[i] *= _baseGain;
                }
            }
            for (int k = 0; k < _layers.Length && k < _gains.Length; k++)
            {
                ISampleSource layer = _layers[k];
                double g = _gains[k];
                if (layer == null || g == 0.0) continue;
                double[] sub = layer.Generate(n);
                int m = Math.Min(n, sub.Length);
                for (int i = 0; i < m; i++)
                {
                    acc[i] += g * sub[i];
                }
            }
            SamplesEmitted += n;
            return acc;
        }
    }
    /// <summary>What kind of source a recipe describes.</summary>
    public enum SignalRecipeKind
    {
        /// <summary>Sum of shaped tones + noise + DC (SignalGenerator).</summary>
        Tones,
        /// <summary>Frequency sweep / chirp (SweepGenerator).</summary>
        Sweep,
        /// <summary>Sample table playback (ArbitrarySignal).</summary>
        Arbitrary,
        /// <summary>Amplitude modulation of a carrier by a sub-recipe.</summary>
        Am,
        /// <summary>Frequency modulation of a carrier by a sub-recipe.</summary>
        Fm,
        /// <summary>Phase modulation of a carrier by a sub-recipe (R157).</summary>
        Pm,
        /// <summary>Continuous-phase 2-FSK keyed by a sub-recipe (R157).</summary>
        Fsk,
        /// <summary>Binary phase shift keying by a sub-recipe (R157).</summary>
        Bpsk,
        /// <summary>Amplitude shift keying by a sub-recipe (R157).</summary>
        Ask,
        /// <summary>A sine carrier plus a weighted sub-recipe (R157).</summary>
        Sum,
        /// <summary>R222 (SL-7): double-sideband suppressed carrier.</summary>
        DsbSc,
        /// <summary>R222 (SL-7): N-frequency FSK (3FSK/4FSK…).</summary>
        MultiFsk,
        /// <summary>R222 (SL-7): QPSK (4-quadrant phase keying).</summary>
        Qpsk,
        /// <summary>R222 (SL-10): IQ generation — I on DAC-A, Q on DAC-B
        /// (the constellation from ModulationMath; PRBS symbols).</summary>
        Iq,
        /// <summary>The segment playlist: sub-recipe steps, looping (R159).</summary>
        Sequence,
        /// <summary>The N-cycle gated output (R159; SequenceSource.Burst).</summary>
        Burst,
        /// <summary>A first-class pulse train (R160; PulseSource).</summary>
        Pulse,
        /// <summary>The built-in arb library / user formula (R160; WaveformLibrary).</summary>
        Library,
        /// <summary>PRBS from a maximal Galois LFSR (R163; PrbsGenerator).</summary>
        Prbs,
        /// <summary>Seeded Gaussian noise with an adjustable-bandwidth
        /// one-pole filter (R163; SignalGenerator + FilteredSource).</summary>
        NoiseBand,
        /// <summary>The per-harmonic amplitude/phase editor (R163; rides
        /// the Tones engine - a harmonic recipe IS a structured Tones
        /// recipe with frequency = k*f0).</summary>
        Harmonic,
        /// <summary>Digital 0/1 PWM train (PwmGenerator).</summary>
        Pwm
    }

    public static class SignalRecipeKindExtensions
    {
        public static string ConfigValue(this SignalRecipeKind value)
        {
            switch (value)
            {
                case SignalRecipeKind.Sweep: return "sweep";
                case SignalRecipeKind.Arbitrary: return "arbitrary";
                case SignalRecipeKind.Am: return "am";
                case SignalRecipeKind.Fm: return "fm";
                case SignalRecipeKind.Pm: return "pm";
                case SignalRecipeKind.Fsk: return "fsk";
                case SignalRecipeKind.Bpsk: return "bpsk";
                case SignalRecipeKind.Ask: return "ask";
                case SignalRecipeKind.Sum: return "sum";
                case SignalRecipeKind.DsbSc: return "dsbsc";
                case SignalRecipeKind.MultiFsk: return "multifsk";
                case SignalRecipeKind.Qpsk: return "qpsk";
                case SignalRecipeKind.Iq: return "iq";
                case SignalRecipeKind.Sequence: return "sequence";
                case SignalRecipeKind.Burst: return "burst";
                case SignalRecipeKind.Pulse: return "pulse";
                case SignalRecipeKind.Library: return "library";
                case SignalRecipeKind.Prbs: return "prbs";
                case SignalRecipeKind.NoiseBand: return "noise";
                case SignalRecipeKind.Harmonic: return "harmonic";
                case SignalRecipeKind.Pwm: return "pwm";
                default: return "tones";
            }
        }

        public static string Label(this SignalRecipeKind value)
        {
            switch (value)
            {
                case SignalRecipeKind.Sweep: return "Sweep";
                case SignalRecipeKind.Arbitrary: return "Arbitrary";
                case SignalRecipeKind.Am: return "AM";
                case SignalRecipeKind.Fm: return "FM";
                case SignalRecipeKind.Pm: return "PM";
                case SignalRecipeKind.Fsk: return "FSK";
                case SignalRecipeKind.Bpsk: return "BPSK";
                case SignalRecipeKind.Ask: return "ASK";
                case SignalRecipeKind.Sum: return "Sum";
                case SignalRecipeKind.DsbSc: return "DSB-SC";
                case SignalRecipeKind.MultiFsk: return "Multi-FSK";
                case SignalRecipeKind.Qpsk: return "QPSK";
                case SignalRecipeKind.Iq: return "IQ";
                case SignalRecipeKind.Sequence: return "Sequence";
                case SignalRecipeKind.Burst: return "Burst";
                case SignalRecipeKind.Pulse: return "Pulse";
                case SignalRecipeKind.Library: return "Arb Library";
                case SignalRecipeKind.Prbs: return "PRBS";
                case SignalRecipeKind.NoiseBand: return "Noise";
                case SignalRecipeKind.Harmonic: return "Harmonics";
                case SignalRecipeKind.Pwm: return "PWM";
                default: return "Tones";
            }
        }

        public static SignalRecipeKind Coerce(object raw, SignalRecipeKind fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    public static class WaveShapeExtensions
    {
        public static string ConfigValue(this WaveShape value)
        {
            switch (value)
            {
                case WaveShape.Square: return "square";
                case WaveShape.Triangle: return "triangle";
                case WaveShape.Sawtooth: return "sawtooth";
                default: return "sine";
            }
        }

        public static string Label(this WaveShape value)
        {
            switch (value)
            {
                case WaveShape.Square: return "Square";
                case WaveShape.Triangle: return "Triangle";
                case WaveShape.Sawtooth: return "Sawtooth";
                default: return "Sine";
            }
        }

        public static WaveShape Coerce(object raw, WaveShape fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    public static class SweepModeExtensions
    {
        public static string ConfigValue(this SweepMode value)
        {
            if (value == SweepMode.Exponential) return "exponential";
            if (value == SweepMode.Step) return "step";
            return value == SweepMode.List ? "list" : "linear";
        }

        public static string Label(this SweepMode value)
        {
            if (value == SweepMode.Exponential) return "Exponential";
            if (value == SweepMode.Step) return "Step";
            return value == SweepMode.List ? "List" : "Linear";
        }

        public static SweepMode Coerce(object raw, SweepMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>R222 (SL-5, the Keysight canon): how a sequence ADVANCES —
    /// Auto (free-run loop, the classic) or Trigger (each step boundary
    /// waits for the software trigger).</summary>
    public enum SequenceAdvanceMode
    {
        Auto,
        Trigger
    }

    public static class SequenceAdvanceModeExtensions
    {
        public static string ConfigValue(this SequenceAdvanceMode value)
        {
            return value == SequenceAdvanceMode.Trigger ? "trigger" : "auto";
        }

        public static string Label(this SequenceAdvanceMode value)
        {
            return value == SequenceAdvanceMode.Trigger ? "Trigger" : "Auto";
        }

        public static SequenceAdvanceMode Coerce(object raw, SequenceAdvanceMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>R220 (SL-4): the sweep's TARGET — frequency (the classic),
    /// amplitude (a fixed carrier whose level glides), or both (the Siglent
    /// Freq &amp; Ampl canon). The amplitude glide is linear in volts.</summary>
    public static class SweepTargetExtensions
    {
        public static string ConfigValue(this SweepTarget value)
        {
            if (value == SweepTarget.Amplitude) return "amplitude";
            return value == SweepTarget.FrequencyAndAmplitude ? "freq_ampl" : "frequency";
        }

        public static string Label(this SweepTarget value)
        {
            if (value == SweepTarget.Amplitude) return "Amplitude";
            return value == SweepTarget.FrequencyAndAmplitude ? "Freq & Ampl" : "Frequency";
        }

        public static SweepTarget Coerce(object raw, SweepTarget fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>One tone of a Tones recipe.</summary>
    public sealed class ToneRecipe
    {
        public double FrequencyHz;
        public double Amplitude;
        public double PhaseDeg;
        public WaveShape Shape;
        public double Duty;

        public ToneRecipe()
        {
            Shape = WaveShape.Sine;
            Duty = 0.5;
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "frequency_hz", FrequencyHz },
                { "amplitude", Amplitude },
                { "phase_deg", PhaseDeg },
                { "shape", Shape.ConfigValue() },
                { "duty", Duty }
            };
        }

        public static ToneRecipe FromDict(object raw)
        {
            var tone = new ToneRecipe();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return tone;
            tone.FrequencyHz = Dicts.AsDouble(dict, "frequency_hz", 0);
            tone.Amplitude = Dicts.AsDouble(dict, "amplitude", 0);
            tone.PhaseDeg = Dicts.AsDouble(dict, "phase_deg", 0);
            tone.Shape = WaveShapeExtensions.Coerce(Dicts.Get(dict, "shape"), WaveShape.Sine);
            tone.Duty = Dicts.AsDouble(dict, "duty", 0.5);
            return tone;
        }
    }

    /// <summary>One sequence step: a sub-recipe played for a duration,
    /// repeated (R159). The creative angle: each step's waveform is ANY
    /// recipe — the competitors' sequence steps are fixed waveform
    /// lists.</summary>
    public sealed class SequenceStepRecipe
    {
        public SignalRecipe Recipe;
        public double DurationSec;
        public int Repeats = 1;
        // R222 (SL-5, the Keysight Sync/Marker canon): per-step output flags.
        // They ride the recipe + the live step readout; routing them onto the
        // 16 output lines lands with the transport epoch (Phase 7) — honestly
        // documented, never silently faked.
        public bool SyncFlag;
        public bool MarkerFlag;

        public Dictionary<string, object> ToDict()
        {
            var dict = new Dictionary<string, object>
            {
                { "duration_sec", DurationSec },
                { "repeats", Repeats },
                { "sync", SyncFlag },
                { "marker", MarkerFlag }
            };
            if (Recipe != null) dict["recipe"] = Recipe.ToDict();
            return dict;
        }

        public static SequenceStepRecipe FromDict(object raw)
        {
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return null;
            var step = new SequenceStepRecipe();
            step.DurationSec = Dicts.AsDouble(dict, "duration_sec", 0);
            step.Repeats = Dicts.AsInt(dict, "repeats", 1);
            step.SyncFlag = Dicts.AsBool(dict, "sync", false);
            step.MarkerFlag = Dicts.AsBool(dict, "marker", false);
            object recipe = Dicts.Get(dict, "recipe");
            if (recipe is IDictionary<string, object>)
            {
                step.Recipe = SignalRecipe.FromDict(recipe);
            }
            return step;
        }
    }

    /// <summary>A standardized, serializable signal definition.</summary>
    public sealed class SignalRecipe
    {
        public SignalRecipeKind Kind;
        public double SampleRateHz;
        public int Seed;

        // Tones
        public double DcOffset;
        public double NoiseRms;
        public List<ToneRecipe> Tones;

        // Sweep
        public double SweepStartHz;
        public double SweepEndHz;
        public double SweepPeriodSec;
        public SweepMode SweepMode;

        // Arbitrary
        public double[] Table;

        // AM / FM
        public double CarrierHz;
        public double CarrierAmplitude;
        public SignalRecipe Modulator;
        public double Depth;        // AM / ASK
        public double DeviationHz;  // FM
        public double MarkHz;               // FSK mark (space = CarrierHz)
        public double PhaseDeviationDeg;    // PM (degrees — the instrument convention)
        public double SumWeight;            // Sum (gain on the modulator)

        // Sweep list (SweepMode.List)
        public double[] SweepListHz;
        public double SweepDwellSec;

        // R220 (SL-4, the Siglent canon): WHAT the sweep sweeps, the step
        // count, and the amplitude range. Defaults keep the classic
        // behaviour (frequency sweep, constant 1 V) — old recipes round-trip
        // byte-identically.
        public SweepTarget SweepTarget;
        public double SweepAmplitudeStart;
        public double SweepAmplitudeEnd;
        public int SweepStepCount;
        /// <summary>R179: seamless Up-Down (triangle) sweep — returns smoothly to
        /// start frequency and start amplitude at period wrap without a cliff.</summary>
        public bool SweepBidirectional;
        /// <summary>Opt into an initial carrier phase of zero. Missing in
        /// legacy recipes means false (the historical advance-first origin).</summary>
        public bool SweepZeroPhase;

        // R222 (SL-7): the Multi-FSK tone table (3FSK/4FSK…).
        public double[] FskTonesHz;
        // R222 (SL-10): the IQ constellation order (4 = QPSK grid, 16/64 =
        // square QAM — ModulationMath's unit-power grids) and the symbol
        // rate. The symbols come from a seeded PRBS (deterministic).
        public int IqOrder;
        public double SymbolRateHz;
        // R222 (SL-5): the sequence's advance law — Auto (free-run loop, the
        // classic) or Trigger (each step boundary WAITS for the software
        // trigger; the lab gets an Advance button).
        public SequenceAdvanceMode SeqAdvanceMode;

        // PWM
        public double PwmFrequencyHz;
        public double PwmDuty;

        // Sequence (R159)
        public List<SequenceStepRecipe> Steps;

        // R282at-B24 (his order — the V4 report's HAL idea, the useful
        // 20%): the channel's IMPERFECTIONS. Applied by Create to EVERY
        // kind (unlike NoiseRms, which only the tone-mix kinds carry) —
        // a bench can poison the stream on purpose and watch the guards
        // eat it. Deterministic: the seeded LCG replays byte-identically.
        public double NoiseSigmaVolts;       // extra Gaussian σ per sample (0 = off)
        public double DroopPercentPerSecond; // linear amplitude decay (0 = off; 100 = gone in 1 s)
        public int RuntEveryNPulses;         // 0 = off; every N-th high pulse at the fraction
        public double RuntAmplitudeFraction; // 0..1 of the pulse's own excursion
        public int ImperfectionSeed;         // 0 = the fixed default seed

        // Burst (R159)
        public double BurstDurationSec;
        public double BurstPeriodSec;
        public int BurstCount = 1;
        public double BurstIdleLevel;

        // Pulse (R160) - the width is the 50% distance
        public double PulsePeriodSec;
        public double PulseWidthSec;
        public double PulseDelaySec;
        public double PulseRiseSec;
        public double PulseFallSec;
        public double PulseHighLevel;
        public double PulseLowLevel;

        // Arb library (R160) - LibraryName is a preset or "Expression"
        public string LibraryName;
        public int LibraryPoints;
        public string LibraryExpression;

        // PRBS (R163)
        public int PrbsOrder = 7;
        public double PrbsBitRateHz;
        public uint PrbsSeed = 127;

        // Noise (R163) - NoiseRms and Seed are the EXISTING Tones fields,
        // reused; the cutoff and the opt-in output-RMS mode are separate
        public double NoiseCutoffHz;
        /// <summary>Opt-in stationary output RMS for white-noise filtering.
        /// False preserves the pre-filter RMS of existing recipes.</summary>
        public bool NoiseNormalizeOutputRms;

        // Harmonic editor (R163) - arrays are parallel, k = index + 1
        public double HarmonicFundamentalHz;
        public double[] HarmonicAmps = new double[0];
        public double[] HarmonicPhasesDeg = new double[0];

        // Dual-channel output (R165, G9) - channel B is an OVERLAY valid for
        // every kind: null = the classic single-channel behaviour. The nested
        // recipe follows the Modulator precedent.
        public SignalRecipe ChannelB;
        /// <summary>Track coupling: B's FIRST tone frequency := A's FIRST
        /// tone frequency x ratio. 0 = off (B keeps its authored
        /// frequency).</summary>
        public double ChannelBTrackRatio;
        /// <summary>Mutual AM: b_out[i] = b[i] * (1 + depth * a[i]) - the
        /// existing AM convention at the pair level. 0 = off.</summary>
        public double ChannelBMutualAmDepth;
        /// <summary>The summed output a[i] + b_out[i] (how a 2-channel AWG
        /// drives one load).</summary>
        public bool ChannelBSumEnabled;

        /// <summary>R188: enables or mutes Layer 0 (Base) when stacking overlay layers
        /// (defaults to true so all single-layer and legacy recipes behave identically).</summary>
        public bool BaseEnabled = true;

        /// <summary>R183: universal multi-kind signal stack — stack any number of
        /// FM, ASK, AM, Sweep, Pulse, Tones, Harmonics, PRBS, or Arb layers onto
        /// this channel with per-layer enable and gain.</summary>
        public List<SignalLayerRecipe> Layers;

        public SignalRecipe()
        {
            Kind = SignalRecipeKind.Tones;
            SampleRateHz = 48000;
            Seed = 1;
            Tones = new List<ToneRecipe>();
            SweepMode = SweepMode.Linear;
            Table = new double[0];
            SweepListHz = new double[0];
            SweepTarget = SweepTarget.Frequency;
            SweepAmplitudeStart = 1.0;
            SweepAmplitudeEnd = 1.0;
            SweepStepCount = 10;
            FskTonesHz = new double[0];
            IqOrder = 16;
            SymbolRateHz = 1000;
            SeqAdvanceMode = SequenceAdvanceMode.Auto;
            SumWeight = 0.5;
            Steps = new List<SequenceStepRecipe>();
            Layers = new List<SignalLayerRecipe>();
            BurstCount = 1;
            LibraryName = "Sinc";
            LibraryPoints = 128;
            LibraryExpression = "";
        }

        // ------------------------------------------------------------------
        // Serialization (repair-not-reject, like every persisted model)
        // ------------------------------------------------------------------
        public Dictionary<string, object> ToDict()
        {
            var tones = new List<object>();
            if (Tones != null)
            {
                foreach (ToneRecipe t in Tones) tones.Add(t.ToDict());
            }
            var table = new List<object>();
            if (Table != null)
            {
                foreach (double v in Table) table.Add(v);
            }
            var fskTonesList = new List<object>();
            if (FskTonesHz != null)
            {
                foreach (double f in FskTonesHz) fskTonesList.Add(f);
            }

            var dict = new Dictionary<string, object>
            {
                { "kind", Kind.ConfigValue() },
                { "sample_rate_hz", SampleRateHz },
                { "seed", Seed },
                { "imperfection_noise_sigma_v", NoiseSigmaVolts },
                { "imperfection_droop_pct_per_s", DroopPercentPerSecond },
                { "imperfection_runt_every", RuntEveryNPulses },
                { "imperfection_runt_fraction", RuntAmplitudeFraction },
                { "imperfection_seed", ImperfectionSeed },
                { "dc_offset", DcOffset },
                { "noise_rms", NoiseRms },
                { "tones", tones },
                { "sweep_start_hz", SweepStartHz },
                { "sweep_end_hz", SweepEndHz },
                { "sweep_period_sec", SweepPeriodSec },
                { "sweep_mode", SweepMode.ConfigValue() },
                { "sweep_target", SweepTarget.ConfigValue() },
                { "sweep_ampl_start", SweepAmplitudeStart },
                { "sweep_ampl_end", SweepAmplitudeEnd },
                { "sweep_step_count", SweepStepCount },
                { "sweep_bidirectional", SweepBidirectional },
                { "fsk_tones_hz", fskTonesList },
                { "iq_order", IqOrder },
                { "symbol_rate_hz", SymbolRateHz },
                { "seq_advance_mode", SeqAdvanceMode.ConfigValue() },
                { "table", table },
                { "carrier_hz", CarrierHz },
                { "carrier_amplitude", CarrierAmplitude },
                { "depth", Depth },
                { "deviation_hz", DeviationHz },
                { "pwm_frequency_hz", PwmFrequencyHz },
                { "pwm_duty", PwmDuty },
                { "mark_hz", MarkHz },
                { "phase_deviation_deg", PhaseDeviationDeg },
                { "sum_weight", SumWeight },
                { "sweep_dwell_sec", SweepDwellSec },
                { "burst_duration_sec", BurstDurationSec },
                { "burst_period_sec", BurstPeriodSec },
                { "burst_count", BurstCount },
                { "burst_idle_level", BurstIdleLevel },
                { "pulse_period_sec", PulsePeriodSec },
                { "pulse_width_sec", PulseWidthSec },
                { "pulse_delay_sec", PulseDelaySec },
                { "pulse_rise_sec", PulseRiseSec },
                { "pulse_fall_sec", PulseFallSec },
                { "pulse_high_level", PulseHighLevel },
                { "pulse_low_level", PulseLowLevel },
                { "library_name", LibraryName },
                { "library_points", LibraryPoints },
                { "library_expression", LibraryExpression },
                { "prbs_order", PrbsOrder },
                { "prbs_bit_rate_hz", PrbsBitRateHz },
                { "prbs_seed", (long)PrbsSeed },
                { "noise_cutoff_hz", NoiseCutoffHz },
                { "harmonic_fundamental_hz", HarmonicFundamentalHz },
                { "harmonic_amps", DoublesToList(HarmonicAmps) },
                { "harmonic_phases_deg", DoublesToList(HarmonicPhasesDeg) },
                { "channel_b_track_ratio", ChannelBTrackRatio },
                { "channel_b_mutual_am_depth", ChannelBMutualAmDepth },
                { "channel_b_sum", ChannelBSumEnabled }
            };
            // Omit the opt-in key from old/default recipes for backward
            // compatibility; absence has always meant pre-filter RMS.
            if (NoiseNormalizeOutputRms) dict["noise_normalize_output_rms"] = true;
            // Omit the opt-in phase key for unchanged legacy/default recipes.
            if (SweepZeroPhase) dict["sweep_zero_phase"] = true;
            if (ChannelB != null) dict["channel_b"] = ChannelB.ToDict();
            var sweepList = new List<object>();
            if (SweepListHz != null)
            {
                foreach (double v in SweepListHz) sweepList.Add(v);
            }
            dict["sweep_list_hz"] = sweepList;
            var steps = new List<object>();
            if (Steps != null)
            {
                foreach (SequenceStepRecipe s in Steps) steps.Add(s.ToDict());
            }
            dict["steps"] = steps;
            if (!BaseEnabled)
            {
                dict["base_enabled"] = false;
            }
            if (Layers != null && Layers.Count > 0)
            {
                var layerList = new List<object>();
                foreach (SignalLayerRecipe l in Layers)
                {
                    if (l != null && l.Recipe != null) layerList.Add(l.ToDict());
                }
                dict["layers"] = layerList;
            }
            if (Modulator != null) dict["modulator"] = Modulator.ToDict();
            return dict;
        }

        /// <summary>R165 (G9): build channel B's recipe - the nested
        /// recipe cloned via the round-trip (one engine), with the track
        /// transform applied: B's FIRST tone's frequency := A's FIRST
        /// tone's frequency x ratio (the authored frequency is
        /// overridden, like a coupled AWG's greyed-out readout). Returns
        /// null when channel B is off.</summary>
        public SignalRecipe BuildChannelB()
        {
            if (ChannelB == null) return null;
            SignalRecipe b = FromDict(ChannelB.ToDict());
            if (ChannelBTrackRatio > 0)
            {
                if (Kind != SignalRecipeKind.Tones || Tones.Count == 0
                    || b.Kind != SignalRecipeKind.Tones || b.Tones.Count == 0)
                {
                    throw new InvalidOperationException(
                        "Tracking needs a Tones recipe with at least one tone on both channels.");
                }
                b.Tones[0].FrequencyHz = Tones[0].FrequencyHz * ChannelBTrackRatio;
            }
            return b;
        }

        private static List<object> DoublesToList(double[] values)
        {
            var list = new List<object>();
            if (values != null)
            {
                foreach (double v in values) list.Add(v);
            }
            return list;
        }

        private static double[] ListToDoubles(object raw)
        {
            var list = raw as System.Collections.IList;
            if (list == null) return new double[0];
            var values = new List<double>();
            foreach (object v in list)
            {
                if (v is double) values.Add((double)v);
                else if (v is int) values.Add((int)v);
                else if (v is long) values.Add((long)v);
                else if (v is decimal) values.Add((double)(decimal)v);
                else if (v is string)
                {
                    double parsed;
                    if (double.TryParse((string)v, out parsed)) values.Add(parsed);
                }
            }
            return values.ToArray();
        }

        private const int MaxNestingDepth = 16;

        public static SignalRecipe FromDict(object raw)
        {
            return FromDict(raw, 0);
        }

        internal static SignalRecipe FromDict(object raw, int depth)
        {
            if (depth > MaxNestingDepth)
                throw new InvalidOperationException("Signal recipe nesting exceeds maximum depth (" + MaxNestingDepth + ").");
            var recipe = new SignalRecipe();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return recipe;

            recipe.Kind = SignalRecipeKindExtensions.Coerce(Dicts.Get(dict, "kind"), SignalRecipeKind.Tones);
            recipe.SampleRateHz = Dicts.AsDouble(dict, "sample_rate_hz", 48000);
            recipe.Seed = Dicts.AsInt(dict, "seed", 1);
            recipe.NoiseSigmaVolts = Dicts.AsDouble(dict, "imperfection_noise_sigma_v", 0);
            recipe.DroopPercentPerSecond = Dicts.AsDouble(dict, "imperfection_droop_pct_per_s", 0);
            recipe.RuntEveryNPulses = Dicts.AsInt(dict, "imperfection_runt_every", 0);
            recipe.RuntAmplitudeFraction = Dicts.AsDouble(dict, "imperfection_runt_fraction", 0.4);
            recipe.ImperfectionSeed = Dicts.AsInt(dict, "imperfection_seed", 0);
            recipe.DcOffset = Dicts.AsDouble(dict, "dc_offset", 0);
            recipe.NoiseRms = Dicts.AsDouble(dict, "noise_rms", 0);
            recipe.SweepStartHz = Dicts.AsDouble(dict, "sweep_start_hz", 0);
            recipe.SweepEndHz = Dicts.AsDouble(dict, "sweep_end_hz", 0);
            recipe.SweepPeriodSec = Dicts.AsDouble(dict, "sweep_period_sec", 0);
            recipe.SweepMode = SweepModeExtensions.Coerce(Dicts.Get(dict, "sweep_mode"), SweepMode.Linear);
            recipe.SweepTarget = SweepTargetExtensions.Coerce(Dicts.Get(dict, "sweep_target"), SweepTarget.Frequency);
            recipe.SweepAmplitudeStart = Dicts.AsDouble(dict, "sweep_ampl_start", 1.0);
            recipe.SweepAmplitudeEnd = Dicts.AsDouble(dict, "sweep_ampl_end", 1.0);
            recipe.SweepStepCount = Dicts.AsInt(dict, "sweep_step_count", 10);
            recipe.SweepBidirectional = Dicts.AsBool(dict, "sweep_bidirectional", false);
            recipe.SweepZeroPhase = Dicts.AsBool(dict, "sweep_zero_phase", false);
            recipe.FskTonesHz = ListToDoubles(Dicts.Get(dict, "fsk_tones_hz"));
            recipe.IqOrder = Dicts.AsInt(dict, "iq_order", 16);
            recipe.SymbolRateHz = Dicts.AsDouble(dict, "symbol_rate_hz", 1000);
            recipe.SeqAdvanceMode = SequenceAdvanceModeExtensions.Coerce(
                Dicts.Get(dict, "seq_advance_mode"), SequenceAdvanceMode.Auto);
            recipe.CarrierHz = Dicts.AsDouble(dict, "carrier_hz", 0);
            recipe.CarrierAmplitude = Dicts.AsDouble(dict, "carrier_amplitude", 0);
            recipe.Depth = Dicts.AsDouble(dict, "depth", 0);
            recipe.DeviationHz = Dicts.AsDouble(dict, "deviation_hz", 0);
            recipe.PwmFrequencyHz = Dicts.AsDouble(dict, "pwm_frequency_hz", 0);
            recipe.PwmDuty = Dicts.AsDouble(dict, "pwm_duty", 0.5);
            recipe.MarkHz = Dicts.AsDouble(dict, "mark_hz", 0);
            recipe.PhaseDeviationDeg = Dicts.AsDouble(dict, "phase_deviation_deg", 0);
            recipe.SumWeight = Dicts.AsDouble(dict, "sum_weight", 0.5);
            recipe.SweepDwellSec = Dicts.AsDouble(dict, "sweep_dwell_sec", 0);
            recipe.BurstDurationSec = Dicts.AsDouble(dict, "burst_duration_sec", 0);
            recipe.BurstPeriodSec = Dicts.AsDouble(dict, "burst_period_sec", 0);
            recipe.BurstCount = Dicts.AsInt(dict, "burst_count", 1);
            recipe.BurstIdleLevel = Dicts.AsDouble(dict, "burst_idle_level", 0);
            recipe.PulsePeriodSec = Dicts.AsDouble(dict, "pulse_period_sec", 0);
            recipe.PulseWidthSec = Dicts.AsDouble(dict, "pulse_width_sec", 0);
            recipe.PulseDelaySec = Dicts.AsDouble(dict, "pulse_delay_sec", 0);
            recipe.PulseRiseSec = Dicts.AsDouble(dict, "pulse_rise_sec", 0);
            recipe.PulseFallSec = Dicts.AsDouble(dict, "pulse_fall_sec", 0);
            recipe.PulseHighLevel = Dicts.AsDouble(dict, "pulse_high_level", 0);
            recipe.PulseLowLevel = Dicts.AsDouble(dict, "pulse_low_level", 0);
            recipe.LibraryName = Dicts.AsString(dict, "library_name", "Sinc");
            recipe.LibraryPoints = Dicts.AsInt(dict, "library_points", 128);
            recipe.LibraryExpression = Dicts.AsString(dict, "library_expression", "");
            recipe.PrbsOrder = Dicts.AsInt(dict, "prbs_order", 7);
            recipe.PrbsBitRateHz = Dicts.AsDouble(dict, "prbs_bit_rate_hz", 0);
            recipe.PrbsSeed = (uint)Dicts.AsLong(dict, "prbs_seed", 127);
            recipe.NoiseCutoffHz = Dicts.AsDouble(dict, "noise_cutoff_hz", 0);
            recipe.NoiseNormalizeOutputRms = Dicts.AsBool(dict, "noise_normalize_output_rms", false);
            recipe.HarmonicFundamentalHz = Dicts.AsDouble(dict, "harmonic_fundamental_hz", 0);
            recipe.HarmonicAmps = ListToDoubles(Dicts.Get(dict, "harmonic_amps"));
            recipe.HarmonicPhasesDeg = ListToDoubles(Dicts.Get(dict, "harmonic_phases_deg"));
            recipe.ChannelBTrackRatio = Dicts.AsDouble(dict, "channel_b_track_ratio", 0);
            recipe.ChannelBMutualAmDepth = Dicts.AsDouble(dict, "channel_b_mutual_am_depth", 0);
            recipe.ChannelBSumEnabled = Dicts.AsBool(dict, "channel_b_sum", false);
            object channelB = Dicts.Get(dict, "channel_b");
            if (channelB != null) recipe.ChannelB = FromDict(channelB, depth + 1);

            var tones = Dicts.Get(dict, "tones") as System.Collections.IList;
            if (tones != null)
            {
                foreach (object t in tones) recipe.Tones.Add(ToneRecipe.FromDict(t));
            }
            var table = Dicts.Get(dict, "table") as System.Collections.IList;
            if (table != null)
            {
                var values = new List<double>();
                foreach (object v in table)
                {
                    if (v is double) values.Add((double)v);
                    else if (v is int) values.Add((int)v);
                    else if (v is long) values.Add((long)v);
                    else if (v is decimal) values.Add((double)(decimal)v); // defense-in-depth (Json.Read already normalizes)
                    else if (v is string)
                    {
                        double parsed;
                        if (double.TryParse((string)v, out parsed)) values.Add(parsed);
                    }
                }
                recipe.Table = values.ToArray();
            }
            var sweepList = Dicts.Get(dict, "sweep_list_hz") as System.Collections.IList;
            if (sweepList != null)
            {
                var freqs = new List<double>();
                foreach (object v in sweepList)
                {
                    if (v is double) freqs.Add((double)v);
                    else if (v is int) freqs.Add((int)v);
                    else if (v is long) freqs.Add((long)v);
                    else if (v is decimal) freqs.Add((double)(decimal)v);
                    else if (v is string)
                    {
                        double parsed;
                        if (double.TryParse((string)v, out parsed)) freqs.Add(parsed);
                    }
                }
                recipe.SweepListHz = freqs.ToArray();
            }
            var steps = Dicts.Get(dict, "steps") as System.Collections.IList;
            if (steps != null)
            {
                foreach (object s in steps)
                {
                    SequenceStepRecipe step = SequenceStepRecipe.FromDict(s);
                    if (step != null && step.Recipe != null) recipe.Steps.Add(step);
                }
            }
            recipe.BaseEnabled = Dicts.AsBool(dict, "base_enabled", true);
            var layers = Dicts.Get(dict, "layers") as System.Collections.IList;
            if (layers != null)
            {
                foreach (object l in layers)
                {
                    SignalLayerRecipe layer = SignalLayerRecipe.FromDict(l);
                    if (layer != null && layer.Recipe != null) recipe.Layers.Add(layer);
                }
            }
            object modulator = Dicts.Get(dict, "modulator");
            if (modulator is IDictionary<string, object>)
            {
                recipe.Modulator = FromDict(modulator, depth + 1);
            }
            return recipe;
        }

        /// <summary>Human-readable one-liner for lists and logs.</summary>
        public string Describe()
        {
            switch (Kind)
            {
                case SignalRecipeKind.Sweep:
                    string ampl = SweepTarget == SweepTarget.Frequency ? ""
                        : ", ampl " + SweepAmplitudeStart.ToString("0.###") + "→" +
                          SweepAmplitudeEnd.ToString("0.###") + " V";
                    if (SweepMode == SweepMode.List)
                    {
                        int points = SweepListHz == null ? 0 : SweepListHz.Length;
                        return "Sweep list " + points + " points, " + SweepDwellSec.ToString("0.###") +
                               " s dwell @ " + SampleRateHz.ToString("0.##") + " Hz";
                    }
                    if (SweepMode == SweepMode.Step)
                    {
                        return "Step sweep " + SweepStartHz.ToString("0.###") + "→" + SweepEndHz.ToString("0.###") +
                               " Hz, " + SweepStepCount + " steps × " + SweepDwellSec.ToString("0.###") + " s" +
                               ampl + " @ " + SampleRateHz.ToString("0.##") + " Hz";
                    }
                    if (SweepTarget == SweepTarget.Amplitude)
                    {
                        return "Amplitude sweep " + SweepAmplitudeStart.ToString("0.###") + "→" +
                               SweepAmplitudeEnd.ToString("0.###") + " V over " + SweepPeriodSec.ToString("0.###") +
                               " s @ carrier " + SweepStartHz.ToString("0.###") + " Hz, " +
                               SampleRateHz.ToString("0.##") + " Hz";
                    }
                    return "Sweep " + SweepStartHz.ToString("0.###") + "→" + SweepEndHz.ToString("0.###") +
                           " Hz (" + SweepMode.Label() + ", " + SweepPeriodSec.ToString("0.###") + " s)" +
                           ampl + " @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Arbitrary:
                    return "Arbitrary " + Table.Length + " samples @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Am:
                    return "AM " + CarrierHz.ToString("0.###") + " Hz carrier, depth " + Depth.ToString("0.##") +
                           " @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Fm:
                    return "FM " + CarrierHz.ToString("0.###") + " Hz carrier, ±" + DeviationHz.ToString("0.##") +
                           " Hz @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Pm:
                    return "PM " + CarrierHz.ToString("0.###") + " Hz carrier, ±" +
                           PhaseDeviationDeg.ToString("0.##") + "° @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Fsk:
                    return "FSK " + CarrierHz.ToString("0.###") + "/" + MarkHz.ToString("0.###") +
                           " Hz @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Bpsk:
                    return "BPSK " + CarrierHz.ToString("0.###") + " Hz carrier @ " +
                           SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Ask:
                    return "ASK " + CarrierHz.ToString("0.###") + " Hz carrier, depth " +
                           Depth.ToString("0.##") + " @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Sum:
                    return "Sum " + CarrierHz.ToString("0.###") + " Hz carrier + " +
                           SumWeight.ToString("0.##") + "x signal @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.DsbSc:
                    return "DSB-SC " + CarrierHz.ToString("0.###") + " Hz carrier, suppressed @ " +
                           SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.MultiFsk:
                    return "Multi-FSK " + (FskTonesHz == null ? 0 : FskTonesHz.Length) + " tones @ " +
                           SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Qpsk:
                    return "QPSK " + CarrierHz.ToString("0.###") + " Hz carrier @ " +
                           SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Iq:
                    return "IQ order " + IqOrder + ", " + SymbolRateHz.ToString("0.###") +
                           " sym/s (I on AO1, Q on AO2) @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Sequence:
                    return "Sequence " + (Steps == null ? 0 : Steps.Count) + " steps, " +
                           SeqAdvanceMode.Label() + " advance @ " +
                           SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Burst:
                    return "Burst " + BurstDurationSec.ToString("0.###") + " s / " +
                           BurstPeriodSec.ToString("0.###") + " s period x " + BurstCount +
                           " @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Prbs:
                    return "PRBS PN" + PrbsOrder + " @ " + PrbsBitRateHz.ToString("0.###") +
                           " bit/s @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.NoiseBand:
                    return "Noise " + NoiseRms.ToString("0.###")
                           + (NoiseNormalizeOutputRms ? " RMS target (statistical) / " : " RMS before filter (legacy) / ") +
                           (NoiseCutoffHz >= SampleRateHz / 2 ? "white" : NoiseCutoffHz.ToString("0.###") + " Hz bw") +
                           " @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Harmonic:
                    return "Harmonics " + (HarmonicAmps == null ? 0 : HarmonicAmps.Length) + " @ " +
                           HarmonicFundamentalHz.ToString("0.###") + " Hz @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Pulse:
                    return "Pulse " + PulsePeriodSec.ToString("0.###") + " s / " + PulseWidthSec.ToString("0.###") +
                           " s width @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Library:
                    return "Arb " + (WaveformLibrary.IsPreset(LibraryName) ? LibraryName : "expression") +
                           " " + LibraryPoints + " pts @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Pwm:
                    return "PWM " + PwmFrequencyHz.ToString("0.###") + " Hz @ " + (PwmDuty * 100).ToString("0.#") +
                           "% duty";
                default:
                    string tones = Tones == null || Tones.Count == 0
                        ? "DC " + DcOffset.ToString("0.###")
                        : Tones.Count + " tone" + (Tones.Count == 1 ? "" : "s");
                    return "Tones: " + tones + " @ " + SampleRateHz.ToString("0.##") + " Hz";
            }
        }

        // Sequence and burst have always truncated a positive fractional
        // sample budget. Preserve that convention, but never cast NaN,
        // infinity, a sub-sample duration or a count at/above 2^63 to Int64.
        // The bound is exactly representable as double; (double)long.MaxValue
        // rounds UP to the same exclusive boundary.
        internal static bool TryDurationSamples(double seconds, double sampleRateHz, out long samples)
        {
            samples = 0;
            if (!(seconds > 0.0) || double.IsInfinity(seconds)
                || !(sampleRateHz > 0.0) || double.IsInfinity(sampleRateHz)) return false;
            double count = seconds * sampleRateHz;
            if (!(count >= 1.0) || count >= 9223372036854775808.0) return false;
            samples = (long)count;
            return true;
        }

        /// <summary>R647 (SL-09): the same duration, NOT truncated. Zero
        /// means "no grid for this one" — a duration the guard above
        /// refuses, or one so long that a double can no longer place its
        /// boundaries exactly. The guard itself is untouched: this method
        /// decides where a boundary FALLS, never whether a recipe is
        /// legal.</summary>
        internal static double ExactDurationSamples(double seconds, double sampleRateHz)
        {
            long accepted;
            if (!TryDurationSamples(seconds, sampleRateHz, out accepted)) return 0.0;
            double exact = seconds * sampleRateHz;
            if (!(exact > 0.0) || double.IsInfinity(exact) || double.IsNaN(exact)
                || exact >= SampleGrid.MaxExactSamples) return 0.0;
            return exact;
        }

        internal static long RequireDurationSamples(double seconds, double sampleRateHz)
        {
            long samples;
            if (!TryDurationSamples(seconds, sampleRateHz, out samples))
                throw new InvalidOperationException("Sequence or burst duration must map to at least one sample and fewer than 2^63 samples.");
            return samples;
        }

        private static bool ValidSweepGrid(double seconds, double rate, int points)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return false;
            double dwellSamples = seconds * rate;
            double loopSamples = dwellSamples * points;
            return dwellSamples > 0 && loopSamples > 0 && loopSamples <= 9007199254740992.0;
        }

        /// <summary>R719 (F-52): does the base kind actually HAVE two levels
        /// for FaultInjectionSource's pulse detector to find? Square-shaped
        /// Tones do; a sine does not.</summary>
        private bool RuntCanSeePulses(SignalRecipeKind kind)
        {
            switch (kind)
            {
                case SignalRecipeKind.Pulse:
                case SignalRecipeKind.Pwm:
                case SignalRecipeKind.Prbs:
                case SignalRecipeKind.Sequence:
                    return true;
                case SignalRecipeKind.Tones:
                    // a square tone IS two-level; a sine is not
                    if (Tones == null) return false;
                    for (int i = 0; i < Tones.Count; i++)
                    {
                        if (Tones[i] != null && Tones[i].Shape == WaveShape.Square) return true;
                    }
                    return false;
                default:
                    return false;
            }
        }

        private static bool IsFiniteModulationValue(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>
        /// Full validation. Returns null when the recipe is buildable,
        /// otherwise a plain-language error (shown directly in the UI).
        /// </summary>

        // R541: the upper sideband of AM/DSB-SC with ONE plain tone modulator,
        // or false when fm is not knowable (tables, noise, layers, B, IQ).
        private bool TrySidebandUpperHz(out double upperHz)
        {
            upperHz = 0.0;
            if (!(CarrierHz > 0.0)) return false;
            if (Modulator == null || Modulator.Kind != SignalRecipeKind.Tones) return false;
            if (Modulator.ChannelB != null || Modulator.NoiseRms != 0.0 || Modulator.NoiseSigmaVolts != 0.0)
                return false;
            if (Modulator.Layers != null && Modulator.Layers.Count > 0) return false;
            if (Modulator.Tones == null || Modulator.Tones.Count != 1) return false;
            ToneRecipe tone = Modulator.Tones[0];
            if (tone == null || !(tone.FrequencyHz > 0.0) || double.IsInfinity(tone.FrequencyHz)) return false;
            upperHz = CarrierHz + tone.FrequencyHz;
            return !double.IsInfinity(upperHz);
        }

        public string Validate()
        {
            return Validate(0);
        }

        // R719 (F-15): the deserialiser was capped (FromDict) but the
        // VALIDATOR was not, so a crafted/corrupted profile could overflow
        // the stack inside Validate() — uncatchable on .NET Framework, i.e.
        // the process dies instead of reporting the file. Same cap, same
        // wording, applied at every recursive edge (ChannelB, layers, steps,
        // modulator).
        private string Validate(int depth)
        {
            if (depth > MaxNestingDepth)
                return "Signal recipe nesting exceeds maximum depth (" + MaxNestingDepth + ").";
            if (!(SampleRateHz > 0) || double.IsInfinity(SampleRateHz)) return "Sample rate must be finite and positive.";
            // R282at-B24: the imperfections' own laws
            if (!(NoiseSigmaVolts >= 0)) return "Imperfection noise sigma must be >= 0.";
            if (!(DroopPercentPerSecond >= 0)) return "Imperfection droop must be >= 0 %/s.";
            if (!(RuntEveryNPulses >= 0)) return "Imperfection runt period must be >= 0.";
            if (RuntEveryNPulses > 0
                && (RuntAmplitudeFraction < 0 || RuntAmplitudeFraction > 1))
                return "Imperfection runt fraction must be within 0..1.";
            // R282at-B25 (the audit's find — the silent bypass closed LOUDLY):
            // the IQ pair bypasses the factory wrap (CreatePair's own
            // orthonormal law), so imperfections on an IQ recipe would be
            // silently ignored — refuse them instead.
            if (Kind == SignalRecipeKind.Iq
                && (NoiseSigmaVolts > 0 || DroopPercentPerSecond > 0 || RuntEveryNPulses > 0))
                return "Imperfections are not available on the IQ kind (the pair must stay orthonormal).";
            // R719 (F-74): the same silent-bypass class, one field over.
            // dc_offset is WRITTEN by ToDict for all 22 kinds and RESTORED by
            // FromDict for all 22 — but SignalFactory.CreateInner reads it at
            // exactly six places (five inside the Sweep case and the Tones
            // generator). A preset, session or importer holding
            // {"kind":"fm","dc_offset":1.0} loaded, validated, rendered with
            // NO offset and was re-saved carrying dc_offset 1.0 — the file
            // said one thing and the waveform another. The UI cannot create
            // the state (DcBox lives in the collapsed TonesPanel), so the
            // reachable routes are the dictionary ones — which is exactly why
            // the refusal belongs HERE, at the one door they all pass.
            if (DcOffset != 0.0 && !double.IsNaN(DcOffset)
                && Kind != SignalRecipeKind.Tones && Kind != SignalRecipeKind.Sweep)
                return "The DC offset is not implemented for this kind (only Tones and Sweep apply it).";
            // R719 (F-52): the runt detector is a TWO-LEVEL state machine --
            // it calls anything above mid+0.1*span a "high pulse" and ends it
            // below mid-0.1*span. On a sine, a noise band, a sweep or an
            // AM/FM/PM carrier EVERY cycle therefore registers as a pulse, so
            // `runt` silently became a periodic NOTCH ON A SMOOTH WAVE --
            // not the "every N-th high pulse" the field promises. The same
            // Validate() already refuses imperfections on IQ because the pair
            // bypasses the wrap; this is the same class of inapplicability,
            // one kind-family over.
            if (RuntEveryNPulses > 0 && !RuntCanSeePulses(Kind))
                return "The runt detector needs a waveform with two levels — it works on Pulse, PWM, PRBS, Sequence and square Tones; on a smooth wave every cycle would read as a pulse.";
            double nyquist = SampleRateHz / 2;

            // R165 (G9): channel B - a dual-output overlay valid for EVERY
            // kind; null = the classic single-channel behaviour (every
            // existing recipe and profile is unchanged).
            if (ChannelB != null)
            {
                if (ChannelB.SampleRateHz != SampleRateHz)
                    return "Channel B sample rate must match channel A.";
                string channelBError = ChannelB.Validate(depth + 1);
                if (channelBError != null) return "Channel B: " + channelBError;
                if (double.IsNaN(ChannelBMutualAmDepth)
                    || ChannelBMutualAmDepth < 0 || ChannelBMutualAmDepth > 1)
                    return "The mutual AM depth must be between 0 and 1.";
                if (double.IsNaN(ChannelBTrackRatio) || ChannelBTrackRatio < 0)
                    return "The track ratio must be >= 0 (0 = off).";
                if (ChannelBTrackRatio > 0)
                {
                    if (Kind != SignalRecipeKind.Tones || Tones.Count == 0
                        || ChannelB.Kind != SignalRecipeKind.Tones || ChannelB.Tones.Count == 0)
                        return "Tracking needs a Tones recipe with at least one tone on both channels (the standard-wave engine).";
                    double tracked = Tones[0].FrequencyHz * ChannelBTrackRatio;
                    if (tracked <= 0 || tracked >= nyquist)
                        return "The tracked frequency (" + tracked.ToString("0.##") + " Hz) must stay below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                }
            }
            else
            {
                if (ChannelBSumEnabled)
                    return "The summed output needs channel B enabled.";
                if (ChannelBMutualAmDepth != 0)
                    return "Mutual AM needs channel B enabled.";
            }

            if (Layers != null && Layers.Count > 0)
            {
                if (Layers.Count > 32)
                    return "A channel holds at most 32 stacked signal layers.";
                for (int li = 0; li < Layers.Count; li++)
                {
                    SignalLayerRecipe layer = Layers[li];
                    if (layer == null || layer.Recipe == null)
                        return "Layer " + (li + 1) + " is missing its recipe.";
                    if (double.IsNaN(layer.Gain) || double.IsInfinity(layer.Gain))
                        return "Layer " + (li + 1) + " gain must be finite.";
                    if (!layer.Enabled) continue;
                    if (layer.Recipe.SampleRateHz != SampleRateHz)
                        return "Layer " + (li + 1) + " sample rate (" + layer.Recipe.SampleRateHz.ToString("0.##")
                            + " Hz) must match the channel sample rate (" + SampleRateHz.ToString("0.##") + " Hz).";
                    string layerErr = layer.Recipe.Validate(depth + 1);
                    if (layerErr != null)
                        return "Layer " + (li + 1) + " (" + layer.Recipe.Kind.Label() + "): " + layerErr;
                }
            }

            switch (Kind)
            {
                case SignalRecipeKind.Sweep:
                    // R220 (SL-4): the target decides which ranges matter —
                    // an unused range is not validated (the amplitude target
                    // holds one carrier; the frequency target never glides
                    // the level).
                    bool sweepAmpl = SweepTarget != SweepTarget.Frequency;
                    bool sweepFreq = SweepTarget != SweepTarget.Amplitude;
                    if (sweepAmpl)
                    {
                        if (SweepAmplitudeStart <= 0 || SweepAmplitudeStart > 10
                            || SweepAmplitudeEnd <= 0 || SweepAmplitudeEnd > 10)
                        {
                            return "Sweep amplitude must be > 0 and at most 10 V (the ±10 V output arch).";
                        }
                    }
                    if (SweepMode == SweepMode.List)
                    {
                        if (SweepListHz == null || SweepListHz.Length == 0)
                            return "Sweep list needs at least one frequency.";
                        if (!ValidSweepGrid(SweepDwellSec, SampleRateHz, SweepListHz.Length))
                            return "Sweep dwell must be finite, positive and representable on the sample grid.";
                        foreach (double f in SweepListHz)
                        {
                            if (!(f > 0) || f >= nyquist)
                                return "Sweep list frequency must be > 0 and below Nyquist (" +
                                       nyquist.ToString("0.##") + " Hz).";
                        }
                        return null;
                    }
                    if (SweepMode == SweepMode.Step)
                    {
                        if (SweepStepCount < 2) return "A step sweep needs at least 2 steps.";
                        if (!ValidSweepGrid(SweepDwellSec, SampleRateHz, SweepStepCount))
                            return "Sweep dwell must be finite, positive and representable on the sample grid.";
                    }
                    else if (!ValidSweepGrid(SweepPeriodSec, SampleRateHz, 1))
                        return "Sweep period must be finite, positive and representable on the sample grid.";
                    if (!(SweepStartHz > 0) || SweepStartHz >= nyquist) return "Sweep start must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    if (sweepFreq && (!(SweepEndHz > 0) || SweepEndHz >= nyquist)) return "Sweep end must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    return null;

                case SignalRecipeKind.Arbitrary:
                    if (Table == null || Table.Length == 0) return "Arbitrary signal needs at least one sample.";
                    return null;

                case SignalRecipeKind.Am:
                case SignalRecipeKind.Fm:
                case SignalRecipeKind.Pm:
                case SignalRecipeKind.Fsk:
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Ask:
                case SignalRecipeKind.Sum:
                case SignalRecipeKind.DsbSc:
                case SignalRecipeKind.Qpsk:
                    if (!IsFiniteModulationValue(CarrierHz) || CarrierHz <= 0 || CarrierHz >= nyquist)
                        return "Carrier must be finite, > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    if (!IsFiniteModulationValue(CarrierAmplitude)) return "Carrier amplitude must be finite.";
                    if (Kind == SignalRecipeKind.Fsk && (!IsFiniteModulationValue(MarkHz) || MarkHz <= 0 || MarkHz >= nyquist))
                        return "FSK mark must be finite, > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    if ((Kind == SignalRecipeKind.Am || Kind == SignalRecipeKind.Ask) && !IsFiniteModulationValue(Depth))
                        return "Modulation depth must be finite.";
                    if (Kind == SignalRecipeKind.Ask && (Depth < 0 || Depth > 1))
                        return "ASK depth must be between 0 and 1.";
                    if (Kind == SignalRecipeKind.Fm && !IsFiniteModulationValue(DeviationHz)) return "FM deviation must be finite.";
                    if (Kind == SignalRecipeKind.Pm && !IsFiniteModulationValue(PhaseDeviationDeg)) return "PM deviation must be finite.";
                    if (Kind == SignalRecipeKind.Sum && (!IsFiniteModulationValue(SumWeight) || SumWeight < 0))
                        return "Sum weight must be finite and non-negative.";
                    if (Modulator == null) return "The modulation needs a modulator signal.";
                    if (Modulator.SampleRateHz != SampleRateHz) return "Modulator sample rate must match the carrier sample rate.";
                    // R541: AM and DSB-SC put a sideband at carrier +/- fm. A DAC
                    // reconstructs from samples with no anti-alias filter here, so
                    // a sideband at or beyond Nyquist folds back INTO the band and
                    // the wave is no longer the wave the panel describes. Refuse
                    // it instead of shipping a silent alias. Only a plain
                    // single-tone modulator has a known fm; anything else stays
                    // unchecked rather than guessed.
                    if (Kind == SignalRecipeKind.Am || Kind == SignalRecipeKind.DsbSc)
                    {
                        double upperHz;
                        if (TrySidebandUpperHz(out upperHz) && upperHz >= nyquist)
                            return "The upper sideband (" + upperHz.ToString("0.##")
                                + " Hz = carrier + modulator) reaches Nyquist (" + nyquist.ToString("0.##")
                                + " Hz) and would alias; lower the carrier or the modulation frequency.";
                    }
                    return Modulator.Validate();

                case SignalRecipeKind.MultiFsk:
                    if (FskTonesHz == null || FskTonesHz.Length < 2)
                        return "Multi-FSK needs at least 2 tones (use FSK for 2).";
                    if (!IsFiniteModulationValue(CarrierAmplitude)) return "Carrier amplitude must be finite.";
                    foreach (double f in FskTonesHz)
                    {
                        if (!IsFiniteModulationValue(f) || f <= 0 || f >= nyquist)
                            return "Multi-FSK tone must be > 0 and below Nyquist (" +
                                   nyquist.ToString("0.##") + " Hz).";
                    }
                    if (Modulator == null) return "The modulation needs a modulator signal.";
                    if (Modulator.SampleRateHz != SampleRateHz) return "Modulator sample rate must match the carrier sample rate.";
                    return Modulator.Validate();

                case SignalRecipeKind.Iq:
                    if (IqOrder != 4 && IqOrder != 16 && IqOrder != 64)
                        return "IQ constellation order must be 4, 16 or 64.";
                    if (SymbolRateHz <= 0 || SymbolRateHz > SampleRateHz / 2)
                        return "Symbol rate must be > 0 and at most half the sample rate.";
                    // R719 (F-75): `NaN <= 0` and `+Inf <= 0` are BOTH false,
                    // so this branch let a non-finite carrier through and
                    // IqSignal's own NumericGuard threw out of Create() --
                    // the panel's "Validate clean => Create will not throw"
                    // contract, broken by one comparison. The modulation
                    // branches beside it already use the same helper.
                    if (!IsFiniteModulationValue(CarrierAmplitude) || !(CarrierAmplitude > 0))
                        return "Carrier amplitude must be finite and positive.";
                    return null;

                case SignalRecipeKind.Sequence:
                    if (Steps == null || Steps.Count == 0)
                        return "The sequence needs at least one step.";
                    if (Steps.Count > 512)
                        return "The sequence holds at most 512 steps (the instrument anchors: 256 on the AFG31000, 512 on the 33600A — ours takes the larger).";
                    if (SeqAdvanceMode != SequenceAdvanceMode.Auto && SeqAdvanceMode != SequenceAdvanceMode.Trigger)
                        return "Sequence advance mode must be Auto or Trigger.";
                    foreach (SequenceStepRecipe step in Steps)
                    {
                        if (step == null || step.Recipe == null) return "Every sequence step needs a recipe.";
                        long stepSamples;
                        if (!TryDurationSamples(step.DurationSec, SampleRateHz, out stepSamples))
                            return "Every sequence step needs a finite duration of at least one sample and fewer than 2^63 samples.";
                        if (step.Repeats < 1) return "Every sequence step needs repeats >= 1.";
                        if (step.Recipe.SampleRateHz != SampleRateHz)
                            return "Step recipes must run at the sequence sample rate.";
                        string inner = step.Recipe.Validate(depth + 1);
                        if (inner != null) return "Step recipe: " + inner;
                    }
                    return null;

                case SignalRecipeKind.Burst:
                    long burstSamples, periodSamples;
                    if (!TryDurationSamples(BurstDurationSec, SampleRateHz, out burstSamples))
                        return "The burst length must be finite, at least one sample and fewer than 2^63 samples.";
                    if (!TryDurationSamples(BurstPeriodSec, SampleRateHz, out periodSamples))
                        return "The burst period must be finite, at least one sample and fewer than 2^63 samples.";
                    if (BurstPeriodSec < BurstDurationSec) return "The burst period must be at least the burst length.";
                    if (BurstCount < 1 || BurstCount > 1000000)
                        return "The burst count must be 1..1000000 (the instrument anchor).";
                    if (double.IsNaN(BurstIdleLevel) || double.IsInfinity(BurstIdleLevel))
                        return "The burst idle level must be finite.";
                    if (Modulator == null) return "Burst needs a signal to gate.";
                    if (Modulator.SampleRateHz != SampleRateHz) return "Modulator sample rate must match the carrier sample rate.";
                    return Modulator.Validate();

                case SignalRecipeKind.Prbs:
                    if (PrbsOrder < 3 || PrbsOrder > 32
                        || (PrbsOrder == 26 || PrbsOrder == 27))
                        return "The PN order must be 3..25 or 28..32 (the standard BERT table; 26/27 are not in it).";
                    if (PrbsBitRateHz <= 0 || PrbsBitRateHz >= SampleRateHz / 2)
                        return "The bit rate must be > 0 and below Nyquist (" + (SampleRateHz / 2).ToString("0.##") + " Hz).";
                    if (PrbsSeed == 0 || (PrbsOrder < 32 && (PrbsSeed >> PrbsOrder) != 0))
                        return "The seed must be nonzero and fit the PN order (" + PrbsOrder + " bits).";
                    return null;

                case SignalRecipeKind.NoiseBand:
                    if (!(NoiseRms > 0) || double.IsInfinity(NoiseRms))
                        return "The noise RMS must be finite and positive.";
                    if (double.IsNaN(NoiseCutoffHz) || NoiseCutoffHz <= 0)
                        return "The bandwidth cutoff must be positive (>= Nyquist means white).";
                    if (NoiseNormalizeOutputRms && NoiseCutoffHz < nyquist
                        && !(1.0 - Math.Exp(-2.0 * Math.PI * (NoiseCutoffHz / SampleRateHz)) > 0.0))
                        return "The normalized noise cutoff is too small to represent at this sample rate.";
                    return null;

                case SignalRecipeKind.Harmonic:
                {
                    if (HarmonicAmps == null || HarmonicPhasesDeg == null
                        || HarmonicAmps.Length != HarmonicPhasesDeg.Length)
                        return "The harmonic amplitudes and phases must be parallel lists.";
                    if (HarmonicAmps.Length == 0)
                        return "The harmonic editor needs at least the fundamental.";
                    // R719 (F-75): CreateInner copies these into
                    // ToneRecipe.Amplitude, so a NaN coefficient poisoned the
                    // whole harmonic recipe -- and the count/nyquist checks
                    // below never looked at the values.
                    for (int hi = 0; hi < HarmonicAmps.Length; hi++)
                    {
                        if (!IsFiniteModulationValue(HarmonicAmps[hi]))
                            return "Harmonic amplitude " + (hi + 1) + " must be a finite number.";
                    }
                    if (HarmonicAmps.Length > 512)
                        return "The editor holds at most 512 harmonics.";
                    if (HarmonicFundamentalHz <= 0 || HarmonicFundamentalHz >= nyquist)
                        return "The fundamental must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    double highest = (double)HarmonicAmps.Length * HarmonicFundamentalHz;
                    if (highest >= nyquist)
                        return "Harmonic " + HarmonicAmps.Length + " lands at " + highest.ToString("0.##") +
                               " Hz - above Nyquist (" + nyquist.ToString("0.##") + " Hz); lower the fundamental or the count.";
                    return null;
                }

                case SignalRecipeKind.Pulse:
                    // R719 (F-71): Pulse was the one kind with no Nyquist
                    // gate. Tones, PWM, sweeps, FSK and the modulation family
                    // all refuse a rate at/above fs/2; a Pulse at 67x the
                    // sample rate passed validation and every sample landed at
                    // a quasi-random phase (the wrap ran 208 times per
                    // sample). Below Nyquist is not enough either: the shape
                    // must exist in the grid at all, i.e. >= 1 sample/period.
                    if (!(PulsePeriodSec > 0) || double.IsInfinity(PulsePeriodSec)) return "The pulse period must be positive.";
                    if (1.0 / PulsePeriodSec >= SampleRateHz / 2)
                        return "The pulse repetition rate ("
                            + (1.0 / PulsePeriodSec).ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz) must be below Nyquist ("
                            + (SampleRateHz / 2).ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz) — above it every sample lands at a random phase of the pulse.";
                    if (PulsePeriodSec * SampleRateHz < 1.0)
                        return "The pulse period is shorter than one sample period at "
                            + SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                            + " S/s — the pulse shape does not exist in the sampled grid.";
                    if (!(PulseWidthSec > 0) || double.IsInfinity(PulseWidthSec)) return "The pulse width must be positive.";
                    if (!(PulseDelaySec >= 0) || double.IsInfinity(PulseDelaySec)) return "The pulse delay must be >= 0.";
                    if (!(PulseRiseSec >= 0) || !(PulseFallSec >= 0)
                        || double.IsInfinity(PulseRiseSec) || double.IsInfinity(PulseFallSec)) return "The edge times must be >= 0 (0 = a vertical step).";
                    if (PulseWidthSec < (PulseRiseSec + PulseFallSec) / 2)
                        return "The width (the 50% distance) cannot be below the edge budget (rise+fall)/2.";
                    if (PulsePeriodSec < PulseDelaySec + PulseWidthSec + (PulseRiseSec + PulseFallSec) / 2)
                        return "The period cannot fit delay + width + the edge budget.";
                    if (1.0 / PulsePeriodSec >= SampleRateHz * 0.5)
                        return "Pulse repetition rate must be below Nyquist (fs/2).";
                    // R719 (F-75): PulseSource stores both levels raw, so a
                    // non-finite one made every sample NaN with a clean
                    // Validate(). The timing checks above were thorough about
                    // seconds and silent about volts.
                    if (!IsFiniteModulationValue(PulseHighLevel))
                        return "The pulse high level must be a finite number.";
                    if (!IsFiniteModulationValue(PulseLowLevel))
                        return "The pulse low level must be a finite number.";
                    return null;

                case SignalRecipeKind.Library:
                {
                    if (LibraryPoints < WaveformLibrary.MinPoints || LibraryPoints > WaveformLibrary.MaxPoints)
                        return "The arb table needs 2..1000000 points (the instrument anchor).";
                    if (WaveformLibrary.IsPreset(LibraryName)) return null;
                    if (LibraryName != WaveformLibrary.ExpressionKind)
                        return "Unknown library entry '" + LibraryName + "'. The presets: "
                               + string.Join(", ", WaveformLibrary.Presets) + ".";
                    if (string.IsNullOrEmpty(LibraryExpression) || LibraryExpression.Trim().Length == 0)
                        return "An expression waveform needs the formula (over the phase t in [0,1)).";
                    double probe;
                    string formulaError;
                    if (!ExpressionEvaluator.TryEvaluate(LibraryExpression, 0, 0, 1, out probe, out formulaError))
                        return "The formula does not parse: " + formulaError;
                    return null;
                }

                case SignalRecipeKind.Pwm:
                    if (PwmFrequencyHz <= 0 || PwmFrequencyHz >= nyquist) return "PWM frequency must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    if (!(PwmDuty > 0) || !(PwmDuty < 1)) return "PWM duty must be between 0 and 1 (exclusive).";
                    return null;

                default:
                    if (NoiseRms < 0) return "Noise RMS cannot be negative.";
                    if (Tones == null) return "Tone list missing.";
                    // Zero tones is legitimate: DC offset + optional noise.
                    foreach (ToneRecipe t in Tones)
                    {
                        if (t == null) return "Tone list contains an empty entry.";
                        if (t.FrequencyHz <= 0 || t.FrequencyHz >= nyquist)
                            return "Tone frequency must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                        // R719 (F-75): SignalGenerator multiplies by this
                        // amplitude, so NaN here made EVERY sample NaN while
                        // Validate() returned null. Frequency was guarded,
                        // amplitude was not.
                        if (!IsFiniteModulationValue(t.Amplitude))
                            return "Tone amplitude must be a finite number.";
                        if (!(t.Duty > 0) || !(t.Duty < 1)) return "Square duty must be between 0 and 1 (exclusive).";
                    }
                    return null;
            }
        }
    }

    /// <summary>Builds a live source from a validated recipe.</summary>
    public static class SignalFactory
    {
        /// <summary>R165 (G9): build the COHERENT PAIR - channel A from
        /// the recipe, channel B from BuildChannelB (the nested recipe with
        /// the track transform), both advanced by one GeneratePair tick.
        /// Throws InvalidOperationException when invalid.</summary>
        public static DualChannelSource CreatePair(SignalRecipe recipe)
        {
            if (recipe == null) throw new ArgumentNullException("recipe");
            // R222 (SL-10): IQ is INHERENTLY dual — I rides DAC-A, Q rides
            // DAC-B straight from the shared constellation engine (no mutual
            // AM: the pair must stay orthonormal). The XY view shows the
            // constellation for free.
            if (recipe.Kind == SignalRecipeKind.Iq)
            {
                string iqError = recipe.Validate();
                if (iqError != null) throw new InvalidOperationException("Invalid signal recipe: " + iqError);
                var iq = new IqSignal(recipe.SampleRateHz, recipe.IqOrder, recipe.SymbolRateHz,
                                      recipe.Seed, recipe.CarrierAmplitude);
                return new DualChannelSource(iq.IChannel, iq.QChannel, 0);
            }
            // R165b: the PAIR factory needs channel B - a null-B recipe is a
            // valid SINGLE-channel recipe, so the honest message says so
            // instead of an ArgumentNullException from deep inside.
            if (recipe.ChannelB == null)
                throw new InvalidOperationException(
                    "CreatePair needs channel B enabled (use Create for a single channel).");
            string error = recipe.Validate();
            if (error != null) throw new InvalidOperationException("Invalid signal recipe: " + error);
            ISampleSource a = Create(recipe);
            SignalRecipe bRecipe = recipe.BuildChannelB();
            ISampleSource b = Create(bRecipe);
            return new DualChannelSource(a, b, recipe.ChannelBMutualAmDepth);
        }

        /// <summary>Create the source. Throws InvalidOperationException with a
        /// plain-language message when the recipe is invalid.</summary>
        public static ISampleSource Create(SignalRecipe recipe)
        {
            if (recipe == null) throw new ArgumentNullException("recipe");
            string error = recipe.Validate();
            if (error != null) throw new InvalidOperationException("Invalid signal recipe: " + error);
            // R282at-B24: the imperfections wrap EVERY kind uniformly — the
            // switch below stays the pure "what the recipe is" and never
            // learns about the poisoning.
            ISampleSource source = CreateInner(recipe);
            double baseGain = recipe.BaseEnabled ? 1.0 : 0.0;
            if ((recipe.Layers != null && recipe.Layers.Count > 0) || !recipe.BaseEnabled)
            {
                var activeSources = new List<ISampleSource>();
                var activeGains = new List<double>();
                if (recipe.Layers != null)
                {
                    for (int i = 0; i < recipe.Layers.Count; i++)
                    {
                        SignalLayerRecipe layer = recipe.Layers[i];
                        if (layer != null && layer.Enabled && layer.Recipe != null && layer.Gain != 0.0)
                        {
                            activeSources.Add(Create(layer.Recipe));
                            activeGains.Add(layer.Gain);
                        }
                    }
                }
                if (activeSources.Count > 0 || !recipe.BaseEnabled)
                {
                    source = new LayeredSampleSource(source, activeSources.ToArray(), activeGains.ToArray(), baseGain);
                }
            }
            if (recipe.NoiseSigmaVolts > 0 || recipe.DroopPercentPerSecond > 0
                || recipe.RuntEveryNPulses > 0)
            {
                var injected = new FaultInjectionSource(source, recipe.NoiseSigmaVolts,
                    recipe.DroopPercentPerSecond, recipe.RuntEveryNPulses,
                    recipe.RuntAmplitudeFraction, recipe.ImperfectionSeed);
                // R719 (F-54): THE ONE PLACE THE RUNT LEVELS ARE LEARNED.
                // The detector otherwise calibrates from the FIRST 64 SAMPLES
                // it ever sees; a 1 kHz sine at 48 kS/s spans only phase
                // 0..0.083 in that window, so it locked with min=0, max=0.5A
                // instead of the true +/-A and every consumer that did not
                // seed it (preview, sim export, DSP send, live playback)
                // computed DIFFERENT fault geometry from the DAC plan, which
                // probes the whole recipe with the runt disabled. Probe here
                // once, by the same law, so a preview IS the table the DAC
                // gets. The probe never touches the caller's recipe.
                if (recipe.RuntEveryNPulses > 0)
                {
                    try
                    {
                        SignalRecipe probeRecipe = SignalRecipe.FromDict(recipe.ToDict());
                        probeRecipe.RuntEveryNPulses = 0;
                        // The probe must span at least two turns of the
                        // SLOWEST component or its "global" span is not
                        // global: 64 samples of a 50 Hz sine at 48 kS/s cover
                        // 0.067 turn and never reach the trough (the very bug
                        // this seeding exists to avoid), and even a flat
                        // 256-sample probe only reaches 187 Hz. Derive the
                        // span from the recipe's own fundamental, then clamp
                        // it — cost is bounded, and a probe that cannot span
                        // two turns simply keeps the old adaptive law.
                        double probeFundamental = LowestFundamentalHz(recipe);
                        for (int li = 0; li < (recipe.Layers == null ? 0 : recipe.Layers.Count); li++)
                        {
                            SignalLayerRecipe lr = recipe.Layers[li];
                            if (lr == null || !lr.Enabled || lr.Recipe == null) continue;
                            double layerHz = LowestFundamentalHz(lr.Recipe);
                            if (layerHz > 0 && (probeFundamental <= 0 || layerHz < probeFundamental))
                            {
                                probeFundamental = layerHz;
                            }
                        }
                        int probeCount;
                        if (probeFundamental > 0 && recipe.SampleRateHz > 0)
                        {
                            double need = 2.0 * recipe.SampleRateHz / probeFundamental;
                            probeCount = (int)Math.Max(256.0, Math.Min(65536.0, need + 1.0));
                        }
                        else
                        {
                            probeCount = 1024;
                        }
                        double[] probe = Create(probeRecipe).Generate(probeCount);
                        if (probe != null && probe.Length > 0)
                        {
                            double pMin = probe[0], pMax = probe[0];
                            for (int pi = 1; pi < probe.Length; pi++)
                            {
                                if (probe[pi] < pMin) pMin = probe[pi];
                                if (probe[pi] > pMax) pMax = probe[pi];
                            }
                            if (pMax > pMin) injected.SeedRuntLevels(pMin, pMax, 0);
                        }
                    }
                    catch (Exception)
                    {
                        // The probe is an aid, never a new failure mode: a
                        // recipe that cannot be probed keeps the old
                        // adaptive calibration and plays exactly as before.
                    }
                }
                source = injected;
            }
            return source;
        }

        /// <summary>R719 (F-54): the SLOWEST fundamental the recipe actually
        /// contains, in Hz — the period the runt probe must span two turns
        /// of. SignalRecipe has no single "frequency" field (that is why the
        /// first draft of this fix did not compile): the base frequency is
        /// kind-dependent, so it is resolved here, per kind, and 0 means
        /// "unknown", which makes the probe fall back to its flat length.</summary>
        private static double LowestFundamentalHz(SignalRecipe r)
        {
            if (r == null) return 0.0;
            double hz = 0.0;
            switch (r.Kind)
            {
                case SignalRecipeKind.Sweep:
                    hz = r.SweepStartHz;
                    if (r.SweepMode == SweepMode.List && r.SweepListHz != null && r.SweepListHz.Length > 0)
                    {
                        double lowest = double.MaxValue;
                        for (int i = 0; i < r.SweepListHz.Length; i++)
                        {
                            if (r.SweepListHz[i] > 0 && r.SweepListHz[i] < lowest) lowest = r.SweepListHz[i];
                        }
                        if (lowest != double.MaxValue) hz = lowest;
                    }
                    break;
                case SignalRecipeKind.Pulse:
                    hz = r.PulsePeriodSec > 0 ? 1.0 / r.PulsePeriodSec : 0.0;
                    break;
                case SignalRecipeKind.Pwm:
                    hz = r.PwmFrequencyHz;
                    break;
                case SignalRecipeKind.Prbs:
                    // one full sequence is the period, so its rate is the
                    // bit rate divided by 2^n - 1
                    if (r.PrbsBitRateHz > 0 && r.PrbsOrder >= 2)
                    {
                        hz = r.PrbsBitRateHz / (double)((1L << Math.Min(32, r.PrbsOrder)) - 1L);
                    }
                    break;
                case SignalRecipeKind.Fsk:
                    hz = r.CarrierHz;
                    break;
                case SignalRecipeKind.Harmonic:
                    hz = r.HarmonicFundamentalHz;
                    break;
                case SignalRecipeKind.Library:
                case SignalRecipeKind.Arbitrary:
                    // a table's loop is its own length
                    int len = r.Kind == SignalRecipeKind.Library
                        ? r.LibraryPoints
                        : (r.Table == null ? 0 : r.Table.Length);
                    hz = (len > 0 && r.SampleRateHz > 0) ? r.SampleRateHz / len : 0.0;
                    break;
                case SignalRecipeKind.Tones:
                default:
                    // the LOWEST tone is the slowest component
                    if (r.Tones != null)
                    {
                        double lowest = double.MaxValue;
                        for (int i = 0; i < r.Tones.Count; i++)
                        {
                            if (r.Tones[i] != null && r.Tones[i].FrequencyHz > 0
                                && r.Tones[i].FrequencyHz < lowest)
                            {
                                lowest = r.Tones[i].FrequencyHz;
                            }
                        }
                        if (lowest != double.MaxValue) hz = lowest;
                    }
                    else if (r.CarrierHz > 0)
                    {
                        hz = r.CarrierHz;
                    }
                    break;
            }
            if (!(hz > 0) || double.IsNaN(hz) || double.IsInfinity(hz)) return 0.0;
            return hz;
        }

        private static ISampleSource CreateInner(SignalRecipe recipe)
        {
            switch (recipe.Kind)
            {
                case SignalRecipeKind.Sweep:
                    if (recipe.SweepMode == SweepMode.List)
                    {
                        return new ListSweepGenerator(recipe.SampleRateHz, recipe.SweepListHz, null,
                                                      recipe.SweepDwellSec, recipe.SweepAmplitudeStart,
                                                      recipe.DcOffset, recipe.SweepZeroPhase);
                    }
                    if (recipe.SweepMode == SweepMode.Step)
                    {
                        // R220 (SL-4): the Siglent Step sweep — start→end in
                        // N linear steps (endpoints included), one dwell per
                        // step, phase-continuous on the list engine.
                        int n = recipe.SweepStepCount;
                        bool amp = recipe.SweepTarget != SweepTarget.Frequency;
                        bool freq = recipe.SweepTarget != SweepTarget.Amplitude;
                        double[] freqs = new double[n];
                        double[] amps = amp ? new double[n] : null;
                        for (int i = 0; i < n; i++)
                        {
                            double frac = (double)i / (n - 1);
                            freqs[i] = freq
                                ? recipe.SweepStartHz + (recipe.SweepEndHz - recipe.SweepStartHz) * frac
                                : recipe.SweepStartHz;   // the amplitude target holds the carrier
                            if (amp)
                            {
                                amps[i] = recipe.SweepAmplitudeStart +
                                          (recipe.SweepAmplitudeEnd - recipe.SweepAmplitudeStart) * frac;
                            }
                        }
                        return new ListSweepGenerator(recipe.SampleRateHz, freqs, amps,
                                                      recipe.SweepDwellSec, recipe.SweepAmplitudeStart,
                                                      recipe.DcOffset, recipe.SweepZeroPhase);
                    }
                    if (recipe.SweepTarget == SweepTarget.Amplitude)
                    {
                        // a FIXED carrier (start = end) whose level glides
                        return new SweepGenerator(recipe.SampleRateHz, recipe.SweepStartHz,
                                                  recipe.SweepStartHz, recipe.SweepPeriodSec,
                                                  recipe.SweepAmplitudeStart, recipe.DcOffset,
                                                  SweepMode.Linear, recipe.SweepAmplitudeEnd,
                                                  recipe.SweepBidirectional, recipe.SweepZeroPhase);
                    }
                    if (recipe.SweepTarget == SweepTarget.FrequencyAndAmplitude)
                    {
                        return new SweepGenerator(recipe.SampleRateHz, recipe.SweepStartHz, recipe.SweepEndHz,
                                                  recipe.SweepPeriodSec, recipe.SweepAmplitudeStart,
                                                  recipe.DcOffset, recipe.SweepMode, recipe.SweepAmplitudeEnd,
                                                  recipe.SweepBidirectional, recipe.SweepZeroPhase);
                    }
                    return new SweepGenerator(recipe.SampleRateHz, recipe.SweepStartHz, recipe.SweepEndHz,
                                              recipe.SweepPeriodSec, recipe.SweepAmplitudeStart,
                                              recipe.DcOffset, recipe.SweepMode, double.NaN,
                                              recipe.SweepBidirectional, recipe.SweepZeroPhase);

                case SignalRecipeKind.Arbitrary:
                    return new ArbitrarySignal(recipe.Table, recipe.SampleRateHz, true);

                case SignalRecipeKind.Am:
                    return ModulatedSignal.Am(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                              Create(recipe.Modulator), recipe.Depth);

                case SignalRecipeKind.Fm:
                    return ModulatedSignal.Fm(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                              Create(recipe.Modulator), recipe.DeviationHz);

                case SignalRecipeKind.Pm:
                    return ModulatedSignal.Pm(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                              Create(recipe.Modulator), recipe.PhaseDeviationDeg);

                case SignalRecipeKind.Fsk:
                    return ModulatedSignal.Fsk(recipe.SampleRateHz, recipe.CarrierHz, recipe.MarkHz,
                                               recipe.CarrierAmplitude, Create(recipe.Modulator));

                case SignalRecipeKind.Bpsk:
                    return ModulatedSignal.Bpsk(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                                Create(recipe.Modulator));

                case SignalRecipeKind.Ask:
                    return ModulatedSignal.Ask(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                               Create(recipe.Modulator), recipe.Depth);

                case SignalRecipeKind.Sum:
                    return new SumSignal(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                         Create(recipe.Modulator), recipe.SumWeight);

                case SignalRecipeKind.DsbSc:
                    return ModulatedSignal.DsbSc(recipe.SampleRateHz, recipe.CarrierHz,
                                                 recipe.CarrierAmplitude, Create(recipe.Modulator));

                case SignalRecipeKind.MultiFsk:
                    return ModulatedSignal.MultiFsk(recipe.SampleRateHz, recipe.FskTonesHz,
                                                    recipe.CarrierAmplitude, Create(recipe.Modulator));

                case SignalRecipeKind.Qpsk:
                    return ModulatedSignal.Qpsk(recipe.SampleRateHz, recipe.CarrierHz,
                                                recipe.CarrierAmplitude, Create(recipe.Modulator));

                case SignalRecipeKind.Iq:
                    return new IqSignal(recipe.SampleRateHz, recipe.IqOrder, recipe.SymbolRateHz,
                                        recipe.Seed, recipe.CarrierAmplitude).IChannel;

                case SignalRecipeKind.Sequence:
                {
                    var steps = new List<SequenceStep>();
                    foreach (SequenceStepRecipe step in recipe.Steps)
                    {
                        // R222 (SL-5): the per-step Sync/Marker flags ride the
                        // engine steps (the live readout; routing to the 16
                        // output lines is the transport epoch's job).
                        var engineStep = SequenceStep.Waveform(Create(step.Recipe),
                            SignalRecipe.RequireDurationSamples(step.DurationSec, recipe.SampleRateHz), step.Repeats);
                        // R647 (SL-09): a step that repeats inherits its own
                        // rounding error once per repeat unless the engine
                        // knows the exact length.
                        engineStep.ExactSamples =
                            SignalRecipe.ExactDurationSamples(step.DurationSec, recipe.SampleRateHz);
                        engineStep.SyncFlag = step.SyncFlag;
                        engineStep.MarkerFlag = step.MarkerFlag;
                        steps.Add(engineStep);
                    }
                    return new SequenceSource(recipe.SampleRateHz, steps, recipe.SeqAdvanceMode);
                }

                case SignalRecipeKind.Burst:
                    // R647 (SL-09): the burst TRAIN is the drift case that
                    // bites hardest — the gap is repeated up to a million
                    // times, so a truncated period walks the whole train.
                    return SequenceSource.Burst(Create(recipe.Modulator),
                        SignalRecipe.RequireDurationSamples(recipe.BurstDurationSec, recipe.SampleRateHz),
                        SignalRecipe.RequireDurationSamples(recipe.BurstPeriodSec, recipe.SampleRateHz),
                        recipe.BurstCount, recipe.BurstIdleLevel,
                        SignalRecipe.ExactDurationSamples(recipe.BurstDurationSec, recipe.SampleRateHz),
                        SignalRecipe.ExactDurationSamples(recipe.BurstPeriodSec, recipe.SampleRateHz));

                case SignalRecipeKind.Pulse:
                    return new PulseSource(recipe.SampleRateHz, recipe.PulsePeriodSec, recipe.PulseWidthSec,
                        recipe.PulseDelaySec, recipe.PulseRiseSec, recipe.PulseFallSec,
                        recipe.PulseHighLevel, recipe.PulseLowLevel);

                case SignalRecipeKind.Library:
                {
                    double[] table = WaveformLibrary.IsPreset(recipe.LibraryName)
                        ? WaveformLibrary.Build(recipe.LibraryName, recipe.LibraryPoints)
                        : WaveformLibrary.BuildExpression(recipe.LibraryExpression, recipe.LibraryPoints);
                    return new ArbitrarySignal(table, recipe.SampleRateHz, true);
                }

                case SignalRecipeKind.Prbs:
                    return new PrbsGenerator(recipe.SampleRateHz, recipe.PrbsBitRateHz,
                        recipe.PrbsOrder, recipe.PrbsSeed);

                case SignalRecipeKind.NoiseBand:
                {
                    // ONE noise engine: the existing seeded Gaussian generator.
                    // The bandwidth knob is the one-pole wrapper; >= Nyquist
                    // is the full band - the bare generator, no wrapper.
                    var white = new SignalGenerator(recipe.SampleRateHz, new Tone[0],
                        recipe.NoiseRms, 0, recipe.Seed);
                    if (recipe.NoiseCutoffHz < recipe.SampleRateHz / 2)
                    {
                        return new FilteredSource(white, recipe.NoiseCutoffHz, recipe.NoiseNormalizeOutputRms);
                    }
                    return white;
                }

                case SignalRecipeKind.Harmonic:
                {
                    // ONE ENGINE: a harmonic recipe IS a structured Tones
                    // recipe (frequency = k*f0) - build it and recurse.
                    // (R163b: named tonesRecipe - the default section's
                    // unbraced `tones` scopes over the whole switch.)
                    var tonesRecipe = new SignalRecipe();
                    tonesRecipe.Kind = SignalRecipeKind.Tones;
                    tonesRecipe.SampleRateHz = recipe.SampleRateHz;
                    tonesRecipe.Seed = recipe.Seed;
                    for (int k = 0; k < recipe.HarmonicAmps.Length; k++)
                    {
                        tonesRecipe.Tones.Add(new ToneRecipe
                        {
                            FrequencyHz = (k + 1) * recipe.HarmonicFundamentalHz,
                            Amplitude = recipe.HarmonicAmps[k],
                            PhaseDeg = recipe.HarmonicPhasesDeg[k]
                        });
                    }
                    return Create(tonesRecipe);
                }

                case SignalRecipeKind.Pwm:
                    return new PwmGenerator(recipe.SampleRateHz, recipe.PwmFrequencyHz, recipe.PwmDuty);

                default:
                    var tones = new Tone[recipe.Tones.Count];
                    for (int i = 0; i < tones.Length; i++)
                    {
                        ToneRecipe t = recipe.Tones[i];
                        tones[i] = new Tone(t.FrequencyHz, t.Amplitude, t.PhaseDeg, t.Shape, t.Duty);
                    }
                    return new SignalGenerator(recipe.SampleRateHz, tones, recipe.NoiseRms, recipe.DcOffset, recipe.Seed);
            }
        }
    }
}
