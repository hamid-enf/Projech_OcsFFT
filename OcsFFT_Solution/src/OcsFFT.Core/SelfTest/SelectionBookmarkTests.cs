using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SelectionBookmarkTests
    {
        public static void Run()
        {
            Empty();
            ComponentRetained();
            PinRetained();
            BoardRetained();
            UnknownComponentCleared();
            DeletedComponentCleared();
            DeletedPinCleared();
            UnknownBoardCleared();
            WrongOwnerRefused();
            PinWithoutComponentRefused();
            ResolveDoesNotMutateBookmark();
            ResolveDoesNotMutateDocument();
            CaseSensitiveOwner();
            CaseSensitivePin();
            IdentitySurvivesReferenceRename();
            IdentitySurvivesMovement();
            EquivalentCopy();
            NullArguments();
            Description();
        }
        private static WorkbenchSelectionBookmark Mark(LabProject project,bool terminal=true)
        {
            var part=project.PhysicalParts.Require(Owner);
            return new WorkbenchSelectionBookmark(Owner,terminal?PinId.Of(Owner,part.Pins[0]):default(PinId),
                CarrierBoundaryFixture.Board(project).Id);
        }
        private static void Empty()
        {
            var mark=new WorkbenchSelectionBookmark(default(ComponentInstanceId),default(PinId),default(BoardId));
            var resolved=mark.Resolve(new LabProject());
            Check(resolved.Component.IsEmpty&&resolved.Pin.IsEmpty&&resolved.Board.IsEmpty,"empty selection remains empty, not nearest object");
            Check(mark.SameSelection(resolved),"empty identity selection stable");
        }
        private static void ComponentRetained()
        {
            var source=Project(Primitive());
            var mark=Mark(source,false);
            var resolved=mark.Resolve(ProjectPhysicalEdits.Copy(source));
            Check(resolved.Component==Owner&&resolved.Pin.IsEmpty,"component selection survives document object replacement");
            Check(mark.SameSelection(resolved),"same component and board identities retained");
        }
        private static void PinRetained()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            var resolved=mark.Resolve(ProjectPhysicalEdits.Copy(source));
            Check(resolved.Pin==mark.Pin&&resolved.Component==Owner,"exact named terminal survives snapshot reopening");
            Check(resolved.Pin.Owner==resolved.Component,"restored pin cannot belong to another selected component");
        }
        private static void BoardRetained()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            var resolved=mark.Resolve(source);
            Check(resolved.Board==CarrierBoundaryFixture.Board(source).Id,"active board identity retained independently of component");
        }
        private static void UnknownComponentCleared()
        {
            var source=Project(Primitive());
            var mark=new WorkbenchSelectionBookmark(Other,default(PinId),CarrierBoundaryFixture.Board(source).Id);
            var resolved=mark.Resolve(source);
            Check(resolved.Component.IsEmpty&&resolved.Pin.IsEmpty,"unknown component not replaced by existing selected-looking body");
            Check(!resolved.Board.IsEmpty,"clearing missing component does not discard independently valid board");
        }
        private static void DeletedComponentCleared()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            var next=ProjectPhysicalEdits.Remove(source,Owner);
            var resolved=mark.Resolve(next);
            Check(resolved.Component.IsEmpty&&resolved.Pin.IsEmpty,"deleted selected owner and terminal both cleared");
            Check(!mark.SameSelection(resolved),"removed selection not reported preserved");
        }
        private static void DeletedPinCleared()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            source.Graph.SetPins(Owner,source.Graph.Component(Owner).Pins.Where(p=>p.Name!=mark.Pin.PinName).ToArray());
            var resolved=mark.Resolve(source);
            Check(resolved.Component==Owner&&resolved.Pin.IsEmpty,"removed pin clears terminal but keeps surviving selected owner");
        }
        private static void UnknownBoardCleared()
        {
            var source=Project(Primitive());
            var mark=new WorkbenchSelectionBookmark(Owner,default(PinId),new BoardId("not-present"));
            var resolved=mark.Resolve(source);
            Check(resolved.Board.IsEmpty&&resolved.Component==Owner,"missing board not replaced by arbitrary main board in identity resolver");
        }
        private static void WrongOwnerRefused()
        {
            Reject(()=>new WorkbenchSelectionBookmark(Owner,PinId.Of(Other,"1"),default(BoardId)),"bookmark pin owner cannot differ from selected owner");
        }
        private static void PinWithoutComponentRefused()
        {
            Reject(()=>new WorkbenchSelectionBookmark(default(ComponentInstanceId),PinId.Of(Owner,"1"),default(BoardId)),"terminal bookmark requires explicit owner identity");
        }
        private static void ResolveDoesNotMutateBookmark()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            var next=ProjectPhysicalEdits.Remove(source,Owner);
            mark.Resolve(next);
            Check(mark.Component==Owner&&!mark.Pin.IsEmpty,"resolving against deleted document does not mutate reusable original bookmark");
            Check(mark.SameSelection(mark.Resolve(source)),"original bookmark can still resolve original document after failed publication");
        }
        private static void ResolveDoesNotMutateDocument()
        {
            var source=Project(Primitive());
            string before=source.ToJson();
            Mark(source).Resolve(source).Describe();
            Check(source.ToJson()==before,"selection resolver is read only and cannot alter topology or placements");
        }
        private static void CaseSensitiveOwner()
        {
            var source=Project(Primitive());
            var mark=new WorkbenchSelectionBookmark(new ComponentInstanceId(Owner.Value.ToUpperInvariant()),default(PinId),default(BoardId));
            Check(mark.Resolve(source).Component.IsEmpty,"case-different owner is not same identity");
        }
        private static void CaseSensitivePin()
        {
            var source=Project(Part());
            string pin=source.PhysicalParts.Require(Owner).Pins.First(p=>p.Any(char.IsLetter));
            var mark=new WorkbenchSelectionBookmark(Owner,PinId.Of(Owner,pin.ToLowerInvariant()==pin?pin.ToUpperInvariant():pin.ToLowerInvariant()),default(BoardId));
            Check(mark.Resolve(source).Pin.IsEmpty,"case-different terminal is not silently matched");
        }
        private static void IdentitySurvivesReferenceRename()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            source.Graph.Component(Owner).Reference="new visible reference";
            Check(mark.SameSelection(mark.Resolve(source)),"reference label change does not change component identity selection");
        }
        private static void IdentitySurvivesMovement()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            Check(mark.SameSelection(mark.Resolve(Moved(source))),"body movement does not move selection to another component");
        }
        private static void EquivalentCopy()
        {
            var source=Project(Primitive());
            var mark=Mark(source);
            var other=new WorkbenchSelectionBookmark(mark.Component,mark.Pin,mark.Board);
            Check(mark.SameSelection(other)&&other.SameSelection(mark),"identity equality symmetric for equivalent bookmarks");
            Check(!mark.SameSelection(null),"missing bookmark is not an equivalent selection");
        }
        private static void NullArguments()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new WorkbenchSelectionBookmark(Owner,default(PinId),default(BoardId)).Resolve(null),"null document selection resolution");
        }
        private static void Description()
        {
            var source=Project(Primitive());
            string text=Mark(source).Describe();
            Check(text.Contains(Owner.Value)&&text.Contains("Terminal:"),"selection report identifies exact selected owner and terminal");
            Check(text.Contains("never replaced"),"selection report documents no proximity or label substitution");
        }
    }
}
