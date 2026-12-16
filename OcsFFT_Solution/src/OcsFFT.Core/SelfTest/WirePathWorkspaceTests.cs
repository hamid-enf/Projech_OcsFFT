using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathWorkspaceTests
    {
        public static void Run()
        {
            InclusiveBounds();
            OutsideCoordinates();
            TranslationAllOrNothing();
            ImportedOutsideRepair();
            PointBudget();
            DuplicateControlsRetained();
            InvalidAppearance();
            EmptyTranslation();
        }
        private static void InclusiveBounds()
        {
            var source=Source();
            foreach(var point in new[] {P(.5,.5,.5),P(-.5,-.5,-.5),P(.5,0,0),P(0,-.5,0),P(0,0,.5)})
            {
                var next=Draft(source,WirePathEdit.Append(point)).Candidate();
                Point(Route(next).ControlPoints[2],point,"workspace boundary authored control accepted exactly");
                Check(Route(next).ControlPoints.Count==3,"inclusive boundary appends one control");
                Identity(Route(source),Route(next));
            }
            Check(Route(source).ControlPoints.Count==2,"inclusive boundary preparation remains source read-only");
        }
        private static void OutsideCoordinates()
        {
            var source=Source();
            string before=source.ToJson();
            foreach(var point in new[] {P(.5000001,0,0),P(-.5000001,0,0),P(0,.5000001,0),P(0,-.5000001,0),P(0,0,.5000001),P(0,0,-.5000001)})
            {
                Bad(()=>Draft(source,WirePathEdit.Append(point)),"out-of-domain append refused on every signed axis");
                Bad(()=>Draft(source,WirePathEdit.Insert(0,point)),"out-of-domain insertion refused");
                Bad(()=>Draft(source,WirePathEdit.Replace(0,point)),"out-of-domain replacement refused");
                Check(source.ToJson()==before,"bounds refusal does not change route or other document content");
            }
        }
        private static void TranslationAllOrNothing()
        {
            var source=Controls(P(-.2,0,0),P(.49,0,0));
            string before=source.ToJson();
            Bad(()=>Draft(source,WirePathEdit.Translate(.02,0,0)),"translation refuses when later control crosses workspace boundary");
            Check(source.ToJson()==before,"late translated control failure does not move preceding valid control");
            Point(Route(source).ControlPoints[0],P(-.2,0,0),"early translated point was not published");
            Point(Route(source).ControlPoints[1],P(.49,0,0),"late failed point remains original");
            var next=Draft(source,WirePathEdit.Translate(-.01,0,0)).Candidate();
            Point(Route(next).ControlPoints[0],P(-.21,0,0),"valid full translation moves early point");
            Point(Route(next).ControlPoints[1],P(.48,0,0),"valid full translation moves late point");
        }
        private static void ImportedOutsideRepair()
        {
            var source=Controls(P(.8,0,0),P());
            var replacement=Draft(source,WirePathEdit.Replace(0,P(.4,0,0))).Candidate();
            Point(Route(replacement).ControlPoints[0],P(.4,0,0),"outside imported point can be explicitly repaired");
            var removed=Draft(source,WirePathEdit.Remove(0)).Candidate();
            Check(Route(removed).ControlPoints.Count==1,"outside imported point can be explicitly removed");
            var cleared=Draft(source,WirePathEdit.Clear()).Candidate();
            Check(Route(cleared).ControlPoints.Count==0,"outside imported path can be explicitly cleared");
            var appearance=Draft(source,WirePathEdit.Appearance(0xFF123456u,.0005)).Candidate();
            Point(Route(appearance).ControlPoints[0],P(.8,0,0),"appearance edit does not silently clamp imported out-of-domain geometry");
            Check(Route(source).ControlPoints[0].X==.8,"repair preparation does not alter imported source");
        }
        private static void PointBudget()
        {
            var controls=new List<WireRoutePoint>();
            for(int i=0;i<WireRoute.MaximumControlPoints;i++) controls.Add(P(i*.001));
            var source=Controls(controls.ToArray());
            Bad(()=>Draft(source,WirePathEdit.Append(P())),"append beyond persisted control budget refused");
            Bad(()=>Draft(source,WirePathEdit.Insert(0,P())),"insert beyond persisted control budget refused");
            var replaced=Draft(source,WirePathEdit.Replace(63,P(.1))).Candidate();
            Check(Route(replaced).ControlPoints.Count==64,"replace at maximum count remains supported");
            var removed=Draft(source,WirePathEdit.Remove(63)).Candidate();
            Check(Route(removed).ControlPoints.Count==63,"remove at maximum count makes space");
            Check(Route(Draft(removed,WirePathEdit.Append(P())).Candidate()).ControlPoints.Count==64,"append can refill available last slot");
        }
        private static void DuplicateControlsRetained()
        {
            var source=Controls(P());
            var next=Draft(source,WirePathEdit.Append(P())).Candidate();
            Check(Route(next).ControlPoints.Count==2,"editor never silently deduplicates intentionally authored points");
            Check(Route(next).ControlPoints[0].Equals(Route(next).ControlPoints[1]),"exact repeated control remains explicit for diagnostics");
            Check(Inspect(Route(next)).Findings.Count>0,"diagnostics disclose duplicate leg without rewriting route");
            Identity(Route(source),Route(next));
        }
        private static void InvalidAppearance()
        {
            var source=Source();
            foreach(double radius in new[] {double.NaN,double.PositiveInfinity,-.001,0,.000099,.002501})
                Bad(()=>Draft(source,WirePathEdit.Appearance(0xFFFFFFFFu,radius)),"invalid radius cannot become document candidate");
            Bad(()=>Draft(source,WirePathEdit.Appearance(0x00123456u,.0004)),"fully transparent authored route refused");
            Bad(()=>Draft(source,WirePathEdit.Mode((WireRoutingMode)99)),"unknown route mode refused");
            Check(Route(source).ColorArgb!=0x00123456u,"invalid colour request leaves source appearance");
        }
        private static void EmptyTranslation()
        {
            var source=Controls();
            var draft=Draft(source,WirePathEdit.Translate(.1,.2,.3));
            Check(!draft.ChangesDocument,"translating zero controls never moves actual endpoint pins");
            Same(draft.Candidate(),source,"empty translation retains exact route and document");
            var reverse=Draft(source,WirePathEdit.ReverseControls());
            Check(!reverse.ChangesDocument,"reversing zero controls is exact no-op");
            var single=Controls(P());
            Check(!Draft(single,WirePathEdit.ReverseControls()).ChangesDocument,"reversing single control is exact no-op");
        }
    }
}
