using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PlanarBodySweepTests
    {
        public static void Run()
        {
            Tunnelling();
            EntryExit();
            ReversePath();
            StartsInside();
            StartOverlapToleranceScalesWithTravel();
            EndsInside();
            FullyInside();
            StationaryInside();
            StationaryOutside();
            ParallelMiss();
            HeightMiss();
            VerticalPassage();
            DiagonalMiss();
            DiagonalHit();
            RotatedObstacle();
            RotatedMovingBody();
            PositiveMargin();
            Interpolation();
            EndpointContact();
            RotationRefused();
            ShapeChangeRefused();
            RoleChangeRefused();
            InvalidArguments();
            Guard();
            Scope();
        }
        private static PlanarBodyBox Moving(double x,double y=0,double z=0,double angle=0)
        {
            return new PlanarBodyBox(x,y,z,.001,.001,.001,angle,"moving");
        }
        private static PlanarBodyBox Obstacle(double x=0,double y=0,double z=0,double angle=0)
        {
            return new PlanarBodyBox(x,y,z,.002,.003,.004,angle,"obstacle");
        }
        private static void Tunnelling()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01),Moving(.01),Obstacle());
            Check(!sweep.StartsInContact&&!sweep.EndsInContact,"both endpoints clear before continuous crossing");
            Check(sweep.Intersects,"continuous translation detects collision missed by endpoint-only inspection");
            Check(sweep.EntryFraction.HasValue&&sweep.ExitFraction.HasValue,"continuous contact interval reported");
        }
        private static void EntryExit()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01),Moving(.01),Obstacle());
            Near(sweep.EntryFraction.Value,.35,"entry when summed half length reaches near obstacle face");
            Near(sweep.ExitFraction.Value,.65,"exit when moving trailing face leaves far obstacle face");
            Check(sweep.EntryFraction.Value<sweep.ExitFraction.Value,"nonzero interior contact duration");
        }
        private static void ReversePath()
        {
            var forward=PlanarBodySweep.Inspect(Moving(-.01),Moving(.01),Obstacle());
            var reverse=PlanarBodySweep.Inspect(Moving(.01),Moving(-.01),Obstacle());
            Near(reverse.EntryFraction.Value,1-forward.ExitFraction.Value,"reverse entry complements forward exit");
            Near(reverse.ExitFraction.Value,1-forward.EntryFraction.Value,"reverse exit complements forward entry");
            Check(reverse.Intersects,"negative travel handled without swapping interval meaning");
        }
        private static void StartsInside()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(0),Moving(.01),Obstacle());
            Check(sweep.StartsInContact&&!sweep.EndsInContact,"start overlap and finish separation distinguished");
            Near(sweep.EntryFraction.Value,0,"start-overlap interval clipped to gesture start");
            // SAT expands the planar contact radius by a spatial allowance.
            // Dividing that allowance by 10 mm moves the exit fraction by
            // 1e-10, right at (and in binary slightly beyond) Near's tolerance.
            double expected=(.001+.002+PlanarBodyBox.PlanarContactToleranceM)/.01;
            Near(sweep.ExitFraction.Value,expected,"start-overlap exit includes planar spatial allowance");
            Check(Math.Abs(sweep.ExitFraction.Value-expected)<1e-14,"start-overlap exit agrees with analytic expanded-radius result");
        }
        private static void StartOverlapToleranceScalesWithTravel()
        {
            foreach(double travel in new[] {.005,.01,.02})
            {
                var sweep=PlanarBodySweep.Inspect(Moving(0),Moving(travel),Obstacle());
                double expected=(.003+PlanarBodyBox.PlanarContactToleranceM)/travel;
                Check(Math.Abs(sweep.ExitFraction.Value-expected)<1e-14,"spatial SAT allowance converted to fraction using actual displacement");
                double before=sweep.ExitFraction.Value-1e-7;
                double after=sweep.ExitFraction.Value+1e-7;
                Check(Moving(sweep.CentreAt(before).X).Intersects(Obstacle()),"position just before reported exit still contacts obstacle");
                Check(!Moving(sweep.CentreAt(after).X).Intersects(Obstacle()),"position just after reported exit clears obstacle");
            }
        }
        private static void EndsInside()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01),Moving(0),Obstacle());
            Check(!sweep.StartsInContact&&sweep.EndsInContact,"finish overlap distinguished");
            Near(sweep.EntryFraction.Value,.7,"finish-overlap entry time");
            Near(sweep.ExitFraction.Value,1,"finish-overlap interval clipped to gesture end");
        }
        private static void FullyInside()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.001),Moving(.001),Obstacle());
            Check(sweep.StartsInContact&&sweep.EndsInContact,"entire short segment inside obstacle reserve");
            Near(sweep.EntryFraction.Value,0,"inside interval begins at zero");
            Near(sweep.ExitFraction.Value,1,"inside interval ends at one");
        }
        private static void StationaryInside()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(0),Moving(0),Obstacle());
            Check(sweep.Intersects,"zero displacement overlapping body not divided by zero");
            Near(sweep.EntryFraction.Value,0,"stationary overlap starts at zero");
            Near(sweep.ExitFraction.Value,1,"stationary overlap persists entire interval");
        }
        private static void StationaryOutside()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(.01),Moving(.01),Obstacle());
            Check(!sweep.Intersects,"zero displacement separated body clear");
            Check(!sweep.EntryFraction.HasValue&&!sweep.ExitFraction.HasValue,"clear sweep has no fabricated contact fractions");
        }
        private static void ParallelMiss()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01,.006),Moving(.01,.006),Obstacle());
            Check(!sweep.Intersects,"stationary separating y axis rejects parallel path");
            Check(!sweep.StartsInContact&&!sweep.EndsInContact,"parallel path endpoints remain clear");
        }
        private static void HeightMiss()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01,0,.01),Moving(.01,0,.01),Obstacle());
            Check(!sweep.Intersects,"horizontal sweep above obstacle not planar-only rejection");
        }
        private static void VerticalPassage()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(0,0,-.01),Moving(0,0,.01),Obstacle());
            Check(sweep.Intersects&&!sweep.StartsInContact&&!sweep.EndsInContact,"vertical crossing detected continuously");
            Near(sweep.EntryFraction.Value,.25,"vertical contact entry");
            Near(sweep.ExitFraction.Value,.75,"vertical contact exit");
        }
        private static void DiagonalMiss()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01,0),Moving(0,.02),Obstacle());
            Check(!sweep.Intersects,"separate x and y contact time intervals do not imply simultaneous contact");
        }
        private static void DiagonalHit()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01,-.01),Moving(.01,.01),Obstacle());
            Check(sweep.Intersects,"diagonal centre crossing hits obstacle");
            Near(sweep.EntryFraction.Value,.35,"diagonal overlap begins at restrictive x interval");
            Near(sweep.ExitFraction.Value,.65,"diagonal overlap ends at restrictive x interval");
        }
        private static void RotatedObstacle()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01),Moving(.01),Obstacle(angle:Math.PI*.5));
            Check(sweep.Intersects,"fixed rotated obstacle uses its own SAT axes");
            Near(sweep.EntryFraction.Value,.3,"rotated obstacle wider along world path");
            Near(sweep.ExitFraction.Value,.7,"rotated obstacle exit symmetric");
        }
        private static void RotatedMovingBody()
        {
            var start=new PlanarBodyBox(-.01,0,0,.002,.001,.001,Math.PI*.5,"moving");
            var finish=new PlanarBodyBox(.01,0,0,.002,.001,.001,Math.PI*.5,"moving");
            var sweep=PlanarBodySweep.Inspect(start,finish,Obstacle());
            Near(sweep.EntryFraction.Value,.35,"moving body's rotated short extent along travel");
            Near(sweep.ExitFraction.Value,.65,"moving body's rotated short exit extent");
        }
        private static void PositiveMargin()
        {
            var clear=PlanarBodySweep.Inspect(Moving(-.01,.0045),Moving(.01,.0045),Obstacle());
            var reserved=PlanarBodySweep.Inspect(Moving(-.01,.0045),Moving(.01,.0045),Obstacle(),.001);
            Check(!clear.Intersects&&reserved.Intersects,"explicit sweep reserve closes small lateral gap");
            Check(!reserved.StartsInContact&&!reserved.EndsInContact,"reserve path collision distinct from endpoint contact");
        }
        private static void Interpolation()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01,-.02,-.03,.2),Moving(.03,.02,.01,.2),Obstacle());
            var start=sweep.CentreAt(0);
            var middle=sweep.CentreAt(.5);
            var finish=sweep.CentreAt(1);
            Near(start.X,-.01,"sweep start interpolation");
            Near(middle.X,.01,"sweep middle x");
            Near(middle.Y,0,"sweep middle y");
            Near(middle.Z,-.01,"sweep middle z");
            Near(finish.X,.03,"sweep finish interpolation");
            Near(middle.RotationRadians,.2,"interpolation keeps fixed angle");
        }
        private static void EndpointContact()
        {
            var sweep=PlanarBodySweep.Inspect(Moving(-.01),Moving(-.003),Obstacle());
            Check(sweep.Intersects&&sweep.EndsInContact,"touch at gesture endpoint counts as contact");
            Near(sweep.ExitFraction.Value,1,"endpoint contact clipped to one");
        }
        private static void RotationRefused()
        {
            Reject(()=>PlanarBodySweep.Inspect(Moving(-.01),Moving(.01,angle:.1),Obstacle()),"rotational path cannot masquerade as translation");
            var wrapped=PlanarBodySweep.Inspect(Moving(-.01),Moving(.01,angle:2*Math.PI),Obstacle());
            Check(wrapped.Intersects,"equivalent represented full turn orientation accepted as same rigid endpoint basis");
        }
        private static void ShapeChangeRefused()
        {
            var changed=new PlanarBodyBox(.01,0,0,.002,.001,.001,0,"moving");
            Reject(()=>PlanarBodySweep.Inspect(Moving(-.01),changed,Obstacle()),"sweep cannot silently resize original package");
            changed=new PlanarBodyBox(.01,0,0,.001,.002,.001,0,"moving");
            Reject(()=>PlanarBodySweep.Inspect(Moving(-.01),changed,Obstacle()),"sweep cannot silently resize width");
        }
        private static void RoleChangeRefused()
        {
            var changed=new PlanarBodyBox(.01,0,0,.001,.001,.001,0,"different-solid");
            Reject(()=>PlanarBodySweep.Inspect(Moving(-.01),changed,Obstacle()),"sweep cannot substitute a different physical solid at finish");
        }
        private static void InvalidArguments()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PlanarBodySweep.Inspect(null,Moving(0),Obstacle()),"null sweep start");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PlanarBodySweep.Inspect(Moving(0),null,Obstacle()),"null sweep finish");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PlanarBodySweep.Inspect(Moving(0),Moving(0),null),"null sweep obstacle");
            Reject(()=>PlanarBodySweep.Inspect(Moving(0),Moving(0),Obstacle(),-.001),"negative sweep margin");
            Reject(()=>PlanarBodySweep.Inspect(Moving(0),Moving(0),Obstacle(),.021),"oversize sweep margin");
            Reject(()=>PlanarBodySweep.Inspect(Moving(0),Moving(0),Obstacle(),double.NaN),"nonfinite sweep margin");
            var sweep=PlanarBodySweep.Inspect(Moving(0),Moving(0),Obstacle());
            Reject(()=>sweep.CentreAt(-.01),"negative sweep interpolation");
            Reject(()=>sweep.CentreAt(1.01),"beyond-end sweep interpolation");
            Reject(()=>sweep.CentreAt(double.NaN),"nonfinite sweep interpolation");
        }
        private static void Guard()
        {
            var conflict=PlanarBodySweep.Inspect(Moving(-.01),Moving(.01),Obstacle());
            Reject(()=>conflict.RequireClear(),"continuous collision cannot pass sweep guard");
            PlanarBodySweep.Inspect(Moving(-.01,.01),Moving(.01,.01),Obstacle()).RequireClear();
        }
        private static void Scope()
        {
            string text=PlanarBodySweep.Inspect(Moving(-.01),Moving(.01),Obstacle()).Describe();
            Check(text.Contains("Continuous translation"),"sweep report identifies supported motion");
            Check(text.Contains("No rotation"),"sweep report excludes unsupported motion");
            Check(text.Contains("safety"),"sweep report no mechanical certification claim");
        }
    }
}
