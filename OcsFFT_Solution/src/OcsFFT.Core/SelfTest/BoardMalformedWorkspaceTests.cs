using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardMalformedWorkspaceTests
    {
        public static void Run()
        {
            InvalidOriginalFit();
            InvalidNewFit();
            InvalidNewAmbient();
            MissingPlacement();
            MismatchedMount();
            MalformedSourceNotRepaired();
            NullAuthoritative();
            TerminalRefusalCannotRetry();
        }
        private static void InvalidOriginalFit()
        {
            var source=Native();
            var pose=Pose(source);
            pose.X+=.01;
            source.Placements.Set(Owner,pose);
            string before=source.ToJson();
            Bad(()=>Draft(source),"original mismatched native seat fit cannot be silently repaired by board transform");
            Check(source.ToJson()==before,"invalid original seat-fit refusal does not rewrite source");
            Bad(()=>Drag(source),"invalid original seat fit cannot become a private gesture baseline");
            Check(source.ToJson()==before,"failed gesture construction preserves invalid original for inspection");
        }
        private static void InvalidNewFit()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            var changed=Pose(source);
            changed.X+=.01;
            source.Placements.Set(Owner,changed);
            string newer=source.ToJson();
            Check(!drag.Matches(source),"malformed newer seat-fit document does not match frozen valid baseline");
            Bad(()=>drag.Prepare(source),"board gesture refuses malformed newer document rather than overwriting it");
            Check(source.ToJson()==newer,"stale gesture never repairs or overwrites malformed newer fit");
            Check(drag.State==BoardDragState.Refused,"malformed authoritative source closes stale gesture refused");
        }
        private static void InvalidNewAmbient()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            source.AmbientCelsius=double.NaN;
            Check(!drag.Matches(source),"nonfinite newer ambient record cannot match frozen valid baseline");
            Bad(()=>drag.Prepare(source),"board release cannot overwrite invalid newer environment record");
            Check(double.IsNaN(source.AmbientCelsius),"board release does not silently restore old ambient to hide malformed newer edit");
        }
        private static void MissingPlacement()
        {
            var source=Legacy();
            source.Placements.Remove(Owner);
            string before=source.ToJson();
            Bad(()=>Draft(source),"mounted owner without pose cannot be guessed into board assembly");
            Check(source.ToJson()==before,"missing owner pose refusal changes no source records");
            Check(source.Breadboards.TryGetMount(Owner,out var mount)&&mount==Main,"missing-pose refusal keeps original parent evidence for inspection");
        }
        private static void MismatchedMount()
        {
            var source=Native();
            var remote=MountMotionFixture.AddBoard(source,"conflicting.parent",new Placement(.25,0,0,0));
            source.Breadboards.Mount(Owner,remote.Id);
            string before=source.ToJson();
            Bad(()=>Draft(source),"mount disagreeing with actual aperture board cannot become transform baseline");
            Check(source.ToJson()==before,"mismatched parent refusal does not detach contacts or pick another board");
            Check(source.BreadboardSeats.ContainsOwner(Owner),"mismatched parent refusal preserves actual original seats");
        }
        private static void MalformedSourceNotRepaired()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            var malformed=ProjectPhysicalEdits.Copy(source);
            malformed.Placements.Remove(Owner);
            Check(!drag.Matches(malformed),"missing newer placement is not treated as same gesture baseline");
            Bad(()=>drag.Prepare(malformed),"frozen older gesture cannot fill in a missing newer placement");
            Check(!malformed.Placements.TryGet(Owner,out _),"refused stale gesture does not resurrect missing placement");
            Same(drag.OriginalDocument(),source,"malformed newer document cannot corrupt frozen restoration snapshot");
        }
        private static void NullAuthoritative()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            Bad(()=>drag.Matches(null),"null authoritative document cannot match frozen original");
            Bad(()=>drag.Prepare(null),"null authoritative document cannot authorize board release");
            Check(drag.State==BoardDragState.Refused&&!drag.CanPrepare,"null preparation leaves explicit terminal refusal");
            Same(drag.OriginalDocument(),source,"null preparation preserves complete original document");
        }
        private static void TerminalRefusalCannotRetry()
        {
            var source=Native();
            var original=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            Move(drag);
            source.Placements.Remove(Owner);
            Bad(()=>drag.Prepare(source),"missing newer placement consumes refused gesture");
            Closed(()=>drag.Prepare(original),"restoring original document does not authorize already-refused gesture");
            Closed(()=>Move(drag),"already-refused gesture cannot restart after malformed document is repaired elsewhere");
            Check(!source.Placements.TryGet(Owner,out _),"terminal refusal never resurrects removed source pose");
        }
    }
}
