using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedParameterRestrictionTests
    {
        public static void Run()
        {
            RestrictedPassive();
            RestrictedTransistor();
            RestrictedInstrumented();
            RestrictionMetadata();
            PrimitiveLoss();
            MotorModel();
            MotorLoad();
            InstrumentedEvidence();
        }

        private static IEnumerable<AssemblyComponent> Constructions()
        {
            return new AnalogCatalog().Entries.Where(entry => entry.IsPhysical)
                .Select(entry => entry.PhysicalPart.Construction());
        }

        private static AssemblyComponent Copy(AssemblyComponent original, ParameterSpec value = null,
            AssemblyAnalogConstruction analog = null, InstrumentedExperiment instrumented = null)
        {
            return new AssemblyComponent(original.Id, original.Primitive, value ?? original.Value,
                original.SeriesOhms, original.Length, original.Width, original.Height,
                instrumented ?? original.Instrumented, original.Coupled, original.Drive, original.Environment,
                original.Pose, original.Terminals, original.BodyMaterial, original.LeadMaterial,
                original.BodyEvidence, analog ?? original.Analog);
        }

        private static void RestrictedPassive()
        {
            var original = Constructions().First(construction => construction.Primitive == AssemblyPrimitive.Resistor);
            var parameter = ParameterSpec.Exact(original.Value.Name, original.Value.Unit, original.Value.Typ,
                original.Value.Provenance).ValidWithin(original.Value.Typ * .5, original.Value.Typ * 2);
            var restricted = Copy(original, value: parameter);
            var field = RetainedParameterEditor.Fields(restricted).Single();
            SelfTestHost.Check(field.HasRestrictedValidity, "restricted passive is marked advanced-only");
            SelfTestHost.Check(field.Minimum >= parameter.Validity.Min && field.Maximum <= parameter.Validity.Max,
                "restricted passive metadata does not widen original support");
            var unchanged = RetainedParameterEditor.Apply(restricted,
                new[] { new RetainedParameterChange(field.Path, field.Value) }, "Unchanged restricted law");
            SelfTestHost.Check(unchanged.Value.Validity.Min == parameter.Validity.Min
                && unchanged.Value.Validity.Max == parameter.Validity.Max, "unchanged submission retains exact passive validity interval");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(restricted,
                new[] { new RetainedParameterChange(field.Path, field.Value * 1.1) }, "Restricted edit"),
                "simple editor refuses rather than silently discards passive validity metadata");
            SelfTestHost.Check(restricted.Value.Typ == parameter.Typ, "restricted refusal leaves original exact value");
        }

        private static void RestrictedTransistor()
        {
            var original = Constructions().First(construction => construction.Analog?.Semiconductor != null);
            var analog = original.Analog;
            var experiment = analog.Semiconductor;
            var inputs = experiment.Model.Parameters.Select(parameter =>
            {
                if (parameter.Name != "reverseLeakageS")
                    return parameter;
                return ParameterSpec.Exact(parameter.Name, parameter.Unit, parameter.Typ, parameter.Provenance)
                    .ValidWithin(0, .001);
            }).ToArray();
            var model = new Enf.OcsFFT.Core.Lab.Semiconductors.DeviceDefinition(experiment.Model.Id,
                experiment.Model.Name, experiment.Model.Family, experiment.Model.Polarity, inputs);
            var changedExperiment = new Enf.OcsFFT.Core.Lab.Semiconductors.DeviceExperiment(model, experiment.Package, experiment.Fixture);
            var changedAnalog = new AssemblyAnalogConstruction(analog.Family, analog.Package, semiconductor: changedExperiment);
            var restricted = Copy(original, analog: changedAnalog);
            var field = RetainedParameterEditor.Fields(restricted).Single(item => item.Key == "reverseLeakageS");
            SelfTestHost.Check(field.HasRestrictedValidity, "restricted semiconductor coefficient remains visibly locked");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(restricted,
                new[] { new RetainedParameterChange(field.Path, 1e-7) }, "Restricted transistor edit"),
                "typed With adapter cannot silently drop a retained transistor restriction");
            var noOp = RetainedParameterEditor.Apply(restricted, Array.Empty<RetainedParameterChange>(), "");
            var retained = noOp.Analog.Semiconductor.Model.Parameter("reverseLeakageS");
            SelfTestHost.Check(retained.Validity.Min == 0 && retained.Validity.Max == .001,
                "strict cloning retains semiconductor coefficient interval");
        }

        private static void RestrictedInstrumented()
        {
            var original = Constructions().First(construction => construction.Instrumented != null);
            var experiment = original.Instrumented;
            var selected = experiment.Model.Export().First();
            var rule = experiment.Model.Rules.Single(item => item.Key == selected.Name);
            var inputs = experiment.Model.Export().Select(parameter => parameter.Name == selected.Name
                ? ParameterSpec.Exact(parameter.Name, parameter.Unit, parameter.Typ, parameter.Provenance)
                    .ValidWithin(rule.Minimum, rule.Maximum)
                : parameter).ToArray();
            var changed = new InstrumentedExperiment(experiment.Id, experiment.Family, inputs,
                experiment.Fixture.Export(), experiment.Package, experiment.Connector?.Paths);
            var restricted = Copy(original, instrumented: changed);
            var field = RetainedParameterEditor.Fields(restricted).Single(item => item.Key == selected.Name);
            SelfTestHost.Check(field.HasRestrictedValidity, "instrumented validity metadata is visible as a restriction");
            var draft = new RetainedParameterDraft(restricted);
            SelfTestHost.Check(draft.ValidationError(field.Path) == "", "restricted original is still a usable default");
            double replacement = selected.Typ == rule.Minimum ? rule.Maximum : rule.Minimum;
            draft.SetText(field.Path, replacement.ToString("G17", System.Globalization.CultureInfo.InvariantCulture));
            SelfTestHost.Check(draft.ValidationError(field.Path).Contains("validity", StringComparison.OrdinalIgnoreCase),
                "restricted edit gives an explicit validity-preservation remedy");
            draft.Reset(field.Path);
            SelfTestHost.Check(draft.Changes().Count == 0, "restricted field can be reset without losing default");
        }

        private static void RestrictionMetadata()
        {
            var original = Constructions().First(construction => construction.Primitive == AssemblyPrimitive.Resistor);
            var parameter = ParameterSpec.Exact(original.Value.Name, original.Value.Unit, original.Value.Typ,
                original.Value.Provenance).ValidWithin(original.Value.Typ, original.Value.Typ);
            var restricted = Copy(original, value: parameter);
            var field = RetainedParameterEditor.Fields(restricted).Single();
            SelfTestHost.Check(field.Minimum == field.Value && field.Maximum == field.Value,
                "singleton retained support is never expanded into a convenient editable range");
            var draft = new RetainedParameterDraft(restricted);
            draft.Reference = "A new label alone cannot qualify a model";
            var next = draft.Commit();
            SelfTestHost.Check(next.Value.Provenance.Reference == original.Value.Provenance.Reference,
                "typing attribution without a numerical edit cannot replace retained provenance");
            SelfTestHost.Check(next.Value.Validity.Min == next.Value.Validity.Max,
                "singleton support survives no-op commit");
        }

        private static void PrimitiveLoss()
        {
            foreach (var original in Constructions().Where(construction => construction.Primitive == AssemblyPrimitive.Capacitor
                || construction.Primitive == AssemblyPrimitive.Inductor))
            {
                var field = RetainedParameterEditor.Fields(original).Single(item => item.Key == "seriesOhms");
                double replacement = field.Value * 1.1;
                if (replacement > field.Maximum || replacement == field.Value)
                    continue;
                var changed = RetainedParameterEditor.Apply(original,
                    new[] { new RetainedParameterChange(field.Path, replacement) }, "Entered winding/loss assumption");
                SelfTestHost.Check(changed.SeriesOhms == replacement, "loss editor changes actual explicit retained series resistance");
                SelfTestHost.Check(changed.Value.Typ == original.Value.Typ, "loss edit does not change capacitance or inductance");
                SelfTestHost.Check(changed.BodyEvidence.Source == SourceKind.UserDefined,
                    "legacy loss field honestly attributes its shared construction evidence");
                SelfTestHost.Check(changed.BodyEvidence.Reference == "Entered winding/loss assumption",
                    "loss field does not silently claim a separate manufacturer evidence slot");
                SelfTestHost.Check(changed.Value.Provenance.Reference == original.Value.Provenance.Reference,
                    "loss edit retains independent primary-value attribution");
            }
        }

        private static void MotorModel()
        {
            var original = Constructions().First(construction => construction.Analog?.Motor != null);
            var fields = RetainedParameterEditor.Fields(original);
            var motorFields = fields.Where(field => field.Group == "Motor").ToArray();
            SelfTestHost.Check(motorFields.Length == original.Analog.Motor.Model.Inputs.Export().Count,
                "motor adapter exposes every original law input without inventing a body-derived parameter");
            foreach (var field in motorFields)
            {
                var prior = original.Analog.Motor.Model.Inputs.Export().Single(parameter => parameter.Name == field.Key);
                SelfTestHost.Check(field.Value == prior.Typ && field.Unit == prior.Unit,
                    "motor field retains exact dimensional coefficient");
            }
            SelfTestHost.Check(fields.All(field => field.Group != "Motor body"),
                "simple scalar-law editor does not silently reshape motor package geometry");
            var noOp = RetainedParameterEditor.Apply(original,
                motorFields.Select(field => new RetainedParameterChange(field.Path, field.Value)), "Unchanged motor law");
            SelfTestHost.Check(BrushMotorJson.Write(noOp.Analog.Motor) == BrushMotorJson.Write(original.Analog.Motor),
                "unchanged motor-law submission retains independent load and body evidence");
        }

        private static void MotorLoad()
        {
            var original = Constructions().First(construction => construction.Analog?.Motor != null);
            var fields = RetainedParameterEditor.Fields(original);
            var loadFields = fields.Where(field => field.Group == "Shaft load").ToArray();
            SelfTestHost.Check(loadFields.Length == original.Analog.Motor.Model.Load.Inputs.Export().Count,
                "motor load inputs are separate from constitutive winding inputs");
            var field = loadFields.Single(item => item.Key == "viscous");
            double replacement = field.Value + 1e-6;
            var next = RetainedParameterEditor.Apply(original,
                new[] { new RetainedParameterChange(field.Path, replacement) }, "Independent attached load drag assumption");
            SelfTestHost.Check(next.Analog.Motor.Model.Load.V(field.Key) == replacement,
                "shaft-load edit updates actual retained mechanical load");
            SelfTestHost.Check(next.Analog.Motor.Model.Inputs.Export().Select(item => item.Typ)
                .SequenceEqual(original.Analog.Motor.Model.Inputs.Export().Select(item => item.Typ)),
                "shaft-load change cannot rescale electrical motor coefficients");
            SelfTestHost.Check(next.Analog.Motor.Body.Inputs.Export().Select(item => item.Typ)
                .SequenceEqual(original.Analog.Motor.Body.Inputs.Export().Select(item => item.Typ)),
                "shaft-load change does not infer a disk or redraw retained body dimensions");
            var source = next.Analog.Motor.Model.Load.Inputs.Export().Single(item => item.Name == field.Key).Provenance;
            SelfTestHost.Check(source.Source == SourceKind.UserDefined,
                "attached shaft-load edit is an assumption, not manufacturer motor qualification");
        }

        private static void InstrumentedEvidence()
        {
            var original = Constructions().First(construction => construction.Instrumented != null);
            var fields = RetainedParameterEditor.Fields(original);
            SelfTestHost.Check(fields.Count == original.Instrumented.Model.Export().Count,
                "instrumented simple editor exposes device model, not a mandatory fixture wizard");
            foreach (var field in fields)
            {
                var prior = original.Instrumented.Model.Export().Single(input => input.Name == field.Key);
                SelfTestHost.Check(prior.Typ == field.Value && prior.Unit == field.Unit,
                    "instrumented field preserves original device law quantity");
                SelfTestHost.Check(field.Group == "Device", "fixture coefficients are not confused with actual placed-device settings");
            }
            var next = RetainedParameterEditor.Apply(original,
                fields.Select(field => new RetainedParameterChange(field.Path, field.Value)), "No numerical change");
            SelfTestHost.Check(InstrumentedJson.Write(next.Instrumented) == InstrumentedJson.Write(original.Instrumented),
                "instrumented no-op retains fixture, package and connector-path records");
        }
    }
}
