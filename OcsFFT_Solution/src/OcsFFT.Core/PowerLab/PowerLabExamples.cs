namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>Round-27: the built-in example circuits the owner
    /// asked for — RC, RL and RCL, each pre-wired with a 10 V / 1 kHz
    /// AC source, a series ammeter, a voltmeter across the reactive
    /// part and a ground reference, so he can keep running their test
    /// series with one click ("این‌ها رو خودت پیش‌فرض بذار ... مدام
    /// سری تستشون رو بگیرم"). Everything connects through net
    /// labels — the engine's label law forms the net from two
    /// same-text labels on different pins, so there is no routing to
    /// go wrong and the sheet stays readable.</summary>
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
                return "10 V / 1 kHz sine through 1 kΩ into 1 mH — "
                    + "ammeter in series, voltmeter across the inductor";
            if (id == "RCL")
                return "1 kΩ + 10 µF + 1 mH in series — voltmeters on "
                    + "the capacitor AND the inductor, ammeter in series";
            return "10 V / 1 kHz sine through 1 kΩ into 10 µF — the "
                + "classic charging curve, voltmeter across the cap";
        }

        /// <summary>Populate a fresh sheet with the example circuit.
        /// Component cells follow the engine's pin-offset law (pins at
        /// ±3 horizontally, meter pins at ±3, ground at the cell).</summary>
        public static void Populate(string id, SchematicSheet sheet)
        {
            if (sheet == null) return;
            if (id == "RL") { BuildRl(sheet); return; }
            if (id == "RCL") { BuildRcl(sheet); return;
            }
            BuildRc(sheet);
        }

        /// <summary>RC: V1 → AM1 → R1 → C1 → GND, VM1 across C1.
        /// Nets: VCC (source → ammeter), AMID (ammeter → resistor),
        /// MID (resistor → cap → voltmeter), GND (everything return).</summary>
        private static void BuildRc(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 6, -8);
            SchematicComponent r1 = sheet.AddComponent("resistor", 6, -4);
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 12, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 12, 4);
            Source(v1);
            r1.Value = "1k";
            c1.Value = "10u";

            Label(sheet, "VCC", 0, -3);      // source + (0,-3)
            Label(sheet, "VCC", 3, -8);      // ammeter pin 1
            Label(sheet, "AMID", 9, -8);     // ammeter pin 2
            Label(sheet, "AMID", 3, -4);     // resistor pin 1
            Label(sheet, "MID", 9, -4);      // resistor pin 2
            Label(sheet, "MID", 9, 0);       // capacitor +
            Label(sheet, "MID", 9, 4);       // voltmeter pin 1
            Label(sheet, "GND", 0, 3);       // source -
            Label(sheet, "GND", 0, 6);       // ground pin
            Label(sheet, "GND", 15, 0);      // capacitor -
            Label(sheet, "GND", 15, 4);      // voltmeter pin 2
        }

        /// <summary>RL: the same skeleton with L1 in the capacitor's
        /// place — the inductor family's reading bench.</summary>
        private static void BuildRl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 6, -8);
            SchematicComponent r1 = sheet.AddComponent("resistor", 6, -4);
            SchematicComponent l1 = sheet.AddComponent("ind", 12, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 12, 4);
            Source(v1);
            r1.Value = "1k";
            l1.Value = "1m";

            Label(sheet, "VCC", 0, -3);
            Label(sheet, "VCC", 3, -8);
            Label(sheet, "AMID", 9, -8);
            Label(sheet, "AMID", 3, -4);
            Label(sheet, "MID", 9, -4);
            Label(sheet, "MID", 9, 0);       // inductor +
            Label(sheet, "MID", 9, 4);       // voltmeter pin 1
            Label(sheet, "GND", 0, 3);
            Label(sheet, "GND", 0, 6);
            Label(sheet, "GND", 15, 0);      // inductor -
            Label(sheet, "GND", 15, 4);      // voltmeter pin 2
        }

        /// <summary>RCL: C1 and L1 share the mid cell (15,0) —
        /// a true series junction — with VM1 across the capacitor and
        /// VM2 across the inductor (their pin-1 cells coincide at
        /// (15,4), which is exactly the shared node).</summary>
        private static void BuildRcl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 6, -8);
            SchematicComponent r1 = sheet.AddComponent("resistor", 6, -4);
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 12, 0);
            SchematicComponent l1 = sheet.AddComponent("ind", 18, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 12, 4);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 18, 4);
            Source(v1);
            r1.Value = "1k";
            c1.Value = "10u";
            l1.Value = "1m";

            Label(sheet, "VCC", 0, -3);
            Label(sheet, "VCC", 3, -8);
            Label(sheet, "AMID", 9, -8);
            Label(sheet, "AMID", 3, -4);
            Label(sheet, "MID", 9, -4);      // resistor → capacitor
            Label(sheet, "MID", 9, 0);
            Label(sheet, "MID", 9, 4);       // voltmeter 1 pin 1
            Label(sheet, "CL", 15, 0);       // capacitor − / inductor +
            Label(sheet, "CL", 15, 4);       // both voltmeters' inner pins
            Label(sheet, "GND", 0, 3);
            Label(sheet, "GND", 0, 6);
            Label(sheet, "GND", 21, 0);      // inductor −
            Label(sheet, "GND", 21, 4);      // voltmeter 2 pin 2
        }

        /// <summary>Clean deterministic source: no ripple, no noise —
        /// the meters (and his readings) should show the waveform,
        /// not the generator's imperfections.</summary>
        private static void Source(SchematicComponent v1)
        {
            v1.Value = "SINE(0 10 1000)";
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
