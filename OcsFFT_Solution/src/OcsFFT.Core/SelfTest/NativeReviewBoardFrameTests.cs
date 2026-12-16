using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeReviewBoardFrameTests
    {
        public static void Run()
        {
            RaisedFrame();
            RotatedFrame();
            StaleBodyFrame();
            MissingBoardFrame();
            ShiftedBoardFrame();
        }
        private static LabProject Transform(double x, double y, double z, double radians)
        {
            var source = NativeReviewFixture.Seated();
            var board = Board(source);
            var pose = Pose(source);
            board.WorldToLocal(pose.X, pose.Y, pose.Z, out var lx, out var ly, out var lz);
            double heading = pose.RotationRadians - board.Placement.RotationRadians;
            board.SetPlacement(new Placement(x, y, z, radians));
            board.LocalToWorld(lx, ly, lz, out var wx, out var wy, out var wz);
            source.Placements.Set(Owner, new Placement(wx, wy, wz, heading + radians));
            return source;
        }
        private static void RaisedFrame()
        {
            var source = Transform(0, 0, .05, 0);
            var review = Review(source);
            Check(review.ReadyForPreparation, "raising board and seated body together preserves exact native mechanical fit");
            Near(review.ExpectedHeight, Pose(source).Z, "raised-board diagnostic reports board-relative insertion altitude");
            Check(Lead(source).Contact == NativeLeadContactDisplay.ActualSeat, "raised-board exterior and diagnostic agree on actual contact");
            Check(!review.Has(NativePoseProblem.WrongHeight), "raised board does not reuse global-zero body height");
        }
        private static void RotatedFrame()
        {
            var source = Transform(.15, -.12, .02, .73);
            var review = Review(source);
            Check(review.ReadyForPreparation, "independently translated and rotated board retains exact native pose review");
            foreach(var terminal in review.Terminals)
            {
                var centre = NativeSeatGeometry.HoleCentre(Board(source), terminal.Hole.Value);
                Near(terminal.Requested.X, centre.X, "rotated review uses actual board frame x");
                Near(terminal.Requested.Y, centre.Y, "rotated review uses actual board frame y");
            }
            Check(review.Board == Board(source).Id, "world transform does not alter board identity");
        }
        private static void StaleBodyFrame()
        {
            var source = Transform(0, 0, .05, 0);
            var pose = Pose(source);
            pose.Z -= .05;
            var review = Review(source, pose);
            Check(review.Has(NativePoseProblem.WrongHeight), "moving board without matching body height is explicitly invalid");
            Check(!review.ReadyForPreparation, "world-aligned xy alone cannot certify inserted native body");
            Check(review.Terminals.Count == 2, "height refusal still retains complete terminal diagnostic inventory");
        }
        private static void MissingBoardFrame()
        {
            var source = NativeReviewFixture.Seated();
            var originalBoard = Board(source).Id;
            source.BreadboardSeats.RemoveComponent(Owner);
            source.Breadboards.Unmount(Owner);
            source.Breadboards.Remove(originalBoard);
            var review = NativePoseReview.Inspect(source, Owner, originalBoard, Pose(source));
            Check(review.Has(NativePoseProblem.MissingBoard), "deleted original board does not become default fallback frame");
            Check(!review.ReadyForPreparation && !review.PlannerReviewed, "missing board fails before mechanical publication preparation");
            Check(review.Board == originalBoard, "missing-board report retains requested identity for diagnosis");
        }
        private static void ShiftedBoardFrame()
        {
            var source = Transform(.15, -.12, .02, .73);
            var review = Review(source);
            string text = review.Describe();
            var pose = Board(source).Placement;
            pose.X += .001;
            Board(source).SetPlacement(pose);
            Check(review.Describe() == text, "frozen review does not follow later board frame mutations");
            var stale = Review(source);
            Check(stale.Has(NativePoseProblem.OffAperture), "new review diagnoses unchanged body against moved board frame");
            Check(!stale.ReadyForPreparation, "moved board cannot reuse previous exact-pose readiness");
        }
    }
}
