// =====================================================================
// ENF OcsFFT — Core / PowerLab / PowerLabCapacitorModels.cs
// ---------------------------------------------------------------------------
// Round-62 (the owner's model/physics consistency brief — the
// capacitor half of the Round-28 inductor law): the 3D package a
// capacitor carries decides its SERIES INDUCTANCE. ESL is geometry,
// not dielectric: it is the leads + terminations + body wrap of the
// package you see, so a D8 disc on plug-in leads really carries
// ~10 nH while a 0402 MLCC carries ~0.4 nH — and above
// 1/(2π√(LC)) the part stops being a capacitor, which is exactly
// the behaviour the owner watches when he swaps models. ESR,
// leakage, voltage rating, tempco and tanδ stay FAMILY physics
// (dielectric + voltage class), set by the CapType presets; the
// package table owns ONLY the inductance.
// Values are class-typical ranges (documented, NOT one part's PDF):
//   chip MLCC ESL by terminations — 0402 ≈0.4 nH … 1206 ≈1.0 nH
//     (Murata/TDK ESL curves: bigger chip, longer current path);
//   radial disc (D5/D6/D8) lead+body ≈8–10 nH;
//   radial electrolytic can + leads ≈15–25 nH (EL6x7 = the 20 nH
//     the electrolytic family preset has always shipped).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>The capacitor package shelf: package key → its
    /// series inductance. Keys are the App's CapThtModels /
    /// CapSmdModels strings (single source lives here now so the
    /// sheet, the window and the self-test read the same table —
    /// the PowerLabInductorModels precedent).</summary>
    public static class PowerLabCapacitorModels
    {
        /// <summary>Through-hole keys (discs + electrolytic cans).</summary>
        public static readonly string[] ThtKeys =
        {
            "D5", "D6", "D8", "FILM-BOX", "TANT-DROP",
            "EL5x7", "EL6x7", "EL10x16", "EL10x25"
        };

        /// <summary>SMD chip keys.</summary>
        public static readonly string[] SmdKeys =
        {
            "0402", "0603", "0805", "1206"
        };

        private static readonly Dictionary<string, double> EslTable =
            Build();

        private static Dictionary<string, double> Build()
        {
            var t = new Dictionary<string, double>(
                StringComparer.Ordinal);
            // --- THT discs: radial leads dominate (~8-10 nH) ---
            t["D5"] = 8e-9;
            t["D6"] = 9e-9;
            t["D8"] = 10e-9;
            // --- Radial film boxes and tantalum drops: lead + body ---
            t["FILM-BOX"] = 10e-9;
            t["TANT-DROP"] = 15e-9;
            // --- THT electrolytic cans: can + plug-in leads ---
            t["EL5x7"] = 15e-9;
            t["EL6x7"] = 20e-9;    // the family preset's own figure
            t["EL10x16"] = 22e-9;
            t["EL10x25"] = 25e-9;
            // --- SMD MLCC terminations: bigger chip, longer path ---
            t["0402"] = 0.4e-9;
            t["0603"] = 0.6e-9;
            t["0805"] = 0.8e-9;
            t["1206"] = 1.0e-9;    // the ceramic family's figure
            return t;
        }

        /// <summary>Every key the shelf knows (THT then SMD).</summary>
        public static string[] AllKeys()
        {
            var all = new string[ThtKeys.Length + SmdKeys.Length];
            Array.Copy(ThtKeys, 0, all, 0, ThtKeys.Length);
            Array.Copy(SmdKeys, 0, all, ThtKeys.Length, SmdKeys.Length);
            return all;
        }

        public static bool TryGetEsl(string model, out double eslH)
        {
            if (string.IsNullOrEmpty(model))
            {
                eslH = 0.0;
                return false;
            }
            return EslTable.TryGetValue(model, out eslH);
        }

        /// <summary>True when the model is a known capacitor
        /// shelf key.</summary>
        public static bool IsCapacitorModel(string model)
        {
            double unused;
            return TryGetEsl(model, out unused);
        }

        /// <summary>Stamp the package's series inductance onto the
        /// component (the model picker owns ESL). Returns false
        /// when the key is unknown — the component keeps its
        /// current ESL (family preset / user edit).</summary>
        public static bool Apply(SchematicComponent comp)
        {
            if (comp == null) return false;
            // No package means no package-derived inductance.  Keeping
            // the previous value here would silently retain physics from
            // a package the user just removed.
            if (string.IsNullOrEmpty(comp.Model3D))
            {
                comp.CapEslH = 0.0;
                return false;
            }
            double esl;
            if (!TryGetEsl(comp.Model3D, out esl)) return false;
            comp.CapEslH = esl;
            return true;
        }
    }
}
