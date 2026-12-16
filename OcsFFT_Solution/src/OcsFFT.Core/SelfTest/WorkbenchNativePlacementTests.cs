using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchNativePlacementTests
    {
        public static void Run()
        {
            PrivateAddition();
            CandidateIsolation();
            ActualSeats();
            NoForcedCarrier();
            SelectedBoard();
            DuplicateOwner();
            MissingBoard();
            NullArguments();
            DocumentHistory();
            RenderFailureRecovery();
            StalePublication();
            SequentialAdditions();
            ReportedFamilies();
        }

        private static PartTemplate Template()
        {
            return PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
        }

        private static WorkbenchNativePlacement Prepare(LabProject source)
        {
            var template = Template();
            return WorkbenchNativePlacement.Prepare(source, template, template.NewValue(),
                BreadboardWorkspace.MainBoardId, Owner, "R1");
        }

        private static void PrivateAddition()
        {
            var source = new LabProject();
            string saved = source.ToJson();
            var staged = Prepare(source);
            Check(staged.Ready, "native library addition stages on empty actual board");
            Check(source.ToJson() == saved, "native library preparation leaves source completely unchanged");
            Check(source.Graph.Component(Owner) == null, "native preparation does not insert live graph owner");
            Check(!source.Values.TryGet(Owner, out _), "native preparation does not insert live value");
            Check(!source.Placements.TryGet(Owner, out _), "native preparation does not insert live placement");
            var candidate = staged.Candidate();
            Check(candidate.Graph.Component(Owner) != null, "native candidate contains staged owner");
            Check(candidate.Values.TryGet(Owner, out _), "native candidate contains configured value");
            Check(candidate.Placements.TryGet(Owner, out var pose) && pose.Equals(staged.Placement), "native candidate contains exact staged pose");
            Check(LabProject.FromJson(candidate.ToJson()).Ok, "native addition candidate passes strict reopen");
        }

        private static void CandidateIsolation()
        {
            var staged = Prepare(new LabProject());
            string saved = staged.Candidate().ToJson();
            var detached = staged.Candidate();
            detached.Placements.Set(Owner, new Placement(.4, .3, .1, 0));
            detached.Values.Remove(Owner);
            Check(staged.Candidate().ToJson() == saved, "native staged candidate accessor never exposes private maps");
            Check(staged.Ready, "detached candidate mutation does not change staged readiness");
        }

        private static void ActualSeats()
        {
            var staged = Prepare(new LabProject());
            var candidate = staged.Candidate();
            var component = candidate.Graph.Component(Owner);
            Check(candidate.BreadboardSeats.ContainsOwner(Owner), "native addition contains actual seating inventory");
            Check(candidate.Breadboards.TryGetMount(Owner, out var board) && board == BreadboardWorkspace.MainBoardId, "native addition mounts on actual selected board");
            foreach(var pin in component.Pins)
            {
                var id = PinId.Of(Owner, pin.Name);
                Check(candidate.BreadboardSeats.TryGet(id, out var contact), "native addition seats every declared pin: " + pin.Name);
                Check(contact.BoardId == board, "native addition contact uses mounted board");
                Check(!candidate.Graph.NetOf(id).IsEmpty, "native addition creates explicit terminal net for every pin");
            }
        }

        private static void NoForcedCarrier()
        {
            var staged = Prepare(new LabProject());
            var candidate = staged.Candidate();
            Check(!candidate.PhysicalParts.TryGet(Owner, out _), "compatible native library part is not converted into retained carrier construction");
            Check(candidate.Graph.Component(Owner).Definition == Template().Definition, "native addition preserves original library definition");
            Check(candidate.Values.TryGet(Owner, out var value) && value.Primary.Typ == Template().NewValue().Primary.Typ, "native addition preserves configured primary");
        }

        private static void SelectedBoard()
        {
            var source = new LabProject();
            var id = new BoardId("board.second");
            var original = Board(source);
            source.Breadboards.Add(new BreadboardInstance(id, "Second", BreadboardInstance.FullSize830DefinitionId,
                new Placement(.22, -.2, 0, Math.PI * .5), original.ElectricalProfile));
            var template = Template();
            var staged = WorkbenchNativePlacement.Prepare(source, template, template.NewValue(), id, Owner, "R1");
            Check(staged.Ready, "native addition can stage on independently rotated selected board");
            var next = staged.Candidate();
            Check(next.Breadboards.TryGetMount(Owner, out var actual) && actual == id, "native addition honors selected board identity");
            Check(next.BreadboardSeats.Seats.Where(s => s.Pin.Owner == Owner).All(s => s.Location.BoardId == id), "native addition does not seat selected-board part on main board");
        }

        private static void DuplicateOwner()
        {
            var source = Prepare(new LabProject()).Candidate();
            string saved = source.ToJson();
            var duplicate = Prepare(source);
            Check(!duplicate.Ready, "duplicate native owner addition refused");
            Invalid(() => duplicate.Candidate(), "duplicate native owner has no candidate");
            Check(source.ToJson() == saved, "duplicate addition cannot remove original component during cleanup");
        }

        private static void MissingBoard()
        {
            var source = new LabProject();
            var template = Template();
            var staged = WorkbenchNativePlacement.Prepare(source, template, template.NewValue(),
                new BoardId("board.absent"), Owner, "R1");
            Check(!staged.Ready, "native addition on nonexistent selected board refused");
            Check(source.Graph.Component(Owner) == null, "missing-board failure does not leave owner behind");
            Invalid(() => staged.Candidate(), "missing-board native addition has no candidate");
        }

        private static void NullArguments()
        {
            var source = new LabProject();
            var template = Template();
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchNativePlacement.Prepare(null, template, template.NewValue(), BreadboardWorkspace.MainBoardId, Owner, "R1"), "native addition requires source");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchNativePlacement.Prepare(source, null, template.NewValue(), BreadboardWorkspace.MainBoardId, Owner, "R1"), "native addition requires explicit template");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchNativePlacement.Prepare(source, template, null, BreadboardWorkspace.MainBoardId, Owner, "R1"), "native addition requires configured value");
        }

        private static void DocumentHistory()
        {
            var workspace = new Workspace(new LabProject());
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            journal.Apply("Add native", initial, p => Prepare(p).Candidate(), workspace.Read, workspace.Publish).RequireAccepted();
            var added = workspace.Read();
            Check(journal.UndoCount == 1, "native library addition creates one document undo boundary");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "native addition undo removes owner, contacts, values and private nets together");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, added, "native addition redo restores complete original staged document");
            Check(journal.Matches(workspace.Current), "native addition redo keeps journal baseline aligned");
        }

        private static void RenderFailureRecovery()
        {
            var workspace = new Workspace(new LabProject());
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.OnPublish = (candidate, count) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(count == 1) throw new InvalidOperationException("authored scene failure");
            };
            var receipt = journal.Apply("Add native", initial, p => Prepare(p).Candidate(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "native addition render failure recovery");
            Equal(workspace.Current, initial, "native addition failure restores complete pre-addition document");
            Check(journal.UndoCount == 0 && journal.Revision == 0, "failed native render does not advance undo");
            Check(!journal.RequiresReset, "verified native addition rollback does not poison history");
        }

        private static void StalePublication()
        {
            var workspace = new Workspace(new LabProject());
            var initial = workspace.Read();
            var staged = Prepare(initial);
            var plan = new ProjectPublicationPlan("Add native", initial, staged.Candidate());
            workspace.Current.AmbientCelsius += 1;
            var publisher = new ProjectDocumentPublisher();
            var receipt = publisher.Publish(plan, workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "stale native addition");
            Check(workspace.Publications == 0, "stale addition cannot overwrite newer workspace");
            Check(workspace.Current.Graph.Component(Owner) == null, "stale addition does not materialize graph owner");
        }

        private static void SequentialAdditions()
        {
            var source = new LabProject();
            var template = Template();
            var first = Prepare(source).Candidate();
            var secondOwner = new ComponentInstanceId("native.second");
            var staged = WorkbenchNativePlacement.Prepare(first, template, template.NewValue(), BreadboardWorkspace.MainBoardId, secondOwner, "R2");
            Check(staged.Ready, "second native addition finds another actual free place");
            var second = staged.Candidate();
            Check(second.Graph.Component(Owner) != null && second.Graph.Component(secondOwner) != null, "sequential staging retains both owners");
            var firstContacts = second.BreadboardSeats.Seats.Where(s => s.Pin.Owner == Owner).Select(s => s.Location).ToArray();
            var secondContacts = second.BreadboardSeats.Seats.Where(s => s.Pin.Owner == secondOwner).Select(s => s.Location).ToArray();
            Check(!firstContacts.Intersect(secondContacts).Any(), "sequential native additions do not occupy same physical aperture");
        }

        private static void ReportedFamilies()
        {
            foreach(var template in PartLibrary.All.Where(t => t.Definition.Value == "capacitor.ceramic.x7r" || t.NewValue().Potentiometer != null))
            {
                var source = new LabProject();
                string saved = source.ToJson();
                var staged = WorkbenchNativePlacement.Prepare(source, template, template.NewValue(), BreadboardWorkspace.MainBoardId, Owner, "N1");
                Check(source.ToJson() == saved, "reported-family staging leaves authoritative source untouched: " + template.Definition);
                Check(staged.Ready, "reported native family has supported construction reserve for addition: " + template.Definition);
                Check(staged.Candidate().BreadboardSeats.ContainsOwner(Owner), "reported native family addition retains exact actual lead contacts");
            }
        }
    }
}
