using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchActionLifecycleBoundaryTests
    {
        public static void Run()
        {
            MomentaryPress();
            MomentaryRelease();
            MomentaryDuplicatePress();
            MomentaryWrongKind();
            MaintainedSelection();
            MaintainedRest();
            MaintainedWrongKind();
            MaintainedPole();
            BankIndependent();
            BankMissingPole();
            BankMissingPosition();
            BankWrongKind();
            PushLatchRelease();
            PushLatchSecondPress();
            PushLatchRepeatedPress();
            PushLatchWrongKind();
            EmergencyRelease();
            EmergencyReset();
            EmergencyWrongKind();
            MagneticPickup();
            MagneticHold();
            MagneticRelease();
            MagneticPolarity();
            MagneticWrongKind();
            EventSides();
            UnknownRoute();
            InvalidSamples();
            EmptyRest();
        }
        private static SwitchActuationCommand C(string id,double seconds,SwitchCommandKind kind,int position=0,int? pole=null,double field=0)
        {
            return new SwitchActuationCommand(id,seconds,kind,position,pole,field);
        }
        private static SwitchActuationPlan Make(SwitchEducationalAssembly a,params SwitchActuationCommand[] commands)
        {
            return new SwitchActuationPlan(a.Electrical,a.Bounce,commands);
        }
        private static void MomentaryPress()
        {
            var a=Assembly(SwitchPackageStyle.PushButton);
            var p=Make(a,C("press",.02,SwitchCommandKind.Press));
            Check(p.PositionAt(0,0)==0,"momentary initially at retained rest");
            Check(p.PositionAt(0,p.EndSeconds)==1,"momentary press reaches other position");
            Check(p.Receipts.Single().ChangesPosition,"momentary press actual motion accounted");
            Check(p.ClosedAt(a.Electrical.Routes[0].Id,p.EndSeconds,true),"NO momentary closes after press settles");
        }
        private static void MomentaryRelease()
        {
            var a=Assembly(SwitchPackageStyle.PushButton);
            var p=Make(a,C("press",.02,SwitchCommandKind.Press),C("release",.08,SwitchCommandKind.Release));
            Check(p.PositionAt(0,p.EndSeconds)==0,"momentary release returns to retained rest");
            Check(!p.ClosedAt(a.Electrical.Routes[0].Id,p.EndSeconds,true),"NO momentary opens after release");
            Check(p.Motions.Count==2,"momentary press/release two actual motions");
        }
        private static void MomentaryDuplicatePress()
        {
            var a=Assembly(SwitchPackageStyle.PushButton);
            var p=Make(a,C("press",.02,SwitchCommandKind.Press),C("hold",.08,SwitchCommandKind.Press));
            Check(p.Receipts.Count==2,"repeated momentary press retained as command");
            Check(!p.Receipts.Last().ChangesPosition,"repeated press no hidden toggle");
            Check(p.Motions.Count==1,"repeated press cannot invent second motion");
        }
        private static void MomentaryWrongKind()
        {
            var a=Assembly(SwitchPackageStyle.PushButton);
            Reject(()=>Make(a,C("select",.02,SwitchCommandKind.Select,1)),"momentary cannot consume selector command");
            Reject(()=>Make(a,C("reset",.02,SwitchCommandKind.Reset)),"momentary has no emergency reset action");
        }
        private static void MaintainedSelection()
        {
            var a=Assembly(SwitchPackageStyle.Rotary,positions:3);
            var p=Make(a,C("select",.02,SwitchCommandKind.Select,2));
            Check(p.PositionAt(0,p.EndSeconds)==2,"maintained selector reaches explicit third position");
            Check(p.ClosedAt(a.Electrical.Routes.Single(r=>r.Throw==2).Id,p.EndSeconds,true),"selected throw closes");
            Check(!p.ClosedAt(a.Electrical.Routes.Single(r=>r.Throw==0).Id,p.EndSeconds,true),"rest throw opens");
        }
        private static void MaintainedRest()
        {
            var a=Assembly();
            var p=Make(a,C("select",.02,SwitchCommandKind.Select,1),C("rest",.08,SwitchCommandKind.Select,0));
            Check(p.PositionAt(0,p.EndSeconds)==0,"maintained rest explicit rather than implicit release");
            Check(p.Receipts.All(r=>r.ChangesPosition),"selector departure and return both accounted");
        }
        private static void MaintainedWrongKind()
        {
            var a=Assembly();
            Reject(()=>Make(a,C("press",.02,SwitchCommandKind.Press)),"maintained selector cannot infer target from press");
            Reject(()=>Make(a,C("release",.02,SwitchCommandKind.Release)),"maintained selector does not spring return on release");
        }
        private static void MaintainedPole()
        {
            var a=Assembly(poles:2);
            Reject(()=>Make(a,C("select",.02,SwitchCommandKind.Select,1,0)),"maintained gang cannot pretend independent pole selection");
            var p=Make(a,C("all",.02,SwitchCommandKind.Select,1));
            Check(p.PositionAt(0,p.EndSeconds)==1&&p.PositionAt(1,p.EndSeconds)==1,"maintained gang moves both retained poles");
        }
        private static void BankIndependent()
        {
            var a=Assembly(SwitchPackageStyle.DipBank,poles:2);
            var p=Make(a,C("pole1",.02,SwitchCommandKind.Select,1,1));
            Check(p.PositionAt(0,p.EndSeconds)==0,"bank leaves uncommanded pole at rest");
            Check(p.PositionAt(1,p.EndSeconds)==1,"bank changes only explicit pole");
            Check(p.Motions.Single().Pole==1,"bank motion attributed to actual selected pole");
        }
        private static void BankMissingPole()
        {
            var a=Assembly(SwitchPackageStyle.DipBank,poles:2);
            Reject(()=>Make(a,C("missing",.02,SwitchCommandKind.Select,1)),"independent bank requires explicit pole");
            Reject(()=>Make(a,C("unknown",.02,SwitchCommandKind.Select,1,2)),"bank rejects missing third pole");
        }
        private static void BankMissingPosition()
        {
            var a=Assembly(SwitchPackageStyle.DipBank,poles:2);
            Reject(()=>Make(a,C("unknown",.02,SwitchCommandKind.Select,2,0)),"two-position bank cannot select third position");
            Check(a.Electrical.PositionCount==2,"invalid bank command cannot expand topology");
        }
        private static void BankWrongKind()
        {
            var a=Assembly(SwitchPackageStyle.DipBank);
            Reject(()=>Make(a,C("press",.02,SwitchCommandKind.Press)),"bank cannot infer pole from press");
            Reject(()=>Make(a,C("field",.02,SwitchCommandKind.MagneticField,field:.01)),"bank cannot gain magnetic actuation");
        }
        private static void PushLatchRelease()
        {
            var a=Assembly(SwitchPackageStyle.PushButton,action:ContactSwitchAction.PushLatch);
            var p=Make(a,C("press",.02,SwitchCommandKind.Press),C("release",.08,SwitchCommandKind.Release));
            Check(p.PositionAt(0,p.EndSeconds)==1,"push-latch release does not reset target");
            Check(!p.Receipts.Last().ChangesPosition,"push-latch release explicitly no motion");
            Check(p.Motions.Count==1,"push-latch release cannot invent return motion");
        }
        private static void PushLatchSecondPress()
        {
            var a=Assembly(SwitchPackageStyle.PushButton,action:ContactSwitchAction.PushLatch);
            var p=Make(a,C("press",.02,SwitchCommandKind.Press),C("release",.08,SwitchCommandKind.Release),C("again",.12,SwitchCommandKind.Press));
            Check(p.PositionAt(0,p.EndSeconds)==0,"new push-latch press toggles back to rest");
            Check(p.Motions.Count==2,"two distinct press edges produce two motions");
        }
        private static void PushLatchRepeatedPress()
        {
            var a=Assembly(SwitchPackageStyle.PushButton,action:ContactSwitchAction.PushLatch);
            var p=Make(a,C("press",.02,SwitchCommandKind.Press),C("held",.08,SwitchCommandKind.Press));
            Check(p.PositionAt(0,p.EndSeconds)==1,"held press cannot repeatedly toggle latch");
            Check(!p.Receipts.Last().ChangesPosition,"held press receipt records no change");
        }
        private static void PushLatchWrongKind()
        {
            var a=Assembly(SwitchPackageStyle.PushButton,action:ContactSwitchAction.PushLatch);
            Reject(()=>Make(a,C("reset",.02,SwitchCommandKind.Reset)),"push latch does not silently become emergency reset latch");
        }
        private static void EmergencyRelease()
        {
            var a=Assembly(SwitchPackageStyle.PushButton,action:ContactSwitchAction.EmergencyLatch);
            var p=Make(a,C("stop",.02,SwitchCommandKind.Press),C("release",.08,SwitchCommandKind.Release));
            Check(p.PositionAt(0,p.EndSeconds)==1,"emergency latch retains actuated state after release");
            Check(!p.Receipts.Last().ChangesPosition,"emergency release cannot reset contacts");
            Check(p.Receipts.Last().Interpretation.Contains("not a safety-certified"),"emergency interpretation retains safety limitation");
        }
        private static void EmergencyReset()
        {
            var a=Assembly(SwitchPackageStyle.PushButton,action:ContactSwitchAction.EmergencyLatch);
            var p=Make(a,C("stop",.02,SwitchCommandKind.Press),C("reset",.08,SwitchCommandKind.Reset));
            Check(p.PositionAt(0,p.EndSeconds)==0,"explicit emergency reset returns to rest");
            Check(p.Receipts.Last().ChangesPosition,"actual reset motion accounted");
        }
        private static void EmergencyWrongKind()
        {
            var a=Assembly(SwitchPackageStyle.PushButton,action:ContactSwitchAction.EmergencyLatch);
            Reject(()=>Make(a,C("select",.02,SwitchCommandKind.Select,1)),"emergency latch cannot bypass action semantics with selector");
        }
        private static void MagneticPickup()
        {
            var a=Assembly(SwitchPackageStyle.GlassReed);
            var p=Make(a,C("field",.02,SwitchCommandKind.MagneticField,field:a.Electrical["fieldOperateTesla"].Typ));
            Check(p.PositionAt(0,p.EndSeconds)==1,"field exactly at operate threshold actuates");
            Check(p.Receipts.Single().ChangesPosition,"field pickup motion accounted");
        }
        private static void MagneticHold()
        {
            var a=Assembly(SwitchPackageStyle.GlassReed);
            double operate=a.Electrical["fieldOperateTesla"].Typ,release=a.Electrical["fieldReleaseTesla"].Typ;
            var p=Make(a,C("pickup",.02,SwitchCommandKind.MagneticField,field:operate),C("hold",.08,SwitchCommandKind.MagneticField,field:(operate+release)/2));
            Check(p.PositionAt(0,p.EndSeconds)==1,"field in hysteresis interval retains active history");
            Check(!p.Receipts.Last().ChangesPosition,"hysteresis hold cannot invent motion");
        }
        private static void MagneticRelease()
        {
            var a=Assembly(SwitchPackageStyle.GlassReed);
            var p=Make(a,C("pickup",.02,SwitchCommandKind.MagneticField,field:.01),C("release",.08,SwitchCommandKind.MagneticField,field:a.Electrical["fieldReleaseTesla"].Typ));
            Check(p.PositionAt(0,p.EndSeconds)==0,"field exactly at release threshold returns to rest");
        }
        private static void MagneticPolarity()
        {
            var a=Assembly(SwitchPackageStyle.GlassReed);
            var p=Make(a,C("negative",.02,SwitchCommandKind.MagneticField,field:-.01));
            Check(p.PositionAt(0,p.EndSeconds)==1,"existing uniform magnitude law accepts either field polarity");
            Check(p.Receipts.Single().Interpretation.Contains("no magnet geometry"),"field interpretation does not claim extracted magnet geometry");
        }
        private static void MagneticWrongKind()
        {
            var a=Assembly(SwitchPackageStyle.GlassReed);
            Reject(()=>Make(a,C("press",.02,SwitchCommandKind.Press)),"reed cannot silently become push-button");
        }
        private static void EventSides()
        {
            var p=Plan();
            var edge=p.Edges.First();
            Check(p.ClosedAt(edge.RouteId,edge.Seconds,true)==edge.ClosedAfter,"right-sided exact event includes transition");
            Check(p.ClosedAt(edge.RouteId,edge.Seconds,false)!=edge.ClosedAfter,"left-sided exact event retains preceding state");
        }
        private static void UnknownRoute()
        {
            var p=Plan();
            Reject(()=>p.ClosedAt("missing",0),"missing route cannot fall back to first contact");
            Reject(()=>p.PositionAt(1,0),"missing pole cannot fall back to first actuator");
        }
        private static void InvalidSamples()
        {
            var p=Plan();
            Reject(()=>p.PositionAt(0,double.NaN),"NaN motion sample refused");
            Reject(()=>p.ClosedAt(p.Model.Routes[0].Id,-1),"negative contact sample refused");
            Reject(()=>p.PositionAt(0,double.PositiveInfinity),"infinite motion sample refused");
        }
        private static void EmptyRest()
        {
            var p=Plan(commands:Array.Empty<SwitchActuationCommand>());
            Check(p.PositionAt(0,1)==p.Model.RestPosition,"empty plan retains explicit rest indefinitely within support");
            foreach(var route in p.Model.Routes)
                Check(p.ClosedAt(route.Id,1)==route.ClosedAt(p.Model.RestPosition),"empty plan contact state derives only from retained rest topology");
        }
    }
}
