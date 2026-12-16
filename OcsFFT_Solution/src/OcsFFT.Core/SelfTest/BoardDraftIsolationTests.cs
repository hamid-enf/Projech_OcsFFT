using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardDraftIsolationTests
    {
        public static void Run()
        {
            SourceAlias();
            CandidateBoardAlias();
            CandidatePlacementAlias();
            OriginalDocumentAlias();
            PublicationExport();
            PreviewExport();
            ReviewExport();
            NewMetadata();
            NewInstrumentLayout();
            NewCoefficient();
            NewSavedState();
        }
        private static void SourceAlias()
        {
            var source=Legacy();
            var saved=ProjectPhysicalEdits.Copy(source);
            var draft=Draft(source);
            Board(source).SetPlacement(new Placement(-.1,0,0,0));
            Check(!draft.Matches(source),"caller cannot rewrite frozen board precondition through source alias");
            Same(draft.OriginalDocument(),saved,"source alias cannot change Undo endpoint");
            Near(Board(draft.Candidate()).Placement.X,.1,"source alias cannot change private accepted board destination");
            SamePose(Pose(draft.Candidate()),Pose(Draft(saved).Candidate()),"source alias cannot rewrite transformed package pose");
        }
        private static void CandidateBoardAlias()
        {
            var source=Empty();
            var draft=Draft(source);
            var exported=draft.Candidate();
            Board(exported).SetPlacement(new Placement(.2,.1,0,0));
            Near(Board(draft.Candidate()).Placement.X,.1,"candidate export cannot rewrite private board frame");
            Near(Board(source).Placement.X,0,"candidate export cannot rewrite authoritative board");
            Check(!draft.Publication().MatchesAfter(exported),"mutated exported board does not match accepted publication");
        }
        private static void CandidatePlacementAlias()
        {
            var source=Legacy();
            var draft=Draft(source);
            var exported=draft.Candidate();
            exported.Placements.Set(Owner,new Placement(.3,.2,.003,0));
            Near(Pose(draft.Candidate()).X,Pose(source).X+.1,"candidate pose export cannot rewrite private transformed owner");
            Check(!draft.Publication().MatchesAfter(exported),"mutated exported owner fails accepted publication fingerprint");
            Near(Pose(source).X,-.025,"candidate pose export cannot rewrite source owner");
        }
        private static void OriginalDocumentAlias()
        {
            var source=WithRoute(Legacy());
            var draft=Draft(source);
            var exported=draft.OriginalDocument();
            exported.Title="mutated original export";
            exported.Breadboards.Unmount(Owner);
            Check(draft.OriginalDocument().Title!="mutated original export","original export does not rewrite private metadata");
            Check(draft.OriginalDocument().Breadboards.TryGetMount(Owner,out var mount)&&mount==Main,"original export does not rewrite frozen mechanical ownership");
            Same(draft.OriginalDocument(),source,"all original export mutations remain isolated");
        }
        private static void PublicationExport()
        {
            var source=Native();
            var draft=Draft(source);
            var first=draft.Publication();
            var second=draft.Publication();
            Check(first.BeforeFingerprint==second.BeforeFingerprint,"independent publication exports bind same original fingerprint");
            Check(first.AfterFingerprint==second.AfterFingerprint,"independent publication exports bind same candidate fingerprint");
            var after=first.After();
            after.Title="mutated publication export";
            Check(!first.MatchesAfter(after),"publication fingerprints are not caller-writable");
            Check(second.After().Title!="mutated publication export","publication exports do not share mutable endpoints");
        }
        private static void PreviewExport()
        {
            var source=Legacy();
            var drag=Drag(source);
            Move(drag);
            var exported=drag.Preview();
            exported.Placements.Set(Owner,new Placement(.3,.2,.003,0));
            exported.Breadboards.Unmount(Other);
            Near(Pose(drag.Preview()).X,Pose(source).X+.1,"preview export cannot move private assembly owner");
            Check(drag.Preview().Breadboards.TryGetMount(Other,out var mount)&&mount==Main,"preview export cannot detach private mechanical parent");
            Check(drag.CanPrepare,"export mutation does not consume valid gesture");
            var plan=drag.Prepare(source);
            Near(Pose(plan.After()).X,Pose(source).X+.1,"release ignores mutated preview export");
        }
        private static void ReviewExport()
        {
            var source=Legacy();
            var drag=Drag(source);
            Move(drag);
            var review=drag.Review();
            var exported=review.Candidate();
            exported.Title="mutated review";
            Move(drag,.12,.06);
            Near(Board(review.Candidate()).Placement.X,.1,"older review remains frozen after new pointer proposal");
            Near(Board(drag.Review().Candidate()).Placement.X,.12,"new review follows latest proposal");
            Check(drag.Prepare(source).After().Title!="mutated review","review mutation cannot enter accepted release");
        }
        private static void NewMetadata()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            source.Title="new title while dragging";
            Check(!drag.Matches(source),"metadata participates in complete gesture precondition");
            Bad(()=>drag.Prepare(source),"board drag cannot overwrite newer title");
            Check(source.Title=="new title while dragging","stale board drag leaves newer metadata intact");
        }
        private static void NewInstrumentLayout()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            Check(source.InstrumentLayout.TryPlace("$scope",-.145,.4),"newer instrument layout is valid");
            Check(!drag.Matches(source),"newer instrument layout invalidates frozen assembly source");
            Bad(()=>drag.Prepare(source),"board drag cannot restore obsolete instrument layout");
            Near(source.InstrumentLayout.Y("$scope"),.4,"stale board drag preserves newer instrument pose");
        }
        private static void NewCoefficient()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            source.Values.Set(Owner,WorkbenchCommandFixture.Resistor(2200));
            Check(!drag.Matches(source),"new coefficient invalidates frozen board source");
            Bad(()=>drag.Prepare(source),"board release cannot overwrite newer component coefficient");
            Near(WorkbenchCommandFixture.Value(source).Primary.Typ,2200,"stale board release retains newer resistance");
        }
        private static void NewSavedState()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("r1.v"),.75);
            Check(!drag.Matches(source),"new accepted saved state invalidates frozen complete document baseline");
            Bad(()=>drag.Prepare(source),"board release cannot overwrite newer saved state");
            Check(source.State.TryGet(new StateVariableId("r1.v"),out var value)&&value==.75,"stale board release keeps newer state value");
        }
    }
}
