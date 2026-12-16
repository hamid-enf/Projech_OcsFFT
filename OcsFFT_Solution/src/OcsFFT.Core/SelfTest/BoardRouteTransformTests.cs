using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardRouteTransformTests
    {
        public static void Run()
        {
            InternalTranslation();
            InternalRotation();
            CrossingRouteKeepsWorldAnchors();
            RouteIdentityAndAppearance();
            EmptyRoute();
            OriginalAnchorsUnchanged();
            NoOpAnchorsExact();
            FrozenRouteExport();
            SequentialTransforms();
            ReverseTransform();
        }
        private static WireRoute Route(LabProject source)
        {
            Check(source.WireRoutes.TryGet(new WireRouteId("board.route"),out var route),"fixture explicit route exists");
            return route;
        }
        private static void InternalTranslation()
        {
            var source=WithRoute(Legacy());
            var next=Draft(source).Candidate();
            var old=Route(source);
            var moved=Route(next);
            Check(moved.ControlPoints.Count==old.ControlPoints.Count,"internal route retains all authored intermediate anchors");
            for(int i=0;i<old.ControlPoints.Count;i++)
            {
                Near(moved.ControlPoints[i].X,old.ControlPoints[i].X+.1,"internal route X follows assembly");
                Near(moved.ControlPoints[i].Y,old.ControlPoints[i].Y+.08,"internal route Y follows assembly");
                Near(moved.ControlPoints[i].Z,old.ControlPoints[i].Z,"internal route height retained");
            }
            Contacts(source,next);
        }
        private static void InternalRotation()
        {
            var source=WithRoute(Legacy());
            var next=Draft(source,.1,.08,Math.PI/2).Candidate();
            var old=Route(source);
            var moved=Route(next);
            for(int i=0;i<old.ControlPoints.Count;i++)
            {
                Near(moved.ControlPoints[i].X,.1-old.ControlPoints[i].Y,"internal route rotated world X");
                Near(moved.ControlPoints[i].Y,.08+old.ControlPoints[i].X,"internal route rotated world Y");
                Near(moved.ControlPoints[i].Z,old.ControlPoints[i].Z,"route rigid turn preserves height");
            }
            SameSection(source,next,"nets");
        }
        private static void CrossingRouteKeepsWorldAnchors()
        {
            var source=WithRoute(Legacy(),false);
            var next=Draft(source).Candidate();
            var old=Route(source);
            var moved=Route(next);
            for(int i=0;i<old.ControlPoints.Count;i++)
            {
                Check(moved.ControlPoints[i].Equals(old.ControlPoints[i]),"route with one fixed endpoint retains explicit world anchor");
            }
            SamePose(Pose(next,Other),Pose(source,Other),"crossing route does not pull unmounted endpoint component");
            SameSection(source,next,"wireRoutes");
            Near(Pose(next).X,Pose(source).X+.1,"moving endpoint owner still follows selected assembly");
        }
        private static void RouteIdentityAndAppearance()
        {
            var source=WithRoute(Legacy());
            var next=Draft(source,.08,-.04,.63).Candidate();
            var old=Route(source);
            var moved=Route(next);
            Check(moved.Id.Equals(old.Id),"assembly transform retains stable route identity");
            Check(moved.StartPin==old.StartPin,"assembly transform retains named start terminal");
            Check(moved.EndPin==old.EndPin,"assembly transform retains named end terminal");
            Check(moved.Mode==old.Mode,"assembly transform does not replace routing mode");
            Check(moved.ColorArgb==old.ColorArgb,"assembly transform preserves authored insulation colour");
            Near(moved.RadiusMetres,old.RadiusMetres,"assembly transform preserves authored insulation radius");
            Check(next.WireRoutes.Routes.Count==source.WireRoutes.Routes.Count,"assembly transform creates no duplicate routes");
        }
        private static void EmptyRoute()
        {
            var source=WithRoute(Legacy());
            source.WireRoutes.Set(Route(source).WithControlPoints(new WireRoutePoint[0]));
            var next=Draft(source).Candidate();
            Check(Route(next).ControlPoints.Count==0,"empty internal route remains endpoint-only");
            Check(Route(next).StartPin==Route(source).StartPin,"empty route retains start terminal identity");
            Check(Route(next).EndPin==Route(source).EndPin,"empty route retains end terminal identity");
            Contacts(source,next);
        }
        private static void OriginalAnchorsUnchanged()
        {
            var source=WithRoute(Legacy());
            var saved=ProjectPhysicalEdits.Copy(source);
            Draft(source,.08,-.04,.63);
            Same(source,saved,"private route transform does not mutate original control-point list");
            Check(Route(source).ControlPoints[0].Equals(Route(saved).ControlPoints[0]),"original first route anchor remains exact");
            Check(Route(source).ControlPoints[1].Equals(Route(saved).ControlPoints[1]),"original second route anchor remains exact");
        }
        private static void NoOpAnchorsExact()
        {
            var source=WithRoute(Legacy());
            var noOp=BoardMotionDraft.Rotate(source,Main,2*Math.PI);
            Check(!noOp.ChangesDocument,"full turn does not recompute route trigonometry");
            SameSection(source,noOp.Candidate(),"wireRoutes");
            Check(Route(noOp.Candidate()).ControlPoints[0].Equals(Route(source).ControlPoints[0]),"full-turn first anchor is exactly unchanged");
            Check(Route(noOp.Candidate()).ControlPoints[1].Equals(Route(source).ControlPoints[1]),"full-turn second anchor is exactly unchanged");
        }
        private static void FrozenRouteExport()
        {
            var source=WithRoute(Legacy());
            var draft=Draft(source);
            var exported=draft.Candidate();
            exported.WireRoutes.Set(Route(exported).WithControlPoints(new[] {new WireRoutePoint(.3,.3,.01)}));
            Check(Route(draft.Candidate()).ControlPoints.Count==2,"exported candidate cannot rewrite frozen route inventory");
            Near(Route(draft.Candidate()).ControlPoints[0].X,.1,"exported candidate cannot rewrite frozen route X");
            Near(Route(draft.Candidate()).ControlPoints[0].Y,.10,"exported candidate cannot rewrite frozen route Y");
            Check(!draft.Publication().MatchesAfter(exported),"mutated exported route fails exact publication endpoint");
        }
        private static void SequentialTransforms()
        {
            var source=WithRoute(Legacy());
            var first=Draft(source,.08,-.04,.63).Candidate();
            var second=Draft(first,.02,.03,-.2).Candidate();
            var expected=Board(first).Clone();
            expected.SetPlacement(Board(second).Placement);
            for(int i=0;i<Route(first).ControlPoints.Count;i++)
            {
                var point=Route(first).ControlPoints[i];
                var moved=BreadboardAssembly.Transform(new Placement(point.X,point.Y,point.Z,0),Board(first),expected);
                Near(Route(second).ControlPoints[i].X,moved.X,"successive route transform uses previous board-local frame X");
                Near(Route(second).ControlPoints[i].Y,moved.Y,"successive route transform uses previous board-local frame Y");
            }
        }
        private static void ReverseTransform()
        {
            var source=WithRoute(Legacy());
            var forward=Draft(source,.08,-.04,.63).Candidate();
            var reverse=BoardMotionDraft.Prepare(forward,Main,Board(source).Placement).Candidate();
            for(int i=0;i<Route(source).ControlPoints.Count;i++)
            {
                Near(Route(reverse).ControlPoints[i].X,Route(source).ControlPoints[i].X,"reverse route transform restores X within physical tolerance");
                Near(Route(reverse).ControlPoints[i].Y,Route(source).ControlPoints[i].Y,"reverse route transform restores Y within physical tolerance");
                Near(Route(reverse).ControlPoints[i].Z,Route(source).ControlPoints[i].Z,"reverse route transform restores height");
            }
        }
    }
}
