using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardMotionBoundaryTests
    {
        public static void Run()
        {
            MissingInput();
            InvalidDisplacement();
            InvalidRotation();
            ElevationChange();
            CompleteOutline();
            RotatedOutline();
            OtherBoardCollision();
            RefusalIsPrivate();
            NoOpDoesNotRepairSource();
        }
        private static void MissingInput()
        {
            Bad(()=>BoardMotionDraft.Prepare(null,Main,new Placement()),"null board source refused");
            Bad(()=>BoardMotionDraft.Nudge(null,Main,0,0),"null nudge source refused");
            Bad(()=>BoardMotionDraft.Rotate(null,Main,0),"null rotation source refused");
            Bad(()=>BoardMotionDraft.Prepare(Empty(),default(BoardId),new Placement()),"empty selected board identity refused");
            Bad(()=>BoardMotionDraft.Nudge(Empty(),new BoardId("missing"),.01,0),"missing board nudge refused");
            Bad(()=>BoardMotionDraft.Rotate(Empty(),new BoardId("missing"),.2),"missing board rotation refused");
            Bad(()=>BoardMotionDraft.RequireBoardBounds(null,new Placement()),"null board outline refused");
        }
        private static void InvalidDisplacement()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,double.MaxValue,-double.MaxValue})
            {
                var source=Empty();
                var saved=ProjectPhysicalEdits.Copy(source);
                Bad(()=>BoardMotionDraft.Nudge(source,Main,bad,0),"invalid board X displacement refused");
                Bad(()=>BoardMotionDraft.Nudge(source,Main,0,bad),"invalid board Y displacement refused");
                Same(source,saved,"invalid displacement leaves original board intact");
            }
        }
        private static void InvalidRotation()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,-7,7,100,double.MaxValue})
            {
                var source=Native();
                var saved=ProjectPhysicalEdits.Copy(source);
                Bad(()=>BoardMotionDraft.Rotate(source,Main,bad),"invalid or unbounded board turn refused");
                Same(source,saved,"invalid turn never normalizes or moves original assembly");
            }
            Bad(()=>BoardMotionDraft.Prepare(Empty(),Main,new Placement(0,0,0,7)),"absolute preparation also enforces one-turn bound");
        }
        private static void ElevationChange()
        {
            foreach(double z in new[] {-.01,.01,.10})
            {
                var source=Native();
                var saved=ProjectPhysicalEdits.Copy(source);
                Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(.1,.08,z,0)),"planar board edit cannot lift support plane");
                Same(source,saved,"elevation refusal preserves native insertion depth and board elevation");
            }
        }
        private static void CompleteOutline()
        {
            var source=Empty();
            var definition=Board(source).Definition;
            double x=.5-definition.WidthM*.5;
            double y=.5-definition.DepthM*.5;
            var right=BoardMotionDraft.Prepare(source,Main,new Placement(x,0,0,0));
            Near(Board(right.Candidate()).Placement.X,x,"right boundary accepts complete outline fit");
            Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(x+1e-5,0,0,0)),"right boundary rejects body extent crossing");
            Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(-x-1e-5,0,0,0)),"left boundary rejects body extent crossing");
            Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(0,y+1e-5,0,0)),"upper boundary rejects body extent crossing");
            Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(0,-y-1e-5,0,0)),"lower boundary rejects body extent crossing");
            Check(x<.5&&y<.5,"fixture verifies bounds are whole-outline, not centre-only");
            SamePose(Board(source).Placement,new Placement(),"boundary checks never move original board");
        }
        private static void RotatedOutline()
        {
            var source=Empty();
            var definition=Board(source).Definition;
            double quarterX=.5-definition.DepthM*.5;
            var fit=BoardMotionDraft.Prepare(source,Main,new Placement(quarterX-1e-8,0,0,Math.PI/2));
            Near(Board(fit.Candidate()).Placement.X,quarterX-1e-8,"quarter-turn outline swaps width and depth for desk fit");
            Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(quarterX+1e-5,0,0,Math.PI/2)),"quarter-turn body crossing refused");
            double diagonal=(definition.WidthM+definition.DepthM)*Math.Sqrt(.5)*.5;
            BoardMotionDraft.RequireBoardBounds(definition,new Placement(.5-diagonal-1e-8,0,0,Math.PI/4));
            Bad(()=>BoardMotionDraft.RequireBoardBounds(definition,new Placement(.5-diagonal+1e-5,0,0,Math.PI/4)),"diagonal outline uses both dimensions");
        }
        private static void OtherBoardCollision()
        {
            var source=Empty();
            var second=MountMotionFixture.AddBoard(source,"other.board",new Placement(.25,0,0,0));
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>BoardMotionDraft.Prepare(source,Main,second.Placement),"board transform cannot overlap independent board");
            Same(source,saved,"board overlap refusal preserves both independent frames");
            var clear=BoardMotionDraft.Prepare(source,Main,new Placement(-.20,.1,0,.4));
            SamePose(Board(clear.Candidate(),second.Id).Placement,second.Placement,"accepted selected-board transform leaves independent board untouched");
        }
        private static void RefusalIsPrivate()
        {
            foreach(var source in new[] {Empty(),Native(),Retained(),Legacy()})
            {
                var saved=ProjectPhysicalEdits.Copy(source);
                Bad(()=>Draft(source,.9,.9),"outside assembly destination refused");
                Same(source,saved,"outside refusal changes no placements, routes, contacts or values");
                Check(!Draft(source,0,0).ChangesDocument,"source remains usable for explicit no-op after refusal");
            }
        }
        private static void NoOpDoesNotRepairSource()
        {
            var source=Empty();
            Board(source).SetPlacement(new Placement(.48,0,0,0));
            var saved=ProjectPhysicalEdits.Copy(source);
            var noop=BoardMotionDraft.Nudge(source,Main,0,0);
            Check(!noop.ChangesDocument,"no-op does not pretend to repair preexisting out-of-envelope document");
            Same(noop.Candidate(),saved,"no-op preserves exact source rather than silently clamping board");
            Bad(()=>BoardMotionDraft.Nudge(source,Main,.001,0),"real follow-up movement must satisfy complete outline bounds");
        }
    }
}
