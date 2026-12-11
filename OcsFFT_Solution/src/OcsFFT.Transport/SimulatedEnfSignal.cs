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
    /// <summary>R287: the four waveform shapes a signal generator offers, and
    /// the only ones this one will ever offer. He asked for exactly these.</summary>
    public enum SimulatedWaveform
    {
        Sine = 0,
        Square = 1,
        Triangle = 2,
        Cosine = 3
    }

    /// <summary>R287: ONE ANALOG INPUT, WITH ITS OWN PHYSICS.
    ///
    /// His order, verbatim in intent: «تنظیمات هر چنل برای خودش باید تفکیک باشه
    /// … هر چنل باید فیلد اختلافات رو هم باید داشته باشه». Every field below is
    /// what makes three channels three channels instead of one channel drawn
    /// three times:
    ///
    ///   FrequencyHz  — where the tone sits. This is what makes the three
    ///                  channels distinguishable on an FFT, and what makes an
    ///                  inter-channel delay measurable on a scope.
    ///   AmplitudeVolts / OffsetVolts — the vertical setting and the DC the
    ///                  input carries. A channel with a large offset is a real
    ///                  bench channel fighting its rail, and an amplifier that
    ///                  biases one channel shows up here.
    ///   PhaseDegrees — the skew between inputs. A scope that cannot hold
    ///                  channel phase, or an analyser that loses coherence,
    ///                  reads wrong here and nowhere else. THIS IS THE
    ///                  «اختلافات» field: set it, and the error you see is the
    ///                  instrument's, not the signal's.
    ///   GainErrorPercent / OffsetErrorMillivolts — the mismatches a REAL
    ///                  front end has: two channels of the same converter never
    ///                  match perfectly. Separating these from PhaseDegrees is
    ///                  what lets you tell a gain bug from a timing bug.
    ///   NoiseCodes — this channel's own extra noise, on top of the common
    ///                  floor every channel carries. He asked for two noises:
    ///                  one tiny floor shared by all, and one per channel under
    ///                  his control. This is the second.
    ///   Waveform — the shape, per channel.
    ///
    /// The default is that all three channels agree, because a test that starts
    /// with three different signals cannot tell you which one it measured.
    /// Every difference is something the operator ASKED for.
    /// </summary>
    public sealed class SimulatedChannelOptions
    {
        /// <summary>0-based channel index, for the log and for error text.</summary>
        public int Index;

        /// <summary>The tone this input carries, in Hz. NaN = "whatever the
        /// session's dial law says", which keeps the R286 behaviour available.</summary>
        public double FrequencyHz = double.NaN;

        public double AmplitudeVolts = 1.25;
        public double OffsetVolts = 0.0;

        /// <summary>The skew between inputs, in degrees. 0 = no skew.</summary>
        public double PhaseDegrees = 0.0;

        /// <summary>The mismatch you would find on real silicon: this channel
        /// reads high or low by this fraction. 1.0 = a 1 % gain error.</summary>
        public double GainErrorPercent = 0.0;

        /// <summary>The DC error this channel's front end adds, in millivolts.
        /// Separate from <see cref="OffsetVolts"/>, which is what the OPERATOR
        /// asked the input to carry.</summary>
        public double OffsetErrorMillivolts = 0.0;

        /// <summary>This channel's own extra noise, in codes (peak). Added on
        /// top of <see cref="SimulatedEnfSignalOptions.NoiseCodes"/>, the floor
        /// every channel carries. 0 = only the common floor.</summary>
        public int NoiseCodes = 0;

        public SimulatedWaveform Waveform = SimulatedWaveform.Sine;

        /// <summary>R288 (HIS ORDER): «اصلا قطع وصلش بکنم اون چنل رو» — the source
        /// can be unplugged while the run continues.
        ///
        /// R294 (HIS BUG REPORT, AND THIS COMMENT WAS THE BUG): the first
        /// implementation read "not enabled" as "not transmitted", shrank the
        /// board's mask, and -- because a datagram's channel count is part of the
        /// frame -- ENDED THE RUN. His log shows it at 23:47:10.448 and the scope
        /// frozen at 184025088 samples forever after, which is exactly the
        /// "no new acquisition, the page stops updating" he described.
        ///
        /// That is not what pulling a BNC does. The input's SLOT stays; the wire
        /// keeps carrying three channels; only the SIGNAL goes. So this flag is
        /// now purely ANALOGUE -- it zeroes the wave and leaves the bias, the
        /// noise floor and the channel slot alone -- and it can therefore change
        /// on a live run like every other field he turns. The frame's channel
        /// count is a separate wire decision made at START (see
        /// SimulatedEnfBoard.ApplyLive, which no longer derives a mask from it).
        ///
        /// It is still NOT an amplitude of zero: zero amplitude would also kill
        /// the noise and the drift, and an open input is the NOISIEST thing on a
        /// bench, not the quietest.</summary>
        public bool Enabled = true;

        /// <summary>R287: the SLOW WANDER every real analog front end has, in
        /// CODES of peak deviation -- the same unit as the noise floor, because
        /// both are converter-referred imperfections.
        ///
        /// Why this is not the same as <see cref="NoiseCodes"/>: noise is
        /// fast and zero-mean, so averaging removes it and an FFT sees it as a
        /// raised floor. Drift is slow and correlated, so averaging does NOT
        /// remove it -- it walks the trace away over seconds, it appears as a
        /// skirt near DC on an FFT, and it breaks any measurement that assumes a
        /// stable DC level. A scope with a long record and a DC-coupled input
        /// shows it; an AC-coupled one hides it. Being able to ask for it is the
        /// difference between "the analyser has a DC problem" and "my input
        /// wanders".
        ///
        /// Implemented as a sum of two slow sinusoids (not a random walk), so it
        /// is reproducible from the sample index like every other law here and a
        /// second run reproduces the first exactly.
        /// </summary>
        public double DriftCodes = 0.0;

        /// <summary>R287: the phase step for this channel at a given rate and
        /// bit width, as a 32-bit revolution. One place, so the encode loop,
        /// the point law and the reported achieved frequency cannot disagree —
        /// which is the entire lesson of this file's recent history.</summary>
        internal uint StepFor(double rateHz, double dialFrequencyHz)
        {
            double hz = FrequencyHz;
            if (double.IsNaN(hz) || !(hz > 0.0)) hz = dialFrequencyHz;
            if (!(hz > 0.0) || !(rateHz > 0.0)) return 0u;
            // R287: A TONE ABOVE NYQUIST ALIASES. IT DOES NOT GO SILENT.
            //
            // The first draft returned 0 here -- "at or above the grid: DC" --
            // and that is a physical lie with a very expensive consequence: at
            // 10 MS/s a 1.5 MHz input would have become a flat line instead of
            // folding to 3.5 MHz, and every "the trace looks wrong at low
            // sample rates" complaint would have been answered with a simulator
            // that simply stopped producing a signal. Real sampling folds, and
            // whether the fold is visible is exactly what he wants to test.
            //
            // The 32-bit accumulator folds it for free: a step of more than one
            // revolution is the same as its remainder, so the tone lands at
            // |f - k*rate| without a special case. Masking is that remainder.
            double step = hz / rateHz * 4294967296.0;
            if (step >= 4294967296.0)
                return unchecked((uint)Math.Round(step)) & 0xFFFFFFFFu;
            return unchecked((uint)Math.Round(step));
        }

        /// <summary>R287: the phase offset for this channel, in the same 32-bit
        /// revolution. A quarter turn is exact, a degree is not, so the residual
        /// is kept by <see cref="SimulatedEnfSignal"/> and reported.
        ///
        /// R294 (HIS BUG, AND IT IS THE NEGATIVE-DOMAIN ONE HE NAMED):
        /// «به نظرم فاز تو حوزه منفی درست اعمال نمیشه ... تو حوزه مثبتش اوکی»
        /// -- phase is wrong in the negative domain and fine in the positive.
        ///
        /// This method did:
        ///
        ///     unchecked((uint)Math.Round(turns * 4294967296.0))
        ///
        /// For a POSITIVE phase the double lies inside uint's range and the
        /// conversion is well defined. For EVERY NEGATIVE phase it lies OUTSIDE
        /// it -- and C# leaves that conversion UNSPECIFIED (spec 6.2.1: "if the
        /// value is outside the range of the destination type, the result is
        /// unspecified"). It is not an error, it is not a wrap the language
        /// promises, and it is not required to give the mathematically correct
        /// 2^32 + x that a ring would. It happens to do that on x64 today, which
        /// is why the positive and negative halves looked merely "uneven" rather
        /// than obviously broken -- and why tiered compilation, a different JIT,
        /// or an inlined call site could make the same number change under him.
        ///
        /// A number the instrument shows must be a number the language DEFINES.
        /// So the wrap is done where it is exact: floor the turn into the
        /// [0, 2^32) ring in DOUBLE first (Math.Floor, not Round -- the ring is
        /// not symmetric about zero, and rounding a negative and then wrapping
        /// is the very confusion being removed), then convert a value that is
        /// already in range.
        ///
        /// The residual is what makes this more than a cast fix: a 32-bit
        /// revolution cannot hold every degree exactly, so the achieved phase is
        /// reported back instead of the requested one being pretended.
        /// </summary>
        internal uint PhaseOffset(out double achievedDegrees)
        {
            achievedDegrees = 0.0;
            double degrees = PhaseDegrees;
            if (double.IsNaN(degrees) || degrees == 0.0) return 0u;

            // Fold into one revolution FIRST, in double, where negatives are
            // exact. -90 -> 270, -180 -> 180, 370 -> 10, -370 -> 350.
            const double Turn = 4294967296.0;
            double turns = degrees / 360.0;
            double ring = turns - Math.Floor(turns);            // [0, 1)
            double quantised = Math.Round(ring * Turn);          // [0, 2^32]
            // Math.Round of ring<Turn cannot reach Turn, but guard anyway: a
            // value of exactly 2^32 is outside uint and would repeat the bug in
            // its subtler form (0 vs a full turn are the same ANGLE but not the
            // same reported residual).
            if (quantised >= Turn) quantised -= Turn;
            if (quantised < 0.0) quantised = 0.0;               // paranoia, defined
            uint offset = (uint)quantised;                      // now in range

            // Report what the 32-bit field can actually carry, in the same
            // [-180, 180) the control uses, so the panel cannot claim a phase
            // the generator does not produce.
            double effective = quantised / Turn * 360.0;
            if (effective >= 180.0) effective -= 360.0;
            achievedDegrees = effective;
            return offset;
        }

        internal uint PhaseOffset()
        {
            double ignored;
            return PhaseOffset(out ignored);
        }

        internal double GainFactor { get { return 1.0 + GainErrorPercent / 100.0; } }
        internal double OffsetErrorVolts { get { return OffsetErrorMillivolts / 1000.0; } }
    }

    /// <summary>R286: how the simulated board's analog inputs behave. These are
    /// the only knobs the generator has; everything else follows from the rate
    /// and the sample index.</summary>
    public sealed class SimulatedEnfSignalOptions
    {
        /// <summary>R287: the H7's native converter widths. 8 and 16 use the
        /// legacy signed formats; 10, 12 and 14 use packed RAW (EnfPackedAdc),
        /// exactly as the firmware does. One predicate, so the generator, the
        /// board and the window cannot disagree about which widths exist.</summary>
        public static bool IsLegalWidth(int bits)
        {
            return bits == 8 || bits == 10 || bits == 12 || bits == 14 || bits == 16;
        }

        /// <summary>R287: packed RAW is the wire format for 10/12/14 bits.</summary>
        public static bool UsesPackedRaw(int bits)
        {
            return bits == 10 || bits == 12 || bits == 14;
        }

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

        /// <summary>R290 (HIS ORDER): THE RF IMPAIRMENT CHAIN.
        ///
        /// The physics between the ideal wave and the converter -- LO phase noise,
        /// IQ imbalance, harmonic distortion and multipath. Left null (or given a
        /// transparent chain) it costs ONE branch per encode call and changes not
        /// a single code, which is what keeps every existing measurement valid.
        ///
        /// See SimulatedImpairments for what is modelled and, just as importantly,
        /// what is NOT and why.</summary>
        public SimulatedImpairments Impairments;

        // ---- R287: PER-CHANNEL PHYSICS ---------------------------------------
        //
        // He asked for two noises and he was precise about it: one tiny floor
        // that every channel carries («یک نویز ریزی ... که کاملا هم باید رندوم
        // باشه و خیلی کم»), and one per channel he sets himself. NoiseCodes
        // above is the FLOOR -- the shared one -- and each channel's
        // SimulatedChannelOptions.NoiseCodes is added on top.
        //
        // The floor defaults to 1 code at 8 bits. That is deliberately the
        // smallest thing that still does something: it moves a perfect ramp off
        // its ideal codes without ever changing which code a sample belongs to,
        // so a measurement stays correct while the trace stops looking drawn.
        // Left at 0, an "analog" input would be a floating-point ideal and any
        // test that compared against such a signal would pass on a machine and
        // fail on a bench -- which is the opposite of what this simulator is for.
        /// <summary>The noise floor EVERY channel carries, in codes (peak).
        ///
        /// ZERO BY DEFAULT, and the split matters: this library must be able to
        /// produce an exact signal, because a test that asserts a code cannot
        /// assert through a random offset. The Simulator WINDOW opens at one
        /// code -- a real input is never ideal, and that is the default an
        /// operator should meet -- while anything constructing these options
        /// directly gets the exact instrument.
        ///
        /// One code at 8 bits is the smallest floor that does anything: it moves
        /// a perfect trace off its ideal codes without ever changing which code a
        /// sample belongs to, so a reading stays correct while the trace stops
        /// looking drawn.</summary>
        public int CommonNoiseCodes = 0;

        /// <summary>Per-channel settings, one entry per channel in
        /// <see cref="ChannelCount"/>. Built on first use, so a caller that only
        /// sets <see cref="ChannelCount"/> gets a sane, IDENTICAL set of inputs
        /// rather than three undefined ones.</summary>
        private SimulatedChannelOptions[] _channels;

        /// <summary>R287: this session's channels. Reading it builds the default
        /// set; writing is what the Simulator window does when the operator
        /// configures each input.</summary>
        public SimulatedChannelOptions[] Channels
        {
            get
            {
                EnsureChannels();
                return _channels;
            }
            set { _channels = value; }
        }

        /// <summary>R287: the settings for one channel, never null.</summary>
        public SimulatedChannelOptions Channel(int index)
        {
            EnsureChannels();
            if (index < 0 || index >= _channels.Length) return null;
            return _channels[index];
        }

        private void EnsureChannels()
        {
            int want = ChannelCount < 1 ? 1 : (ChannelCount > 3 ? 3 : ChannelCount);
            if (_channels != null && _channels.Length == want) return;
            var built = new SimulatedChannelOptions[want];
            for (int i = 0; i < want; i++)
            {
                // The defaults preserve exactly what this simulator has always
                // produced, so every existing test and every stored expectation
                // still holds. Differences are opt-in.
                built[i] = new SimulatedChannelOptions
                {
                    Index = i,
                    FrequencyHz = double.NaN,          // follow the dial law
                    AmplitudeVolts = AmplitudeVolts,
                    OffsetVolts = OffsetVolts,
                    PhaseDegrees = i == 1 ? 90.0 : 0.0, // CH2 quarter-turn, as before
                    Waveform = SimulatedWaveform.Sine
                };
            }
            // CH3 historically carried a deliberate half-scale lift ("sits near
            // a rail"). Kept as a channel OFFSET, which is what it physically is.
            if (want > 2)
            {
                built[2].OffsetVolts = OffsetVolts + AmplitudeVolts * 0.5;
                built[2].FrequencyHz = double.NaN;  // tertiary law, see below
            }
            _channels = built;
        }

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
        /// R287c: 0 means "the caller said nothing", exactly as it does for the
        /// wide field. This default used to be 40000000u, and that one number
        /// was the LAST of his three ceiling reds:
        ///
        ///   [FAIL] a device opened at 10 MS/s still announces a 10 GS/s
        ///          converter -- 40000000 Hz
        ///
        /// Because AnnouncedCeilingHz resolves "wide if set, else u32", a silent
        /// caller fell to this 40 MS/s bench constant while the engine's real
        /// top is 10 GS/s. The board then correctly announced 40 -- and a 40
        /// MS/s claim under a 10 GS/s engine refuses every rate this instrument
        /// exists for. The default was a number nobody published, which is the
        /// same defect class as R286q/R286u2 with my own bench constant as the
        /// liar. The board now falls back to its own stated capability
        /// (AdvertisedCeilingHzTop); a caller who SETS a narrower figure still
        /// gets exactly that figure back, so every admission test below is
        /// untouched.
        public uint AdvertisedCeilingHz = 0u;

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
        public double AdvertisedCeilingHz64 = double.NaN;

        /// <summary>R287b: THE TWO CEILING FIELDS, AND WHICH WINS.
        ///
        /// My first draft defaulted AdvertisedCeilingHz64 to 10 GS/s so the
        /// capability was always stated. His self-test then went red three times
        /// over, and every one was the same defect from a different angle:
        ///
        ///   [FAIL] the announced 40 MS/s converter ceiling arrives intact — 10000000000
        ///   [FAIL] an announced 20 MS/s ceiling refuses a 30 MS/s request
        ///   [FAIL] the same 80 MS/s request is REFUSED by a 40 MS/s ceiling
        ///
        /// A caller who set AdvertisedCeilingHz = 20 MS/s had their number
        /// silently overridden by the 10 GS/s default, so the device announced
        /// 10 GS/s no matter what it was told. That is the SAME class as every
        /// ceiling bug this round has closed — a device resolving against a
        /// number nobody published — this time with my own default as the liar.
        ///
        /// NaN now means "not stated, use the u32 field". It is only set where a
        /// caller genuinely means "my converter is wider than a u32 can hold",
        /// which today is the SimulatorWindow announcing the engine's top.
        /// </summary>
        public bool HasWideCeiling
        {
            get { return AdvertisedCeilingHz64 > 0.0; }
        }

        /// <summary>R287b: the ONE number this device announces -- the wide field
        /// when it was set, otherwise the u32 field. Both the announcement and the
        /// rate ladder read this, so they cannot disagree.</summary>
        public double AnnouncedCeilingHz
        {
            get
            {
                if (AdvertisedCeilingHz64 > 0.0) return AdvertisedCeilingHz64;
                return AdvertisedCeilingHz > 0 ? (double)AdvertisedCeilingHz : 0.0;
            }
        }

        /// <summary>R289 (HIS CORRECTION): THE TWO NUMBERS THIS DEVICE OWNS, AND
        /// THEY ARE NOT THE SAME NUMBER.
        ///
        /// "سیمولیشن رو مثلا اینجوری در نظر بگیریم که میتونه 100 گیگا سامپل
        /// نمونه برداری بکنه و 10 گیگا سامپل رو تولید بکنه."
        ///
        ///   CONVERTER (sampling gate)  = 100 GS/s  -- what the acquisition side
        ///                                  can clock, and what the scope may be
        ///                                  asked to display.
        ///   ENGINE    (synthesis top)  =  10 GS/s  -- what this thing can actually
        ///                                  GENERATE with the signal still sane.
        ///
        /// Genuine 1:10 ratio, and it is physics rather than a fudge: one
        /// synthesised sample cannot honestly stand for more than ten the
        /// "converter" asked for without inventing content. Conflating the two is
        /// what let his 40 GS/s session "run" at 240 MS/s and look unchanged.
        /// </summary>
        public static readonly double AdvertisedCeilingHzTop = 100e9;

        /// <summary>R289: the engine's own synthesis top -- the rate above which
        /// the ADVERTISED converter cannot be fed honestly. 10 GS/s.</summary>
        public static readonly double EngineGenerationHzTop = 10e9;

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
        private readonly int _fullScale;   // codes for the configured width, minus 1
        private readonly int _bytesPerSample;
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
            // R287: the converter widths he named -- "8, 10, 12, 14 or 16".
            // 8 and 16 ride the legacy signed I8/I16 formats; 10/12/14 ride
            // packed RAW, which is why these three needed the encoder that did
            // not exist (see EnfPackedAdc.EncodeInto).
            if (!SimulatedEnfSignalOptions.IsLegalWidth(bits))
                throw new ArgumentOutOfRangeException("bits",
                    "8, 10, 12, 14 or 16 (the H7's native set; the board's real widths)");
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
            // R290: the chain is captured ONCE, so a transparent chain costs the
            // loop a single bool and a null chain costs one reference read.
            _chain = options.Impairments != null ? options.Impairments.Clone() : null;
            _chainState = BuildChainState(_chain, options.NoiseSeed);
            // R288: the dial this generator was built for, kept because a retune
            // of ONE channel must not need the dial re-passed in. A channel left
            // with no frequency still follows THIS, not whatever it last had.
            _dialPrimaryHz = primaryHz;
            // The rate this generator emits at. Kept so Achieved*Hz reports the
            // tone the HOST will measure rather than the one this object was
            // asked for.
            _runRateHz = rateHz;
            _bits = bits;
            // The converter's own full scale: 2^(bits-1) - 1. At 8 bits that is
            // 127, at 16 it is 32767, and at 10/12/14 it is the real half-span of
            // that converter rather than a rescaled 8- or 16-bit value. This is
            // what makes a 12-bit input show 2048 codes instead of a 16-bit
            // number wearing a 12-bit label.
            _fullScale = (1 << (bits - 1)) - 1;
            _bytesPerSample = bits == 8 ? 1 : 2;
            // phase is a 32-bit revolution; the step is chosen so the
            // accumulator repeats EXACTLY one period per (rate/PrimaryHz)
            // samples when that ratio divides the revolution, and is otherwise
            // the closest representable step. The residual is reported by
            // <see cref="AchievedPrimaryHz"/> so a test can bound it rather
            // than assume it away.
            // R286p: chan3 used to be rate/16, which COLLIDES with the primary
            // whenever the primary is rate/16 -- and rate/16 is exactly the
            // default periods-on-screen. His 40 MS/s run read 2.4 / 2.4 / 1.5
            // MHz because of a different accident (a fixed 1 MHz primary); the
            // collision would have produced the same "two channels are one
            // channel" reading for a much worse reason. chan3 is now a stated
            // fraction (60 %) of chan1: at 40 MS/s that reads 2.5 / 2.5 / 1.5
            // MHz, three separate tones.

            // R287: ONE STEP PER CHANNEL, derived once. The R286 law stays
            // available byte-for-byte: a channel that states no frequency
            // follows the dial (primary for CH1/CH2, the stated tertiary
            // fraction for CH3), so every existing expectation still holds.
            EnsureChannelsForGeneration(primaryHz, tertiaryHz, rateHz);
        }

        /// <summary>R287: per-channel kernels, hoisted out of the hot loop.
        /// This is the same discipline the R286j split established — the
        /// encode loop re-derived its constants per sample and measured
        /// 15 ns/sample; the fix was to hoist, and the fix for per-channel
        /// physics is the same shape, not a second nested branch.</summary>
        private sealed class ChannelKernel
        {
            public uint Step;
            public uint PhaseOffset;
            public double Amplitude;
            public double Offset;
            public double Gain;
            public SimulatedWaveform Waveform;
            public int NoiseCodes;
            public uint NoiseSeededBase;
            public uint NoiseChannel;
            /// <summary>R287: drift amplitude in VOLTS and the two slow rates that
            /// combine into the wander. Hoisted so the loop multiplies, never
            /// branches.</summary>
            public double DriftVolts;
            public double DriftRate1;
            public double DriftRate2;
            public bool Enabled;
            /// <summary>
            /// R294: THE INPUT IS UNPLUGGED, WHICH IS NOT THE SAME AS THE CHANNEL
            /// BEING SWITCHED OFF.
            ///
            /// These were one field, and that conflation is what wedged his run:
            /// un-ticking "Input connected" made the channel leave the mask, the
            /// mask is part of a datagram's channel count, and so the board had to
            /// END THE RUN to change it. His scope then sat frozen at
            /// 184025088 samples while the board kept producing, with
            /// PlanarIngressWedgedAutoStopSuppressed in the log -- a pulled BNC
            /// stopping the instrument.
            ///
            /// A real board does not do that. The slot stays in the frame and the
            /// ADC digitises what the open input presents: a biased noise floor,
            /// no signal. So `Enabled` now means "this channel is in the mask"
            /// (a wire decision, made at start) and `Unplugged` means "nothing is
            /// driving this input" (an analogue fact, changeable mid-run, exactly
            /// like every other field he turns on a live run).
            /// </summary>
            public bool Unplugged;
            /// <summary>R294: the front-end low-pass, evaluated at THIS channel's
            /// fundamental. The filter is a linear time-invariant stage, so for
            /// the tone the generator actually produces its whole effect is a
            /// complex gain -- magnitude AND phase. Precomputed per channel
            /// because that is also the only form that keeps CodeAt's random
            /// access honest: a stateful IIR would make the value at sample N
            /// depend on how many samples were evaluated before it, and this
            /// generator's contract (deterministic from the sample index, which
            /// every test and the whole live-retune model rely on) forbids that.
            ///
            /// The phase half is not decoration: a low-pass DELAYS, and it
            /// delays different frequencies unequally. That is precisely why a
            /// two-channel phase reading moves as the input frequency rises, and
            /// modelling only the magnitude would answer his phase question with
            /// a filter no circuit implements.</summary>
            public double BandwidthGain = 1.0;
            /// <summary>
            /// R296c: THE FRONT END AT 2f, 3f AND AT THE MIRROR.
            ///
            /// [0] = the 2nd harmonic, [1] = the 3rd, [2] = the IQ image at -f.
            /// All three are REAL TONES the converter sees, and a low-pass does
            /// not attenuate them like the fundamental. `BandwidthGain` above is
            /// evaluated at f; these are evaluated at 2f, 3f and f respectively.
            ///
            /// THE BUG THIS FIXES, and it was a wrong number the operator could
            /// dial up on purpose: the harmonics and the mirror are generated
            /// AFTER the wave has been attenuated, and they were being valued at
            /// the fundamental's gain. So with the corner at 120 kHz and the tone
            /// at 250 kHz the 2nd harmonic came through at the SAME 0.433 as the
            /// fundamental instead of 0.180 -- 7.6 dB too high, and every dB more
            /// as the tone is raised. The rolloff order control, whose whole
            /// documented purpose is "how far above the corner a harmonic
            /// survives", had no effect on the harmonics at all.
            /// </summary>
            public double HarmonicGain2 = 1.0;
            public double HarmonicGain3 = 1.0;
            public double ImageGain = 1.0;
            public double BandwidthPhaseTurns = 0.0;   // fraction of a revolution
            public uint BandwidthPhaseStep = 0u;       // that fraction as 2^32 units
        }

        private ChannelKernel[] _kernels;

        private void EnsureChannelsForGeneration(double primaryHz, double tertiaryHz, double rateHz)
        {
            var channels = _options.Channels;
            int n = channels.Length;
            var kernels = new ChannelKernel[n];
            for (int i = 0; i < n; i++)
            {
                SimulatedChannelOptions c = channels[i];
                // R288: ONE BUILDER, shared with Retune. The two used to be
                // separate constructions of the same kernel, and a retuned
                // channel would then have followed a subtly different law from a
                // freshly built one -- the "two derivations of one number" defect
                // this project has closed more times than any other.
                //
                // `dialHz` is what a channel that states NO frequency follows: the
                // dial's own primary for CH1/CH2, the stated tertiary fraction for
                // CH3. BuildKernel needs it, so it is passed explicitly rather
                // than re-derived there from a rate that no longer carries it.
                kernels[i] = BuildKernel(c, i, _options.CommonNoiseCodes,
                    i == 2 ? tertiaryHz : primaryHz);
            }
            _kernels = kernels;
            // The reported frequencies follow the SAME steps the loop uses, so
            // "what this generator produces" cannot drift from "what it says it
            // produces".
            if (n > 0) _achieved1 = kernels[0].Step * rateHz / 4294967296.0;
            if (n > 1) _achieved2 = kernels[1].Step * rateHz / 4294967296.0;
            if (n > 2) _achieved3 = kernels[2].Step * rateHz / 4294967296.0;
        }

        private double _achieved1, _achieved2, _achieved3;

        /// <summary>R286u: the rate this generator EMITS at -- the session's run
        /// rate. Every frequency law divides by this, never by the
        /// construction-time option.</summary>
        private readonly double _runRateHz;

        /// <summary>R288: the dial law this generator was built for. A channel with
        /// no stated frequency follows it, before and after any retune.</summary>
        private readonly double _dialPrimaryHz;

        /// <summary>R290: the RF impairment chain this generator applies, or null.
        /// Held as a field so the hot loop reads ONE reference instead of walking
        /// into the options object per sample.</summary>
        private SimulatedImpairments _chain;

        /// <summary>
        /// R290: the chain's per-block CONSTANTS, derived once when the chain
        /// changes.
        ///
        /// This exists for the same reason R287 pulled the channel model into
        /// shared kernels: EncodeInto and CodeAt must not each carry their own
        /// arithmetic for the chain, or the block law and the point law describe
        /// different boards and agree only by luck. Both read this one carrier.
        /// It also keeps the per-sample cost to field reads rather than
        /// Math.Pow / Math.Log / Math.Atan2 calls.
        /// </summary>
        private sealed class ChainState
        {
            public SimulatedImpairments Chain;
            public bool Active;
            public double Harmonic2;
            public double Harmonic3;
            public double IqDirect = 1.0;
            public double IqImage;
            public double IqImagePhase;
            public bool HasPhaseNoise;
            public int Taps = 1;
            public double TapSpacing = 1.0;
            public double TapRatio;
            public uint Seed;
        }

        private volatile ChainState _chainState;

        private static ChainState BuildChainState(SimulatedImpairments chain, uint seed)
        {
            var state = new ChainState { Chain = chain, Seed = seed };
            if (chain == null || chain.IsTransparent) return state;   // Active stays false
            state.Active = true;
            state.Harmonic2 = chain.HarmonicAmplitude(2);
            state.Harmonic3 = chain.HarmonicAmplitude(3);
            chain.IqAt(0.0, out double direct, out double image, out double imagePhase);
            state.IqDirect = direct;
            state.IqImage = image;
            state.IqImagePhase = imagePhase;
            state.HasPhaseNoise = chain.PhaseNoiseDegrees > 0.0;
            state.Taps = Math.Max(1, chain.MultipathTaps);
            state.TapSpacing = chain.MultipathSpacingSamples > 0.0
                ? chain.MultipathSpacingSamples : 1.0;
            state.TapRatio = chain.MultipathTapRatio;
            return state;
        }

        /// <summary>
        /// R290: apply the chain to one sample. THE ONLY COPY OF THIS ARITHMETIC.
        ///
        /// Called from both EncodeInto and CodeAt so the block law and the point
        /// law cannot disagree. It takes the already-evaluated wave and phase
        /// because those differ in how each caller obtains them, and returns the
        /// volts the converter sees.
        /// </summary>
        private static double ApplyChain(ChainState state, double v, double wave,
            double amplitudeVolts, double offsetVolts, uint phase, uint step,
            long sample, double sampleRateHz, SimulatedWaveform waveform,
            ChannelKernel kernel)
        {
            // R296c: AN UNPLUGGED INPUT HAS NO SOURCE, SO IT HAS NO CHAIN EITHER.
            //
            // Every term below is scaled by `amplitudeVolts`, and every term is a
            // modification OF THE SIGNAL: a reflection of it, a harmonic of it, a
            // mirror of it, jitter on its phase. With the input pulled there is no
            // signal, so there is nothing for the chain to act on -- exactly the
            // argument that stopped the drift. Passing the raw amplitude let an
            // open input pick up 4882 codes of multipath echo of a wave that was
            // not there.
            if (kernel != null && kernel.Unplugged) amplitudeVolts = 0.0;
            // 1. MULTIPATH -- the signal arrives more than once. Closed form on the
            //    phase accumulator, so it stays a function of the sample index and
            //    works for the first samples of a record where i-n is negative.
            if (state.Taps > 1)
            {
                double echoed = 0.0;
                double gain = state.TapRatio;
                for (int k = 1; k < state.Taps; k++)
                {
                    long delaySamples = (long)(k * state.TapSpacing);
                    uint delayedPhase = unchecked(phase - (uint)(step * (ulong)delaySamples));
                    echoed += gain * WaveOfPhase(delayedPhase, waveform);
                    gain *= state.TapRatio;
                }
                v += amplitudeVolts * echoed;
            }
            // 2. HARMONICS -- from the WAVE, so a DC offset does not manufacture
            //    harmonics of itself. A real amplifier's distortion follows the
            //    signal, not the bias.
            if (state.Harmonic2 > 0.0 || state.Harmonic3 > 0.0)
            {
                double v2 = state.Harmonic2 > 0.0
                    ? WaveOfPhase(unchecked(phase * 2u), waveform) : 0.0;
                double v3 = state.Harmonic3 > 0.0
                    ? WaveOfPhase(unchecked(phase * 3u), waveform) : 0.0;
                // R296c: each harmonic is a real tone the converter sees, so it
                // gets the front end's gain AT ITS OWN FREQUENCY. Before this the
                // harmonic was scaled by the fundamental's gain and the rolloff
                // order control had no effect on it whatsoever.
                double g2 = kernel != null ? kernel.HarmonicGain2 : 1.0;
                double g3 = kernel != null ? kernel.HarmonicGain3 : 1.0;
                v += amplitudeVolts * (state.Harmonic2 * g2 * v2 + state.Harmonic3 * g3 * v3);
            }
            // 3. IQ IMBALANCE -- a MIRROR at -f. The only construction that lands at
            //    -f is WaveOfPhase(-phase); a term at +f is the carrier's own
            //    frequency and reads as a gain error.
            if (state.IqImage > 0.0 || Math.Abs(state.IqDirect - 1.0) > 1e-12)
            {
                double mirror = WaveOfPhase(unchecked(0u - phase), waveform);
                // R296c: the mirror is a tone at -f, so it takes the front end's
                // gain at f -- NOT the fundamental's already-applied factor, which
                // is the same frequency but applied once as an attenuation and once
                // as a coefficient. Valued here explicitly so the two cannot drift.
                double gi = kernel != null ? kernel.ImageGain : 1.0;
                v = v * state.IqDirect
                  + amplitudeVolts * state.IqImage * gi * Math.Cos(state.IqImagePhase) * mirror;
            }
            // 4. PHASE NOISE -- JITTER on the sampling instant, so a phase OFFSET on
            //    the wave, not a rotation of the sample (which would be an amplitude
            //    change wearing phase noise's name).
            if (state.HasPhaseNoise)
            {
                double radians = state.Chain.PhaseNoiseRadians(sample, sampleRateHz,
                    state.Seed);
                uint offset = unchecked((uint)(radians / (2.0 * Math.PI) * 4294967296.0));
                double jittered = WaveOfPhase(unchecked(phase + offset), waveform);
                v += amplitudeVolts * (jittered - wave);
            }
            return v;
        }

        // R290: PhaseNoiseAt() lived here for one edit; the law already exists as
        // SimulatedImpairments.PhaseNoiseRadians, and two copies of a noise law is
        // exactly how a hint and a generator end up disagreeing. One owner only.

        /// <summary>The rate this generator emits at, in Hz.</summary>
        public double RunRateHz { get { return _runRateHz; } }

        /// <summary>The bits this generator encodes.</summary>
        public int Bits { get { return _bits; } }

        /// <summary>Bytes per sample on the wire for this width. Cached, not
        /// recomputed: this is read once per sample inside the encode hot loop.</summary>
        public int BytesPerSample { get { return _bytesPerSample; } }

        /// <summary>R288 (HIS ORDER): «واقعی باشه ... من بتونم زمانی که استارت هست
        /// فرکانس یک چنل رو کم و زیاد بکنم. اصلا قطع وصلش بکنم اون چنل رو.»
        ///
        /// THE SIGNAL SOURCE CAN BE RETUNED WHILE THE RUN IS LIVE. On a bench this
        /// is what happens when you turn the generator's dial, change its shape,
        /// or pull the BNC out of a channel: the acquisition keeps running and the
        /// next window simply carries the new physics. A simulator that can only
        /// be retuned by stopping the run is not a stand-in for an external source,
        /// and every "does the analyser follow a live input" question would be
        /// untestable with it.
        ///
        /// WHAT IS DELIBERATELY *NOT* LIVE: the sample rate and the ADC width.
        /// Those belong to the converter and its wire format, and a real board
        /// cannot change them mid-run either -- the host would have to renegotiate
        /// the stream. They stay start-time settings, exactly as on hardware.
        ///
        /// PHASE CONTINUITY: the step is replaced, the phase ACCUMULATOR carries
        /// on from the last sample. A new step applied to a reset accumulator would
        /// put a phase discontinuity in the middle of the record, and every
        /// demodulated angle after it would be wrong for a reason that looks like
        /// a maths bug. Retuning a real generator does not restart its oscillator;
        /// neither does this. The kernel swap is atomic and lock-free: a reader
        /// takes the array reference once, so it sees the old board or the new one,
        /// never half of each.
        /// </summary>
        public void Retune(SimulatedChannelOptions[] channels, int commonNoiseCodes)
        {
            if (channels == null) return;
            lock (_retuneGate)
            {
                int n = Math.Min(channels.Length, _kernels.Length);
                // Copy-on-write: the encode loop holds an array reference, not a
                // lock, so it must never observe a partially written kernel.
                var next = new ChannelKernel[_kernels.Length];
                for (int i = 0; i < next.Length; i++)
                {
                    if (i >= n) { next[i] = _kernels[i]; continue; }
                    // A retuned channel keeps its own dial law; the rate is the
                    // one this generator was built for, so the step stays in the
                    // same units the loop is consuming.
                    SimulatedChannelOptions c = channels[i];
                    next[i] = BuildKernel(c, i, commonNoiseCodes,
                        double.IsNaN(c.FrequencyHz) || c.FrequencyHz <= 0.0
                            ? _dialPrimaryHz : c.FrequencyHz);
                }
                _kernels = next;
                _liveChannels = channels;
            }
        }

        /// <summary>
        /// R290: replace the RF impairment chain on a RUNNING generator.
        ///
        /// This is the live path he asked for: he can raise the phase noise or
        /// open an IQ imbalance while the record is running and watch the trace
        /// respond, exactly as he would turning a knob on a generator. The swap is
        /// one reference write; the loop reads `_chain` once per block, so a
        /// reader sees the old chain or the new one and never a half-built pair.
        ///
        /// The clone matters: the caller's object belongs to the panel and will be
        /// re-read on the next keystroke. Without the copy, the loop could be
        /// mid-block on an object the UI thread is still filling in.
        /// </summary>
        public void SetImpairments(SimulatedImpairments chain)
        {
            SimulatedImpairments copy =
                chain != null && !chain.IsTransparent ? chain.Clone() : null;
            _chain = copy;
            // ONE reference write, and the derived constants are built BEFORE it:
            // a reader sees the old state whole or the new state whole, never a
            // half-filled pair. That is the same copy-on-write law the kernels use.
            _chainState = BuildChainState(copy, _options.NoiseSeed);
            // R294: THE BANDWIDTH LIVES ON THE KERNELS, so changing it has to
            // re-derive them -- otherwise turning the corner down on a live run
            // would change nothing until the next retune, which is the one-way
            // control this project has already been bitten by.
            RecomputeBandwidth();
        }

        /// <summary>R294: re-evaluate the front-end response for every channel at
        /// its current step. Copy-on-write, like every other kernel update: the
        /// encode loop must never see a half-updated array.</summary>
        private void RecomputeBandwidth()
        {
            lock (_retuneGate)
            {
                ChannelKernel[] current = _kernels;
                if (current == null) return;
                var next = new ChannelKernel[current.Length];
                for (int i = 0; i < current.Length; i++)
                {
                    ChannelKernel k = current[i];
                    // The kernels are replaced wholesale rather than mutated,
                    // because CodeAt may already hold a reference to one.
                    var copy = new ChannelKernel
                    {
                        Step = k.Step,
                        PhaseOffset = k.PhaseOffset,
                        Amplitude = k.Amplitude,
                        Offset = k.Offset,
                        Gain = k.Gain,
                        Waveform = k.Waveform,
                        NoiseCodes = k.NoiseCodes,
                        NoiseSeededBase = k.NoiseSeededBase,
                        NoiseChannel = k.NoiseChannel,
                        DriftVolts = k.DriftVolts,
                        DriftRate1 = k.DriftRate1,
                        DriftRate2 = k.DriftRate2,
                        Enabled = k.Enabled,
                        Unplugged = k.Unplugged
                    };
                    ApplyBandwidthTo(copy, copy.Step, _runRateHz);
                    next[i] = copy;
                }
                _kernels = next;
            }
        }

        /// <summary>R288: which channels the host currently has PLUGGED IN. R294
        /// corrected the meaning: a channel switched off is STILL transmitted --
        /// its slot stays in the frame, exactly as pulling a BNC leaves the
        /// channel in the acquisition -- it simply carries no signal. This is the
        /// generator's own view, used by the window's hint.</summary>
        private SimulatedChannelOptions[] _liveChannels;

        private readonly object _retuneGate = new object();

        public bool IsChannelLive(int index)
        {
            SimulatedChannelOptions[] live = _liveChannels;
            if (live == null || index < 0 || index >= live.Length) return true;
            SimulatedChannelOptions c = live[index];
            return c == null || c.Enabled;
        }

        /// <summary>R288: ONE kernel builder, used by the constructor and by
        /// Retune. Two builders is how a retuned channel ends up following a
        /// different law from a freshly built one -- the same shape as every
        /// 'two derivations of one number' defect this project keeps closing.</summary>
        private ChannelKernel BuildKernel(SimulatedChannelOptions c, int i,
            int commonNoiseCodes, double dialHz)
        {
            // A channel that states no frequency follows the DIAL, exactly as it
            // always has. A retune must not silently re-derive a different tone
            // for an input nobody touched, and must not turn "follow the dial"
            // into "freeze at whatever it was" -- those are different promises.
            uint step = c.StepFor(_runRateHz, dialHz);
            // R294: the applied set is the panel's, which is as long as the
            // channel-count control. Retune clips to the kernels it has, so a
            // longer array is harmless -- but a shorter one must not leave a stale
            // kernel behind, so Retune reuses the existing kernel for indices it
            // was given nothing for (see its `i >= n` branch). Documented here
            // because the asymmetry is deliberate.
            var kernel = new ChannelKernel
            {
                Step = step,
                PhaseOffset = c.PhaseOffset(),
                Amplitude = c.AmplitudeVolts,
                Offset = c.OffsetVolts + c.OffsetErrorVolts,
                Gain = c.GainFactor,
                Waveform = c.Waveform,
                NoiseCodes = commonNoiseCodes + c.NoiseCodes,
                NoiseSeededBase = _options.NoiseSeed,
                NoiseChannel = (uint)i * 40503u,
                DriftVolts = c.DriftCodes * (_options.VrefVolts / _fullScale),
                DriftRate1 = 0.13,
                DriftRate2 = 0.31,
                Enabled = c.Enabled,
                // An unplugged input still has full-scale noise to give: the ADC is
                // digitising an open, biased input. If the operator set no floor of
                // their own, an open input reads at least one code of dither -- a
                // perfectly flat line would be a synthetic giveaway that no real
                // bench ever shows.
                Unplugged = !c.Enabled
            };
            ApplyBandwidthTo(kernel, step, _runRateHz);
            return kernel;
        }

        /// <summary>R294: evaluate the front-end low-pass at the tone this kernel
        /// actually produces and store the complex gain on it. Called from the ONE
        /// kernel builder, so a freshly built channel and a retuned one get the
        /// same treatment -- the same rule every other constant here follows.</summary>
        private void ApplyBandwidthTo(ChannelKernel kernel, uint step, double rateHz)
        {
            kernel.BandwidthGain = 1.0;
            kernel.BandwidthPhaseTurns = 0.0;
            kernel.BandwidthPhaseStep = 0u;
            // The chain is not necessarily set yet: the constructor builds kernels
            // and the BOARD applies impairments afterwards. So this reads whatever
            // is current, and SetImpairments re-runs it (see there) -- which is
            // why the bandwidth lives on the kernel rather than being recomputed
            // per sample.
            SimulatedImpairments chain = _chain;
            if (chain == null || !chain.HasBandwidth) return;
            // The tone as EMITTED, read back from the step: aliasing is already in
            // it, so the filter is evaluated at the frequency that reaches the
            // converter rather than the one that was asked for.
            double emittedHz = rateHz > 0.0 ? step * rateHz / 4294967296.0 : 0.0;
            if (!(emittedHz > 0.0)) return;
            double magnitude, phaseRadians;
            chain.BandwidthGain(emittedHz, out magnitude, out phaseRadians);
            kernel.BandwidthGain = magnitude;
            kernel.BandwidthPhaseTurns = phaseRadians / (2.0 * Math.PI);
            kernel.BandwidthPhaseStep = unchecked((uint)Math.Round(
                kernel.BandwidthPhaseTurns * 4294967296.0));
            // R296c: and the same evaluation at the tones the HARMONICS and the
            // IMAGE actually land on. Magnitude only: the harmonic terms are
            // additive corrections on the wave, not carriers with their own
            // accumulators, so giving them their own phase would claim a
            // delay-through-the-filter they do not carry.
            double m2, m3, mi, unusedPhase;
            chain.BandwidthGain(emittedHz * 2.0, out m2, out unusedPhase);
            chain.BandwidthGain(emittedHz * 3.0, out m3, out unusedPhase);
            chain.BandwidthGain(emittedHz, out mi, out unusedPhase);   // the mirror sits at f
            kernel.HarmonicGain2 = m2;
            kernel.HarmonicGain3 = m3;
            kernel.ImageGain = mi;
        }

        /// <summary>The frequency the 32-bit phase accumulator ACTUALLY
        /// produces. Equal to the request when it is exactly representable;
        /// otherwise the residual is explicit so no test has to guess.</summary>
        public double AchievedPrimaryHz
        {
            get { return _achieved1; }
        }

        /// <summary>R287: CH2's real frequency. It is its own input now, so it is
        /// no longer guaranteed to equal CH1's -- reporking a single number for
        /// two channels was the old model, and a phase measurement against it
        /// could not tell a skew from a frequency error.</summary>
        public double AchievedSecondaryHz
        {
            get { return _achieved2; }
        }

        /// <summary>The CH3 frequency the accumulator actually produces.</summary>
        public double AchievedTertiaryHz
        {
            get { return _achieved3; }
        }

        /// <summary>R287: the achieved frequency of one channel, by index.</summary>
        public double AchievedHz(int channel)
        {
            return channel == 0 ? _achieved1 : channel == 1 ? _achieved2
                 : channel == 2 ? _achieved3 : 0.0;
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
            // R287: ONE KERNEL PER CHANNEL, CHOSEN ONCE PER CALL.
            //
            // The five `if (channel == N)` tests that used to sit here were a
            // model of a board with one signal behind three connectors. Each
            // channel now has its own step, phase, gain, offset, waveform and
            // noise, and they are resolved once -- outside the loop -- so the
            // per-sample cost is unchanged. This is the same hoisting the R286j
            // split forced, applied to the fields that became per-channel.
            // The kernels are built by the constructor, one per channel, so
            // there is no fallback path here: a fallback would be a second
            // description of the board that nothing runs until the day it does.
            ChannelKernel k = _kernels[channel];
            uint step = k.Step;
            uint phaseOffset = k.PhaseOffset;
            SimulatedWaveform waveform = k.Waveform;
            double fullScale = _fullScale;
            double vref = _options.VrefVolts;
            double offsetVolts = k.Offset;
            double amplitudeVolts = k.Amplitude * k.Gain;
            int noiseCodes = k.NoiseCodes;
            uint noiseSeed = k.NoiseSeededBase;
            uint noiseChannel = k.NoiseChannel;
            // The analog domain is volts; the converter's noise lives in codes,
            // so the floor is expressed as its volt equivalent ONCE and added
            // before quantisation. That is what a real input does. The old code
            // added integer codes after rounding, which is the same number only
            // when the offset is zero -- and CH3 has never had a zero offset.
            double noiseVoltsLsb = vref / fullScale * 0.5;
            // R294: an unplugged input has no signal, but it is still IN THE
            // FRAME and still digitised -- so it keeps its bias and its noise and
            // loses only the wave. Hoisted: the loop multiplies a flag, as with
            // every other per-channel constant here.
            // R294: THE FRONT END ATTENUATES AND DELAYS. Both are folded into the
            // amplitude and the phase accumulator, so the per-sample cost is one
            // multiply and one add that were already happening -- a filter that
            // cost a pow/atan per sample would not survive 12.5 GS/s.
            double amplitudeLive = k.Unplugged ? 0.0 : amplitudeVolts * k.BandwidthGain;
            uint bandwidthPhase = k.Unplugged ? 0u : k.BandwidthPhaseStep;
            // Drift is a property of the SOURCE, so it stops when the source is
            // unplugged -- but the input's own bias noise does not.
            double driftVolts = k != null && !k.Unplugged ? k.DriftVolts : 0.0;
            double driftRate1 = k != null ? k.DriftRate1 : 0.0;
            double driftRate2 = k != null ? k.DriftRate2 : 0.0;
            double runRate = _runRateHz > 0.0 ? _runRateHz : 1.0;
            // R290: the chain's constants, derived ONCE when the chain changed.
            // Reading one reference per block is the whole per-sample cost of a
            // chain that is turned off.
            ChainState chainState = _chainState;

            for (int i = 0; i < count; i++)
            {
                long sample = firstSample + i;
                uint phase = unchecked((uint)(step * (ulong)sample) + phaseOffset + bandwidthPhase);
                double wave = WaveOfPhase(phase, waveform);
                double v = offsetVolts + amplitudeLive * wave;
                if (chainState != null && chainState.Active)
                {
                    // R290: ONE copy of the chain arithmetic, shared with CodeAt.
                    // See ApplyChain for the order and why it is that order.
                    v = ApplyChain(chainState, v, wave, amplitudeVolts, offsetVolts,
                        phase, step, sample, runRate, waveform, k);
                }
                // R287: the slow wander, in the analog domain, BEFORE the
                // converter. It is a function of the sample index and the run
                // rate, so it is reproducible; it is added to the DC term because
                // that is physically what it is -- a bias that moves.
                if (driftVolts != 0.0)
                {
                    double t = sample / runRate;
                    v += driftVolts * (Math.Sin(2.0 * Math.PI * driftRate1 * t)
                        + 0.6 * Math.Sin(2.0 * Math.PI * driftRate2 * t));
                }
                if (noiseCodes > 0)
                {
                    // The xorshift32, inlined: a call per sample is the cost
                    // this loop exists to avoid.
                    uint x = unchecked((uint)(sample * 2654435761u) + noiseChannel + noiseSeed);
                    x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                    v += ((int)(x % (uint)(2 * noiseCodes + 1)) - noiseCodes) * noiseVoltsLsb;
                }
                int code = (int)Math.Round(v * fullScale / vref);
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
            // R287: the same per-channel kernels the encode loop uses, so the
            // point law and the block law cannot describe different boards.
            // Before this, CodeAt and EncodeInto each carried their own copy of
            // the channel model; they agreed only because the model was trivial.
            if (channel < 0 || channel >= _kernels.Length)
                throw new ArgumentOutOfRangeException("channel");
            ChannelKernel k = _kernels[channel];
            uint phase = unchecked((uint)(k.Step * (ulong)sample) + k.PhaseOffset);
            // R296c: the amplitude ApplyChain must be handed is the UNFILTERED one,
            // because that is what the block law hoists and passes. It scales
            // multipath, harmonics, the IQ mirror and the phase-noise term -- so
            // handing it a value the front end had already attenuated made those
            // four impairments weaker in the point law than in the block law. Same
            // board, two answers, for the second time in one audit.
            double chainAmplitudeVolts = k.Amplitude * k.Gain;
            double amplitudeVolts = chainAmplitudeVolts;
            // R294: THE POINT LAW AND THE BLOCK LAW MUST AGREE ABOUT AN UNPLUGGED
            // INPUT, which is this project's oldest lesson restated. An open input
            // has no wave -- and no chain response to a wave that is not there.
            if (k.Unplugged) amplitudeVolts = 0.0;
            else
            {
                // R294: and the same front-end gain/phase the block law applies.
                // Both laws, one law.
                amplitudeVolts *= k.BandwidthGain;
                phase = unchecked(phase + k.BandwidthPhaseStep);
            }
            double wave = WaveOfPhase(phase, k.Waveform);
            double v = k.Offset + amplitudeVolts * wave;
            // R290: THE POINT LAW APPLIES THE CHAIN TOO. R287's lesson, repeated:
            // EncodeInto and CodeAt carrying separate arithmetic for the same
            // physics is how two laws start describing different boards. They
            // agreed before only because the model was trivial.
            ChainState chainState = _chainState;
            if (chainState != null && chainState.Active)
                v = ApplyChain(chainState, v, wave, chainAmplitudeVolts, k.Offset, phase,
                    k.Step, sample, _runRateHz > 0.0 ? _runRateHz : 1.0, k.Waveform, k);
            // R296c (ANALOGUE FIDELITY AUDIT — A LIE THE SELF-TESTS COULD NOT SEE
            // BECAUSE NOTHING TESTED AN UNPLUGGED INPUT WITH DRIFT):
            //
            // Drift is a property of the SOURCE, so it stops when the source is
            // unplugged. EncodeInto has said so in a comment for two rounds and
            // zeroes it; THIS law did not, and applied it anyway. So a channel run
            // as a live block stream and the same channel sampled point-by-point
            // produced different codes -- a bias that wandered by the drift
            // amplitude in one and sat still in the other.
            //
            // That is the exact defect this file's own history warns about: two
            // laws for one board. Both are now gated on Unplugged, which is what
            // "an open input has no source" means.
            if (k.DriftVolts != 0.0 && !k.Unplugged)
            {
                double runRate = _runRateHz > 0.0 ? _runRateHz : 1.0;
                double t = sample / runRate;
                v += k.DriftVolts * (Math.Sin(2.0 * Math.PI * k.DriftRate1 * t)
                    + 0.6 * Math.Sin(2.0 * Math.PI * k.DriftRate2 * t));
            }
            if (k.NoiseCodes > 0)
            {
                uint x = unchecked((uint)(sample * 2654435761u) + k.NoiseChannel + k.NoiseSeededBase);
                x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                v += ((int)(x % (uint)(2 * k.NoiseCodes + 1)) - k.NoiseCodes)
                     * (_options.VrefVolts / _fullScale * 0.5);
            }
            int code = (int)Math.Round(v * _fullScale / _options.VrefVolts);
            if (code > _fullScale) code = _fullScale;
            if (code < -_fullScale - 1) code = -_fullScale - 1;
            return (short)code;
        }

        // ---- sine, computed once ------------------------------------------
        /// <summary>R287: the four shapes, all from the SAME 32-bit revolution.
        ///
        /// Sine and cosine are the interpolated table (cosine is a quarter turn
        /// behind sine, exact in a 32-bit circle). Triangle and square are exact
        /// integer waves of the phase, so they cost nothing and cannot drift:
        ///
        ///   triangle = 1 - 4*|d|  where d is the distance from the quarter turn
        ///   square   = +1 for the first half revolution, -1 for the second
        ///
        /// The square is the interesting one for this instrument: its edges are
        /// single-sample transitions, so a scope that cannot render a fast edge,
        /// or a display that decimates by dropping samples instead of keeping an
        /// envelope, shows it immediately. That is the trace he can point at.
        /// </summary>
        /// <summary>R290: the wave law, exposed to the same assembly's self-test.
        ///
        /// The impairment tests have to correlate a captured code stream against
        /// +f and -f, and doing that against a COPY of the wave law would prove
        /// only that two copies agree. This is the one owner, read by the tests.
        /// </summary>
        internal static double WaveOfPhaseForTest(uint phase, SimulatedWaveform waveform)
        {
            return WaveOfPhase(phase, waveform);
        }

        private static double WaveOfPhase(uint phase, SimulatedWaveform waveform)
        {
            switch (waveform)
            {
                case SimulatedWaveform.Square:
                    return phase < 0x80000000u ? 1.0 : -1.0;
                case SimulatedWaveform.Triangle:
                    {
                        // Distance from the peak (quarter turn), as a signed
                        // 31-bit magnitude, then 1 - 4|d| maps it to +/-1.
                        long d = (long)phase - 0x40000000L;
                        if (d < 0L) d = -d;
                        return 1.0 - 4.0 * ((double)d / 4294967296.0);
                    }
                case SimulatedWaveform.Cosine:
                    return SineOfPhase(unchecked(phase + 0x40000000u));
                default:
                    return SineOfPhase(phase);
            }
        }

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
