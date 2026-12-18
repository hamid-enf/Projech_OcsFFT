// =====================================================================
// ENF OcsFFT — Core / Lab / Analysis / CircuitBuilder.cs
// ---------------------------------------------------------------------
// Graph + values -> the element list the solver stamps.
//
// THIS FILE REPLACES THE WORST-HIDDEN LIE IN THE WINDOW. The window used to
// build its elements with the numbers written out in the source:
//
//     ParameterSpec.Exact("R", "ohm", 1e3, prov)      // always 1 k
//     ParameterSpec.Exact("C", "F", 100e-9, prov)     // always 100 nF
//
// so a board saved with a 4.7 kΩ resistor reopened, simulated, produced a
// correct answer, and answered for a circuit the user had never built. No
// test could catch it, because every number was consistent — with the wrong
// circuit.
//
// The builder is the ONE place a value becomes an element. It composes the
// document's values with the part library's defaults, and it REPORTS which
// parts had to fall back rather than doing so silently.
//
// Handbook: §15, §20.4. Audit: R297 §4 items 1 and 8.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>What the builder did, including what it had to invent.</summary>
    public sealed class BuildReport
    {
        /// <summary>Parts whose value came from the part library because the
        /// document had none. Named, not counted: "3 parts" does not tell a
        /// user which three.</summary>
        public readonly List<ComponentInstanceId> Defaulted = new List<ComponentInstanceId>();
        /// <summary>Parts that could not become an element at all, with why.</summary>
        public readonly List<string> Skipped = new List<string>();
        /// <summary>Diodes, which the element list cannot carry.</summary>
        public readonly List<DiodeElement> Diodes = new List<DiodeElement>();

        public bool UsedDefaults { get { return Defaulted.Count > 0; } }

        public string Summary()
        {
            if (Defaulted.Count == 0 && Skipped.Count == 0)
                return "every part kept the value the document gave it";
            var sb = new System.Text.StringBuilder();
            if (Defaulted.Count > 0)
            {
                sb.Append(Defaulted.Count)
                  .Append(" part(s) had no saved value and fell back to the library default: ");
                for (int i = 0; i < Defaulted.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(Defaulted[i]);
                }
            }
            for (int i = 0; i < Skipped.Count; i++)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(Skipped[i]);
            }
            return sb.ToString();
        }
    }

    public static class CircuitBuilder
    {
        /// <summary>
        /// Builds the elements a graph and its values describe.
        ///
        /// A part with no saved value falls back to the library's default and
        /// is NAMED in the report. A part whose definition the library does
        /// not know is skipped and named with the reason: a part the solver
        /// cannot model must not quietly become a 1 kΩ resistor.
        /// </summary>
        public static List<LabElement> Build(CircuitGraph graph, ValueMap values,
                                             out BuildReport report,
                                             double temperatureKelvin = 300.0)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (double.IsNaN(temperatureKelvin) || double.IsInfinity(temperatureKelvin)
                || !(temperatureKelvin > 0.0))
                throw new ArgumentOutOfRangeException(nameof(temperatureKelvin),
                    "the circuit temperature must be finite and above absolute zero");
            report = new BuildReport();
            var elements = new List<LabElement>();
            if (values == null) values = new ValueMap();

            for (int i = 0; i < graph.Components.Count; i++)
            {
                ComponentInstance part = graph.Components[i];
                if(ProjectPhysicalPart.IsDefinition(part.Definition))
                {
                    // Retained physical parts are solved by the shared
                    // main-graph nodal/state solver on Main Play; the legacy
                    // two-terminal builder must neither invent an equivalent
                    // for them (a part the solver cannot model must not
                    // quietly become a 1 kΩ resistor) nor abort the whole
                    // compile — every other part, the copper and the probe
                    // network still compile for the static bench view. The
                    // old throw surfaced as a red "Network model
                    // compilation refused" on every rebuild after seating a
                    // transistor/IGBT/MOSFET.
                    report.Skipped.Add(part.Id
                        +" is a retained physical part: solved by the shared main-graph nodal/state solver on Main Play, not by the legacy two-terminal builder");
                    continue;
                }

                // A one-pin voltage-datum marker has no constitutive element;
                // its seated physical contact joins its explicit reference net.
                if(part.Definition.Value=="reference.voltage"&&part.Pins.Count==1
                    &&!graph.NetOf(PinId.Of(part.Id,"ref")).IsEmpty) continue;

                if(PotentiometerModel.Supports(part.Definition.Value))
                {
                    PotentiometerNetwork.Add(graph,values,part,elements,report); continue;
                }
                if(MagneticAssemblyModel.IsDefinition(part.Definition.Value))
                {
                    MagneticCircuitCompiler.Add(graph,values,part,elements,report); continue;
                }
                if(RgbLedModel.IsDefinition(part.Definition.Value))
                {
                    RgbCircuitCompiler.Add(graph,values,part,report,temperatureKelvin);
                    continue;
                }
                // Two terminals are all the solver models. A part with fewer
                // is a part the model does not describe.
                if (part.Pins.Count < 2)
                {
                    report.Skipped.Add(part.Id + " has " + part.Pins.Count
                        + " pin(s); the solver models two-terminal parts");
                    continue;
                }

                NetId a = graph.NetOf(PinId.Of(part.Id, part.Pins[0].Name));
                NetId b = graph.NetOf(PinId.Of(part.Id, part.Pins[1].Name));
                if (a.IsEmpty || b.IsEmpty)
                {
                    report.Skipped.Add(part.Id + " is not connected on both terminals"
                        + " (" + part.Pins[0].Name + ", " + part.Pins[1].Name + ")");
                    continue;
                }

                PartTemplate known = PartLibrary.Find(part.Definition);
                PartValue value;
                bool fromDocument = values.TryGet(part.Id, out value);
                if (!fromDocument)
                {
                    PartTemplate template = PartLibrary.Find(part.Definition);
                    if (template == null)
                    {
                        report.Skipped.Add(part.Id + " has definition '"
                            + part.Definition + "', which the part library does not know;"
                            + " no value was invented for it");
                        continue;
                    }
                    value = template.NewValue();
                    report.Defaulted.Add(part.Id);
                }

                value.Junction?.Illumination?.ValidatePackage(part.Definition.Value,known?.Footprint);
                if(value.Passive?.DoubleLayer!=null)
                {
                    value.Passive.DoubleLayer.ValidateDefinition(part.Definition.Value);
                    value.Passive.DoubleLayer.ValidatePackage(known?.Footprint);
                    value.Passive.DoubleLayer.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Oxide!=null)
                {
                    value.Passive.Oxide.ValidateDefinition(part.Definition.Value);
                    value.Passive.Oxide.ValidatePackage(known?.Footprint);
                    value.Passive.Oxide.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Layered!=null)
                {
                    value.Passive.Layered.ValidateDefinition(part.Definition.Value);
                    value.Passive.Layered.ValidatePackage(known?.Footprint);
                    value.Passive.Layered.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.FilmRoll!=null)
                {
                    value.Passive.FilmRoll.ValidateDefinition(part.Definition.Value);
                    value.Passive.FilmRoll.ValidatePackage(known?.Footprint);
                    value.Passive.FilmRoll.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Construction!=null)
                {
                    value.Passive.Construction.ValidateDefinition(part.Definition.Value);
                    value.Passive.Construction.ValidatePackage(known?.Footprint);
                    value.Passive.Construction.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Winding!=null)
                {
                    value.Passive.Winding.ValidateDefinition(part.Definition.Value);
                    value.Passive.Winding.ValidatePackage(known?.Footprint);
                    value.Passive.Winding.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Tuning!=null)
                {
                    if(known==null) throw new ArgumentException("Mechanical tuning needs a registered physical definition.");
                    value.Passive.Tuning.ValidateDefinition(known.Definition.Value);
                    value.Passive.Tuning.ValidatePackage(known.Footprint);
                    value.Passive.Tuning.ValidatePrimary(value.Primary);
                }
                if (known != null && known.IsDiode)
                {
                    if (value.Primary == null || value.Source == null)
                    {
                        report.Skipped.Add(part.Id + " is a diode but its Is or n parameter is missing");
                        continue;
                    }

                    try
                    {
                        var model = new DiodeModel(value.Primary, value.Source,
                            value.SeriesResistance, temperatureKelvin,extension:value.Junction);
                        LabElement diffusion=null;
                        if(value.Junction?.Diffusion!=null)
                        {
                            var law=NonlinearStorageModel.ForDiffusion(new DiffusionChargeLaw(value.Junction.Diffusion,model));
                            diffusion=new LabElement(JunctionStorageNetwork.Primitive(part.Id),ElementKind.Capacitor,a,b,value.Junction.Diffusion.BaseCapacitance,requiredStorageLaw:law);
                        }
                        PinCarrierBinding pin=null;
                        if(value.Junction?.Pin!=null)
                        {
                            NetId reference=default(NetId);
                            foreach(var net in graph.Nets) if(net.IsGround) { reference=net.Id; break; }
                            if(reference.IsEmpty) throw new ArgumentException("PIN carrier state needs a declared numerical reference net.");
                            pin=new PinCarrierBinding(part.Id,a,b,reference,new PinCarrierLaw(value.Junction.Pin,model));
                            if(graph.Net(pin.StateNet)!=null) throw new ArgumentException("PIN private carrier net collides with document connectivity.");
                            elements.Add(pin.StateElement());
                        }
                        report.Diodes.Add(new DiodeElement(part.Id, a, b, model,pin));
                        if(diffusion!=null) elements.Add(diffusion);
                        if(value.Junction?.Depletion!=null)
                            elements.Add(new LabElement(JunctionStorageNetwork.Primitive(part.Id),ElementKind.Capacitor,a,b,value.Junction.Depletion.ZeroBiasCapacitance,requiredStorageLaw:NonlinearStorageModel.ForDepletion(value.Junction.Depletion)));
                    }
                    catch (ArgumentException ex)
                    {
                        report.Skipped.Add(part.Id + " has an invalid diode model: " + ex.Message);
                    }
                    continue;
                }

                ElementKind kind;
                if (known != null)
                {
                    kind = known.Kind;
                }
                else
                {
                    ElementKind? guessed = KindOf(part.Definition);
                    if (!guessed.HasValue)
                    {
                        report.Skipped.Add(part.Id + " has definition '"
                            + part.Definition + "', whose kind the laboratory cannot"
                            + " determine; it was not turned into a resistor");
                        continue;
                    }
                    kind = guessed.Value;
                }

                if (value.Source != null)
                {
                    elements.Add(new LabElement(part.Id, kind, a, b, null,
                        value.Source, value.SeriesResistance));
                }
                else if (value.Primary != null)
                {
                    elements.Add(new LabElement(part.Id, kind, a, b,
                        value.Primary, null, value.SeriesResistance));
                }
                else
                {
                    report.Skipped.Add(part.Id + " has a value with neither a primary"
                        + " nor a source parameter");
                }
            }

            return elements;
        }

        /// <summary>
        /// The element kind for a definition the library does not list, from
        /// its prefix. Returns null for a prefix the laboratory has never
        /// heard of.
        ///
        /// It used to fall back to Resistor, and that is the defect this whole
        /// audit keeps finding in different clothes: an unknown part became a
        /// 1 kΩ resistor and solved. Returning null makes the caller report it
        /// as skipped, which is the truth -- the laboratory cannot model it.
        /// The caller checks the library FIRST, so a definition with an
        /// unknown name whose VALUE the document supplies is still refused
        /// here rather than reinterpreted.
        /// </summary>
        private static ElementKind? KindOf(ComponentDefinitionId definition)
        {
            string text = definition.Value ?? "";
            if (text.StartsWith("capacitor", StringComparison.Ordinal)) return ElementKind.Capacitor;
            if (text.StartsWith("inductor", StringComparison.Ordinal)) return ElementKind.Inductor;
            if (text.StartsWith("current", StringComparison.Ordinal)) return ElementKind.CurrentSource;
            if (text.StartsWith("source", StringComparison.Ordinal)) return ElementKind.VoltageSource;
            if (text.StartsWith("resistor", StringComparison.Ordinal)) return ElementKind.Resistor;
            return null;
        }
    }
}
