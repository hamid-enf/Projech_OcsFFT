// =====================================================================
// ENF OcsFFT — Transport / SimulatedEnfSignal.cs
// ---------------------------------------------------------------------------
// R286 — THREE CHANNELS OF KNOWN SIGNAL, COMPUTED NOT STORED.
//
// At 30 MS/s x 3 channels x 10 s a recording is 300 MSamples = 900 MB at
// 8 bits. Storing that to "simulate" it would be absurd, and it would also
// make the test depend on a file being present. Every sample here is a pure
// function of its grid index, so a run of any length costs the same memory
// as a run of one second, and the SAME index always yields the SAME code.
// That determinism is what lets a test assert on exact values.
//
// WHY THE FREQUENCIES ARE CHOSEN, NOT ARBITRARY:
//   CH1  1.000 MHz  — far under Nyquist at every rate the scope offers, so a
//                     frequency measurement must read 1.000 MHz and a phase
//                     measurement must be stable. It is the "is the pipeline
//                     telling the truth" channel.
//   CH2  1.000 MHz, 90 degrees later — same clock, known phase offset. A
//                     scope that skews channels shows up here as a phase error
//                     with a number attached, instead of as a blurry trace.
//   CH3  rate/16    — deliberately rate-COUPLED: it moves with the dial, so
//                     an aliasing bug cannot hide by keeping a constant
//                     displayed frequency. At 8-bit it also carries a
//                     deliberate half-scale offset so rail behaviour is
//                     exercised rather than assumed.
//
// WHY INTEGER PHASE ACCUMULATORS:
// A double phase at 1 MHz over 3e7 samples accumulates rounding that shows up
// as a frequency error — small, but this simulator exists to be trusted. The
// phase is kept as an exact 32-bit accumulator incremented by a per-sample
// step derived once from the rate, so the frequency is exact by construction
// and the generated code sequence is bit-reproducible on any machine.
// =====================================================================

using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>R286: how the simulated board's analog inputs behave. These are
    /// the only knobs the generator has; everything else follows from the rate
    /// and the sample index.</summary>
    public sealed class SimulatedEnfSignalOptions
    {
        /// <summary>Samples per channel per second. The dial. 0 is refused by
        /// <see cref="SimulatedEnfSignal"/> rather than defaulted, because a
        /// simulator that quietly picks a rate makes every rate claim in a log
        /// unverifiable.</summary>
        public uint RateHz = 30000000u;

        /// <summary>Number of active channels, 1..3 (the board's ADC count).</summary>
        public int ChannelCount = 3;

        /// <summary>Full-scale amplitude in volts, peak. The default matches the
        /// bench's unipolar 0..Vref front end through the host's AC coupling.</summary>
        public double AmplitudeVolts = 1.25;

        /// <summary>DC bias in volts. CH3 deliberately gets an extra offset so a
        /// run exercises a channel that sits near a rail.</summary>
        public double OffsetVolts = 0.0;

        /// <summary>Reference voltage used to turn volts into ADC codes. Must
        /// match what the device reports, or the host's calibrated voltage axis
        /// is measured against a lie.</summary>
        public double VrefVolts = 3.3020;

        /// <summary>Explicit frequency for CH1/CH2 in hertz (CH2 is +90 degrees).
        ///
        /// NaN means "derive it from the dial" (see <see cref="FrequencyOf"/>),
        /// which is what a run must do: a FIXED hertz figure is a lie at every
        /// other dial. R286p made it the default after his 10 MS/s run read
        /// CH1/CH2 at 1 MHz and CH3 at 625 kHz -- the correct output of a fixed
        /// 1 MHz generator shown on a 33-period screen, and nothing anyone
        /// would call "a signal".</summary>
        public double PrimaryHz = double.NaN;

        /// <summary>Explicit frequency for CH3 in hertz. NaN derives it from the
        /// dial at 60 % of chan1, so the three traces are three DIFFERENT
        /// measurable tones rather than one tone and its near-multiple.</summary>
        public double TertiaryHz = double.NaN;

        /// <summary>Periods of chan1 that should fit on ONE screen. Sixteen
        /// keeps the fundamental in a stable FFT bin and, more importantly,
        /// keeps every channel far under Nyquist at every dial: at 40 MS/s the
        /// primary is 2.5 MHz against a 20 MHz limit and chan3 is 1.5 MHz.</summary>
        public double PeriodsOnScreen = 16.0;

        /// <summary>R286u -- THE SETTING THAT HID THE SAMPLE RATE FROM HIM.
        ///
        /// His words: "whether I run at 10 MS/s or 40 MS/s I see no real
        /// difference in the signal; when I sample slower the waveform has to
        /// lose quality." He is describing exactly what a dial-relative
        /// generator does: rate/16 always puts SIXTEEN periods on the screen, so
        /// the picture is identical at every rate BY CONSTRUCTION. The screen
        /// cannot show a difference because there is none to show -- the
        /// generator moved its own tone along with the timebase.
        ///
        /// A real bench does not do that. The signal is a property of the DEVICE
        /// UNDER TEST; the dial is how fast you LOOK at it. This field carries a
        /// frequency that does NOT follow the dial, so a slower rate genuinely
        /// shows fewer samples per period and a fast one shows more.
        ///
        /// 0 or NaN means "use the dial-relative law", so nothing changes for
        /// existing callers and tests.</summary>
        public double AbsoluteHz = double.NaN;

        /// <summary>R286u: effective CH1/CH2 frequency for a run at
        /// <paramref name="rateHz"/>: the absolute tone when one is set, else the
        /// dial-relative law.</summary>
        public double EffectivePrimaryHz(double rateHz)
        {
            if (!double.IsNaN(AbsoluteHz) && AbsoluteHz > 0.0) return AbsoluteHz;
            return FrequencyOf(rateHz);
        }

        /// <summary>R286u: samples per period of the effective CH1 tone at this
        /// rate -- the number that decides whether the sample rate is visible.
        /// Below ~2.5 the tone sits at the Nyquist edge and aliases.</summary>
        public double SamplesPerPeriod(double rateHz)
        {
            double hz = EffectivePrimaryHz(rateHz);
            return hz > 0.0 ? rateHz / hz : 0.0;
        }

        /// <summary>CH3 as a fraction of CH1. 0.6 is chosen so a mis-tuning of
        /// either channel is visible: chan3 is NOT rate/16 any more, because
        /// rate/16 collided with the primary whenever the primary was rate/16
        /// (which is exactly the 16-periods-on-screen default).</summary>
        public double TertiaryRatio = 0.6;

        /// <summary>CH1's frequency for a given dial.</summary>
        public double FrequencyOf(double rateHz)
        {
            if (double.IsNaN(PrimaryHz) || PrimaryHz <= 0.0) return PrimaryOfRate(rateHz);
            return PrimaryHz;
        }

        /// <summary>The derived primary: dial / periods on screen.</summary>
        public double PrimaryOfRate(double rateHz)
        {
            if (!(rateHz > 0.0)) return 0.0;
            double periods = PeriodsOnScreen > 0.5 ? PeriodsOnScreen : 16.0;
            return Math.Round(rateHz / periods);
        }

        /// <summary>The derived chan3: CH1 x ratio.</summary>
        public double TertiaryOfRate(double rateHz)
        {
            double primary = PrimaryOfRate(rateHz);
            double ratio = TertiaryRatio > 0.0 && TertiaryRatio < 1.0 ? TertiaryRatio : 0.6;
            return Math.Round(primary * ratio);
        }

        /// <summary>Optional deterministic noise in codes, 0 = off. Uniform and
        /// seeded, never Random without a seed: two runs of the same test must
        /// produce the same bytes or the log cannot be compared.</summary>
        public int NoiseCodes = 0;

        /// <summary>Seed for <see cref="NoiseCodes"/>.</summary>
        public uint NoiseSeed = 0x9E3779B9u;

        // ---- R286b: what this device CLAIMS, as opposed to what it does ------
        //
        // The generator below can produce samples at any rate. The device the
        // host negotiates with, however, is admitted or refused by two numbers
        // it announces about itself: the converter ceiling and the link budget.
        // Those two numbers are the ONLY reason this instrument can run at
        // 30 MS/s, and they must be stated as choices rather than inherited,
        // because inheriting them is what would have silently capped the dial
        // at 6 MS/s — the hardware's limit, on an instrument that exists
        // precisely because the hardware's limit is not the software's.

        /// <summary>The converter ceiling this device announces (TagAdcCeilingHz).
        ///
        /// WHY IT IS A SEPARATE NUMBER FROM THE DIAL: the dial is what the run
        /// asks for; the ceiling is what the device is allowed to answer for.
        /// Setting them equal would hide a mismatch — a run could never prove
        /// the host enforces the announced ceiling, because no request would
        /// ever exceed it. The default sits ABOVE the dial list so every rate in
        /// the UI is a legal request that the host gates on its own merits.
        ///
        /// TAKEN AT FACE VALUE by the host -- there is NO clamp to the 24 MS/s
        /// mode-0 timer cap. That cap belongs to the STM32's 240 MHz rate ladder;
        /// this device synthesises its samples and has no ladder, so clamping
        /// would leave the announced ceiling a decorative number [the whole
        /// point of R286 is that the scope can be exercised above 10 MS/s].
        /// 40 MS/s is announced because it is a legal, reachable request here,
        /// and the host must gate it on its own merits rather than on a constant
        /// borrowed from hardware this instrument is not.
        /// </summary>
        public uint AdvertisedCeilingHz = 40000000u;

        /// <summary>R287: THE CEILING IS A CAPABILITY, AND A CAPABILITY IS NOT THE
        /// DIAL.
        ///
        /// R286u "fixed" the 40 MS/s wall by setting the announcement equal to the
        /// wire grid of whatever rung the operator had selected. That is the same
        /// bug wearing the opposite coat: his log shows a session opened as
        /// <c>sim://10MS/s/3ch/8bit</c>, and every later request for 20, 30 and
        /// 40 MS/s was refused — correctly, by the host, on the device's own
        /// claim — because the device had announced 10 MS/s. The announcement
        /// was the rate he happened to be sitting on when he pressed Open.
        ///
        /// A real converter does not do that. A board that can convert a billion
        /// samples a second says so before you dial anything, and admits or
        /// refuses each request on its merits. This field is that number: the top
        /// of the range the simulated engine can actually produce, stated once at
        /// Open and never again. The host's gate is exercised on every request
        /// instead of being satisfied by construction.
        ///
        /// Raw converter rate, BEFORE wire decimation: the arithmetic downstream
        /// (per-channel byte totals, the ADC ceiling test) is done at RAW rate and
        /// only then divided by K, so an ordered 10 GS/s at K=3 is a 10 GS/s
        /// conversation that happens to ride a 3.33 GS/s wire grid. 10 GS/s is the
        /// simulator's stated top (he kept it at 10 G while the scope displays to
        /// 100 G), and it fits a u32 (4.29 GS/s does NOT), which is why the u64
        /// tag <see cref="EnfProtocol.TagAdcCeilingHz64"/> exists.
        /// </summary>
        public double AdvertisedCeilingHz64 = 10e9;

        /// <summary>R287: the largest ordered rate the simulated engine will run
        /// to, and the number the ceiling is stated in. Kept in one place so the
        /// announcement and the refusal at Open cannot disagree -- the R286t
        /// review's law: two derivations of one number is how a device resolves
        /// against a cap it never published.</summary>
        public static readonly double AdvertisedCeilingHzTop = 10e9;

        /// <summary>The link budget this device announces (TagLinkBudgetBps), in
        /// BYTES per second, aggregate across all channels.
        ///
        /// THIS IS THE HONEST READING OF "THE HARDWARE ISN'T THERE YET". The
        /// real board's 10,000,000 B/s (80 Mbit/s) is what the firmware's
        /// admission gate enforces, and it is why 3 channels at 8 bits cannot
        /// start above ~3.3 MS/s. Reporting that same number here would make
        /// the instrument refuse the very rates it was built to test — the
        /// simulator has no Ethernet, so charging it for one would be measuring
        /// the thing that was removed.
        ///
        /// What it announces instead is the budget of a link that could
        /// actually carry the dial: 1 Gbit/s of payload, i.e. a Gigabit PHY.
        /// That is a CLAIM, and it is stated in the GET_INFO body and in the
        /// STOP line of every run, so nothing downstream can mistake a
        /// simulated 30 MS/s run for proof that a 100 Mbit/s section could
        /// carry it. Rates above this budget are still refused, by the host,
        /// using the same law that refuses them for the real board.</summary>
        public long LinkBudgetBytesPerSecond = 125000000L;

        /// <summary>R286t: the default 1 Gbit/s payload budget, named once so the
        /// Simulator window can say "the default could not carry this" without
        /// repeating the literal. It is the same number the field above
        /// defaults to, and it is a CLAIM about a Gigabit PHY -- named, printed,
        /// and falsifiable, never a ceiling the device raises for itself.</summary>
        public const long DefaultLinkBudgetBytesPerSecond = 125000000L;

        // R286t CORRECTION (his core self-test, 2 failures): THERE IS NO
        // "EFFECTIVE" BUDGET. The first draft of this round added a method that
        // raised the announced budget to whatever the wire needed --
        // `max(configured, payload x 1.4)`. Two self-tests went red immediately
        // and they were right:
        //
        //   [FAIL] the announced link budget is read by the host, not ignored
        //          -- 125999999 (it announced 126 MB/s where 125 was configured)
        //   [FAIL] the SAME 30 MS/s request is REFUSED against the real
        //          10 MB/s budget
        //          -- it could not be refused, because the "effective" law
        //             overrode an explicit 10 MB/s with 126 MB/s
        //
        // That second test is the one that makes the whole budget story a
        // MEASUREMENT rather than decoration: the simulator's admission is only
        // interesting because the number it replaces would have said no. A law
        // that silently overrides an explicitly configured 10 MB/s can never be
        // caught saying no, so it proves nothing.
        //
        // THE LAW NOW: LinkBudgetBytesPerSecond is announced EXACTLY as set, and
        // that is what the host's admission gate enforces. Nothing inflates it.
        // A rate above the ordered range therefore needs a budget the operator
        // (or the Simulator window, on their behalf, with a log line) SETS --
        // the device never raises its own ceiling behind a configured number.

        /// <summary>R286t: THE WIRE DECIMATION OF THE SIMULATED LINK.
        ///
        /// His architectural order: simulate 10 MS/s .. 100 GS/s. The protocol
        /// cannot carry that as-is -- TagRateHz is a u32, so 4.295 GS/s is the
        /// hard field limit, and 100 GS/s is not a link any of us has. But the
        /// order is not "build a 100 GS/s link": it is "have the infrastructure
        /// ready and test wherever the system can reach".
        ///
        /// Decimation is the honest seam, and the product already has it: the
        /// ENF real board's SKIP/AVG/RMS modes send rate/K instead of every
        /// sample, and the host reconstructs the effective grid from the echo.
        /// A simulated device can therefore honestly announce: "the ANALYSER is
        /// at N GS/s; this wire carries one sample in K of it". Everything
        /// downstream (decode, store, meters, FFT axis) runs its real path on
        /// the reduced grid, which is exactly what he asked for -- a bug in the
        /// data path still shows up.
        ///
        /// K = 1 means "no decimation" and is the default: below the protocol
        /// limit nothing about this changes.
        ///
        /// WHAT THIS DOES NOT DO: it does not claim the scope met 10 GS/s of
        /// throughput. The claim is the same kind as the announced budget --
        /// named, printed, and auditable -- and the honest limit is stated as
        /// the system's own measured capacity, not a datasheet number.</summary>
        public ushort WireDecimation = 1;

        /// <summary>R286t: the ORDERED (analyser) rate in Hz, which may exceed the
        /// u32 <c>RateHz</c> field that actually rides the protocol.
        ///
        /// 0 means "same as RateHz" and is the default, so nothing below the
        /// protocol limit changes. When it is larger, the device generates on the
        /// WIRE rate and the difference is stated in the boot log, in the
        /// endpoint key, and here -- never discovered later from a chart axis
        /// that quietly reads 4.29 GS/s.
        ///
        /// It is a double on purpose: the u32 is the protocol's limit, not the
        /// instrument's.</summary>
        public double OrderedRateHz;

        /// <summary>The ordered rate actually in force: OrderedRateHz when set,
        /// otherwise the wire rate.</summary>
        public double EffectiveOrderedRateHz
        {
            get { return OrderedRateHz > 0.0 ? OrderedRateHz : RateHz; }
        }

        /// <summary>R286t: the highest ORDERED rate this infrastructure targets.
        /// A request above it is refused by name rather than silently clamped,
        /// because a clamp here would be the same lie the 24 MS/s echo was.</summary>
        public static readonly double OrderedRateHzCap = 100e9;

        /// <summary>Free-form note that rides the STOP diagnostics line, so a
        /// log can say WHICH link the run was admitted against.</summary>
        public string LinkClaim = "SIMULATED in-process link — no PHY, no measured carrier";
    }

    /// <summary>R286: the sample generator. Stateless per sample — one call
    /// yields one channel's code for one grid index.</summary>
    public sealed class SimulatedEnfSignal
    {
        private readonly SimulatedEnfSignalOptions _options;
        private readonly uint _step1;      // phase step for CH1/CH2 (derived from the dial)
        private readonly uint _step3;      // phase step for CH3 (60 % of CH1)
        private readonly int _fullScale;   // codes for the configured width, minus 1
        private readonly int _bytesPerSample;
        private readonly int _centre;
        private readonly int _bits;

        /// <summary>Builds a generator for one run. <paramref name="bits"/>
        /// selects the ADC width the board is pretending to have: 8 or 16.</summary>
        public SimulatedEnfSignal(SimulatedEnfSignalOptions options, int bits)
            : this(options, bits, 0.0)
        {
        }

        /// <summary>R286u: THE GENERATOR RUNS AT THE RUN'S RATE, NOT THE ONE THE
        /// OPTIONS HAPPEN TO CARRY.
        ///
        /// This constructor takes the rate the SESSION is actually streaming at
        /// and derives the phase step from THAT. The old code derived the step
        /// from <c>options.RateHz</c> -- the rate the simulator was built with,
        /// set once when the window opened -- while the board streamed windows at
        /// <c>_rateHz</c>, the rate THIS RUN agreed on. Those are different
        /// numbers the moment anything re-tunes the session, and the tone then
        /// reads wrong by exactly the ratio.
        ///
        /// His report: "I ran the simulator at 10 MS/s and the metric says 2.5
        /// MHz." 2.5 MHz is exactly what a step built for a 10 MS/s engine
        /// produces when its samples are emitted at 40 MS/s: 10/16 = 625 kHz
        /// x 4 = 2.5 MHz. The engine and the run were four times apart.
        ///
        /// <paramref name="runRateHz"/> = 0 keeps the old behaviour, so every
        /// existing caller and test reads exactly as before.</summary>
        public SimulatedEnfSignal(SimulatedEnfSignalOptions options, int bits, double runRateHz)
        {
            if (options == null) throw new ArgumentNullException("options");
            // The rate the samples are emitted at. This is the ONLY rate the
            // signal law may use, because it is the rate the host's time axis
            // divides by when it measures the tone.
            double rateHz = runRateHz > 0.0 ? runRateHz : (double)options.RateHz;
            if (rateHz <= 0.0)
                throw new ArgumentOutOfRangeException("options", "the run rate must be positive");
            if (options.RateHz == 0)
                throw new ArgumentOutOfRangeException("options", "RateHz must be positive; a simulator must not invent a dial");
            if (options.ChannelCount < 1 || options.ChannelCount > 3)
                throw new ArgumentOutOfRangeException("options", "ChannelCount must be 1..3 (the board has three ADCs)");
            if (options.VrefVolts <= 0)
                throw new ArgumentOutOfRangeException("options", "VrefVolts must be positive");
            if (bits != 8 && bits != 16)
                throw new ArgumentOutOfRangeException("bits", "8 or 16 (the board's legacy RAW widths)");
            if (options.PrimaryHz < 0)
                throw new ArgumentOutOfRangeException("options", "PrimaryHz must be >= 0 (NaN = derive from the dial)");
            // The dial is the physics here: a simulator whose signal does not
            // move with the rate cannot show whether a >10 MS/s pipeline is
            // stable, because the same 1 MHz tone is a 33-period screen at
            // 10 MS/s and a 3-period blur on a fast one. Derived locally, never
            // written back into the caller's options -- mutating an argument is
            // how one run silently changes the next.
            double primaryHz = options.EffectivePrimaryHz(rateHz);
            double tertiaryHz = double.IsNaN(options.TertiaryHz)
                ? options.TertiaryOfRate(rateHz)
                : options.TertiaryHz;
            _options = options;
            // The rate this generator emits at. Kept so Achieved*Hz reports the
            // tone the HOST will measure rather than the one this object was
            // asked for.
            _runRateHz = rateHz;
            _bits = bits;
            _fullScale = (1 << (bits - 1)) - 1;    // 127 or 32767
            _bytesPerSample = bits == 8 ? 1 : 2;
            _centre = bits == 8 ? 0 : 0;
            // phase is a 32-bit revolution; the step is chosen so the
            // accumulator repeats EXACTLY one period per (rate/PrimaryHz)
            // samples when that ratio divides the revolution, and is otherwise
            // the closest representable step. The residual is reported by
            // <see cref="AchievedPrimaryHz"/> so a test can bound it rather
            // than assume it away.
            _step1 = StepFor(primaryHz, rateHz);
            // R286p: chan3 used to be rate/16, which COLLIDES with the primary
            // whenever the primary is rate/16 -- and rate/16 is exactly the
            // default periods-on-screen. His 40 MS/s run read 2.4 / 2.4 / 1.5
            // MHz because of a different accident (a fixed 1 MHz primary); the
            // collision would have produced the same "two channels are one
            // channel" reading for a much worse reason. chan3 is now a stated
            // fraction (60 %) of chan1: at 40 MS/s that reads 2.5 / 2.5 / 1.5
            // MHz, three separate tones.
            _step3 = StepFor(tertiaryHz, rateHz);
        }

        /// <summary>R286u: the rate this generator EMITS at -- the session's run
        /// rate. Every frequency law divides by this, never by the
        /// construction-time option.</summary>
        private readonly double _runRateHz;

        /// <summary>The rate this generator emits at, in Hz.</summary>
        public double RunRateHz { get { return _runRateHz; } }

        /// <summary>The bits this generator encodes.</summary>
        public int Bits { get { return _bits; } }

        /// <summary>Bytes per sample on the wire for this width. Cached, not
        /// recomputed: this is read once per sample inside the encode hot loop.</summary>
        public int BytesPerSample { get { return _bytesPerSample; } }

        /// <summary>The frequency the 32-bit phase accumulator ACTUALLY
        /// produces. Equal to the request when it is exactly representable;
        /// otherwise the residual is explicit so no test has to guess.</summary>
        public double AchievedPrimaryHz
        {
            get { return _step1 * _runRateHz / 4294967296.0; }
        }

        /// <summary>The CH3 frequency the accumulator actually produces.</summary>
        public double AchievedTertiaryHz
        {
            get { return _step3 * _runRateHz / 4294967296.0; }
        }

        /// <summary>Encode <paramref name="count"/> samples of channel
        /// <paramref name="channel"/> starting at <paramref name="firstSample"/>
        /// into <paramref name="destination"/>. The destination must already be
        /// the right size; offsets are taken from the width, exactly like the
        /// firmware's raw block packer.</summary>
        public void EncodeInto(int channel, long firstSample, int count,
                               byte[] destination, int offset)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            if (channel < 0 || channel >= _options.ChannelCount)
                throw new ArgumentOutOfRangeException("channel");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            int width = BytesPerSample;
            if (offset < 0 || count > (destination.Length - offset) / width)
                throw new ArgumentOutOfRangeException("offset", "destination too small for count samples");
            // ---- THE HOT LOOP, and it has to stay one.
            //
            // His bench measured this: 30 MS/s x 3 ch ran at 4.87 on a 10 MS/s
            // dial, and the R286j split said encode 0.065 ms against publish
            // 0.041 -- the SIMULATOR was the bottleneck, not the host. 0.065 ms
            // for 4,302 samples is ~15 ns a sample, which is what this loop
            // cost while it re-read every option, re-divided the channel branch
            // and re-derived the phase step for EVERY sample.
            //
            // All of that is loop-invariant, so it is hoisted. The ARITHMETIC
            // ORDER IS UNCHANGED -- same multiply, same table interpolation,
            // same `v * fullScale / vref` and same Math.Round -- because a
            // re-associated expression is not bit-identical in floating point
            // and the signal-law assertions compare exact codes. This is a
            // speed change, never a semantics one.
            uint step;
            uint phaseOffset;
            if (channel == 0) { step = _step1; phaseOffset = 0u; }
            else if (channel == 1) { step = _step1; phaseOffset = 0x40000000u; }
            else { step = _step3; phaseOffset = 0u; }   // +90 degrees, exact in a 32-bit circle
            bool third = channel == 2;                  // the "sits near a rail" channel
            double fullScale = _fullScale;
            double vref = _options.VrefVolts;
            double offsetVolts = _options.OffsetVolts;
            double amplitudeVolts = _options.AmplitudeVolts;
            int noiseCodes = _options.NoiseCodes;
            uint noiseSeed = _options.NoiseSeed;
            uint noiseChannel = (uint)channel * 40503u;

            for (int i = 0; i < count; i++)
            {
                long sample = firstSample + i;
                uint phase = unchecked((uint)(step * (ulong)sample) + phaseOffset);
                double v = offsetVolts + amplitudeVolts * SineOfPhase(phase);
                if (third) v += amplitudeVolts * 0.5;
                int code = (int)Math.Round(v * fullScale / vref);
                if (noiseCodes > 0)
                {
                    // Same xorshift32 as NoiseAt, inlined: a call per sample is
                    // the cost this loop is trying to remove.
                    uint x = unchecked((uint)(sample * 2654435761u) + noiseChannel + noiseSeed);
                    x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                    code += (int)(x % (uint)(2 * noiseCodes + 1)) - noiseCodes;
                }
                if (code > _fullScale) code = _fullScale;
                if (code < -_fullScale - 1) code = -_fullScale - 1;
                if (width == 1)
                {
                    // The firmware's 8-bit legacy block is SIGNED bytes: the
                    // host's FmtI8 path reads them with `unchecked((sbyte))`,
                    // so the simulator must write a sbyte, not a code xor 0x80.
                    destination[offset + i] = unchecked((byte)(sbyte)code);
                }
                else
                {
                    destination[offset + 2 * i] = (byte)(code & 0xFF);
                    destination[offset + 2 * i + 1] = (byte)((code >> 8) & 0xFF);
                }
            }
        }

        /// <summary>One channel's code at one grid index. Deterministic and
        /// branch-light; this is the hot path at 30 MS/s x 3 channels
        /// (~90 million calls per simulated second), so it stays integer-only.</summary>
        public short CodeAt(int channel, long sample)
        {
            uint phase;
            double frequencyScale;
            if (channel == 0)
            {
                phase = unchecked((uint)(_step1 * (ulong)sample));
                frequencyScale = 1.0;
            }
            else if (channel == 1)
            {
                // +90 degrees: a quarter revolution, exact in a 32-bit circle.
                phase = unchecked((uint)(_step1 * (ulong)sample) + 0x40000000u);
                frequencyScale = 1.0;
            }
            else
            {
                phase = unchecked((uint)(_step3 * (ulong)sample));
                frequencyScale = 1.0;
            }
            // Sine from the top 12 bits of the phase: 4096 table entries
            // computed once per generator, interpolated linearly. Enough to
            // make a 1 MHz trace look like a sine at 30 MS/s (30 points per
            // period) and cheap enough to run 90 million times a second.
            double v = _options.OffsetVolts + _options.AmplitudeVolts * frequencyScale
                       * SineOfPhase(phase);
            if (channel == 2)
            {
                // The "sits near a rail" channel: a real bench channel with a
                // large DC offset. Clamped, not wrapped — the ADC saturates.
                v += _options.AmplitudeVolts * 0.5;
            }
            int code = (int)Math.Round(v * _fullScale / _options.VrefVolts);
            if (_options.NoiseCodes > 0)
            {
                code += NoiseAt(sample, channel);
            }
            if (code > _fullScale) code = _fullScale;
            if (code < -_fullScale - 1) code = -_fullScale - 1;
            return (short)code;
        }

        private int NoiseAt(long sample, int channel)
        {
            // xorshift32, seeded per run: uniform, deterministic, and with no
            // allocation. A simulator that used System.Random per sample would
            // cost more than the sine and still not be reproducible across
            // .NET versions.
            uint x = unchecked((uint)(sample * 2654435761u + (uint)channel * 40503u + _options.NoiseSeed));
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            int span = 2 * _options.NoiseCodes + 1;
            return (int)(x % (uint)span) - _options.NoiseCodes;
        }

        // ---- sine, computed once ------------------------------------------
        private const int SineEntries = 4096;
        private const int SineShift = 20;          // 32 - 12: top 12 bits index the table
        private const int SineMask = (1 << SineShift) - 1;
        private static readonly double[] SineTable = BuildSineTable();

        private static double[] BuildSineTable()
        {
            var table = new double[SineEntries + 1];   // +1 so interpolation never wraps
            for (int i = 0; i <= SineEntries; i++)
                table[i] = Math.Sin(2.0 * Math.PI * i / SineEntries);
            return table;
        }

        private static double SineOfPhase(uint phase)
        {
            int index = (int)(phase >> SineShift);
            int frac = (int)(phase & SineMask);
            double a = SineTable[index];
            double b = SineTable[index + 1];
            return a + (b - a) * (frac * (1.0 / (SineMask + 1)));
        }

        private static uint StepFor(double frequencyHz, double rateHz)
        {
            if (rateHz <= 0) return 0u;
            double step = frequencyHz / rateHz * 4294967296.0;
            if (step >= 4294967296.0) return 4294967295u;
            if (step <= 0.0) return 0u;
            return (uint)Math.Round(step);
        }
    }
}
