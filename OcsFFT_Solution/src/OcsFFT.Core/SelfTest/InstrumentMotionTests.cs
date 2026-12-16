using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentMotionTests
    {
        public static void Run()
        {
            MoveEachBody();
            NudgeEachBody();
            RotateEachBody();
            NoOpPlans();
            EndpointsArePrivate();
            CanonicalRoundTrip();
            ReverseMovement();
            MoveThenRotate();
            RotateThenMove();
        }
        private static void MoveEachBody()
        {
            foreach(string id in Instruments)
            {
                var source=Source();
                var saved=ProjectPhysicalEdits.Copy(source);
                double x=source.InstrumentLayout.X(id);
                var plan=BenchInstrumentMotion.MoveTo(source,id,x,.4);
                Check(plan.ChangesDocument,"body move creates document change for "+id);
                Check(plan.MatchesBefore(source),"move binds exact original for "+id);
                Check(!plan.MatchesAfter(source),"move is not already published for "+id);
                Near(plan.After().InstrumentLayout.X(id),x,"move retains requested X for "+id);
                Near(plan.After().InstrumentLayout.Y(id),.4,"move retains requested Y for "+id);
                Near(plan.After().InstrumentLayout.Angle(id),0,"translation does not rotate "+id);
                Same(source,saved,"plan does not mutate source for "+id);
                OnlyLayout(plan,"move "+id);
            }
        }
        private static void NudgeEachBody()
        {
            foreach(string id in Instruments)
            {
                var source=Source();
                double x=source.InstrumentLayout.X(id);
                double y=source.InstrumentLayout.Y(id);
                var plan=BenchInstrumentMotion.Nudge(source,id,.01,.02);
                Near(plan.After().InstrumentLayout.X(id),x+.01,"nudge uses relative X for "+id);
                Near(plan.After().InstrumentLayout.Y(id),y+.02,"nudge uses relative Y for "+id);
                Near(source.InstrumentLayout.X(id),x,"nudge preserves source X for "+id);
                Near(source.InstrumentLayout.Y(id),y,"nudge preserves source Y for "+id);
                OnlyLayout(plan,"nudge "+id);
            }
        }
        private static void RotateEachBody()
        {
            foreach(string id in Instruments)
            foreach(double turn in new[] {-360d,-270d,-180d,-90d,0d,90d,180d,270d,360d})
            {
                var source=Source();
                var plan=BenchInstrumentMotion.Rotate(source,id,turn);
                double expected=((turn%360)+360)%360;
                Near(plan.After().InstrumentLayout.Angle(id),expected,"quarter-turn normalized for "+id);
                Near(plan.After().InstrumentLayout.X(id),source.InstrumentLayout.X(id),"rotation fixes body centre X for "+id);
                Near(plan.After().InstrumentLayout.Y(id),source.InstrumentLayout.Y(id),"rotation fixes body centre Y for "+id);
                Check(plan.ChangesDocument==(expected!=0),"whole-turn instrument no-op classification for "+id);
                Near(source.InstrumentLayout.Angle(id),0,"rotation plan never rotates source for "+id);
                OnlyLayout(plan,"rotation "+id);
            }
        }
        private static void NoOpPlans()
        {
            var source=Source();
            foreach(string id in Instruments)
            {
                var same=BenchInstrumentMotion.MoveTo(source,id,source.InstrumentLayout.X(id),source.InstrumentLayout.Y(id));
                Check(!same.ChangesDocument,"same body destination is canonical no-op");
                Same(same.Before(),same.After(),"same destination has equal publication endpoints");
                Check(!BenchInstrumentMotion.Nudge(source,id,0,0).ChangesDocument,"zero nudge is no-op");
                Check(!BenchInstrumentMotion.Rotate(source,id,360).ChangesDocument,"full positive turn is no-op");
                Check(!BenchInstrumentMotion.Rotate(source,id,-360).ChangesDocument,"full negative turn is no-op");
                Check(!BenchInstrumentMotion.Rotate(source,id,0).ChangesDocument,"zero turn is no-op");
            }
        }
        private static void EndpointsArePrivate()
        {
            var source=Source();
            var plan=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4);
            var before=plan.Before();
            var after=plan.After();
            Check(before.InstrumentLayout.TryPlace(Scope,-.145,.5),"exported before layout independently mutable");
            Check(after.InstrumentLayout.TryPlace(Scope,-.145,.5),"exported after layout independently mutable");
            Near(plan.Before().InstrumentLayout.Y(Scope),.132,"exported before mutation does not rewrite Undo endpoint");
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"exported after mutation does not rewrite accepted candidate");
            Near(source.InstrumentLayout.Y(Scope),.132,"endpoint mutation does not rewrite live source");
            source.Title="changed outside frozen plan";
            Check(!plan.MatchesBefore(source),"source alias cannot rewrite frozen original");
            Check(plan.Before().Title!="changed outside frozen plan","frozen metadata remains private");
        }
        private static void CanonicalRoundTrip()
        {
            var plan=BenchInstrumentMotion.MoveTo(Source(),Scope,-.145,.4);
            var candidate=plan.After();
            var loaded=LabProject.FromJson(candidate.ToJson());
            Check(loaded.Ok,"moved instrument candidate strictly reopens");
            Same(loaded.Project,candidate,"reopened instrument pose is canonical");
            Near(loaded.Project.InstrumentLayout.Y(Scope),.4,"saved instrument destination survives reopening");
            Check(loaded.Project.State!=null,"presentation movement preserves saved simulation snapshot");
        }
        private static void ReverseMovement()
        {
            var source=Source();
            var forward=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4);
            var backward=BenchInstrumentMotion.MoveTo(forward.After(),Scope,-.145,.132);
            Same(backward.After(),source,"explicit reverse body movement restores complete document");
            Same(forward.Before(),source,"reverse planning does not mutate previous Undo endpoint");
            Check(backward.MatchesBefore(forward.After()),"reverse movement binds exact moved source");
        }
        private static void MoveThenRotate()
        {
            var moved=BenchInstrumentMotion.MoveTo(Source(),Scope,-.145,.4).After();
            var plan=BenchInstrumentMotion.Rotate(moved,Scope,90);
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"rotation after movement retains new centre");
            Near(plan.After().InstrumentLayout.Angle(Scope),90,"rotation after movement applies quarter turn");
            Near(moved.InstrumentLayout.Angle(Scope),0,"rotation does not mutate previous result alias");
            OnlyLayout(plan,"move then rotate");
        }
        private static void RotateThenMove()
        {
            var rotated=BenchInstrumentMotion.Rotate(Source(),Scope,-90).After();
            var plan=BenchInstrumentMotion.MoveTo(rotated,Scope,-.145,.4);
            Near(plan.After().InstrumentLayout.Angle(Scope),270,"movement retains rotated body heading");
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"movement after rotation reaches requested destination");
            Near(rotated.InstrumentLayout.Y(Scope),.132,"movement does not mutate previous rotation result");
            OnlyLayout(plan,"rotate then move");
        }
    }
}
