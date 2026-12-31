// =====================================================================
// ENF OcsFFT — Core / PowerLab / PowerLabInductorModels.cs
// ---------------------------------------------------------------------------
// Round-28 (the owner's inductor brief): the inductor FAMILY is the whole
// ChilaBoard shelf — every inductor STEP in PASSIVE_THD / PASSIVE_SMD has a
// baked graphic — and every model carries its OWN physical parameters,
// matched to the body you see ("پارامترهای فیزیکیش باید با مدل
// گرافیکیش همخوانی داشته باشه").
//
// THE LAW (>= 95 % real, never less):
//   * Round-64 turn law: the quoted DCR/Isat belong to the family's
//     reference inductance (RefH); the engine scales DCR×√(L/RefH),
//     Isat÷√(L/RefH) (clamped [0.2, 5]) -- more turns in the same
//     package really is the winding you chose. RatedA (heating) is
//     a package copper-mass fact and stays unscaled; the burn law
//     earns it either way through i²·DCR heat vs IndMaxTempC.
//   * DCR / Isat / Rated / MaxT / winding CpF DIFFER per model — a package
//     that looks bigger on the sheet really carries more copper (lower
//     DCR, higher saturation and rating). The table is class-typical
//     datasheet engineering (documented ranges, NOT one part's PDF);
//   * Tempco is copper's law (3900 ppm/°C) and is the SAME by physics —
//     a family table that changed it would be dishonest;
//   * the parameters are applied by the window whenever Model3D changes,
//     so the model picker IS the parameter picker (the cap-family
//     precedent from round-25).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>The physical parameter set one inductor package family
    /// carries. All SI: ohms, amps, degrees Celsius, farads.</summary>
    public sealed class PowerLabInductorFamily
    {
        /// <summary>Winding DC resistance at 25 °C.</summary>
        public double DcrOhm;
        /// <summary>Soft-saturation current (the (|I|/Isat)² law).</summary>
        public double IsatA;
        /// <summary>Datasheet continuous (heating) current rating.</summary>
        public double RatedA;
        /// <summary>Maximum winding body temperature.</summary>
        public double MaxTempC;
        /// <summary>Copper tempco of the winding resistance.</summary>
        public double TempcoPpm;
        /// <summary>Winding self-capacitance — the HF self-resonance.</summary>
        public double CpF;
        /// <summary>Round-64: the reference inductance (H) the
        /// quoted DCR/Isat belong to (class-typical mid value for
        /// the package; the -153/-102 Coilcraft suffixes are the
        /// inductance codes themselves). The engine applies the
        /// fixed-core turn law x = √(L/RefH) (clamped [0.2, 5]):
        /// DCR×x, Isat/x.</summary>
        public double RefH;
    }

    /// <summary>The complete inductor model shelf: keys, package
    /// parameters, and the Apply() the window calls on every model
    /// change. Lists live here so the app and the self-test read the
    /// SAME single source of truth.</summary>
    public static class PowerLabInductorModels
    {
        /// <summary>Through-hole keys (the whole PASSIVE_THD set).</summary>
        public static readonly string[] ThtKeys =
        {
            "L6-8-3", "IND10x12", "IND7x3",
            // R83: the traditional families the owner listed —
            // iron-powder toroid, ferrite toroid, air-core
            // solenoid, shielded ferrite drum (procedural bodies
            // in the window; the STEP bake joins when ready).
            "TOR-IRON-13", "TOR-FE-14", "AIR-DIL-5", "DRUM-SHLD-8"
        };

        /// <summary>SMD keys (chips with their own bodies + every
        /// power-inductor STEP in PASSIVE_SMD).</summary>
        public static readonly string[] SmdKeys =
        {
            "IND0402", "IND0603", "IND0805", "IND1206", "IND1210",
            "IND4532",
            "DR0608", "DR73", "PulseRR", "IND10x10",
            "LPD3015", "LPD5030", "LPS4018", "SLC1175",
            "XAL1010", "XAL1030", "XAL1060", "XAL1350",
            "XAL1510-153", "XAL1513-153", "XAL1580-102",
            "XAL4014", "XAL4020", "XAL4030", "XAL4040",
            "XAL5020", "XAL5030", "XAL5050",
            "XAL6020", "XAL6030", "XAL6060",
            "XAL7020", "XAL7030", "XAL7070", "XAL8080"
        };

        private static readonly Dictionary<string, PowerLabInductorFamily>
            Table = Build();

        private static Dictionary<string, PowerLabInductorFamily> Build()
        {
            var t = new Dictionary<string, PowerLabInductorFamily>(
                StringComparer.Ordinal);
            // --- THT drums/cans (the three PASSIVE_THD bodies) ---
            // L6-8-3 is the fresh-part default: it matches the
            // SchematicElement field defaults exactly.
            t["L6-8-3"] = F(0.10, 2.0, 1.0, 125.0, 8e-12, 100e-6);
            t["IND10x12"] = F(0.055, 3.5, 2.0, 125.0, 15e-12, 100e-6);
            t["IND7x3"] = F(0.28, 0.9, 0.55, 125.0, 3e-12, 10e-6);
            // --- R83: the traditional-family gaps ---
            // iron-powder toroid (T-130 red): the distributed gap
            // gives very soft saturation and big current; winding
            // R is short (thick single turn layers).
            t["TOR-IRON-13"] = F(0.025, 8.0, 8.0, 125.0, 25e-12, 33e-6);
            // ferrite toroid (FT-140 gray): higher permeability,
            // earlier saturation, common in EMI filters and RF.
            t["TOR-FE-14"] = F(0.040, 5.0, 5.0, 125.0, 35e-12, 100e-6);
            // air-core solenoid: NOTHING to saturate (mu_r = 1) —
            // RF tanks, snubbers; tiny winding Cp (spaced turns).
            // IsatA == 0 is the explicit "no soft-saturation" sentinel;
            // the engine and ComponentInductanceH already treat it as
            // an unsaturated, fixed inductance.  The 5 A value is the
            // continuous heating rating, not a magnetic core knee.
            t["AIR-DIL-5"] = F(0.040, 0.0, 5.0, 125.0, 5e-12, 10e-6);
            // shielded ferrite drum: the closed cup lifts the
            // saturation a touch over the bare drum and kills EMI.
            t["DRUM-SHLD-8"] = F(0.055, 3.0, 3.0, 125.0, 10e-12, 100e-6);
            // --- chip inductors: package class, one step per size ---
            t["IND0402"] = F(0.35, 0.35, 0.28, 125.0, 0.3e-12, 220e-9);
            t["IND0603"] = F(0.25, 0.50, 0.40, 125.0, 0.4e-12, 470e-9);
            t["IND0805"] = F(0.18, 0.70, 0.55, 125.0, 0.55e-12, 1e-6);
            t["IND1206"] = F(0.12, 1.0, 0.80, 125.0, 0.8e-12, 2.2e-6);
            t["IND1210"] = F(0.10, 1.3, 1.0, 125.0, 1.0e-12, 4.7e-6);
            t["IND4532"] = F(0.08, 2.2, 1.6, 125.0, 1.5e-12, 10e-6);
            // --- SMD power inductors: size-ordered, bigger = stronger ---
            t["DR0608"] = F(0.09, 2.6, 1.8, 130.0, 3e-12, 10e-6);
            t["DR73"] = F(0.04, 6.0, 4.0, 130.0, 6e-12, 47e-6);
            t["PulseRR"] = F(0.02, 10.0, 6.5, 130.0, 10e-12, 47e-6);
            t["IND10x10"] = F(0.03, 8.0, 5.0, 130.0, 8e-12, 33e-6);
            t["LPD3015"] = F(0.13, 2.6, 2.0, 130.0, 2e-12, 2.2e-6);
            t["LPD5030"] = F(0.047, 4.5, 3.5, 130.0, 4e-12, 10e-6);
            t["LPS4018"] = F(0.12, 2.4, 1.8, 130.0, 2.5e-12, 4.7e-6);
            t["SLC1175"] = F(0.075, 3.2, 2.2, 130.0, 4e-12, 10e-6);
            // --- Coilcraft XAL class: key = package, params follow
            // the package (the graphics/parameters consistency law) ---
            t["XAL4014"] = F(0.085, 5.0, 3.0, 155.0, 3e-12, 1.5e-6);
            t["XAL4020"] = F(0.065, 6.5, 4.0, 155.0, 3.5e-12, 2.2e-6);
            t["XAL4030"] = F(0.047, 8.0, 5.0, 155.0, 4e-12, 3.3e-6);
            t["XAL4040"] = F(0.036, 10.0, 6.0, 155.0, 4.5e-12, 4.7e-6);
            t["XAL5020"] = F(0.055, 7.5, 4.5, 155.0, 4.5e-12, 3.3e-6);
            t["XAL5030"] = F(0.038, 10.0, 6.0, 155.0, 5.5e-12, 4.7e-6);
            t["XAL5050"] = F(0.024, 14.0, 8.0, 155.0, 7e-12, 10e-6);
            t["XAL6020"] = F(0.045, 9.5, 5.5, 155.0, 5.5e-12, 4.7e-6);
            t["XAL6030"] = F(0.030, 13.0, 7.5, 155.0, 6.5e-12, 10e-6);
            t["XAL6060"] = F(0.018, 18.0, 10.0, 155.0, 9e-12, 22e-6);
            t["XAL7020"] = F(0.038, 11.0, 6.5, 155.0, 6.5e-12, 10e-6);
            t["XAL7030"] = F(0.025, 15.0, 9.0, 155.0, 8e-12, 22e-6);
            t["XAL7070"] = F(0.013, 24.0, 13.0, 155.0, 12e-12, 47e-6);
            t["XAL8080"] = F(0.010, 30.0, 16.0, 155.0, 15e-12, 68e-6);
            t["XAL1010"] = F(0.008, 20.0, 12.0, 155.0, 15e-12, 10e-6);
            t["XAL1030"] = F(0.012, 24.0, 14.0, 155.0, 14e-12, 22e-6);
            t["XAL1060"] = F(0.010, 22.0, 13.0, 155.0, 15e-12, 47e-6);
            t["XAL1350"] = F(0.007, 28.0, 16.0, 155.0, 20e-12, 100e-6);
            t["XAL1510-153"] = F(0.006, 32.0, 18.0, 155.0, 24e-12, 15e-6);
            t["XAL1513-153"] = F(0.005, 36.0, 20.0, 155.0, 26e-12, 15e-6);
            t["XAL1580-102"] = F(0.006, 30.0, 17.0, 155.0, 24e-12, 1e-3);
            return t;
        }

        private static PowerLabInductorFamily F(double dcr, double isat,
            double rated, double maxT, double cpF, double refH)
        {
            return new PowerLabInductorFamily
            {
                DcrOhm = dcr,
                IsatA = isat,
                RatedA = rated,
                MaxTempC = maxT,
                // Copper is copper: every winding uses the same law.
                TempcoPpm = 3900.0,
                CpF = cpF,
                RefH = refH
            };
        }

        /// <summary>Every key the shelf knows (THT then SMD).</summary>
        public static string[] AllKeys()
        {
            var all = new string[ThtKeys.Length + SmdKeys.Length];
            Array.Copy(ThtKeys, 0, all, 0, ThtKeys.Length);
            Array.Copy(SmdKeys, 0, all, ThtKeys.Length, SmdKeys.Length);
            return all;
        }

        public static bool TryGet(string model,
            out PowerLabInductorFamily family)
        {
            if (string.IsNullOrEmpty(model))
            {
                family = null;
                return false;
            }
            return Table.TryGetValue(model, out family);
        }

        /// <summary>True when the model is a known inductor shelf key.</summary>
        public static bool IsInductorModel(string model)
        {
            PowerLabInductorFamily unused;
            return TryGet(model, out unused);
        }

        /// <summary>Round-64: the fixed-core turn-law factor
        /// x = √(L/RefH), clamped [0.2, 5] -- App and engine share
        /// this ONE implementation (panel shows the effective
        /// DCR/Isat the solve uses; the engine scales by x).</summary>
        public static double TurnFactor(double henry, double refH)
        {
            if (!(refH > 0.0) || !(henry > 0.0)) return 1.0;
            double x = Math.Sqrt(henry / refH);
            if (x < 0.2) x = 0.2;
            else if (x > 5.0) x = 5.0;
            return x;
        }

        /// <summary>Stamp the model's parameters onto the component (the
        /// model picker is the parameter picker). Returns false when the
        /// key is unknown — the component keeps its current values.</summary>
        public static bool Apply(SchematicComponent comp)
        {
            if (comp == null) return false;
            PowerLabInductorFamily f;
            if (!TryGet(comp.Model3D, out f)) return false;
            comp.IndDcrOhm = f.DcrOhm;
            comp.IndIsatA = f.IsatA;
            comp.IndIratedA = f.RatedA;
            comp.IndMaxTempC = f.MaxTempC;
            comp.IndTempcoPpm = f.TempcoPpm;
            comp.IndCpF = f.CpF;
            comp.IndRefH = f.RefH;
            return true;
        }
    }
}
