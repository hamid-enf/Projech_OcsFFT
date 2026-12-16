using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDragSessionTests
    {
        public static void Run()
        {
            InitialPose();
            OffsetsAreAbsolute();
            RenderLiftIsSeparate();
            PreviewIsolation();
            CancelRestoresProposal();
            CancelIsIdempotent();
            ClosedGestureRefusesMutation();
            ChangedPlacementRefused();
            ChangedValueRefused();
            MissingOwnerRefused();
            PreparedCandidate();
            RefusedDestination();
            RepeatedPreparationRefused();
            IndependentSessions();
            DetachedBaseline();
            InvalidOffsets();
            InvalidLift();
            RetainedOwnerRefused();
            UnknownOwnerRefused();
            ReadOnlyReview();
        }

        private static NativeDragSession Gesture(out LabProject source)
        {
            source = NativeSource();
            return new NativeDragSession(source, Owner);
        }

        private static void InitialPose()
        {
            var drag = Gesture(out var source);
            Check(source.Placements.TryGet(Owner, out var pose), "native drag original exists");
            Check(drag.Owner == Owner, "native drag binds stable component identity");
            Check(drag.Original.Equals(pose), "native drag retains authoritative original pose");
            Check(drag.Proposed.Equals(pose), "native drag starts without invented movement");
            Check(drag.State == NativeDragState.Active, "native drag starts active");
            Check(drag.Failure == null, "native drag starts without fabricated refusal");
            Check(drag.Matches(source), "native drag baseline matches original document");
        }

        private static void OffsetsAreAbsolute()
        {
            var drag = Gesture(out var source);
            string saved = source.ToJson();
            var first = drag.ProposeOffset(.01, -.02);
            Near(first.X, drag.Original.X + .01, "native drag offset x uses original");
            Near(first.Y, drag.Original.Y - .02, "native drag offset y uses original");
            var second = drag.ProposeOffset(.02, -.01);
            Near(second.X, drag.Original.X + .02, "native drag second sample does not accumulate x");
            Near(second.Y, drag.Original.Y - .01, "native drag second sample does not accumulate y");
            Near(second.Z, drag.Original.Z, "native drag proposal has no hover lift");
            Near(second.RotationRadians, drag.Original.RotationRadians, "native drag preserves terminal orientation");
            Check(source.ToJson() == saved, "native pointer samples do not mutate source");
        }

        private static void RenderLiftIsSeparate()
        {
            var source = NativeSource();
            var drag = new NativeDragSession(source, Owner, .007);
            var proposed = drag.ProposeOffset(.02, .01);
            var render = drag.RenderPose();
            Near(render.Z, proposed.Z + .007, "native preview lift affects render only");
            Near(render.X, proposed.X, "native render x is proposed world x");
            Near(render.Y, proposed.Y, "native render y is proposed world y");
            Near(drag.Proposed.Z, drag.Original.Z, "native lift never contaminates commit proposal");
            var noLift = new NativeDragSession(source, Owner, 0);
            Check(noLift.RenderPose().Equals(noLift.Proposed), "zero-lift preview is exact proposal");
        }

        private static void PreviewIsolation()
        {
            var drag = Gesture(out var source);
            string saved = source.ToJson();
            var preview = drag.PreviewPlacements();
            preview[Owner] = new Placement(.4, .3, .1, 1);
            Check(!drag.PreviewPlacements()[Owner].Equals(preview[Owner]), "native preview placement dictionary is detached");
            var seats = drag.PreviewSeats();
            seats.RemoveComponent(Owner);
            Check(source.ToJson() == saved, "native detached preview maps do not edit source");
            Check(drag.OriginalSnapshot().ToJson() == saved, "native preview maps cannot edit private baseline");
            Check(drag.State == NativeDragState.Active, "preview does not finish native gesture");
        }

        private static void CancelRestoresProposal()
        {
            var drag = Gesture(out var source);
            string saved = source.ToJson();
            drag.ProposeOffset(.03, .02);
            drag.Cancel();
            Check(drag.State == NativeDragState.Cancelled, "native cancel records terminal state");
            Check(drag.Proposed.Equals(drag.Original), "native cancel resets proposed pose");
            Check(source.ToJson() == saved, "native cancel needs no authoritative rollback");
        }

        private static void CancelIsIdempotent()
        {
            var drag = Gesture(out _);
            drag.Cancel();
            drag.Cancel();
            Check(drag.State == NativeDragState.Cancelled, "duplicate focus-loss cancellation is harmless");
            Check(drag.Failure == null, "duplicate cancellation does not invent error");
        }

        private static void ClosedGestureRefusesMutation()
        {
            var drag = Gesture(out var source);
            drag.Cancel();
            Invalid(() => drag.ProposeOffset(0, 0), "cancelled native drag cannot accept pointer updates");
            Invalid(() => drag.RenderPose(), "cancelled native drag cannot render another hover");
            Invalid(() => drag.PreviewPlacements(), "cancelled native drag cannot create placement preview");
            Invalid(() => drag.PreviewSeats(), "cancelled native drag cannot create seat preview");
            Invalid(() => drag.Review(out _), "cancelled native drag cannot replan");
            Invalid(() => drag.Prepare(source, false), "cancelled native drag cannot commit");
        }

        private static void ChangedPlacementRefused()
        {
            var drag = Gesture(out var source);
            var current = ProjectPhysicalEdits.Copy(source);
            current.Placements.Set(Owner, new Placement(.21, .1, .03, 0));
            Reject(() => drag.Prepare(current, false), "native stale pose cannot overwrite current placement");
            Check(drag.State == NativeDragState.Refused, "stale native proposal ends refused");
            Check(drag.Failure.Contains("changed"), "stale native proposal explains document conflict");
            Check(current.Placements.TryGet(Owner, out var pose) && pose.X == .21, "stale refusal retains current placement");
        }

        private static void ChangedValueRefused()
        {
            var drag = Gesture(out var source);
            var current = ProjectPhysicalEdits.Copy(source);
            current.AmbientCelsius += 1;
            Check(!drag.Matches(current), "native drag sees non-placement document change");
            Reject(() => drag.Prepare(current, false), "native stale parameter context refused");
            Check(drag.State == NativeDragState.Refused, "parameter conflict closes native gesture");
        }

        private static void MissingOwnerRefused()
        {
            var drag = Gesture(out var source);
            var current = ProjectPhysicalEdits.Copy(source);
            var editor = new LabEditor(current.Graph);
            editor.Remove(Owner);
            current.Values.Remove(Owner);
            current.Placements.Remove(Owner);
            Reject(() => drag.Prepare(current, false), "native deleted owner cannot be resurrected by mouse-up");
            Check(current.Graph.Component(Owner) == null, "stale native drag does not recreate removed owner");
        }

        private static void PreparedCandidate()
        {
            var drag = Gesture(out var source);
            string saved = source.ToJson();
            drag.ProposeOffset(-drag.Original.X, .005 - drag.Original.Y);
            var prepared = drag.Prepare(source, false);
            Check(prepared.Ready, "native drag exact nearby board destination prepares");
            Check(drag.State == NativeDragState.Prepared, "native prepared candidate ends gesture");
            Check(source.ToJson() == saved, "native preparation is not publication");
            var candidate = prepared.Candidate();
            Check(candidate.BreadboardSeats.ContainsOwner(Owner), "native prepared candidate contains actual seats");
            Check(prepared.Plan.Component == Owner, "native prepared plan retains original owner");
            Check(prepared.Plan.Board == BreadboardWorkspace.MainBoardId, "native prepared plan chooses actual board");
            Check(candidate.Placements.TryGet(Owner, out var pose), "native prepared pose exists");
            Check(pose.Equals(prepared.Plan.Placement), "native candidate stores exact insertion plan pose, not hover pose");
        }

        private static void RefusedDestination()
        {
            var drag = Gesture(out var source);
            string saved = source.ToJson();
            drag.ProposeOffset(.2, .2);
            var prepared = drag.Prepare(source, false);
            Check(!prepared.Ready, "native unsupported board destination refuses seating");
            Check(drag.State == NativeDragState.Refused, "invalid destination closes native gesture");
            Check(!string.IsNullOrWhiteSpace(drag.Failure), "invalid destination carries useful refusal");
            Check(source.ToJson() == saved, "invalid destination cannot detach original seats");
            Invalid(() => prepared.Candidate(), "refused native destination has no adoptable candidate");
        }

        private static void RepeatedPreparationRefused()
        {
            var drag = Gesture(out var source);
            drag.ProposeOffset(-drag.Original.X, .005 - drag.Original.Y);
            drag.Prepare(source, false);
            Invalid(() => drag.Prepare(source, false), "native mouse-up cannot publish twice");
            Invalid(() => drag.Cancel(), "prepared native gesture cannot masquerade as cancelled");
            Invalid(() => drag.ProposeOffset(0, 0), "prepared native gesture cannot be retargeted");
        }

        private static void IndependentSessions()
        {
            var source = NativeSource();
            var first = new NativeDragSession(source, Owner);
            var second = new NativeDragSession(source, Owner);
            first.ProposeOffset(.01, 0);
            second.ProposeOffset(-.01, 0);
            Near(first.Proposed.X - second.Proposed.X, .02, "native independent sessions own independent proposals");
            first.Cancel();
            Check(second.State == NativeDragState.Active, "cancelling one native session does not close another");
            Check(second.Matches(source), "independent proposal does not mutate baseline authority");
        }

        private static void DetachedBaseline()
        {
            var drag = Gesture(out var source);
            string saved = source.ToJson();
            var copy = drag.OriginalSnapshot();
            copy.Placements.Set(Owner, new Placement(.4, .4, .1, 0));
            Check(drag.OriginalSnapshot().ToJson() == saved, "native baseline accessor returns private copy");
            source.Placements.Set(Owner, new Placement(.3, .2, .1, 0));
            Check(drag.OriginalSnapshot().ToJson() == saved, "later caller mutation does not edit native session baseline");
            Check(!drag.Matches(source), "later caller mutation is detected by canonical readback");
        }

        private static void InvalidOffsets()
        {
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity})
            {
                var drag = Gesture(out _);
                var before = drag.Proposed;
                Reject(() => drag.ProposeOffset(invalid, 0), "native nonfinite x offset refused");
                Reject(() => drag.ProposeOffset(0, invalid), "native nonfinite y offset refused");
                Check(drag.Proposed.Equals(before), "invalid native pointer sample retains prior proposal");
                Check(drag.State == NativeDragState.Active, "invalid sample does not commit native gesture");
            }
        }

        private static void InvalidLift()
        {
            var source = NativeSource();
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, -.001, .0201})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new NativeDragSession(source, Owner, invalid),
                    "native visual lift remains finite and bounded");
            Check(new NativeDragSession(source, Owner, .02).PreviewLift == .02, "native exact maximum visual lift accepted");
        }

        private static void RetainedOwnerRefused()
        {
            Reject(() => new NativeDragSession(Project(Primitive()), Owner), "retained package cannot enter native footprint drag");
        }

        private static void UnknownOwnerRefused()
        {
            var source = NativeSource();
            Reject(() => new NativeDragSession(source, new ComponentInstanceId("absent")), "native drag cannot infer missing owner");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => new NativeDragSession(null, Owner), "native drag requires source");
        }

        private static void ReadOnlyReview()
        {
            var drag = Gesture(out var source);
            string saved = source.ToJson();
            drag.ProposeOffset(-drag.Original.X, .005 - drag.Original.Y);
            var result = drag.Review(out var plan);
            Check(result.Ok && plan != null, "native preview reviews real board-hole fit");
            Check(drag.State == NativeDragState.Active, "native preview review does not close gesture");
            Check(source.ToJson() == saved, "native preview review does not seat original project");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "native preview has no actual seats");
            Check(drag.Matches(source), "native preview review preserves canonical baseline");
        }
    }
}
