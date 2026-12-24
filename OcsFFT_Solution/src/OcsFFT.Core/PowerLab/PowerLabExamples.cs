namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>Round-62: the built-in example circuits, REBUILT
    /// as REAL WIRED LOOPS (round-39 built them from net labels
    /// only — no visible wire ever connected the parts, so the
    /// sheet read as floating symbols with text). The standard
    /// test set stays (1 kΩ / 470 Ω, 100 nF, 100 mH, 1.6 kHz
    /// sine ≈ every corner / resonance of the trio), wired with
    /// OSCILLOSCOPE PROBES instead of meters: each probe feeds
    /// its Scope channel live, the reactive part gets its own
    /// channel, and the series resistor's channel IS the branch
    /// current (V_R / R, the ammeter's job without the ammeter).
    ///
    /// Layout law (clean, readable, Route45-legal): the source
    /// stands at the left, the series chain runs along the top
    /// rail (y = -6), the return runs along the bottom rail
    /// (y = +6) into the ground pin, and each probe sits directly
    /// under/over its part with two short vertical stubs onto
    /// the part's own pin cells — the probe is visibly plugged
    /// across the part it reads. Component cells follow the
    /// engine's pin-offset law (passive pins at ±3 horizontally,
    /// probe tip/clip at ±3, ground at the cell, source + at
    /// (0,-3) / − at (0,+3)).
    ///
    /// Round-62 adds "SP": the owner's own bench test as an
    /// example — ONE sine source straight into CH1 (1 Vpk,
    /// 100 kHz, 50 Ω generator impedance), the sheet he sweeps
    /// 100 kHz → 800 kHz on. The probe is a real load there
    /// (1 MΩ // 10 pF), which is the point of the exercise.</summary>
    public static class PowerLabExamples
    {
        /// <summary>Stable ids, in tree order.</summary>
        public static readonly string[] Ids = { "RC", "RL", "RCL", "SP" };

        public static string TitleOf(string id)
        {
            if (id == "RL") return "Example RL";
            if (id == "RCL") return "Example RCL";
            if (id == "SP") return "Example — sine source & probe";
            return "Example RC";
        }

        /// <summary>The button label inside the EXAMPLES branch.</summary>
        public static string LabelOf(string id)
        {
            if (id == "RL") return "RL — series inductor";
            if (id == "RCL") return "RCL — series resonance";
            if (id == "SP") return "Sine + probe — source check";
            return "RC — low-pass at fc";
        }

        public static string DescriptionOf(string id)
        {
            if (id == "RL")
                return "1 kΩ + 100 mH at 1.6 kHz (f_L ≈ 1.59 kHz) — "
                    + "CH1 across the inductor, CH2 across the "
                    + "resistor (∝ branch current)";
            if (id == "RCL")
                return "470 Ω + 100 nF + 100 mH in series, driven at "
                    + "1.6 kHz (f₀ ≈ 1.59 kHz) — CH1 on the cap, CH2 "
                    + "on the inductor, CH3 across the resistor "
                    + "(∝ branch current)";
            if (id == "SP")
                return "1 Vpk sine at 100 kHz (50 Ω generator) "
                    + "straight into CH1 — the bench source check: "
                    + "sweep the frequency up toward 800 kHz+ and "
                    + "watch the probe channel (the probe loads "
                    + "the source 1 MΩ // 10 pF, like the real x1)";
            return "1 kΩ + 100 nF at 1.6 kHz (f_c ≈ 1.59 kHz) — the "
                + "classic RC low-pass; CH1 across the cap, CH2 "
                + "across the resistor (∝ branch current)";
        }

        /// <summary>Populate a fresh sheet with the example circuit.</summary>
        public static void Populate(string id, SchematicSheet sheet)
        {
            if (sheet == null) return;
            if (id == "RL") { BuildRl(sheet); return; }
            if (id == "RCL") { BuildRcl(sheet); return; }
            if (id == "SP") { BuildSp(sheet); return; }
            BuildRc(sheet);
        }

        /// <summary>RC: V1 → R1 → C1 → GND along the rails. CH1
        /// across the cap (the low-pass output), CH2 across the
        /// resistor (branch current). 6 parts, 8 wires.</summary>
        private static void BuildRc(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 8, -6);
            SchematicComponent c1 = sheet.AddComponent("cap", 16, -6);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 16, -11);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 8, -1);
            Source(v1, "1600");
            r1.Value = "1k";
            c1.Value = "100n";

            Wire(sheet, v1, "pos", r1, "1", 0, -6);   // top rail out
            Wire(sheet, r1, "2", c1, "1");            // chain
            Wire(sheet, c1, "2", g1, "g", 19, 6);     // right + bottom rail home
            Wire(sheet, v1, "neg", g1, "g");          // return leg
            Stub(sheet, ch1, "1", 13, -6);            // CH1 tip → cap +
            Stub(sheet, ch1, "2", 19, -6);            // CH1 clip → cap −
            Stub(sheet, ch2, "1", 5, -6);             // CH2 tip → R in
            Stub(sheet, ch2, "2", 11, -6);            // CH2 clip → R out
        }

        /// <summary>RL: the same rails with L1 in the capacitor's
        /// place — CH1 across the inductor, CH2 across the
        /// resistor. 6 parts, 8 wires.</summary>
        private static void BuildRl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 8, -6);
            SchematicComponent l1 = sheet.AddComponent("ind", 16, -6);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 16, -11);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 8, -1);
            Source(v1, "1600");
            r1.Value = "1k";
            l1.Value = "100m";

            Wire(sheet, v1, "pos", r1, "1", 0, -6);
            Wire(sheet, r1, "2", l1, "1");
            Wire(sheet, l1, "2", g1, "g", 19, 6);
            Wire(sheet, v1, "neg", g1, "g");
            Stub(sheet, ch1, "1", 13, -6);
            Stub(sheet, ch1, "2", 19, -6);
            Stub(sheet, ch2, "1", 5, -6);
            Stub(sheet, ch2, "2", 11, -6);
        }

        /// <summary>RCL: V1 → R1 → C1 → L1 → GND in series along
        /// the top rail (each part its own cell, each junction a
        /// short horizontal wire). CH1 across the capacitor, CH2
        /// across the inductor, CH3 across the resistor (the
        /// branch current). 8 parts, 11 wires.</summary>
        private static void BuildRcl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 8, -6);
            SchematicComponent c1 = sheet.AddComponent("cap", 16, -6);
            SchematicComponent l1 = sheet.AddComponent("ind", 24, -6);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 16, -11);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 24, -11);
            SchematicComponent ch3 = sheet.AddComponent("ch3", 8, -1);
            Source(v1, "1600");
            r1.Value = "470";
            c1.Value = "100n";
            l1.Value = "100m";

            Wire(sheet, v1, "pos", r1, "1", 0, -6);
            Wire(sheet, r1, "2", c1, "1");
            Wire(sheet, c1, "2", l1, "1");
            Wire(sheet, l1, "2", g1, "g", 27, 6);
            Wire(sheet, v1, "neg", g1, "g");
            Stub(sheet, ch1, "1", 13, -6);
            Stub(sheet, ch1, "2", 19, -6);
            Stub(sheet, ch2, "1", 21, -6);
            Stub(sheet, ch2, "2", 27, -6);
            Stub(sheet, ch3, "1", 5, -6);
            Stub(sheet, ch3, "2", 11, -6);
        }

        /// <summary>SP (round-62): the owner's bench test — one
        /// sine source straight into CH1. 1 Vpk at 100 kHz behind
        /// a real 50 Ω generator impedance; CH1 (1 MΩ // 10 pF x1
        /// loading, its own ground clip to the source's return)
        /// reads the terminals. The frequency slider window opens
        /// at the example's own 100 kHz so the sweep the owner
        /// runs (100 kHz → 800 kHz+) starts where the sheet
        /// starts. 3 parts, 3 wires.</summary>
        private static void BuildSp(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 8, -6);
            v1.Value = "SINE(0 1 100000)";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
            v1.SourceRpOhm = 50.0;   // a function generator, honestly
            v1.SourceRnOhm = 0.0;
            v1.SourceVarFreqHz = 100000.0;

            Wire(sheet, v1, "pos", ch1, "1", 0, -6);  // top rail to the tip
            Wire(sheet, ch1, "2", g1, "g", 11, 6);    // clip home along y=6
            Wire(sheet, v1, "neg", g1, "g");          // source return
        }

        /// <summary>Clean deterministic source: no ripple, no noise —
        /// the probes (and his readings) should show the waveform,
        /// not the generator's imperfections. All three RLC
        /// examples run at 1.6 kHz — the shared corner/resonance
        /// of the standard R/L/C set (f = 1/(2πRC) = R/(2πL) =
        /// 1/(2π√LC) ≈ 1.59 kHz).</summary>
        private static void Source(SchematicComponent v1, string hz)
        {
            v1.Value = "SINE(0 10 " + hz + ")";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
        }

        /// <summary>One pin-to-pin wire, optionally through ONE
        /// user corner (the L-shaped rail turns). Route45Chain
        /// inside AddWire keeps every leg angle-legal.</summary>
        private static void Wire(SchematicSheet sheet,
            SchematicComponent a, string pinA,
            SchematicComponent b, string pinB, int cornerX, int cornerY)
        {
            sheet.AddWire(WireEndpoint.OnPin(a.Id, pinA),
                WireEndpoint.OnPin(b.Id, pinB),
                new GridPoint[] { new GridPoint(cornerX, cornerY) });
        }

        private static void Wire(SchematicSheet sheet,
            SchematicComponent a, string pinA,
            SchematicComponent b, string pinB)
        {
            sheet.AddWire(WireEndpoint.OnPin(a.Id, pinA),
                WireEndpoint.OnPin(b.Id, pinB));
        }

        /// <summary>A probe lead: pin-attached at the probe,
        /// free-ended exactly ON the measured part's pin cell —
        /// the engine's vertex law joins them into one net.</summary>
        private static void Stub(SchematicSheet sheet,
            SchematicComponent probe, string pin, int x, int y)
        {
            sheet.AddWire(WireEndpoint.OnPin(probe.Id, pin),
                WireEndpoint.OnCell(x, y));
        }
    }
}
