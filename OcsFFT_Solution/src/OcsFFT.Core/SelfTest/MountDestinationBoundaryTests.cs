using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountDestinationBoundaryTests
    {
        public static void Run()
        {
            MainCentre();
            OutsideMain();
            EdgeIncluded();
            BeyondEdge();
            HeightIndependent();
            TranslatedBoard();
            RotatedBoardCentre();
            RotatedBoardOutside();
            PreferredOverlap();
            AmbiguousOverlap();
            UnknownPreferred();
            OtherBoardUnderPointer();
            NoBoardUnderPointer();
            NullProject();
            NullBoard();
            MutatedPose();
            SourceImmutable();
            PreferredMustContain();
        }
        private static void MainCentre()
        {
            var source=Free();
            var board=Board(source);
            var pose=new Placement(0,0,.03,0);
            Check(PhysicalMountGeometry.ContainsCentre(board,pose),"main-board centre inside actual extent");
            Check(PhysicalMountGeometry.Destination(source,pose,board.Id).Id==board.Id,"main board selected when actually under pointer");
        }
        private static void OutsideMain()
        {
            var source=Free();
            Check(!PhysicalMountGeometry.ContainsCentre(Board(source),new Placement(.3,.2,.03,0)),"bench point outside main board");
        }
        private static void EdgeIncluded()
        {
            var source=Free();
            var board=Board(source);
            double edge=board.Definition.WidthM*.5;
            Check(PhysicalMountGeometry.ContainsCentre(board,new Placement(edge,0,.02,0)),"geometric x edge included; fit still checked separately");
            Check(PhysicalMountGeometry.ContainsCentre(board,new Placement(-edge,0,.02,0)),"negative x edge included");
        }
        private static void BeyondEdge()
        {
            var source=Free();
            var board=Board(source);
            double edge=board.Definition.DepthM*.5;
            Check(!PhysicalMountGeometry.ContainsCentre(board,new Placement(0,edge+1e-8,.02,0)),"point beyond positive y edge stays bench");
            Check(!PhysicalMountGeometry.ContainsCentre(board,new Placement(0,-edge-1e-8,.02,0)),"point beyond negative y edge stays bench");
        }
        private static void HeightIndependent()
        {
            var source=Free();
            var board=Board(source);
            Check(PhysicalMountGeometry.ContainsCentre(board,new Placement(0,0,.2,0)),"pointer projection identifies board independently from deliberate drag height");
            Check(PhysicalMountGeometry.ContainsCentre(board,new Placement(0,0,-.1,0)),"board selection is not insertion certification");
        }
        private static void TranslatedBoard()
        {
            var source=Free();
            var board=Board(source);
            board.SetPlacement(new Placement(.2,.15,.02,0));
            Check(PhysicalMountGeometry.Destination(source,new Placement(.2,.15,.04,0),board.Id).Id==board.Id,"translated board resolves in workspace coordinates");
            Check(!PhysicalMountGeometry.ContainsCentre(board,new Placement(0,0,.03,0)),"old origin no longer belongs to translated board");
        }
        private static void RotatedBoardCentre()
        {
            var source=Free();
            var board=Board(source);
            board.SetPlacement(new Placement(.1,-.1,.02,Math.PI*.5));
            board.LocalToWorld(board.Definition.WidthM*.4,0,0,out double x,out double y,out double z);
            Check(PhysicalMountGeometry.ContainsCentre(board,new Placement(x,y,z,0)),"rotated board long-axis interior resolved in its own frame");
        }
        private static void RotatedBoardOutside()
        {
            var source=Free();
            var board=Board(source);
            board.SetPlacement(new Placement(.1,-.1,.02,Math.PI*.5));
            board.LocalToWorld(0,board.Definition.DepthM*.6,0,out double x,out double y,out double z);
            Check(!PhysicalMountGeometry.ContainsCentre(board,new Placement(x,y,z,0)),"rotated-board local short-axis exterior not accepted by world AABB");
        }
        private static void PreferredOverlap()
        {
            var source=Free();
            var first=Board(source);
            var second=AddBoard(source,"overlap",new Placement());
            Check(PhysicalMountGeometry.Destination(source,new Placement(),second.Id).Id==second.Id,"explicitly selected overlapping board wins");
            Check(PhysicalMountGeometry.Destination(source,new Placement(),first.Id).Id==first.Id,"explicit main identity remains authoritative");
        }
        private static void AmbiguousOverlap()
        {
            var source=Free();
            AddBoard(source,"overlap",new Placement());
            Reject(()=>PhysicalMountGeometry.Destination(source,new Placement(),default(BoardId)),"overlapping boards without selected destination cannot be guessed");
        }
        private static void UnknownPreferred()
        {
            var source=Free();
            Check(PhysicalMountGeometry.Destination(source,new Placement(),new BoardId("absent")).Id==Board(source).Id,"unique board under pointer can replace stale preferred hint");
        }
        private static void OtherBoardUnderPointer()
        {
            var source=Free();
            var second=AddBoard(source,"far",new Placement(.25,.15,0,0));
            var selected=PhysicalMountGeometry.Destination(source,new Placement(.25,.15,.02,0),Board(source).Id);
            Check(selected.Id==second.Id,"drop on another actual board does not keep using active main-board geometry");
        }
        private static void NoBoardUnderPointer()
        {
            var source=Free();
            Check(PhysicalMountGeometry.Destination(source,new Placement(.3,.2,.04,0),Board(source).Id)==null,"off-board drop has no hidden distant mount destination");
        }
        private static void NullProject()
        {
            Reject(()=>PhysicalMountGeometry.Destination(null,new Placement(),default(BoardId)),"null workspace board selection");
        }
        private static void NullBoard()
        {
            Reject(()=>PhysicalMountGeometry.ContainsCentre(null,new Placement()),"null board containment");
        }
        private static void MutatedPose()
        {
            var source=Free();
            var pose=new Placement();
            pose.Y=double.NaN;
            Reject(()=>PhysicalMountGeometry.Destination(source,pose,Board(source).Id),"NaN pointer cannot become off-board fallback");
        }
        private static void SourceImmutable()
        {
            var source=Free();
            string before=source.ToJson();
            PhysicalMountGeometry.Destination(source,new Placement(),Board(source).Id);
            CheckNoSourceMutation(source,before,"board destination resolution");
        }
        private static void PreferredMustContain()
        {
            var source=Free();
            var second=AddBoard(source,"selected.far",new Placement(.25,.15,0,0));
            Check(PhysicalMountGeometry.Destination(source,new Placement(),second.Id).Id==Board(source).Id,"preferred board outside pointer cannot hijack unique destination");
        }
    }
}
