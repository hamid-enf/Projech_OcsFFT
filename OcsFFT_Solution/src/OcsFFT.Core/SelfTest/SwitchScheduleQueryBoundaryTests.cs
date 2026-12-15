using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchScheduleQueryBoundaryTests
    {
        public static void Run()
        {
            ExactGeometryEndpoints();
            Rest();
            FirstEdge();
            FinalEdge();
            FiniteSamples();
            PoleSupport();
            RouteSupport();
            MotionEndpoints();
            MotionMidpoint();
            MotionMonotonic();
            MotionAfterEnd();
            TransferGap();
            TransferOverlap();
            MultiplePoles();
            BounceParity();
            ClockOrder();
            NoOpHorizon();
            SamplesReadOnly();
            EventBudget();
            GeometryBinding();
            GeometryClock();
            GeometryPositions();
        }
        private static void ExactGeometryEndpoints()
        {
            var a=Assembly();
            var p=new SwitchActuationPlan(a.Electrical,a.Bounce,new[] {Command(0,1)});
            var first=new SwitchGeometrySnapshot(a.Physical,p,0);
            var last=new SwitchGeometrySnapshot(a.Physical,p,p.EndSeconds,true);
            Check(first.Actuators[0].NormalizedPosition==0,"initial geometry normalized rest explicit");
            Check(last.Actuators[0].NormalizedPosition==1,"final geometry normalized selection explicit");
            Check(first.Contacts.Count==last.Contacts.Count,"motion cannot add physical contacts");
            Check(first.Contacts.Select(c=>c.RouteId).SequenceEqual(last.Contacts.Select(c=>c.RouteId)),"motion cannot reassign physical route identities");
            Check(last.Contacts.Count(c=>c.Closed)==1,"settled two-throw geometry has exactly one closed contact");
            Check(first.Contacts.Count(c=>c.Closed)==1,"rest two-throw geometry has exactly one closed contact");
        }
        private static void Rest()
        {
            var p=Plan();
            Check(p.PositionAt(0,0)==0,"initial actuator position explicit rest");
            foreach(var route in p.Model.Routes) Check(p.ClosedAt(route.Id,0)==route.ClosedAt(0),"initial contact state follows retained route topology");
        }
        private static void FirstEdge()
        {
            var p=Plan();
            var e=p.Edges.First();
            Check(p.ClosedAt(e.RouteId,e.Seconds,true)==e.ClosedAfter,"right-sided first edge adopts new state");
            Check(p.ClosedAt(e.RouteId,e.Seconds,false)!=e.ClosedAfter,"left-sided first edge retains previous state");
        }
        private static void FinalEdge()
        {
            var p=Plan();
            var e=p.Edges.Last();
            Check(p.ClosedAt(e.RouteId,e.Seconds,true)==e.ClosedAfter,"right-sided final edge adopts new state");
            Check(p.ClosedAt(e.RouteId,p.EndSeconds+.01)==e.ClosedAfter,"settled state retained after complete schedule");
        }
        private static void FiniteSamples()
        {
            var p=Plan();
            Reject(()=>p.PositionAt(0,-double.Epsilon),"negative subnormal sample refused");
            Reject(()=>p.PositionAt(0,double.NaN),"NaN mechanical sample refused");
            Reject(()=>p.ClosedAt(p.Model.Routes[0].Id,double.PositiveInfinity),"infinite contact sample refused");
            Reject(()=>p.PositionAt(0,1000001),"mechanical sample beyond supported clock refused");
            Check(p.PositionAt(0,1000000)==0,"maximum supported sample returns final rest");
        }
        private static void PoleSupport()
        {
            var p=Plan();
            Reject(()=>p.PositionAt(-1,0),"negative pole query refused");
            Reject(()=>p.PositionAt(1,0),"missing second pole query refused");
            Check(p.PositionAt(0,0)==0,"actual pole remains queryable after refusal");
        }
        private static void RouteSupport()
        {
            var p=Plan();
            Reject(()=>p.ClosedAt(null,0),"null route identity refused");
            Reject(()=>p.ClosedAt("missing",0),"unknown route identity refused");
            Check(p.Model.Routes.Count==2,"bad query cannot synthesize contact route");
        }
        private static void MotionEndpoints()
        {
            var p=Plan();
            var m=p.Motions.First();
            Near(p.PositionAt(0,m.StartSeconds),m.FromPosition,"motion starts exactly at preceding position");
            Near(p.PositionAt(0,m.EndSeconds),m.ToPosition,"motion ends exactly at commanded position");
        }
        private static void MotionMidpoint()
        {
            var p=Plan();
            var m=p.Motions.First();
            double mid=(m.StartSeconds+m.EndSeconds)/2;
            Near(p.PositionAt(0,mid),.5,"existing cubic blend passes through midpoint");
            Check(p.PositionAt(0,mid)>0&&p.PositionAt(0,mid)<1,"intermediate geometry remains inside commanded interval");
        }
        private static void MotionMonotonic()
        {
            var p=Plan();
            var m=p.Motions.First();
            double first=p.PositionAt(0,m.StartSeconds+(m.EndSeconds-m.StartSeconds)*.25);
            double last=p.PositionAt(0,m.StartSeconds+(m.EndSeconds-m.StartSeconds)*.75);
            Check(first<last,"prescribed departing motion monotonic");
            Check(first>=0&&last<=1,"prescribed motion does not overshoot hard endpoint positions");
        }
        private static void MotionAfterEnd()
        {
            var p=Plan();
            Check(p.PositionAt(0,p.EndSeconds)==0,"returning schedule reaches final rest");
            Check(p.PositionAt(0,p.EndSeconds+.01)==0,"settled geometry persists after schedule");
        }
        private static void TransferGap()
        {
            var a=SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle,transfer:ContactTransfer.BreakBeforeMake);
            var p=new SwitchActuationPlan(a.Electrical,new SwitchBouncePattern(Array.Empty<double>()),new[] {Command(0,1)});
            double t=.02+a.Electrical["operateDelay"].Typ+a.Electrical["transferSeconds"].Typ/2;
            Check(p.Model.Routes.All(r=>!p.ClosedAt(r.Id,t,true)),"BBM retains finite all-open transfer interval");
        }
        private static void TransferOverlap()
        {
            var a=SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle,transfer:ContactTransfer.MakeBeforeBreak);
            var p=new SwitchActuationPlan(a.Electrical,new SwitchBouncePattern(Array.Empty<double>()),new[] {Command(0,1)});
            double t=.02+a.Electrical["operateDelay"].Typ+a.Electrical["transferSeconds"].Typ/2;
            Check(p.Model.Routes.All(r=>p.ClosedAt(r.Id,t,true)),"MBM retains explicit two-throw overlap interval");
        }
        private static void MultiplePoles()
        {
            var a=Assembly(poles:2);
            var p=new SwitchActuationPlan(a.Electrical,a.Bounce,new[] {Command(0,1)});
            Check(p.Motions.Count==2,"gang command records separate motion interval per pole");
            Near(p.PositionAt(0,p.EndSeconds),p.PositionAt(1,p.EndSeconds),"gang poles share prescribed target without merging terminal topology");
            Check(p.Model.TerminalIds.Count==6,"two poles retain six independent terminals");
        }
        private static void BounceParity()
        {
            var m=Model();
            var p=Plan(m,new[] {Command(0,1)},new SwitchBouncePattern(new[] {.5}));
            Check(p.Edges.Count(e=>e.IsBounce)==4,"odd bounce count adds final restoring edge for each changing route");
            Check(p.Model.Routes.All(r=>p.ClosedAt(r.Id,p.EndSeconds,true)==r.ClosedAt(1)),"odd bounce settles to commanded topology");
        }
        private static void ClockOrder()
        {
            var p=Plan(bounce:new SwitchBouncePattern(new[] {.1,.3,.7}));
            Check(p.Edges.Select(e=>e.Seconds).SequenceEqual(p.Edges.Select(e=>e.Seconds).OrderBy(t=>t)),"derived contact edges globally ordered by physical time");
            Check(p.Edges.All(e=>double.IsFinite(e.Seconds)),"all derived edge clocks finite");
            Check(p.EndSeconds>=p.Edges.Last().Seconds,"horizon includes final edge");
        }
        private static void NoOpHorizon()
        {
            var c=Command(0,0);
            var p=Plan(commands:new[] {c});
            Check(p.EndSeconds==c.Seconds,"no-op command still contributes explicit plan horizon");
            Check(p.Edges.Count==0,"no-op horizon does not invent electrical transition");
        }
        private static void SamplesReadOnly()
        {
            var doc=Document();
            string before=doc.ToJson();
            foreach(var e in doc.Plan.Edges) doc.Plan.ClosedAt(e.RouteId,e.Seconds,true);
            foreach(var m in doc.Plan.Motions) doc.Plan.PositionAt(m.Pole,m.EndSeconds);
            Check(doc.ToJson()==before,"contact and geometry queries cannot mutate retained experiment");
        }
        private static void EventBudget()
        {
            var a=Assembly(poles:8);
            var bounce=new SwitchBouncePattern(Enumerable.Range(1,32).Select(i=>i/33.0));
            var commands=Enumerable.Range(0,20).Select(i=>Command(i,i%2));
            Reject(()=>new SwitchActuationPlan(a.Electrical,bounce,commands),"schedule beyond existing 4096 derived-edge budget refused");
            Check(a.Electrical.PoleCount==8,"event-budget refusal cannot shrink source topology");
        }
        private static void GeometryBinding()
        {
            var a=Assembly();
            var p=new SwitchActuationPlan(a.Electrical,a.Bounce,SwitchEducationalFactory.ExampleCommands(a.Electrical));
            var g=new SwitchGeometrySnapshot(a.Physical,p,0);
            Check(ReferenceEquals(g.Package,a.Physical),"geometry retains actual package authority");
            Check(ReferenceEquals(g.Plan,p),"geometry retains actual plan authority");
        }
        private static void GeometryClock()
        {
            var a=Assembly();
            var p=new SwitchActuationPlan(a.Electrical,a.Bounce,Array.Empty<SwitchActuationCommand>());
            Reject(()=>new SwitchGeometrySnapshot(a.Physical,p,double.NaN),"geometry rejects NaN sample time");
            Reject(()=>new SwitchGeometrySnapshot(a.Physical,p,-1),"geometry rejects negative sample time");
            Check(new SwitchGeometrySnapshot(a.Physical,p,0).Seconds==0,"geometry supports exact rest clock");
        }
        private static void GeometryPositions()
        {
            var a=Assembly();
            var p=new SwitchActuationPlan(a.Electrical,a.Bounce,new[] {Command(0,1)});
            var g=new SwitchGeometrySnapshot(a.Physical,p,p.EndSeconds);
            Check(g.Actuators.Count==1,"gang switch has one prescribed actuator");
            Check(g.Contacts.Count==a.Electrical.Routes.Count,"geometry keeps actual explicit contact-route inventory");
        }
    }
}
