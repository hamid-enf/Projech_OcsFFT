// =====================================================================
// ENF OcsFFT — Core / Lab/Analysis/ProbeModel.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 7: what a probe does to the circuit it is looking at.
//
// Phase 0 audit D4 is the reason this file exists. A probe is not a window;
// it is a component. A scope probe is 10 MΩ in parallel with about 15 pF, and
// both of those change the answer:
//
//   divider 1 kΩ / 1 kΩ      probe error  −0.005 %   (invisible)
//   divider 100 kΩ / 100 kΩ  probe error  −0.50 %
//   divider 1 MΩ / 1 MΩ      probe error  −4.76 %
//   divider 4.7 MΩ / 4.7 MΩ  probe error  −19.03 %
//
// So "the probe barely loads anything" is true only for low-impedance nodes —
// which is exactly why the error has to be computed rather than assumed. With
// the same 4.7 MΩ divider, the 15 pF alone takes the error to 20.3 % at 1 kHz,
// 60.6 % at 10 kHz and 95.5 % at 100 kHz, because at 100 kHz the capacitance is
// 106 kΩ and the resistance is irrelevant.
//
// Three modes, per D4:
//
//   Ideal        — zero load. Reported as ideal and NOT as measured.
//   Realistic    — R and C stamped into the matrix. The default.
//   Excluded     — the load is COMPUTED and REPORTED but not stamped, so the
//                  user sees how much the probe would change the answer
//                  without that change landing in a run they already trust.
//
// In every mode the run header says which one was used. A result without its
// loading mode is not a result.
//
// Handbook: §16.3, §5.3, §20.4.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>How a probe's own impedance is treated (audit D4).</summary>
    public enum ProbeLoadingMode
    {
        /// <summary>Zero load. The answer is what the circuit would do with
        /// nothing attached, which is not what a real probe measures.</summary>
        Ideal = 0,
        /// <summary>R and C are stamped into the matrix. The default.</summary>
        Realistic = 1,
        /// <summary>The load is computed and reported but not stamped.</summary>
        RealisticButExcluded = 2
    }

    /// <summary>
    /// The electrical identity of a probe: 10 MΩ in parallel with 15 pF is a
    /// common ×10 passive probe, and the numbers are carried with their
    /// provenance like every other parameter.
    /// </summary>
    public sealed class ProbeModel
    {
        public ComponentInstanceId Owner { get; }
        public ParameterSpec InputResistance { get; }
        public ParameterSpec InputCapacitance { get; }
        public ProbeLoadingMode Mode { get; }
        /// <summary>Which net the tip is on.</summary>
        public NetId Tip { get; }

        /// <summary>
        /// A ×10 passive probe with the usual 10 MΩ ∥ 15 pF. Values are
        /// supplied by the caller with their provenance; this class never
        /// invents a probe.
        /// </summary>
        public ProbeModel(ComponentInstanceId owner, NetId tip,
                          ParameterSpec inputResistance, ParameterSpec inputCapacitance,
                          ProbeLoadingMode mode = ProbeLoadingMode.Realistic)
        {
            if (owner.IsEmpty) throw new ArgumentException("a probe needs an owner", nameof(owner));
            if (tip.IsEmpty) throw new ArgumentException("a probe needs a tip net", nameof(tip));
            if (inputResistance == null || !(inputResistance.Typ > 0.0))
                throw new ArgumentException("a probe needs a positive input resistance",
                                            nameof(inputResistance));
            Owner = owner;
            Tip = tip;
            InputResistance = inputResistance;
            InputCapacitance = inputCapacitance;
            Mode = mode;
        }

        /// <summary>The probe's own admittance at a frequency, as a load from
        /// the tip to ground: 1/R + jωC.</summary>
        public void Admittance(double frequencyHz, out double real, out double imaginary)
        {
            real = 1.0 / InputResistance.Typ;
            imaginary = frequencyHz > 0.0 && InputCapacitance != null
                ? 2.0 * Math.PI * frequencyHz * InputCapacitance.Typ
                : 0.0;
        }

        /// <summary>|Z| of the probe at a frequency: the number to compare
        /// against the node's own impedance.</summary>
        public double ImpedanceMagnitude(double frequencyHz)
        {
            double g, b;
            Admittance(frequencyHz, out g, out b);
            double denom = Math.Sqrt(g * g + b * b);
            return denom > 0.0 ? 1.0 / denom : double.PositiveInfinity;
        }

        /// <summary>
        /// The load this probe WOULD add, as a pair of elements for the
        /// assembler, or an empty list in Ideal mode. In
        /// RealisticButExcluded the elements are still built so the load can
        /// be measured; the caller decides not to stamp them, and
        /// <see cref="ProbeReport"/> records that.
        /// </summary>
        public List<LabElement> LoadElements(NetId ground)
        {
            // The ground net is an ARGUMENT, not a field with a default. A
            // probe whose return silently defaulted to a net named "gnd"
            // would attach itself to a net the circuit may not contain, and
            // the loader would then report a net it invented.
            if (ground.IsEmpty)
                throw new ArgumentException("a probe needs a ground return net", nameof(ground));

            var list = new List<LabElement>();

            // TWO modes stamp nothing, for different reasons, and both must.
            //   Ideal              -- there is no load to stamp.
            //   RealisticButExcluded -- the load EXISTS and is reported, and is
            //                           deliberately not stamped, so the answer
            //                           shows what the probe would read on an
            //                           instrument that had already corrected
            //                           for its own burden.
            //
            // Only Ideal was checked here, so RealisticButExcluded fell through
            // and stamped the 10 MΩ right along with Realistic -- the two modes
            // were the same mode. The test that compares them then reported
            // "ideal 5 vs excluded 4.0486", which reads like a probe bug and is
            // actually this missing branch.
            if (Mode == ProbeLoadingMode.Ideal
                || Mode == ProbeLoadingMode.RealisticButExcluded) return list;
            list.Add(new LabElement(Owner, ElementKind.Resistor,
                Tip, ground, InputResistance, null, null));
            if (InputCapacitance != null && InputCapacitance.Typ > 0.0)
                list.Add(new LabElement(new ComponentInstanceId(Owner.Value + ".c"),
                    ElementKind.Capacitor, Tip, ground, InputCapacitance, null, null));
            return list;
        }

        public override string ToString()
            => "probe " + Owner + " on " + Tip + " (" + Mode + ")";
    }

    /// <summary>
    /// What a probe costs the measurement it is part of. Reported for every
    /// run, so the number is available even when the mode is Ideal.
    /// </summary>
    public sealed class ProbeReport
    {
        public ComponentInstanceId Owner;
        public NetId Tip;
        public ProbeLoadingMode ModeApplied;
        /// <summary>|Z_probe| at the analysis frequency, ohms.</summary>
        public double ProbeImpedance;
        /// <summary>Relative error the probe introduces: 1 − Z_par/Z_node.</summary>
        public double ErrorFraction;
        public string Summary = "";

        public override string ToString() => Summary;
    }

    public static class ProbeAnalysis
    {
        /// <summary>
        /// Compute, from two runs (with and without the probe stamped), the
        /// measurement error the probe introduces. Reporting the DIFFERENCE of
        /// two real runs is stronger than reporting an analytic estimate: it
        /// measures what the solver actually did, so a mistake in the estimate
        /// cannot hide a mistake in the load.
        /// </summary>
        public static ProbeReport Measure(ProbeModel probe, double frequencyHz,
                                          double withoutProbe, double withProbe)
        {
            var r = new ProbeReport
            {
                Owner = probe.Owner,
                Tip = probe.Tip,
                ModeApplied = probe.Mode,
                ProbeImpedance = probe.ImpedanceMagnitude(frequencyHz)
            };

            double err = 0.0;
            if (Math.Abs(withoutProbe) > 1e-30)
                err = (withProbe - withoutProbe) / withoutProbe;
            r.ErrorFraction = err;

            // NOTE: the node's own impedance is deliberately NOT reported. It
            // cannot be recovered from the two voltages alone without knowing
            // the source resistance, and a field that is always NaN is a field
            // that lies about being available. What IS reported -- the probe's
            // |Z| and the measured change -- is enough to judge the load.
            r.Summary =
                "probe " + probe.Owner + " on net '" + probe.Tip + "'"
                + " (" + ModeName(probe.Mode) + "): |Z_probe| = "
                + FormatOhms(r.ProbeImpedance)
                + (Math.Abs(frequencyHz) > 0.0
                    ? " at " + frequencyHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz"
                    : " at DC")
                + ", measured change " + (err * 100.0).ToString("F4", CultureInfo.InvariantCulture)
                + " %" + (probe.Mode == ProbeLoadingMode.RealisticButExcluded
                    ? " — computed but NOT stamped into this run" : "");
            return r;
        }

        private static string ModeName(ProbeLoadingMode m)
        {
            switch (m)
            {
                case ProbeLoadingMode.Ideal: return "ideal, zero load";
                case ProbeLoadingMode.RealisticButExcluded: return "realistic, excluded";
                default: return "realistic";
            }
        }

        private static string FormatOhms(double z)
        {
            if (double.IsInfinity(z)) return "∞ Ω";
            if (z >= 1e6) return (z / 1e6).ToString("F4", CultureInfo.InvariantCulture) + " MΩ";
            if (z >= 1e3) return (z / 1e3).ToString("F4", CultureInfo.InvariantCulture) + " kΩ";
            return z.ToString("F2", CultureInfo.InvariantCulture) + " Ω";
        }
    }
}
