using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountBoardFrameIntegrationTests
    {
        public static void Run()
        {
            QuarterTurnColumn();
            NegativeQuarterColumn();
            HalfTurnColumn();
            BoardMoveInvalidatesSavedSeats();
            BoardTurnInvalidatesSavedSeats();
            TransferToOtherBoard();
            TransferPreservesNets();
            TransferPreservesPart();
            TransferIsTransactional();
            DestinationBoardMissing();
            SourceBoardIdentity();
            BoardPitchNotWorldAxis();
            RotatedNegativeNudge();
            RaisedDestination();
            OtherBoardUnaffected();
        }
        private static LabProject OnBoard(double angle,double z=0)
        {
            var source=Free();
            Board(source).SetPlacement(new Placement(.08,-.04,z,angle));
            return SeatOn(source,Board(source).Id);
        }
        private static LabProject Transfer(LabProject source)
        {
            var destination=source.Breadboards.Boards.Single(b=>b.Id.Value=="target.board");
            destination.LocalToWorld(0,0,.005,out double x,out double y,out double z);
            return PhysicalRetainedMotion.ReseatAt(source,Owner,destination.Id,
                new Placement(x,y,z,destination.Placement.RotationRadians));
        }
        private static LabProject TransferSource(double z=0)
        {
            var source=SeatedPrimitive();
            AddBoard(source,"target.board",new Placement(.24,.14,z,Math.PI*.5));
            return source;
        }
        private static void QuarterTurnColumn()
        {
            var source=OnBoard(Math.PI*.5);
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            Near(Current(next).X,Current(source).X,"quarter-turned board local column has no world-x drift");
            Near(Current(next).Y-Current(source).Y,Board(source).Definition.PitchM,"quarter-turned column advances world y");
            CheckFit(next);
        }
        private static void NegativeQuarterColumn()
        {
            var source=OnBoard(-Math.PI*.5);
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            Near(Current(next).Y-Current(source).Y,-Board(source).Definition.PitchM,"negative quarter-turned column advances negative world y");
            CheckFit(next);
        }
        private static void HalfTurnColumn()
        {
            var source=OnBoard(Math.PI);
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            Near(Current(next).X-Current(source).X,-Board(source).Definition.PitchM,"half-turned board column advances negative world x");
        }
        private static void BoardMoveInvalidatesSavedSeats()
        {
            var source=SeatedPrimitive();
            Board(source).SetPlacement(new Placement(.01,0,0,0));
            Reject(()=>PhysicalRetainedMotion.SeatedBoard(source,Owner),"board moved without package cannot retain false contact alignment");
        }
        private static void BoardTurnInvalidatesSavedSeats()
        {
            var source=SeatedPrimitive();
            Board(source).SetPlacement(new Placement(0,0,0,Math.PI*.5));
            Reject(()=>PhysicalRetainedMotion.SeatedBoard(source,Owner),"board rotated without package cannot retain old world contacts");
        }
        private static void TransferToOtherBoard()
        {
            var source=TransferSource();
            var next=Transfer(source);
            Check(PhysicalRetainedMotion.SeatedBoard(next,Owner).Value=="target.board","explicit exact transfer adopts independent destination board identity");
            Check(next.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==Owner).All(s=>s.Location.BoardId.Value=="target.board"),"every transferred header belongs to same destination board");
            CheckFit(next);
        }
        private static void TransferPreservesNets()
        {
            var source=TransferSource();
            var next=Transfer(source);
            SameNets(source,next);
            Check(next.Graph.Nets.Count==source.Graph.Nets.Count,"cross-board transfer does not create duplicate terminal nets");
        }
        private static void TransferPreservesPart()
        {
            var source=TransferSource();
            var next=Transfer(source);
            CheckOriginalPackage(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
            Check(source.PhysicalParts.Require(Owner).Carrier.PinMap()==next.PhysicalParts.Require(Owner).Carrier.PinMap(),"cross-board transfer cannot exchange header numbering");
        }
        private static void TransferIsTransactional()
        {
            var source=TransferSource();
            string before=source.ToJson();
            Transfer(source);
            CheckNoSourceMutation(source,before,"explicit exact cross-board transfer");
        }
        private static void DestinationBoardMissing()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.ReseatAt(source,Owner,new BoardId("missing"),Current(source)),"missing destination cannot detach source mount");
        }
        private static void SourceBoardIdentity()
        {
            var source=TransferSource();
            var original=PhysicalRetainedMotion.SeatedBoard(source,Owner);
            Transfer(source);
            Check(PhysicalRetainedMotion.SeatedBoard(source,Owner)==original,"unadopted transfer leaves source board association intact");
        }
        private static void BoardPitchNotWorldAxis()
        {
            var source=OnBoard(.37);
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            double pitch=Board(source).Definition.PitchM;
            Near(Current(next).X-Current(source).X,pitch*Math.Cos(.37),"arbitrary-angle board step x uses actual local lattice transform");
            Near(Current(next).Y-Current(source).Y,pitch*Math.Sin(.37),"arbitrary-angle board step y uses actual local lattice transform");
        }
        private static void RotatedNegativeNudge()
        {
            var source=OnBoard(-Math.PI*.5);
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,.0005);
            Near(Current(next).Y-Current(source).Y,Board(source).Definition.PitchM,"world-up arrow selects negative column on negative quarter-turned board");
        }
        private static void RaisedDestination()
        {
            var source=TransferSource(.06);
            var next=Transfer(source);
            Near(Current(next).Z,.065,"exact board transfer uses independently raised board top");
            Near(PhysicalMountGeometry.Insertion(next,Owner,PhysicalRetainedMotion.SeatedBoard(next,Owner),Current(next)),.001,"raised transfer retains actual insertion");
        }
        private static void OtherBoardUnaffected()
        {
            var source=TransferSource(.03);
            var target=source.Breadboards.Boards.Single(b=>b.Id.Value=="target.board");
            var pose=target.Placement;
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            SamePose(next.Breadboards.Boards.Single(b=>b.Id==target.Id).Placement,pose,"nudge on one board cannot move another board");
        }
    }
}
