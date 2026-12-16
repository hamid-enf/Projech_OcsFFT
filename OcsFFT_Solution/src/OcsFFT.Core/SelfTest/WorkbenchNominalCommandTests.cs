using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchNominalCommandTests
    {
        public static void Run()
        {
            Resistance();
            ZeroResistance();
            SignedVoltage();
            SignedCurrent();
            ZeroSource();
            DiodeSaturation();
            NegativePassive();
            Nonfinite();
            EvidenceRequired();
            ModelOwnedNominal();
            MissingOwner();
            SourceIsolation();
            ParameterIdentity();
            OtherCoefficients();
            ModelMetadata();
            PublicationRoundTrip();
            DistinctAuthoredEvidence();
            RetainedRefusal();
        }

        private static void Resistance()
        {
            var source = Native();
            var draft = WorkbenchValueCommands.Nominal(source, Owner, 4700, Evidence);
            Check(Value(draft.Candidate()).Primary.Typ == 4700, "typed resistor command stores exact coefficient");
            Check(Value(draft.Candidate()).Primary.Name == "R", "typed resistor command keeps primary symbol");
            Check(Value(draft.Candidate()).Primary.Unit == "ohm", "typed resistor command keeps SI units");
            Check(Value(draft.Candidate()).Primary.IsExact, "typed resistor command does not invent min/max tolerance");
            Check(Value(draft.Candidate()).Primary.Provenance.Reference == Evidence.Reference, "typed resistor command keeps explicit attribution");
        }

        private static void ZeroResistance()
        {
            var source = Native();
            var draft = WorkbenchValueCommands.Nominal(source, Owner, 0, Evidence);
            Check(Value(draft.Candidate()).Primary.Typ == 0, "typed resistance preserves explicit zero-resistance experiment support");
            Check(source.Values.TryGet(Owner, out var before) && before.Primary.Typ > 0, "zero-resistance draft does not mutate source");
        }

        private static void SignedVoltage()
        {
            var source = Native("source.dc.ideal");
            foreach(double voltage in new[] {-12.0, -1, 1, 12})
            {
                var candidate = WorkbenchValueCommands.Nominal(source, Owner, voltage, Evidence).Candidate();
                Check(Value(candidate).Source.Typ == voltage, "typed voltage source permits explicit sign");
                Check(Value(candidate).Primary == null, "typed voltage source does not grow passive primary");
                Check(Value(candidate).Source.Name == "V", "typed voltage source keeps voltage symbol");
            }
        }

        private static void SignedCurrent()
        {
            var source = Native("source.current.ideal");
            foreach(double current in new[] {-.01, -.001, .001, .01})
            {
                var candidate = WorkbenchValueCommands.Nominal(source, Owner, current, Evidence).Candidate();
                Check(Value(candidate).Source.Typ == current, "typed current source permits explicit sign");
                Check(Value(candidate).Source.Name == "I", "typed current source keeps current symbol");
                Check(Value(candidate).Source.Unit == "A", "typed current source keeps amperes");
            }
        }

        private static void ZeroSource()
        {
            foreach(string definition in new[] {"source.dc.ideal", "source.current.ideal"})
            {
                var candidate = WorkbenchValueCommands.Nominal(Native(definition), Owner, 0, Evidence).Candidate();
                Check(Value(candidate).Source.Typ == 0, "typed independent source accepts exact zero");
                Check(LabProject.FromJson(candidate.ToJson()).Ok, "zero source candidate strictly reopens");
            }
        }

        private static void DiodeSaturation()
        {
            var source = Native("diode.switching.generic");
            var before = Value(source);
            var candidate = WorkbenchValueCommands.Nominal(source, Owner, 2e-12, Evidence).Candidate();
            Check(Value(candidate).Primary.Name == "Is", "typed diode nominal is saturation current, not forward voltage");
            Check(Value(candidate).Primary.Typ == 2e-12, "typed diode nominal stores exact saturation current");
            Check(Value(candidate).Source.Typ == before.Source.Typ, "typed diode saturation keeps emission coefficient");
            Check(Value(candidate).SeriesResistance.Typ == before.SeriesResistance.Typ, "typed diode saturation keeps series resistance");
            Reject(() => WorkbenchValueCommands.Nominal(source, Owner, 0, Evidence), "typed diode saturation must remain positive");
        }

        private static void NegativePassive()
        {
            var source = Native();
            string saved = source.ToJson();
            Reject(() => WorkbenchValueCommands.Nominal(source, Owner, -1, Evidence), "typed passive nominal cannot become negative");
            Check(source.ToJson() == saved, "negative resistance refusal retains source document");
        }

        private static void Nonfinite()
        {
            foreach(double value in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity})
            {
                Reject(() => WorkbenchValueCommands.Nominal(Native(), Owner, value, Evidence), "typed resistor requires finite coefficient");
                Reject(() => WorkbenchValueCommands.Nominal(Native("source.dc.ideal"), Owner, value, Evidence), "signed voltage does not permit nonfinite coefficient");
                Reject(() => WorkbenchValueCommands.Nominal(Native("source.current.ideal"), Owner, value, Evidence), "signed current does not permit nonfinite coefficient");
            }
        }

        private static void EvidenceRequired()
        {
            var source = Native();
            Reject(() => WorkbenchValueCommands.Nominal(source, Owner, 1, null), "typed nominal cannot silently invent provenance");
            Check(Value(source).Primary.Provenance != null, "missing evidence refusal preserves original attribution");
        }

        private static void ModelOwnedNominal()
        {
            int inspected = 0;
            foreach(var template in PartLibrary.All.Where(t => WorkbenchValueCommands.GeometryOwnsNominal(t.NewValue())))
            {
                var source = Native(template.Definition.Value);
                string saved = source.ToJson();
                Reject(() => WorkbenchValueCommands.Nominal(source, Owner, 1, Evidence), "geometry-owned model cannot be replaced through nominal label: " + template.Definition);
                Check(source.ToJson() == saved, "geometry nominal refusal preserves complete construction: " + template.Definition);
                inspected++;
            }
            Check(inspected > 3, "nominal geometry-ownership matrix includes more than manual pots");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchValueCommands.GeometryOwnsNominal(null), "geometry ownership review requires configured value");
        }

        private static void MissingOwner()
        {
            var source = Native();
            Reject(() => WorkbenchValueCommands.Nominal(source, Other, 1, Evidence), "typed nominal cannot resurrect removed owner");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchValueCommands.Nominal(null, Owner, 1, Evidence), "typed nominal requires complete original document");
        }

        private static void SourceIsolation()
        {
            var source = Native();
            string saved = source.ToJson();
            var draft = WorkbenchValueCommands.Nominal(source, Owner, 2200, Evidence);
            var candidate = draft.Candidate();
            candidate.Values.Remove(Owner);
            Check(source.ToJson() == saved, "typed nominal and candidate mutation leave authoritative source untouched");
            Check(Value(draft.Candidate()).Primary.Typ == 2200, "typed nominal candidate remains private after accessor mutation");
        }

        private static void ParameterIdentity()
        {
            foreach(string definition in new[] {"resistor.metal-film", "resistor.carbon-film", "source.dc.ideal", "source.current.ideal", "diode.switching.generic"})
            {
                var source = Native(definition);
                var template = PartLibrary.Find(new ComponentDefinitionId(definition));
                var old = template.IsDiode ? Value(source).Primary : Value(source).Source ?? Value(source).Primary;
                var candidate = WorkbenchValueCommands.Nominal(source, Owner, 1, Evidence).Candidate();
                var changed = template.IsDiode ? Value(candidate).Primary : Value(candidate).Source ?? Value(candidate).Primary;
                Check(changed.Name == old.Name && changed.Unit == old.Unit, "typed nominal keeps semantic coefficient identity: " + definition);
                SameNets(source, candidate, Owner);
                SameSeats(source, candidate, Owner);
            }
        }

        private static void OtherCoefficients()
        {
            var source = Native();
            var before = Value(source).Passive;
            var candidate = WorkbenchValueCommands.Nominal(source, Owner, 2200, Evidence).Candidate();
            var after = Value(candidate).Passive;
            Check((before == null) == (after == null), "typed nominal preserves presence of passive equivalent");
            if(before == null) return;
            Check(before.Technology == after.Technology, "typed nominal preserves passive technology");
            foreach(var parameter in before.Parameters)
                Check(after.Parameters.Any(p => p.Name == parameter.Name && p.Typ == parameter.Typ), "typed nominal preserves nonprimary passive coefficient: " + parameter.Name);
        }

        private static void ModelMetadata()
        {
            var source = Native();
            var candidate = WorkbenchValueCommands.Nominal(source, Owner, 2200, Evidence).Candidate();
            Check(candidate.Graph.Component(Owner).Reference == source.Graph.Component(Owner).Reference, "typed nominal keeps human reference");
            Check(candidate.Graph.Component(Owner).Definition == source.Graph.Component(Owner).Definition, "typed nominal keeps definition");
            Check(candidate.Placements.TryGet(Owner, out var a) && source.Placements.TryGet(Owner, out var b) && a.Equals(b), "typed nominal keeps body pose");
        }

        private static void PublicationRoundTrip()
        {
            var workspace = new Workspace(Native());
            var before = workspace.Read();
            var draft = WorkbenchValueCommands.Nominal(before, Owner, 2200, Evidence);
            var journal = new ProjectPublicationJournal(before);
            journal.Apply(draft.Label, before, p => draft.Candidate(), workspace.Read, workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "typed nominal undo restores complete original value document");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, draft.Candidate(), "typed nominal redo restores exact authored candidate");
        }

        private static void DistinctAuthoredEvidence()
        {
            var source = Native();
            var first = WorkbenchValueCommands.Nominal(source, Owner, 2200, Evidence);
            var otherEvidence = new Provenance(SourceKind.UserDefined, "Different explicit authored coefficient attribution");
            var second = WorkbenchValueCommands.Nominal(source, Owner, 2200, otherEvidence);
            Check(first.AfterFingerprint != second.AfterFingerprint, "equal numbers with different attribution remain different document edits");
        }

        private static void RetainedRefusal()
        {
            var source = Project(Primitive());
            Reject(() => WorkbenchValueCommands.Nominal(source, Owner, 2200, Evidence), "nominal label command cannot flatten retained laws");
            Check(source.PhysicalParts.Require(Owner).Carrier == null, "retained nominal refusal does not add an adapter");
        }
    }
}
