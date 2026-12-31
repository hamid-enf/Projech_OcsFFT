// =====================================================================
// ENF OcsFFT — Core / PowerLab / PowerLabLibrary.cs
// ---------------------------------------------------------------------
// The Power Lab's INITIAL component catalog — phase 1 of the pivot:
// the parts a power-supply schematic needs first (passives, sources,
// the semiconductor basics, an op-amp and a transformer), each with a
// real symbol, a real pin map and a netlist contract.
//
// Accuracy clause 1 (research §5): every part that emits a SPICE line
// emits it against a MODEL named in Value — the model pack itself lands
// with the engine phase, and ModelNote says so in the UI instead of
// letting an idealised line pose as a measurement.
//
// Adding a part = one entry here. The window, the netlist builder and
// the self-test all read this array; there is no second registry.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>The shipped Power Lab library. Static, immutable after
    /// construction, and the single source of truth for the palette.</summary>
    public static class PowerLabLibrary
    {
        public static readonly string[] Categories = new string[]
        {
            // Round-18: the dock reads Sources first, Meters second
            // — the operator drops a supply and immediately grabs
            // its readouts — then the rest of the shelf.
            "Sources", "Meters", "Passives", "Semiconductors",
            "Amplifiers", "Power", "Protection", "Regulators",
            "Relays", "Connectors"
        };

        public static readonly LibraryPart[] All = SeedTree();

        /// <summary>Round-40: seed Family (the tree's middle level)
        /// and PartNumber (the leaf) for every catalog part. Rules
        /// are id-based so future parts still land in a branch.</summary>
        private static LibraryPart[] SeedTree()
        {
            // Build FIRST: All is still being assigned here, so it
            // must not be read (static-init order → NRE).
            LibraryPart[] parts = BuildParts();
            for (int i = 0; i < parts.Length; i++)
            {
                LibraryPart p = parts[i];
                if (string.IsNullOrEmpty(p.Family))
                    p.Family = FamilyOf(p);
                if (string.IsNullOrEmpty(p.PartNumber))
                    p.PartNumber = p.Id;
            }
            return parts;
        }

        /// <summary>Round-65.6: the transistor branches — every
        /// exact part number under its own kind (the owner's
        /// library ask: transistor part numbers complete, under
        /// their own sub-branches). Catalogued ids map explicitly;
        /// a future q-/m- part falls back to the polarity word in
        /// its Name, the convention every transistor part here
        /// follows (TIP120's "Darlington" is the one explicit
        /// NPN the word scan would miss).</summary>
        private static string TransistorFamily(LibraryPart part)
        {
            string id = part.Id ?? "";
            switch (id)
            {
                case "npn":
                case "q-2n3904": case "q-bc547": case "q-bc337":
                case "q-2n2222": case "q-tip31c": case "q-tip120":
                case "q-bd139": case "q-2n3055": case "q-mje13005":
                    return "NPN transistors";
                case "pnp":
                case "q-2n3906": case "q-bc557": case "q-bc327":
                case "q-2n2907": case "q-tip32c": case "q-bd140":
                    return "PNP transistors";
                case "nmos":
                case "m-2n7000": case "m-ao3400":
                case "m-irfz44n": case "m-irlz44n":
                case "m-irf540n": case "m-irl540n": case "m-irf3205":
                case "m-irlz34n":
                    return "NMOS transistors";
                case "pmos":
                case "m-ao3401": case "m-irf4905": case "m-irf9530n":
                    return "PMOS transistors";
                case "igbt":
                case "ig-irgb20b60pd1": case "ig-fgh40n60":
                    return "IGBTs";
                case "triac":
                case "tr-bta16-600b": case "tr-bta24-600brg":
                    return "TRIACs";
                case "diac":
                case "diac-db3":
                    return "DIACs";
            }
            string name = part.Name ?? "";
            if (id.StartsWith("q-"))
                return name.IndexOf("PNP", StringComparison.Ordinal) >= 0
                    ? "PNP transistors" : "NPN transistors";
            if (id.StartsWith("m-"))
                return name.IndexOf("PMOS", StringComparison.Ordinal) >= 0
                    ? "PMOS transistors" : "NMOS transistors";
            return null;
        }

        private static string FamilyOf(LibraryPart part)
        {
            string id = part.Id ?? "";
            string category = part.Category;
            string transistorFamily = TransistorFamily(part);
            if (transistorFamily != null) return transistorFamily;
            // Round-41: the owner's tree trim — Passives, Sources
            // and Meters stay FLAT (no sub-tree); families remain
            // only where a category really groups several kinds
            // (Semiconductors, Power).
            if (id == "resistor" || id == "potentiometer"
                || id == "cap" || id == "cap-pol" || id == "cap-var"
                || id == "ind" || id == "lamp"
                || id.StartsWith("lamp-")) return "";
            if (id == "vsource" || id == "isource" || id == "gnd")
                return "";
            // Switches first (sw-* + plain "switch").
            if (id == "switch" || id.StartsWith("sw-"))
                return "Switches";
            // The diode family tree, wherever the category put it.
            if (id.StartsWith("d-led")) return "LEDs";
            if (id == "d-zener") return "Zener diodes";
            if (id == "d-tvs") return "TVS / protection";
            if (id == "d-signal" || id == "d-schottky")
                return "Standard diodes";
            // Every remaining part-number series (1N5408, MB10S
            // bridges, 1N4148 variants, the colour LEDs…) lands in
            // a branch of its own instead of a bogus "Semiconductors"
            // family inside the Semiconductors category.
            if (id.StartsWith("d-1n47")) return "Zener diodes";
            if (id.StartsWith("d-")) return "Standard diodes";
            if (id == "diode") return "Standard diodes";
            if (id == "led") return "LEDs";
            if (id == "regulator" || id == "regulator-adj"
                || id.StartsWith("lm78", StringComparison.Ordinal)
                || id.StartsWith("lm1117", StringComparison.Ordinal)
                || id.StartsWith("ams1117", StringComparison.Ordinal)
                || id.StartsWith("mcp1700", StringComparison.Ordinal)
                || id.StartsWith("lm2596", StringComparison.Ordinal))
                return "Voltage regulators";
            if (id == "opamp" || id == "ua741" || id == "lm358"
                || id == "ne5532" || id == "tl072" || id == "op07"
                || id == "mcp6001" || id == "lm339" || id == "lm393"
                || id == "opa2134" || id == "ca3140") return "Op-amps";
            if (id == "transformer"
                || id.StartsWith("tx-", StringComparison.Ordinal)
                || id.StartsWith("choke-", StringComparison.Ordinal))
                return "Transformers";
            if (id == "fuse"
                || id.StartsWith("fuse-", StringComparison.Ordinal))
                return "Fuses";
            if (id == "resistor") return "Resistors";
            if (id == "potentiometer") return "Potentiometers";
            if (id == "cap" || id == "cap-pol" || id == "cap-var")
                return "Capacitors";
            if (id == "ind" || id.StartsWith("ind-", StringComparison.Ordinal))
                return "Inductors";
            if (id.StartsWith("relay-", StringComparison.Ordinal))
                return "Relays";
            if (id.StartsWith("hdr-", StringComparison.Ordinal))
                return "Headers & terminals";
            if (id.StartsWith("opto-", StringComparison.Ordinal)
                || id == "pc817-opto") return "Optocouplers";
            if (id.StartsWith("lm2576", StringComparison.Ordinal)
                || id == "mc34063" || id.StartsWith("lp2985", StringComparison.Ordinal)
                || id.StartsWith("tps5430", StringComparison.Ordinal)
                || id.StartsWith("mp1584", StringComparison.Ordinal)
                || id.StartsWith("mt3608", StringComparison.Ordinal)
                || id.StartsWith("xl6009", StringComparison.Ordinal))
                return "Switching regulators";
            if (id == "vsource" || id == "isource") return "Sources";
            if (id == "gnd") return "Ground";
            // Fallbacks keep every future part inside a branch.
            switch (category)
            {
                case "Meters":
                case "Sources":
                case "Passives":
                    return "";   // round-41: flat, no sub-tree
                case "Semiconductors": return "Semiconductors";
                case "Amplifiers": return "Amplifiers";
                default: return "Power";
            }
        }

        public static LibraryPart Find(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Id == id) return All[i];
            }
            return null;
        }

        /// <summary>Parts of one category, in catalog order (the palette
        /// panel renders categories in <see cref="Categories"/> order).</summary>
        public static LibraryPart[] InCategory(string category)
        {
            var list = new List<LibraryPart>();
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Category == category) list.Add(All[i]);
            }
            return list.ToArray();
        }

        /// <summary>The four-junction bridge symbol (P N AC1 AC2,
        /// the diamond with its four diode arms) — shared by the
        /// base bridge and every datasheet bridge part number.</summary>
        private static SymbolPrimitive[] BridgeSymbol()
        {
            return new SymbolPrimitive[]
            {
                SymbolPrimitive.Line(0, 3, 0, 1.6),
                SymbolPrimitive.Line(0, -3, 0, -1.6),
                SymbolPrimitive.Line(-3, 0, -1.6, 0),
                SymbolPrimitive.Line(3, 0, 1.6, 0),
                SymbolPrimitive.Polyline(
                    0, 1.6, 1.6, 0, 0, -1.6, -1.6, 0, 0, 1.6),
                // the four junctions, drawn in their arms:
                // AC1/AC2 lifting P (top pair), N lifting AC1/AC2
                // (bottom pair, mirrored)
                SymbolPrimitive.Polyline(
                    -1.1, 0.4, -0.5, 0.4, -0.8, 1.0, -1.1, 0.4),
                SymbolPrimitive.Line(-1.0, 1.1, -0.6, 1.1),
                SymbolPrimitive.Polyline(
                    0.5, 0.4, 1.1, 0.4, 0.8, 1.0, 0.5, 0.4),
                SymbolPrimitive.Line(0.6, 1.1, 1.0, 1.1),
                SymbolPrimitive.Polyline(
                    -1.1, -0.4, -0.5, -0.4, -0.8, -1.0, -1.1, -0.4),
                SymbolPrimitive.Line(-1.0, -1.1, -0.6, -1.1),
                SymbolPrimitive.Polyline(
                    0.5, -0.4, 1.1, -0.4, 0.8, -1.0, 0.5, -0.4),
                SymbolPrimitive.Line(0.6, -1.1, 1.0, -1.1)
            };
        }

        private static LibraryPart[] BuildParts()
        {
            var parts = new List<LibraryPart>();

            // ---------------------------------------------------------- passives
            parts.Add(new LibraryPart
            {
                Id = "resistor",
                Name = "Resistor",
                Category = "Passives",
                Designator = "R",
                Description = "Linear resistor. Value in ohms (1k, 4.7k, 100).",
                DefaultValue = "1k",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0)
                }
            });

            // Round-39 (the owner's variable-parts ask): a
            // potentiometer — the traditional 2-terminal rheostat
            // view of a pot (wiper shorted to one end): netlists as
            // R, rides the resistor solve, ResVariable gives the
            // shortcut/slider a live ohms channel.
            parts.Add(new LibraryPart
            {
                Id = "potentiometer",
                Name = "Potentiometer",
                Category = "Passives",
                Designator = "R",
                Description = "Variable resistor (rheostat view). Value in ohms — Variable mode + shortcuts drive it live.",
                DefaultValue = "10k",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0),
                    SymbolPrimitive.Line(0, -1.7, 0, -1),
                    SymbolPrimitive.Line(-0.6, -1.7, 0.6, -1.7)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "hdr-1x04",
                Name = "Pin header 1x04 2.54 mm",
                Category = "Connectors",
                Designator = "J",
                Description = "Single-row 2.54 mm pin header, 4 positions (the standard interconnect strip). Pins 1-4 top to bottom.",
                DefaultValue = "Pin-4",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "R83: pure terminals — the copper is whatever the user wires between the pins (wires heat and burn by their own gauge).",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, -3, PinElectricalType.Passive),
                    new PartPin("2", "2", -3, -1, PinElectricalType.Passive),
                    new PartPin("3", "3", -3, 1, PinElectricalType.Passive),
                    new PartPin("4", "4", -3, 3, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -3, -1.4, -3),
                    SymbolPrimitive.Line(-3, -1, -1.4, -1),
                    SymbolPrimitive.Line(-3, 1, -1.4, 1),
                    SymbolPrimitive.Line(-3, 3, -1.4, 3),
                    SymbolPrimitive.Rectangle(-1.4, -3.6, 1.4, 3.6),
                    SymbolPrimitive.Rectangle(-1.0, -3.4, -0.4, -2.6),
                    SymbolPrimitive.Rectangle(-1.0, -1.4, -0.4, -0.6),
                    SymbolPrimitive.Rectangle(-1.0, 0.6, -0.4, 1.4),
                    SymbolPrimitive.Rectangle(-1.0, 2.6, -0.4, 3.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "hdr-1x08",
                Name = "Pin header 1x08 2.54 mm",
                Category = "Connectors",
                Designator = "J",
                Description = "Single-row 2.54 mm pin header, 8 positions. Pins 1-8 top to bottom.",
                DefaultValue = "Pin-8",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "R83: pure terminals — the copper is whatever the user wires between the pins (wires heat and burn by their own gauge).",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, -7, PinElectricalType.Passive),
                    new PartPin("2", "2", -3, -5, PinElectricalType.Passive),
                    new PartPin("3", "3", -3, -3, PinElectricalType.Passive),
                    new PartPin("4", "4", -3, -1, PinElectricalType.Passive),
                    new PartPin("5", "5", -3, 1, PinElectricalType.Passive),
                    new PartPin("6", "6", -3, 3, PinElectricalType.Passive),
                    new PartPin("7", "7", -3, 5, PinElectricalType.Passive),
                    new PartPin("8", "8", -3, 7, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -7, -1.4, -7),
                    SymbolPrimitive.Line(-3, -5, -1.4, -5),
                    SymbolPrimitive.Line(-3, -3, -1.4, -3),
                    SymbolPrimitive.Line(-3, -1, -1.4, -1),
                    SymbolPrimitive.Line(-3, 1, -1.4, 1),
                    SymbolPrimitive.Line(-3, 3, -1.4, 3),
                    SymbolPrimitive.Line(-3, 5, -1.4, 5),
                    SymbolPrimitive.Line(-3, 7, -1.4, 7),
                    SymbolPrimitive.Rectangle(-1.4, -7.6, 1.4, 7.6),
                    SymbolPrimitive.Rectangle(-1.0, -7.4, -0.4, -6.6),
                    SymbolPrimitive.Rectangle(-1.0, -5.4, -0.4, -4.6),
                    SymbolPrimitive.Rectangle(-1.0, -3.4, -0.4, -2.6),
                    SymbolPrimitive.Rectangle(-1.0, -1.4, -0.4, -0.6),
                    SymbolPrimitive.Rectangle(-1.0, 0.6, -0.4, 1.4),
                    SymbolPrimitive.Rectangle(-1.0, 2.6, -0.4, 3.4),
                    SymbolPrimitive.Rectangle(-1.0, 4.6, -0.4, 5.4),
                    SymbolPrimitive.Rectangle(-1.0, 6.6, -0.4, 7.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "hdr-2x08",
                Name = "Pin header 2x08 2.54 mm",
                Category = "Connectors",
                Designator = "J",
                Description = "Double-row 2.54 mm pin header, 2x8 = 16 positions (pins 1-8 row A, 9-16 row B).",
                DefaultValue = "Pin-8",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "R83: pure terminals — the copper is whatever the user wires between the pins (wires heat and burn by their own gauge).",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, -7, PinElectricalType.Passive),
                    new PartPin("9", "9", 3, -7, PinElectricalType.Passive),
                    new PartPin("2", "2", -3, -5, PinElectricalType.Passive),
                    new PartPin("10", "10", 3, -5, PinElectricalType.Passive),
                    new PartPin("3", "3", -3, -3, PinElectricalType.Passive),
                    new PartPin("11", "11", 3, -3, PinElectricalType.Passive),
                    new PartPin("4", "4", -3, -1, PinElectricalType.Passive),
                    new PartPin("12", "12", 3, -1, PinElectricalType.Passive),
                    new PartPin("5", "5", -3, 1, PinElectricalType.Passive),
                    new PartPin("13", "13", 3, 1, PinElectricalType.Passive),
                    new PartPin("6", "6", -3, 3, PinElectricalType.Passive),
                    new PartPin("14", "14", 3, 3, PinElectricalType.Passive),
                    new PartPin("7", "7", -3, 5, PinElectricalType.Passive),
                    new PartPin("15", "15", 3, 5, PinElectricalType.Passive),
                    new PartPin("8", "8", -3, 7, PinElectricalType.Passive),
                    new PartPin("16", "16", 3, 7, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -7, -1.4, -7),
                    SymbolPrimitive.Line(3, -7, 1.4, -7),
                    SymbolPrimitive.Line(-3, -5, -1.4, -5),
                    SymbolPrimitive.Line(3, -5, 1.4, -5),
                    SymbolPrimitive.Line(-3, -3, -1.4, -3),
                    SymbolPrimitive.Line(3, -3, 1.4, -3),
                    SymbolPrimitive.Line(-3, -1, -1.4, -1),
                    SymbolPrimitive.Line(3, -1, 1.4, -1),
                    SymbolPrimitive.Line(-3, 1, -1.4, 1),
                    SymbolPrimitive.Line(3, 1, 1.4, 1),
                    SymbolPrimitive.Line(-3, 3, -1.4, 3),
                    SymbolPrimitive.Line(3, 3, 1.4, 3),
                    SymbolPrimitive.Line(-3, 5, -1.4, 5),
                    SymbolPrimitive.Line(3, 5, 1.4, 5),
                    SymbolPrimitive.Line(-3, 7, -1.4, 7),
                    SymbolPrimitive.Line(3, 7, 1.4, 7),
                    SymbolPrimitive.Rectangle(-1.4, -7.6, 1.4, 7.6),
                    SymbolPrimitive.Circle(0, 0, 0.3)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "hdr-term3",
                Name = "Screw terminal 3-way",
                Category = "Connectors",
                Designator = "J",
                Description = "3-way 5.08 mm screw terminal block (the panel-wiring classic: PSU+, PSU-, load). Pins 1-3.",
                DefaultValue = "TERM-3",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "R83: pure terminals — the copper is whatever the user wires between the pins.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, -2, PinElectricalType.Passive),
                    new PartPin("2", "2", -3, 0, PinElectricalType.Passive),
                    new PartPin("3", "3", -3, 2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Rectangle(-1.2, -2.6, 1.6, 2.6),
                    SymbolPrimitive.Circle(0.2, -2, 0.35),
                    SymbolPrimitive.Circle(0.2, 0, 0.35),
                    SymbolPrimitive.Circle(0.2, 2, 0.35)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "trim-mt10k",
                Name = "Multiturn trimmer 10k (25 turn)",
                Category = "Passives",
                Designator = "R",
                Description = "25-turn wirewound trimmer 10k (3296-class). Three real terminals a w b — the wiper splits the track by PotPosition; drag the slider in Properties live.",
                DefaultValue = "10k",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "R83: two track segments (a-w carries PotPosition, w-b the rest) — a real 3-terminal potentiometer, not a rheostat.",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("w", "W", 0, -3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0),
                    SymbolPrimitive.Line(0, -1, 0, -1.8),
                    SymbolPrimitive.Polyline(-0.5, -1.8, 0.5, -1.8, 0, -2.6, -0.5, -1.8),
                    SymbolPrimitive.Line(0, -2.6, 0, -3)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "relay-srd-5v",
                Name = "Relay SRD-05VDC-SL-C",
                Category = "Relays",
                Designator = "K",
                Description = "Songle SRD-05VDC-SL-C miniature relay: 5 V coil (70 ohm, pull-in 53.6 mA / hold 15 mA / drop-out 7.1 mA), 10 A Form C contacts (c no nc). Coil L/R transient, armature hysteresis and contact bounce are real.",
                DefaultValue = "SRD-5V",
                SpiceTemplate = "K{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "R83 relay physics: coil L/R transient (45 mH + 70 ohm), pull-in/hold/drop-out current hysteresis (the armature memory), 5 ms contact bounce (0.4 ms chatter windows), contact resistance 0.1 ohm stamped only when closed.",
                Pins = new PartPin[]
                {
                    new PartPin("a1", "A1", -3, -2, PinElectricalType.Passive),
                    new PartPin("a2", "A2", -3, 2, PinElectricalType.Passive),
                    new PartPin("c", "C", 3, 0, PinElectricalType.Passive),
                    new PartPin("no", "NO", 3, 2, PinElectricalType.Passive),
                    new PartPin("nc", "NC", 3, -2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Rectangle(-1.6, -2, 1.6, 2),
                    SymbolPrimitive.Line(-3, -2, -1.6, -2),
                    SymbolPrimitive.Line(-3, 2, -1.6, 2),
                    SymbolPrimitive.Line(1.6, 0, 3, 0),
                    SymbolPrimitive.Line(2.3, 0, 2.3, -1.4),
                    SymbolPrimitive.Line(2.3, -1.4, 3, -1.4),
                    SymbolPrimitive.Line(2.3, 0, 2.3, 1.4),
                    SymbolPrimitive.Line(2.3, 1.4, 3, 1.4),
                    SymbolPrimitive.Line(2.55, -1.7, 2.55, -1.1),
                    SymbolPrimitive.Line(2.55, 1.1, 2.55, 1.7)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "relay-g5le-12v",
                Name = "Relay G5LE-14-DC12",
                Category = "Relays",
                Designator = "K",
                Description = "Omron G5LE-14-DC12 power relay: 12 V coil (480 ohm, pull-in 18.8 mA / hold 5 mA / drop-out 2.4 mA), 10 A Form C contacts (c no nc). Coil L/R transient, armature hysteresis and contact bounce are real.",
                DefaultValue = "G5LE-12V",
                SpiceTemplate = "K{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "R83 relay physics: coil L/R transient (120 mH + 480 ohm), pull-in/hold/drop-out current hysteresis (the armature memory), 4 ms contact bounce (0.4 ms chatter windows), contact resistance 0.05 ohm stamped only when closed.",
                Pins = new PartPin[]
                {
                    new PartPin("a1", "A1", -3, -2, PinElectricalType.Passive),
                    new PartPin("a2", "A2", -3, 2, PinElectricalType.Passive),
                    new PartPin("c", "C", 3, 0, PinElectricalType.Passive),
                    new PartPin("no", "NO", 3, 2, PinElectricalType.Passive),
                    new PartPin("nc", "NC", 3, -2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Rectangle(-1.6, -2, 1.6, 2),
                    SymbolPrimitive.Line(-3, -2, -1.6, -2),
                    SymbolPrimitive.Line(-3, 2, -1.6, 2),
                    SymbolPrimitive.Line(1.6, 0, 3, 0),
                    SymbolPrimitive.Line(2.3, 0, 2.3, -1.4),
                    SymbolPrimitive.Line(2.3, -1.4, 3, -1.4),
                    SymbolPrimitive.Line(2.3, 0, 2.3, 1.4),
                    SymbolPrimitive.Line(2.3, 1.4, 3, 1.4),
                    SymbolPrimitive.Line(2.55, -1.7, 2.55, -1.1),
                    SymbolPrimitive.Line(2.55, 1.1, 2.55, 1.7)
                }
            });

            // Round-66: the incandescent lamp family — a
            // temperature-driven resistor (cold surge ≈ 14×,
            // glow follows (T⁴−Tamb⁴)/(Trated⁴−Tamb⁴), melts open
            // above 3400 K). R-template behind the scenes; the
            // engine's lamp stamp intercepts it by IsLamp.
            parts.Add(new LibraryPart
            {
                Id = "lamp-230v60w",
                Name = "Lamp 230 V / 60 W",
                Category = "Passives",
                Designator = "DS",
                Description = "Incandescent lamp 230 V / 60 W (Rhot 882 ohm, cold surge ~14x, melts open on gross overvoltage). Pins: 1 2.",
                DefaultValue = "230V60W",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Circle(0, 0, 1.8),
                    SymbolPrimitive.Line(-1.27, -1.27, 1.27, 1.27),
                    SymbolPrimitive.Line(-1.27, 1.27, 1.27, -1.27),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lamp-12v21w",
                Name = "Lamp 12 V / 21 W",
                Category = "Passives",
                Designator = "DS",
                Description = "Incandescent lamp 12 V / 21 W (Rhot 6.86 ohm, cold surge ~14x, melts open on gross overvoltage). Pins: 1 2.",
                DefaultValue = "12V21W",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Circle(0, 0, 1.8),
                    SymbolPrimitive.Line(-1.27, -1.27, 1.27, 1.27),
                    SymbolPrimitive.Line(-1.27, 1.27, 1.27, -1.27),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lamp-24v5w",
                Name = "Lamp 24 V / 5 W",
                Category = "Passives",
                Designator = "DS",
                Description = "Incandescent lamp 24 V / 5 W (Rhot 115 ohm, cold surge ~14x, melts open on gross overvoltage). Pins: 1 2.",
                DefaultValue = "24V5W",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Circle(0, 0, 1.8),
                    SymbolPrimitive.Line(-1.27, -1.27, 1.27, 1.27),
                    SymbolPrimitive.Line(-1.27, 1.27, 1.27, -1.27),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lamp",
                Name = "Lamp (generic)",
                Category = "Passives",
                Designator = "DS",
                Description = "Generic incandescent lamp (12 V / 21 W class). Set the Value text to a voltage/power rating like 230V60W to rescale. Pins: 1 2.",
                DefaultValue = "12V21W",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Circle(0, 0, 1.8),
                    SymbolPrimitive.Line(-1.27, -1.27, 1.27, 1.27),
                    SymbolPrimitive.Line(-1.27, 1.27, 1.27, -1.27),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            // Round-39: the variable capacitor — same plates as the
            // cap, CapVariable ships ON so shortcuts/slider own the
            // live farads channel from placement.
            parts.Add(new LibraryPart
            {
                Id = "cap-var",
                Name = "Variable Capacitor",
                Category = "Passives",
                Designator = "C",
                Description = "Variable capacitor. Value in farads — Variable mode + shortcuts drive it live.",
                DefaultValue = "100n",
                SpiceTemplate = "C{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Line(-1.5, -1, -1.5, 1),
                    SymbolPrimitive.Line(1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0),
                    SymbolPrimitive.Line(-2.2, -1.6, 2.2, -1.6),
                    SymbolPrimitive.Line(0, -1.6, 0, -1)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "cap",
                Name = "Capacitor",
                Category = "Passives",
                Designator = "C",
                Description = "Non-polarised capacitor. Value in farads (100n, 10u).",
                DefaultValue = "100n",
                SpiceTemplate = "C{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -1.6, -0.6, 1.6),
                    SymbolPrimitive.Line(0.6, -1.6, 0.6, 1.6),
                    SymbolPrimitive.Line(0.6, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "cap-pol",
                Name = "Capacitor (polarised)",
                Category = "Passives",
                Designator = "C",
                Description = "Polarised (electrolytic) capacitor. Positive toward pin 1.",
                DefaultValue = "10u",
                SpiceTemplate = "C{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "+", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "-", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -1.6, -0.6, 1.6),
                    SymbolPrimitive.Line(0.6, -1.6, 0.6, 1.6),
                    SymbolPrimitive.Line(0.6, 0, 3, 0),
                    // The "+" marks the positive plate side (pin 1).
                    SymbolPrimitive.Line(-2.4, -2.4, -1.4, -2.4),
                    SymbolPrimitive.Line(-1.9, -2.9, -1.9, -1.9)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ind",
                Name = "Inductor",
                Category = "Passives",
                Designator = "L",
                Description = "Linear inductor. Value in henries (1m, 10u).",
                DefaultValue = "1m",
                SpiceTemplate = "L{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Polyline(
                        -1.8, 0, -1.575, -0.778, -1.35, -1.1, -1.125, -0.778, -0.9, 0,
                        -0.675, -0.778, -0.45, -1.1, -0.225, -0.778, 0, 0,
                        0.225, -0.778, 0.45, -1.1, 0.675, -0.778, 0.9, 0,
                        1.125, -0.778, 1.35, -1.1, 1.575, -0.778, 1.8, 0),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            // ---------------------------------------------------------- sources

            parts.Add(new LibraryPart
            {
                Id = "regulator",
                Name = "Regulator 5 V",
                Category = "Regulators",
                Designator = "U",
                Description = "Generic fixed linear regulator, 5 V out. Pins in adj out (adj left open is fine).",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 generic linear model: 5 V fixed rail, 2 V-class dropout, 1.5 A peak limit folding to 0.3 A, 5 mA Iq, reverse diode, thermal shutdown + burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "regulator-adj",
                Name = "Regulator adjustable",
                Category = "Regulators",
                Designator = "U",
                Description = "Generic adjustable linear regulator (LM317 class). Pins in adj out; divider OUT-ADJ sets the voltage.",
                DefaultValue = "1.25",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 generic adjustable model: floating 1.25 V reference, 50 uA adjust bias, 3.5 mA min load, 2.2 A limit, thermal shutdown + burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, 0, 0.7, 0),
                    SymbolPrimitive.Line(0.55, -0.15, 0.7, 0),
                    SymbolPrimitive.Line(0.55, 0.15, 0.7, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm7805",
                Name = "LM7805 5 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI/onsemi LM7805 fixed 5 V linear regulator, 1 A class (TO-220). Pins in adj out.",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 linear model (datasheet typ): fixed rail, dropout knee + series slope, constant-power foldback current limit to the short-circuit floor, Iq ground draw, reverse protection diode, thermal shutdown with restart hysteresis, junction thermal march and burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm7809",
                Name = "LM7809 9 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "LM7809 fixed 9 V linear regulator, 1 A class. Pins in adj out.",
                DefaultValue = "9",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 linear model (datasheet typ): fixed rail, dropout knee + series slope, constant-power foldback current limit to the short-circuit floor, Iq ground draw, reverse protection diode, thermal shutdown with restart hysteresis, junction thermal march and burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm7812",
                Name = "LM7812 12 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "LM7812 fixed 12 V linear regulator, 1 A class. Pins in adj out.",
                DefaultValue = "12",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 linear model (datasheet typ): fixed rail, dropout knee + series slope, constant-power foldback current limit to the short-circuit floor, Iq ground draw, reverse protection diode, thermal shutdown with restart hysteresis, junction thermal march and burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm317",
                Name = "LM317 adjustable 1.5 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM317 adjustable 1.25-37 V, 1.5 A class. Pins in adj out; R1 OUT-ADJ, R2 ADJ-GND.",
                DefaultValue = "1.25",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 floating-regulator model (datasheet typ): VOUT = VREF(1+R2/R1) + Iadj*R2 from the OUT-ADJ divider, 50 uA adjust bias, 3.5 mA minimum load, flat 2.2 A current limit (no foldback), reverse diode, thermal shutdown + burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, 0, 0.7, 0),
                    SymbolPrimitive.Line(0.55, -0.15, 0.7, 0),
                    SymbolPrimitive.Line(0.55, 0.15, 0.7, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm1117-3.3",
                Name = "LM1117-3.3 800 mA LDO",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM1117-3.3 fixed 3.3 V LDO, 800 mA class (SOT-223). Pins in adj out.",
                DefaultValue = "3.3",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 LDO model (datasheet typ): low dropout knee, closed-loop output resistance, foldback to the short-circuit floor, quiescent draw, reverse diode, thermal shutdown with restart hysteresis, junction thermal march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm1117-5.0",
                Name = "LM1117-5.0 800 mA LDO",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM1117-5.0 fixed 5 V LDO, 800 mA class. Pins in adj out.",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 LDO model (datasheet typ): low dropout knee, closed-loop output resistance, foldback to the short-circuit floor, quiescent draw, reverse diode, thermal shutdown with restart hysteresis, junction thermal march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm1117-adj",
                Name = "LM1117-ADJ adjustable LDO",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM1117-ADJ adjustable LDO, 800 mA class. Pins in adj out; divider sets 1.25 V up.",
                DefaultValue = "1.25",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 floating-regulator model (datasheet typ): VOUT = VREF(1+R2/R1) + Iadj*R2 from the OUT-ADJ divider, 50 uA adjust bias, 3.5 mA minimum load, flat 2.2 A current limit (no foldback), reverse diode, thermal shutdown + burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, 0, 0.7, 0),
                    SymbolPrimitive.Line(0.55, -0.15, 0.7, 0),
                    SymbolPrimitive.Line(0.55, 0.15, 0.7, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ams1117-3.3",
                Name = "AMS1117-3.3 1 A LDO",
                Category = "Regulators",
                Designator = "U",
                Description = "AMS1117-3.3 fixed 3.3 V LDO, 1 A class (the dev-board staple). Pins in adj out.",
                DefaultValue = "3.3",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 LDO model (datasheet typ): low dropout knee, closed-loop output resistance, foldback to the short-circuit floor, quiescent draw, reverse diode, thermal shutdown with restart hysteresis, junction thermal march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "mcp1700-33",
                Name = "MCP1700-3302 3.3 V 250 mA LDO",
                Category = "Regulators",
                Designator = "U",
                Description = "Microchip MCP1700-3302 fixed 3.3 V CMOS LDO, 250 mA, 1.6 uA Iq (SOT-23). Pins in adj out.",
                DefaultValue = "3.3",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 LDO model (datasheet typ): low dropout knee, closed-loop output resistance, foldback to the short-circuit floor, quiescent draw, reverse diode, thermal shutdown with restart hysteresis, junction thermal march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "mcp1700-50",
                Name = "MCP1700-5002 5.0 V 250 mA LDO",
                Category = "Regulators",
                Designator = "U",
                Description = "Microchip MCP1700-5002 fixed 5 V CMOS LDO, 250 mA, 1.6 uA Iq. Pins in adj out.",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-71 LDO model (datasheet typ): low dropout knee, closed-loop output resistance, foldback to the short-circuit floor, quiescent draw, reverse diode, thermal shutdown with restart hysteresis, junction thermal march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm2596-3.3",
                Name = "LM2596-3.3 buck 3 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM2596 SIMPLE SWITCHER 150 kHz 3 A buck. Pins in fb gnd sw onoff (left open = ON); external L, catch diode and divider complete the converter.",
                DefaultValue = "3.3",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-72 switching model (datasheet typ): 150 kHz voltage-mode PWM buck — cycle-by-cycle 4.5 A peak limit with frequency foldback, Vsat(I) per Fig 7-4, PI loop on the FB pin (internal divider on fixed versions — tie FB to the output), conduction + quiescent losses into the thermal march. External L, catch Schottky and caps complete the converter; drag VIN toward dropout to watch it fall out of regulation.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power),
                    new PartPin("onoff", "ON/OFF", -3, 4, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(-3, 4, -1.2, 4),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.8, 1.2, 4.8),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm2596-5.0",
                Name = "LM2596-5.0 buck 3 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM2596 SIMPLE SWITCHER 150 kHz 3 A buck. Pins in fb gnd sw onoff (left open = ON); external L, catch diode and divider complete the converter.",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-72 switching model (datasheet typ): 150 kHz voltage-mode PWM buck — cycle-by-cycle 4.5 A peak limit with frequency foldback, Vsat(I) per Fig 7-4, PI loop on the FB pin (internal divider on fixed versions — tie FB to the output), conduction + quiescent losses into the thermal march. External L, catch Schottky and caps complete the converter; drag VIN toward dropout to watch it fall out of regulation.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power),
                    new PartPin("onoff", "ON/OFF", -3, 4, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(-3, 4, -1.2, 4),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.8, 1.2, 4.8),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm2596-12",
                Name = "LM2596-12 buck 3 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM2596 SIMPLE SWITCHER 150 kHz 3 A buck. Pins in fb gnd sw onoff (left open = ON); external L, catch diode and divider complete the converter.",
                DefaultValue = "12",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-72 switching model (datasheet typ): 150 kHz voltage-mode PWM buck — cycle-by-cycle 4.5 A peak limit with frequency foldback, Vsat(I) per Fig 7-4, PI loop on the FB pin (internal divider on fixed versions — tie FB to the output), conduction + quiescent losses into the thermal march. External L, catch Schottky and caps complete the converter; drag VIN toward dropout to watch it fall out of regulation.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power),
                    new PartPin("onoff", "ON/OFF", -3, 4, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(-3, 4, -1.2, 4),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.8, 1.2, 4.8),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm2596-adj",
                Name = "LM2596-ADJ buck adjustable",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM2596 SIMPLE SWITCHER 150 kHz 3 A buck. Pins in fb gnd sw onoff (left open = ON); external L, catch diode and divider complete the converter.",
                DefaultValue = "1.23",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-72 switching model (datasheet typ): 150 kHz voltage-mode PWM buck — cycle-by-cycle 4.5 A peak limit with frequency foldback, Vsat(I) per Fig 7-4, PI loop on the FB pin (internal divider on fixed versions — tie FB to the output), conduction + quiescent losses into the thermal march. External L, catch Schottky and caps complete the converter; drag VIN toward dropout to watch it fall out of regulation.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power),
                    new PartPin("onoff", "ON/OFF", -3, 4, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(-3, 4, -1.2, 4),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.8, 1.2, 4.8),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm7806",
                Name = "LM7806 6 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI/onsemi LM7806 fixed 6 V linear regulator, 1 A class (TO-220). Pins in adj out.",
                DefaultValue = "6",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 linear model (datasheet typ): fixed 6 V rail, dropout knee + series slope, constant-power foldback current limit to the short-circuit floor, Iq ground draw, reverse protection diode, -0.8 mV/degC rail tempco, thermal shutdown with restart hysteresis, junction thermal march and burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "lm7815",
                Name = "LM7815 15 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI/onsemi LM7815 fixed 15 V linear regulator, 1 A class (TO-220). Pins in adj out.",
                DefaultValue = "15",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 linear model (datasheet typ): fixed 15 V rail, dropout knee + series slope, constant-power foldback current limit to the short-circuit floor, Iq ground draw, reverse protection diode, -0.8 mV/degC rail tempco, thermal shutdown with restart hysteresis, junction thermal march and burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "lm7824",
                Name = "LM7824 24 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI/onsemi LM7824 fixed 24 V linear regulator, 1 A class (TO-220). Pins in adj out.",
                DefaultValue = "24",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 linear model (datasheet typ): fixed 24 V rail, dropout knee + series slope, constant-power foldback current limit to the short-circuit floor, Iq ground draw, reverse protection diode, -0.8 mV/degC rail tempco, thermal shutdown with restart hysteresis, junction thermal march and burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "ams1117-5.0",
                Name = "AMS1117-5.0 1 A LDO",
                Category = "Regulators",
                Designator = "U",
                Description = "AMS1117-5.0 fixed 5 V LDO, 1 A class (the dev-board staple). Pins in adj out.",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 LDO model (datasheet typ): 1.1 V dropout class at 0.8 A, closed-loop output resistance, foldback current limit, quiescent draw, reverse diode, thermal shutdown with restart hysteresis, junction thermal march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.55, 0.7, -0.4),
                    SymbolPrimitive.Line(0.35, -0.25, 0.7, -0.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "lm7905",
                Name = "LM7905 -5 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI/onsemi LM7905 fixed -5 V linear regulator, 1 A class (TO-220). Pins in gnd out (the adj pin is the common).",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 negative linear model (datasheet typ): the fixed-regulator law mirrored about ground — a -5 V rail from a negative input, dropout knee + series slope, foldback to the short-circuit floor, Iq draw, reverse diode (backfeed toward the input), -0.8 mV/degC magnitude tempco, thermal shutdown + burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.7, -0.55, 0.2, -0.4),
                    SymbolPrimitive.Line(0.7, -0.25, 0.2, -0.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "lm7912",
                Name = "LM7912 -12 V 1 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI/onsemi LM7912 fixed -12 V linear regulator, 1 A class (TO-220). Pins in gnd out (the adj pin is the common).",
                DefaultValue = "12",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 negative linear model (datasheet typ): the fixed-regulator law mirrored about ground — a -12 V rail from a negative input, dropout knee + series slope, foldback to the short-circuit floor, Iq draw, reverse diode (backfeed toward the input), -0.8 mV/degC magnitude tempco, thermal shutdown + burn. 1 A class, TO-220.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, -0.4, 0.7, -0.4),
                    SymbolPrimitive.Line(0.7, -0.55, 0.2, -0.4),
                    SymbolPrimitive.Line(0.7, -0.25, 0.2, -0.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "lm337",
                Name = "LM337 adjustable -1.5 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM337 adjustable negative regulator, -1.25 V reference, 1.5 A class. Pins in adj out; R1 OUT-ADJ, R2 ADJ-GND makes the rail negative.",
                DefaultValue = "1.25",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 negative adjustable model (datasheet typ): VOUT = -VREF(1+R2/R1) - Iadj*R2 from the OUT-ADJ divider to ground, 50 uA adjust bias, 3.5 mA minimum load, flat 2.2 A current limit (no foldback), reverse diode, thermal shutdown + burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "ADJ", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4),
                    SymbolPrimitive.Line(0.2, 0, 0.7, 0),
                    SymbolPrimitive.Line(0.7, -0.15, 0.2, 0),
                    SymbolPrimitive.Line(0.7, 0.15, 0.2, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "lm2576-5.0",
                Name = "LM2576-5.0 buck 3 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM2576 SIMPLE SWITCHER 52 kHz 3 A buck. Pins in fb gnd sw onoff (left open = ON); external L, catch diode and divider complete the converter.",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-74 switching model (datasheet typ): 52 kHz voltage-mode PWM buck — cycle-by-cycle ~4.5 A peak limit with frequency foldback, Vsat(I) conduction loss, PI loop on the FB pin (internal divider on fixed versions — tie FB to the output), ON/OFF pin (wire high to shut down; open = on). External L (68 uH class for 5 V/3 A), catch Schottky and caps complete the converter.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power),
                    new PartPin("onoff", "ON/OFF", -3, 4, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(-3, 4, -1.2, 4),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.8, 1.2, 4.8),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "lm2576-adj",
                Name = "LM2576-ADJ buck 3 A",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LM2576-ADJ SIMPLE SWITCHER 52 kHz 3 A adjustable buck (1.23 V ref). Pins in fb gnd sw onoff (left open = ON); external L, catch diode and the FB divider complete the converter.",
                DefaultValue = "ADJ",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-74 switching model (datasheet typ): 52 kHz voltage-mode PWM buck with the external FB divider setting the rail; cycle-by-cycle ~4.2 A peak limit with frequency foldback, Vsat(I) conduction loss, ON/OFF pin (wire high to shut down; open = on).",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power),
                    new PartPin("onoff", "ON/OFF", -3, 4, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Rectangle(-1.2, -2.6, 1.2, 2.6),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Polyline(-0.9, -1.6, -0.3, -1.6, -0.3, -0.8, -0.9, -0.8, -0.9, -1.6),
                    SymbolPrimitive.Line(-3, 4, -1.2, 4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "mc34063",
                Name = "MC34063 switching 1.5 A",
                Category = "Regulators",
                Designator = "U",
                Description = "onsemi MC34063A DC-DC converter (1.5 A switch, 1.25 V ref, 40 V in). Pins in fb gnd sw ipk; external L, catch diode, timing sense and the FB divider complete the converter (buck, boost or inverting).",
                DefaultValue = "MC34063",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "R83 switching model (datasheet typ): saturating NPN switch at ~1.5 A peak limit (Ipk pin sense folded into the internal cycle limit), 1.25 V comparator reference on FB, 40 kHz-class PWM; wire the classic buck/boost ring around it.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VCC", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Power),
                    new PartPin("sw", "SW-C/E", 3, 0, PinElectricalType.Power),
                    new PartPin("ipk", "IPK", -3, 4, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Rectangle(-1.2, -2.8, 1.2, 2.8),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Line(-3, 4, -1.2, 4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lp2985-3.3",
                Name = "LP2985-3.3 LDO 150 mA",
                Category = "Regulators",
                Designator = "U",
                Description = "TI LP2985 fixed 3.3 V micropower LDO, 150 mA class (SOT-23-5, 150 mV dropout at light load, 850 uA Iq, BP bypass pin unmodelled). Pins in adj out — adj is the device GND.",
                DefaultValue = "3.3",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "R83 linear model (datasheet typ): fixed 3.3 V rail, 150 mA current limit, low dropout knee, thermal shutdown with restart hysteresis, junction thermal march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "IN", -3, -2, PinElectricalType.Power),
                    new PartPin("adj", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "OUT", 3, 0, PinElectricalType.Power),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(0.2, -1.4, 0.2, 1.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "tps5430",
                Name = "TPS5430 buck 3 A adjustable",
                Category = "Regulators",
                Designator = "U",
                Description = "TI TPS5430 SWIFT 500 kHz 3 A step-down, adjustable (1.221 V VSENSE). Pins in fb gnd sw (PH); external divider, L and catch diode complete the converter. ENA omitted (internal pull-up = on).",
                DefaultValue = "1.221",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-74 switching model (datasheet typ): 500 kHz adjustable buck — 5 A typ cycle peak limit (hiccup restart modeled), 100 mOhm HS-FET drop in the Vsat law, 5.3 V UVLO, 8 ms soft-start ramp, 16 ms hiccup restart on persistent overload, PI loop on the raw VSENSE pin — an external divider sets the rail. Slow bench: 500 kHz forces ~83 ns steps.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "VSENSE", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "PH", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.6, 1.2, 2.6),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "mp1584",
                Name = "MP1584EN buck 3 A sync",
                Category = "Regulators",
                Designator = "U",
                Description = "MPS MP1584EN 1.4 MHz 3 A synchronous step-down, adjustable (0.8 V FB). Pins in fb gnd sw; external divider, L and output cap complete the converter. EN omitted (tied on).",
                DefaultValue = "0.8",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-74 switching model (datasheet typ): 1.4 MHz buck (round-78 note: sync-clone law — the MPS original is non-synchronous and needs the catch diode; the ubiquitous modules are sync clones) — HS PWM stamp plus a real low-side FET stamp in the off interval (no catch diode needed; one wired externally simply idles), ~3.8 A peak limit with frequency foldback, 2 ms soft-start, pulse-skip burst at light load, PI loop on the raw FB (0.8 V) — an external divider sets the rail. Very slow bench: 1.4 MHz forces ~30 ns steps.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.6, 1.2, 2.6),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "mt3608",
                Name = "MT3608 boost adjustable",
                Category = "Regulators",
                Designator = "U",
                Description = "Aerosemi MT3608 1.2 MHz step-up, adjustable (0.6 V FB). Pins in fb gnd sw; inductor VIN-SW, catch diode SW-OUT and the FB divider complete the converter. EN omitted (tied on).",
                DefaultValue = "0.6",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-74 boost model (datasheet typ): 1.2 MHz boost — 80 mOhm switch RDS(on) in the drop law, 4 A typ switch limit with frequency foldback, 0.6 V FB sensed raw (external divider sets the rail), 2 V UVLO, 92% max duty, PFM burst at light load. Above VIN the input passes through L+diode. Slow bench: 1.2 MHz forces ~35 ns steps.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.6, 1.2, 2.6),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "xl6009",
                Name = "XL6009 boost 4 A",
                Category = "Regulators",
                Designator = "U",
                Description = "XLSEMI XL6009 400 kHz 4 A step-up, adjustable (1.25 V FB). Pins in fb gnd sw; inductor VIN-SW, catch diode SW-OUT and the FB divider complete the converter.",
                DefaultValue = "1.25",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-74 boost model (datasheet typ): 400 kHz boost — ~0.15 ohm switch drop, 4 A typ switch limit with frequency foldback, 1.25 V FB sensed raw (external divider sets the rail), 32 V abs-max input. Above VIN the input passes through L+diode.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("sw", "SW", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.6, 1.2, 2.6),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, 0, 0.9, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "icl7660",
                Name = "ICL7660 inverting pump",
                Category = "Regulators",
                Designator = "U",
                Description = "Intersil ICL7660 CMOS inverting charge pump, +1.5 to +10 V in to the complementary negative out. Pins in gnd out (pump caps internal in this model).",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 inverting-pump model (datasheet typ): output = -VIN behind the typ 55 ohm switched-capacitor output resistance (a 100 ohm load sags a 5 V input rail to about -3.2 V), 170 uA quiescent, input current approximately output current plus IQ, 10.5 V abs-max supply, junction burn. The external pump/reservoir caps are internal to the average model; the ~5 kHz ripple is not modeled.",
                Pins = new PartPin[]
                {
                    new PartPin("in", "V+", -3, -2, PinElectricalType.Power),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "V-", 3, 0, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.2, 1.2, 2.2),
                    SymbolPrimitive.Line(-0.4, -1.1, -0.4, 1.1),
                    SymbolPrimitive.Line(0.15, -1.1, 0.15, 1.1)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "tl431",
                Name = "TL431 shunt reference",
                Category = "Regulators",
                Designator = "U",
                Description = "TI TL431 programmable shunt reference, 2.495 V. Pins k ref a; cathode to the rail through a feeder, divider REF-GND sets Vk = 2.495*(1+R1/R2).",
                DefaultValue = "2.495",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {value}",
                ModelNote = "Round-74 shunt-reference model (datasheet typ): the cathode sinks 0.4-100 mA to hold Vk = VREF*(1+R1/R2) from the REF divider, ~0.25 ohm dynamic impedance, starved (leakage only) below ~2 V cathode-anode, 4 uA reference bias, junction thermal march and 37 V burn. Sink only — it never sources.",
                Pins = new PartPin[]
                {
                    new PartPin("k", "K", -3, -2, PinElectricalType.Power),
                    new PartPin("ref", "REF", -3, 2, PinElectricalType.Passive),
                    new PartPin("a", "A", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.6, 1.2, 2.6),
                    SymbolPrimitive.Polyline(-0.6, -1.0, 0.4, 0, -0.6, 1.0, -0.6, -1.0),
                    SymbolPrimitive.Line(0.55, -1.2, 0.55, 1.2)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "b0505s-1w",
                Name = "B0505S-1W isolated 5=5",
                Category = "Regulators",
                Designator = "U",
                Description = "B0505S-1W isolated DC-DC module, regulated 5 V to 5 V, 1 W. Pins in gnd out ognd; the output pair floats free of the input pair.",
                DefaultValue = "5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-74 isolated DC-DC model (datasheet typ): a regulated 5 V output referenced to its own COM pin — no ground reference crosses the barrier, ~0.8 ohm output droop, 0.25 A class limit, 80% conversion efficiency in the input readback, input UVLO at 4 V, sustained over-voltage burn. Wire the output pair anywhere (even on top of another rail).",
                Pins = new PartPin[]
                {
                    new PartPin("in", "+VIN", -3, -2, PinElectricalType.Power),
                    new PartPin("gnd", "-VIN", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "+VO", 3, -2, PinElectricalType.Power),
                    new PartPin("ognd", "-VO", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.4, -2),
                    SymbolPrimitive.Line(-3, 2, -1.4, 2),
                    SymbolPrimitive.Line(1.4, -2, 3, -2),
                    SymbolPrimitive.Line(1.4, 2, 3, 2),
                    SymbolPrimitive.Rectangle(-1.4, -2.6, 1.4, 2.6),
                    SymbolPrimitive.Line(-1.4, 0, -0.45, 0),
                    SymbolPrimitive.Line(0.45, 0, 1.4, 0),
                    SymbolPrimitive.Line(-0.2, -0.5, -0.2, 0.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "acdc-flyback-12",
                Name = "AC-DC flyback module 12 V",
                Category = "Regulators",
                Designator = "U",
                Description = "Isolated offline flyback AC-DC module (HLK-PM12 class): 85-265 VAC in to a regulated 12 V / 1 A out. Pins l n out ognd; the output pair floats free of the mains pair.",
                DefaultValue = "12",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-75 isolated flyback module model (datasheet typ): universal 85-265 VAC input, regulated 12 V behind ~0.5 ohm of droop, 1 A class limit, eta ~80% in the input readback (constant-power draw over the line cycle; pulse crest factor not modeled), below ~85 VAC startup the output rests, 30 ms soft-start, sustained over-voltage past ~430 Vpk burns. Wire the output pair anywhere (even on top of another rail) — nothing crosses the barrier.",
                Pins = new PartPin[]
                {
                    new PartPin("l", "L", -3, -2, PinElectricalType.Power),
                    new PartPin("n", "N", -3, 2, PinElectricalType.Passive),
                    new PartPin("out", "+VO", 3, -2, PinElectricalType.Power),
                    new PartPin("ognd", "-VO", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.4, -2),
                    SymbolPrimitive.Line(-3, 2, -1.4, 2),
                    SymbolPrimitive.Line(1.4, -2, 3, -2),
                    SymbolPrimitive.Line(1.4, 2, 3, 2),
                    SymbolPrimitive.Rectangle(-1.4, -2.6, 1.4, 2.6),
                    SymbolPrimitive.Polyline(-1.0, 0.0, -0.5, -0.6, 0.0, 0.6, 0.5, -0.6, 1.0, 0.0),
                    SymbolPrimitive.Line(-1.4, 0, -1.1, 0),
                    SymbolPrimitive.Line(1.1, 0, 1.4, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "uc3843-fly",
                Name = "UC3843 flyback controller",
                Category = "Regulators",
                Designator = "U",
                Description = "TI UC3843 current-mode flyback controller (65 kHz class). Pins vin fb gnd gate cs comp; wire an external MOSFET, transformer and secondary diode to make the converter. COMP is the error-amp output the opto pulls down on isolated boards (FB stays the raw sense, grounded there); leaving COMP unwired keeps the FB-input law.",
                DefaultValue = "2.5",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {n6} {value}",
                ModelNote = "Round-76 flyback controller model (datasheet typ): GATE driven 0/10.5 V, voltage-mode PI on the raw FB pin (2.5 V ref, 48% max duty), CS peak truncation at 0.9 V into the sense resistor with frequency foldback, 8.5 V UVLO (gate held down, ~0.5 mA startup draw below it; ~15 mA running), 4 ms soft-start, 30 V abs-max burn. The FB divider may wire straight to the secondary for lab purposes — real boards cross the barrier with an optocoupler + TL431.",
                Pins = new PartPin[]
                {
                    new PartPin("vin", "VCC", -3, -2, PinElectricalType.Power),
                    new PartPin("fb", "FB", -3, 0, PinElectricalType.Passive),
                    new PartPin("gnd", "GND", -3, 2, PinElectricalType.Passive),
                    new PartPin("gate", "GATE", 3, -2, PinElectricalType.Power),
                    new PartPin("cs", "CS", 3, 2, PinElectricalType.Passive),
                    new PartPin("comp", "COMP", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(1.2, -2, 3, -2),
                    SymbolPrimitive.Line(1.2, 2, 3, 2),
                    SymbolPrimitive.Line(1.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.2, -2.8, 1.2, 2.8),
                    SymbolPrimitive.Polyline(-0.2, -0.8, 0.4, -0.8, 0.4, 0.8, -0.2, 0.8, -0.2, -0.8),
                    SymbolPrimitive.Line(0.4, -2, 0.9, -2),
                    SymbolPrimitive.Line(0.1, -0.5, 0.1, 0.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "pc817-opto",
                Name = "PC817 optocoupler",
                Category = "Semiconductors",
                Designator = "U",
                Description = "PC817 phototransistor optocoupler (CTR 100% typ rank). Pins a k c e: LED pair in, transistor pair out — the feedback barrier for isolated converters.",
                DefaultValue = "1",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-77 optocoupler model (datasheet typ): LED input as an exponential junction (Vf ~1.2 V at a few mA, 50 mA abs-max burn, 6 V reverse breakdown), output transistor as a CTR-controlled sink (typ 100%, edit OptoCtr in Properties for the rank spread 50-600%) with a 0.3 V saturation knee. Pair with the TL431 on the secondary for isolated loop feedback (see RG-S).",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, -2, PinElectricalType.Input),
                    new PartPin("k", "K", -3, 2, PinElectricalType.Passive),
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.4, -2),
                    SymbolPrimitive.Line(-3, 2, -1.4, 2),
                    SymbolPrimitive.Line(1.4, -2, 3, -2),
                    SymbolPrimitive.Line(1.4, 2, 3, 2),
                    SymbolPrimitive.Rectangle(-1.4, -2.6, 1.4, 2.6),
                    SymbolPrimitive.Line(-0.6, -1.2, -0.6, 1.2),
                    SymbolPrimitive.Line(0.2, -1.2, 0.2, 1.2),
                    SymbolPrimitive.Line(-0.6, 0, -0.2, 0),
                    SymbolPrimitive.Line(-0.45, -0.5, -0.15, -0.2),
                    SymbolPrimitive.Line(-0.45, 0.5, -0.15, 0.2)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "opto-4n35",
                Name = "4N35 optocoupler",
                Category = "Semiconductors",
                Designator = "U",
                Description = "4N35 general-purpose 6-pin optocoupler (CTR 50-300 % class, 5 kVrms isolation, the classic hobby isolation part). Pins a k c e (base/NC pins unmodelled).",
                DefaultValue = "4N35",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-77 optocoupler model with CTR 50 % typ (edit OptoCtr in Properties for the rank spread): LED input as an exponential junction, output as a CTR-controlled sink with a 0.3 V saturation knee.",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, -2, PinElectricalType.Passive),
                    new PartPin("k", "K", -3, 2, PinElectricalType.Passive),
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(3, -2, 1.2, -2),
                    SymbolPrimitive.Line(3, 2, 1.2, 2),
                    SymbolPrimitive.Rectangle(-1.2, -2.4, 1.2, 2.4),
                    SymbolPrimitive.Polyline(-1.0, -1.4, -0.2, -1.4, -0.2, -0.6, -1.0, -0.6, -1.0, -1.4),
                    SymbolPrimitive.Polyline(1.0, -1.4, 0.2, -1.4, 0.2, -0.6, 1.0, -0.6, 1.0, -1.4),
                    SymbolPrimitive.Polyline(-0.9, 1.3, -0.5, 1.5, -0.9, 1.7, -0.9, 1.3)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "opto-6n137",
                Name = "6N137 high-speed optocoupler",
                Category = "Semiconductors",
                Designator = "U",
                Description = "6N137 high-speed logic-output optocoupler (10 Mbit/s class, CTR-equivalent gain far above unity at the decision threshold). Pins a k c e — the analogue core is modelled with gain 3; the logic output snaps at the knee.",
                DefaultValue = "6N137",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-77 optocoupler model with CTR 300 % equivalent (edit OptoCtr in Properties): LED input junction, CTR-controlled sink — fast single-channel isolation for the lab's digital rail feedback.",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, -2, PinElectricalType.Passive),
                    new PartPin("k", "K", -3, 2, PinElectricalType.Passive),
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -2, -1.2, -2),
                    SymbolPrimitive.Line(-3, 2, -1.2, 2),
                    SymbolPrimitive.Line(3, -2, 1.2, -2),
                    SymbolPrimitive.Line(3, 2, 1.2, 2),
                    SymbolPrimitive.Rectangle(-1.2, -2.4, 1.2, 2.4),
                    SymbolPrimitive.Polyline(-1.0, -1.4, -0.2, -1.4, -0.2, -0.6, -1.0, -0.6, -1.0, -1.4),
                    SymbolPrimitive.Polyline(1.0, -1.4, 0.2, -1.4, 0.2, -0.6, 1.0, -0.6, 1.0, -1.4),
                    SymbolPrimitive.Polyline(-0.9, 1.3, -0.5, 1.5, -0.9, 1.7, -0.9, 1.3)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "vsource",
                Name = "Voltage source",
                Category = "Sources",
                Designator = "V",
                Description = "Independent DC voltage source. Value in volts.",
                DefaultValue = "12",
                SpiceTemplate = "V{ref} {n1} {n2} DC {value}",
                Pins = new PartPin[]
                {
                    new PartPin("pos", "+", 0, -3, PinElectricalType.Power),
                    new PartPin("neg", "-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Circle(0, 0, 1.7),
                    SymbolPrimitive.Line(0, -3, 0, -1.7),
                    SymbolPrimitive.Line(0, 1.7, 0, 3),
                    SymbolPrimitive.Line(-0.5, -0.9, 0.5, -0.9),
                    SymbolPrimitive.Line(0, -1.4, 0, -0.4),
                    SymbolPrimitive.Line(-0.5, 0.9, 0.5, 0.9)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "isource",
                Name = "Current source",
                Category = "Sources",
                Designator = "I",
                Description = "Independent DC current source. Value in amps (flowing into pin pos).",
                DefaultValue = "1m",
                SpiceTemplate = "I{ref} {n1} {n2} DC {value}",
                Pins = new PartPin[]
                {
                    new PartPin("pos", "+", 0, -3, PinElectricalType.Power),
                    new PartPin("neg", "-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Circle(0, 0, 1.7),
                    SymbolPrimitive.Line(0, -3, 0, -1.7),
                    SymbolPrimitive.Line(0, 1.7, 0, 3),
                    SymbolPrimitive.Line(0, 1.0, 0, -1.0),
                    SymbolPrimitive.Line(-0.4, -0.5, 0, -1.0),
                    SymbolPrimitive.Line(0.4, -0.5, 0, -1.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "gnd",
                Name = "Ground",
                Category = "Sources",
                Designator = "GND",
                Description = "Reference node — set its GND name property: same-named grounds are one net, different names are isolated references (PGND/SGND). Empty name = GND = SPICE node 0.",
                DefaultValue = "",
                SpiceTemplate = null,
                EmitsNothing = true,
                Pins = new PartPin[]
                {
                    new PartPin("g", "0", 0, 0, PinElectricalType.Ground)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(0, 0, 0, 0.7),
                    SymbolPrimitive.Line(-1.5, 0.7, 1.5, 0.7),
                    SymbolPrimitive.Line(-1, 1.4, 1, 1.4),
                    SymbolPrimitive.Line(-0.5, 2.1, 0.5, 2.1)
                }
            });

            // ------------------------------------------------------ semiconductors
            parts.Add(new LibraryPart
            {
                Id = "diode",
                Name = "Diode",
                Category = "Semiconductors",
                Designator = "D",
                Description = "PN junction diode. Value is the model name (D1N4148…).",
                DefaultValue = "D1N4148",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("k", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.8, 0),
                    SymbolPrimitive.Polyline(-0.8, -1.4, -0.8, 1.4, 0.8, 0, -0.8, -1.4),
                    SymbolPrimitive.Line(0.8, -1.4, 0.8, 1.4),
                    SymbolPrimitive.Line(0.8, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "led",
                Name = "LED",
                Category = "Semiconductors",
                Designator = "D",
                Description = "Light-emitting diode. Value is the model name.",
                DefaultValue = "LED_RED",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "the LED is netlisted as a diode whose model is named in Value; "
                    + "the Vf/If curve arrives with the model pack (accuracy clause 1)",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("k", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.8, 0),
                    SymbolPrimitive.Polyline(-0.8, -1.4, -0.8, 1.4, 0.8, 0, -0.8, -1.4),
                    SymbolPrimitive.Line(0.8, -1.4, 0.8, 1.4),
                    SymbolPrimitive.Line(0.8, 0, 3, 0),
                    // The two emission arrows.
                    SymbolPrimitive.Line(0.3, -1.9, 1.1, -2.7),
                    SymbolPrimitive.Line(0.7, -2.7, 1.1, -2.7),
                    SymbolPrimitive.Line(1.1, -2.7, 1.1, -2.3),
                    SymbolPrimitive.Line(0.9, -1.6, 1.7, -2.4),
                    SymbolPrimitive.Line(1.3, -2.4, 1.7, -2.4),
                    SymbolPrimitive.Line(1.7, -2.4, 1.7, -2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "npn",
                Name = "NPN transistor",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "Bipolar junction transistor, NPN. Pins: C B E (node order).",
                DefaultValue = "BC547",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    // Emitter arrow pointing OUT (NPN: not pointing into the base).
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "pnp",
                Name = "PNP transistor",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "Bipolar junction transistor, PNP. Pins: C B E (node order).",
                DefaultValue = "BC557",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    // Emitter arrow pointing INTO the base (PNP).
                    SymbolPrimitive.Line(0.85, 1.95, 0.3, 1.4),
                    SymbolPrimitive.Line(0.3, 1.4, 0.4, 1.9),
                    SymbolPrimitive.Line(0.3, 1.4, 0.8, 1.6)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "nmos",
                Name = "NMOS transistor",
                Category = "Semiconductors",
                Designator = "M",
                Description = "N-channel MOSFET, enhancement mode (level-1 square-law model, generic IRF540-class). Pins: D G S B (node order).",
                DefaultValue = "IRF540",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    // Substrate arrow pointing toward the channel (NMOS).
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "pmos",
                Name = "PMOS transistor",
                Category = "Semiconductors",
                Designator = "M",
                Description = "P-channel MOSFET, enhancement mode (level-1 square-law model, generic). Pins: D G S B (node order).",
                DefaultValue = "IRF9540",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    // Substrate arrow pointing away from the channel (PMOS).
                    SymbolPrimitive.Line(-0.15, 0, 0.5, 0),
                    SymbolPrimitive.Line(0.5, 0, 0.2, -0.28),
                    SymbolPrimitive.Line(0.5, 0, 0.2, 0.28)
                }
            });

            // Round-66: exact power-device families — IGBT
            // (G-template, pins C G E in the BJT layout), TRIAC
            // (T-template, pins MT2 G MT1) and DIAC (D-template
            // intercepted by IsDiac in the engine; never confused
            // with a diode: D-behind-1855 law).
            parts.Add(new LibraryPart
            {
                Id = "ig-irgb20b60pd1",
                Name = "IRGB20B60PD1 IGBT",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "Infineon IRGB20B60PD1 - IGBT 600 V / 40 A / 215 W TO-247 (VCE(on) 2.05 V @ 15 V/13 A, Qg 68 nC, co-pack ultrafast diode). Pins: C G E.",
                DefaultValue = "IRGB20B60PD1",
                SpiceTemplate = "G{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.8, 0),
                    SymbolPrimitive.Line(-0.8, -2, -0.8, 2),
                    SymbolPrimitive.Line(-0.5, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.5, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(-0.62, 0.55, -0.62, -0.55),
                    SymbolPrimitive.Line(-0.44, 0.55, -0.44, -0.55),
                    SymbolPrimitive.Line(-0.44, -0.4, -0.44, 0.4),
                    SymbolPrimitive.Line(-0.62, -0.4, -0.62, 0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ig-fgh40n60",
                Name = "FGH40N60 IGBT",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "onsemi FGH40N60 - IGBT 600 V / 40 A TO-3P (field-stop generation, VCE(on) ~2.1 V @ 15 V). Pins: C G E.",
                DefaultValue = "FGH40N60",
                SpiceTemplate = "G{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.8, 0),
                    SymbolPrimitive.Line(-0.8, -2, -0.8, 2),
                    SymbolPrimitive.Line(-0.5, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.5, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(-0.62, 0.55, -0.62, -0.55),
                    SymbolPrimitive.Line(-0.44, 0.55, -0.44, -0.55),
                    SymbolPrimitive.Line(-0.44, -0.4, -0.44, 0.4),
                    SymbolPrimitive.Line(-0.62, -0.4, -0.62, 0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "igbt",
                Name = "IGBT (generic)",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "Generic IGBT 600 V / 40 A class (MOS-core channel + pn drop + co-pack diode + avalanche knee). Pins: C G E.",
                DefaultValue = "IGBT",
                SpiceTemplate = "G{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.8, 0),
                    SymbolPrimitive.Line(-0.8, -2, -0.8, 2),
                    SymbolPrimitive.Line(-0.5, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.5, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(-0.62, 0.55, -0.62, -0.55),
                    SymbolPrimitive.Line(-0.44, 0.55, -0.44, -0.55),
                    SymbolPrimitive.Line(-0.44, -0.4, -0.44, 0.4),
                    SymbolPrimitive.Line(-0.62, -0.4, -0.62, 0.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tr-bta16-600b",
                Name = "BTA16-600B TRIAC",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "STMicroelectronics BTA16-600B - TRIAC 600 V / 16 A RMS TO-220AB (IGT 10-50 mA all quadrants, IL/IH 60 mA max, dV/dt 500 V/us). Pins: MT2 G MT1.",
                DefaultValue = "BTA16-600B",
                SpiceTemplate = "T{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("mt2", "MT2", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("mt1", "MT1", 0, 3, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(0, -3, 0, -1.2),
                    SymbolPrimitive.Line(-1.35, -1.2, 1.35, -1.2),
                    SymbolPrimitive.Line(-1.35, 1.2, 1.35, 1.2),
                    SymbolPrimitive.Line(0, 1.2, 0, 3),
                    SymbolPrimitive.Line(-0.5, -0.42, 0.6, 0.42),
                    SymbolPrimitive.Line(0.0, 0.42, 1.0, 0.42),
                    SymbolPrimitive.Line(-3, 0, -1.1, 0),
                    SymbolPrimitive.Line(-1.1, 0, -1.1, 0.75),
                    SymbolPrimitive.Line(-1.1, 0.75, 0.05, 1.2)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tr-bta24-600brg",
                Name = "BTA24-600BRG TRIAC",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "STMicroelectronics BTA24-600BRG - TRIAC 600 V / 24 A RMS TO-3P (IGT 50 mA class, insulated TAB). Pins: MT2 G MT1.",
                DefaultValue = "BTA24-600BRG",
                SpiceTemplate = "T{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("mt2", "MT2", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("mt1", "MT1", 0, 3, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(0, -3, 0, -1.2),
                    SymbolPrimitive.Line(-1.35, -1.2, 1.35, -1.2),
                    SymbolPrimitive.Line(-1.35, 1.2, 1.35, 1.2),
                    SymbolPrimitive.Line(0, 1.2, 0, 3),
                    SymbolPrimitive.Line(-0.5, -0.42, 0.6, 0.42),
                    SymbolPrimitive.Line(0.0, 0.42, 1.0, 0.42),
                    SymbolPrimitive.Line(-3, 0, -1.1, 0),
                    SymbolPrimitive.Line(-1.1, 0, -1.1, 0.75),
                    SymbolPrimitive.Line(-1.1, 0.75, 0.05, 1.2)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "triac",
                Name = "TRIAC (generic)",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "Generic TRIAC 600 V / 16 A class (four-quadrant gate, latch/hold currents, dV/dt retrigger, breakover trip). Pins: MT2 G MT1.",
                DefaultValue = "TRIAC",
                SpiceTemplate = "T{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("mt2", "MT2", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("mt1", "MT1", 0, 3, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(0, -3, 0, -1.2),
                    SymbolPrimitive.Line(-1.35, -1.2, 1.35, -1.2),
                    SymbolPrimitive.Line(-1.35, 1.2, 1.35, 1.2),
                    SymbolPrimitive.Line(0, 1.2, 0, 3),
                    SymbolPrimitive.Line(-0.5, -0.42, 0.6, 0.42),
                    SymbolPrimitive.Line(0.0, 0.42, 1.0, 0.42),
                    SymbolPrimitive.Line(-3, 0, -1.1, 0),
                    SymbolPrimitive.Line(-1.1, 0, -1.1, 0.75),
                    SymbolPrimitive.Line(-1.1, 0.75, 0.05, 1.2)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "diac-db3",
                Name = "DB3 DIAC",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "STMicroelectronics DB3 - DIAC breakover 32 V typ (28-36 V ±3 V symmetry), phase-control gate trigger. Pins: A K.",
                DefaultValue = "DB3",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("k", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Line(-1.5, -1, -1.5, 1),
                    SymbolPrimitive.Line(-1.5, 0, 0.9, 0),
                    SymbolPrimitive.Line(0.9, -1, 0.9, 1),
                    SymbolPrimitive.Line(0.9, 0, 3, 0),
                    SymbolPrimitive.Line(-1.15, -0.45, -0.7, -0.45),
                    SymbolPrimitive.Line(-0.7, -0.45, -0.7, -0.9),
                    SymbolPrimitive.Line(1.15, 0.45, 0.7, 0.45),
                    SymbolPrimitive.Line(0.7, 0.45, 0.7, 0.9)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "diac",
                Name = "DIAC (generic)",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "Generic DIAC breakover switch (32 V class): off to VBO, fires into the Vo+R*I knee, drops out at IH. Pins: A K.",
                DefaultValue = "DIAC",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("a", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("k", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Line(-1.5, -1, -1.5, 1),
                    SymbolPrimitive.Line(-1.5, 0, 0.9, 0),
                    SymbolPrimitive.Line(0.9, -1, 0.9, 1),
                    SymbolPrimitive.Line(0.9, 0, 3, 0),
                    SymbolPrimitive.Line(-1.15, -0.45, -0.7, -0.45),
                    SymbolPrimitive.Line(-0.7, -0.45, -0.7, -0.9),
                    SymbolPrimitive.Line(1.15, 0.45, 0.7, 0.45),
                    SymbolPrimitive.Line(0.7, 0.45, 0.7, 0.9)
                }
            });

            // Round-65: exact part-number transistors —
            // per-part datasheet behaviour (ApplyTransistorDefaults).
            parts.Add(new LibraryPart
            {
                Id = "q-2n3904",
                Name = "2N3904 NPN",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "2N3904 - NPN 40 V / 200 mA TO-92 (PD 625 mW). Pins: C B E.",
                DefaultValue = "2N3904",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-2n3906",
                Name = "2N3906 PNP",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "2N3906 - PNP -40 V / -200 mA TO-92 (PD 625 mW). Pins: C B E.",
                DefaultValue = "2N3906",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.85, 1.95, 0.3, 1.4),
                    SymbolPrimitive.Line(0.3, 1.4, 0.4, 1.9),
                    SymbolPrimitive.Line(0.3, 1.4, 0.8, 1.6)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-bc547",
                Name = "BC547 NPN",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "BC547 - NPN 45 V / 100 mA TO-92 (PD 500 mW). Pins: C B E.",
                DefaultValue = "BC547",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-bc557",
                Name = "BC557 PNP",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "BC557 - PNP -45 V / -100 mA TO-92 (PD 500 mW). Pins: C B E.",
                DefaultValue = "BC557",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.85, 1.95, 0.3, 1.4),
                    SymbolPrimitive.Line(0.3, 1.4, 0.4, 1.9),
                    SymbolPrimitive.Line(0.3, 1.4, 0.8, 1.6)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-bc337",
                Name = "BC337 NPN",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "BC337 - NPN 50 V / 800 mA TO-92 (PD 625 mW). Pins: C B E.",
                DefaultValue = "BC337",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-bc327",
                Name = "BC327 PNP",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "BC327 - PNP -50 V / -800 mA TO-92 (PD 625 mW). Pins: C B E.",
                DefaultValue = "BC327",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.85, 1.95, 0.3, 1.4),
                    SymbolPrimitive.Line(0.3, 1.4, 0.4, 1.9),
                    SymbolPrimitive.Line(0.3, 1.4, 0.8, 1.6)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-2n2222",
                Name = "2N2222 NPN",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "2N2222 - NPN 40 V / 800 mA metal can (PD 500 mW). Pins: C B E.",
                DefaultValue = "2N2222",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-2n2907",
                Name = "2N2907 PNP",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "2N2907 - PNP -60 V / -600 mA metal can (PD 625 mW). Pins: C B E.",
                DefaultValue = "2N2907",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.85, 1.95, 0.3, 1.4),
                    SymbolPrimitive.Line(0.3, 1.4, 0.4, 1.9),
                    SymbolPrimitive.Line(0.3, 1.4, 0.8, 1.6)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-tip31c",
                Name = "TIP31C NPN",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "TIP31C - NPN 100 V / 3 A TO-220 (PD 40 W). Pins: C B E.",
                DefaultValue = "TIP31C",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-tip32c",
                Name = "TIP32C PNP",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "TIP32C - PNP -100 V / -3 A TO-220 (PD 40 W). Pins: C B E.",
                DefaultValue = "TIP32C",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.85, 1.95, 0.3, 1.4),
                    SymbolPrimitive.Line(0.3, 1.4, 0.4, 1.9),
                    SymbolPrimitive.Line(0.3, 1.4, 0.8, 1.6)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-tip120",
                Name = "TIP120 Darlington",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "TIP120 - NPN Darlington 60 V / 5 A TO-220 (PD 65 W), hFE >= 1000. Modelled as one compound-gain junction pair (Vbe ~1.3 V). Pins: C B E.",
                DefaultValue = "TIP120",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-bd139",
                Name = "BD139 NPN",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "BD139 - NPN 80 V / 1.5 A TO-126 (PD 12.5 W). Pins: C B E.",
                DefaultValue = "BD139",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.3, 1.4, 0.85, 1.95),
                    SymbolPrimitive.Line(0.85, 1.95, 0.4, 1.9),
                    SymbolPrimitive.Line(0.85, 1.95, 0.8, 1.5)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-bd140",
                Name = "BD140 PNP",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "BD140 - PNP -80 V / -1.5 A TO-126 (PD 12.5 W). Pins: C B E.",
                DefaultValue = "BD140",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -0.6, 0),
                    SymbolPrimitive.Line(-0.6, -2, -0.6, 2),
                    SymbolPrimitive.Line(-0.6, -0.9, 0.9, -2),
                    SymbolPrimitive.Line(0.9, -2, 3, -2),
                    SymbolPrimitive.Line(-0.6, 0.9, 0.9, 2),
                    SymbolPrimitive.Line(0.9, 2, 3, 2),
                    SymbolPrimitive.Line(0.85, 1.95, 0.3, 1.4),
                    SymbolPrimitive.Line(0.3, 1.4, 0.4, 1.9),
                    SymbolPrimitive.Line(0.3, 1.4, 0.8, 1.6)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "q-2n3055",
                Name = "2N3055 NPN 60 V / 15 A",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "2N3055 classic NPN power transistor 60 V / 15 A / 115 W (TO-3, beta ~20-70 at load, the lab bench classic for linear supplies and sinks). Pins: C B E.",
                DefaultValue = "2N3055",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                ModelNote = "R83 junction model (datasheet typ): low beta at load (Ikf ~4 A), 60 V Vceo, TO-3 thermal (1.5 C/W junction-case, 200 C max) with junction march and burn.",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(3, -2, 1.2, -2),
                    SymbolPrimitive.Line(3, 2, 1.2, 2),
                    SymbolPrimitive.Line(-3, 0, -0.4, 0),
                    SymbolPrimitive.Circle(0.7, 0, 1.7),
                    SymbolPrimitive.Line(0.2, -1.5, 0.2, 1.5),
                    SymbolPrimitive.Line(-0.4, -0.9, 0.2, -0.4),
                    SymbolPrimitive.Polyline(-0.4, -0.9, -0.45, -0.45, -0.05, -0.35)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "q-mje13005",
                Name = "MJE13005 NPN 400 V / 4 A",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "MJE13005 high-voltage NPN switching transistor 400 V / 4 A / 75 W (TO-220, beta ~15-40, CFL and offline converter switch). Pins: C B E.",
                DefaultValue = "MJE13005",
                SpiceTemplate = "Q{ref} {n1} {n2} {n3} {value}",
                ModelNote = "R83 junction model (datasheet typ): 400 V Vceo, slow switch (TauF ~120 ns, storage charge visible), 8 C/W junction thermal, 150 C max.",
                Pins = new PartPin[]
                {
                    new PartPin("c", "C", 3, -2, PinElectricalType.Passive),
                    new PartPin("b", "B", -3, 0, PinElectricalType.Input),
                    new PartPin("e", "E", 3, 2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(3, -2, 1.2, -2),
                    SymbolPrimitive.Line(3, 2, 1.2, 2),
                    SymbolPrimitive.Line(-3, 0, -0.4, 0),
                    SymbolPrimitive.Circle(0.7, 0, 1.7),
                    SymbolPrimitive.Line(0.2, -1.5, 0.2, 1.5),
                    SymbolPrimitive.Line(-0.4, -0.9, 0.2, -0.4),
                    SymbolPrimitive.Polyline(-0.4, -0.9, -0.45, -0.45, -0.05, -0.35)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irlz34n",
                Name = "IRLZ34N NMOS 30 V logic gate",
                Category = "Semiconductors",
                Designator = "Q",
                Description = "IRLZ34N logic-level NMOS 30 V / 18 A (TO-220, Vth 1.0-2.0 V — drives straight from 5 V logic). Pins: G D S.",
                DefaultValue = "IRLZ34N",
                // The discrete bulk is tied to S; SPICE still needs a
                // fourth node, so repeat the source node explicitly.
                SpiceTemplate = "M{ref} {n2} {n1} {n3} {n3} {value}",
                ModelNote = "R83 junction model (datasheet typ): Vth 1.6 V, 36 W TO-220 thermal, body diode 30 V, gate charge visible.",
                Pins = new PartPin[]
                {
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("d", "D", 3, -2, PinElectricalType.Passive),
                    new PartPin("s", "S", 3, 2, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(3, -2, 1.2, -2),
                    SymbolPrimitive.Line(3, 2, 1.2, 2),
                    SymbolPrimitive.Line(-3, 0, -0.4, 0),
                    SymbolPrimitive.Circle(0.7, 0, 1.7),
                    SymbolPrimitive.Line(-0.4, -1.5, -0.4, 1.5),
                    SymbolPrimitive.Line(-0.1, -1.5, -0.1, 1.5),
                    SymbolPrimitive.Line(-0.1, -0.9, 1.0, -0.9),
                    SymbolPrimitive.Line(-0.1, 0.9, 1.0, 0.9),
                    SymbolPrimitive.Line(1.0, -0.9, 1.0, -2.0),
                    SymbolPrimitive.Line(1.0, 0.9, 1.0, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-2n7000",
                Name = "2N7000 NMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "2N7000 - N-channel MOSFET 60 V / 200 mA TO-92. Rds(on) <= 5 ohm at VGS = 10 V. Pins: D G S B.",
                DefaultValue = "2N7000",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-ao3400",
                Name = "AO3400 NMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "AO3400 - N-channel 30 V / 5.7 A SOT-23. Rds(on) <= 28 mohm at VGS = 4.5 V. Pins: D G S B.",
                DefaultValue = "AO3400",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irfz44n",
                Name = "IRFZ44N NMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "IRFZ44N - N-channel 55 V / 49 A TO-220. Rds(on) <= 17.5 mohm at VGS = 10 V. Pins: D G S B.",
                DefaultValue = "IRFZ44N",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irlz44n",
                Name = "IRLZ44N NMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "IRLZ44N - logic-level N-channel 55 V / 47 A TO-220. Rds(on) <= 25 mohm at VGS = 5 V. Pins: D G S B.",
                DefaultValue = "IRLZ44N",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irf540n",
                Name = "IRF540N NMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "IRF540N - N-channel 100 V / 33 A TO-220. Rds(on) <= 44 mohm at VGS = 10 V. Pins: D G S B.",
                DefaultValue = "IRF540N",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irl540n",
                Name = "IRL540N NMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "IRL540N - logic-level N-channel 55 V / 36 A TO-220. Rds(on) <= 44 mohm at VGS = 5 V. Pins: D G S B.",
                DefaultValue = "IRL540N",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irf3205",
                Name = "IRF3205 NMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "IRF3205 - N-channel 55 V / 110 A TO-220. Rds(on) <= 8 mohm at VGS = 10 V. Pins: D G S B.",
                DefaultValue = "IRF3205",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(0.5, 0, -0.15, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, -0.28),
                    SymbolPrimitive.Line(-0.15, 0, 0.15, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-ao3401",
                Name = "AO3401 PMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "AO3401 - P-channel -30 V / -4 A SOT-23. Rds(on) <= 60 mohm at VGS = -4.5 V. Pins: D G S B.",
                DefaultValue = "AO3401",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.5, 0),
                    SymbolPrimitive.Line(0.5, 0, 0.2, -0.28),
                    SymbolPrimitive.Line(0.5, 0, 0.2, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irf4905",
                Name = "IRF4905 PMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "IRF4905 - P-channel -55 V / -74 A TO-220. Rds(on) <= 74 mohm at VGS = -10 V. Pins: D G S B.",
                DefaultValue = "IRF4905",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.5, 0),
                    SymbolPrimitive.Line(0.5, 0, 0.2, -0.28),
                    SymbolPrimitive.Line(0.5, 0, 0.2, 0.28)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "m-irf9530n",
                Name = "IRF9530N PMOS",
                Category = "Semiconductors",
                Designator = "M",
                Description = "IRF9530N - P-channel -100 V / -14 A TO-220. Rds(on) <= 117 mohm at VGS = -10 V. Pins: D G S B.",
                DefaultValue = "IRF9530N",
                SpiceTemplate = "M{ref} {n1} {n2} {n3} {n4} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("d", "D", 0, -3, PinElectricalType.Passive),
                    new PartPin("g", "G", -3, 0, PinElectricalType.Input),
                    new PartPin("s", "S", 0, 3, PinElectricalType.Passive),
                    new PartPin("b", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Line(-1.2, -2, -1.2, 2),
                    SymbolPrimitive.Line(-0.4, -2, -0.4, -0.7),
                    SymbolPrimitive.Line(-0.4, -0.35, -0.4, 0.35),
                    SymbolPrimitive.Line(-0.4, 0.7, -0.4, 2),
                    SymbolPrimitive.Line(-0.4, -1.4, 0, -1.4),
                    SymbolPrimitive.Line(0, -1.4, 0, -3),
                    SymbolPrimitive.Line(-0.4, 1.4, 0, 1.4),
                    SymbolPrimitive.Line(0, 1.4, 0, 3),
                    SymbolPrimitive.Line(-0.4, 0, 3, 0),
                    SymbolPrimitive.Line(-0.15, 0, 0.5, 0),
                    SymbolPrimitive.Line(0.5, 0, 0.2, -0.28),
                    SymbolPrimitive.Line(0.5, 0, 0.2, 0.28)
                }
            });

            // -------------------------------------------------------- amplifiers
            parts.Add(new LibraryPart
            {
                Id = "opamp",
                Name = "Operational amplifier",
                Category = "Amplifiers",
                Designator = "U",
                Description = "General-purpose op-amp (741 class). Pins: in+ in- out v+ v- — power it or it does nothing.",
                DefaultValue = "OPAMP_GENERIC",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-67 datasheet model in the engine: Aol 200k, GBW 1 MHz, SR 0.5 V/us, sat +-2.5 V, Ro 75, Rin 2M, Ib 80 nA, Iq 1.7 mA, CM +-12 V on +-15 V, supply 10..36 V. Pins: in+ in- out v+ v-. The supply pins are REAL — unpowered, the output collapses to the negative rail.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ua741",
                Name = "uA741 (TI)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "The classic 741: +-5..+-18 V supplies, 1 MHz GBW, 0.5 V/us slew. Pins: in+ in- out v+ v-.",
                DefaultValue = "UA741",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-67 datasheet model in the engine: Aol 200k (106 dB), GBW 1 MHz, SR 0.5 V/us, sat 2.5/2.5 V, Ro 75, Rin 2M, Ib 80 nA, Iq 1.7 mA, CM drops 3/3 V, supply 10..36 V. Pins: in+ in- out v+ v-. The supply pins are REAL — unpowered, the output collapses to the negative rail.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm358",
                Name = "LM358 (TI)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "Dual low-power op-amp: single 3..32 V supply, inputs swing to ground, output swings to ~0 V. Pins: in+ in- out v+ v-.",
                DefaultValue = "LM358",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-67 datasheet model in the engine: Aol 100k (100 dB), GBW 1 MHz, SR 0.3 V/us, sat hi 1.5 V / lo 0.02 V, Ro 75, Rin 1M, Ib 45 nA, Iq 0.5 mA, CM 0..V+-1.5, supply 3..32 V. Pins: in+ in- out v+ v-. The supply pins are REAL — unpowered, the output collapses to the negative rail.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ne5532",
                Name = "NE5532 (TI)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "Low-noise dual: 10 MHz GBW, 9 V/us slew, +-22 V supplies. Pins: in+ in- out v+ v-.",
                DefaultValue = "NE5532",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-67 datasheet model in the engine: Aol 100k (100 dB), GBW 10 MHz, SR 9 V/us, sat 2/2 V, Ro 50, Rin 15M, Ib 200 nA, Iq 4 mA, CM drops 3/3 V, supply 10..44 V. Pins: in+ in- out v+ v-. The supply pins are REAL — unpowered, the output collapses to the negative rail.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tl072",
                Name = "TL072 (TI)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "JFET-input dual: 3 MHz, 13 V/us, 65 pA bias, +-18 V. Pins: in+ in- out v+ v-.",
                DefaultValue = "TL072",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-67 datasheet model in the engine: Aol 100k (100 dB), GBW 3 MHz, SR 13 V/us, sat 1.5/1.5 V, Ro 75, Rin 1e10, Ib 65 pA, Iq 1.4 mA, CM drops 3/3 V, supply 7..36 V. Pins: in+ in- out v+ v-. The supply pins are REAL — unpowered, the output collapses to the negative rail.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });


            parts.Add(new LibraryPart
            {
                Id = "op07",
                Name = "OP07C (TI precursor)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "Precision op-amp: Vos typ 75 uV, 0.6 MHz GBW, 0.3 V/us, +-3..+-18 V supplies. Pins: in+ in- out v+ v-.",
                DefaultValue = "OP07",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-69 datasheet model (TI OP07C typ): Aol 200k, GBW 0.6 MHz, SR 0.3 V/us, sat 2.5/2.5 V, Ro 75, Rin 2M, Ib 36 nA, Iq 1.8 mA, CM +-13.5 V on +-15 V, supply 6..36 V, Vos 75 uV. The supply pins are REAL.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "mcp6001",
                Name = "MCP6001 (Microchip)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "1 MHz RRIO micro-power op-amp: 100 uA typ, 1.8..6 V single supply, SOT-23-5. Pins: in+ in- out v+ v-.",
                DefaultValue = "MCP6001",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-69 datasheet model (Microchip MCP6001 typ): Aol 100k, GBW 1 MHz, SR 0.6 V/us, sat 0.05/0.05 V (rail-to-rail out), Ro 200, Rin 1e12 (CMOS), Ib 1 pA, Iq 100 uA, CM beyond both rails, supply 1.8..6 V, Vos 1 mV. The supply pins are REAL.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm339",
                Name = "LM339 (TI)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "Quad comparator (one amplifier modeled): OPEN-COLLECTOR output — needs a pull-up resistor. Pins: in+ in- out v+ v-.",
                DefaultValue = "LM339",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-69 datasheet model (TI LM339 typ): comparator gain 200k, GBW 1.3 MHz, SR 1.0 V/us, open-collector output (Vce sat ~0.12 V; the HIGH state is an open circuit — fit a pull-up to V+), Ro 50 sunk, Rin 1M, Ib 25 nA, Iq 0.8 mA, CM to both rails, supply 2..36 V.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "lm393",
                Name = "LM393 (TI)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "Dual comparator (one amplifier modeled): open-collector output, 0.4 mA class. Pins: in+ in- out v+ v-.",
                DefaultValue = "LM393",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-69 datasheet model (TI LM393 typ): like the LM339 with Iq 0.4 mA per amplifier. Open-collector output — fit a pull-up resistor for the high state.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "opa2134",
                Name = "OPA2134 (TI)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "FET-input audio op-amp: 8 MHz GBW, 20 V/us slew, class-AB output. Pins: in+ in- out v+ v-.",
                DefaultValue = "OPA2134",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-69 datasheet model (TI OPA2134 typ): Aol 200k, GBW 8 MHz, SR 20 V/us, sat 1.5/1.5 V, Ro 40, Rin 1e10 (FET), Ib 5 pA, Iq 3 mA, CM +-12.5 V on +-15 V, supply 10..36 V, Vos 0.5 mV.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ca3140",
                Name = "CA3140 (RCA)",
                Category = "Amplifiers",
                Designator = "U",
                Description = "BiFET MOS-input classic: >1e12 ohm inputs, 4.5 MHz GBW, 9 V/us. Pins: in+ in- out v+ v-.",
                DefaultValue = "CA3140",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {n5} {value}",
                ModelNote = "Round-69 datasheet model (RCA CA3140 typ): Aol 100k, GBW 4.5 MHz, SR 9 V/us, sat 1.5/1.0 V, Ro 75, Rin 1e12 (MOS gate), Ib 10 pA, Iq 4 mA, CM drops 3/3 V, supply 5..36 V, Vos 6 mV.",
                Pins = new PartPin[]
                {
                    new PartPin("in+", "+", -3, -2, PinElectricalType.Input),
                    new PartPin("in-", "-", -3, 2, PinElectricalType.Input),
                    new PartPin("out", "out", 4, 0, PinElectricalType.Output),
                    new PartPin("v+", "V+", 0, -3, PinElectricalType.Power),
                    new PartPin("v-", "V-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Polyline(-2, -3, -2, 3, 3, 0, -2, -3),
                    SymbolPrimitive.Line(-3, -2, -2, -2),
                    SymbolPrimitive.Line(-3, 2, -2, 2),
                    SymbolPrimitive.Line(3, 0, 4, 0),
                    SymbolPrimitive.Line(0, -3, 0, -1.8),
                    SymbolPrimitive.Line(0, 1.8, 0, 3),
                    SymbolPrimitive.Line(-0.5, -3, 0.5, -3),
                    SymbolPrimitive.Line(-0.5, 3, 0.5, 3),
                    SymbolPrimitive.Line(-1.7, -2.3, -1.1, -2.3),
                    SymbolPrimitive.Line(-1.4, -2.6, -1.4, -2.0),
                    SymbolPrimitive.Line(-1.7, 2.0, -1.1, 2.0)
                }
            });

            // ------------------------------------------------------------- power
            parts.Add(new LibraryPart
            {
                Id = "transformer",
                Name = "Transformer (generic 1:1)",
                Category = "Power",
                Designator = "T",
                Description = "Two-winding transformer (primary p1-p2, secondary s1-s2): coupled inductors with magnetizing flux memory, saturation, core loss and leakage. 1:1 LM 10 mH.",
                DefaultValue = "1:1",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 engine law (StampXfmr): BE companions per winding (DCR + leakage), magnetizing branch Lm with soft saturation Lm/(1+(Im/Isat)^2) floored at 2%, core-loss Rc, winding self-capacitances, copper-tempco DCR, winding heating to the insulation ceiling. Edit the fields in Properties.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ei30-2va",
                Name = "EI30 2VA 230:12 V",
                Category = "Power",
                Designator = "T",
                Description = "EI30 laminate power transformer, 2 VA, 230 V to 12 V (0.17 A). Pins p1 p2 s1 s2.",
                DefaultValue = "230:12",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 frame model: Lm/Isat/Rc off the frame's VA/B-H envelope; DCR and leakage follow the copper window. Past ~1.75x rated primary volts the insulation punctures; hot windings fail open at the class ceiling. Lm 1.8 H, Isat 0.30 A, R1 260 ohm, R2 3.2 ohm, Rc 150k (P0 ~0.35 W).",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ei38-3va",
                Name = "EI38 3VA 230:24 V",
                Category = "Power",
                Designator = "T",
                Description = "EI38 laminate power transformer, 3 VA, 230 V to 24 V. Pins p1 p2 s1 s2.",
                DefaultValue = "230:24",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 frame model: Lm/Isat/Rc off the frame's VA/B-H envelope; DCR and leakage follow the copper window. Past ~1.75x rated primary volts the insulation punctures; hot windings fail open at the class ceiling. Lm 2.8 H, Isat 0.38 A, R1 150 ohm, R2 5.5 ohm, Rc 115k.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ei48-5va",
                Name = "EI48 5VA 230:12 V",
                Category = "Power",
                Designator = "T",
                Description = "EI48 laminate power transformer, 5 VA, 230 V to 12 V (0.42 A). Pins p1 p2 s1 s2.",
                DefaultValue = "230:12",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 frame model: Lm/Isat/Rc off the frame's VA/B-H envelope; DCR and leakage follow the copper window. Past ~1.75x rated primary volts the insulation punctures; hot windings fail open at the class ceiling. Lm 6 H, Isat 0.22 A, R1 55 ohm, R2 0.28 ohm, Rc 66k (P0 ~0.8 W).",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ei66-20va",
                Name = "EI66 20VA 230:24 V",
                Category = "Power",
                Designator = "T",
                Description = "EI66 laminate power transformer, 20 VA, 230 V to 24 V (0.83 A). Pins p1 p2 s1 s2.",
                DefaultValue = "230:24",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 frame model: Lm/Isat/Rc off the frame's VA/B-H envelope; DCR and leakage follow the copper window. Past ~1.75x rated primary volts the insulation punctures; hot windings fail open at the class ceiling. Lm 12 H, Isat 0.85 A, R1 18 ohm, R2 0.45 ohm, Rc 40k.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ei86-50va",
                Name = "EI86 50VA 230:24 V",
                Category = "Power",
                Designator = "T",
                Description = "EI86 laminate power transformer, 50 VA, 230 V to 24 V (2.1 A). Pins p1 p2 s1 s2.",
                DefaultValue = "230:24",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 frame model: Lm/Isat/Rc off the frame's VA/B-H envelope; DCR and leakage follow the copper window. Past ~1.75x rated primary volts the insulation punctures; hot windings fail open at the class ceiling. Lm 18 H, Isat 1.6 A, R1 6.5 ohm, R2 0.16 ohm, Rc 26k (P0 ~2 W), class F.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ee16-pulse",
                Name = "EE16 pulse 1:1",
                Category = "Power",
                Designator = "T",
                Description = "EE16/8/5 ferrite pulse transformer, 1:1, interleaved (leakage ~6 uH). For gate drives and 1:1 isolation. Pins p1 p2 s1 s2.",
                DefaultValue = "1:1",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 ferrite frame model: Lm 2.2 mH, Isat 1.2 A, R1=R2=0.8 ohm, Rc 2.2k core loss, Cp 25 pF per winding. The volt-second budget saturates the core exactly like the hardware.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ee25-flyback",
                Name = "EE25 flyback 62:4",
                Category = "Power",
                Designator = "T",
                Description = "EE25 gapped ferrite flyback transformer (off-line SMPS class, ~80 W): Np 62 / Ns 4, Lm 1.1 mH. Pins p1 p2 s1 s2.",
                DefaultValue = "62:4",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 gapped-ferrite model: Lm 1.1 mH, Isat knee 2.5 A (the gap sets the energy), R1 0.9 ohm, leakage 15 uH primary-referred. Drive it GAP-D for flyback: Im integrates the on-time volts and collapses Lm/(1+(Im/Isat)^2) when over-fluxed.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "tx-ee42-flyback",
                Name = "EE42 flyback 68:6",
                Category = "Power",
                Designator = "T",
                Description = "EE42 gapped ferrite flyback transformer (~150 W class): Np 68 / Ns 6, Lm 2.4 mH. Pins p1 p2 s1 s2.",
                DefaultValue = "68:6",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 gapped-ferrite model: Lm 2.4 mH, Isat knee 5 A, R1 0.3 ohm, R2 15 mohm, leakage 28 uH.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "choke-cm-10mh",
                Name = "Common-mode choke 2x10 mH",
                Category = "Power",
                Designator = "T",
                Description = "Common-mode choke: two 10 mH windings. Wire p1 -> circuit -> s2 with s1 dotted to p2's side (series-aiding): CM sees ~20 mH, differential the 25 uH leakage. Pins p1 p2 s1 s2.",
                DefaultValue = "2x10mH",
                SpiceTemplate = "X{ref} {n1} {n2} {n3} {n4} {value}",
                ModelNote = "Round-69 CMC model: n=1, Lm 10 mH (common-mode magnetizing), leakage 25 uH (the differential inductance), R 0.35 ohm per winding. Dots: p1 and s1 are the dotted ends.",
                Pins = new PartPin[]
                {
                    new PartPin("p1", "p1", -4, -2, PinElectricalType.Passive),
                    new PartPin("p2", "p2", -4, 2, PinElectricalType.Passive),
                    new PartPin("s1", "s1", 4, -2, PinElectricalType.Passive),
                    new PartPin("s2", "s2", 4, 2, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-4, -2, -1.5, -2),
                    SymbolPrimitive.Line(-4, 2, -1.5, 2),
                    SymbolPrimitive.Polyline(
                        -1.5, -2, -2.136, -1.75, -2.4, -1.5, -2.136, -1.25, -1.5, -1,
                        -2.136, -0.75, -2.4, -0.5, -2.136, -0.25, -1.5, 0,
                        -2.136, 0.25, -2.4, 0.5, -2.136, 0.75, -1.5, 1,
                        -2.136, 1.25, -2.4, 1.5, -2.136, 1.75, -1.5, 2),
                    SymbolPrimitive.Line(4, -2, 1.5, -2),
                    SymbolPrimitive.Line(4, 2, 1.5, 2),
                    SymbolPrimitive.Polyline(
                        1.5, -2, 2.136, -1.75, 2.4, -1.5, 2.136, -1.25, 1.5, -1,
                        2.136, -0.75, 2.4, -0.5, 2.136, -0.25, 1.5, 0,
                        2.136, 0.25, 2.4, 0.5, 2.136, 0.75, 1.5, 1,
                        2.136, 1.25, 2.4, 1.5, 2.136, 1.75, 1.5, 2),
                    SymbolPrimitive.Line(-0.4, -2.4, -0.4, 2.4),
                    SymbolPrimitive.Line(0.4, -2.4, 0.4, 2.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "ind-drum-100u",
                Name = "Ferrite drum choke 100 uH 3 A",
                Category = "Power",
                Designator = "L",
                Description = "Radial ferrite drum choke 100 uH / 3 A class (8x10 mm drum, the standard switcher energy choke; saturates near 4 A). Pins: 1 2.",
                DefaultValue = "100u",
                SpiceTemplate = "L{ref} {n1} {n2} {value}",
                ModelNote = "R83 inductor family (ferrite drum): series L with winding R ~60 mOhm, core-loss parallel R, soft saturation knee near the 3 A rating — the L6-8 drum silhouette.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Polyline(-1.8, 0, -1.5, 0.8, -0.9, 0.8, -0.6, 0, -0.3, 0.8, 0.3, 0.8, 0.6, 0, 0.9, 0.8, 1.5, 0.8, 1.8, 0),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ind-tor-33u",
                Name = "Iron-powder toroid 33 uH 8 A",
                Category = "Power",
                Designator = "L",
                Description = "Iron-powder toroid (T-130 class, red) 33 uH / 8 A — the classic buck output and PFC choke core: low loss, gentle saturation. Pins: 1 2.",
                DefaultValue = "33u",
                SpiceTemplate = "L{ref} {n1} {n2} {value}",
                ModelNote = "R83 inductor family (iron-powder toroid): series L with winding R ~25 mOhm, very soft saturation (iron-powder's distributed gap) — the toroid silhouette.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Polyline(-1.8, 0, -1.5, 0.8, -0.9, 0.8, -0.6, 0, -0.3, 0.8, 0.3, 0.8, 0.6, 0, 0.9, 0.8, 1.5, 0.8, 1.8, 0),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "ind-air-10u",
                Name = "Air-core coil 10 uH 5 A",
                Category = "Power",
                Designator = "L",
                Description = "Air-core coil 10 uH / 5 A (single-layer solenoid, no core to saturate — RF tanks and snubbers). Pins: 1 2.",
                DefaultValue = "10u",
                SpiceTemplate = "L{ref} {n1} {n2} {value}",
                ModelNote = "R83 inductor family (air core): series L with winding R ~40 mOhm, NO saturation (mu_r = 1) — the hollow solenoid silhouette.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.8, 0),
                    SymbolPrimitive.Polyline(-1.8, 0, -1.5, 0.8, -0.9, 0.8, -0.6, 0, -0.3, 0.8, 0.3, 0.8, 0.6, 0, 0.9, 0.8, 1.5, 0.8, 1.8, 0),
                    SymbolPrimitive.Line(1.8, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "fuse",
                Name = "Fuse (generic T1A)",
                Category = "Protection",
                Designator = "F",
                Description = "Glass fuse, slow-blow 1 A, 250 V (IEC box symbol). Edit In / F-vs-T / voltage in Properties. Pins 1 2.",
                DefaultValue = "0.09",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "Round-69 element law: I^2 heating toward the IEC time-current band (fast F / slow T), copper tempco on the cold resistance, melt-open at 300 C. The deck exports the cold resistance only.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Polyline(
                        -1.4, -0.9, 1.4, -0.9, 1.4, 0.9, -1.4, 0.9, -1.4, -0.9),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "fuse-5x20-f05a",
                Name = "Fuse 5x20 F0.5A",
                Category = "Protection",
                Designator = "F",
                Description = "Glass cartridge fuse 5x20 mm, FAST 0.5 A, 250 V. Pins 1 2.",
                DefaultValue = "0.168",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "Round-69 element law: I^2 heating toward the IEC time-current band (fast F / slow T), copper tempco on the cold resistance, melt-open at 300 C. The deck exports the cold resistance only. Fast band: 5x melts in ~50 ms, 2.5x in ~0.3 s.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Polyline(
                        -1.4, -0.9, 1.4, -0.9, 1.4, 0.9, -1.4, 0.9, -1.4, -0.9),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "fuse-5x20-f1a",
                Name = "Fuse 5x20 F1A",
                Category = "Protection",
                Designator = "F",
                Description = "Glass cartridge fuse 5x20 mm, FAST 1 A, 250 V. Pins 1 2.",
                DefaultValue = "0.09",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "Round-69 element law: I^2 heating toward the IEC time-current band (fast F / slow T), copper tempco on the cold resistance, melt-open at 300 C. The deck exports the cold resistance only. Fast band: 10x in ~20 ms, 2x in ~0.55 s, never at 1.25x.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Polyline(
                        -1.4, -0.9, 1.4, -0.9, 1.4, 0.9, -1.4, 0.9, -1.4, -0.9),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "fuse-5x20-t1a",
                Name = "Fuse 5x20 T1A (slow)",
                Category = "Protection",
                Designator = "F",
                Description = "Glass cartridge fuse 5x20 mm, TIME-LAG (slow-blow) 1 A, 250 V — rides motor inrush. Pins 1 2.",
                DefaultValue = "0.09",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "Round-69 element law: I^2 heating toward the IEC time-current band (fast F / slow T), copper tempco on the cold resistance, melt-open at 300 C. The deck exports the cold resistance only. Slow band: 2x in ~8 s, 5x in ~1 s; inrush survives, overload melts.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Polyline(
                        -1.4, -0.9, 1.4, -0.9, 1.4, 0.9, -1.4, 0.9, -1.4, -0.9),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "fuse-5x20-t5a",
                Name = "Fuse 5x20 T5A (slow)",
                Category = "Protection",
                Designator = "F",
                Description = "Glass cartridge fuse 5x20 mm, TIME-LAG (slow-blow) 5 A, 250 V. Pins 1 2.",
                DefaultValue = "0.0211",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "Round-69 element law: I^2 heating toward the IEC time-current band (fast F / slow T), copper tempco on the cold resistance, melt-open at 300 C. The deck exports the cold resistance only. Slow band scaled to the 5 A frame (tau grows as In^0.35).",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Polyline(
                        -1.4, -0.9, 1.4, -0.9, 1.4, 0.9, -1.4, 0.9, -1.4, -0.9),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "fuse-1206-1a",
                Name = "Fuse 1206 F1A SMD",
                Category = "Protection",
                Designator = "F",
                Description = "SMD chip fuse 1206, FAST 1 A, 125 V. Pins 1 2.",
                DefaultValue = "0.09",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "Round-69 element law: I^2 heating toward the IEC time-current band (fast F / slow T), copper tempco on the cold resistance, melt-open at 300 C. The deck exports the cold resistance only. Chip thermal mass is small: tau scales down with the frame.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Polyline(
                        -1.4, -0.9, 1.4, -0.9, 1.4, 0.9, -1.4, 0.9, -1.4, -0.9),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            parts.Add(new LibraryPart
            {
                Id = "switch",
                Name = "Switch (SPST)",
                Category = "Power",
                Designator = "S",
                Description = "Single-pole single-throw switch. Netlisted as a closed contact.",
                DefaultValue = "0.001",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "the switch starts closed as a real contact (press it in the "
                    + "lab — bounce, arc and weld are modeled in the solve)",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Line(-1.2, 0, 1.0, -1.5),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            // ------------------------------------------------- ChilaBoard
            // switch families (round-30, from chilaboard/Altium-Library,
            // cached in external/chila_db.csv): the same real contact
            // model, family-shaped — momentary vs latching, datasheet
            // ratings, contact R and bounce window applied by
            // SchematicSheet.ApplySwitchDefaults at placement.
            parts.Add(new LibraryPart
            {
                Id = "sw-tact",
                Name = "Tact Pushbutton",
                Category = "Power",
                Designator = "S",
                Description = "Momentary tactile pushbutton (ALPS SKHH-class, "
                    + "6x6 THD). Closes while held — press and release in the lab.",
                DefaultValue = "0.05",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "momentary contact: closed only while pressed (50 mA / "
                    + "12 VDC class, 50 mΩ, 5 ms bounce)",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Line(-1.2, 0, 1.0, -1.5),
                    SymbolPrimitive.Line(1.4, 0, 3, 0),
                    // the button: stem + bar above the blade
                    SymbolPrimitive.Line(1.0, -1.5, 1.0, -2.2),
                    SymbolPrimitive.Line(-0.4, -2.2, 2.4, -2.2)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-tact4",
                Name = "Tact Pushbutton 4-pin",
                Category = "Power",
                Designator = "S",
                Description = "Momentary tactile pushbutton, 4-pin 6x6 (pins 1-2 internally common, 3-4 internally common — ONE real contact between the pairs, exactly the physical part's plate). Press and release in the lab.",
                DefaultValue = "0.05",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "R83: the 4-pin tact — 1-2 and 3-4 are 1 mOhm internal pair jumpers; one switch element (press, 5 ms bounce, arc, weld) rides between the pairs.",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, -1, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, -1, PinElectricalType.Passive),
                    new PartPin("3", "3", -3, 1, PinElectricalType.Passive),
                    new PartPin("4", "4", 3, 1, PinElectricalType.Passive),
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, -1, -1.4, -1),
                    SymbolPrimitive.Circle(-1, -1, 0.25),
                    SymbolPrimitive.Circle(1, -1, 0.25),
                    SymbolPrimitive.Line(-1, -1, 1, -1),
                    SymbolPrimitive.Line(1.4, -1, 3, -1),
                    SymbolPrimitive.Line(-3, 1, -1.4, 1),
                    SymbolPrimitive.Circle(-1, 1, 0.25),
                    SymbolPrimitive.Circle(1, 1, 0.25),
                    SymbolPrimitive.Line(-1, 1, 1, 1),
                    SymbolPrimitive.Line(1.4, 1, 3, 1),
                    SymbolPrimitive.Line(-1.6, -1, -1.6, 1),
                    SymbolPrimitive.Line(1.6, -1, 1.6, 1),
                    SymbolPrimitive.Line(0, -1, 0, -2.0),
                    SymbolPrimitive.Line(-0.4, -2.0, 0.4, -2.0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-toggle",
                Name = "Toggle Switch",
                Category = "Power",
                Designator = "S",
                Description = "Latching toggle switch (NKK M2012-class SPDT, "
                    + "3 A / 125 VAC). Stays flipped — press to toggle.",
                DefaultValue = "0.01",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "latching contact (NKK M2012 row: 3 A, 125 VAC/30 VDC, "
                    + "10 mΩ, 5 ms bounce)",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Line(-1.2, 0, 1.0, -1.5),
                    SymbolPrimitive.Line(1.4, 0, 3, 0),
                    // the toggle handle off the blade tip
                    SymbolPrimitive.Line(1.0, -1.5, 1.9, -2.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-slide",
                Name = "Slide Switch",
                Category = "Power",
                Designator = "S",
                Description = "Latching slide switch (Diptronics MSS3-class SPDT, "
                    + "signal level: 24 VDC / 25 mA). Stays slid.",
                DefaultValue = "0.05",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "signal-level latching contact (MSS3 row: 24 VDC/25 mA, "
                    + "50 mΩ, 2 ms bounce)",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    // enclosed body: the slide actuator lives in a box
                    SymbolPrimitive.Line(-3, 0, -2.2, 0),
                    SymbolPrimitive.Line(2.2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-2.2, -1.3, 2.2, 1.3),
                    SymbolPrimitive.Circle(-1.0, 0, 0.25),
                    SymbolPrimitive.Circle(1.0, 0, 0.25),
                    SymbolPrimitive.Line(-1.0, 0, 0.8, -0.9),
                    SymbolPrimitive.Rectangle(0.2, -1.7, 1.4, -1.3)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-dip",
                Name = "DIP Switch",
                Category = "Power",
                Designator = "S",
                Description = "Latching DIP switch (C&K DIPSW-class, 100 mA / "
                    + "50 VDC). One pole of the bank, stays flipped.",
                DefaultValue = "0.05",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "latching contact (DIPSW class: 100 mA / 50 VDC, "
                    + "50 mΩ, 2 ms bounce)",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    // the tall DIP package around the pole
                    SymbolPrimitive.Line(-3, 0, -1.6, 0),
                    SymbolPrimitive.Line(1.6, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-1.6, -2.0, 1.6, 2.0),
                    SymbolPrimitive.Circle(-0.7, 0, 0.2),
                    SymbolPrimitive.Circle(0.7, 0, 0.2),
                    SymbolPrimitive.Line(-0.7, 0, 0.5, -1.3)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-rocker",
                Name = "Rocker Switch",
                Category = "Power",
                Designator = "S",
                Description = "Latching panel rocker switch (6 A / 125 VAC class). "
                    + "Rocks on — press to flip.",
                DefaultValue = "0.01",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "latching power contact (panel-rocker class: 6 A / "
                    + "125 VAC, 10 mΩ, 5 ms bounce)",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Line(-1.2, 0, 1.0, -1.5),
                    SymbolPrimitive.Line(1.4, 0, 3, 0),
                    // the tilted rocker plate over the pivot
                    SymbolPrimitive.Line(-1.8, -2.1, 1.8, -1.3),
                    SymbolPrimitive.Line(1.0, -1.5, 1.3, -1.55)
                }
            });

            // ------------------------------------- multi-throw (round-30e)
            // Three pins in the order C (common), A, B — position 0
            // conducts C–A, the last position C–B, and a 3-position
            // middle is OFF (both throws open). The handle cycles on
            // every press; each throw chatters, arcs and welds on
            // its own contact slot.
            parts.Add(new LibraryPart
            {
                Id = "sw-spdt",
                Name = "SPDT Toggle (2-position)",
                Category = "Power",
                Designator = "S",
                Description = "Two-position toggle (on-on): the common "
                    + "throw switches between A and B. NKK M2012-class, "
                    + "3 A / 125 VAC.",
                DefaultValue = "0.01",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "2-position latching contact (M2012 SPDT row: "
                    + "3 A, 125 VAC/30 VDC) — press cycles A ↔ B",
                Pins = new PartPin[]
                {
                    new PartPin("C", "C", 0, 2, PinElectricalType.Passive),
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("B", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Line(1.5, 0, 3, 0),
                    SymbolPrimitive.Line(0, 2, 0, 1.5),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Circle(0, 1.3, 0.25),
                    // the lever resting on throw A
                    SymbolPrimitive.Line(0, 1.3, -1.0, -0.8)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-onoffon",
                Name = "ON-OFF-ON (3-position)",
                Category = "Power",
                Designator = "S",
                Description = "Three-position toggle: A — OFF — B. The "
                    + "middle position opens both throws (ships OFF).",
                DefaultValue = "0.01",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "3-position latching contact — press cycles "
                    + "A → OFF → B; the center opens both throws",
                Pins = new PartPin[]
                {
                    new PartPin("C", "C", 0, 2, PinElectricalType.Passive),
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("B", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Line(1.5, 0, 3, 0),
                    SymbolPrimitive.Line(0, 2, 0, 1.5),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Circle(0, 1.3, 0.25),
                    // the lever at rest in the middle (OFF) + the
                    // center notch that marks the detent
                    SymbolPrimitive.Line(0, 1.3, 0, -0.9),
                    SymbolPrimitive.Line(-0.5, -1.4, 0.5, -1.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-mom3",
                Name = "Momentary ON-OFF-ON",
                Category = "Power",
                Designator = "S",
                Description = "Spring-return 3-position toggle: hold a "
                    + "throw while pressed, release snaps back to OFF.",
                DefaultValue = "0.01",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "momentary 3-position contact — release "
                    + "springs the handle back to the center (OFF)",
                Pins = new PartPin[]
                {
                    new PartPin("C", "C", 0, 2, PinElectricalType.Passive),
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("B", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Line(1.5, 0, 3, 0),
                    SymbolPrimitive.Line(0, 2, 0, 1.5),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Circle(0, 1.3, 0.25),
                    SymbolPrimitive.Line(0, 1.3, 0, -0.9),
                    // the return spring under the common
                    SymbolPrimitive.Polyline(
                        -0.7, 2.4, -0.35, 2.8, 0, 2.4,
                        0.35, 2.8, 0.7, 2.4)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-micro",
                Name = "Microswitch (snap-action)",
                Category = "Power",
                Designator = "S",
                Description = "Snap-action microswitch (SPDT, lever "
                    + "actuated) — fast make/break, 2 ms bounce.",
                DefaultValue = "0.05",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "snap-action SPDT latching contact (lever "
                    + "class: 125 V/3 A, 50 mΩ, 2 ms bounce)",
                Pins = new PartPin[]
                {
                    new PartPin("C", "C", 0, 2, PinElectricalType.Passive),
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("B", "B", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    // the snap-action body with its lever arm
                    SymbolPrimitive.Line(-3, 0, -2, 0),
                    SymbolPrimitive.Line(2, 0, 3, 0),
                    SymbolPrimitive.Rectangle(-2, -0.6, 2, 1.0),
                    SymbolPrimitive.Line(0, 2, 0, 1.0),
                    SymbolPrimitive.Circle(0, 1.0, 0.22),
                    SymbolPrimitive.Line(0, 1.0, -1.1, -0.3),
                    SymbolPrimitive.Line(-2, -0.6, -2.8, -1.5)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "sw-pushlock",
                Name = "Push-Lock Pushbutton",
                Category = "Power",
                Designator = "S",
                Description = "Push-push latching button (pen style): "
                    + "press to latch ON, press again to release.",
                DefaultValue = "0.05",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                ModelNote = "latching pushbutton — press to latch, press "
                    + "again to release (signal class: 12 V/50 mA)",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.4, 0),
                    SymbolPrimitive.Circle(-1.2, 0, 0.25),
                    SymbolPrimitive.Circle(1.2, 0, 0.25),
                    SymbolPrimitive.Line(-1.2, 0, 1.0, -1.5),
                    SymbolPrimitive.Line(1.4, 0, 3, 0),
                    // the button stem + TWO bars: press twice
                    SymbolPrimitive.Line(1.0, -1.5, 1.0, -2.0),
                    SymbolPrimitive.Line(-0.4, -2.0, 2.4, -2.0),
                    SymbolPrimitive.Line(-0.4, -2.6, 2.4, -2.6)
                }
            });

            // ------------------------------------- diode families (run-3)
            // Pins are [0] = A (anode), [1] = K (cathode); the bridge
            // carries four: P (+), N (−), AC1, AC2. The physics lives
            // in the solve (StampDiode: Shockley + breakdown +
            // depletion C); these entries carry the family symbols and
            // the class ratings ApplyDiodeDefaults installs. (The
            // base junction itself is the Semiconductors "diode" part
            // above — round-16 removed a shadowed duplicate row with
            // the same id, which failed the unique-ids invariant.)
            parts.Add(new LibraryPart
            {
                Id = "d-signal",
                Name = "Small-Signal Diode",
                Category = "Semiconductors",
                Designator = "D",
                Description = "Fast small-signal switching junction "
                    + "(1N4148 class): low capacitance, 100 V / 200 mA.",
                DefaultValue = "signal",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "fast signal junction (Cj ≈ 4 pF class) — "
                    + "100 V / 200 mA switching",
                Pins = new PartPin[]
                {
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("K", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Polyline(
                        -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                    SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "d-schottky",
                Name = "Schottky Diode",
                Category = "Semiconductors",
                Designator = "D",
                Description = "Metal–semiconductor (Schottky) barrier — "
                    + "≈0.3 V drop, no minority storage, low Vr class.",
                DefaultValue = "schottky",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "Schottky barrier (Is 1e-7 ≈ 0.3 V at 10 mA) "
                    + "— fast, leaky in reverse, 40 V class",
                Pins = new PartPin[]
                {
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("K", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Polyline(
                        -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                    // the S-serif cathode (both hooks the same way)
                    SymbolPrimitive.Line(1.4, -1.4, 1.4, 1.4),
                    SymbolPrimitive.Line(1.4, -1.4, 2.0, -1.4),
                    SymbolPrimitive.Line(1.4, 1.4, 2.0, 1.4),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "d-zener",
                Name = "Zener Diode",
                Category = "Semiconductors",
                Designator = "D",
                Description = "Reverse-breakdown regulator diode — "
                    + "clamps at its knee (5.1 V class default) with a "
                    + "stiff dynamic resistance.",
                DefaultValue = "zener",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "reverse clamp at the knee (5.1 V class, "
                    + "Rz ≈ 5 Ω) — the FUNCTION is breakdown",
                Pins = new PartPin[]
                {
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("K", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Polyline(
                        -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                    // the bent zener cathode
                    SymbolPrimitive.Line(1.4, -1.5, 1.4, 1.5),
                    SymbolPrimitive.Line(0.8, -1.5, 1.4, -1.5),
                    SymbolPrimitive.Line(1.4, 1.5, 2.0, 1.5),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "d-tvs",
                Name = "TVS Diode",
                Category = "Semiconductors",
                Designator = "D",
                Description = "Transient-voltage suppressor — a stiff "
                    + "clamp for surge/ESD (5 V working class), same "
                    + "breakdown physics as the zener, lower slope.",
                DefaultValue = "tvs",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "transient clamp (5 V class, ≈1 Ω slope) — "
                    + "surges clamp; sustained overstress burns it",
                Pins = new PartPin[]
                {
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("K", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Polyline(
                        -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                    // double-hooked transient cathode
                    SymbolPrimitive.Line(1.4, -1.6, 1.4, 1.6),
                    SymbolPrimitive.Line(0.8, -1.6, 1.4, -1.6),
                    SymbolPrimitive.Line(1.4, -1.6, 2.0, -1.6),
                    SymbolPrimitive.Line(0.8, 1.6, 1.4, 1.6),
                    SymbolPrimitive.Line(1.4, 1.6, 2.0, 1.6),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "d-led",
                Name = "LED",
                Category = "Semiconductors",
                Designator = "D",
                Description = "Light-emitting diode — injects radiative "
                    + "recombination current (≈2.1 V at 20 mA green/red "
                    + "class); emits while forward-biased.",
                DefaultValue = "led",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "emissive junction (Is 1e-19, n2 ≈ 2.1 V at "
                    + "20 mA) — DiodeLight glows with the forward current",
                Pins = new PartPin[]
                {
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("K", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Polyline(
                        -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                    SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                    SymbolPrimitive.Line(1.4, 0, 3, 0),
                    // two emission arrows leaving the body
                    SymbolPrimitive.Line(0.0, -1.5, 1.0, -2.5),
                    SymbolPrimitive.Line(1.0, -2.5, 0.55, -2.4),
                    SymbolPrimitive.Line(0.7, -1.1, 1.7, -2.1),
                    SymbolPrimitive.Line(1.7, -2.1, 1.25, -2.0)
                }
            });
            // The LED colour families (round-4): the ChilaBoard
            // census carries RED 42 / GRN 48 / BLU 25 / WHT 21 /
            // YEL 7 / AMB 6 rows — one part per colour, Is fitted
            // so the class Vf lands at 20 mA (red1.95 … blue 3.10).
            // Same emissive symbol; the canvas halo wears the colour.
            string[] ledColors = { "red", "yellow", "amber", "blue", "white" };
            double[] ledVf = { 1.95, 2.05, 2.00, 3.10, 3.10 };
            for (int li = 0; li < ledColors.Length; li++)
            {
                string col = ledColors[li];
                string pretty = col.Substring(0, 1).ToUpperInvariant()
                    + col.Substring(1);
                parts.Add(new LibraryPart
                {
                    Id = "d-led-" + col,
                    Name = pretty + " LED",
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = pretty + " emissive junction — ≈"
                        + ledVf[li].ToString("0.00",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " V at 20 mA, " + col + " emission halo.",
                    DefaultValue = "led",
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "emissive " + col + " junction (class "
                        + ledVf[li].ToString("0.00",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " V @ 20 mA) — DiodeLight glows in " + col,
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0, PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                        SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                        SymbolPrimitive.Line(1.4, 0, 3, 0),
                        SymbolPrimitive.Line(0.0, -1.5, 1.0, -2.5),
                        SymbolPrimitive.Line(1.0, -2.5, 0.55, -2.4),
                        SymbolPrimitive.Line(0.7, -1.1, 1.7, -2.1),
                        SymbolPrimitive.Line(1.7, -2.1, 1.25, -2.0)
                    }
                });
            }
            // Round-6: the ordinary family — the 1N400x ladder (the
            // most-used rectifier series) + the 3 A workhorse, as
            // datasheet part numbers. The seven ladder parts share
            // one physics block and differ ONLY in VRRM.
            string[] ordNames = { "1N4001", "1N4002", "1N4003",
                "1N4004", "1N4005", "1N4006", "1N4007" };
            int[] ordVrrm = { 50, 100, 200, 400, 600, 800, 1000 };
            for (int oi = 0; oi < ordNames.Length; oi++)
            {
                string pn = ordNames[oi];
                int vr = ordVrrm[oi];
                parts.Add(new LibraryPart
                {
                    Id = "d-" + pn.ToLowerInvariant(),
                    Name = pn,
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "1.0 A standard-recovery rectifier"
                        + " (DO-41) — VRRM " + vr.ToString(
                            System.Globalization.CultureInfo
                                .InvariantCulture)
                        + " V, VF ≤ 1.0 V at 1 A, IR 5 µA (Vishay "
                        + "88503 / Diodes DS28002).",
                    DefaultValue = pn,
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + pn + ": VRRM "
                        + vr.ToString(System.Globalization.CultureInfo
                            .InvariantCulture)
                        + " V, IF 1 A, VF ≤1.0 V @1 A, IR 5 µA, "
                        + "trr 2 µs typ",
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                        SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                        SymbolPrimitive.Line(1.4, 0, 3, 0)
                    }
                });
            }
            parts.Add(new LibraryPart
            {
                Id = "d-1n5408",
                Name = "1N5408",
                Category = "Semiconductors",
                Designator = "D",
                Description = "3.0 A standard-recovery rectifier "
                    + "(DO-201AD) — VRRM 1000 V, VF ≤ 1.2 V at 3 A, "
                    + "IR 5 µA, IFSM 200 A (Vishay 88516).",
                DefaultValue = "1N5408",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "datasheet 1N5408: VRRM 1000 V, IF 3 A, "
                    + "VF ≤1.2 V @3 A, IR 5 µA, CT 30 pF @4 V",
                Pins = new PartPin[]
                {
                    new PartPin("A", "A", -3, 0, PinElectricalType.Passive),
                    new PartPin("K", "K", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Polyline(
                        -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                    SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });

            // Round-7: the bridge family — the GBU8xx 8 A ladder
            // (SMC N1890: 801=100 V … 810=1000 V) + the MB10S SMD
            // workhorse (Diodes DS39045). Four pins each (P N AC1
            // AC2), same bridge symbol as the base part; the
            // datasheet table decides the ladder step.
            string[] gbuNames = { "GBU801", "GBU802", "GBU804",
                "GBU806", "GBU808", "GBU810" };
            int[] gbuVrrm = { 100, 200, 400, 600, 800, 1000 };
            for (int gi = 0; gi < gbuNames.Length; gi++)
            {
                string gn = gbuNames[gi];
                int gv = gbuVrrm[gi];
                parts.Add(new LibraryPart
                {
                    Id = "d-" + gn.ToLowerInvariant(),
                    Name = gn,
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "8.0 A single-phase bridge "
                        + "(GBU) — VRRM " + gv.ToString(
                            System.Globalization.CultureInfo
                                .InvariantCulture)
                        + " V, VF ≤ 1.0 V at 4 A, IR 5 µA (SMC "
                        + "N1890 / Diodes GBU810).",
                    DefaultValue = gn,
                    SpiceTemplate = "D{ref} {n3} {n1} {value}",
                    ModelNote = "datasheet " + gn + ": VRRM "
                        + gv.ToString(System.Globalization.CultureInfo
                            .InvariantCulture)
                        + " V, IO 8 A, VF ≤1.0 V @4 A, IR 5 µA, "
                        + "CJ 75 pF",
                    Pins = new PartPin[]
                    {
                        new PartPin("P", "P", 0, 3,
                            PinElectricalType.Passive),
                        new PartPin("N", "N", 0, -3,
                            PinElectricalType.Passive),
                        new PartPin("AC1", "AC1", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("AC2", "AC2", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = BridgeSymbol()
                });
            }
            parts.Add(new LibraryPart
            {
                Id = "d-mb10s",
                Name = "MB10S",
                Category = "Semiconductors",
                Designator = "D",
                Description = "0.8 A SMD single-phase bridge "
                    + "(MBS / TO-269AA) — VRRM 1000 V, VF typ "
                    + "0.93 V at 0.8 A, trr 1.5 µs (Diodes DS39045).",
                DefaultValue = "MB10S",
                SpiceTemplate = "D{ref} {n3} {n1} {value}",
                ModelNote = "datasheet MB10S: VRRM 1000 V, IO 0.8 A, "
                    + "VF typ 0.93 V @0.8 A, IR 5 µA, trr 1.5 µs",
                Pins = new PartPin[]
                {
                    new PartPin("P", "P", 0, 3, PinElectricalType.Passive),
                    new PartPin("N", "N", 0, -3, PinElectricalType.Passive),
                    new PartPin("AC1", "AC1", -3, 0,
                        PinElectricalType.Passive),
                    new PartPin("AC2", "AC2", 3, 0,
                        PinElectricalType.Passive)
                },
                Symbol = BridgeSymbol()
            });

            // Round-8: the zener family — the 1N47xxA 1 W ladder
            // (Central R2 / onsemi: Vz 3.3…100 V, 5 %), popular
            // values only. Each part number carries its own
            // datasheet row through ApplyZener1N; the bent-cathode
            // zener symbol is shared with the base part.
            string[] zenNames = { "1N4728", "1N4733", "1N4735",
                "1N4739", "1N4742", "1N4749", "1N4764" };
            double[] zenVz = { 3.3, 5.1, 6.2, 9.1, 12.0, 24.0,
                100.0 };
            for (int zi = 0; zi < zenNames.Length; zi++)
            {
                string zn = zenNames[zi];
                double zv = zenVz[zi];
                parts.Add(new LibraryPart
                {
                    Id = "d-" + zn.ToLowerInvariant(),
                    Name = zn,
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "1.0 W silicon zener (DO-41) — "
                        + "Vz " + zv.ToString(
                            System.Globalization.CultureInfo
                                .InvariantCulture)
                        + " V ±5 % @ Izt, Zzt per the datasheet"
                        + " row (Central 1N47xxA).",
                    DefaultValue = zn,
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + zn + ": Vz "
                        + zv.ToString(System.Globalization.CultureInfo
                            .InvariantCulture)
                        + " V @ Izt, PD 1 W, IR @ VR, TC %/°C",
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                        // the bent zener cathode
                        SymbolPrimitive.Line(1.4, -1.5, 1.4, 1.5),
                        SymbolPrimitive.Line(0.8, -1.5, 1.4, -1.5),
                        SymbolPrimitive.Line(1.4, 1.5, 2.0, 1.5),
                        SymbolPrimitive.Line(1.4, 0, 3, 0)
                    }
                });
            }

            // Round-9: the fast family — the UF400x ultrafast
            // ladder (Vishay 88755: 50…1000 V) + the 1N4148, the
            // most-used signal switch (Diodes DS12019). Datasheet
            // part numbers only; the base signal/standard parts
            // stay as they are.
            parts.Add(new LibraryPart
            {
                Id = "d-1n4148",
                Name = "1N4148",
                Category = "Semiconductors",
                Designator = "D",
                Description = "75 V / 300 mA fast signal switch "
                    + "(DO-35) — trr 4 ns, CT 4 pF, VF ≤ 1.0 V at "
                    + "10 mA (Diodes DS12019 / Vishay 81857).",
                DefaultValue = "1N4148",
                SpiceTemplate = "D{ref} {n1} {n2} {value}",
                ModelNote = "datasheet 1N4148: VR 75 V, IFM 300 mA, "
                    + "PD 0.5 W, trr 4 ns, CT 4 pF @0 V, IR 5 µA",
                Pins = new PartPin[]
                {
                    new PartPin("A", "A", -3, 0,
                        PinElectricalType.Passive),
                    new PartPin("K", "K", 3, 0,
                        PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.2, 0),
                    SymbolPrimitive.Polyline(
                        -1.2, -1.2, -1.2, 1.2, 1.2, 0, -1.2, -1.2),
                    SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                    SymbolPrimitive.Line(1.4, 0, 3, 0)
                }
            });
            string[] ufNames = { "UF4001", "UF4002", "UF4003",
                "UF4004", "UF4005", "UF4006", "UF4007" };
            int[] ufVrrm = { 50, 100, 200, 400, 600, 800, 1000 };
            for (int ui = 0; ui < ufNames.Length; ui++)
            {
                string un = ufNames[ui];
                int uv = ufVrrm[ui];
                string trrTxt = ui < 3 ? "50" : "75";
                parts.Add(new LibraryPart
                {
                    Id = "d-" + un.ToLowerInvariant(),
                    Name = un,
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "1.0 A ultrafast rectifier "
                        + "(DO-41) — VRRM " + uv.ToString(
                            System.Globalization.CultureInfo
                                .InvariantCulture)
                        + " V, trr " + trrTxt + " ns, VF typ 1.0 V "
                        + "at 1 A (Vishay 88755).",
                    DefaultValue = un,
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + un + ": VRRM "
                        + uv.ToString(System.Globalization.CultureInfo
                            .InvariantCulture)
                        + " V, IF 1 A, trr " + trrTxt + " ns, "
                        + "IR 10 µA, CJ 17 pF",
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0,
                            -1.2, -1.2),
                        SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                        SymbolPrimitive.Line(1.4, 0, 3, 0)
                    }
                });
            }

            // Round-10: the schottky family — the 1N5817/18/19
            // (1 A DO-41) and 1N5820/21/22 (3 A DO-201AD)
            // ladders (Vishay 88525 / Diodes ds23001 / onsemi),
            // popular values only. Two loops, shared symbol.
            string[] skNames1 = { "1N5817", "1N5818", "1N5819" };
            int[] skVrrm1 = { 20, 30, 40 };
            for (int si = 0; si < skNames1.Length; si++)
            {
                string sn = skNames1[si];
                int sv = skVrrm1[si];
                parts.Add(new LibraryPart
                {
                    Id = "d-" + sn.ToLowerInvariant(),
                    Name = sn,
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "1.0 A Schottky barrier "
                        + "rectifier (DO-41) — VRRM " + sv.ToString(
                            System.Globalization.CultureInfo
                                .InvariantCulture)
                        + " V, VF ≤ 0.6 V at 1 A, IR 1 mA "
                        + "(Vishay 88525).",
                    DefaultValue = sn,
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + sn + ": VRRM "
                        + sv.ToString(System.Globalization.CultureInfo
                            .InvariantCulture)
                        + " V, IF 1 A, VF ≤0.60 V @1 A, IR 1 mA, "
                        + "CJ 110 pF",
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0,
                            -1.2, -1.2),
                        // the schottky cathode hooks
                        SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                        SymbolPrimitive.Line(0.6, -1.2, 1.4, -1.2),
                        SymbolPrimitive.Line(1.4, 1.2, 2.0, 1.2),
                        SymbolPrimitive.Line(1.4, 0, 3, 0)
                    }
                });
            }
            string[] skNames2 = { "1N5820", "1N5821", "1N5822" };
            int[] skVrrm2 = { 20, 30, 40 };
            for (int sj = 0; sj < skNames2.Length; sj++)
            {
                string sn2 = skNames2[sj];
                int sv2 = skVrrm2[sj];
                parts.Add(new LibraryPart
                {
                    Id = "d-" + sn2.ToLowerInvariant(),
                    Name = sn2,
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "3.0 A Schottky barrier "
                        + "rectifier (DO-201AD) — VRRM " + sv2.ToString(
                            System.Globalization.CultureInfo
                                .InvariantCulture)
                        + " V, VF ≤ 0.525 V at 3 A, IR 2 mA "
                        + "(onsemi / ST).",
                    DefaultValue = sn2,
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + sn2 + ": VRRM "
                        + sv2.ToString(System.Globalization.CultureInfo
                            .InvariantCulture)
                        + " V, IF 3 A, VF ≤0.525 V @3 A, IR 2 mA, "
                        + "CJ 200 pF",
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0,
                            -1.2, -1.2),
                        SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                        SymbolPrimitive.Line(0.6, -1.2, 1.4, -1.2),
                        SymbolPrimitive.Line(1.4, 1.2, 2.0, 1.2),
                        SymbolPrimitive.Line(1.4, 0, 3, 0)
                    }
                });
            }

            // Round-11: the TVS family by part number — the
            // P6KE6.8A/12A/24A (600 W, DO-15) and the 1.5KE6.8CA/
            // 1.5KE24CA (1500 W, DO-201) clamps (Littelfuse /
            // Vishay / onsemi). Unidirectional "A" / bidirectional
            // "CA" popular values only.
            string[] tvsNames = { "P6KE6.8A", "P6KE12A",
                "P6KE24A", "1.5KE6.8CA", "1.5KE24CA" };
            string[] tvsIds = { "d-p6ke6-8a", "d-p6ke12a",
                "d-p6ke24a", "d-1-5ke6-8ca", "d-1-5ke24ca" };
            string[] tvsNotes = {
                "600 W, VWM 5.8 V, VBR 6.45-7.14 V, VC 10.5 V",
                "600 W, VWM 10.2 V, VBR 11.4-12.6 V, VC 16.7 V",
                "600 W, VWM 20.5 V, VBR 22.8-25.2 V, VC 33.2 V",
                "1500 W, VWM 5.8 V, VBR 6.45-7.14 V, VC 10.5 V",
                "1500 W, VWM 20.5 V, VBR 22.8-25.2 V, VC 33.2 V" };
            for (int ti = 0; ti < tvsNames.Length; ti++)
            {
                parts.Add(new LibraryPart
                {
                    Id = tvsIds[ti],
                    Name = tvsNames[ti],
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "Transient voltage suppressor "
                        + "(TVS) — " + tvsNotes[ti] + " "
                        + "(Littelfuse / Vishay datasheet).",
                    DefaultValue = tvsNames[ti],
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + tvsNames[ti] + ": "
                        + tvsNotes[ti],
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0,
                            -1.2, -1.2),
                        SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                        // the TVS cathode "wings" (zener-style)
                        SymbolPrimitive.Line(0.6, -1.2, 1.4, -1.2),
                        SymbolPrimitive.Line(1.4, 1.2, 2.0, 1.2),
                        SymbolPrimitive.Line(1.4, 0, 3, 0)
                    }
                });
            }

            // Round-12: LED part numbers — the Kingbright WP7113
            // 5 mm (T-1 3/4) indicator trio, the most-used THT
            // LED family. Datasheet rows; blue/white stay the
            // round-4 class parts (no 5 mm THT blue/white lens
            // in the ChilaBoard census).
            string[] wpNames = { "WP7113ID", "WP7113YD",
                "WP7113GD" };
            string[] wpIds = { "d-wp7113id", "d-wp7113yd",
                "d-wp7113gd" };
            string[] wpDesc = {
                "High-efficiency red 627 nm (GaAsP/GaP) — "
                    + "VF typ 1.9 V @ 10 mA, IF 30 mA, VR 5 V",
                "Yellow 590 nm (GaAsP/GaP) — VF typ 1.95 V "
                    + "@ 10 mA, IF 30 mA, VR 5 V",
                "Green 565 nm (GaP) — VF typ 2.0 V @ 10 mA, "
                    + "IF DC 25 mA, VR 5 V" };
            for (int wi = 0; wi < wpNames.Length; wi++)
            {
                parts.Add(new LibraryPart
                {
                    Id = wpIds[wi],
                    Name = wpNames[wi],
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = "5 mm (T-1 3/4) indicator LED "
                        + "— " + wpDesc[wi] + " (Kingbright "
                        + "datasheet).",
                    DefaultValue = wpNames[wi],
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + wpNames[wi] + ": "
                        + wpDesc[wi],
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        SymbolPrimitive.Line(-3, 0, -1.2, 0),
                        SymbolPrimitive.Polyline(
                            -1.2, -1.2, -1.2, 1.2, 1.2, 0,
                            -1.2, -1.2),
                        SymbolPrimitive.Line(1.4, -1.2, 1.4, 1.2),
                        SymbolPrimitive.Line(1.4, 0, 3, 0),
                        // two emission arrows leaving the body
                        SymbolPrimitive.Line(0.0, -1.5, 1.0, -2.5),
                        SymbolPrimitive.Line(1.0, -2.5, 0.55, -2.4),
                        SymbolPrimitive.Line(0.7, -1.1, 1.7, -2.1),
                        SymbolPrimitive.Line(1.7, -2.1, 1.25, -2.0)
                    }
                });
            }

            // Round-13: the LAST diode batch — SMD survivors by
            // part number: the SS14/SS34 schottkys, the SA5.0A/
            // SA12A/SA24A 500 W clamps + the SMCJ24A 1500 W SMD
            // clamp, and the LTST-C190KGKT 0603 green LED.
            string[] smdNames = { "SS14", "SS34", "SA5.0A",
                "SA12A", "SA24A", "SMCJ24A", "LTST-C190KGKT" };
            string[] smdIds = { "d-ss14", "d-ss34", "d-sa5-0a",
                "d-sa12a", "d-sa24a", "d-smcj24a",
                "d-ltst-c190kgkt" };
            string[] smdNotes = {
                "1 A / 40 V Schottky, SMA (DO-214AC) — VF ≤0.50 V"
                    + " @1 A, IR 0.2 mA (Vishay 88746)",
                "3 A / 40 V Schottky, SMC (DO-214AB) — VF ≤0.50 V"
                    + " @3 A, IR 0.5 mA (onsemi SS32–SS310)",
                "500 W TVS, DO-15 — VWM 5.0 V, VBR 6.40–7.00 V,"
                    + " VC 9.2 V @55.4 A (Littelfuse)",
                "500 W TVS, DO-15 — VWM 12 V, VBR 13.30–14.70 V,"
                    + " VC 19.9 V @25.6 A (Littelfuse)",
                "500 W TVS, DO-15 — VWM 24 V, VBR 26.70–29.50 V,"
                    + " VC 38.9 V @13.1 A (Littelfuse)",
                "1500 W TVS, SMC (DO-214AB) — VWM 24 V, VBR"
                    + " 26.70–29.50 V, VC 38.9 V @38.6 A"
                    + " (Littelfuse)",
                "0603 green SMD LED (AlInGaP) — VF 1.9–2.4 V"
                    + " @20 mA, λd 571 nm, IF 30 mA (Lite-On)" };
            for (int mi = 0; mi < smdNames.Length; mi++)
            {
                bool isLed = mi == smdNames.Length - 1;
                parts.Add(new LibraryPart
                {
                    Id = smdIds[mi],
                    Name = smdNames[mi],
                    Category = "Semiconductors",
                    Designator = "D",
                    Description = smdNotes[mi] + ".",
                    DefaultValue = smdNames[mi],
                    SpiceTemplate = "D{ref} {n1} {n2} {value}",
                    ModelNote = "datasheet " + smdNames[mi] + ": "
                        + smdNotes[mi],
                    Pins = new PartPin[]
                    {
                        new PartPin("A", "A", -3, 0,
                            PinElectricalType.Passive),
                        new PartPin("K", "K", 3, 0,
                            PinElectricalType.Passive)
                    },
                    Symbol = isLed
                        ? new SymbolPrimitive[]
                        {
                            SymbolPrimitive.Line(-3, 0, -1.2, 0),
                            SymbolPrimitive.Polyline(
                                -1.2, -1.2, -1.2, 1.2, 1.2, 0,
                                -1.2, -1.2),
                            SymbolPrimitive.Line(1.4, -1.2, 1.4,
                                1.2),
                            SymbolPrimitive.Line(1.4, 0, 3, 0),
                            SymbolPrimitive.Line(0.0, -1.5, 1.0,
                                -2.5),
                            SymbolPrimitive.Line(1.0, -2.5, 0.55,
                                -2.4),
                            SymbolPrimitive.Line(0.7, -1.1, 1.7,
                                -2.1),
                            SymbolPrimitive.Line(1.7, -2.1, 1.25,
                                -2.0)
                        }
                        : new SymbolPrimitive[]
                        {
                            SymbolPrimitive.Line(-3, 0, -1.2, 0),
                            SymbolPrimitive.Polyline(
                                -1.2, -1.2, -1.2, 1.2, 1.2, 0,
                                -1.2, -1.2),
                            SymbolPrimitive.Line(1.4, -1.2, 1.4,
                                1.2),
                            SymbolPrimitive.Line(1.4, 0, 3, 0)
                        }
                });
            }

            parts.Add(new LibraryPart
            {
                Id = "d-bridge",
                Name = "Bridge Rectifier",
                Category = "Semiconductors",
                Designator = "D",
                Description = "Four junctions in the classic bridge "
                    + "configuration — full-wave rectification in one "
                    + "package (600 V / 1 A class).",
                DefaultValue = "bridge",
                // The FIRST junction rides the template ({n3} = AC1 →
                // {n1} = P); NetlistBuilder appends the other three
                // (round-30f) so the deck carries all four.
                SpiceTemplate = "D{ref} {n3} {n1} {value}",
                ModelNote = "four junctions (AC1/AC2 feed +, − lifts "
                    + "them) — full-wave rectification",
                Pins = new PartPin[]
                {
                    new PartPin("P", "P", 0, 3, PinElectricalType.Passive),
                    new PartPin("N", "N", 0, -3, PinElectricalType.Passive),
                    new PartPin("AC1", "AC1", -3, 0, PinElectricalType.Passive),
                    new PartPin("AC2", "AC2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(0, 3, 0, 1.6),
                    SymbolPrimitive.Line(0, -3, 0, -1.6),
                    SymbolPrimitive.Line(-3, 0, -1.6, 0),
                    SymbolPrimitive.Line(3, 0, 1.6, 0),
                    SymbolPrimitive.Polyline(
                        0, 1.6, 1.6, 0, 0, -1.6, -1.6, 0, 0, 1.6),
                    // the four junctions, drawn in their arms:
                    // AC1/AC2 lifting P (top pair), N lifting AC1/AC2
                    // (bottom pair, mirrored)
                    SymbolPrimitive.Polyline(
                        -1.1, 0.4, -0.5, 0.4, -0.8, 1.0, -1.1, 0.4),
                    SymbolPrimitive.Line(-1.0, 1.1, -0.6, 1.1),
                    SymbolPrimitive.Polyline(
                        0.5, 0.4, 1.1, 0.4, 0.8, 1.0, 0.5, 0.4),
                    SymbolPrimitive.Line(0.6, 1.1, 1.0, 1.1),
                    SymbolPrimitive.Polyline(
                        -1.1, -0.4, -0.5, -0.4, -0.8, -1.0, -1.1, -0.4),
                    SymbolPrimitive.Line(-1.0, -1.1, -0.6, -1.1),
                    SymbolPrimitive.Polyline(
                        0.5, -0.4, 1.1, -0.4, 0.8, -1.0, 0.5, -0.4),
                    SymbolPrimitive.Line(0.6, -1.1, 1.0, -1.1)
                }
            });

            // ---------------------------------------------------------- meters
            // Round-15: display instruments. Both are IDEAL by
            // contract (the owner's call — they are readouts, not
            // loads): the voltmeter stamps NOTHING (an open across
            // the nodes), the ammeter is a 1 mΩ series shunt that
            // stays in-circuit without a meaningful drop. The live
            // reading rides on SchematicComponent.MeterReading and
            // the canvas paints it as a smart, auto-scaled pill.
            parts.Add(new LibraryPart
            {
                Id = "voltmeter",
                Name = "Voltmeter",
                Category = "Meters",
                Designator = "VM",
                Description = "Ideal voltmeter — connect in PARALLEL "
                    + "across the two nodes. Zero input conductance: "
                    + "it reads the exact potential and loads nothing.",
                DefaultValue = "",
                SpiceTemplate = null,
                EmitsNothing = true,
                Pins = new PartPin[]
                {
                    new PartPin("1", "+", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "\u2212", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.7, 0),
                    SymbolPrimitive.Circle(0, 0, 1.7),
                    SymbolPrimitive.Line(1.7, 0, 3, 0)
                }
            });

            // ------------------------------------------------- scope probes
            // Round-28 (the owner's probe brief): CH1..CH3 are real
            // oscilloscope PROBES — each with its OWN ground clip, so
            // two probes give a differential measurement across a part
            // (never vs. the main clip). The probe LOADS like a real
            // x1 probe: 1 MΩ in parallel with ~10 pF (the engine stamps
            // both — see PowerLabSimulationEngine's ch branch), and the
            // tip/clip voltage is what feeds the ScopeTapHub where the
            // ethernet data enters (scope + spectrum + every analyzer).
            for (int chi = 1; chi <= 3; chi++)
            {
                string cid = "ch" + chi;
                parts.Add(new LibraryPart
                {
                    Id = cid,
                    Name = "CH" + chi + " Probe",
                    Category = "Meters",
                    Designator = "CH" + chi,
                    Description = "Oscilloscope probe CH" + chi
                        + " — loading by its Value: 1meg = x1 (1 MΩ // 10 pF), "
                        + "10meg = x10 (10 MΩ // 10 pF); own ground clip"
                        + " (differential: clip it to the part's OTHER"
                        + " side). Tip = pin 1, clip = pin 2. Feeds"
                        + " Scope channel " + chi + " live.",
                    DefaultValue = "1meg",
                    // A probe is a real two-terminal load in the deck.
                    // Keep the designator in the element reference and
                    // substitute the live nodes/value like every other R.
                    SpiceTemplate = "R{ref} {n1} {n2} {value}",
                    EmitsNothing = false,
                    Pins = new PartPin[]
                    {
                        new PartPin("1", "T", -3, 0, PinElectricalType.Passive),
                        new PartPin("2", "C", 3, 0, PinElectricalType.Passive)
                    },
                    Symbol = new SymbolPrimitive[]
                    {
                        // a probe body: tip lead, barrel, and a small
                        // screen with a waveform zigzag
                        SymbolPrimitive.Line(-3, 0, -2.2, 0),
                        SymbolPrimitive.Circle(-1.4, 0, 0.8),
                        SymbolPrimitive.Line(-0.6, 0, 0, 0),
                        SymbolPrimitive.Line(0, -1.6, 0, 1.6),
                        SymbolPrimitive.Line(0, -1.6, 2.4, -1.6),
                        SymbolPrimitive.Line(2.4, -1.6, 2.4, 1.6),
                        SymbolPrimitive.Line(2.4, 1.6, 0, 1.6),
                        SymbolPrimitive.Line(0, 0.6, 0.5, -0.6),
                        SymbolPrimitive.Line(0.5, -0.6, 1.1, 0.6),
                        SymbolPrimitive.Line(1.1, 0.6, 1.7, -0.6),
                        SymbolPrimitive.Line(1.7, -0.6, 2.4, 0),
                        SymbolPrimitive.Line(2.4, 0, 3, 0)
                    }
                });
            }

            parts.Add(new LibraryPart
            {
                Id = "ammeter",
                Name = "Ammeter",
                Category = "Meters",
                Designator = "AM",
                Description = "Ideal ammeter — connect in SERIES "
                    + "through the branch. Its 1 mΩ shunt keeps the "
                    + "meter in-circuit while dropping no meaningful "
                    + "voltage.",
                DefaultValue = "0.001",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "+", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "\u2212", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.7, 0),
                    SymbolPrimitive.Circle(0, 0, 1.7),
                    SymbolPrimitive.Line(1.7, 0, 3, 0)
                }
            });

            // --------------------------------------------------
            // Run-14 — protection & thermistor resistor families
            // (varistor / PTC / NTC). Every part ships its
            // datasheet numbers; the laws live in the engine
            // (MovCurrentG, ResEffectiveOhm) and the defaults in
            // SchematicSheet.ApplyProtectionDefaults. THT body
            // note: no disc-varistor mesh exists in the census —
            // MOVs render on the procedural fallback; PTC/NTC
            // reuse the baked DO-201/DO-35 envelopes.
            // --------------------------------------------------
            parts.Add(new LibraryPart
            {
                Id = "mov-14d471k",
                Name = "MOV 14D471K",
                Category = "Passives",
                Designator = "RV",
                Description = "Bourns MOV-14D471K 14 mm disc "
                    + "varistor. 300 VAC / 385 VDC continuous; "
                    + "470 V @ 1 mA DC (423–517); 775 V clamp @ "
                    + "50 A (8/20 µs); 4500 A peak; 125 J "
                    + "(10/1000 µs); Pw 0.6 W; C 430 pF @ 1 kHz; "
                    + "IR ≤ 50 µA @ 83 % V1mA; VTC +0.05 %/°C; "
                    + "Tr 10–25 ns; −40…+85 °C. ZnO power law "
                    + "from the two datasheet anchors.",
                DefaultValue = "470k",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "mov-07d201k",
                Name = "MOV 07D201K",
                Category = "Passives",
                Designator = "RV",
                Description = "Bourns MOV-07D201K 7 mm disc "
                    + "varistor. 130 VAC / 170 VDC continuous; "
                    + "200 V @ 1 mA DC (185–225); 340 V clamp @ "
                    + "10 A (8/20 µs); 1200 A peak; 13 J; Pw "
                    + "0.25 W; C 300 pF @ 1 kHz; IR ≤ 50 µA @ "
                    + "83 % V1mA; −40…+105 °C.",
                DefaultValue = "200k",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "ptc-mf-r050",
                Name = "PTC MF-R050",
                Category = "Passives",
                Designator = "RP",
                Description = "Bourns MF-R050 polymer resettable "
                    + "fuse (radial). Ihold 0.50 A / Itrip 1.00 A "
                    + "@ 23 °C still air; R25 0.41 / 0.77 / 1.17 Ω "
                    + "(min/nom/max); post-trip R1 2.5 Ω max; "
                    + "time-to-trip 2.5 s @ 4.0 A typ; Vmax 60 V; "
                    + "Imax 40 A; tripped power 0.75 W typ; "
                    + "−40…+85 °C. Trip temperature 60 °C, knee "
                    + "0.184/°C calibrated to Ihold/Itrip.",
                DefaultValue = "0.79",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "ptc-mf-r110",
                Name = "PTC MF-R110",
                Category = "Passives",
                Designator = "RP",
                Description = "Bourns MF-R110 polymer resettable "
                    + "fuse (radial). Ihold 1.10 A / Itrip 2.20 A "
                    + "@ 23 °C; R25 0.10 / 0.18 / 0.27 Ω; time-to-"
                    + "trip 5.5 s @ 6.6 A typ; Vmax 30 V; Imax "
                    + "40 A; tripped power 0.70 W typ; −40…+85 °C. "
                    + "Same polymer knee as the MF-R050.",
                DefaultValue = "0.185",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "ntc-ntcle100e3103",
                Name = "NTC NTCLE100E3103",
                Category = "Passives",
                Designator = "RT",
                Description = "Vishay NTCLE100E3103 NTC "
                    + "thermistor (radial bead). R25 10 kΩ ±5 %; "
                    + "B25/85 3977 K ±0.75 % (R/T table: 32.554 k "
                    + "@ 0 °C, 10 k @ 25 °C, 3.605 k @ 50 °C, "
                    + "1070 Ω @ 85 °C, 677 Ω @ 100 °C); Ptot "
                    + "0.5 W; α −4.38 %/K @ 25 °C; −40…+125 °C. "
                    + "Beta law R = R25·exp(B·(1/T − 1/298.15)).",
                DefaultValue = "10k",
                SpiceTemplate = "R{ref} {n1} {n2} {value}",
                Pins = new PartPin[]
                {
                    new PartPin("1", "1", -3, 0, PinElectricalType.Passive),
                    new PartPin("2", "2", 3, 0, PinElectricalType.Passive)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Line(-3, 0, -1.5, 0),
                    SymbolPrimitive.Rectangle(-1.5, -1, 1.5, 1),
                    SymbolPrimitive.Line(1.5, 0, 3, 0)
                }
            });

            // --------------------------------------------------
            // Round-15 — source-family parts: the noise generator
            // and the pulse-train generator. Both are ordinary
            // voltage sources underneath (SpiceTemplate V, the
            // shared ParseWaveValue/EvalWaveform path); the part
            // just ships its own default waveform grammar. Kinds
            // and args in docs/power-lab-sources.md.
            // --------------------------------------------------
            parts.Add(new LibraryPart
            {
                Id = "noise",
                Name = "Noise source",
                Category = "Sources",
                Designator = "NS",
                Description = "Band-limited noise generator. "
                    + "WHITE(rms fc): one-pole band-limited white "
                    + "— terminal RMS holds at any step size "
                    + "(σ scaled by the filter's stationary "
                    + "variance); fc is the corner (small-signal "
                    + "≈100 Hz–10 kHz, HF ≈ 1 MHz+). "
                    + "SPIKES(amp rate decay): Poisson arrivals "
                    + "with exponential tails and slewed onset "
                    + "(EMI/ESD-class bursts). Value = RMS (V).",
                DefaultValue = "WHITE(0.01 1k)",
                SpiceTemplate = "V{ref} {n1} {n2} DC {value}",
                Pins = new PartPin[]
                {
                    new PartPin("pos", "+", 0, -3, PinElectricalType.Power),
                    new PartPin("neg", "-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Circle(0, 0, 1.7),
                    SymbolPrimitive.Line(0, -3, 0, -1.7),
                    SymbolPrimitive.Line(0, 1.7, 0, 3),
                    SymbolPrimitive.Line(-0.7, -0.5, -0.35, 0.5),
                    SymbolPrimitive.Line(-0.35, 0.5, 0, -0.5),
                    SymbolPrimitive.Line(0, -0.5, 0.35, 0.5),
                    SymbolPrimitive.Line(0.35, 0.5, 0.7, -0.5)
                }
            });
            parts.Add(new LibraryPart
            {
                Id = "pulse",
                Name = "Pulse-train source",
                Category = "Sources",
                Designator = "PG",
                Description = "Pulse-train generator — the real "
                    + "world's firing schemes. SQUARE(o a f duty): "
                    + "periodic train, finite edges from the "
                    + "generator rise time. BURST(o a f duty n "
                    + "gap): n pulses then gap seconds of "
                    + "baseline (ultrasonic/radar-style burst "
                    + "mode). POISSON(o a rate width): random "
                    + "firing — exponential inter-arrival at the "
                    + "rate, rectangular pulses of the width. "
                    + "Value = amplitude (V).",
                DefaultValue = "SQUARE(0 5 1k 50)",
                SpiceTemplate = "V{ref} {n1} {n2} DC {value}",
                Pins = new PartPin[]
                {
                    new PartPin("pos", "+", 0, -3, PinElectricalType.Power),
                    new PartPin("neg", "-", 0, 3, PinElectricalType.Power)
                },
                Symbol = new SymbolPrimitive[]
                {
                    SymbolPrimitive.Circle(0, 0, 1.7),
                    SymbolPrimitive.Line(0, -3, 0, -1.7),
                    SymbolPrimitive.Line(0, 1.7, 0, 3),
                    SymbolPrimitive.Line(-0.8, -0.5, -0.2, -0.5),
                    SymbolPrimitive.Line(-0.2, -0.5, -0.2, 0.5),
                    SymbolPrimitive.Line(-0.2, 0.5, 0.4, 0.5),
                    SymbolPrimitive.Line(0.4, 0.5, 0.4, -0.5),
                    SymbolPrimitive.Line(0.4, -0.5, 0.8, -0.5)
                }
            });

            return parts.ToArray();
        }
    }
}
