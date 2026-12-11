// =====================================================================
// ENF OcsFFT — Core / Lab / Domain/PartLibrary.cs
// ---------------------------------------------------------------------
// The parts a person can place, with the pins and the default values that
// make each one the part it claims to be.
//
// WHY A LIBRARY AND NOT A MENU IN THE WINDOW
// ---------------------------------------------------------------------
// A palette is a claim about reality: "this is a 1/4 W metal-film resistor,
// 6.3 mm long, two terminals". If that claim lives in the window, the solver
// knows a two-terminal element and the window knows a shape, and the two can
// disagree. This file is the single place a part is described: definition id,
// pin names with their electrical type, the parameter that matters and the
// default value with its provenance. The scene reads it for geometry, the
// editor reads it for pins, the solver reads it for numbers.
//
// WHAT IS DELIBERATELY ABSENT
// ---------------------------------------------------------------------
// No tolerance is invented. Every default carries `SourceKind.Estimated`
// with a stated uncertainty, because that is the only honest provenance for
// "the part you get in a bag" and the rules refuse an estimate that does not
// state its uncertainty (Provenance.cs, D5). A part placed from this library
// therefore reports a tier of Estimated until the user supplies a real
// number, which is exactly what the model knows.
//
// Handbook: §15, §20.4. Audit: R297 §4 item 1.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>One placeable part.</summary>
    public sealed class PartTemplate
    {
        public ComponentDefinitionId Definition { get; private set; }
        /// <summary>What the palette calls it.</summary>
        public string Label { get; private set; }
        /// <summary>R, C, L, V or I; the letter the user edits.</summary>
        public string Symbol { get; private set; }
        /// <summary>Unit of the editable value: ohm, F, H, V, A.</summary>
        public string Unit { get; private set; }
        /// <summary>The default value, with its provenance.</summary>
        public ParameterSpec Default { get; private set; }
        /// <summary>True when Default is a source value rather than a primary.</summary>
        public bool IsSource { get; private set; }
        /// <summary>The element kind the solver stamps.</summary>
        public Solver.ElementKind Kind { get; private set; }
        /// <summary>Reference prefix: "R" gives R1, R2, …</summary>
        public string ReferencePrefix { get; private set; }
        /// <summary>Pins in display order.</summary>
        public IList<PinDefinition> Pins { get; private set; }

        public PartTemplate(ComponentDefinitionId definition, string label, string symbol,
                            string unit, ParameterSpec defaultValue, bool isSource,
                            Solver.ElementKind kind, string referencePrefix,
                            IList<PinDefinition> pins)
        {
            Definition = definition;
            Label = label;
            Symbol = symbol;
            Unit = unit;
            Default = defaultValue;
            IsSource = isSource;
            Kind = kind;
            ReferencePrefix = referencePrefix;
            Pins = pins;
        }

        /// <summary>
        /// The value this template gives a placed part. A fresh ParameterSpec
        /// each time, because the user will edit it and a shared instance
        /// would edit every copy at once.
        /// </summary>
        public PartValue NewValue()
        {
            ParameterSpec fresh = new ParameterSpec(Default.Name, Default.Unit,
                Default.Min, Default.Typ, Default.Max, Default.Provenance);
            if (Default.Validity != null) fresh.Validity = Default.Validity;
            return IsSource
                ? new PartValue(null, fresh)
                : new PartValue(fresh);
        }

        public override string ToString() { return Label; }
    }

    /// <summary>
    /// The parts the laboratory can place. Ordered for the palette: source,
    /// then the three passives, then the two semiconductors.
    ///
    /// The values are REAL part values, not round numbers chosen to make a
    /// test pretty: 1 kΩ is the E12 5 % metal film, 100 nF is the X7R
    /// ceramic in a 0603, 1 mH is a 1/4 W axial inductor. Each carries an
    /// uncertainty because each is a part-from-a-bag.
    /// </summary>
    public static class PartLibrary
    {
        private static readonly Provenance Estimated =
            new Provenance(SourceKind.Estimated, "typical part from the shelf",
                null, 5.0);          // 5 % — a resistor's own tolerance

        private static readonly Provenance Estimated10 =
            new Provenance(SourceKind.Estimated, "typical part from the shelf",
                null, 10.0);         // 10 % — a ceramic capacitor's tolerance

        private static readonly Provenance Estimated20 =
            new Provenance(SourceKind.Estimated, "typical part from the shelf",
                null, 20.0);         // 20 % — an inductor's tolerance

        private static readonly Provenance Supply =
            new Provenance(SourceKind.Estimated, "bench supply, set by hand",
                null, 1.0);          // 1 % — a supply's own accuracy

        /// <summary>The palette order, top to bottom.</summary>
        public static readonly PartTemplate[] All =
        {
            new PartTemplate(new ComponentDefinitionId("source.dc.ideal"),
                "DC source", "V", "V",
                ParameterSpec.Symmetric("V", "V", 10.0, 1.0, Supply),
                true, Solver.ElementKind.VoltageSource, "V", TwoPins("pos", "neg")),

            new PartTemplate(new ComponentDefinitionId("resistor.metal-film"),
                "Resistor", "R", "ohm",
                ParameterSpec.Symmetric("R", "ohm", 1e3, 5.0, Estimated),
                false, Solver.ElementKind.Resistor, "R", TwoPins("1", "2")),

            new PartTemplate(new ComponentDefinitionId("capacitor.ceramic.x7r"),
                "Capacitor", "C", "F",
                ParameterSpec.Symmetric("C", "F", 100e-9, 10.0, Estimated10),
                false, Solver.ElementKind.Capacitor, "C", TwoPins("1", "2")),

            new PartTemplate(new ComponentDefinitionId("inductor.wirewound"),
                "Inductor", "L", "H",
                ParameterSpec.Symmetric("L", "H", 1e-3, 20.0, Estimated20),
                false, Solver.ElementKind.Inductor, "L", TwoPins("1", "2")),
        };

        // NOTE: the diode is deliberately NOT in this palette yet. The solver
        // models it through DiodeElement, which the element list cannot carry,
        // and CircuitBuilder emits elements only. Offering it as a Resistor
        // template would stamp its saturation current as a resistance -- 1e-12
        // ohm, a short -- and the answer would be plausible and wrong. Add it
        // here only together with a builder that emits a DiodeElement.

        private static IList<PinDefinition> TwoPins(string first, string second)
        {
            return new[]
            {
                new PinDefinition(first, PinElectricalType.Passive, 1),
                new PinDefinition(second, PinElectricalType.Passive, 2)
            };
        }

        /// <summary>The template for a definition id, or null. Used by the
        /// editor and by a loader that has a definition but no value.</summary>
        public static PartTemplate Find(ComponentDefinitionId definition)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Definition.Equals(definition)) return All[i];
            }
            return null;
        }

        /// <summary>
        /// A default value for a definition the library does not know. NOT a
        /// guess at its shape: it returns null, and the caller must decide
        /// what to do. Inventing a 1 kΩ for an unknown part is how a file
        /// from a newer build becomes a silent wrong answer.
        /// </summary>
        public static PartValue DefaultValueOrNull(ComponentDefinitionId definition)
        {
            PartTemplate template = Find(definition);
            return template == null ? null : template.NewValue();
        }
    }
}
