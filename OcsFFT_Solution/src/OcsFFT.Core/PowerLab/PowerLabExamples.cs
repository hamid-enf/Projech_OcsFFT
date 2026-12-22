namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>Round-39: the built-in example circuits — RC, RL and
    /// RCL on ONE standard test set (1 kΩ / 470 Ω, 100 nF, 100 mH,
    /// 1.6 kHz sine ≈ every corner / resonance of the trio), wired
    /// with OSCILLOSCOPE PROBES instead of meters (the owner's
    /// «آمپرمترها و ولتمترها رو بردار، به جاش چنل‌های اسکوپ رو بذار»):
    /// each probe feeds its Scope channel live, so the same sheet he
    /// runs his test series on is the sheet the scope reads. Probe
    /// placement is the informative one — the reactive part gets its
    /// own channel, and the series resistor's channel IS the branch
    /// current (V_R / R, the ammeter's job without the ammeter).
    /// Everything connects through net labels — the engine's label
    /// law forms the net from two same-text labels on different
    /// pins, so there is no routing to go wrong and the sheet stays
    /// readable.</summary>
    public static class PowerLabExamples
    {
        /// <summary>Stable ids, in tree order.</summary>
        public static readonly string[] Ids = { "RC", "RL", "RCL" };

        public static string TitleOf(string id)
        {
            if (id == "RL") return "Example RL";
            if (id == "RCL") return "Example RCL";
            return "Example RC";
        }

        /// <summary>The button label inside the EXAMPLES branch.</summary>
        public static string LabelOf(string id)
        {
            if (id == "RL") return "RL — series inductor";
            if (id == "RCL") return "RCL — series resonance";
            return "RC — charging curve";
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
            return "1 kΩ + 100 nF at 1.6 kHz (f_c ≈ 1.59 kHz) — the "
                + "classic RC curve; CH1 across the cap, CH2 across "
                + "the resistor (∝ branch current)";
        }

        /// <summary>Populate a fresh sheet with the example circuit.
        /// Component cells follow the engine's pin-offset law (passive
        /// pins at ±3 horizontally, probe tip/clip at ±3, ground at
        /// the cell).</summary>
        public static void Populate(string id, SchematicSheet sheet)
        {
            if (sheet == null) return;
            if (id == "RL") { BuildRl(sheet); return; }
            if (id == "RCL") { BuildRcl(sheet); return;
            }
            BuildRc(sheet);
        }

        /// <summary>RC: V1 → R1 → C1 → GND. CH1 across the cap
        /// (the charging curve), CH2 across the resistor (branch
        /// current). Nets: VCC (source + resistor in), MID (the
        /// R–C node and both CH1/CH2 inner tips), GND (return).</summary>
        private static void BuildRc(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 6, -4);
            SchematicComponent c1 = sheet.AddComponent("cap", 12, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 12, 4);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 6, -8);
            Source(v1, "1600");
            r1.Value = "1k";
            c1.Value = "100n";

            Label(sheet, "VCC", 0, -3);      // source +
            Label(sheet, "VCC", 3, -4);      // resistor pin 1
            Label(sheet, "VCC", 3, -8);      // CH2 tip
            Label(sheet, "MID", 9, -4);      // resistor pin 2
            Label(sheet, "MID", 9, 0);       // capacitor +
            Label(sheet, "MID", 9, 4);       // CH1 tip
            Label(sheet, "MID", 9, -8);      // CH2 clip
            Label(sheet, "GND", 0, 3);       // source -
            Label(sheet, "GND", 0, 6);       // ground pin
            Label(sheet, "GND", 15, 0);      // capacitor -
            Label(sheet, "GND", 15, 4);      // CH1 clip
        }

        /// <summary>RL: the same skeleton with L1 in the capacitor's
        /// place — CH1 across the inductor, CH2 across the resistor.</summary>
        private static void BuildRl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 6, -4);
            SchematicComponent l1 = sheet.AddComponent("ind", 12, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 12, 4);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 6, -8);
            Source(v1, "1600");
            r1.Value = "1k";
            l1.Value = "100m";

            Label(sheet, "VCC", 0, -3);
            Label(sheet, "VCC", 3, -4);
            Label(sheet, "VCC", 3, -8);      // CH2 tip
            Label(sheet, "MID", 9, -4);
            Label(sheet, "MID", 9, 0);       // inductor +
            Label(sheet, "MID", 9, 4);       // CH1 tip
            Label(sheet, "MID", 9, -8);      // CH2 clip
            Label(sheet, "GND", 0, 3);
            Label(sheet, "GND", 0, 6);
            Label(sheet, "GND", 15, 0);      // inductor -
            Label(sheet, "GND", 15, 4);      // CH1 clip
        }

        /// <summary>RCL: V1 → R1 → C1 → L1 → GND in series (C1 and
        /// L1 share the CL cell — a true series junction). CH1 across
        /// the capacitor, CH2 across the inductor, CH3 across the
        /// resistor (the branch current).</summary>
        private static void BuildRcl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 6, -4);
            SchematicComponent c1 = sheet.AddComponent("cap", 12, 0);
            SchematicComponent l1 = sheet.AddComponent("ind", 18, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 12, 4);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 18, 4);
            SchematicComponent ch3 = sheet.AddComponent("ch3", 6, -8);
            Source(v1, "1600");
            r1.Value = "470";
            c1.Value = "100n";
            l1.Value = "100m";

            Label(sheet, "VCC", 0, -3);      // source +
            Label(sheet, "VCC", 3, -4);      // resistor pin 1
            Label(sheet, "VCC", 3, -8);      // CH3 tip
            Label(sheet, "MID", 9, -4);      // resistor pin 2
            Label(sheet, "MID", 9, 0);       // capacitor +
            Label(sheet, "MID", 9, 4);       // CH1 tip
            Label(sheet, "MID", 9, -8);      // CH3 clip
            Label(sheet, "CL", 15, 0);       // capacitor - / inductor +
            Label(sheet, "CL", 15, 4);       // CH1 clip / CH2 tip
            Label(sheet, "GND", 0, 3);       // source -
            Label(sheet, "GND", 0, 6);       // ground pin
            Label(sheet, "GND", 21, 0);      // inductor -
            Label(sheet, "GND", 21, 4);      // CH2 clip
        }

        /// <summary>Clean deterministic source: no ripple, no noise —
        /// the probes (and his readings) should show the waveform,
        /// not the generator's imperfections. All three examples run
        /// at 1.6 kHz — the shared corner/resonance of the standard
        /// R/L/C set (f = 1/(2πRC) = R/(2πL) = 1/(2π√LC) ≈ 1.59 kHz).</summary>
        private static void Source(SchematicComponent v1, string hz)
        {
            v1.Value = "SINE(0 10 " + hz + ")";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
        }

        private static void Label(SchematicSheet sheet, string text,
            int x, int y)
        {
            sheet.AddLabel(text, x, y);
        }
    }
}
