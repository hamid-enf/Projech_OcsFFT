using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchDiodeCommandTests
    {
        public static void Run()
        {
            ForwardCoefficients();
            SaturationPreserved();
            ZeroSeriesResistance();
            InvalidEmission();
            InvalidSeriesResistance();
            EvidenceRequired();
            WrongFamily();
            MissingSelection();
            DepletionCannotHideResistance();
            DiffusionCannotHideResistance();
            PinCannotHideResistance();
            JunctionReplacement();
            JunctionNull();
            JunctionWrongFamily();
            ReadOnlyPreparation();
            NetAndSeatIdentity();
            HistoryReplay();
            ReopenModels();
        }

        private static void ForwardCoefficients()
        {
            var source = Native("diode.switching.generic");
            var draft = WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1.7, .3, Evidence);
            var value = Value(draft.Candidate());
            Check(value.Source.Name == "n" && value.Source.Unit == "", "diode command retains dimensionless emission field contract");
            Check(value.Source.Typ == 1.7, "diode command stores authored emission coefficient");
            Check(value.SeriesResistance.Name == "Rs" && value.SeriesResistance.Unit == "ohm", "diode command retains series resistance field contract");
            Check(value.SeriesResistance.Typ == .3, "diode command stores authored series resistance");
            Check(value.Source.Provenance.Reference == Evidence.Reference, "diode command retains authored emission evidence");
            Check(value.SeriesResistance.Provenance.Reference == Evidence.Reference, "diode command retains authored series evidence");
        }

        private static void SaturationPreserved()
        {
            var source = Native("diode.switching.generic");
            var before = Value(source).Primary;
            var next = WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1.7, .3, Evidence).Candidate();
            var after = Value(next).Primary;
            Check(before.Typ == after.Typ, "diode coefficient edit does not retune saturation current");
            Check(before.Provenance.Reference == after.Provenance.Reference, "diode coefficient edit preserves saturation attribution");
            Check(before.Unit == after.Unit && before.Name == after.Name, "diode coefficient edit keeps saturation semantic identity");
        }

        private static void ZeroSeriesResistance()
        {
            var next = WorkbenchValueCommands.DiodeCoefficients(Native("diode.switching.generic"), Owner, 1, 0, Evidence).Candidate();
            Check(Value(next).SeriesResistance.Typ == 0, "explicit ideal internal series branch remains supported");
            Check(Value(next).SeriesResistance.IsExact, "zero internal series branch has no invented tolerance");
        }

        private static void InvalidEmission()
        {
            var source = Native("diode.switching.generic");
            string saved = source.ToJson();
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 0})
                Reject(() => WorkbenchValueCommands.DiodeCoefficients(source, Owner, invalid, 0, Evidence), "diode command requires finite positive emission");
            Check(source.ToJson() == saved, "invalid diode emission cannot partially replace live model");
        }

        private static void InvalidSeriesResistance()
        {
            var source = Native("diode.switching.generic");
            string saved = source.ToJson();
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity, -.001})
                Reject(() => WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1, invalid, Evidence), "diode command requires finite nonnegative series resistance");
            Check(source.ToJson() == saved, "invalid diode series resistance leaves entire source untouched");
        }

        private static void EvidenceRequired()
        {
            Reject(() => WorkbenchValueCommands.DiodeCoefficients(Native("diode.switching.generic"), Owner, 1, 0, null), "diode coefficient edit requires explicit evidence");
        }

        private static void WrongFamily()
        {
            Reject(() => WorkbenchValueCommands.DiodeCoefficients(Native(), Owner, 1, 0, Evidence), "resistor cannot accept diode coefficient substitution");
            Reject(() => WorkbenchValueCommands.DiodeCoefficients(Native("source.dc.ideal"), Owner, 1, 0, Evidence), "independent source cannot accept diode coefficient substitution");
        }

        private static void MissingSelection()
        {
            Reject(() => WorkbenchValueCommands.DiodeCoefficients(Native("diode.switching.generic"), Other, 1, 0, Evidence), "diode command requires actual selected owner");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchValueCommands.DiodeCoefficients(null, Owner, 1, 0, Evidence), "diode command requires actual original document");
        }

        private static void DepletionCannotHideResistance()
        {
            var source = Native("diode.varactor.educational");
            string saved = source.ToJson();
            Reject(() => WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1, 1, Evidence), "reverse depletion cannot inherit hidden internal series resistance");
            var next = WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1, 0, Evidence).Candidate();
            Check(Value(next).Junction.Depletion != null, "valid depletion coefficient edit preserves storage construction");
            Check(source.ToJson() == saved, "depletion edit preparation leaves source untouched");
        }

        private static void DiffusionCannotHideResistance()
        {
            var source = Native("diode.switching.diffusion.educational");
            Reject(() => WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1, 1, Evidence), "diffusion charge cannot inherit hidden internal series resistance");
            var next = WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1, 0, Evidence).Candidate();
            Check(Value(next).Junction.Diffusion != null, "valid diffusion edit retains charge construction");
            Check(Value(next).SeriesResistance.Typ == 0, "valid diffusion edit retains explicit zero internal series resistance");
        }

        private static void PinCannotHideResistance()
        {
            var source = Native("diode.pin.carrier.educational");
            Reject(() => WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1, 1, Evidence), "PIN charge control cannot inherit hidden internal series resistance");
            var next = WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1, 0, Evidence).Candidate();
            Check(Value(next).Junction.Pin != null, "valid PIN edit retains intrinsic transport construction");
            Check(next.Graph.Component(Owner).Pins.Count == source.Graph.Component(Owner).Pins.Count, "PIN coefficient edit retains external pin inventory");
        }

        private static JunctionExtension Extension()
        {
            return JunctionExtension.Educational(5.6, .005, .1, 0, -20, 2,
                "Authored unrun explicit workbench conduction-only replacement");
        }

        private static void JunctionReplacement()
        {
            var source = Native("diode.zener.educational");
            var next = WorkbenchValueCommands.Junction(source, Owner, Extension()).Candidate();
            Check(Value(next).Junction.BreakdownVoltage.Typ == 5.6, "junction editor replacement stores complete prescribed conduction extension");
            Check(Value(next).Primary.Typ == Value(source).Primary.Typ, "junction extension edit keeps primary coefficient");
            Check(Value(next).Source.Typ == Value(source).Source.Typ, "junction extension edit keeps emission coefficient");
            Check(Value(next).SeriesResistance.Typ == Value(source).SeriesResistance.Typ, "junction extension edit keeps series resistance");
            Check(Value(next).Junction.Depletion == null, "conduction-only edit does not invent reverse storage");
        }

        private static void JunctionNull()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchValueCommands.Junction(Native("diode.zener.educational"), Owner, null), "junction edit requires explicit replacement model");
        }

        private static void JunctionWrongFamily()
        {
            Reject(() => WorkbenchValueCommands.Junction(Native(), Owner, Extension()), "junction extension cannot become passive equivalent");
            Reject(() => WorkbenchValueCommands.Junction(Native("source.dc.ideal"), Owner, Extension()), "junction extension cannot become independent source");
        }

        private static void ReadOnlyPreparation()
        {
            var source = Native("diode.zener.educational");
            string saved = source.ToJson();
            var first = WorkbenchValueCommands.Junction(source, Owner, Extension());
            var second = WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1.5, 0, Evidence);
            Check(source.ToJson() == saved, "independent diode editor drafts never edit live model");
            Check(first.AfterFingerprint != second.AfterFingerprint, "different diode editing modes own distinct candidates");
        }

        private static void NetAndSeatIdentity()
        {
            var source = Native("diode.switching.generic");
            var next = WorkbenchValueCommands.DiodeCoefficients(source, Owner, 1.5, 0, Evidence).Candidate();
            SameNets(source, next, Owner);
            SameSeats(source, next, Owner);
            Check(source.Placements.TryGet(Owner, out var a) && next.Placements.TryGet(Owner, out var b) && a.Equals(b), "diode physics edit does not move graphics body");
        }

        private static void HistoryReplay()
        {
            var workspace = new Workspace(Native("diode.zener.educational"));
            var before = workspace.Read();
            var draft = WorkbenchValueCommands.Junction(before, Owner, Extension());
            var journal = new ProjectPublicationJournal(before);
            journal.Apply(draft.Label, before, p => draft.Candidate(), workspace.Read, workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "junction undo restores complete original conduction extension");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, draft.Candidate(), "junction redo restores exact candidate and evidence");
        }

        private static void ReopenModels()
        {
            foreach(string definition in new[] {"diode.switching.generic", "diode.zener.educational", "diode.varactor.educational", "diode.pin.carrier.educational", "diode.switching.diffusion.educational"})
            {
                var candidate = WorkbenchValueCommands.DiodeCoefficients(Native(definition), Owner, 1.5, 0, Evidence).Candidate();
                Check(LabProject.FromJson(candidate.ToJson()).Ok, "diode coefficient candidate strictly reopens: " + definition);
                Check(candidate.Graph.Component(Owner).Definition.Value == definition, "diode coefficient edit retains definition: " + definition);
            }
        }
    }
}
