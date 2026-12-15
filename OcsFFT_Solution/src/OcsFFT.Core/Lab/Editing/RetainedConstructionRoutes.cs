using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    internal sealed class RetainedConstructionRoute
    {
        internal RetainedParameterField Field;
        internal Action<PhysicalAssemblyJson.ComponentRecord, double, Provenance> Change;
    }

    internal static class RetainedConstructionRoutes
    {
        internal static IReadOnlyList<RetainedConstructionRoute> For(AssemblyComponent construction)
        {
            var result = new List<RetainedConstructionRoute>();
            foreach (var route in RetainedParameterRoutes.For(construction.Analog))
            {
                result.Add(new RetainedConstructionRoute
                {
                    Field = route.Field,
                    Change = (record, value, source) =>
                    {
                        var analog = JsonSerializer.Deserialize<AssemblyAnalogJson.Record>(record.AnalogJson);
                        route.Change(analog, value, source);
                        record.AnalogJson = AssemblyAnalogJson.Write(AssemblyAnalogJson.Read(JsonSerializer.Serialize(analog)));
                    }
                });
            }
            if (construction.Primitive.HasValue)
                Primitive(result, construction);
            if (construction.Instrumented != null)
                Instrumented(result, construction.Instrumented);
            return result.AsReadOnly();
        }

        private static void Primitive(List<RetainedConstructionRoute> routes, AssemblyComponent construction)
        {
            double lower;
            double upper;
            switch (construction.Primitive.Value)
            {
                case AssemblyPrimitive.Resistor:
                    lower = 1e-6;
                    upper = 1e12;
                    break;
                case AssemblyPrimitive.Capacitor:
                    lower = 1e-15;
                    upper = 1;
                    break;
                case AssemblyPrimitive.Inductor:
                    lower = 1e-12;
                    upper = 100;
                    break;
                case AssemblyPrimitive.VoltageDriver:
                    // Bench-source setup owns source waveforms and support.
                    // A passive parameter grid must not become a source editor.
                    return;
                default:
                    throw new ArgumentException("Unknown retained primitive law.");
            }
            if (construction.Value.Validity != null)
            {
                lower = Math.Max(lower, construction.Value.Validity.Min ?? lower);
                upper = Math.Min(upper, construction.Value.Validity.Max ?? upper);
            }
            routes.Add(new RetainedConstructionRoute
            {
                Field = new RetainedParameterField("Passive", construction.Value, lower, upper,
                    "Exact existing primitive law value; independent package dimensions and winding losses are retained."),
                Change = (record, value, source) =>
                {
                    record.Value.Value = value;
                    record.Value.Source = Evidence(source);
                }
            });
            if (construction.Primitive == AssemblyPrimitive.Capacitor || construction.Primitive == AssemblyPrimitive.Inductor)
            {
                var parameter = ParameterSpec.Exact("seriesOhms", "ohm", construction.SeriesOhms,
                    construction.BodyEvidence);
                routes.Add(new RetainedConstructionRoute
                {
                    Field = new RetainedParameterField("Passive", parameter, 1e-6, 1e9,
                        "Existing explicit series loss; this legacy field has no independent coefficient provenance slot. "
                        + "Changing it is attributed to the construction body evidence as well."),
                    Change = (record, value, source) =>
                    {
                        record.SeriesOhms = value;
                        record.PrimitiveBodySource = Evidence(source);
                    }
                });
            }
        }

        private static void Instrumented(List<RetainedConstructionRoute> result, InstrumentedExperiment original)
        {
            foreach (var rule in original.Model.Rules)
            {
                string key = rule.Key;
                var parameter = original.Model.Export().Single(input => input.Name == key);
                double lower = Math.Max(rule.Minimum, parameter.Validity?.Min ?? rule.Minimum);
                double upper = Math.Min(rule.Maximum, parameter.Validity?.Max ?? rule.Maximum);
                result.Add(new RetainedConstructionRoute
                {
                    Field = new RetainedParameterField("Device", parameter, lower, upper, rule.Meaning),
                    Change = (record, value, source) =>
                    {
                        var prior = InstrumentedJson.Read(record.InstrumentedJson);
                        var inputs = prior.Model.Export().Select(input => input.Name == key
                            ? Replacement(input, value, source) : input).ToArray();
                        var next = new InstrumentedExperiment(prior.Id, prior.Family, inputs,
                            prior.Fixture.Export(), prior.Package, prior.Connector?.Paths);
                        record.InstrumentedJson = InstrumentedJson.Write(next);
                    }
                });
            }
        }

        private static ParameterSpec Replacement(ParameterSpec original, double value, Provenance source)
        {
            var replacement = ParameterSpec.Exact(original.Name, original.Unit, value, source);
            if (original.Validity != null)
                replacement.ValidWithin(original.Validity.Min, original.Validity.Max);
            return replacement;
        }

        private static InstrumentedJson.SourceDto Evidence(Provenance source)
        {
            return new InstrumentedJson.SourceDto
            {
                Kind = source.Source.ToString(),
                Reference = source.Reference,
                Page = source.PageOrFigure,
                Revision = source.Revision,
                UncertaintyPercent = source.UncertaintyPct
            };
        }
    }
}
