using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathPickRepairTests
    {
        public static void Run()
        {
            PickInsertPublish();
            PickReplacePublish();
            AmbiguousPickRequiresCallerDecision();
            StalePickDraftCannotPublish();
            ModeChoiceIsExplicit();
            PickDoesNotInferNet();
        }
        private static void PickInsertPublish()
        {
            var source=Poly(P(0,.1,0));
            var pick=WirePathPicking.Leg(Inspect(Route(source)),P(.05,.05,0),.001);
            Check(pick!=null&&!pick.Ambiguous,"repair workflow owns unique authored leg insertion target");
            var draft=Draft(source,WirePathEdit.Insert(pick.InsertionIndex,pick.Closest));
            var plan=draft.Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Point(Route(workspace.Current).ControlPoints[1],P(.05,.05,0),"picked insertion publishes exact captured segment point");
            Check(journal.UndoCount==1,"picked insertion creates one reversible document operation");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"picked insertion Undo restores original polygon");
        }
        private static void PickReplacePublish()
        {
            var source=Controls(P(-.03),P(.03));
            var pick=WirePathPicking.Control(Route(source),P(.029),.003);
            Check(pick.Index==1&&!pick.Ambiguous,"repair workflow owns unique control target");
            var next=Draft(source,WirePathEdit.Replace(pick.Index,P(.04,.05,.02))).Candidate();
            Point(Route(next).ControlPoints[0],P(-.03),"nearest control replacement preserves unselected preceding control");
            Point(Route(next).ControlPoints[1],P(.04,.05,.02),"nearest control replacement updates selected control");
            Identity(Route(source),Route(next));
            Sections(source,next);
        }
        private static void AmbiguousPickRequiresCallerDecision()
        {
            var source=Controls(P(-.02,0,0),P(.02,0,0));
            var pick=WirePathPicking.Control(Route(source),P(0,0,0),.03);
            Check(pick.Ambiguous,"repair selection at midpoint explicitly reports ambiguity");
            Check(pick.Index==0,"ambiguous repair exposes deterministic suggested index, not hidden mutation");
            Check(Route(source).ControlPoints.Count==2,"ambiguous repair query does not delete or merge alternatives");
            Point(Route(source).ControlPoints[1],P(.02,0,0),"ambiguous repair query leaves alternative target untouched");
        }
        private static void StalePickDraftCannotPublish()
        {
            var source=Poly(P(0,.1,0));
            var pick=WirePathPicking.Leg(Inspect(Route(source)),P(.05,.05,0),.001);
            var draft=Draft(source,WirePathEdit.Insert(pick.InsertionIndex,pick.Closest));
            source.WireRoutes.Set(Route(source).WithControlPoints(new[] {P(0,.2,0)}));
            Bad(()=>draft.Authorize(source),"picked insertion draft cannot publish against newer polygon");
            Check(Route(source).ControlPoints.Count==1,"stale picked insertion does not add point to newer path");
            Point(Route(source).ControlPoints[0],P(0,.2,0),"stale picked insertion preserves newer authored corner");
        }
        private static void ModeChoiceIsExplicit()
        {
            var source=Source();
            Bad(()=>WirePathPicking.Leg(Inspect(Route(source)),P(),.02),"smooth source leg insertion cannot silently assume control polygon is rendered curve");
            var converted=Draft(source,WirePathEdit.Mode(WireRoutingMode.Polyline)).Candidate();
            var pick=WirePathPicking.Leg(Inspect(Route(converted)),P(0,.02,.01),.001);
            Check(pick!=null,"explicit mode conversion enables authored-polygon leg picking");
            Check(Route(source).Mode==WireRoutingMode.SmoothCurve,"mode conversion preparation does not change authoritative source");
            Identity(Route(source),Route(converted));
        }
        private static void PickDoesNotInferNet()
        {
            var source=Poly(P(0,.1,0));
            var next=Draft(source,WirePathEdit.Insert(0,P(0,0,0))).Candidate();
            Sections(source,next);
            Check(next.Graph.Components.Count==source.Graph.Components.Count,"crossing-like inserted control never becomes electrical junction component");
            Identity(Route(source),Route(next));
            Check(next.WireRoutes.Count==1,"picked route repair does not create parallel synthetic circuit connection");
        }
    }
}
