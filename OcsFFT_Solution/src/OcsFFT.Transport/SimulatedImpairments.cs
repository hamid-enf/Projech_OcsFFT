// ENF OcsFFT — Transport / SimulatedImpairments.cs
//
// R290 (HIS ORDER): «میخوام این قلب تولید سیگنالمون عملا واقعی باشه ... رقابت
// بکنه با نرم افزارهای تاپ، نرم افزارهای تاپ حوزه RF»
//
// THE CHAIN BETWEEN AN IDEAL WAVE AND A DIGITISED CODE. Today this simulator
// produces: tone, gain error, offset error, white noise, slow drift. That is a
// clean textbook source with three knobs. A real RF bench also has, and the top
// tools (GNU Radio's impairment model, MATLAB's RF-impairments chain, Keysight's
// N7624B) all model:
//
//   PHASE NOISE        the LO's skirt. It is what stops two tones at the same
//                      nominal frequency from being phase-coherent, and the one
//                      impairment that shows up as widening in the FFT and as
//                      jitter in a demodulated angle.
//   IQ IMBALANCE       amplitude and quadrature error in the downconverter. It
//                      puts an image at -f for a tone at +f: a real, measurable
//                      spectral line that SHOULD be there and is not in an
//                      ideal generator.
//   HARMONICS          a non-linear front end (a real amplifier, a real
//                      attenuator, a real ADC sample-and-hold). 2nd and 3rd
//                      order, stated in dBc.
//   MULTIPATH          a multi-tap delay profile. What makes a square wave come
//                      back with ringing and makes a phase measurement depend on
//                      WHERE in the band it is taken.
//   QUANTISATION       already here (the ADC width).
//
// WHAT IS DELIBERATELY LEFT OUT, and said out loud rather than half-built:
// Doppler (needs a second moving frame of reference and belongs to a link
// simulator, not a generator), fading statistics (Rayleigh/Rician need a
// scenario model, not a knob), and non-linear memory effects. Each is a
// scenario, and inventing a plausible-looking version would be exactly the
// "looks right, is not" failure this project keeps paying for.
//
// EVERY EFFECT HERE IS A PURE FUNCTION OF THE SAMPLE INDEX. No buffers, no
// filters with state that depends on how long the run has been going, so a
// retune and a restart produce the same law. That constraint is what keeps this
// compatible with the live-retune requirement.

using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>R290: the analog impairment chain, applied AFTER the ideal wave
    /// and BEFORE quantisation, because that is the order the physics happens
    /// in: the LO's noise and the amplifier's non-linearity act on the analog
    /// signal, and the converter sees the result.</summary>
    public sealed class SimulatedImpairments
    {
        // ---- PHASE NOISE ---------------------------------------------------

        /// <summary>RMS phase noise in DEGREES, at the stated correlation time.
        /// Zero means a perfect LO. One degree is an ordinary bench generator;
        /// ten degrees is a cheap one and visibly widens a 10 MHz line.</summary>
        public double PhaseNoiseDegrees = 0.0;

        /// <summary>The rate at which the phase-noise process wanders, in Hz. A
        /// real LO's noise is not white: it is low-frequency-heavy (1/f), which
        /// is why a short capture looks clean and a long one drifts. 2 kHz is a
        /// realistic close-in figure for a bench generator.</summary>
        public double PhaseNoiseRateHz = 2000.0;

        // ---- IQ IMBALANCE --------------------------------------------------

        /// <summary>Amplitude imbalance between the I and Q arms, in dB. 0 is
        /// perfect. 0.1 dB is a good front end; 1 dB is a broken one.</summary>
        public double IqGainImbalanceDb = 0.0;

        /// <summary>Quadrature error in degrees: the I/Q angle deviating from 90.
        /// This is what puts a mirror image at -f.</summary>
        public double IqQuadratureErrorDegrees = 0.0;

        // ---- NON-LINEARITY -------------------------------------------------

        /// <summary>Second-order distortion in dBc relative to the fundamental.
        /// Sets energy at 2f. Very small means "not stated" (no harmonic
        /// injected), because a dBc of 0 is not a physical 100 % harmonic.</summary>
        public double Harmonic2Dbc = -120.0;

        /// <summary>Third-order distortion in dBc. Sets energy at 3f.</summary>
        public double Harmonic3Dbc = -120.0;

        // ---- MULTIPATH -----------------------------------------------------

        /// <summary>Number of delay taps in the multipath profile. 1 means a clean
        /// channel (the direct path only). Each additional tap adds a delayed,
        /// attenuated copy -- which is what makes a square wave ring and a wideband
        /// signal lose its flatness.</summary>
        public int MultipathTaps = 1;

        /// <summary>Delay between taps, in SAMPLES. Fractional delays are not
        /// modelled (they need an interpolator with state); the tap delay is
        /// rounded, and that limit is stated rather than hidden.</summary>
        public double MultipathSpacingSamples = 8.0;

        /// <summary>Amplitude of each successive tap relative to the direct path,
        /// as a linear ratio. 0.3 is a typical single strong reflection.</summary>
        public double MultipathTapRatio = 0.3;

        // ---- FRONT-END BANDWIDTH (R294) -----------------------------------
        //
        // HIS AUDIT ORDER: «یه دیباگ ممیزی هم روی کیفیت این سیمولیشن بوردمون تو
        // آنالاگ انجام بده که پارامتراش واقعا تا جای ممکن ... یک شبیه‌ساز که
        // شبیه واقعیت عمل میکنه.»
        //
        // The chain had phase noise, IQ imbalance, harmonics and multipath -- and
        // NO BANDWIDTH AT ALL. Every input was infinitely wide, so a 40 MHz tone
        // at 200 MS/s arrived at the converter exactly as it left the generator.
        // No real instrument behaves that way: the analog front end is a
        // low-pass, and its corner is what decides which of his tones come back
        // attenuated and phase-shifted.
        //
        // This is also very likely what he saw: «۳۰ مگاهرتز ۴۰ مگاهرتز دیگه
        // اینجا کیفیت به هم میخوره.» With no rolloff, a high tone has no reason
        // to look different from a low one at the same samples-per-period -- and
        // a simulator whose high-frequency behaviour is identical to its
        // low-frequency behaviour cannot be trusted for a bandwidth question.
        //
        // 0 means "no bandwidth limit" -- the old behaviour -- so every existing
        // test and his default panel are unchanged until he asks for one.
        /// <summary>-3 dB corner of the front-end low-pass, in Hz. 0 = unlimited
        /// (the pre-R294 behaviour). A real 8-bit scope front end feeding a
        /// 12.5 GS/s converter sits in the hundreds of MHz; a 100 MHz probe tip
        /// is a common bench limit and the default the panel offers.</summary>
        public double BandwidthHz = 0.0;

        /// <summary>Order of the front-end rolloff. A single pole is 6 dB/oct and
        /// is what a passive probe does; 2-4 are what an active front end's
        /// filter looks like. Not a decoration: the ORDER is what decides how far
        /// above the corner a harmonic survives, so a 1-pole model with a 100 MHz
        /// corner attenuates 400 MHz by only 12 dB while a 4-pole attenuates it
        /// by 48 dB. Choosing one silently would make every "how much harmonic
        /// got through" answer depend on a number he never saw.</summary>
        public int BandwidthOrder = 1;

        /// <summary>
        /// THE FRONT-END RESPONSE: magnitude and phase at a frequency, as a
        /// complex gain for a cascade of <see cref="BandwidthOrder"/> identical
        /// single poles at <see cref="BandwidthHz"/>.
        ///
        /// Why phase and not just magnitude: a low-pass does NOT merely attenuate
        /// a tone, it DELAYS it, and the delay differs by frequency. That is the
        /// whole reason a two-channel phase measurement changes as the input goes
        /// up in frequency, and it is the piece his negative-phase investigation
        /// would have run into next. Reporting magnitude alone would model a
        /// filter that no circuit implements.
        /// </summary>
        public void BandwidthGain(double frequencyHz, out double magnitude, out double phaseRadians)
        {
            magnitude = 1.0;
            phaseRadians = 0.0;
            if (!(BandwidthHz > 0.0) || !(frequencyHz > 0.0)) return;
            // H(w) = 1 / (1 + j*w/wc) per pole; the cascade is that to the Nth.
            double ratio = frequencyHz / BandwidthHz;
            double magPerPole = 1.0 / Math.Sqrt(1.0 + ratio * ratio);
            double phasePerPole = -Math.Atan(ratio);
            int order = BandwidthOrder < 1 ? 1 : BandwidthOrder;
            magnitude = Math.Pow(magPerPole, order);
            phaseRadians = phasePerPole * order;
        }

        /// <summary>Does the bandwidth stage do anything? Separate from
        /// <see cref="IsTransparent"/> so the hot loop can ask the cheap question
        /// without a pow/atan on every sample.</summary>
        public bool HasBandwidth { get { return BandwidthHz > 0.0; } }

        public SimulatedImpairments Clone()
        {
            return new SimulatedImpairments
            {
                PhaseNoiseDegrees = PhaseNoiseDegrees,
                PhaseNoiseRateHz = PhaseNoiseRateHz,
                IqGainImbalanceDb = IqGainImbalanceDb,
                IqQuadratureErrorDegrees = IqQuadratureErrorDegrees,
                Harmonic2Dbc = Harmonic2Dbc,
                Harmonic3Dbc = Harmonic3Dbc,
                MultipathTaps = MultipathTaps,
                MultipathSpacingSamples = MultipathSpacingSamples,
                MultipathTapRatio = MultipathTapRatio,
                // R294: A CLONE THAT FORGETS A FIELD IS A SETTING THAT DOES NOT
                // WORK. These were added to the class and not to this method for
                // as long as it took to notice -- which is the exact shape of
                // defect this project keeps paying for. New fields belong here in
                // the same edit that declares them.
                BandwidthHz = BandwidthHz,
                BandwidthOrder = BandwidthOrder
            };
        }

        /// <summary>Does this chain do ANYTHING? The hot loop asks this once per
        /// encode call so a clean configuration costs a single branch -- the same
        /// discipline that took the analog path from 15 ns/sample to under 5.</summary>
        public bool IsTransparent
        {
            get
            {
                return !(PhaseNoiseDegrees > 0.0)
                    && !(IqGainImbalanceDb != 0.0)
                    && !(IqQuadratureErrorDegrees != 0.0)
                    && Harmonic2Dbc <= -100.0 && Harmonic3Dbc <= -100.0
                    && MultipathTaps <= 1
                    && !(BandwidthHz > 0.0);
            }
        }

        /// <summary>
        /// THE PHASE-NOISE LAW: a slow, seeded, band-limited wander of the LO's
        /// phase. Two incommensurate sinusoids at PhaseNoiseRateHz and 1.7x it,
        /// which is the same construction the drift uses -- chosen because it is
        /// deterministic, costs two sin() calls, and has the LOW-FREQUENCY-heavy
        /// character of real LO noise that a white process cannot reproduce.
        ///
        /// Returns a phase in RADIANS, to be ADDED to the carrier's phase.
        /// </summary>
        public double PhaseNoiseRadians(long sample, double sampleRateHz, uint seed)
        {
            if (!(PhaseNoiseDegrees > 0.0) || !(sampleRateHz > 0.0)) return 0.0;
            double t = sample / sampleRateHz;
            double f = PhaseNoiseRateHz > 0.0 ? PhaseNoiseRateHz : 1.0;
            // Two rates that never share a period on any realistic record.
            double wander = Math.Sin(2.0 * Math.PI * f * t)
                          + 0.5 * Math.Sin(2.0 * Math.PI * f * 1.7 * t + 0.7);
            // Normalise so the STATED degrees is the RMS, not the peak: a bench
            // spec is quoted in dBc/Hz or in RMS degrees, never in peak.
            //
            // THE ARITHMETIC, WRITTEN OUT BECAUSE I GOT IT WRONG:
            //   wander = sin(x) + 0.5*sin(1.7x + 0.7)
            //   mean(wander^2) = 1/2 + 0.25/2 = 0.625      (the two tones are
            //                    incommensurate, so the cross term averages to 0)
            //   RMS(wander)    = sqrt(0.625) = 0.7906
            // so dividing by sqrt(0.625) makes the result 1.0 RMS.
            //
            // My first version divided by sqrt(1.25) -- that is the PEAK
            // amplitude (1 + 0.5 scaled), so it normalised the worst case, not
            // the RMS, and every quoted noise figure came out 1/sqrt(2) too low:
            // stating 2 degrees produced 1.414. The bench test caught it.
            double normalise = 1.0 / Math.Sqrt(0.625);
            return wander * normalise * PhaseNoiseDegrees * Math.PI / 180.0;
        }

        /// <summary>Linear amplitude factor for the I arm, from the dB imbalance.
        /// The pair sums to unity so the imbalance REDISTRIBUTES gain rather than
        /// making the whole trace louder -- a mistake that would show as a level
        /// change and be diagnosed as a gain error.</summary>
        public double IQuadratureFactor
        {
            get
            {
                double r = Math.Pow(10.0, IqGainImbalanceDb / 20.0);
                return 2.0 * r / (1.0 + r);
            }
        }

        public double QQuadratureFactor
        {
            get
            {
                double r = Math.Pow(10.0, IqGainImbalanceDb / 20.0);
                return 2.0 / (1.0 + r);
            }
        }

        /// <summary>Quadrature error in radians.</summary>
        public double QuadratureErrorRadians
        {
            get { return IqQuadratureErrorDegrees * Math.PI / 180.0; }
        }

        /// <summary>
        /// IQ IMBALANCE AS IT ACTUALLY MANIFESTS: the ideal analytic signal is
        /// A·exp(j·phase); a real downconverter sees A·(I·cos - Q·sin) with I and
        /// Q wrongly scaled and wrongly phased. The result is a small image tone at
        /// -f whose amplitude is the imbalance. This returns the CORRECTION to
        /// apply to the waveform amplitude, in the form the hot loop can use:
        /// a multiplicative factor plus an additive image term.
        /// </summary>
        public void IqAt(double phaseRadians, out double directScale, out double imageScale,
            out double imagePhaseOffset)
        {
            double gI = IQuadratureFactor;
            double gQ = QQuadratureFactor;
            double e = QuadratureErrorRadians;
            // A perfectly balanced pair gives direct = 1, image = 0.
            directScale = 0.5 * (gI + gQ * Math.Cos(e));
            imageScale = 0.5 * Math.Sqrt(gI * gI + gQ * gQ - 2.0 * gI * gQ * Math.Cos(e));
            imagePhaseOffset = Math.Atan2(gQ * Math.Sin(e), gI - gQ * Math.Cos(e));
        }

        /// <summary>Linear amplitude of the n-th harmonic from its dBc figure. A
        /// figure below -100 dBc is treated as "not stated" and yields exactly
        /// zero -- so a clean generator is EXACTLY clean, not clean to 20 digits.</summary>
        public double HarmonicAmplitude(int order)
        {
            double dbc = order == 2 ? Harmonic2Dbc : order == 3 ? Harmonic3Dbc : -999.0;
            if (dbc <= -100.0) return 0.0;
            return Math.Pow(10.0, dbc / 20.0);
        }
    }
}
