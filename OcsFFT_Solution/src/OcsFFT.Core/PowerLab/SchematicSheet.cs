// =====================================================================
// ENF OcsFFT — Core / PowerLab / SchematicSheet.cs
// ---------------------------------------------------------------------
// The editable sheet: components, wires, labels, and the operations the
// window (and the self-test) perform on them.
//
// Designator law: ids are allocated as prefix + (max existing + 1), so
// deleting R2 never renumbers R3, and a loaded document resumes past
// its highest id (RebuildCounters). Ground symbols share the readable
// designator "GND" while keeping unique ids ("GND1", "GND2").
//
// Every mutation that changes geometry re-resolves attached wire ends
// in the SAME call — there is no separate "fix up the wires" pass the
// window can forget.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>One sheet of a Power Lab document (phase 1: exactly one;
    /// multi-sheet hierarchy arrives with the Altium-parity phase).</summary>
    public sealed class SchematicSheet
    {
        public List<SchematicComponent> Components { get; set; }
        public List<SchematicWire> Wires { get; set; }
        public List<NetLabel> Labels { get; set; }

        /// <summary>Sheet drawings (lines, hollow rectangles, free
        /// text). Graphics are not circuit: never in the netlist.</summary>
        public List<SheetMarkup> Markups { get; set; }

        /// <summary>Wire style defaults for this sheet (width +
        /// colour) — null on legacy documents, guarded at load.</summary>
        public WireStyleDefaults WireDefaults { get; set; }

        public SchematicSheet()
        {
            Components = new List<SchematicComponent>();
            Wires = new List<SchematicWire>();
            Labels = new List<NetLabel>();
            Markups = new List<SheetMarkup>();
            WireDefaults = WireStyleDefaults.CreateStandard();
        }

        // ------------------------------------------------------ lookup

        public SchematicComponent FindComponent(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Components.Count; i++)
            {
                if (Components[i].Id == id) return Components[i];
            }
            return null;
        }

        public SchematicWire FindWire(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Wires.Count; i++)
            {
                if (Wires[i].Id == id) return Wires[i];
            }
            return null;
        }

        public LibraryPart PartOf(SchematicComponent component)
        {
            return component == null ? null : PowerLabLibrary.Find(component.PartId);
        }

        /// <summary>Resolved world position of an endpoint (attached ends
        /// follow their pin; free ends read their cell).</summary>
        public bool TryResolveEndpoint(WireEndpoint endpoint, out double wx, out double wy)
        {
            wx = 0;
            wy = 0;
            if (endpoint == null) return false;
            if (endpoint.Attached)
            {
                SchematicComponent comp = FindComponent(endpoint.ComponentId);
                if (comp == null) return false;
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null) return false;
                return comp.TryPinWorld(part, endpoint.PinId, out wx, out wy);
            }
            wx = endpoint.X;
            wy = endpoint.Y;
            return true;
        }

        /// <summary>The component+pin under a world point, within tolerance
        /// (cells). Pins win over bodies — wiring must never fight the
        /// symbol it is attached to.</summary>
        public bool TryFindPin(double wx, double wy, double tolerance,
            out SchematicComponent component, out PartPin pin)
        {
            component = null;
            pin = null;
            double best = tolerance;
            for (int i = 0; i < Components.Count; i++)
            {
                SchematicComponent comp = Components[i];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null || part.Pins == null) continue;
                for (int p = 0; p < part.Pins.Length; p++)
                {
                    double px, py;
                    if (!comp.TryPinWorld(part, part.Pins[p].Id, out px, out py)) continue;
                    double d = PowerLabGeometry.Distance(wx, wy, px, py);
                    if (d <= best)
                    {
                        best = d;
                        component = comp;
                        pin = part.Pins[p];
                    }
                }
            }
            return component != null;
        }

        /// <summary>The component whose transformed bounds contain the point
        /// (with a small margin), nearest centre first. Pins are tested by
        /// the caller before this.</summary>
        public SchematicComponent FindComponentAt(double wx, double wy, double margin)
        {
            SchematicComponent best = null;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < Components.Count; i++)
            {
                SchematicComponent comp = Components[i];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null) continue;
                double minX, minY, maxX, maxY;
                GetWorldBounds(comp, part, out minX, out minY, out maxX, out maxY);
                if (wx >= minX - margin && wx <= maxX + margin
                    && wy >= minY - margin && wy <= maxY + margin)
                {
                    double dx = wx - (minX + maxX) / 2.0;
                    double dy = wy - (minY + maxY) / 2.0;
                    double d = dx * dx + dy * dy;
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = comp;
                    }
                }
            }
            return best;
        }

        /// <summary>The wire whose polyline passes within tolerance of the
        /// point (cells). Straight segments only between stored points.</summary>
        public SchematicWire FindWireAt(double wx, double wy, double tolerance)
        {
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire wire = Wires[i];
                if (wire.Points == null || wire.Points.Count < 2) continue;
                for (int j = 0; j + 1 < wire.Points.Count; j++)
                {
                    GridPoint a = wire.Points[j];
                    GridPoint b = wire.Points[j + 1];
                    if (PowerLabGeometry.PointOnSegment(wx, wy, a.X, a.Y, b.X, b.Y, tolerance))
                        return wire;
                }
            }
            return null;
        }

        /// <summary>Transformed world bounds of a component's symbol+pin box.</summary>
        public static void GetWorldBounds(SchematicComponent comp, LibraryPart part,
            out double minX, out double minY, out double maxX, out double maxY)
        {
            double lx0, ly0, lx1, ly1;
            part.GetLocalBounds(out lx0, out ly0, out lx1, out ly1);
            double[] xs = new double[4];
            double[] ys = new double[4];
            double wx, wy;
            PowerLabGeometry.TransformLocal(lx0, ly0, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[0] = comp.X + wx; ys[0] = comp.Y + wy;
            PowerLabGeometry.TransformLocal(lx1, ly0, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[1] = comp.X + wx; ys[1] = comp.Y + wy;
            PowerLabGeometry.TransformLocal(lx0, ly1, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[2] = comp.X + wx; ys[2] = comp.Y + wy;
            PowerLabGeometry.TransformLocal(lx1, ly1, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[3] = comp.X + wx; ys[3] = comp.Y + wy;
            minX = Math.Min(Math.Min(xs[0], xs[1]), Math.Min(xs[2], xs[3]));
            maxX = Math.Max(Math.Max(xs[0], xs[1]), Math.Max(xs[2], xs[3]));
            minY = Math.Min(Math.Min(ys[0], ys[1]), Math.Min(ys[2], ys[3]));
            maxY = Math.Max(Math.Max(ys[0], ys[1]), Math.Max(ys[2], ys[3]));
        }

        // ---------------------------------------------------- mutation

        /// <summary>Place a new instance of a catalog part; returns null for
        /// an unknown part id. The instance carries the next free designator.</summary>
        public SchematicComponent AddComponent(string partId, int x, int y)
        {
            LibraryPart part = PowerLabLibrary.Find(partId);
            if (part == null) return null;
            string id = NextId(part.Designator);
            string designator = part.Designator == "GND" ? "GND" : id;
            var comp = new SchematicComponent
            {
                Id = id,
                Designator = designator,
                PartId = part.Id,
                Value = part.DefaultValue,
                X = x,
                Y = y,
                Rotation = 0,
                Mirrored = false,
                // Round-25: the shared "0207" default made every new
                // part preview as a RESISTOR (capacitors showed a
                // resistor body in 3D). Each family starts on its own
                // model; null = "no chosen model" (the renderer picks
                // the family default).
                Model3D = part.Id == "cap" || part.Id == "cap-pol"
                    || part.Id == "cap-var"
                    ? "D5"
                    : part.Id == "resistor"
                        ? "0207"
                        : part.Id == "ind"
                            ? "L6-8-3"
                            : null,
                // New capacitors start on the ceramic family's real
                // dielectric loss (round-25) — 0 would silently skip
                // the heat physics the owner watches live.
                // Round-40: the variable cap joins the ceramic
                // family's dielectric loss — without tanδ its heat
                // physics stayed silent (the owner's «دما ثابته»).
                CapTanDelta = part.Id == "cap" || part.Id == "cap-pol"
                    || part.Id == "cap-var"
                    ? 0.025
                    : 0.0
            };
            // Round-61: a fresh POLARISED part ships as the
            // electrolytic family it is — the shared Ceramic
            // defaults (50 mΩ / 1 nH / 1 GΩ / tanδ 0.025) made
            // every cap-pol a ceramic in disguise until the user
            // opened Properties and picked the type by hand. Same
            // preset numbers the Properties handler applies.
            if (part.Id == "cap-pol")
            {
                comp.CapType = "Electrolytic";
                comp.CapEsrOhm = 0.15;
                comp.CapEslH = 20e-9;
                comp.CapLeakOhm = 1e6;
                comp.RatedVoltageV = 25.0;
                comp.CapTempcoPpm = -2000.0;
                comp.CapMaxTempC = 105.0;
                comp.CapTanDelta = 0.10;
                // Round-62: the polarised part ships on its own
                // graphic too — an EL6x7 radial can, not the D5
                // ceramic disc every cap shared. The package
                // table below reads this key (ESL 20 nH agrees
                // with the preset above by construction).
                comp.Model3D = "EL6x7";
            }
            // Round-62: placement IS a model pick — a fresh
            // inductor carries its L6-8-3 family (DCR/Isat/Irated/
            // MaxT/Cp) from birth instead of waiting for the
            // Properties panel to adopt a model as a side effect;
            // a fresh capacitor's ESL follows its package. Both
            // tables are the single source the window reads.
            if (part.Id == "ind")
                PowerLabInductorModels.Apply(comp);
            if (part.Id == "cap" || part.Id == "cap-pol"
                || part.Id == "cap-var")
                PowerLabCapacitorModels.Apply(comp);
            ApplySwitchDefaults(comp, part);
            ApplyDiodeDefaults(comp, part);
            ApplyTransistorDefaults(comp, part);
            ApplyIgbtDefaults(comp, part);
            ApplyTriacDefaults(comp, part);
            ApplyDiacDefaults(comp, part);
            ApplyLampDefaults(comp, part);
            ApplyOpampDefaults(comp, part);
            ApplyRegDefaults(comp, part);
            ApplyFamilyDefaults(comp, part);
            ApplyXfmrDefaults(comp, part);
            ApplyFuseDefaults(comp, part);
            ApplyProtectionDefaults(comp, part);
            ApplyVariableDefaults(comp, part);
            Components.Add(comp);
            return comp;
        }

        /// <summary>Variable-part defaults (round-39): cap-var
        /// ships CapVariable ON and potentiometer ships ResVariable
        /// ON — both seeded from the placement value so the first
        /// shortcut step starts from the real number.</summary>
        private static void ApplyVariableDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (part.Id == "cap-var")
            {
                comp.CapVariable = true;
                double f = PowerLabSimulationEngine.ParseSpiceValue(comp.Value);
                comp.CapVarValue = double.IsNaN(f) || f <= 0.0 ? 1e-7 : f;
            }
            else if (part.Id == "potentiometer")
            {
                comp.ResVariable = true;
                comp.Model3D = "POT-ROT";
                double o = PowerLabSimulationEngine.ParseSpiceValue(comp.Value);
                comp.ResVarValue = double.IsNaN(o) || o <= 0.0 ? 10000.0 : o;
            }
        }

        /// <summary>Switch family defaults (round-30): momentary vs
        /// latching, the datasheet ratings, contact resistance and
        /// bounce window — ChilaBoard CSV rows cited per family
        /// (external/chila_db.csv); typical class values where the
        /// row only says PARAM/-. The base "switch" keeps the
        /// property defaults (120 V / 5 A / 1 mΩ / 3 ms).</summary>
        private static void ApplySwitchDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            switch (part.Id)
            {
                case "switch":
                    // The base SPST shares the toggle body in 3D.
                    comp.Model3D = "SW-TOGGLE";
                    break;
                case "sw-tact":
                    // ALPS SKHH-class tact (switch_tact_PUSHB rows):
                    // momentary, 50 mA / 12 VDC, 50 mΩ, 5 ms bounce.
                    comp.SwitchMomentary = true;
                    comp.SwitchRatedVoltageV = 12.0;
                    comp.SwitchRatedCurrentA = 0.05;
                    comp.SwitchContactROhm = 0.05;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-TACT";
                    break;
                case "sw-toggle":
                    // NKK M2012SA2W30 row: "3A, 125VAC/30VDC".
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 125.0;
                    comp.SwitchRatedCurrentA = 3.0;
                    comp.SwitchContactROhm = 0.01;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-TOGGLE";
                    break;
                case "sw-slide":
                    // Diptronics MSS3 row: "24VDC/25mA" — the
                    // signal-level family next to the power ones.
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 24.0;
                    comp.SwitchRatedCurrentA = 0.025;
                    comp.SwitchContactROhm = 0.05;
                    comp.SwitchBounceMs = 2.0;
                    comp.Model3D = "SW-SLIDE";
                    break;
                case "sw-dip":
                    // C&K DIPSW-class: 100 mA / 50 VDC typical
                    // (the CSV rows carry MANF_P# placeholders).
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 50.0;
                    comp.SwitchRatedCurrentA = 0.1;
                    comp.SwitchContactROhm = 0.05;
                    comp.SwitchBounceMs = 2.0;
                    comp.Model3D = "SW-DIP";
                    break;
                case "sw-rocker":
                    // Panel-rocker class: 6 A / 125 VAC typical
                    // (the CSV rows carry "-" ratings).
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 125.0;
                    comp.SwitchRatedCurrentA = 6.0;
                    comp.SwitchContactROhm = 0.01;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-ROCKER";
                    break;
                case "sw-spdt":
                    // Two-position (on-on), ships on throw A — the
                    // NKK M2012 row is literally an SPDT (3 A/125 VAC).
                    comp.SwitchPositions = 2;
                    comp.SwitchPosition = 0;
                    comp.SwitchPositionDesired = 0;
                    comp.SwitchClosed = true;      // C–A conducting
                    comp.SwitchClosedB = false;
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 125.0;
                    comp.SwitchRatedCurrentA = 3.0;
                    comp.SwitchContactROhm = 0.01;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-TOGGLE";
                    break;
                case "sw-onoffon":
                    // Three-position with a real center OFF — it
                    // ships OFF (both throws open).
                    comp.SwitchPositions = 3;
                    comp.SwitchPosition = 1;
                    comp.SwitchPositionDesired = 1;
                    comp.SwitchClosed = false;
                    comp.SwitchClosedB = false;
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 125.0;
                    comp.SwitchRatedCurrentA = 3.0;
                    comp.SwitchContactROhm = 0.01;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-TOGGLE";
                    break;
                case "sw-mom3":
                    // Spring-return: momentary on either throw,
                    // release snaps back to the center (OFF).
                    comp.SwitchPositions = 3;
                    comp.SwitchPosition = 1;
                    comp.SwitchPositionDesired = 1;
                    comp.SwitchClosed = false;
                    comp.SwitchClosedB = false;
                    comp.SwitchMomentary = true;
                    comp.SwitchRatedVoltageV = 125.0;
                    comp.SwitchRatedCurrentA = 3.0;
                    comp.SwitchContactROhm = 0.01;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-TOGGLE";
                    break;
                case "sw-micro":
                    // Snap-action lever switch: fast bounce, the
                    // SWITCH_PUSH_MICRO PcbLib body (SW_MICROSWITCH).
                    comp.SwitchPositions = 2;
                    comp.SwitchPosition = 0;
                    comp.SwitchPositionDesired = 0;
                    comp.SwitchClosed = true;
                    comp.SwitchClosedB = false;
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 125.0;
                    comp.SwitchRatedCurrentA = 3.0;
                    comp.SwitchContactROhm = 0.05;
                    comp.SwitchBounceMs = 2.0;
                    comp.Model3D = "SW-MICRO";
                    break;
                case "sw-pushlock":
                    // Push-push latch (pen style) — signal class,
                    // the tact button look (SW-TACT body).
                    comp.SwitchMomentary = false;
                    comp.SwitchRatedVoltageV = 12.0;
                    comp.SwitchRatedCurrentA = 0.05;
                    comp.SwitchContactROhm = 0.05;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-TACT";
                    break;
            }
        }

        /// <summary>Run-14 protection-family defaults: the MOV/PTC/
        /// NTC datasheet numbers the physics reads, set per part id
        /// (called unconditionally like ApplyDiodeDefaults; only
        /// the five run-14 ids match). MOV bodies: no disc-varistor
        /// mesh exists in the census — Model3D stays null and the
        /// renderer falls back (documented in
        /// docs/power-lab-protection.md); PTC/NTC reuse the baked
        /// DO-201 / DO-35 envelopes with a note.</summary>
        private static void ApplyProtectionDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null) return;
            switch (part.Id)
            {
                case "mov-14d471k":
                    // No disc-varistor mesh exists in the model census;
                    // leave Model3D null and use the renderer fallback.
                    comp.Model3D = null;
                    // Bourns MOV-14D471K: 14 mm disc, 300 VAC /
                    // 385 VDC continuous, 470 V @ 1 mA (423–517),
                    // 775 V clamp @ 50 A (8/20 µs), 4500 A surge,
                    // 125 J, Pw 0.6 W, 430 pF, IR ≤ 50 µA @ 83 %.
                    // α = ln(50/0.001)/ln(775/470) — two-point fit
                    // through the datasheet's V1mA and clamp rows.
                    comp.VaristorVRef = 470.0;
                    comp.VaristorIRef = 1e-3;
                    comp.VaristorAlpha = 21.633917270782096;
                    comp.VaristorLeakA = 50e-6;
                    comp.VaristorCjF = 430e-12;
                    comp.RatedPowerW = 0.6;
                    break;
                case "mov-07d201k":
                    // Keep the census contract: no MOV-DISC7 body is
                    // registered, so the renderer uses its fallback.
                    comp.Model3D = null;
                    // Bourns MOV-07D201K: 7 mm disc, 130 VAC /
                    // 170 VDC, 200 V @ 1 mA (185–225), 340 V clamp
                    // @ 10 A, 1200 A surge, 13 J, Pw 0.25 W,
                    // 300 pF. α = ln(10/0.001)/ln(340/200).
                    comp.VaristorVRef = 200.0;
                    comp.VaristorIRef = 1e-3;
                    comp.VaristorAlpha = 17.357425567786187;
                    comp.VaristorLeakA = 50e-6;
                    comp.VaristorCjF = 300e-12;
                    comp.RatedPowerW = 0.25;
                    break;
                case "ptc-mf-r050":
                    // Bourns MF-R050: Ihold 0.50 A / Itrip 1.00 A,
                    // R25 0.41–1.17 Ω (mid 0.79), Vmax 60 V, Imax
                    // 40 A. Knee calibrated against the engine's
                    // 60 °C/W self-heat: Ihold settles ≈36 °C
                    // (below Ts, holds), the 1 V trip fixture
                    // settles ≈64 °C (above Ts, limited to ~0.64 A
                    // — the PTC's current-limiting equilibrium).
                    // k ≈ 0.184/°C ≈ one decade per 12.5 °C above
                    // Ts (polymer curve shape; the datasheet graph
                    // is not tabulated). RatedPowerW 0: the thermal
                    // trip IS the protection — a PTC never burns,
                    // it opens.
                    comp.ResThermMode = 2;
                    comp.ResPtcTsC = 60.0;
                    comp.ResPtcK = 0.184;
                    comp.RatedPowerW = 0.0;
                    comp.Model3D = "DIODE-DO201";
                    break;
                case "ptc-mf-r110":
                    // Bourns MF-R110: Ihold 1.10 A / Itrip 2.20 A,
                    // R25 0.10–0.27 Ω (mid 0.185), Vmax 30 V,
                    // Imax 40 A — same polymer law, same knee.
                    comp.ResThermMode = 2;
                    comp.ResPtcTsC = 60.0;
                    comp.ResPtcK = 0.184;
                    comp.RatedPowerW = 0.0;
                    comp.Model3D = "DIODE-DO201";
                    break;
                case "ntc-ntcle100e3103":
                    // Vishay NTCLE100E3103: R25 = 10 kΩ ±5 %,
                    // B25/85 = 3977 K ±0.75 % — the published R/T
                    // table (32.55 k @ 0 °C, 3.605 k @ 50 °C,
                    // 1070 Ω @ 85 °C) is the beta model's anchor
                    // (it reproduces 85 °C exactly, −1.2 % at
                    // 50 °C — the documented beta-vs-table gap).
                    // Ptot 0.5 W, −40…+125 °C, radial bead on the
                    // DO-35 envelope.
                    comp.ResThermMode = 1;
                    comp.ResThermB = 3977.0;
                    comp.RatedPowerW = 0.5;
                    comp.Model3D = "DIODE-DO35";
                    break;
            }
        }

        /// <summary>Round-65: transistor family defaults — the
        /// datasheet behaviour per exact part number. BJT: Is from
        /// the Vbe(on) point (Is = Ic·exp(−Vbe/Vt)), BetaHfe from
        /// the hFE table midpoint, VA/BVceo/Cje/Cjc from the
        /// published model where one exists (onsemi 2N3904-family
        /// SPICE census), ratings from the headline table.
        /// MOSFET: Vth typ; Kp fitted to Rds(on) at the datasheet
        /// Vgs (Kp ≈ 1/(Rds(on)·(Vgs−Vth)) deep-triode); Cgd ≈
        /// Crss, Cgs ≈ Ciss−Crss, Cbd ≈ Coss−Crss; BVdss and Pd
        /// from the headline table. Legacy npn/pnp keep the live
        /// BetaHfe=100 panel default (only the package lands);
        /// nmos/pmos keep the generic field defaults.</summary>
        private static void ApplyTransistorDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsTransistor)
                return;
            switch (part.Id)
            {
                // ---------------- BJT exact parts ----------------
                case "q-2n3904":
                    comp.BjtIsA = 6.5e-15; comp.BetaHfe = 200.0;
                    comp.BjtEarlyV = 74.0; comp.BjtVceoV = 40.0;
                    comp.BjtCjeF = 4.5e-12; comp.BjtCjcF = 3.9e-12;
                    comp.BjtTauF = 3e-10; comp.BjtTauR = 6e-10;
                    comp.BjtRbOhm = 40.0; comp.BjtRcOhm = 0.7;
                    comp.BjtReOhm = 0.15; comp.BjtIkfA = 0.15;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.625; comp.Model3D = "TO92";
                    break;
                case "q-2n3906":
                    comp.BjtIsA = 2.5e-15; comp.BetaHfe = 180.0;
                    comp.BjtEarlyV = 40.0; comp.BjtVceoV = 40.0;
                    comp.BjtCjeF = 5e-12; comp.BjtCjcF = 4e-12;
                    comp.BjtTauF = 3e-10; comp.BjtTauR = 6e-10;
                    comp.BjtRbOhm = 40.0; comp.BjtRcOhm = 0.7;
                    comp.BjtReOhm = 0.15; comp.BjtIkfA = 0.15;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.625; comp.Model3D = "TO92";
                    break;
                case "q-bc547":
                    comp.BjtIsA = 1.6e-14; comp.BetaHfe = 250.0;
                    comp.BjtEarlyV = 50.0; comp.BjtVceoV = 45.0;
                    comp.BjtCjeF = 3e-12; comp.BjtCjcF = 2.5e-12;
                    comp.BjtTauF = 4.5e-10; comp.BjtTauR = 9e-10;
                    comp.BjtRbOhm = 25.0; comp.BjtRcOhm = 0.5;
                    comp.BjtReOhm = 0.1; comp.BjtIkfA = 0.05;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.5; comp.Model3D = "TO92";
                    break;
                case "q-bc557":
                    comp.BjtIsA = 1.6e-14; comp.BetaHfe = 220.0;
                    comp.BjtEarlyV = 50.0; comp.BjtVceoV = 45.0;
                    comp.BjtCjeF = 3e-12; comp.BjtCjcF = 2.5e-12;
                    comp.BjtTauF = 4.5e-10; comp.BjtTauR = 9e-10;
                    comp.BjtRbOhm = 25.0; comp.BjtRcOhm = 0.5;
                    comp.BjtReOhm = 0.1; comp.BjtIkfA = 0.05;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.5; comp.Model3D = "TO92";
                    break;
                case "q-bc337":
                    comp.BjtIsA = 9e-15; comp.BetaHfe = 250.0;
                    comp.BjtEarlyV = 100.0; comp.BjtVceoV = 50.0;
                    comp.BjtCjeF = 8e-12; comp.BjtCjcF = 6e-12;
                    comp.BjtTauF = 6e-10; comp.BjtTauR = 1.2e-9;
                    comp.BjtRbOhm = 20.0; comp.BjtRcOhm = 0.3;
                    comp.BjtReOhm = 0.1; comp.BjtIkfA = 0.1;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.625; comp.Model3D = "TO92";
                    break;
                case "q-bc327":
                    comp.BjtIsA = 9e-15; comp.BetaHfe = 250.0;
                    comp.BjtEarlyV = 100.0; comp.BjtVceoV = 50.0;
                    comp.BjtCjeF = 8e-12; comp.BjtCjcF = 6e-12;
                    comp.BjtTauF = 6e-10; comp.BjtTauR = 1.2e-9;
                    comp.BjtRbOhm = 20.0; comp.BjtRcOhm = 0.3;
                    comp.BjtReOhm = 0.1; comp.BjtIkfA = 0.1;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.625; comp.Model3D = "TO92";
                    break;
                case "q-2n2222":
                    comp.BjtIsA = 1.4e-15; comp.BetaHfe = 180.0;
                    comp.BjtEarlyV = 50.0; comp.BjtVceoV = 40.0;
                    comp.BjtCjeF = 8e-12; comp.BjtCjcF = 6e-12;
                    comp.BjtTauF = 4e-10; comp.BjtTauR = 8e-10;
                    comp.BjtRbOhm = 30.0; comp.BjtRcOhm = 0.5;
                    comp.BjtReOhm = 0.1; comp.BjtIkfA = 0.2;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.5; comp.Model3D = "TO92";
                    break;
                case "q-2n2907":
                    comp.BjtIsA = 1e-14; comp.BetaHfe = 180.0;
                    comp.BjtEarlyV = 50.0; comp.BjtVceoV = 60.0;
                    comp.BjtCjeF = 8e-12; comp.BjtCjcF = 6e-12;
                    comp.BjtTauF = 6e-10; comp.BjtTauR = 1.2e-9;
                    comp.BjtRbOhm = 20.0; comp.BjtRcOhm = 0.3;
                    comp.BjtReOhm = 0.1; comp.BjtIkfA = 0.1;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 200.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 0.625; comp.Model3D = "TO92";
                    break;
                case "q-tip31c":
                    comp.BjtIsA = 2e-17; comp.BetaHfe = 35.0;
                    comp.BjtEarlyV = 100.0; comp.BjtVceoV = 100.0;
                    comp.BjtCjeF = 200e-12; comp.BjtCjcF = 150e-12;
                    comp.BjtTauF = 5e-8; comp.BjtTauR = 1e-7;
                    comp.BjtRbOhm = 3.0; comp.BjtRcOhm = 0.1;
                    comp.BjtReOhm = 0.05; comp.BjtIkfA = 3.0;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 3.125; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 40.0; comp.Model3D = "TO220";
                    break;
                case "q-tip32c":
                    comp.BjtIsA = 2e-17; comp.BetaHfe = 35.0;
                    comp.BjtEarlyV = 100.0; comp.BjtVceoV = 100.0;
                    comp.BjtCjeF = 200e-12; comp.BjtCjcF = 150e-12;
                    comp.BjtTauF = 5e-8; comp.BjtTauR = 1e-7;
                    comp.BjtRbOhm = 3.0; comp.BjtRcOhm = 0.1;
                    comp.BjtReOhm = 0.05; comp.BjtIkfA = 3.0;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 3.125; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 40.0; comp.Model3D = "TO220";
                    break;
                case "q-tip120":
                    // Darlington: one Ebers-Moll junction pair with
                    // the compound gain and an Is fitted so the
                    // terminal Vbe reads the two-junction ~1.27 V
                    // at 20 mA (datasheet Vbe(on) family).
                    comp.BjtIsA = 1e-23; comp.BetaHfe = 1000.0;
                    comp.BjtEarlyV = 100.0; comp.BjtVceoV = 60.0;
                    comp.BjtCjeF = 300e-12; comp.BjtCjcF = 200e-12;
                    comp.BjtTauF = 4e-8; comp.BjtTauR = 8e-8;
                    comp.BjtRbOhm = 5.0; comp.BjtRcOhm = 0.05;
                    comp.BjtReOhm = 0.02; comp.BjtIkfA = 2.0;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 62.5; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 65.0; comp.Model3D = "TO220";
                    break;
                case "q-bd139":
                    comp.BjtIsA = 8e-16; comp.BetaHfe = 60.0;
                    comp.BjtEarlyV = 100.0; comp.BjtVceoV = 80.0;
                    comp.BjtCjeF = 60e-12; comp.BjtCjcF = 45e-12;
                    comp.BjtTauF = 2e-8; comp.BjtTauR = 4e-8;
                    comp.BjtRbOhm = 5.0; comp.BjtRcOhm = 0.2;
                    comp.BjtReOhm = 0.05; comp.BjtIkfA = 1.0;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 10.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 12.5; comp.Model3D = "TO126";
                    break;
                case "q-bd140":
                    comp.BjtIsA = 8e-16; comp.BetaHfe = 60.0;
                    comp.BjtEarlyV = 100.0; comp.BjtVceoV = 80.0;
                    comp.BjtCjeF = 60e-12; comp.BjtCjcF = 45e-12;
                    comp.BjtTauF = 2e-8; comp.BjtTauR = 4e-8;
                    comp.BjtRbOhm = 5.0; comp.BjtRcOhm = 0.2;
                    comp.BjtReOhm = 0.05; comp.BjtIkfA = 1.0;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 10.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 12.5; comp.Model3D = "TO126";
                    break;
                case "q-2n3055":
                    comp.BjtIsA = 5e-13; comp.BetaHfe = 20.0;
                    comp.BjtEarlyV = 40.0; comp.BjtVceoV = 60.0;
                    comp.BjtCjeF = 500e-12; comp.BjtCjcF = 300e-12;
                    comp.BjtTauF = 3e-8; comp.BjtTauR = 6e-8;
                    comp.BjtRbOhm = 1.0; comp.BjtRcOhm = 0.03;
                    comp.BjtReOhm = 0.005; comp.BjtIkfA = 4.0;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 1.5; comp.BjtTjMaxC = 200.0;
                    comp.RatedPowerW = 115.0; comp.Model3D = "TO220";
                    break;
                case "q-mje13005":
                    comp.BjtIsA = 8e-14; comp.BetaHfe = 15.0;
                    comp.BjtEarlyV = 60.0; comp.BjtVceoV = 400.0;
                    comp.BjtCjeF = 220e-12; comp.BjtCjcF = 90e-12;
                    comp.BjtTauF = 1.2e-7; comp.BjtTauR = 2e-7;
                    comp.BjtRbOhm = 2.0; comp.BjtRcOhm = 0.08;
                    comp.BjtReOhm = 0.01; comp.BjtIkfA = 1.0;
                    comp.BjtBetaTcPerC = 0.005;
                    comp.BjtRthCW = 8.0; comp.BjtTjMaxC = 150.0;
                    comp.RatedPowerW = 75.0; comp.Model3D = "TO220";
                    break;
                case "m-irlz34n":
                    comp.MosVth = 1.6; comp.MosKp = 8.5;
                    comp.MosCgsF = 700e-12; comp.MosCgdF = 60e-12;
                    comp.MosCbdF = 400e-12; comp.MosBodyIs = 1e-11;
                    comp.MosBodyBv = 30.0; comp.MosRthCW = 2.5;
                    comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 36.0;
                    comp.Model3D = "TO220";
                    break;
                // ---------------- MOSFET exact parts ----------------
                case "m-2n7000":
                    comp.MosVth = 2.1; comp.MosKp = 0.10576;
                    comp.MosLambda = 0.005;
                    comp.MosCgsF = 45e-12; comp.MosCgdF = 5e-12;
                    comp.MosCbdF = 20e-12; comp.MosBodyIs = 1e-12;
                    comp.MosBodyBv = 60.0;
                    comp.MosTheta = 0.015; comp.MosRdOhm = 0.25;
                    comp.MosRsOhm = 0.25; comp.MosVcV = 3.0;
                    comp.MosRthCW = 357.0; comp.MosTjMaxC = 150.0;
                    comp.RatedPowerW = 0.35;
                    comp.Model3D = "TO92";
                    break;
                case "m-ao3400":
                    comp.MosVth = 0.9; comp.MosKp = 33.66;
                    comp.MosLambda = 0.002;
                    comp.MosCgsF = 580e-12; comp.MosCgdF = 110e-12;
                    comp.MosCbdF = 470e-12; comp.MosBodyIs = 1e-12;
                    comp.MosBodyBv = 30.0;
                    comp.MosTheta = 0.03; comp.MosRdOhm = 0.0028;
                    comp.MosRsOhm = 0.0028; comp.MosVcV = 1.9;
                    comp.MosRthCW = 125.0; comp.MosTjMaxC = 150.0;
                    comp.RatedPowerW = 1.0;
                    comp.Model3D = "SOT23";
                    break;
                case "m-irfz44n":
                    comp.MosVth = 3.0; comp.MosKp = 38.57;
                    comp.MosCgsF = 1390e-12; comp.MosCgdF = 80e-12;
                    comp.MosCbdF = 820e-12; comp.MosBodyIs = 1e-11;
                    comp.MosBodyBv = 55.0;
                    comp.MosTheta = 0.04; comp.MosRdOhm = 0.00175;
                    comp.MosRsOhm = 0.00175; comp.MosVcV = 2.8;
                    comp.MosRthCW = 62.5; comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 50.0;
                    comp.Model3D = "TO220";
                    break;
                case "m-irlz44n":
                    comp.MosVth = 1.35; comp.MosKp = 11.0;
                    comp.MosCgsF = 1390e-12; comp.MosCgdF = 80e-12;
                    comp.MosCbdF = 820e-12; comp.MosBodyIs = 1e-11;
                    comp.MosBodyBv = 55.0; comp.MosRthCW = 2.5; comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 50.0;
                    comp.Model3D = "TO220";
                    break;
                case "m-irf540n":
                    comp.MosVth = 3.5; comp.MosKp = 3.50;
                    comp.MosCgsF = 1770e-12; comp.MosCgdF = 180e-12;
                    comp.MosCbdF = 720e-12; comp.MosBodyIs = 1e-11;
                    comp.MosBodyBv = 100.0; comp.MosRthCW = 1.25; comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 100.0;
                    comp.Model3D = "TO220";
                    break;
                case "m-irl540n":
                    comp.MosVth = 1.35; comp.MosKp = 6.23;
                    comp.MosCgsF = 1770e-12; comp.MosCgdF = 180e-12;
                    comp.MosCbdF = 720e-12; comp.MosBodyIs = 1e-11;
                    comp.MosBodyBv = 55.0; comp.MosRthCW = 1.25; comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 100.0;
                    comp.Model3D = "TO220";
                    break;
                case "m-irf3205":
                    comp.MosVth = 3.0; comp.MosKp = 17.9;
                    comp.MosCgsF = 2800e-12; comp.MosCgdF = 300e-12;
                    comp.MosCbdF = 1100e-12; comp.MosBodyIs = 1e-10;
                    comp.MosBodyBv = 55.0; comp.MosRthCW = 0.625; comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 200.0;
                    comp.Model3D = "TO220";
                    break;
                case "m-ao3401":
                    comp.MosVth = 0.9; comp.MosKp = 15.71;
                    comp.MosLambda = 0.002;
                    comp.MosCgsF = 470e-12; comp.MosCgdF = 90e-12;
                    comp.MosCbdF = 380e-12; comp.MosBodyIs = 1e-12;
                    comp.MosBodyBv = 30.0;
                    comp.MosTheta = 0.03; comp.MosRdOhm = 0.006;
                    comp.MosRsOhm = 0.006; comp.MosVcV = 1.9;
                    comp.MosRthCW = 139.0; comp.MosTjMaxC = 150.0;
                    comp.RatedPowerW = 0.9;
                    comp.Model3D = "SOT23";
                    break;
                case "m-irf4905":
                    comp.MosVth = 3.0; comp.MosKp = 1.93;
                    comp.MosCgsF = 1600e-12; comp.MosCgdF = 120e-12;
                    comp.MosCbdF = 880e-12; comp.MosBodyIs = 1e-11;
                    comp.MosBodyBv = 55.0; comp.MosRthCW = 1.667; comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 75.0;
                    comp.Model3D = "TO220";
                    break;
                case "m-irf9530n":
                    comp.MosVth = 3.5; comp.MosKp = 1.32;
                    comp.MosCgsF = 1400e-12; comp.MosCgdF = 160e-12;
                    comp.MosCbdF = 840e-12; comp.MosBodyIs = 1e-11;
                    comp.MosBodyBv = 100.0; comp.MosRthCW = 1.667; comp.MosTjMaxC = 175.0;
                    comp.RatedPowerW = 75.0;
                    comp.Model3D = "TO220";
                    break;
                // ---------------- legacy generic parts ----------------
                case "npn":
                case "pnp":
                    comp.Model3D = "TO92";
                    break;
                case "nmos":
                case "pmos":
                    comp.Model3D = "TO220";
                    break;
            }
        }

        /// <summary>Round-66 IGBT defaults (IRGB20B60PD1-class:
        /// 600 V / 40 A / 215 W, VCE(on) typ 2.05 V @ 15 V/13 A,
        /// Qg 68 nC, Coes 95 pF, |VGE| ±20 V). kp is fitted on
        /// the curve point (the engine's channel law); the generic
        /// "igbt" keeps the same law with no exact part.</summary>
        /// <summary>Round-67 op-amp datasheet defaults (typ values
        /// at 25 C, RL=2k-10k): gain, GBW, slew, saturation drops,
        /// output/input resistance, bias + quiescent currents,
        /// common-mode drops and the supply window. The supply
        /// pins are real — the engine collapses an unpowered part.</summary>
        private static void ApplyOpampDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsOpamp)
                return;
            switch (part.Id)
            {
                case "ua741":
                case "opamp":
                    comp.OpGainAol = 200000.0; comp.OpGbxHz = 1.0e6;
                    comp.OpSlewVUs = 0.5;
                    comp.OpSatHiDropV = 2.5; comp.OpSatLoDropV = 2.5;
                    comp.OpRoOhm = 75.0; comp.OpRinOhm = 2.0e6;
                    comp.OpIbiasA = 80e-9; comp.OpIqA = 1.7e-3;
                    comp.OpMinSupplyV = 10.0; comp.OpMaxSupplyV = 36.0;
                    comp.OpCmHiDropV = 3.0; comp.OpCmLoDropV = 3.0;
                    comp.OpVosV = 2e-3; comp.OpOpenCollector = false;
                    break;
                case "lm358":
                    comp.OpGainAol = 100000.0; comp.OpGbxHz = 1.0e6;
                    comp.OpSlewVUs = 0.3;
                    comp.OpSatHiDropV = 1.5; comp.OpSatLoDropV = 0.02;
                    comp.OpRoOhm = 75.0; comp.OpRinOhm = 1.0e6;
                    comp.OpIbiasA = 45e-9; comp.OpIqA = 0.5e-3;
                    comp.OpMinSupplyV = 3.0; comp.OpMaxSupplyV = 32.0;
                    comp.OpCmHiDropV = 1.5; comp.OpCmLoDropV = 0.0;
                    comp.OpVosV = 2e-3; comp.OpOpenCollector = false;
                    break;
                case "ne5532":
                    comp.OpGainAol = 100000.0; comp.OpGbxHz = 10.0e6;
                    comp.OpSlewVUs = 9.0;
                    comp.OpSatHiDropV = 2.0; comp.OpSatLoDropV = 2.0;
                    comp.OpRoOhm = 50.0; comp.OpRinOhm = 15.0e6;
                    comp.OpIbiasA = 200e-9; comp.OpIqA = 4.0e-3;
                    comp.OpMinSupplyV = 10.0; comp.OpMaxSupplyV = 44.0;
                    comp.OpCmHiDropV = 3.0; comp.OpCmLoDropV = 3.0;
                    comp.OpVosV = 0.5e-3; comp.OpOpenCollector = false;
                    break;
                case "tl072":
                    comp.OpGainAol = 100000.0; comp.OpGbxHz = 3.0e6;
                    comp.OpSlewVUs = 13.0;
                    comp.OpSatHiDropV = 1.5; comp.OpSatLoDropV = 1.5;
                    comp.OpRoOhm = 75.0; comp.OpRinOhm = 1.0e10;
                    comp.OpIbiasA = 65e-12; comp.OpIqA = 1.4e-3;
                    comp.OpMinSupplyV = 7.0; comp.OpMaxSupplyV = 36.0;
                    comp.OpCmHiDropV = 3.0; comp.OpCmLoDropV = 3.0;
                    comp.OpVosV = 3e-3; comp.OpOpenCollector = false;
                    break;
                case "op07":
                    // TI OP07C datasheet typ: Aol 200k (106 dB),
                    // GBW 0.6 MHz, SR 0.3 V/us, Vos typ 75 uV
                    // (the precision talking point), swing to
                    // ~12 V on +-15 into 10k, supply 6..36 V.
                    comp.OpGainAol = 200000.0; comp.OpGbxHz = 0.6e6;
                    comp.OpSlewVUs = 0.3;
                    comp.OpSatHiDropV = 2.5; comp.OpSatLoDropV = 2.5;
                    comp.OpRoOhm = 75.0; comp.OpRinOhm = 2.0e6;
                    comp.OpIbiasA = 36e-9; comp.OpIqA = 1.8e-3;
                    comp.OpMinSupplyV = 6.0; comp.OpMaxSupplyV = 36.0;
                    comp.OpCmHiDropV = 1.5; comp.OpCmLoDropV = 1.5;
                    comp.OpVosV = 75e-6; comp.OpOpenCollector = false;
                    break;
                case "mcp6001":
                    // Microchip MCP6001 datasheet typ: 1 MHz GBW,
                    // SR 0.6 V/us, Iq 100 uA, RRIO over 1.8..6 V,
                    // Vos typ ~1 mV (max 4.5 mV), CMOS inputs.
                    comp.OpGainAol = 100000.0; comp.OpGbxHz = 1.0e6;
                    comp.OpSlewVUs = 0.6;
                    comp.OpSatHiDropV = 0.05; comp.OpSatLoDropV = 0.05;
                    comp.OpRoOhm = 200.0; comp.OpRinOhm = 1.0e12;
                    comp.OpIbiasA = 1e-12; comp.OpIqA = 100e-6;
                    comp.OpMinSupplyV = 1.8; comp.OpMaxSupplyV = 6.0;
                    comp.OpCmHiDropV = -0.2; comp.OpCmLoDropV = -0.2;
                    comp.OpVosV = 1e-3; comp.OpOpenCollector = false;
                    break;
                case "lm339":
                case "lm393":
                    // TI LM339/LM393 datasheet typ: open-collector
                    // comparator (the high state is an open
                    // circuit — StampOpamp pulls OpOpenCollector
                    // to 1 nS when the drive wants high), GBW
                    // 1.3 MHz, CM to both rails, Vce(sat) ~150 mV.
                    comp.OpGainAol = 200000.0; comp.OpGbxHz = 1.3e6;
                    comp.OpSlewVUs = 1.0;
                    comp.OpSatHiDropV = 0.1; comp.OpSatLoDropV = 0.12;
                    comp.OpRoOhm = 50.0; comp.OpRinOhm = 1.0e6;
                    comp.OpIbiasA = 25e-9;
                    comp.OpIqA = part.Id == "lm339" ? 0.8e-3 : 0.4e-3;
                    comp.OpMinSupplyV = 2.0; comp.OpMaxSupplyV = 36.0;
                    comp.OpCmHiDropV = 0.0; comp.OpCmLoDropV = 0.0;
                    comp.OpVosV = 2e-3; comp.OpOpenCollector = true;
                    break;
                case "opa2134":
                    // TI OPA2134 datasheet typ: FET-input audio
                    // op-amp, GBW 8 MHz, SR 20 V/us, class-AB
                    // output (2.5 V swing headroom is the honest
                    // number), Iq ~3 mA per amplifier.
                    comp.OpGainAol = 200000.0; comp.OpGbxHz = 8.0e6;
                    comp.OpSlewVUs = 20.0;
                    comp.OpSatHiDropV = 1.5; comp.OpSatLoDropV = 1.5;
                    comp.OpRoOhm = 40.0; comp.OpRinOhm = 1.0e10;
                    comp.OpIbiasA = 5e-12; comp.OpIqA = 3.0e-3;
                    comp.OpMinSupplyV = 10.0; comp.OpMaxSupplyV = 36.0;
                    comp.OpCmHiDropV = 2.5; comp.OpCmLoDropV = 2.5;
                    comp.OpVosV = 0.5e-3; comp.OpOpenCollector = false;
                    break;
                case "ca3140":
                    // RCA CA3140 datasheet typ: MOS-input BiFET
                    // classic, GBW 4.5 MHz, SR 9 V/us, Rin >1e12,
                    // Vos typ ~6 mV, supply 5..36 V.
                    comp.OpGainAol = 100000.0; comp.OpGbxHz = 4.5e6;
                    comp.OpSlewVUs = 9.0;
                    comp.OpSatHiDropV = 1.5; comp.OpSatLoDropV = 1.0;
                    comp.OpRoOhm = 75.0; comp.OpRinOhm = 1.0e12;
                    comp.OpIbiasA = 10e-12; comp.OpIqA = 4.0e-3;
                    comp.OpMinSupplyV = 5.0; comp.OpMaxSupplyV = 36.0;
                    comp.OpCmHiDropV = 3.0; comp.OpCmLoDropV = 3.0;
                    comp.OpVosV = 6e-3; comp.OpOpenCollector = false;
                    break;
            }
        }

        /// <summary>Round-69 transformer/choke catalog defaults:
        /// the frame values off each family's datasheet envelope
        /// (EI laminate VA frames, EE ferrite pulse/flyback
        /// frames, the CMC choke). Lm/Isat/Rc are the numbers the
        /// saturation and core-loss physics reads; VA, DCR and
        /// leakage follow the frame size.</summary>
                /// <summary>Round-71: datasheet-typ regulator fields at
        /// placement (the library row is the catalog; the sheet
        /// instance carries the editable copy).</summary>
        private static void ApplyRegDefaults(SchematicComponent comp,
            LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsReg) return;
            double vout = 5.0, vref = 1.25, iadj = 50e-6, imin = 0.0;
            double iq = 5e-3, isc = 0.23, ilim = 1.6, rseries = 0.30;
            double vdrop0 = 1.7, vdmax = 35.0, vinmax = 0.0;
            double rout = 0.009, rth = 50.0, tau = 8.0, tshut = 150.0;
            int tclass = 0; bool fold = true;
            double tc = 0.0;
            double fsw = 0.0, vfb = 0.0, vsat = 0.0;
            bool neg = false;
            double uvlo = 0.0, iqop = 0.0;
            double softms = 0.0, vsatls = 0.0, uvloHys = 0.0;
            double hiccupMs = 0.0, burstDuty = 0.0;
            double kiMult = 1.0; bool zeroAboveRef = false;
            bool sync = false;
            switch (part.Id)
            {
                // R84: each exact part also plants its package
                // Model3D (TO220/SOT223/SOT23/SOT235/DIP8/SOIC8/
                // SOIC16/TO92/MODULE) — the 3D preview's package
                // law reads it at compose time.
                case "lm7805":
                    comp.Model3D = "TO220";
                    vout = 5.0; tc = -0.8e-3; break;
                case "lm7809":
                    comp.Model3D = "TO220";
                    vout = 9.0; vdmax = 27.0; tc = -0.8e-3; break;
                case "lm7812":
                    comp.Model3D = "TO220";
                    vout = 12.0; vdmax = 27.0; tc = -0.8e-3; break;
                case "regulator":
                    comp.Model3D = "TO220";
                    vout = 5.0; isc = 0.30; ilim = 1.5; tc = -0.8e-3; break;
                case "lm317":
                    comp.Model3D = "TO220";
                    tclass = 1; imin = 3.5e-3; iq = 5e-3;
                    isc = 2.2; ilim = 2.2; vdrop0 = 1.9;
                    rseries = 0.35; vdmax = 40.0; fold = false;
                    rout = 0.013; break;
                case "regulator-adj":
                    comp.Model3D = "TO220";
                    tclass = 1; imin = 3.5e-3; isc = 2.2; ilim = 2.2;
                    vdrop0 = 1.9; rseries = 0.35; vdmax = 40.0;
                    fold = false; rout = 0.013; break;
                case "lm1117-3.3":
                case "lm1117-5.0":
                    comp.Model3D = "SOT223";
                    vout = part.Id == "lm1117-5.0" ? 5.0 : 3.3;
                    iq = 5e-3; isc = 0.80; ilim = 1.20;
                    vdrop0 = 1.00; rseries = 0.25;
                    vdmax = 40.0; rout = 0.019;
                    rth = 61.6; break;
                case "lm1117-adj":
                    comp.Model3D = "SOT223";
                    tclass = 1; imin = 1.7e-3; iq = 5e-3;
                    isc = 0.80; ilim = 1.20; vdrop0 = 1.00;
                    rseries = 0.25; vdmax = 40.0; fold = true;
                    rout = 0.019; rth = 61.6; break;
                case "ams1117-3.3":
                    comp.Model3D = "SOT223";
                    vout = 3.3; iq = 5e-3; isc = 0.90;
                    ilim = 1.10; vdrop0 = 0.95; rseries = 0.20;
                    vdmax = 15.0; vinmax = 15.0; rout = 0.020;
                    rth = 61.6; break;
                case "mcp1700-33":
                case "mcp1700-50":
                    comp.Model3D = "SOT23";
                    vout = part.Id == "mcp1700-50" ? 5.0 : 3.3;
                    iq = 1.6e-6; isc = 0.408; ilim = 0.30;
                    vdrop0 = 0.10; rseries = 0.30; vdmax = 6.0;
                    vinmax = 6.0; rout = 0.010; rth = 230.0;
                    tau = 3.0; break;
                case "lm2596-3.3":
                    comp.Model3D = "TO220";
                    tclass = 2; vout = 3.3; iq = 5e-3; iqop = 0.0175; isc = 4.5;
                    ilim = 4.5; vfb = 1.23; fsw = 150000.0;
                    vsat = 1.16; vdrop0 = 1.5; rseries = 0.39;
                    vdmax = 45.0; rout = 0.01; fold = false; break;
                case "lm2596-5.0":
                    comp.Model3D = "TO220";
                    tclass = 2; vout = 5.0; iq = 5e-3; iqop = 0.0175; isc = 4.5;
                    ilim = 4.5; vfb = 1.23; fsw = 150000.0;
                    vsat = 1.16; vdrop0 = 1.5; rseries = 0.39;
                    vdmax = 45.0; rout = 0.01; fold = false; break;
                case "lm2596-12":
                    comp.Model3D = "TO220";
                    tclass = 2; vout = 12.0; iq = 5e-3; iqop = 0.0175; isc = 4.5;
                    ilim = 4.5; vfb = 1.23; fsw = 150000.0;
                    vsat = 1.16; vdrop0 = 1.5; rseries = 0.39;
                    vdmax = 45.0; rout = 0.01; fold = false; break;
                case "lm2596-adj":
                    comp.Model3D = "TO220";
                    tclass = 2; vout = 1.23; vref = 1.23; iq = 5e-3;
                    iqop = 0.0175; isc = 4.5; ilim = 4.5; vfb = 1.23; fsw = 150000.0;
                    vsat = 1.16; vdrop0 = 1.5; rseries = 0.39;
                    vdmax = 45.0; rout = 0.01; fold = false; break;
                case "lm7806":
                    comp.Model3D = "TO220";
                    vout = 6.0; tc = -0.8e-3; break;
                case "lm7815":
                    comp.Model3D = "TO220";
                    vout = 15.0; tc = -0.8e-3; break;
                case "lm7824":
                    comp.Model3D = "TO220";
                    vout = 24.0; vdmax = 40.0; tc = -0.8e-3; break;
                case "ams1117-5.0":
                    comp.Model3D = "SOT223";
                    vout = 5.0; iq = 5e-3; isc = 0.90;
                    ilim = 1.10; vdrop0 = 0.95; rseries = 0.20;
                    vdmax = 15.0; vinmax = 15.0; rout = 0.020;
                    rth = 61.6; break;
                case "lm7905":
                    comp.Model3D = "TO220";
                    neg = true; vout = 5.0; tc = -0.8e-3; break;
                case "lm7912":
                    comp.Model3D = "TO220";
                    neg = true; vout = 12.0; tc = -0.8e-3; break;
                case "lm337":
                    comp.Model3D = "TO220";
                    tclass = 1; neg = true; imin = 3.5e-3; iq = 5e-3;
                    isc = 2.2; ilim = 2.2; vdrop0 = 1.9;
                    rseries = 0.35; vdmax = 40.0; fold = false;
                    rout = 0.013; break;
                case "lm2576-5.0":
                    comp.Model3D = "TO220";
                    tclass = 2; vout = 5.0; iq = 5e-3; iqop = 0.010;
                    isc = 4.5; ilim = 4.5; vfb = 1.23; fsw = 52000.0;
                    vsat = 1.4; vdrop0 = 1.5; rseries = 0.39;
                    vdmax = 40.0; rout = 0.01; fold = false; break;
                // R83: the family gaps the owner listed.
                case "lm2576-adj":
                    comp.Model3D = "TO220";
                    tclass = 2; vout = 1.23; vref = 1.23; iq = 5e-3;
                    iqop = 0.010; isc = 4.2; ilim = 4.2; vfb = 1.23;
                    fsw = 52000.0; vsat = 1.8; vdrop0 = 1.8;
                    rseries = 0.55; vdmax = 45.0; rout = 0.015;
                    fold = false; break;
                case "mc34063":
                    comp.Model3D = "DIP8";
                    tclass = 2; vout = 1.25; vref = 1.25; iq = 4e-3;
                    iqop = 0.010; isc = 1.6; ilim = 1.6; vfb = 1.25;
                    fsw = 40000.0; vsat = 1.5; vdrop0 = 1.8;
                    rseries = 0.7; vdmax = 40.0; rout = 0.02;
                    fold = false; break;
                case "lp2985-3.3":
                    comp.Model3D = "SOT235";
                    vout = 3.3; iq = 8.5e-4; isc = 0.30; ilim = 0.30;
                    vdrop0 = 0.28; rseries = 0.35; vdmax = 16.0;
                    vinmax = 16.0; rout = 0.03; rth = 220.0; break;
                case "tps5430":
                    comp.Model3D = "SOIC8";
                    tclass = 2; vout = 1.221; vref = 1.221; iq = 4e-3;
                    iqop = 0.010; isc = 5.0; ilim = 5.0; vfb = 1.221;
                    fsw = 500000.0; vsat = 0.33; uvlo = 5.3;
                    softms = 8.0; uvloHys = 0.33; hiccupMs = 16.0;
                    vdrop0 = 0.3; rseries = 0.11; vdmax = 36.0;
                    rout = 0.01; fold = false; break;
                case "mp1584":
                    comp.Model3D = "SOIC8";
                    tclass = 2; vout = 0.8; vref = 0.8; iq = 2e-3;
                    iqop = 0.004; isc = 3.8; ilim = 3.8; vfb = 0.8;
                    fsw = 1400000.0; vsat = 0.35; uvlo = 2.7;
                    softms = 2.0; sync = true; vsatls = 0.18;
                    burstDuty = 0.02; kiMult = 8.0;
                    vdrop0 = 0.35; rseries = 0.10; vdmax = 28.0;
                    rout = 0.01; fold = false; break;
                case "mt3608":
                    comp.Model3D = "SOT235";
                    tclass = 3; vout = 0.6; vref = 0.6; iq = 2.2e-3;
                    iqop = 2.2e-3; isc = 4.0; ilim = 4.0; vfb = 0.6;
                    fsw = 1200000.0; vsat = 0.24; uvlo = 2.0;
                    vdmax = 26.0; rout = 0.01; fold = false;
                    rth = 200.0; tshut = 155.0; softms = 4.0;
                    burstDuty = 0.02; kiMult = 4.0;
                    zeroAboveRef = true; break;
                case "xl6009":
                    comp.Model3D = "SOIC16";
                    tclass = 3; vout = 1.25; vref = 1.25; iq = 3.5e-3;
                    iqop = 0.004; isc = 4.0; ilim = 4.0; vfb = 1.25;
                    fsw = 400000.0; vsat = 0.45; uvlo = 2.5;
                    vdmax = 32.0; rout = 0.01; fold = false;
                    rth = 70.0; break;
                case "icl7660":
                    comp.Model3D = "DIP8";
                    tclass = 4; vout = 5.0; iq = 170e-6; isc = 0.15;
                    ilim = 0.15; vdrop0 = 0.0; rseries = 0.0;
                    vdmax = 10.5; rout = 55.0; rth = 110.0;
                    fold = false; break;
                case "tl431":
                    comp.Model3D = "TO92";
                    tclass = 7; vout = 2.495; vref = 2.495; iq = 4e-6;
                    isc = 0.10; ilim = 0.10; vdrop0 = 0.0;
                    rseries = 0.0; vdmax = 37.0; rout = 0.25;
                    rth = 250.0; fold = false; break;
                case "b0505s-1w":
                    comp.Model3D = "MODULE";
                    tclass = 8; vout = 5.0; iq = 0.02; isc = 0.25;
                    ilim = 0.25; vdrop0 = 0.0; rseries = 0.0;
                    vdmax = 9.0; uvlo = 4.0; rout = 0.8;
                    rth = 60.0; tau = 15.0; fold = false; break;
                case "acdc-flyback-12":
                    comp.Model3D = "MODULE";
                    tclass = 9; vout = 12.0; iq = 5e-3;
                    isc = 1.0; ilim = 1.0; vdrop0 = 0.0;
                    rseries = 0.0; vdmax = 430.0; rout = 0.5;
                    softms = 30.0; rth = 35.0; fold = false; break;
                case "uc3843-fly":
                    comp.Model3D = "DIP8";
                    // Round-76: flyback controller. RegIlimitA is
                    // the CS-pin threshold in VOLTS for class 10.
                    tclass = 10; vout = 2.5; vref = 2.5; iq = 15e-3;
                    isc = 0.9; ilim = 0.9; vfb = 2.5;
                    comp.RegCsSenseOhm = 0.1;
                    fsw = 65000.0; uvlo = 8.5; uvloHys = 0.9;
                    softms = 4.0;
                    vdmax = 30.0; rout = 0.01; rth = 90.0;
                    fold = false; break;
                default:
                    break;
            }
            comp.RegTopologyClass = tclass;
            comp.RegVoutV = vout; comp.RegVrefV = vref;
            comp.RegVoutTcV = tc;
            comp.RegIadjA = iadj; comp.RegIminLoadA = imin;
            comp.RegIqA = iq; comp.RegIscFloorA = isc;
            comp.RegIlimitA = ilim; comp.RegFoldback = fold;
            comp.RegRoutOhm = rout; comp.RegRseriesOhm = rseries;
            comp.RegVdrop0V = vdrop0; comp.RegVdmaxV = vdmax;
            comp.RegVinAbsMaxV = vinmax;
            comp.RegTshutdownC = tshut; comp.RegTstartC = tshut - 20.0;
            comp.RegMaxTempC = tshut + 25.0;
            comp.RegRthJA = rth; comp.RegTauS = tau;
            comp.RegFswHz = fsw; comp.RegVfbV = vfb;
            comp.RegVsatV = vsat;
            comp.RegNegative = neg;
            comp.RegVuvloV = uvlo; comp.RegIqOpA = iqop;
            comp.RegUvloHysV = uvloHys;
            comp.RegHiccupOffMs = hiccupMs; comp.RegBurstDuty = burstDuty;
            comp.RegKiMult = kiMult; comp.RegZeroAboveRef = zeroAboveRef;
            comp.RegSoftMs = softms; comp.RegSync = sync;
            comp.RegVsatLsV = vsatls;
        }

        /// <summary>R83.2 (dead-defaults fix): the non-regulator
        /// family cases below were planted inside
        /// ApplyRegDefaults' switch, behind its `!comp.IsReg`
        /// early return — relays, headers, the multiturn
        /// trimmer, the 4-pin tact, the optos and the new
        /// inductors shipped with IsRelay / IsHeader / IsPot3
        /// never set, so every engine intercept keyed on
        /// those flags stayed dark (self-test RG-U/V/W/Y all
        /// read ~0 V while compiling clean). Extracted
        /// verbatim; this applier has no family guard.</summary>
        private static void ApplyFamilyDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null) return;
            switch (part.Id)
            {
                // ---- relays (K) ----
                case "relay-srd-5v":
                    comp.IsRelay = true;
                    comp.RelayCoilROhm = 70.0; comp.RelayCoilH = 0.045;
                    comp.RelayPullInA = 0.0536; comp.RelayHoldA = 0.015;
                    comp.RelayDropOutA = 0.0071;
                    comp.RelayContactROhm = 0.10;
                    comp.RelayBounceS = 0.005;
                    // the burn law judges every Comp-tagged ElR
                    // against RatedPowerW: the coil's own 0.36 W
                    // working dissipation must clear the 0.5 W
                    // rating or a held relay cooks itself in
                    // ~15 ms (RG-U1: burned=True at 5 V).
                    comp.RatedPowerW = 0.5;
                    // Round-86: the coil body's own thermal law --
                    // the generic 130/prL film law put a held coil
                    // at ~118 C; a real SRD coil rises ~45 K.
                    comp.ResRthCW = 55.0;
                    comp.ResMaxTempC = 130.0;
                    comp.Model3D = "RELAY-SRD"; break;
                case "relay-g5le-12v":
                    comp.IsRelay = true;
                    comp.RelayCoilROhm = 480.0; comp.RelayCoilH = 0.12;
                    comp.RelayPullInA = 0.0188; comp.RelayHoldA = 0.005;
                    comp.RelayDropOutA = 0.0024;
                    comp.RelayContactROhm = 0.05;
                    comp.RelayBounceS = 0.004;
                    comp.RatedPowerW = 0.45;   // coil 0.30 W nominal
                    comp.ResRthCW = 60.0;      // Round-86: coil body law (see SRD)
                    comp.ResMaxTempC = 130.0;
                    comp.Model3D = "RELAY-G5L"; break;
                // ---- headers / terminal blocks ----
                case "hdr-1x04":
                case "hdr-1x08":
                case "hdr-2x08":
                case "hdr-term3":
                    comp.IsHeader = true;
                    comp.Model3D = "HDR-BLK"; break;
                // ---- the 4-pin tact ----
                case "sw-tact4":
                    comp.SwitchMomentary = true;
                    comp.SwitchRatedVoltageV = 12.0;
                    comp.SwitchRatedCurrentA = 0.05;
                    comp.SwitchContactROhm = 0.05;
                    comp.SwitchBounceMs = 5.0;
                    comp.Model3D = "SW-TACT"; break;
                // ---- the multiturn trimmer ----
                case "trim-mt10k":
                    comp.IsPot3 = true;
                    comp.Model3D = "TRIM-MT"; break;
                // ---- the opto family ----
                case "pc817-opto":
                    comp.Model3D = "DIP6-OPTO"; break;
                case "opto-4n35":
                    comp.OptoCtr = 0.5;
                    comp.Model3D = "DIP6-OPTO"; break;
                case "opto-6n137":
                    comp.OptoCtr = 3.0;
                    comp.Model3D = "DIP6-OPTO"; break;
                // ---- the inductor families (final-form params —
                // the family tables in PowerLabInductorModels carry
                // the same numbers for the panel) ----
                case "ind-drum-100u":
                    comp.Model3D = "L6-8-3";
                    comp.IndDcrOhm = 0.060; comp.IndIsatA = 3.0;
                    comp.IndIratedA = 3.0; comp.IndCpF = 8e-12;
                    comp.RatedPowerW = 0.9; break;
                case "ind-tor-33u":
                    comp.Model3D = "TOR-IRON-13";
                    comp.IndDcrOhm = 0.025; comp.IndIsatA = 8.0;
                    comp.IndIratedA = 8.0; comp.IndCpF = 25e-12;
                    comp.RatedPowerW = 2.4; break;
                case "ind-air-10u":
                    comp.Model3D = "AIR-DIL-5";
                    comp.IndDcrOhm = 0.040; comp.IndIsatA = 0.0;
                    comp.IndIratedA = 5.0; comp.IndCpF = 5e-12;
                    comp.RatedPowerW = 1.2; break;
            }
        }
private static void ApplyXfmrDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsXfmr)
                return;
            switch (part.Id)
            {
                case "transformer":
                    comp.XfRatioN = 1.0; comp.XfLmH = 0.01;
                    comp.XfIsatA = 1.0;
                    comp.XfR1Ohm = 2.0; comp.XfR2Ohm = 2.0;
                    comp.XfLlk1H = 100e-6; comp.XfRcOhm = 100000.0;
                    comp.XfCp1F = 50e-12; comp.XfCp2F = 50e-12;
                    comp.XfVratedV = 230.0;
                    comp.XfRthCW = 30.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EI48";
                    comp.XfNp = 100.0; comp.XfNs = 100.0;
                    break;
                case "tx-ei30-2va":
                    comp.XfRatioN = 12.0 / 230.0; comp.XfLmH = 1.8;
                    comp.XfIsatA = 0.30;
                    comp.XfR1Ohm = 260.0; comp.XfR2Ohm = 3.2;
                    comp.XfLlk1H = 0.018; comp.XfRcOhm = 150000.0;
                    comp.XfCp1F = 80e-12; comp.XfCp2F = 40e-12;
                    comp.XfVratedV = 230.0;
                    comp.XfRthCW = 55.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EI30";
                    comp.XfNp = 2300.0; comp.XfNs = 120.0;
                    break;
                case "tx-ei38-3va":
                    comp.XfRatioN = 24.0 / 230.0; comp.XfLmH = 2.8;
                    comp.XfIsatA = 0.38;
                    comp.XfR1Ohm = 150.0; comp.XfR2Ohm = 5.5;
                    comp.XfLlk1H = 0.028; comp.XfRcOhm = 115000.0;
                    comp.XfCp1F = 100e-12; comp.XfCp2F = 60e-12;
                    comp.XfVratedV = 230.0;
                    comp.XfRthCW = 45.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EI38";
                    comp.XfNp = 1950.0; comp.XfNs = 204.0;
                    break;
                case "tx-ei48-5va":
                    comp.XfRatioN = 12.0 / 230.0; comp.XfLmH = 6.0;
                    comp.XfIsatA = 0.22;
                    comp.XfR1Ohm = 55.0; comp.XfR2Ohm = 0.28;
                    comp.XfLlk1H = 0.091; comp.XfRcOhm = 66000.0;
                    comp.XfCp1F = 120e-12; comp.XfCp2F = 80e-12;
                    comp.XfVratedV = 230.0;
                    comp.XfRthCW = 38.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EI48";
                    comp.XfNp = 1550.0; comp.XfNs = 81.0;
                    break;
                case "tx-ei66-20va":
                    comp.XfRatioN = 24.0 / 230.0; comp.XfLmH = 12.0;
                    comp.XfIsatA = 0.85;
                    comp.XfR1Ohm = 18.0; comp.XfR2Ohm = 0.45;
                    comp.XfLlk1H = 0.22; comp.XfRcOhm = 40000.0;
                    comp.XfCp1F = 180e-12; comp.XfCp2F = 120e-12;
                    comp.XfVratedV = 230.0;
                    comp.XfRthCW = 22.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EI66";
                    comp.XfNp = 1050.0; comp.XfNs = 110.0;
                    break;
                case "tx-ei86-50va":
                    comp.XfRatioN = 24.0 / 230.0; comp.XfLmH = 18.0;
                    comp.XfIsatA = 1.6;
                    comp.XfR1Ohm = 6.5; comp.XfR2Ohm = 0.16;
                    comp.XfLlk1H = 0.35; comp.XfRcOhm = 26000.0;
                    comp.XfCp1F = 250e-12; comp.XfCp2F = 180e-12;
                    comp.XfVratedV = 230.0;
                    comp.XfRthCW = 16.0; comp.XfMaxTempC = 155.0;
                    comp.XfmrBodyKind = "EI86";
                    comp.XfNp = 820.0; comp.XfNs = 86.0;
                    break;
                case "tx-ee16-pulse":
                    comp.XfRatioN = 1.0; comp.XfLmH = 2.2e-3;
                    comp.XfIsatA = 1.2;
                    comp.XfR1Ohm = 0.8; comp.XfR2Ohm = 0.8;
                    comp.XfLlk1H = 6e-6; comp.XfRcOhm = 2200.0;
                    comp.XfCp1F = 25e-12; comp.XfCp2F = 25e-12;
                    comp.XfVratedV = 100.0;
                    comp.XfRthCW = 45.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EE16";
                    comp.XfNp = 30.0; comp.XfNs = 30.0;
                    break;
                case "tx-ee25-flyback":
                    comp.XfRatioN = 4.0 / 62.0; comp.XfLmH = 1.1e-3;
                    comp.XfIsatA = 2.5;
                    comp.XfR1Ohm = 0.9; comp.XfR2Ohm = 0.04;
                    comp.XfLlk1H = 15e-6; comp.XfRcOhm = 250000.0;
                    comp.XfCp1F = 60e-12; comp.XfCp2F = 15e-12;
                    comp.XfVratedV = 400.0;
                    comp.XfRthCW = 25.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EE25";
                    comp.XfNp = 62.0; comp.XfNs = 4.0;
                    break;
                case "tx-ee42-flyback":
                    comp.XfRatioN = 6.0 / 68.0; comp.XfLmH = 2.4e-3;
                    comp.XfIsatA = 5.0;
                    comp.XfR1Ohm = 0.3; comp.XfR2Ohm = 0.015;
                    comp.XfLlk1H = 28e-6; comp.XfRcOhm = 220000.0;
                    comp.XfCp1F = 120e-12; comp.XfCp2F = 30e-12;
                    comp.XfVratedV = 500.0;
                    comp.XfRthCW = 14.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "EE42";
                    comp.XfNp = 68.0; comp.XfNs = 6.0;
                    break;
                case "choke-cm-10mh":
                    // Common-mode choke: two 10 mH windings in
                    // series-aiding (dots on p1/s1): common-mode
                    // current sees Lm, differential sees only
                    // the 25 uH leakage. Wire p1->load->s2.
                    comp.XfRatioN = 1.0; comp.XfLmH = 10e-3;
                    comp.XfIsatA = 8.0;
                    comp.XfR1Ohm = 0.35; comp.XfR2Ohm = 0.35;
                    comp.XfLlk1H = 25e-6; comp.XfRcOhm = 1e9;
                    comp.XfCp1F = 30e-12; comp.XfCp2F = 30e-12;
                    comp.XfVratedV = 250.0;
                    comp.XfRthCW = 20.0; comp.XfMaxTempC = 130.0;
                    comp.XfmrBodyKind = "CMC";
                    comp.XfNp = 2.0; comp.XfNs = 2.0;
                    break;
            }
        }

        /// <summary>Round-69 fuse catalog defaults: IEC 60127
        /// glass 5x20 (F/T grades) and the 1206 chip fuse. In and
        /// the F/T band are the datasheet pair the thermal law
        /// reads; Rcold keeps the 0 = catalog-formula path.</summary>
        private static void ApplyFuseDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsFuse)
                return;
            switch (part.Id)
            {
                case "fuse":
                    comp.FuseInA = 1.0; comp.FuseSlowBlow = true;
                    comp.FuseVratedV = 250.0; comp.FuseRcoldOhm = 0.0;
                    comp.FuseMeltC = 300.0; comp.FuseBodyKind = "GLASS52";
                    break;
                case "fuse-5x20-f05a":
                    comp.FuseInA = 0.5; comp.FuseSlowBlow = false;
                    comp.FuseVratedV = 250.0; comp.FuseRcoldOhm = 0.0;
                    comp.FuseMeltC = 300.0; comp.FuseBodyKind = "GLASS52";
                    break;
                case "fuse-5x20-f1a":
                    comp.FuseInA = 1.0; comp.FuseSlowBlow = false;
                    comp.FuseVratedV = 250.0; comp.FuseRcoldOhm = 0.0;
                    comp.FuseMeltC = 300.0; comp.FuseBodyKind = "GLASS52";
                    break;
                case "fuse-5x20-t1a":
                    comp.FuseInA = 1.0; comp.FuseSlowBlow = true;
                    comp.FuseVratedV = 250.0; comp.FuseRcoldOhm = 0.0;
                    comp.FuseMeltC = 300.0; comp.FuseBodyKind = "GLASS52";
                    break;
                case "fuse-5x20-t5a":
                    comp.FuseInA = 5.0; comp.FuseSlowBlow = true;
                    comp.FuseVratedV = 250.0; comp.FuseRcoldOhm = 0.0;
                    comp.FuseMeltC = 300.0; comp.FuseBodyKind = "GLASS52";
                    break;
                case "fuse-1206-1a":
                    comp.FuseInA = 1.0; comp.FuseSlowBlow = false;
                    comp.FuseVratedV = 125.0; comp.FuseRcoldOhm = 0.0;
                    comp.FuseMeltC = 300.0; comp.FuseBodyKind = "SMD1206";
                    break;
            }
        }

        private static void ApplyIgbtDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsIgbt)
                return;
            switch (part.Id)
            {
                case "ig-irgb20b60pd1":
                case "ig-fgh40n60":
                    comp.IgVthV = 4.0; comp.IgKp = 3.54;
                    comp.IgLambda = 0.003; comp.IgTheta = 0.02;
                    comp.IgVcV = 6.0; comp.IgSubN = 1.5;
                    comp.IgVpV = 0.85; comp.IgRdOhm = 0.004;
                    comp.IgRsOhm = 0.004; comp.IgBvV = 600.0;
                    comp.IgDiodeIs = 1e-11; comp.IgDiodeRsOhm = 0.06;
                    comp.IgCgeF = 40e-12; comp.IgCgcF = 34e-12;
                    comp.IgCceF = 21e-12;
                    comp.IgRthCW = 0.58; comp.IgTjMaxC = 150.0;
                    comp.RatedPowerW = 215.0; comp.Model3D = "TO220";
                    break;
                case "igbt":
                    // Round-66.2: the generic part rides the field
                    // defaults (the IRGB preset values) but MUST
                    // still lift RatedPowerW off the 0.25 W generic
                    // default — DetectBurns' power trip judged the
                    // first converged point a catastrophe and
                    // burned the part open (owner's IGB fail: Ic=0,
                    // VCE=rail).
                    comp.RatedPowerW = 215.0;
                    comp.Model3D = "TO220";
                    break;
            }
        }

        /// <summary>Round-66 TRIAC defaults (BTA16-600B class:
        /// 600 V / 16 A RMS, IGT 10–50 mA by quadrant, IL/IH
        /// 60 mA max, VT typ 1.22 V @ 20 A, dV/dt 500 V/µs,
        /// IGM 2 A). Thresholds sit mid-datasheet-band.</summary>
        private static void ApplyTriacDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsTriac)
                return;
            switch (part.Id)
            {
                case "tr-bta16-600b":
                case "tr-bta24-600brg":
                    comp.TriIgtA = 0.025; comp.TriIgtQ3A = 0.035;
                    comp.TriIgtQ4A = 0.050; comp.TriIlA = 0.055;
                    comp.TriIlQ2A = 0.035;
                    comp.TriIhA = 0.030; comp.TriVt0V = 0.90;
                    comp.TriRdOhm = 0.016; comp.TriRgOhm = 15.0;
                    comp.TriVg0V = 0.85; comp.TriVboV = 700.0;
                    comp.TriLeakS = 5e-9; comp.TriCakF = 300e-12;
                    comp.TriDvdtVps = 400e6; comp.TriIgmA = 2.0;
                    comp.TriRthCW = 1.67; comp.TriTjMaxC = 125.0;
                    comp.RatedPowerW = 25.0; comp.Model3D = "TO220";
                    break;
                case "triac":
                    comp.RatedPowerW = 25.0;   // round-66.2 (above)
                    comp.Model3D = "TO220";
                    break;
            }
        }

        /// <summary>Round-66 DIAC defaults (DB3 class: VBO typ
        /// 32 V, band 28–36, IBO ≤ 50 µA, IR ≤ 10 µA, ΔV ≥ 5 V).</summary>
        private static void ApplyDiacDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsDiac)
                return;
            switch (part.Id)
            {
                case "diac-db3":
                    comp.DiacVboV = 32.0; comp.DiacVf0V = 25.5;
                    comp.DiacROhm = 120.0; comp.DiacIhA = 0.0004;
                    comp.DiacCapF = 40e-12; comp.DiacLeakA = 3.2e-6;
                    comp.DiacPowerW = 0.5; comp.DiacMaxCurrentA = 2.0;
                    comp.RatedPowerW = 0.5;
                    break;
            }
        }

        /// <summary>Round-66 lamp defaults. The GERMAN GENERAL
        /// LIGHTING rows (230 V/60 W · 12 V/21 W · 24 V/5 W) carry
        /// the mirror-verified resistance law: Rhot = V²/P,
        /// Rcold = Rhot·(Tamb/Trated)^1.2 (cold surge ≈ 14×
        /// rated current), τ = 80 ms, melt 3400 K.</summary>
        private static void ApplyLampDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsLamp)
                return;
            switch (part.Id)
            {
                case "lamp-230v60w":
                    comp.Model3D = "LAMP-E27";
                    comp.LampPratedW = 60.0; comp.LampVratedV = 230.0;
                    comp.LampRcoldOhm = 62.7; comp.LampTauS = 0.08;
                    comp.LampMeltK = 3400.0; comp.LampTratedK = 2700.0;
                    comp.RatedPowerW = 75.0;
                    break;
                case "lamp-12v21w":
                    comp.Model3D = "LAMP-BA15";
                    comp.LampPratedW = 21.0; comp.LampVratedV = 12.0;
                    comp.LampRcoldOhm = 0.49; comp.LampTauS = 0.08;
                    comp.LampMeltK = 3400.0; comp.LampTratedK = 2700.0;
                    comp.RatedPowerW = 25.0;
                    break;
                case "lamp-24v5w":
                    comp.Model3D = "LAMP-BA15";
                    comp.LampPratedW = 5.0; comp.LampVratedV = 24.0;
                    comp.LampRcoldOhm = 8.2; comp.LampTauS = 0.08;
                    comp.LampMeltK = 3400.0; comp.LampTratedK = 2700.0;
                    comp.RatedPowerW = 6.0;
                    break;
                case "lamp":
                    comp.Model3D = "LAMP-GEN";
                    comp.LampPratedW = 21.0; comp.LampVratedV = 12.0;
                    comp.LampRcoldOhm = 0.49; comp.LampTauS = 0.08;
                    comp.LampMeltK = 3400.0; comp.LampTratedK = 2700.0;
                    comp.RatedPowerW = 25.0;
                    break;
            }
        }

        /// <summary>Diode family defaults (run-3): the Shockley
        /// parameters, the ratings and the clamp behaviour per
        /// family — class values from the ChilaBoard census (the
        /// diode.SchLib rows: schottky 80, zener 35, bridge 19,
        /// fast 14; led(diode) 78; protect TVS rows) with
        /// docs/power-lab-diodes.md holding the table. The base
        /// "diode" pins the generic rectifier numbers.</summary>
        private static void ApplyDiodeDefaults(
            SchematicComponent comp, LibraryPart part)
        {
            if (comp == null || part == null || !comp.IsDiode) return;
            switch (part.Id)
            {
                case "diode":
                    // Base PN rectifier — property defaults carry
                    // Is 1e-12 / n 1 (≈0.65 V at 10 mA).
                    comp.DiodeKind = "std";
                    comp.DiodeRsOhm = 0.01;
                    comp.DiodeBreakdownV = 600.0;
                    comp.DiodeBreakdownR = 50.0;
                    comp.DiodeMaxReverseV = 600.0;
                    comp.DiodeMaxCurrentA = 1.0;
                    comp.DiodePowerW = 1.5;
                    comp.DiodeCj0F = 25e-12;
                    break;
                case "d-signal":
                    // Fast small-signal class (1N4148 numbers as a
                    // CLASS, not a part number): 0.72 V @ 10 mA,
                    // 4 pF junction, 100 V / 200 mA.
                    comp.DiodeKind = "signal";
                    comp.DiodeIs = 1e-14;
                    comp.DiodeRsOhm = 0.1;
                    comp.DiodeBreakdownV = 100.0;
                    comp.DiodeBreakdownR = 50.0;
                    comp.DiodeMaxReverseV = 100.0;
                    comp.DiodeMaxCurrentA = 0.2;
                    comp.DiodePowerW = 0.5;
                    comp.DiodeCj0F = 4e-12;
                    break;
                case "d-schottky":
                    // Metal barrier: Is 1e-7 ≈ 0.30 V at 10 mA,
                    // leaky reverse, 40 V class.
                    comp.DiodeKind = "schottky";
                    comp.DiodeIs = 1e-7;
                    comp.DiodeRsOhm = 0.05;
                    comp.DiodeBreakdownV = 40.0;
                    comp.DiodeBreakdownR = 2.0;
                    comp.DiodeMaxReverseV = 40.0;
                    comp.DiodeMaxCurrentA = 0.3;
                    comp.DiodePowerW = 1.0;
                    comp.DiodeCj0F = 50e-12;
                    break;
                case "d-zener":
                    // The knee IS the rating (5.1 V class): clamp
                    // kind — no reverse burn, heat decides.
                    comp.DiodeKind = "zener";
                    comp.DiodeIs = 1e-12;
                    comp.DiodeRsOhm = 0.1;
                    comp.DiodeBreakdownV = 5.1;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.1;
                    comp.DiodeMaxCurrentA = 0.05;
                    comp.DiodePowerW = 0.5;
                    comp.DiodeCj0F = 50e-12;
                    break;
                case "d-tvs":
                    // Working-voltage class 5 V, stiff ≈1 Ω clamp;
                    // sustained overstress cooks it (5 W), surges
                    // are what it is for.
                    comp.DiodeKind = "tvs";
                    comp.DiodeIs = 1e-12;
                    comp.DiodeRsOhm = 0.05;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 1.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.1;
                    comp.DiodePowerW = 5.0;
                    comp.DiodeCj0F = 100e-12;
                    break;
                case "led":
                    // Round-39F: the palette's generic LED carries
                    // the emissive class too (it used to fall
                    // through to the plain-diode defaults, so its
                    // halo never glowed). Value stays the model
                    // name ("LED_RED"); the curve is the class.
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 1e-19;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 5.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.02;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 1.95;
                    comp.DiodeColor = "red";
                    break;
                case "d-led":
                    // Emissive junction: Is 1e-19 with n = 2 puts
                    // 2.1 V at 20 mA (the green/red class); reverse
                    // beyond 5 V punctures; DiodeLight follows the
                    // forward current (run-4 goes into optics).
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 1e-19;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 5.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.02;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    break;
                case "d-bridge":
                    // Four rectifier junctions (600 V / 1 A class);
                    // the bulk R rides inside the junction law here
                    // (one package, one body) — Rs stays 0 so Create
                    // stamps the four junctions directly.
                    comp.DiodeKind = "bridge";
                    comp.DiodeRsOhm = 0.0;
                    comp.DiodeBreakdownV = 600.0;
                    comp.DiodeBreakdownR = 50.0;
                    comp.DiodeMaxReverseV = 600.0;
                    comp.DiodeMaxCurrentA = 1.0;
                    comp.DiodePowerW = 1.5;
                    comp.DiodeCj0F = 25e-12;
                    break;
            }

            // ------------------------------------- round-4 signatures
            // The qualitative switching/temperature character per
            // family (the I-V numbers live in the cases above), plus
            // the LED colour families: Is FITTED at 25 °C so the
            // class Vf lands at 20 mA through Vf = n·Vt·ln(I/Is)
            // with n = 2 (red 1.95 V … blue 3.10 V — the is-scaled
            // exponent ceiling exists precisely for the blues).
            switch (part.Id)
            {
                case "diode":
                    comp.DiodeEgEv = 1.12;      // silicon bandgap
                    comp.DiodeTauRevS = 20e-6;  // soft rectifier
                    break;
                case "d-signal":
                    comp.DiodeEgEv = 1.12;
                    comp.DiodeTauRevS = 4e-9;   // fast switching
                    break;
                case "d-schottky":
                    comp.DiodeEgEv = 0.7;       // barrier, not Eg
                    comp.DiodeTauRevS = 0.0;    // no minority storage
                    break;
                case "d-zener":
                    comp.DiodeEgEv = 1.12;
                    comp.DiodeTauRevS = 0.0;
                    // The zener signature: the knee FALLS with heat
                    // (field emission below ~5 V class).
                    comp.DiodeBvTempcoVC = -0.001;
                    break;
                case "d-tvs":
                    comp.DiodeEgEv = 1.12;
                    comp.DiodeTauRevS = 0.0;
                    // Avalanche signature: the clamp RISES with heat.
                    comp.DiodeBvTempcoVC = 0.002;
                    break;
                case "d-led":
                    comp.DiodeEgEv = 2.4;       // green photon energy
                    comp.DiodeColor = "green";
                    break;
                case "d-bridge":
                    comp.DiodeEgEv = 1.12;
                    comp.DiodeTauRevS = 20e-6;
                    break;
                case "d-led-red":
                    // ≈1.95 V @ 20 mA (630 nm class)
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 9.1e-19;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 4.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.02;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 1.95;
                    comp.DiodeColor = "red";
                    break;
                case "d-led-yellow":
                    // ≈2.05 V @ 20 mA (570 nm class)
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 1.2e-19;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 4.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.02;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 2.17;
                    comp.DiodeColor = "yellow";
                    break;
                case "d-led-amber":
                    // ≈2.00 V @ 20 mA (590 nm class)
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 3.5e-19;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 4.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.02;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 2.1;
                    comp.DiodeColor = "amber";
                    break;
                case "d-led-blue":
                    // ≈3.10 V @ 20 mA (470 nm class)
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 2.0e-28;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 8.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.02;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 2.65;
                    comp.DiodeColor = "blue";
                    break;
                case "d-led-white":
                    // ≈3.10 V @ 20 mA (phosphor-white class)
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 2.0e-28;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 8.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.02;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 2.7;
                    comp.DiodeColor = "white";
                    break;
            }

            // Round-5: the baked bodies — ChilaBoard DIODE/LED
            // PcbLibs -> PLM1 (content-verified streams; the LED
            // colour comes from the lens material in the mesh).
            switch (part.Id)
            {
                case "diode":
                    comp.Model3D = "DIODE-DO41";
                    break;
                case "d-signal":
                    comp.Model3D = "DIODE-DO35";
                    break;
                case "d-schottky":
                    comp.Model3D = "DIODE-SCHOTTKY";
                    break;
                case "d-zener":
                    comp.Model3D = "DIODE-ZENER";
                    break;
                case "d-tvs":
                    comp.Model3D = "DIODE-TVS";
                    break;
                case "d-bridge":
                    comp.Model3D = "DIODE-BRIDGE";
                    break;
                case "d-led":
                    comp.Model3D = "LED-D5G";
                    break;
                case "d-led-red":
                    comp.Model3D = "LED-D5R";
                    break;
                case "d-led-yellow":
                    comp.Model3D = "LED-D5Y";
                    break;
                case "d-led-amber":
                    comp.Model3D = "LED-D3Y";
                    break;
                case "d-led-blue":
                    comp.Model3D = "LED-0402B";
                    break;
                case "d-led-white":
                    comp.Model3D = "LED-1006W";
                    break;
                case "d-wp7113id":
                    comp.Model3D = "LED-D5R";
                    break;
                case "d-wp7113yd":
                    comp.Model3D = "LED-D5Y";
                    break;
                case "d-wp7113gd":
                    comp.Model3D = "LED-D5G";
                    break;
                case "d-ss14":
                    comp.Model3D = "DIODE-SOD128";
                    break;
                case "d-ss34":
                    comp.Model3D = "DIODE-TVS";
                    break;
                case "d-sa5-0a":
                case "d-sa12a":
                case "d-sa24a":
                    comp.Model3D = "DIODE-DO201";
                    break;
                case "d-smcj24a":
                    comp.Model3D = "DIODE-TVS";
                    break;
                case "d-ltst-c190kgkt":
                    comp.Model3D = "LED-C190G";
                    break;
            }

            // ------------------------ round-6: the ordinary family
            // The 1N400x ladder (the most-used rectifier series in
            // existence) + the 3 A workhorse. Datasheet citations:
            // Vishay 88503 / Diodes DS28002 (1N4001–1N4007) and
            // Vishay 88516 / Diodes DS28007 (1N5400–1N5408); the
            // exponential fit (Is, N, Rs) follows the widely
            // circulated MODPEX card D1N4007 (VF(1 A) ≈ 0.91 V,
            // under the datasheet's 1.0/1.1 V MAX), while Cj, IR,
            // trr and every rating come straight from the
            // datasheet tables. The ladder differs ONLY in VRRM.
            switch (part.Id)
            {
                case "d-1n4001":
                    ApplyOrdinary1N(comp, 50.0);
                    break;
                case "d-1n4002":
                    ApplyOrdinary1N(comp, 100.0);
                    break;
                case "d-1n4003":
                    ApplyOrdinary1N(comp, 200.0);
                    break;
                case "d-1n4004":
                    ApplyOrdinary1N(comp, 400.0);
                    break;
                case "d-1n4005":
                    ApplyOrdinary1N(comp, 600.0);
                    break;
                case "d-1n4006":
                    ApplyOrdinary1N(comp, 800.0);
                    break;
                case "d-1n4007":
                    ApplyOrdinary1N(comp, 1000.0);
                    break;
                case "d-1n5408":
                    // 3 A / 1000 V DO-201AD workhorse (Vishay 88516):
                    // VF ≤ 1.2 V @ 3 A (fit ≈ 1.1 V typical), IR 5 µA,
                    // CT 30 pF @ 4 V (Cj0 ≈ 56 pF through the
                    // datasheet's Vj/m), IFSM 200 A, RθJA 15–25 K/W
                    // → PD ≈ (150−25)/25 = 5 W. Slow diffused
                    // junction — no trr in the datasheet, the class
                    // 20 µs stands (documented, not invented).
                    comp.DiodeKind = "std";
                    comp.DiodeIs = 7.02767e-9;
                    comp.DiodeN = 1.80803;
                    comp.DiodeRsOhm = 0.046;
                    comp.DiodeEgEv = 1.12;
                    comp.DiodeBreakdownV = 1000.0;
                    comp.DiodeBreakdownR = 50.0;
                    comp.DiodeMaxReverseV = 1000.0;
                    comp.DiodeMaxCurrentA = 3.0;
                    comp.DiodePowerW = 5.0;
                    comp.DiodeLeakA = 5e-6;
                    comp.DiodeCj0F = 56e-12;
                    comp.DiodeVjV = 0.7;
                    comp.DiodeCjExp = 0.333;
                    comp.DiodeTauRevS = 20e-6;
                    comp.Model3D = "DIODE-DO201";
                    break;
            }

            // ------------------------ round-7: the bridge family
            // The GBU8xx8 A ladder (SMC N1890 / Diodes / Taiwan
            // Semi: VRRM 100…1000 V by part number) + the MB10S
            // SMD workhorse (Diodes DS39045). Same convention as
            // the rest: one physics block, the datasheet decides
            // the ladder step. Four-pin parts stamp the four
            // junctions directly (bridge convention: Rs = 0, the
            // package lead resistance rides in the junction law).
            switch (part.Id)
            {
                case "d-gbu801":
                    ApplyGbuBridge(comp, 100.0);
                    break;
                case "d-gbu802":
                    ApplyGbuBridge(comp, 200.0);
                    break;
                case "d-gbu804":
                    ApplyGbuBridge(comp, 400.0);
                    break;
                case "d-gbu806":
                    ApplyGbuBridge(comp, 600.0);
                    break;
                case "d-gbu808":
                    ApplyGbuBridge(comp, 800.0);
                    break;
                case "d-gbu810":
                    ApplyGbuBridge(comp, 1000.0);
                    break;
                case "d-mb10s":
                    // MB10S (Diodes DS39045, MBS/TO-269AA): 1000 V,
                    // IO 0.8 A @ 40 °C, VF typ 0.93 V @ 0.8 A
                    // (Is/N fit), IR max 5 µA, trr 1.5 µs (Vishay
                    // MB2S..MB10S sheet), CT 8 pF @ 4 V → Cj0 ≈ 15 pF,
                    // IFSM 30 A, RθJA 75 K/W → PD ≈ (150−25)/75 =
                    // 1.67 W. SMD body = TO-269AA (baked stream 47).
                    comp.DiodeKind = "bridge";
                    comp.DiodeRsOhm = 0.0;
                    comp.DiodeIs = 1.649e-9;
                    comp.DiodeN = 1.8;
                    comp.DiodeEgEv = 1.12;
                    comp.DiodeBreakdownV = 1000.0;
                    comp.DiodeBreakdownR = 50.0;
                    comp.DiodeMaxReverseV = 1000.0;
                    comp.DiodeMaxCurrentA = 0.8;
                    comp.DiodePowerW = 1.67;
                    comp.DiodeLeakA = 5e-6;
                    comp.DiodeCj0F = 15e-12;
                    comp.DiodeVjV = 0.7;
                    comp.DiodeCjExp = 0.333;
                    comp.DiodeTauRevS = 1.5e-6;
                    comp.Model3D = "DIODE-MBS";
                    break;
            }

            // ------------------------ round-8: the zener family
            // The 1N47xxA 1 W ladder (Central R2 / onsemi /
            // Fairchild / Diodes: 3.3…100 V, 5 %) as datasheet
            // part numbers. Each part carries its OWN table row:
            // Vz@Izt, Izt, Zzt, IR@VR, the temperature-coefficient
            // range (sign flips across the series — the zener
            // effect below ~5 V, avalanche above) and PD = 1 W.
            switch (part.Id)
            {
                case "d-1n4728":
                    ApplyZener1N(comp, 3.3, 76.0, 10.0, 1.0,
                        100e-6, -0.002145);
                    break;
                case "d-1n4733":
                    ApplyZener1N(comp, 5.1, 49.0, 7.0, 1.0,
                        10e-6, 0.000765);
                    break;
                case "d-1n4735":
                    ApplyZener1N(comp, 6.2, 41.0, 2.0, 3.0,
                        10e-6, 0.002015);
                    break;
                case "d-1n4739":
                    ApplyZener1N(comp, 9.1, 28.0, 5.0, 7.0,
                        10e-6, 0.005005);
                    break;
                case "d-1n4742":
                    ApplyZener1N(comp, 12.0, 21.0, 9.0, 9.1,
                        5e-6, 0.0078);
                    break;
                case "d-1n4749":
                    ApplyZener1N(comp, 24.0, 10.5, 25.0, 18.2,
                        5e-6, 0.0186);
                    break;
                case "d-1n4764":
                    ApplyZener1N(comp, 100.0, 2.5, 350.0, 76.0,
                        5e-6, 0.0775);
                    break;
            }

            // ------------------------ round-9: the fast family
            // The UF4001…UF4007 ultrafast rectifier ladder (Vishay
            // 88755 / onsemi / Fairchild — VRRM 50…1000 V, trr
            // 50 ns on the low-voltage half, 75 ns on the
            // high-voltage half) + the 1N4148, the most popular
            // signal switch of all (Diodes DS12019 / Vishay
            // 81857). The base `d-signal`/`d-diode` stay as-is.
            switch (part.Id)
            {
                case "d-1n4148":
                    Apply1N4148(comp);
                    break;
                case "d-uf4001":
                    ApplyUf400x(comp, 50.0, 50e-9);
                    break;
                case "d-uf4002":
                    ApplyUf400x(comp, 100.0, 50e-9);
                    break;
                case "d-uf4003":
                    ApplyUf400x(comp, 200.0, 50e-9);
                    break;
                case "d-uf4004":
                    ApplyUf400x(comp, 400.0, 75e-9);
                    break;
                case "d-uf4005":
                    ApplyUf400x(comp, 600.0, 75e-9);
                    break;
                case "d-uf4006":
                    ApplyUf400x(comp, 800.0, 75e-9);
                    break;
                case "d-uf4007":
                    ApplyUf400x(comp, 1000.0, 75e-9);
                    break;
            }

            // ------------------------ round-10: the schottky
            // family. The 1N5817/18/19 (1 A, DO-41) and 1N5820/21/
            // 22 (3 A, DO-201AD) ladders — Vishay 88525 / Diodes
            // ds23001 / onsemi / Taiwan / ST / SMC tables. Two
            // VF points per part (1 A & 3 A for the 1 A parts,
            // 3 A & 9.4 A for the 3 A parts) → an EXACT two-point
            // fit (N = 1, Rs, Is); IR is the mA-class schottky
            // leakage (gleak anchor); majority carrier → τ = 0,
            // Eg = 0.7 barrier (run-4 law). Base d-schottky
            // untouched.
            switch (part.Id)
            {
                case "d-1n5817":
                    ApplySchottky1N(comp, 20.0, 5.268e-6, 0.1358,
                        1.0, 1e-3, 207e-12, 50.0, "DIODE-DO41");
                    break;
                case "d-1n5818":
                    ApplySchottky1N(comp, 30.0, 1.785e-7, 0.1483,
                        1.0, 1e-3, 207e-12, 50.0, "DIODE-DO41");
                    break;
                case "d-1n5819":
                    ApplySchottky1N(comp, 40.0, 1.591e-8, 0.1358,
                        1.0, 1e-3, 207e-12, 50.0, "DIODE-DO41");
                    break;
                case "d-1n5820":
                    ApplySchottky1N(comp, 20.0, 1.652e-5, 0.0540,
                        3.0, 2e-3, 377e-12, 40.0, "DIODE-SCHOTTKY");
                    break;
                case "d-1n5821":
                    ApplySchottky1N(comp, 30.0, 9.882e-6, 0.0579,
                        3.0, 2e-3, 377e-12, 40.0, "DIODE-SCHOTTKY");
                    break;
                case "d-1n5822":
                    ApplySchottky1N(comp, 40.0, 5.912e-6, 0.0618,
                        3.0, 2e-3, 377e-12, 40.0, "DIODE-SCHOTTKY");
                    break;
            }

            // ------------------------ round-11: the TVS family
            // by part number. The P6KE6.8A/12A/24A (600 W, DO-15)
            // and 1.5KE6.8CA/1.5KE24CA (1500 W, DO-201) clamps —
            // Littelfuse / Vishay / onsemi / Rectron tables. Two
            // datasheet anchors per part (VBR min @ IT, VC @ Ipp)
            // → the clamp's knee bv and slope Rdyn exactly;
            // VWM is the gleak anchor, the VBR tempco rides the
            // run-8 law, sustained overstress cooks it (5 W),
            // reverse voltage never does (clamp kind). Base
            // d-tvs untouched.
            switch (part.Id)
            {
                case "d-p6ke6-8a":
                    ApplyTvs(comp, 5.8, 6.45, 0.010, 10.5, 57.1,
                        1000e-6, 0.003876, 5.0, "DIODE-DO201");
                    break;
                case "d-p6ke12a":
                    ApplyTvs(comp, 10.2, 11.4, 0.001, 16.7, 35.9,
                        5e-6, 0.00936, 5.0, "DIODE-DO201");
                    break;
                case "d-p6ke24a":
                    ApplyTvs(comp, 20.5, 22.8, 0.001, 33.2, 18.1,
                        1e-6, 0.02256, 5.0, "DIODE-DO201");
                    break;
                case "d-1-5ke6-8ca":
                    ApplyTvs(comp, 5.8, 6.45, 0.010, 10.5, 144.8,
                        1000e-6, 0.003876, 5.0, "DIODE-DO201");
                    break;
                case "d-1-5ke24ca":
                    ApplyTvs(comp, 20.5, 22.8, 0.001, 33.2, 45.8,
                        1e-6, 0.02256, 5.0, "DIODE-DO201");
                    break;
            }

            // ------------------------ round-12: LED part numbers
            // — the Kingbright WP7113 5 mm (T-1 3/4) indicator
            // trio with exact datasheet rows: ID (high-efficiency
            // red, 627 nm), YD (yellow, 590 nm), GD (green GaP,
            // 565 nm). VF typ at the datasheet test current
            // (10 mA) → Is with the class N = 2 / Rs = 4; Eg =
            // hc/λ from the datasheet wavelength; VR 5 V and IR
            // 10 µA from the ratings table; IF DC 30/30/25 mA.
            // Blue/white stay the round-4 class parts — the
            // ChilaBoard LED.Pcblib census has NO blue/white 5 mm
            // THT lens (documented). Base d-led untouched.
            switch (part.Id)
            {
                case "d-wp7113id":
                    // WP7113ID: VF 1.9 V typ (2.3 max) @ 10 mA,
                    // 627 nm peak / 617 nm dominant, IF 30 mA.
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 2.381e-18;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 4.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.030;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeLeakA = 10e-6;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 1.98;
                    comp.DiodeTauRevS = 0.0;
                    comp.DiodeColor = "red";
                    break;
                case "d-wp7113yd":
                    // WP7113YD: VF 1.95 V typ (2.4 max) @ 10 mA,
                    // 590 nm, IF 30 mA.
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 9.051e-19;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 4.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.030;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeLeakA = 10e-6;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 2.10;
                    comp.DiodeTauRevS = 0.0;
                    comp.DiodeColor = "yellow";
                    break;
                case "d-wp7113gd":
                    // WP7113GD: VF 2.0 V typ (2.4 max) @ 10 mA,
                    // 565 nm, IF DC 25 mA.
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 3.441e-19;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 4.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.025;
                    comp.DiodePowerW = 0.1;
                    comp.DiodeLeakA = 10e-6;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 2.19;
                    comp.DiodeTauRevS = 0.0;
                    comp.DiodeColor = "green";
                    break;
            }

            // ------------------------ round-13: the LAST diode
            // family batch — the SMD survivors. SS14/SS34
            // schottkys (Vishay 88746 / onsemi SS32-S310), the
            // SA5.0A/SA12A/SA24A 500 W clamps + the SMCJ24A
            // 1500 W SMD clamp (Littelfuse), and the LTST-C190KGKT
            // 0603 green SMD LED (Lite-On). Datasheet part
            // numbers only; every base part untouched.
            switch (part.Id)
            {
                case "d-ss14":
                    // SS14 (SMA DO-214AC): VRRM 40 V, IF 1 A,
                    // VF ≤ 0.50 V @ 1 A (single row → Rs from the
                    // like-current 1N581x class, Is fitted to the
                    // row), IR 0.2 mA, IFSM 40 A, RθJA 88 K/W →
                    // PD 1.42 W, TJ 150 °C.
                    comp.DiodeKind = "schottky";
                    comp.DiodeIs = 7.616e-7;
                    comp.DiodeN = 1.0;
                    comp.DiodeRsOhm = 0.1358;
                    comp.DiodeEgEv = 0.7;
                    comp.DiodeBreakdownV = 40.0;
                    comp.DiodeBreakdownR = 2.0;
                    comp.DiodeMaxReverseV = 40.0;
                    comp.DiodeMaxCurrentA = 1.0;
                    comp.DiodePowerW = 1.42;
                    comp.DiodeLeakA = 2e-4;
                    comp.DiodeCj0F = 207e-12;
                    comp.DiodeVjV = 0.7;
                    comp.DiodeCjExp = 0.333;
                    comp.DiodeTauRevS = 0.0;
                    break;
                case "d-ss34":
                    // SS34 (SMC DO-214AB): VRRM 40 V, IF 3 A,
                    // VF ≤ 0.50 V @ 3 A (Rs from the 1N582x
                    // class), IR 0.5 mA, IFSM 100 A, PD 2.27 W
                    // (RθJA 55 K/W), TJ 150 °C.
                    comp.DiodeKind = "schottky";
                    comp.DiodeIs = 1.556e-5;
                    comp.DiodeN = 1.0;
                    comp.DiodeRsOhm = 0.0618;
                    comp.DiodeEgEv = 0.7;
                    comp.DiodeBreakdownV = 40.0;
                    comp.DiodeBreakdownR = 2.0;
                    comp.DiodeMaxReverseV = 40.0;
                    comp.DiodeMaxCurrentA = 3.0;
                    comp.DiodePowerW = 2.27;
                    comp.DiodeLeakA = 5e-4;
                    comp.DiodeCj0F = 377e-12;
                    comp.DiodeVjV = 0.7;
                    comp.DiodeCjExp = 0.333;
                    comp.DiodeTauRevS = 0.0;
                    break;
                case "d-sa5-0a":
                    // SA5.0A (500 W, DO-15): VWM 5.0, VBR 6.40 @
                    // 10 mA, VC 9.2 @ 55.4 A, IR 600 µA, PD 3.0 W,
                    // ΔVBR +5 mV/°C.
                    ApplyTvs(comp, 5.0, 6.40, 0.010, 9.2, 55.4,
                        600e-6, 0.005, 3.0, "DIODE-DO201");
                    break;
                case "d-sa12a":
                    // SA12A: VWM 12, VBR 13.30 @ 1 mA, VC 19.9 @
                    // 25.6 A, IR 1 µA, PD 3.0 W, +12 mV/°C.
                    ApplyTvs(comp, 12.0, 13.30, 0.001, 19.9,
                        25.6, 1e-6, 0.012, 3.0, "DIODE-DO201");
                    break;
                case "d-sa24a":
                    // SA24A: VWM 24, VBR 26.70 @ 1 mA, VC 38.9 @
                    // 13.1 A, IR 1 µA, PD 3.0 W, +28 mV/°C.
                    ApplyTvs(comp, 24.0, 26.70, 0.001, 38.9,
                        13.1, 1e-6, 0.028, 3.0, "DIODE-DO201");
                    break;
                case "d-smcj24a":
                    // SMCJ24A (1500 W, DO-214AB/SMC): VWM 24,
                    // VBR 26.70 @ 1 mA, VC 38.9 @ 38.6 A, IR 1 µA,
                    // PD 6.5 W, αT 0.1 %/°C typ → 0.028 V/°C.
                    ApplyTvs(comp, 24.0, 26.70, 0.001, 38.9,
                        38.6, 1e-6, 0.028, 6.5, "DIODE-TVS");
                    break;
                case "d-ltst-c190kgkt":
                    // LTST-C190KGKT (0603 green AlInGaP): VF bin
                    // 1.90–2.40 V @ 20 mA → fit the bin midpoint
                    // 2.15 V (N 2, Rs 4), λd 571 nm → Eg 2.17 eV,
                    // IF DC 30 mA, PD 75 mW, VR 5 V, IR 10 µA.
                    comp.DiodeKind = "led";
                    comp.DiodeIs = 8.2e-20;
                    comp.DiodeN = 2.0;
                    comp.DiodeRsOhm = 4.0;
                    comp.DiodeBreakdownV = 5.0;
                    comp.DiodeBreakdownR = 5.0;
                    comp.DiodeMaxReverseV = 5.0;
                    comp.DiodeMaxCurrentA = 0.030;
                    comp.DiodePowerW = 0.075;
                    comp.DiodeLeakA = 10e-6;
                    comp.DiodeCj0F = 30e-12;
                    comp.DiodeVjV = 1.5;
                    comp.DiodeEgEv = 2.17;
                    comp.DiodeTauRevS = 0.0;
                    comp.DiodeColor = "green";
                    break;
            }
        }

        /// <summary>One P6KE/1.5KE datasheet row (Littelfuse /
        /// Vishay / onsemi / Rectron). The clamp law's terminal
        /// line is |Vd| = bv + i·(Rdyn + Rs); anchoring it on the
        /// table's two points — VBR min at IT and VC at Ipp —
        /// gives slope = (VC − VBR)/(Ipp − IT) and the knee
        /// bv = VBR − IT·slope, so BOTH limits land exactly.
        /// Rs = 0.01 Ω bulk (all slopes exceed it). VWM is the
        /// working standoff → gleak anchor; IR at VWM → LeakA;
        /// pdW is the datasheet steady-state PD (P6KE/1.5KE
        /// 5.0 W, SA 3.0 W, SMCJ 6.5 W — sustained overstress
        /// dies of heat, never of reverse voltage: kind "tvs"
        /// is clamp-exempt); tempco in V/°C from the datasheet
        /// %/°C × nominal V (or the mV/°C row).</summary>
        private static void ApplyTvs(
            SchematicComponent comp, double vwm, double vbrMin,
            double itA, double vc, double ippA, double irA,
            double tempcoVC, double pdW, string model3d)
        {
            double slope = (vc - vbrMin) / (ippA - itA);
            double bv = vbrMin - itA * slope;
            comp.DiodeKind = "tvs";
            comp.DiodeIs = 1e-12;
            comp.DiodeRsOhm = 0.01;
            comp.DiodeBreakdownV = bv;
            comp.DiodeBreakdownR = slope - 0.01;
            comp.DiodeMaxReverseV = vwm;
            comp.DiodeMaxCurrentA = ippA;
            comp.DiodePowerW = pdW;
            comp.DiodeLeakA = irA;
            comp.DiodeCj0F = 100e-12;
            comp.DiodeBvTempcoVC = tempcoVC;
            comp.DiodeTauRevS = 0.0;
            comp.Model3D = model3d;
        }

        /// <summary>One 1N581x/1N582x datasheet row (Vishay
        /// 88525 / Diodes ds23001 / onsemi / ST). The two-point
        /// VF fit (Is, Rs, N = 1) lands EXACTLY on the table's
        /// two maxima (0.45/0.75 V for the 1 A parts at 1/3 A;
        /// 0.475/0.85 V for the 3 A parts at 3/9.4 A for the
        /// 5820 — each part carries its own pair). IR is the
        /// mA-class schottky leakage → gleak anchor at VRRM; CJ
        /// @4 V → Cj0 through Vj 0.7 / m 0.333; PD from the
        /// datasheet RθJA at TJ 125 °C; τ = 0 (majority carrier,
        /// no storage), Eg = 0.7 barrier.</summary>
        private static void ApplySchottky1N(
            SchematicComponent comp, double vrrm, double isat,
            double rsOhm, double ifA, double irA, double cj0F,
            double rthJa, string model3d)
        {
            comp.DiodeKind = "schottky";
            comp.DiodeIs = isat;
            comp.DiodeN = 1.0;
            comp.DiodeRsOhm = rsOhm;
            comp.DiodeEgEv = 0.7;
            comp.DiodeBreakdownV = vrrm;
            comp.DiodeBreakdownR = 2.0;
            comp.DiodeMaxReverseV = vrrm;
            comp.DiodeMaxCurrentA = ifA;
            comp.DiodePowerW = (125.0 - 25.0) / rthJa;
            comp.DiodeLeakA = irA;
            comp.DiodeCj0F = cj0F;
            comp.DiodeVjV = 0.7;
            comp.DiodeCjExp = 0.333;
            comp.DiodeTauRevS = 0.0;
            comp.Model3D = model3d;
        }

        /// <summary>The UF400x ultrafast ladder's shared numbers —
        /// the parts differ ONLY in VRRM (50…1000 V) and trr
        /// (50 ns ≤ UF4003, 75 ns ≥ UF4004, Vishay's table). Per
        /// datasheet: IF(AV) 1 A, VF typ 1.0 V / max 1.7 V @ 1 A
        /// (Is/N/Rs fit lands 1.000 V), IR 10 µA at rating,
        /// CJ 17 pF @ 4 V (→ Cj0 ≈ 32 pF), IFSM 30 A, RθJA 60 K/W
        /// → PD = (150−25)/60 = 2.08 W, DO-41 body.</summary>
        private static void ApplyUf400x(
            SchematicComponent comp, double vrrm, double trrS)
        {
            comp.DiodeKind = "std";
            comp.DiodeIs = 5.2e-15;
            comp.DiodeN = 1.0;
            comp.DiodeRsOhm = 0.15;
            comp.DiodeEgEv = 1.12;
            comp.DiodeBreakdownV = vrrm;
            comp.DiodeBreakdownR = 50.0;
            comp.DiodeMaxReverseV = vrrm;
            comp.DiodeMaxCurrentA = 1.0;
            comp.DiodePowerW = 2.08;
            comp.DiodeLeakA = 10e-6;
            comp.DiodeCj0F = 32e-12;
            comp.DiodeVjV = 0.7;
            comp.DiodeCjExp = 0.333;
            comp.DiodeTauRevS = trrS;
            comp.Model3D = "DIODE-DO41";
        }

        /// <summary>1N4148 (Diodes DS12019 / Vishay 81857): the
        /// ubiquitous DO-35 signal switch — working reverse 75 V
        /// (100 V non-repetitive peak), IFM 300 mA / IO 150 mA,
        /// PD 500 mW (RθJA 300 K/W), trr 4 ns, CT 4 pF measured at
        /// VR = 0 (so Cj0 = 4 pF directly), IR ≤ 5 µA at 75 V,
        /// VF ≤ 1.0 V @ 10 mA (fit ≈ 0.71 V typ). Kind "signal"
        /// as the base class; the body is the exact STEP the lib
        /// carries (1N4148_Stand → DIODE-DO35).</summary>
        private static void Apply1N4148(SchematicComponent comp)
        {
            comp.DiodeKind = "signal";
            comp.DiodeIs = 1e-14;
            comp.DiodeN = 1.0;
            comp.DiodeRsOhm = 0.1;
            comp.DiodeEgEv = 1.12;
            comp.DiodeBreakdownV = 75.0;
            comp.DiodeBreakdownR = 50.0;
            comp.DiodeMaxReverseV = 75.0;
            comp.DiodeMaxCurrentA = 0.3;
            comp.DiodePowerW = 0.5;
            comp.DiodeLeakA = 5e-6;
            comp.DiodeCj0F = 4e-12;
            comp.DiodeVjV = 0.7;
            comp.DiodeCjExp = 0.333;
            comp.DiodeTauRevS = 4e-9;
            comp.Model3D = "DIODE-DO35";
        }

        /// <summary>One 1N47xxA datasheet row (Central R2 table).
        /// The clamp law reads Vd = bv + i·(Zzt + Rs), so the knee
        /// anchor is bv = Vz@Izt − Izt·Zzt — the model then hits
        /// the datasheet's Vz EXACTLY at its test current, with
        /// Zzt as the dynamic impedance. IR@VR rides the run-6
        /// gleak companion (MaxReverseV = VR, LeakA = IR), PD = 1 W
        /// feeds the fuse, MaxCurrentA = PD/Vz (the continuous DC
        /// limit), and the temperature coefficient is the table's
        /// %/°C range converted to V/°C (mid-point). Forward:
        /// VF ≤ 1.2 V @ 200 mA (fit ≈ 0.96 V). No reverse burn —
        /// kind "zener" is a clamp; heat decides, as ever.</summary>
        private static void ApplyZener1N(
            SchematicComponent comp, double vz, double iztMa,
            double zzOhm, double vrV, double irA, double tempcoVC)
        {
            comp.DiodeKind = "zener";
            comp.DiodeIs = 3.1e-17;      // VF(0.2 A) ≈ 0.96 V
            comp.DiodeN = 1.0;
            comp.DiodeRsOhm = 0.1;       // family bulk lead R
            comp.DiodeEgEv = 1.12;
            comp.DiodeBreakdownV =
                vz - iztMa * 1e-3 * zzOhm;   // bv at Izt = Vz
            comp.DiodeBreakdownR = zzOhm;    // Zzt
            comp.DiodeMaxReverseV = vrV;     // gleak anchor (VR)
            comp.DiodeMaxCurrentA = 1.0 / vz;    // PD 1 W / Vz
            comp.DiodePowerW = 1.0;
            comp.DiodeLeakA = irA;
            comp.DiodeCj0F = 50e-12;     // family class (no table)
            comp.DiodeVjV = 0.7;
            comp.DiodeCjExp = 0.333;
            comp.DiodeTauRevS = 0.0;     // breakdown device
            comp.DiodeBvTempcoVC = tempcoVC;
            comp.Model3D = "DIODE-ZENER";
        }

        /// <summary>The GBU8xx bridge ladder's shared numbers — the
        /// parts differ ONLY in VRRM (100…1000 V, SMC N1890's
        /// table). Per element: IO 8 A, VF ≤ 1.0 V @ 4 A / ≤ 1.1 V
        /// @ 8 A (Is/N fit lands 0.98/1.01 V — inside the dual-point
        /// envelope; Rs = 0 per the bridge convention), IR 5 µA,
        /// CJ 75 pF @ 4 V (SMC, → Cj0 ≈ 140 pF), IFSM 200 A
        /// (Taiwan/Diodes), RθJA 21 K/W per leg → 5.95 W, no trr
        /// (standard mains recovery, 20 µs class), GBU package.</summary>
        private static void ApplyGbuBridge(
            SchematicComponent comp, double vrrm)
        {
            comp.DiodeKind = "bridge";
            comp.DiodeRsOhm = 0.0;
            comp.DiodeIs = 2.8e-9;
            comp.DiodeN = 1.8;
            comp.DiodeEgEv = 1.12;
            comp.DiodeBreakdownV = vrrm;
            comp.DiodeBreakdownR = 50.0;
            comp.DiodeMaxReverseV = vrrm;
            comp.DiodeMaxCurrentA = 8.0;
            comp.DiodePowerW = 5.95;
            comp.DiodeLeakA = 5e-6;
            comp.DiodeCj0F = 140e-12;
            comp.DiodeVjV = 0.7;
            comp.DiodeCjExp = 0.333;
            comp.DiodeTauRevS = 20e-6;
            comp.Model3D = "DIODE-BRIDGE";
        }

        /// <summary>The 1N400x ladder's shared numbers — the seven
        /// parts differ ONLY in VRRM (50…1000 V), exactly as the
        /// datasheet table reads. VF fit ≈ 0.91 V @ 1 A (card),
        /// IR = 5 µA @ rating, trr = 2 µs typ, Cj0 = 15 pF
        /// (8 pF @ 4 V / 1 MHz through Vj 0.7, m 0.333), IF = 1 A,
        /// PD = (150−25)/RθJA 100 = 1.25 W, DO-41 body.</summary>
        private static void ApplyOrdinary1N(
            SchematicComponent comp, double vrrm)
        {
            comp.DiodeKind = "std";
            comp.DiodeIs = 7.02767e-9;
            comp.DiodeN = 1.80803;
            comp.DiodeRsOhm = 0.0341512;
            comp.DiodeEgEv = 1.12;
            comp.DiodeBreakdownV = vrrm;
            comp.DiodeBreakdownR = 50.0;
            comp.DiodeMaxReverseV = vrrm;
            comp.DiodeMaxCurrentA = 1.0;
            comp.DiodePowerW = 1.25;
            comp.DiodeLeakA = 5e-6;
            comp.DiodeCj0F = 15e-12;
            comp.DiodeVjV = 0.7;
            comp.DiodeCjExp = 0.333;
            comp.DiodeTauRevS = 2e-6;
            comp.Model3D = "DIODE-DO41";
        }

        /// <summary>Remove a component and every wire attached to it. A
        /// component removal never leaves dangling endpoints behind.</summary>
        public bool RemoveComponent(string id)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            Components.Remove(comp);
            for (int i = Wires.Count - 1; i >= 0; i--)
            {
                SchematicWire wire = Wires[i];
                bool touched =
                    (wire.Start != null && wire.Start.ComponentId == id) ||
                    (wire.End != null && wire.End.ComponentId == id);
                if (touched) Wires.RemoveAt(i);
            }
            return true;
        }

        /// <summary>Move a component and re-resolve every attached wire end
        /// in one operation (the law from SchematicElements, executed).</summary>
        public bool MoveComponent(string id, int x, int y)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            comp.X = x;
            comp.Y = y;
            RebindWiresOf(id);
            return true;
        }

        public bool RotateComponent(string id)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            comp.Rotation = PowerLabGeometry.NormalizeRotation(
                comp.Rotation + PowerLabGeometry.RotationStepDegrees);
            RebindWiresOf(id);
            return true;
        }

        public bool MirrorComponent(string id)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            comp.Mirrored = !comp.Mirrored;
            RebindWiresOf(id);
            return true;
        }

        /// <summary>Connect two endpoints. Both ends must resolve; the wire
        /// polyline is the straight segment between them (bends arrive with
        /// interactive routing — see the requirements roadmap).</summary>
        public SchematicWire AddWire(WireEndpoint start, WireEndpoint end)
        {
            return AddWire(start, end, null);
        }

        /// <summary>A wire from start to end through the user's corner
        /// cells. Every leg is routed by PowerLabGeometry.Route45, so the
        /// corners choose the SHAPE of the path while the algorithm
        /// guarantees the ANGLES — a click on an arbitrary cell can never
        /// produce a slanted segment. No corners = the direct angle-legal
        /// path (which is what the pin-to-pin click produces).</summary>
        public SchematicWire AddWire(WireEndpoint start, WireEndpoint end,
            IList<GridPoint> corners)
        {
            double sx, sy, ex, ey;
            if (!TryResolveEndpoint(start, out sx, out sy)) return null;
            if (!TryResolveEndpoint(end, out ex, out ey)) return null;

            var anchors = new List<GridPoint>();
            anchors.Add(PowerLabGeometry.Snap(sx, sy));
            if (corners != null)
            {
                for (int i = 0; i < corners.Count; i++) anchors.Add(corners[i]);
            }
            anchors.Add(PowerLabGeometry.Snap(ex, ey));

            var wire = new SchematicWire
            {
                Id = NextWireId(),
                Start = start,
                End = end
            };
            if (corners != null)
            {
                for (int i = 0; i < corners.Count; i++)
                    wire.Corners.Add(corners[i]);
            }
            // Round-8: a new wire INHERITS the wire-style popup's
            // current state (the owner's rule) — colour and width come
            // from WireDefaults at creation, never from a hidden fixed
            // default. Later default changes do not restyle old wires.
            if (WireDefaults != null)
            {
                wire.ColorArgb = WireDefaults.ColorArgb;
                if (WireDefaults.DiameterMils > 0.0)
                {
                    wire.DiameterMils = PowerLabWirePhysics
                        .ClampDiameterMils(WireDefaults.DiameterMils);
                }
            }
            List<GridPoint> path = PowerLabGeometry.Route45Chain(anchors,
                BuildWireObstacles(wire));
            for (int i = 0; i < path.Count; i++) wire.Points.Add(path[i]);
            // Two pins on the SAME cell (abutting parts) collapse the
            // path to one point — store it twice so the document stays
            // loadable (the loader requires at least two points).
            if (wire.Points.Count < 2)
            {
                GridPoint only = wire.Points.Count == 1
                    ? wire.Points[0] : anchors[0];
                while (wire.Points.Count < 2) wire.Points.Add(only);
            }
            Wires.Add(wire);
            return wire;
        }

        public bool RemoveWire(string id)
        {
            SchematicWire wire = FindWire(id);
            if (wire == null) return false;
            Wires.Remove(wire);
            return true;
        }

        public NetLabel AddLabel(string text, int x, int y)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            int max = 0;
            for (int i = 0; i < Labels.Count; i++)
            {
                string id = Labels[i] != null ? Labels[i].Id : null;
                if (id == null || !id.StartsWith("lbl", StringComparison.Ordinal))
                    continue;
                int n;
                if (int.TryParse(id.Substring(3), out n) && n > max) max = n;
            }
            string newId;
            do
            {
                max++;
                newId = "lbl" + max.ToString(System.Globalization.CultureInfo.InvariantCulture);
            } while (FindLabel(newId) != null);
            var label = new NetLabel
            {
                Id = newId,
                Text = text.Trim(),
                X = x,
                Y = y
            };
            Labels.Add(label);
            return label;
        }

        // -------------------------------------------------- id allocation

        /// <summary>Next free id for a designator prefix ("R" → "R3" when
        /// R1 and R2 exist). Counters are derived from the sheet itself, so
        /// a loaded document cannot desynchronise from a stored counter.</summary>
        public string NextId(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) prefix = "X";
            int max = 0;
            for (int i = 0; i < Components.Count; i++)
            {
                string id = Components[i].Id;
                if (id == null || !id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string tail = id.Substring(prefix.Length);
                int n;
                if (int.TryParse(tail, out n) && n > max) max = n;
            }
            return prefix + (max + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private string NextWireId()
        {
            int max = 0;
            for (int i = 0; i < Wires.Count; i++)
            {
                string id = Wires[i].Id;
                if (id == null || !id.StartsWith("w", StringComparison.Ordinal)) continue;
                int n;
                if (int.TryParse(id.Substring(1), out n) && n > max) max = n;
            }
            return "w" + (max + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Refresh attached endpoints of one component (after a
        /// move/rotate/mirror): the stored cell of an attached end follows
        /// the pin, and the polyline's first/last point follows the end.</summary>
        public void RebindWiresOf(string componentId)
        {
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire wire = Wires[i];
                RebindEnd(wire, wire.Start, true);
                RebindEnd(wire, wire.End, false);
            }
        }

        /// <summary>Round-20: a probe pad dragged away takes the wire
        /// node WITH it — the kinematic half of probe↔wire stickiness
        /// (the owner: «وقتی پراپ جابجا میشه سیم هم باهاش جابجا بشه»).
        /// Free endpoints and user corners at the cell move; a pad on
        /// a straight run grows a new corner so the path follows.
        /// Pin-attached ends never move — the component owns them.
        /// Every touched wire is fully re-derived (RebuildWire), so
        /// Route45 legality holds. Returns true if any wire moved.</summary>
        public bool MoveWireNode(GridPoint from, GridPoint to)
        {
            if (from.X == to.X && from.Y == to.Y) return false;
            bool changed = false;
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire w = Wires[i];
                if (w == null || w.Points == null) continue;
                bool hit = false;
                if (w.Start != null && !w.Start.Attached
                    && w.Start.X == from.X && w.Start.Y == from.Y)
                {
                    w.Start.X = to.X;
                    w.Start.Y = to.Y;
                    hit = true;
                }
                if (w.End != null && !w.End.Attached
                    && w.End.X == from.X && w.End.Y == from.Y)
                {
                    w.End.X = to.X;
                    w.End.Y = to.Y;
                    hit = true;
                }
                if (w.Corners != null)
                {
                    for (int c = 0; c < w.Corners.Count; c++)
                    {
                        if (w.Corners[c].X == from.X
                            && w.Corners[c].Y == from.Y)
                        {
                            w.Corners[c] = new GridPoint(to.X, to.Y);
                            hit = true;
                        }
                    }
                }
                if (!hit)
                {
                    // The pad sits on a STRAIGHT run of this wire:
                    // grow a corner at the new cell so the path
                    // follows the probe (cable-like behaviour).
                    int idx = w.Points.IndexOf(from);
                    if (idx >= 0)
                    {
                        int pos = 0;
                        if (w.Corners != null)
                        {
                            for (int k = 0; k < idx; k++)
                            {
                                for (int c = 0; c < w.Corners.Count; c++)
                                {
                                    if (w.Corners[c].X == w.Points[k].X
                                        && w.Corners[c].Y == w.Points[k].Y)
                                    {
                                        pos = c + 1;
                                        break;
                                    }
                                }
                            }
                            w.Corners.Insert(pos,
                                new GridPoint(to.X, to.Y));
                        }
                        else
                        {
                            w.Corners = new List<GridPoint>
                            {
                                new GridPoint(to.X, to.Y)
                            };
                        }
                        hit = true;
                    }
                }
                if (hit)
                {
                    RebuildWire(w);
                    changed = true;
                }
            }
            return changed;
        }

        private void RebindEnd(SchematicWire wire, WireEndpoint end, bool isFirst)
        {
            if (end == null || !end.Attached || end.ComponentId == null) return;
            double wx, wy;
            if (!TryResolveEndpoint(end, out wx, out wy)) return;
            GridPoint cell = PowerLabGeometry.Snap(wx, wy);
            end.X = cell.X;
            end.Y = cell.Y;
            RebuildWire(wire);
        }

        /// <summary>Re-derive the whole path from the two endpoints and
        /// the user's stored CORNERS. Rebuilding instead of patching one
        /// leg is what stops a drag from growing the wire: the old
        /// leg-patch kept the previous routed bend as if the user had
        /// chosen it, so every mouse move inserted another zigzag — the
        /// "paint" bug from the owner's screenshot. Route45Chain is
        /// deterministic and translation-equivariant, so an unmoved wire
        /// rebuilds to the exact same points (this runs for every
        /// attached end on every move).</summary>
        private void RebuildWire(SchematicWire wire)
        {
            if (wire.Points == null) wire.Points = new List<GridPoint>();
            List<GridPoint> anchors = BuildWireAnchors(wire);
            if (anchors == null || anchors.Count == 0) return;

            List<GridPoint> path = PowerLabGeometry.Route45Chain(anchors,
                BuildWireObstacles(wire));
            wire.Points.Clear();
            for (int i = 0; i < path.Count; i++) wire.Points.Add(path[i]);
            if (wire.Points.Count < 2)
            {
                GridPoint only = anchors[0];
                while (wire.Points.Count < 2) wire.Points.Add(only);
            }
        }

        // --------------------------------------------- wire physics

        /// <summary>The wire's real length in mm, under the scale law
        /// (resistor pin span = 10 mm, so 1 cell = 5/3 mm).</summary>
        public double WireLengthMm(SchematicWire wire)
        {
            if (wire == null) return 0.0;
            // R83: the user-set copper length wins over the routed
            // geometry (the properties length field is authoritative).
            if (wire.LengthMmOverride > 0.0)
                return wire.LengthMmOverride;
            return PowerLabWirePhysics.LengthMm(wire.Points);
        }

        /// <summary>The wire's effective width: its own when set, the
        /// sheet default otherwise (clamped to the legal range).</summary>
        public double WireDiameterMils(SchematicWire wire)
        {
            if (wire != null && wire.DiameterMils > 0.0)
                return PowerLabWirePhysics.ClampDiameterMils(wire.DiameterMils);
            if (WireDefaults != null && WireDefaults.DiameterMils > 0.0)
                return PowerLabWirePhysics.ClampDiameterMils(
                    WireDefaults.DiameterMils);
            return PowerLabWirePhysics.DefaultDiameterMils;
        }

        /// <summary>Apply a style to the given wires (null = all).
        /// diameterMils: &lt; 0 leaves the width untouched, 0 resets to
        /// the sheet default, &gt; 0 sets it. applyColor picks the
        /// colour (null colour = back to default).</summary>
        public void SetWireStyle(IList<string> wireIds, double diameterMils,
            bool applyColor, int? colorArgb)
        {
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire wire = Wires[i];
                if (wireIds != null && !wireIds.Contains(wire.Id)) continue;
                if (diameterMils >= 0.0)
                {
                    wire.DiameterMils = diameterMils > 0.0
                        ? PowerLabWirePhysics.ClampDiameterMils(diameterMils)
                        : 0.0;
                }
                if (applyColor) wire.ColorArgb = colorArgb;
            }
        }

        /// <summary>Set the sheet-wide defaults used by NEW wires
        /// (same diameter semantics as SetWireStyle).</summary>
        public void SetWireDefaults(double diameterMils, bool applyColor,
            int? colorArgb)
        {
            if (WireDefaults == null)
                WireDefaults = WireStyleDefaults.CreateStandard();
            if (diameterMils >= 0.0)
            {
                WireDefaults.DiameterMils = diameterMils > 0.0
                    ? PowerLabWirePhysics.ClampDiameterMils(diameterMils)
                    : PowerLabWirePhysics.DefaultDiameterMils;
            }
            if (applyColor) WireDefaults.ColorArgb = colorArgb;
        }

        /// <summary>Tick every wire's thermal model with the document
        /// ambient and the engine's per-wire current. Returns the ids
        /// that MELTED during this tick (newly open circuits). The
        /// simulation does not stop — the wire opens, the equations
        /// take the hit, the user sees the cut: the pause-like fault
        /// the contract describes.</summary>
        public List<string> AdvanceWireThermals(double dtSeconds,
            double temperatureC, double humidityPercent,
            Func<SchematicWire, double> currentOf,
            IList<SchematicWire> wires = null)
        {
            var melted = new List<string>();
            if (wires == null) wires = Wires;
            for (int i = 0; i < wires.Count; i++)
            {
                SchematicWire wire = wires[i];
                if (wire == null || wire.Broken) continue;
                double current = currentOf != null ? currentOf(wire) : 0.0;
                wire.ThermalStress = PowerLabWirePhysics.ThermalStep(
                    wire.ThermalStress, current, WireDiameterMils(wire),
                    temperatureC, humidityPercent, dtSeconds);
                if (wire.ThermalStress >= PowerLabWirePhysics.MeltStress)
                {
                    wire.Broken = true;
                    melted.Add(wire.Id);
                }
            }
            return melted;
        }

        /// <summary>Foreign component bodies as router obstacle cells:
        /// every part's world box inflated by one cell, EXCEPT the two
        /// parts this wire connects — a wire may hug its own parts, and
        /// it must never cut through a neighbour's body.</summary>
        private HashSet<GridPoint> BuildWireObstacles(SchematicWire wire)
        {
            string ownA = wire.Start != null ? wire.Start.ComponentId : null;
            string ownB = wire.End != null ? wire.End.ComponentId : null;
            return BuildObstaclesExcluding(ownA, ownB);
        }

        /// <summary>The obstacle set for the router: all foreign bodies,
        /// the wire's own two parts left free. Also serves the canvas
        /// preview (RoutePreviewChain) so preview and committed path
        /// agree — no jump on the final click.</summary>
        private HashSet<GridPoint> BuildObstaclesExcluding(string ownA,
            string ownB)
        {
            var blocked = new HashSet<GridPoint>();
            for (int i = 0; i < Components.Count; i++)
            {
                SchematicComponent comp = Components[i];
                if (comp == null || comp.Id == ownA || comp.Id == ownB)
                    continue;
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null) continue;
                double minX, minY, maxX, maxY;
                GetWorldBounds(comp, part, out minX, out minY,
                    out maxX, out maxY);
                int x0 = (int)Math.Floor(minX) - 1;
                int y0 = (int)Math.Floor(minY) - 1;
                int x1 = (int)Math.Ceiling(maxX) + 1;
                int y1 = (int)Math.Ceiling(maxY) + 1;
                for (int x = x0; x <= x1; x++)
                {
                    for (int y = y0; y <= y1; y++)
                    {
                        blocked.Add(new GridPoint(x, y));
                    }
                }
            }
            return blocked;
        }

        /// <summary>Obstacle-aware chain for the live wire preview —
        /// the dashed line takes the exact path the committed wire will
        /// store, so nothing "jumps" on the final click.</summary>
        public List<GridPoint> RoutePreviewChain(IList<GridPoint> anchors,
            string ownA, string ownB)
        {
            return PowerLabGeometry.Route45Chain(anchors,
                BuildObstaclesExcluding(ownA, ownB));
        }

        /// <summary>The anchor list routing goes through: resolved
        /// start cell, the user's corners, resolved end cell. Leg i
        /// connects anchors[i] -> anchors[i+1]. Null when an ATTACHED
        /// end cannot resolve (dangling id).</summary>
        private List<GridPoint> BuildWireAnchors(SchematicWire wire)
        {
            double sx, sy, ex, ey;
            if (!TryResolveEndpoint(wire.Start, out sx, out sy)) return null;
            if (!TryResolveEndpoint(wire.End, out ex, out ey)) return null;
            var anchors = new List<GridPoint>();
            anchors.Add(PowerLabGeometry.Snap(sx, sy));
            if (wire.Corners != null)
            {
                for (int i = 0; i < wire.Corners.Count; i++)
                    anchors.Add(wire.Corners[i]);
            }
            anchors.Add(PowerLabGeometry.Snap(ex, ey));
            return anchors;
        }

        /// <summary>Where each anchor landed inside the routed Points
        /// (chain order is anchor order). Maps a rendered segment back
        /// to the leg that produced it.</summary>
        private static void LocateAnchorIndices(SchematicWire wire,
            List<GridPoint> anchors, int[] idx)
        {
            idx[0] = 0;
            for (int i = 1; i < anchors.Count; i++)
            {
                int found = -1;
                for (int k = idx[i - 1]; k < wire.Points.Count; k++)
                {
                    if (wire.Points[k] == anchors[i])
                    {
                        found = k;
                        break;
                    }
                }
                idx[i] = found >= 0 ? found : wire.Points.Count - 1;
            }
        }

        /// <summary>Hit-test a wire: which LEG (anchor pair) the click
        /// landed on. The leg index is stable across re-routes (the
        /// anchor count never changes), which a raw segment index is
        /// not — a rebuild can shift segments, never anchors.</summary>
        public SchematicWire FindWireSegmentAt(double wx, double wy,
            double tolerance, out int leg)
        {
            leg = -1;
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire wire = Wires[i];
                if (wire.Points == null || wire.Points.Count < 2) continue;
                int hitSeg = -1;
                for (int j = 0; j + 1 < wire.Points.Count; j++)
                {
                    GridPoint a = wire.Points[j];
                    GridPoint b = wire.Points[j + 1];
                    if (PowerLabGeometry.PointOnSegment(wx, wy,
                        a.X, a.Y, b.X, b.Y, tolerance))
                    {
                        hitSeg = j;
                        break;
                    }
                }
                if (hitSeg < 0) continue;

                List<GridPoint> anchors = BuildWireAnchors(wire);
                if (anchors == null || anchors.Count < 2) continue;
                int[] idx = new int[anchors.Count];
                LocateAnchorIndices(wire, anchors, idx);
                for (int L = 0; L + 1 < anchors.Count; L++)
                {
                    if (hitSeg >= idx[L] && hitSeg < idx[L + 1])
                    {
                        leg = L;
                        return wire;
                    }
                }
                leg = 0;
                return wire;
            }
            return null;
        }

        private static bool IsMovableAnchor(SchematicWire wire,
            List<GridPoint> anchors, int i)
        {
            if (i == 0) return wire.Start != null && !wire.Start.Attached;
            if (i == anchors.Count - 1) return wire.End != null && !wire.End.Attached;
            return true; // a user corner always moves
        }

        /// <summary>Can this leg move at all? A leg whose two anchors
        /// are both attached pins is fully constrained — dragging it
        /// must do NOTHING: never detach, never pretend.</summary>
        public bool IsWireLegMovable(string wireId, int leg)
        {
            SchematicWire wire = FindWire(wireId);
            if (wire == null || leg < 0) return false;
            List<GridPoint> anchors = BuildWireAnchors(wire);
            if (anchors == null || leg + 1 >= anchors.Count) return false;
            return IsMovableAnchor(wire, anchors, leg)
                || IsMovableAnchor(wire, anchors, leg + 1);
        }

        /// <summary>Move ONE leg of a wire (the piece the user grabbed)
        /// by (dx, dy) cells. Attached ends NEVER move — a pin is a
        /// main node and stays; only corners and free ends translate,
        /// and the path re-routes from the anchors. Returns false when
        /// the leg is fully pinned (nothing moved).</summary>
        public bool DragWireSegment(string wireId, int leg, int dx, int dy)
        {
            SchematicWire wire = FindWire(wireId);
            if (wire == null || leg < 0) return false;
            List<GridPoint> anchors = BuildWireAnchors(wire);
            if (anchors == null || leg + 1 >= anchors.Count) return false;
            if (dx == 0 && dy == 0) return true;

            bool moved = false;
            if (IsMovableAnchor(wire, anchors, leg))
                moved = MoveAnchor(wire, leg, anchors, dx, dy) || moved;
            if (IsMovableAnchor(wire, anchors, leg + 1))
                moved = MoveAnchor(wire, leg + 1, anchors, dx, dy) || moved;
            if (!moved) return false;
            RebuildWire(wire);
            return true;
        }

        private static bool MoveAnchor(SchematicWire wire, int i,
            List<GridPoint> anchors, int dx, int dy)
        {
            if (i == 0)
            {
                if (wire.Start == null || wire.Start.Attached) return false;
                wire.Start.X += dx;
                wire.Start.Y += dy;
                return true;
            }
            if (i == anchors.Count - 1)
            {
                if (wire.End == null || wire.End.Attached) return false;
                wire.End.X += dx;
                wire.End.Y += dy;
                return true;
            }
            wire.Corners[i - 1] = new GridPoint(
                wire.Corners[i - 1].X + dx,
                wire.Corners[i - 1].Y + dy);
            return true;
        }

        /// <summary>The electrical hot-spot snap (Altium's electrical
        /// grid, researched round-9): a cell within ONE cell of a
        /// component pin — pads win — or another wire's path moves onto
        /// it; a cell already electrical, or far from everything, does
        /// not move. `exclude` keeps a wire's own body out of its own
        /// end's scan (an end always sits on its own path).</summary>
        public GridPoint SnapCellToElectrical(GridPoint cell,
            SchematicWire exclude)
        {
            for (int c = 0; c < Components.Count; c++)
            {
                SchematicComponent comp = Components[c];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null || part.Pins == null) continue;
                for (int p = 0; p < part.Pins.Length; p++)
                {
                    double px, py;
                    if (!comp.TryPinWorld(part, part.Pins[p].Id,
                            out px, out py)) continue;
                    GridPoint pin = PowerLabGeometry.Snap(px, py);
                    if (WithinOne(cell, pin)) return pin;
                }
            }
            int[] stepX = { 0, 1, -1, 0, 0, 1, 1, -1, -1 };
            int[] stepY = { 0, 0, 0, 1, -1, 1, -1, 1, -1 };
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire wire = Wires[i];
                if (wire == exclude || wire.Points == null
                    || wire.Broken) continue;
                for (int k = 0; k < 9; k++)
                {
                    GridPoint cand = new GridPoint(cell.X + stepX[k],
                        cell.Y + stepY[k]);
                    for (int j = 0; j + 1 < wire.Points.Count; j++)
                    {
                        GridPoint a = wire.Points[j];
                        GridPoint b = wire.Points[j + 1];
                        if (PowerLabGeometry.PointOnSegment(cand.X,
                                cand.Y, a.X, a.Y, b.X, b.Y, 1e-9))
                        {
                            return cand;
                        }
                    }
                }
            }
            return cell;
        }

        private static bool WithinOne(GridPoint a, GridPoint b)
        {
            int dx = a.X - b.X;
            if (dx < 0) dx = -dx;
            int dy = a.Y - b.Y;
            if (dy < 0) dy = -dy;
            return dx <= 1 && dy <= 1;
        }

        /// <summary>Snap one FREE end onto the pad or wire body it is
        /// touching — the interlock the owner asked for. Returns the
        /// snapped end (0 = start, 1 = end) or -1 when nothing moved.
        /// Attached ends never move (the pin owns them).</summary>
        public int SnapWireEnd(string wireId, int whichEnd)
        {
            SchematicWire wire = FindWire(wireId);
            if (wire == null) return -1;
            WireEndpoint end = whichEnd == 0 ? wire.Start : wire.End;
            if (end == null || end.Attached) return -1;
            double wx, wy;
            if (!TryResolveEndpoint(end, out wx, out wy)) return -1;
            GridPoint cell = PowerLabGeometry.Snap(wx, wy);
            GridPoint target = SnapCellToElectrical(cell, wire);
            if (target.X == cell.X && target.Y == cell.Y) return -1;
            end.X = target.X;
            end.Y = target.Y;
            RebuildWire(wire);
            return whichEnd;
        }

        /// <summary>Snap BOTH free ends of a wire; true when either
        /// moved (one undo step covers it — the drag that caused it
        /// already pushed).</summary>
        public bool SnapWireEnds(string wireId)
        {
            bool moved = SnapWireEnd(wireId, 0) >= 0;
            moved = SnapWireEnd(wireId, 1) >= 0 || moved;
            return moved;
        }

        /// <summary>Altium's vertex grab (round-9 research): is this
        /// anchor free to move? Attached pins refuse.</summary>
        public bool IsWireVertexMovable(string wireId, int vertex)
        {
            SchematicWire wire = FindWire(wireId);
            if (wire == null || vertex < 0) return false;
            List<GridPoint> anchors = BuildWireAnchors(wire);
            if (anchors == null || vertex >= anchors.Count) return false;
            return IsMovableAnchor(wire, anchors, vertex);
        }

        /// <summary>Move ONLY the grabbed vertex: its two segments
        /// re-angle, every other anchor stays — the exact-edit the
        /// owner asked for ("it changed everywhere except where it
        /// should"). Refuses on a pinned vertex instead of detaching.</summary>
        public bool DragWireVertex(string wireId, int vertex, int dx, int dy)
        {
            SchematicWire wire = FindWire(wireId);
            if (wire == null || vertex < 0) return false;
            List<GridPoint> anchors = BuildWireAnchors(wire);
            if (anchors == null || vertex >= anchors.Count) return false;
            if (dx == 0 && dy == 0) return true;
            if (!IsMovableAnchor(wire, anchors, vertex)) return false;
            MoveAnchor(wire, vertex, anchors, dx, dy);
            RebuildWire(wire);
            return true;
        }

        /// <summary>Straighten the grabbed leg: drop the user corners
        /// that bound it (never a pin) and re-route. Two pinned ends =
        /// already straight = false.</summary>
        public bool StraightenWireLeg(string wireId, int leg)
        {
            SchematicWire wire = FindWire(wireId);
            if (wire == null || leg < 0) return false;
            List<GridPoint> anchors = BuildWireAnchors(wire);
            if (anchors == null || leg + 1 >= anchors.Count) return false;
            int last = anchors.Count - 1;
            int hi = Math.Max(leg, leg + 1);
            int lo = Math.Min(leg, leg + 1);
            bool any = false;
            if (hi != 0 && hi != last)
            {
                wire.Corners.RemoveAt(hi - 1);
                any = true;
            }
            if (lo != 0 && lo != last)
            {
                wire.Corners.RemoveAt(lo - 1);
                any = true;
            }
            if (!any) return false;
            RebuildWire(wire);
            return true;
        }

        /// <summary>The rendered segment range [first..last] the leg
        /// currently occupies — for highlighting the grabbed piece.</summary>
        public void GetWireLegSegmentRange(SchematicWire wire, int leg,
            out int firstSeg, out int lastSeg)
        {
            firstSeg = -1;
            lastSeg = -1;
            if (wire == null || wire.Points == null || leg < 0) return;
            List<GridPoint> anchors = BuildWireAnchors(wire);
            if (anchors == null || leg + 1 >= anchors.Count) return;
            int[] idx = new int[anchors.Count];
            LocateAnchorIndices(wire, anchors, idx);
            firstSeg = idx[leg];
            lastSeg = idx[leg + 1] - 1;
        }

        /// <summary>Whole-wire translation of the parts that MAY move
        /// (corners + free ends). Attached ends stay on their pins —
        /// when the pin's component moves, RebindWiresOf re-routes the
        /// same anchors. Used by group drags.</summary>
        public void TranslateWire(string wireId, int dx, int dy)
        {
            if (dx == 0 && dy == 0) return;
            SchematicWire wire = FindWire(wireId);
            if (wire == null) return;
            if (wire.Corners != null)
            {
                for (int i = 0; i < wire.Corners.Count; i++)
                {
                    wire.Corners[i] = new GridPoint(
                        wire.Corners[i].X + dx,
                        wire.Corners[i].Y + dy);
                }
            }
            if (wire.Start != null && !wire.Start.Attached)
            {
                wire.Start.X += dx;
                wire.Start.Y += dy;
            }
            if (wire.End != null && !wire.End.Attached)
            {
                wire.End.X += dx;
                wire.End.Y += dy;
            }
            RebuildWire(wire);
        }

        // ------------------------------------------------- sheet graphics

        public SheetMarkup AddMarkup(SheetMarkupKind kind, int x, int y,
            int x2, int y2, bool dashed, string text)
        {
            return AddMarkup(kind, x, y, x2, y2, dashed, text, null);
        }

        /// <summary>The full constructor: `points` carries a Line's
        /// polyline vertices (null = the legacy two-point line); the
        /// bounding box X/Y..X2/Y2 is derived from them so selection,
        /// marquee and dragging work without knowing about points.</summary>
        public SheetMarkup AddMarkup(SheetMarkupKind kind, int x, int y,
            int x2, int y2, bool dashed, string text,
            List<GridPoint> points)
        {
            var m = new SheetMarkup
            {
                Id = NextMarkupId(),
                Kind = kind,
                X = x,
                Y = y,
                X2 = x2,
                Y2 = y2,
                Dashed = dashed,
                Text = text ?? string.Empty,
                Points = points != null && points.Count >= 2
                    ? new List<GridPoint>(points) : null
            };
            if (m.Points != null)
            {
                int minX = m.Points[0].X, maxX = m.Points[0].X;
                int minY = m.Points[0].Y, maxY = m.Points[0].Y;
                for (int i = 1; i < m.Points.Count; i++)
                {
                    if (m.Points[i].X < minX) minX = m.Points[i].X;
                    if (m.Points[i].X > maxX) maxX = m.Points[i].X;
                    if (m.Points[i].Y < minY) minY = m.Points[i].Y;
                    if (m.Points[i].Y > maxY) maxY = m.Points[i].Y;
                }
                m.X = minX;
                m.Y = minY;
                m.X2 = maxX;
                m.Y2 = maxY;
            }
            Markups.Add(m);
            return m;
        }

        public SheetMarkup FindMarkup(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Markups.Count; i++)
            {
                if (Markups[i].Id == id) return Markups[i];
            }
            return null;
        }

        private static bool InBox(SheetMarkup m, double wx, double wy,
            double tolerance)
        {
            double minX = Math.Min(m.X, m.X2);
            double maxX = Math.Max(m.X, m.X2);
            double minY = Math.Min(m.Y, m.Y2);
            double maxY = Math.Max(m.Y, m.Y2);
            return wx >= minX - tolerance && wx <= maxX + tolerance
                && wy >= minY - tolerance && wy <= maxY + tolerance;
        }

        /// <summary>Text notes only — the canvas hit-tests these BEFORE
        /// wires (an annotation sits on top of what it labels).</summary>
        public SheetMarkup FindTextAt(double wx, double wy, double tolerance)
        {
            for (int i = Markups.Count - 1; i >= 0; i--)
            {
                SheetMarkup m = Markups[i];
                if (m.Kind == SheetMarkupKind.Text && InBox(m, wx, wy, tolerance))
                    return m;
            }
            return null;
        }

        /// <summary>Lines and rectangles only — the canvas hit-tests
        /// these AFTER wires (electrical first, decoration second).</summary>
        public SheetMarkup FindShapeAt(double wx, double wy, double tolerance)
        {
            for (int i = Markups.Count - 1; i >= 0; i--)
            {
                SheetMarkup m = Markups[i];
                if (m.Kind == SheetMarkupKind.Rectangle
                    || m.Kind == SheetMarkupKind.Text)
                {
                    // Text notes hit on their box too — skipping them
                    // here was why a placed note could not be picked,
                    // moved or edited (the owner's round-11 complaint).
                    if (InBox(m, wx, wy, tolerance)) return m;
                }
                else if (m.Points != null && m.Points.Count >= 2)
                {
                    // A polyline is hit on its actual runs, not on the
                    // bbox diagonal.
                    for (int k = 0; k + 1 < m.Points.Count; k++)
                    {
                        if (PowerLabGeometry.PointOnSegment(wx, wy,
                            m.Points[k].X, m.Points[k].Y,
                            m.Points[k + 1].X, m.Points[k + 1].Y,
                            tolerance)) return m;
                    }
                }
                else if (PowerLabGeometry.PointOnSegment(wx, wy,
                    m.X, m.Y, m.X2, m.Y2, tolerance))
                {
                    return m;
                }
            }
            return null;
        }

        public bool MoveMarkup(string id, int dx, int dy)
        {
            SheetMarkup m = FindMarkup(id);
            if (m == null || (dx == 0 && dy == 0)) return false;
            m.X += dx;
            m.Y += dy;
            m.X2 += dx;
            m.Y2 += dy;
            if (m.Points != null)
            {
                for (int i = 0; i < m.Points.Count; i++)
                {
                    m.Points[i] = new GridPoint(m.Points[i].X + dx,
                        m.Points[i].Y + dy);
                }
            }
            return true;
        }

        public bool RemoveMarkup(string id)
        {
            SheetMarkup m = FindMarkup(id);
            if (m == null) return false;
            return Markups.Remove(m);
        }

        /// <summary>Remove a probe / net label by id (round-17).</summary>
        public bool RemoveLabel(string id)
        {
            if (id == null || Labels == null) return false;
            for (int i = 0; i < Labels.Count; i++)
            {
                if (Labels[i] != null && Labels[i].Id == id)
                {
                    Labels.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Find a probe / net label by id, or null.</summary>
        public NetLabel FindLabel(string id)
        {
            if (id == null || Labels == null) return null;
            for (int i = 0; i < Labels.Count; i++)
            {
                if (Labels[i] != null && Labels[i].Id == id)
                    return Labels[i];
            }
            return null;
        }

        /// <summary>Set a text note's height in device px at zoom 1
        /// (0 returns to the 11 px default).</summary>
        public bool SetMarkupTextHeight(string id, int heightPx)
        {
            SheetMarkup m = FindMarkup(id);
            if (m == null || m.Kind != SheetMarkupKind.Text) return false;
            m.TextHeight = heightPx < 0 ? 0 : heightPx;
            return true;
        }

        /// <summary>Toggle a rectangle's solid fill (the Altium Fill
        /// property).</summary>
        public bool SetMarkupFill(string id, bool fill)
        {
            SheetMarkup m = FindMarkup(id);
            if (m == null || m.Kind != SheetMarkupKind.Rectangle) return false;
            m.Fill = fill;
            return true;
        }

        /// <summary>Edit a text note's string; the hit box regrows from
        /// the anchor (down-right, ~0.6 cell per character).</summary>
        public bool SetMarkupText(string id, string text)
        {
            SheetMarkup m = FindMarkup(id);
            if (m == null || m.Kind != SheetMarkupKind.Text) return false;
            string value = text ?? string.Empty;
            m.Text = value;
            m.X2 = m.X + Math.Max(3,
                (int)Math.Ceiling(value.Length * 0.6));
            m.Y2 = m.Y + 1;
            return true;
        }

        private string NextMarkupId()
        {
            int max = 0;
            for (int i = 0; i < Markups.Count; i++)
            {
                string id = Markups[i].Id;
                if (id == null || !id.StartsWith("g", StringComparison.Ordinal))
                    continue;
                int n;
                if (int.TryParse(id.Substring(1), out n) && n > max) max = n;
            }
            return "g" + (max + 1).ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
