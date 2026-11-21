// =====================================================================
// ENF OcsFFT — Core / Devices / AdcSampleTimeTable.cs
// ---------------------------------------------------------------------------
// R278 (his sample-time order, queued at R277: the firmware hardcodes
// ADC_SAMPLETIME_8CYCLES_5; his suspicion — a high-impedance DAC output
// into a short sampling window — is exactly the classic settling error,
// and his bench's 1.1-1.2 mV broadband noise makes the experiment worth
// one knob): the SILICON laws of the H7's sampling-time ladder, as one
// pure table so the app UI, the run refusal and the mirror all read the
// SAME numbers. Every constant below is published, sourced, and named:
//
//   * THE LADDER (AN2834 Table 2, the STM32H7 column — the same eight
//     values the H7's SMPR field encodes): 1.5, 2.5, 8.5, 16.5, 32.5,
//     64.5, 387.5, 810.5 ADC-clock cycles. The wire carries tenths of a
//     cycle as a u16 (15, 25, 85, ... 8105) so no shared index table can
//     ever drift from the value it names.
//   * THE KERNEL: the board's ADC clock is the 36 MHz async source
//     (firmware/enf/enf_stm32_port.c, ADC_CLOCK_ASYNC_DIV1 of the
//     helper's PLL2 tree — the number that lifted the 16-bit ceiling to
//     2.117 MS/s).
//   * THE CONVERSION LAW (AN5354: t_conv = t_sample + N/2 + 0.5): the
//     SAR pass costs resolution/2 + 0.5 cycles — 4.5 at 8-bit, 8.5 at
//     16-bit. A paced rate faster than kernel/(smp + conv) would ask for
//     a conversion while the previous one still runs: the honest ceiling
//     is MaxRateHz, and the app refuses above it BY NAME.
//   * THE APERTURE (physics, no datasheet needed): sampling averages the
//     input over the aperture T_s = smp/kernel — a sinc filter with its
//     first null at 1/T_s and -3 dB at ~0.4425/T_s. At 8.5 cycles the
//     null sits at 4.24 MHz (above Nyquist at any legal rate); at 810.5
//     cycles it sits at 44.4 kHz — a REAL bandwidth limit the readout
//     must announce, never hide.
//   * THE SETTLING LAW (AN2834 §3.2.7: t_S >= (R_AIN + R_ADC) · C_ADC ·
//     ln(2^(N+1)) for ±½ LSB): with the H7 datasheet's C_ADC = 4 pF and
//     the measured switch resistance R_ADC ≈ 2 kΩ (dm1cr's H7 transfer
//     function fit; the H723 datasheet's own table carries C = 4 pF).
//     HIS case is the no-reservoir one — the DAC wired straight to the
//     pin, no external charge cap — so the single-RC law is the honest
//     worst case: at 8.5 cycles/16-bit the pin settles fully from
//     ~3.0 kΩ; at 810.5 cycles, from ~476 kΩ. The numbers are labelled
//     typical, never guaranteed — the readout says so.
//
// The table is PURE: no state, no UI, no protocol — values in, values
// out. The board's own rate window (3,663 Hz .. 2.0 MS/s, the ARR floor
// and the sender ceiling) is the CALLER's law; this table only answers
// what the SILICON does at each rung.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Devices
{
    /// <summary>The H7 ADC sampling-time ladder and its silicon laws
    /// (R278). All values in tenths of an ADC-clock cycle on the wire
    /// and in this table.</summary>
    public static class AdcSampleTimeTable
    {
        /// <summary>The board's ADC kernel clock (36 MHz async — the
        /// firmware's own tree, see enf_stm32_port.c).</summary>
        public const double AdcKernelHz = 36.0e6;

        /// <summary>R700: the revision whose silicon HALVES the ADC
        /// kernel clock internally (STM32H7 above Rev Y). The .ioc's
        /// PLL2P stays 36 MHz, but the converter sees 18 MHz — which is
        /// why 16-bit at 2 MS/s used to drop every second trigger and
        /// read every DAC tone at double its frequency. Learned from the
        /// board's own START diagnostic; until then assume the slower
        /// revision. An optimistic 36 MHz guess made the first START at
        /// 2 MS/s fail; the second attempt worked only after learning
        /// the revision from that failure. Safe-first is the only honest
        /// default when the firmware does not advertise the revision.</summary>
        public const uint RevisionIdY = 0x1003u;

        private static double _effectiveKernelHz = AdcKernelHz / 2.0;
        private static uint _siliconRevision;

        /// <summary>The kernel clock the CONVERTER actually sees. Equal
        /// to the conservative 18 MHz until the board names a revision.
        /// Rev Y or earlier then raises it to the nominal 36 MHz. Every rate law
        /// below reads THIS, never the constant — the same class of bug
        /// that produced the 2x frequency readout on his bench (a law
        /// built on a clock tree the silicon does not honour).</summary>
        public static double EffectiveKernelHz { get { return _effectiveKernelHz; } }

        /// <summary>The MCU revision the board reported, 0 = not known.</summary>
        public static uint SiliconRevisionId { get { return _siliconRevision; } }

        /// <summary>Does this revision halve the ADC kernel clock?</summary>
        public static bool RevisionHalvesKernel(uint revisionId)
        {
            return revisionId != 0 && revisionId > RevisionIdY;
        }

        /// <summary>Learn the board's silicon revision (from the START
        /// diagnostic's own field) and re-derive the effective kernel.
        /// Returns true when this call CHANGED the assumed clock, so the
        /// caller can tell the user that its ceiling just moved.</summary>
        public static bool SetSiliconRevision(uint revisionId)
        {
            double before = _effectiveKernelHz;
            _siliconRevision = revisionId;
            _effectiveKernelHz = revisionId == 0 || RevisionHalvesKernel(revisionId)
                ? AdcKernelHz / 2.0
                : AdcKernelHz;
            return before != _effectiveKernelHz;
        }

        /// <summary>Forget the learned revision (tests, and a fresh
        /// board session against a possibly different device).</summary>
        public static void ResetSiliconRevision()
        {
            _siliconRevision = 0;
            _effectiveKernelHz = AdcKernelHz / 2.0;
        }

        /// <summary>The eight legal rungs (AN2834 Table 2, STM32H7
        /// column) in tenths of a cycle, ascending. Index 0..7 is ALSO
        /// the UI combo's order and the SMPR field's own encoding.</summary>
        public static readonly int[] CyclesX10 = { 15, 25, 85, 165, 325, 645, 3875, 8105 };

        /// <summary>Only this identified ENF STM32H743 front end uses this
        /// clock tree and SMP ladder. The production firmware GET_INFO
        /// identifies itself as STM32H743IIT6 (not ENF-H743); excluding that
        /// ID hid the control and omitted SMP on the real board. An absent,
        /// unknown or FPGA identity must not inherit an H7 register.
        /// The legacy "ENF board" fallback is NOT proof of an H743:
        /// a future board with no board-ID tag must remain SMP-free.</summary>
        public static bool IsKnownEnfH743(DeviceCapabilities caps)
        {
            return caps != null && caps.DeviceId != null
                && (string.Equals(caps.DeviceId, "STM32H743IIT6", StringComparison.OrdinalIgnoreCase)
                    || caps.DeviceId.StartsWith("ENF-H743", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Choose the longest H7 aperture that leaves at least 5%
        /// conversion headroom AND keeps aperture -3 dB bandwidth at least
        /// 1.2 times Nyquist. The rate is the RAW ADC pace (not the transfer
        /// decimation output rate). For rates at the hardware ceiling where
        /// no rung can provide 5% reserve, return the fastest legal rung;
        /// the caller still applies the hard MaxRateHz refusal. No rate-only
        /// policy can guarantee settling for an unknown high-impedance source.
        /// AN5354: t_conv = t_sample + N/2 + 0.5; AN2834: H7 SMP ladder.
        /// The reserve and bandwidth factors are our conservative policy,
        /// not ST-guaranteed source-impedance specifications.</summary>
        public static int AutoCyclesX10(double rawRateHz, int resolutionBits)
        {
            ConversionCycles(resolutionBits); // refuse unsupported resolutions
            if (double.IsNaN(rawRateHz) || double.IsInfinity(rawRateHz) || rawRateHz <= 0)
                throw new ArgumentOutOfRangeException("rawRateHz");
            for (int i = CyclesX10.Length - 1; i >= 0; i--)
            {
                int rung = CyclesX10[i];
                if (rawRateHz <= MaxRateHz(rung, resolutionBits) * 0.95
                    && ApertureMinus3DbHz(rung) >= rawRateHz * 0.6)
                    return rung;
            }
            return CyclesX10[0];
        }

        /// <summary>Actual ADC pace for Auto: preserve a feasible dial,
        /// otherwise lower it below the hard conversion ceiling with 0.2%
        /// START/timer headroom. Never used for Manual, which must refuse
        /// an impossible rate rather than silently change the requested SMP.
        /// The displayed/recorded grid still comes from the SET echo.</summary>
        public static double AutoRunPaceHz(double requestedRawRateHz, int resolutionBits,
                                           int sampleTimeCyclesX10)
        {
            if (double.IsNaN(requestedRawRateHz) || double.IsInfinity(requestedRawRateHz)
                || requestedRawRateHz <= 0)
                throw new ArgumentOutOfRangeException("requestedRawRateHz");
            double hardMax = MaxRateHz(sampleTimeCyclesX10, resolutionBits);
            return requestedRawRateHz <= hardMax ? requestedRawRateHz
                : Math.Floor(hardMax * 0.998);
        }

        /// <summary>The sampling switch's resistance and the sampling
        /// capacitor (datasheet C = 4 pF; R ≈ 2 kΩ measured) — the
        /// settling law's constants, labelled typical.</summary>
        public const double SwitchResistanceOhms = 2000.0;
        public const double SamplingCapacitanceFarads = 4.0e-12;

        /// <summary>Is this a legal rung of the ladder?</summary>
        public static bool IsLegal(int cyclesX10)
        {
            for (int i = 0; i < CyclesX10.Length; i++)
            {
                if (CyclesX10[i] == cyclesX10) return true;
            }
            return false;
        }

        /// <summary>The label ("8.5 c" style) of a legal rung — the one
        /// form every readout, refusal and card row prints.</summary>
        public static string Label(int cyclesX10)
        {
            return (cyclesX10 / 10.0).ToString("0.0",
                System.Globalization.CultureInfo.InvariantCulture) + " c";
        }

        /// <summary>The SAR pass in cycles at this resolution (AN5354:
        /// N/2 + 0.5 — 4.5 at 8-bit, 8.5 at 16-bit).</summary>
        public static double ConversionCycles(int resolutionBits)
        {
            if (resolutionBits != 8 && resolutionBits != 10 && resolutionBits != 12
                && resolutionBits != 14 && resolutionBits != 16)
            {
                throw new ArgumentOutOfRangeException("resolutionBits",
                    "The H7's native resolutions are 8/10/12/14/16 bits.");
            }
            return resolutionBits / 2.0 + 0.5;
        }

        /// <summary>The silicon rate ceiling of one rung at one
        /// resolution: kernel / (sampling + conversion). This is the
        /// number the smart coupling refuses above — the pacing timer
        /// must never ask for a conversion while the previous one still
        /// runs. The board's own 2.0 MS/s cap is NOT applied here (the
        /// caller composes the two).</summary>
        public static double MaxRateHz(int cyclesX10, int resolutionBits)
        {
            if (!IsLegal(cyclesX10))
            {
                throw new ArgumentOutOfRangeException("cyclesX10",
                    "Not a rung of the H7 sampling-time ladder: " + cyclesX10);
            }
            return _effectiveKernelHz / (cyclesX10 / 10.0 + ConversionCycles(resolutionBits));
        }

        /// <summary>The sampling aperture in seconds (smp cycles at the
        /// kernel clock) — the window the input is AVERAGED over.</summary>
        public static double ApertureSeconds(int cyclesX10)
        {
            if (!IsLegal(cyclesX10))
            {
                throw new ArgumentOutOfRangeException("cyclesX10",
                    "Not a rung of the H7 sampling-time ladder: " + cyclesX10);
            }
            return cyclesX10 / 10.0 / _effectiveKernelHz;
        }

        /// <summary>The aperture filter's -3 dB frequency: the sinc's
        /// 0.4425/T point (first null at 1/T). Above the Nyquist rate it
        /// never touches the band; at the long rungs it is the honest
        /// bandwidth of the state.</summary>
        public static double ApertureMinus3DbHz(int cyclesX10)
        {
            return 0.4425 / ApertureSeconds(cyclesX10);
        }

        /// <summary>The aperture filter's first null (1/T_s).</summary>
        public static double ApertureNullHz(int cyclesX10)
        {
            return 1.0 / ApertureSeconds(cyclesX10);
        }

        /// <summary>The highest source impedance from which the sampling
        /// capacitor still settles to ±½ LSB at this resolution within
        /// the rung's aperture (AN2834 §3.2.7: t_S >= (R_AIN + R_ADC)·
        /// C_ADC·ln(2^(N+1)); here solved for R_AIN). The no-reservoir
        /// worst case — the pin has no external charge cap. Typical
        /// constants, honestly labelled in every readout that prints it.
        /// Returns the full-settling bound only when the aperture is at
        /// least the switch's own zero-source settling time (it always is
        /// on this ladder at 8-bit..16-bit — 1.5 cycles = 41.7 ns vs the
        /// 2 kΩ·4 pF·ln(2^17) = 94 ns switch-only floor, so the SHORTEST
        /// rung genuinely cannot settle 16-bit even from 0 Ω: that is a
        /// real silicon fact, not a bug, and the readout must be able to
        /// say 0).</summary>
        public static double MaxSourceImpedanceOhms(int cyclesX10, int resolutionBits)
        {
            double tS = ApertureSeconds(cyclesX10);
            double tauNeeded = tS / Math.Log(Math.Pow(2.0, resolutionBits + 1));
            double r = tauNeeded / SamplingCapacitanceFarads - SwitchResistanceOhms;
            return r < 0 ? 0.0 : r;
        }
    }
}
