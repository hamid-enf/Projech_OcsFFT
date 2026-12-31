// =====================================================================
// ENF OcsFFT — Core / PowerLab / PowerLabWirePhysics.cs
// ---------------------------------------------------------------------
// THE PROJECT-WIDE PHYSICS CONTRACT for sheet wiring (>= 95 % real).
//
// The owner's contract (round 6): everything drawn on the sheet must
// behave like the real thing to AT LEAST 95 % of real physics — never
// less. This type is the single source of truth for the WIRE half of
// that contract; the engine consumes it, the sheet displays it, the
// netlist honours its faults.
//
// The wire is a PCB TRACK, not an ideal line:
//   * LENGTH  — real geometry on the sheet (owner's scale law below);
//   * WIDTH   — the drawn "diameter", in mils AND mm (Altium carries
//               both standard units; so do we);
//   * RESIST  — R = rho(T) * L / A with copper rho, the ambient
//               temperature of the document (AmbientConditions) and a
//               humidity oxidation factor;
//   * RATING  — IPC-2221 current capacity I = k * dT^0.44 * A^0.725
//               (k = 0.048 external — a sheet track sits in air);
//   * THERMAL — over time, I^2 heating vs cooling (first order); past
//               the limit the wire MELTS: a visible cut, the netlist
//               opens that branch, and the simulation stumbles into a
//               pause-like state the user can see and fix. The sim
//               itself does not stop — the equations do, honestly.
//
// Scale law (owner, round 6): the distance between a resistor's two
// pins IS 1 centimetre. Resistor pins sit 6 cells apart, therefore
//   1 cell = 10 mm / 6 = 5/3 mm ~= 1.6667 mm
// and every wire length on the sheet derives from that one law.
//
// Cross-section law: like every schematic editor (LTspice, Altium
// schematic), NORMAL wires export as ideal shorts — that IS 95 %+ real
// at schematic level (industry practice; component models carry the
// circuit). The wire's physical R / L / C / thermals are enforced by
// the engine layer through THIS type, and a FAULTED wire exports as a
// real open. The contract lives here; the export stays honest.
//
// Humidity: copper has no IPC humidity formula (oxidation is a slow
// surface film). We model it as a bounded, documented engineering
// approximation — +2 % series resistance at 100 %RH — never silently
// zero, never pseudo-precise.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>Thermal/electrical state of one wire, derived from its
    /// accumulated stress (see ThermalStep).</summary>
    public enum WireThermalState
    {
        Ok = 0,
        Stressed = 1,
        Overload = 2,
        Broken = 3
    }

    public static class PowerLabWirePhysics
    {
        // ------------------------------------------------- the contract
        /// <summary>The owner's floor: sheet physics NEVER models less
        /// than 95 % of real behaviour. Configurable upward, never
        /// downward — this constant is the project-wide law.</summary>
        public const double FidelityFloor = 0.95;

        // -------------------------------------------------- scale law
        /// <summary>Distance between a resistor's two pins, in cells
        /// (the library places them at -3 and +3).</summary>
        public const double ResistorPinSpanCells = 6.0;
        /// <summary>The same span in millimetres — the owner's
        /// definition: resistor pin-to-pin IS 1 cm.</summary>
        public const double ResistorPinSpanMm = 10.0;
        /// <summary>One grid cell in millimetres (10/6 = 1.6667 mm).</summary>
        public const double CellMm = ResistorPinSpanMm / ResistorPinSpanCells;

        // ----------------------------------------------- copper (IPC)
        /// <summary>Copper resistivity at 20 °C (ohm·m) — standard
        /// table value used by IPC worked examples.</summary>
        public const double CopperResistivityOhmM = 1.724e-8;

        // Round-29 (physics audit): the wire's OWN parasitics — the
        // round-21 pending RLC cluster, closed here. A straight bench
        // conductor is ~1 nH/mm of loop inductance and leaks ~0.1 pF/mm
        // to its surroundings. Both are stamped as backward-Euler
        // companions: invisible at DC (L/h → 0 and C/h → 0 at lab
        // steps, so every meter bar is untouched by construction),
        // decisive at HF where a real wire stops being an ideal short
        // (docs/power-lab-transients.md).
        public const double InductanceHPerMm = 1.0e-9;
        public const double CapacitanceFPerMm = 0.1e-12;
        /// <summary>Copper temperature coefficient (1/°C).</summary>
        public const double CopperTempCoefficient = 0.00393;
        /// <summary>1 oz/ft² copper thickness in mils (35 µm) — the
        /// IPC-2221 reference cross-section.</summary>
        public const double CopperThicknessMils = 1.378;
        /// <summary>IPC-2221 k for EXTERNAL traces (a sheet track
        /// sits in open air).</summary>
        public const double IpcExternalK = 0.048;
        /// <summary>IPC-2221 k for internal traces — kept for the
        /// engine's board-layer mode; the sheet uses external.</summary>
        public const double IpcInternalK = 0.024;
        /// <summary>Default allowable temperature rise (°C) — the
        /// conservative IPC choice for reliability.</summary>
        public const double DefaultTemperatureRiseC = 10.0;

        // --------------------------------------------- wire defaults
        /// <summary>Default track width: 10 mil — the standard EDA
        /// signal trace (≈ 0.89 A at 10 °C rise, 1 oz, external).</summary>
        public const double DefaultDiameterMils = 10.0;
        /// <summary>Practical floor / ceiling for user widths (mils).
        /// Round-68: the ceiling rises 400 -> 1000 for busbar-class
        /// power wiring — the IGB example's datasheet point carries
        /// 12.2 A sustained, which at 1 oz copper needs ~700 mil to
        /// stay in the Ok stress band (400 mil caps at 12.2 A =
        /// stress 1.0, effectively melting).</summary>
        public const double MinDiameterMils = 4.0;
        public const double MaxDiameterMils = 1000.0;
        /// <summary>Quick presets offered in the dock (mils).</summary>
        public static readonly double[] DiameterPresetsMils =
            { 10.0, 20.0, 40.0, 60.0 };

        // --------------------------------------------------- humidity
        /// <summary>Series-resistance adder at 100 %RH (%): the
        /// oxidation-film approximation, scaled linearly 50 → 100 %RH
        /// (at or below the 50 % reference atmosphere: no penalty).</summary>
        public const double HumidityResistancePercentAtSaturation = 2.0;

        // ---------------------------------------------------- thermal
        /// <summary>First-order thermal time constant of a small track
        /// (seconds) — the engine ticks ThermalStep with its own dt.</summary>
        public const double ThermalTimeConstantS = 30.0;
        /// <summary>Stress at/above which the wire has melted open.</summary>
        public const double MeltStress = 1.0;
        /// <summary>State thresholds on accumulated stress.</summary>
        public const double StressedThreshold = 0.6;
        public const double OverloadThreshold = 0.9;

        // ------------------------------------------------------ units
        public static double MilToMm(double mils)
        {
            return mils * 0.0254;
        }

        public static double MmToMil(double mm)
        {
            return mm / 0.0254;
        }

        /// <summary>Clamp a user width into the legal range.</summary>
        public static double ClampDiameterMils(double mils)
        {
            if (double.IsNaN(mils)) return DefaultDiameterMils;
            if (mils < MinDiameterMils) return MinDiameterMils;
            if (mils > MaxDiameterMils) return MaxDiameterMils;
            return mils;
        }

        // ------------------------------------------------------ length
        /// <summary>Real length of a cell-space polyline, in mm, using
        /// the scale law (diagonals count their true Euclidean length).</summary>
        public static double LengthMm(System.Collections.Generic.IList<GridPoint> path)
        {
            if (path == null || path.Count < 2) return 0.0;
            double cells = 0.0;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                double dx = path[i + 1].X - path[i].X;
                double dy = path[i + 1].Y - path[i].Y;
                cells += Math.Sqrt(dx * dx + dy * dy);
            }
            return cells * CellMm;
        }

        // -------------------------------------------------- resistance
        /// <summary>Track cross-section in mil² (width x 1 oz copper
        /// thickness) — the IPC-2221 geometry.</summary>
        public static double CrossSectionMil2(double diameterMils)
        {
            return ClampDiameterMils(diameterMils) * CopperThicknessMils;
        }

        /// <summary>Humidity multiplier on resistance (>= 1.0): the
        /// documented oxidation-film approximation.</summary>
        public static double HumidityMultiplier(double humidityPercent)
        {
            if (double.IsNaN(humidityPercent)) humidityPercent =
                AmbientConditions.StandardHumidityPercent;
            double over = humidityPercent - AmbientConditions.StandardHumidityPercent;
            if (over <= 0.0) return 1.0;
            return 1.0 + (over / 50.0)
                * (HumidityResistancePercentAtSaturation / 100.0);
        }

        /// <summary>Real DC resistance of the wire in ohms:
        /// R = rho(T) * L / A * humidityFactor, with rho(T) = rho20 *
        /// (1 + alpha * (T - 20)) from the document's ambient.</summary>
        public static double ResistanceOhm(double lengthMm,
            double diameterMils, double temperatureC, double humidityPercent)
        {
            if (lengthMm <= 0.0) return 0.0;
            double areaMil2 = CrossSectionMil2(diameterMils);
            double areaM2 = areaMil2 * (0.0000254 * 0.0000254);
            double rho = CopperResistivityOhmM
                * (1.0 + CopperTempCoefficient * (temperatureC - 20.0));
            double r = rho * (lengthMm / 1000.0) / areaM2;
            return r * HumidityMultiplier(humidityPercent);
        }

        // ------------------------------------------------ current rating
        /// <summary>IPC-2221 current capacity (amps): I = k * dT^0.44
        /// * A^0.725 with A in mil². Ambient derate: ~1 % per °C above
        /// the 20 °C IPC reference (documented chart practice).</summary>
        public static double CurrentRatingA(double diameterMils,
            double temperatureRiseC, double ambientC)
        {
            double area = CrossSectionMil2(diameterMils);
            double dT = temperatureRiseC;
            if (double.IsNaN(dT) || double.IsInfinity(dT) || dT <= 0.0)
                dT = DefaultTemperatureRiseC;
            double rating = IpcExternalK
                * Math.Pow(dT, 0.44) * Math.Pow(area, 0.725);
            if (double.IsNaN(ambientC)) ambientC = 20.0;
            // Derating is one-sided: cold ambient does not increase the
            // IPC current rating.  Hot ambient reduces it, with the
            // existing 25 % floor.
            double derate = ambientC > 20.0
                ? 1.0 - 0.01 * (ambientC - 20.0) : 1.0;
            if (derate < 0.25) derate = 0.25;
            if (derate > 1.0) derate = 1.0;
            return rating * derate;
        }

        // ------------------------------------- L / C / Z / voltage

        /// <summary>Working-voltage estimate (volts): a sheet track
        /// with a typical 0.25 mm clearance to neighbouring copper in
        /// air — air breaks down near 3 kV/mm, halved for altitude /
        /// pollution / coating (documented engineering estimate;
        /// clearance, not width, governs voltage).</summary>
        public const double WorkingVoltageV = 300.0;

        /// <summary>Series inductance (henries): the straight-wire
        /// approximation L = (mu0/pi) * l * ln(2l/w + 1) — documented,
        /// geometry-driven, small (a 10 mm / 10-mil track ≈ 17 nH).</summary>
        public static double InductanceH(double lengthMm,
            double diameterMils)
        {
            double l = lengthMm / 1000.0;
            if (l <= 0.0) return 0.0;
            double w = MilToMm(ClampDiameterMils(diameterMils)) / 1000.0;
            if (w <= 0.0) return 0.0;
            return 4.0e-7 * l * Math.Log(2.0 * l / w + 1.0);
        }

        /// <summary>Capacitance to a reference plane (farads): parallel
        /// plate with er = 4.5 FR4 and a documented 1 mm separation —
        /// an engineering estimate for the model (≈ 0.1 pF at 10 mm /
        /// 10 mil).</summary>
        public static double CapacitanceF(double lengthMm,
            double diameterMils)
        {
            double l = lengthMm / 1000.0;
            if (l <= 0.0) return 0.0;
            double w = MilToMm(ClampDiameterMils(diameterMils)) / 1000.0;
            return 4.5 * 8.854e-12 * (l * w) / 0.001;
        }

        /// <summary>Series impedance magnitude at a frequency (ohms):
        /// |Z| = sqrt(R^2 + (2 pi f L)^2) at the document ambient.</summary>
        public static double ImpedanceOhm(double lengthMm,
            double diameterMils, double frequencyHz,
            double temperatureC, double humidityPercent)
        {
            double r = ResistanceOhm(lengthMm, diameterMils,
                temperatureC, humidityPercent);
            double l = InductanceH(lengthMm, diameterMils);
            double xl = 2.0 * Math.PI * frequencyHz * l;
            return Math.Sqrt(r * r + xl * xl);
        }

        // ------------------------------------------------------ thermal
        /// <summary>One first-order thermal tick. Stress moves toward
        /// (I / rating)^2 with time constant ThermalTimeConstantS —
        /// a sustained overcurrent grows the stress past MeltStress,
        /// a healthy wire relaxes back to Ok. The engine calls this
        /// with its own simulation dt.</summary>
        public static double ThermalStep(double stress, double currentA,
            double diameterMils, double ambientC, double humidityPercent,
            double dtSeconds)
        {
            if (double.IsNaN(stress) || stress < 0.0) stress = 0.0;
            if (double.IsNaN(currentA)) currentA = 0.0;
            if (double.IsNaN(dtSeconds) || dtSeconds <= 0.0) return stress;
            // An already melted conductor stays melted.  In particular,
            // infinity must not become NaN through inf - inf and then be
            // displayed as a healthy zero-stress wire.
            if (double.IsInfinity(stress) && stress > 0.0)
                return double.PositiveInfinity;
            if (double.IsInfinity(currentA))
                return double.PositiveInfinity;
            double rating = CurrentRatingA(diameterMils,
                DefaultTemperatureRiseC, ambientC);
            if (double.IsNaN(rating) || rating <= 0.0) return stress;
            double ratio = currentA / rating;
            double target = ratio * ratio;
            if (double.IsInfinity(target) || double.IsNaN(target))
                return double.PositiveInfinity;
            // Exact first-order approach, bounded for every finite or
            // infinite dt.  Euler's dt/tau could overshoot for a
            // cycle-skip span and could produce inf - inf above.
            double alpha = double.IsInfinity(dtSeconds) ? 1.0
                : 1.0 - Math.Exp(-dtSeconds / ThermalTimeConstantS);
            if (alpha < 0.0) alpha = 0.0;
            if (alpha > 1.0) alpha = 1.0;
            double next = stress + (target - stress) * alpha;
            if (double.IsNaN(next))
                return stress >= MeltStress
                    ? double.PositiveInfinity : 0.0;
            if (next < 0.0) next = 0.0;
            if (next > 2.0) next = 2.0;
            return next;
        }

        /// <summary>The display/fault state for an accumulated stress.</summary>
        public static WireThermalState StateFrom(double stress)
        {
            if (double.IsNaN(stress) || stress < 0.0) stress = 0.0;
            if (stress >= MeltStress) return WireThermalState.Broken;
            if (stress >= OverloadThreshold) return WireThermalState.Overload;
            if (stress >= StressedThreshold) return WireThermalState.Stressed;
            return WireThermalState.Ok;
        }
    }
}
