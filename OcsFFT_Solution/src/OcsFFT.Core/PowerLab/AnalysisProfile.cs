// =====================================================================
// ENF OcsFFT — Core / PowerLab / AnalysisProfile.cs
// ---------------------------------------------------------------------
// The four analyses phase 1 ships (requirements §3.3): OP, Transient,
// AC sweep, DC sweep. The profile owns BOTH the parameters and the
// SPICE directive they produce, and validation returns human strings —
// "stop must be greater than start" is a message, an exception is not.
//
// Numbers format through PowerLabGeometry.FormatSpice (invariant,
// fixed-point) so a German locale can never emit "0,01" into a netlist.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.PowerLab
{
    public enum PowerLabAnalysisKind
    {
        OperatingPoint = 0,
        Transient = 1,
        AcSweep = 2,
        DcSweep = 3
    }

    /// <summary>One saved analysis setup. Phase 1 keeps a single active
    /// profile in the document; named profile sets arrive later.</summary>
    public sealed class AnalysisProfile
    {
        public string Name { get; set; }
        public PowerLabAnalysisKind Kind { get; set; }

        // Transient: .tran step stop [start]
        public double TranStart { get; set; }
        public double TranStop { get; set; }
        public double TranStep { get; set; }

        // AC: .ac dec|oct|lin points fstart fstop
        public double AcStartHz { get; set; }
        public double AcStopHz { get; set; }
        public int AcPointsPerDecade { get; set; }

        // DC: .dc source start stop step
        public string DcSourceRef { get; set; }
        public double DcStart { get; set; }
        public double DcStop { get; set; }
        public double DcStep { get; set; }

        /// <summary>Documented defaults chosen for a first power-supply
        /// look: a 10 ms window sampled every microsecond, 1 Hz..1 MHz at
        /// 10 points per decade, a 0..10 V source sweep in 0.1 V steps.</summary>
        public static AnalysisProfile CreateDefault()
        {
            return new AnalysisProfile
            {
                Name = "Default",
                Kind = PowerLabAnalysisKind.Transient,
                TranStart = 0.0,
                TranStop = 0.01,
                TranStep = 0.000001,
                AcStartHz = 1.0,
                AcStopHz = 1000000.0,
                AcPointsPerDecade = 10,
                DcSourceRef = "",
                DcStart = 0.0,
                DcStop = 10.0,
                DcStep = 0.1
            };
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>Parameter problems for the CURRENT kind — empty means
        /// the directive can be built. Every string is user-facing.</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            switch (Kind)
            {
                case PowerLabAnalysisKind.Transient:
                    if (!IsFinite(TranStart) || !IsFinite(TranStop)
                        || !IsFinite(TranStep))
                        errors.Add("transient: start, stop and step must be finite");
                    if (TranStop <= TranStart)
                        errors.Add("transient: stop time must be greater than start time");
                    if (TranStep <= 0)
                        errors.Add("transient: time step must be positive");
                    if (TranStep > 0 && TranStop > TranStart
                        && TranStep > (TranStop - TranStart))
                        errors.Add("transient: time step is larger than the simulated window");
                    break;

                case PowerLabAnalysisKind.AcSweep:
                    if (!IsFinite(AcStartHz) || !IsFinite(AcStopHz))
                        errors.Add("AC sweep: start and stop frequencies must be finite");
                    if (AcStopHz <= AcStartHz)
                        errors.Add("AC sweep: stop frequency must be greater than start frequency");
                    if (AcStartHz <= 0)
                        errors.Add("AC sweep: start frequency must be positive");
                    if (AcPointsPerDecade < 1)
                        errors.Add("AC sweep: points per decade must be at least 1");
                    break;

                case PowerLabAnalysisKind.DcSweep:
                    if (string.IsNullOrWhiteSpace(DcSourceRef))
                        errors.Add("DC sweep: choose the sweep source (designator, e.g. V1)");
                    if (!IsFinite(DcStart) || !IsFinite(DcStop) || !IsFinite(DcStep))
                        errors.Add("DC sweep: start, stop and step must be finite");
                    if (DcStep == 0)
                        errors.Add("DC sweep: step must not be zero");
                    if (DcStop == DcStart)
                        errors.Add("DC sweep: stop must differ from start");
                    break;

                case PowerLabAnalysisKind.OperatingPoint:
                    break;

                default:
                    errors.Add("analysis: unknown analysis kind");
                    break;
            }
            return errors;
        }

        /// <summary>The netlist directive for the current kind. Throws only
        /// when called without validating first — the window always runs
        /// Validate() first and shows the messages instead.</summary>
        public string ToSpiceDirective()
        {
            switch (Kind)
            {
                case PowerLabAnalysisKind.OperatingPoint:
                    return ".op";
                case PowerLabAnalysisKind.Transient:
                    return ".tran " + PowerLabGeometry.FormatSpice(TranStep)
                        + " " + PowerLabGeometry.FormatSpice(TranStop)
                        + (TranStart != 0.0
                            ? " " + PowerLabGeometry.FormatSpice(TranStart)
                            : "");
                case PowerLabAnalysisKind.AcSweep:
                    return ".ac dec " + AcPointsPerDecade.ToString(CultureInfo.InvariantCulture)
                        + " " + PowerLabGeometry.FormatSpice(AcStartHz)
                        + " " + PowerLabGeometry.FormatSpice(AcStopHz);
                case PowerLabAnalysisKind.DcSweep:
                    return ".dc " + DcSourceRef.Trim()
                        + " " + PowerLabGeometry.FormatSpice(DcStart)
                        + " " + PowerLabGeometry.FormatSpice(DcStop)
                        + " " + PowerLabGeometry.FormatSpice(DcStep);
                default:
                    throw new InvalidOperationException(
                        "unknown analysis kind " + Kind.ToString());
            }
        }

        /// <summary>Display name for the kind (the combo box shows these).</summary>
        public static string KindDisplayName(PowerLabAnalysisKind kind)
        {
            switch (kind)
            {
                case PowerLabAnalysisKind.OperatingPoint: return "Operating point";
                case PowerLabAnalysisKind.Transient: return "Transient";
                case PowerLabAnalysisKind.AcSweep: return "AC sweep";
                case PowerLabAnalysisKind.DcSweep: return "DC sweep";
                default: return kind.ToString();
            }
        }
    }
}
