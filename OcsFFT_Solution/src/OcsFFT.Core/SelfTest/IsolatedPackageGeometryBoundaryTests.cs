using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class IsolatedPackageGeometryBoundaryTests
    {
        public static void Run()
        {
            FamilyStyles();
            ExplicitPins();
            CoordinateLimits();
            NonfiniteCoordinates();
            DistanceSymmetry();
            PinNames();
            PinNumbers();
            ExposedLead();
            BodyDimensions();
            LeadDiameter();
            MotionBounds();
            NonmovingFamily();
            StyleMismatch();
            Evidence();
            Identity();
            AnchorOutside();
            CollidingEnds();
            Span();
            Description();
            RelayFit();
        }
        private static IsolatedFamilyPackage Build(IsolatedFamilyPackage p,double? length=null,double? width=null,double? height=null,double? diameter=null,double? motion=null,IsolatedBodyStyle? style=null)
        {
            return new IsolatedFamilyPackage(p.Id,p.Family,style??p.Style,length??p.Length,width??p.Width,height??p.Height,diameter??p.LeadDiameter,motion??p.MotionClearance,p.Pins,p.Provenance);
        }
        private static void FamilyStyles()
        {
            Check(Package(CoupledDeviceFamily.Relay).Style==IsolatedBodyStyle.RelayBox,"relay retains mechanical box style");
            Check(Package(CoupledDeviceFamily.Scr).Style==IsolatedBodyStyle.TabbedPower,"SCR retains power style");
            Check(Package(CoupledDeviceFamily.Triac).Style==IsolatedBodyStyle.TabbedPower,"TRIAC retains power style");
            Check(Package(CoupledDeviceFamily.Diac).Style==IsolatedBodyStyle.GlassAxial,"DIAC retains glass axial style");
            Check(Package(CoupledDeviceFamily.Fuse).Style==IsolatedBodyStyle.Cartridge,"fuse retains cartridge style");
            Check(Package(CoupledDeviceFamily.PhototransistorOptocoupler).Style==IsolatedBodyStyle.DipFour,"optocoupler retains four-terminal isolated style");
        }
        private static void ExplicitPins()
        {
            Check(Package(CoupledDeviceFamily.Scr).Pins.Select(x=>x.Id).SequenceEqual(new[] {"G","A","K"}),"SCR physical pinout explicit");
            Check(Package(CoupledDeviceFamily.Triac).Pins.Select(x=>x.Id).SequenceEqual(new[] {"MT1","MT2","G"}),"TRIAC physical pinout explicit");
            Check(Package(CoupledDeviceFamily.Diac).Pins.Select(x=>x.Id).SequenceEqual(new[] {"T1","T2"}),"DIAC physical pinout explicit");
            Check(Package(CoupledDeviceFamily.Fuse).Pins.Select(x=>x.Id).SequenceEqual(new[] {"1","2"}),"fuse physical pinout explicit");
            Check(Package(CoupledDeviceFamily.PhototransistorOptocoupler).Pins.Select(x=>x.Id).SequenceEqual(new[] {"A","K","E","C"}),"optocoupler physical isolation terminals explicit");
        }
        private static void CoordinateLimits()
        {
            var p=new IsolatedPackagePoint(-.5,.5,0);
            Check(p.X== -.5&&p.Y==.5,"isolated package SI coordinate limits retained");
            Reject(()=>new IsolatedPackagePoint(-.50001,0,0),"unsupported negative X coordinate refused");
            Reject(()=>new IsolatedPackagePoint(0,.50001,0),"unsupported positive Y coordinate refused");
            Reject(()=>new IsolatedPackagePoint(0,0,.50001),"unsupported positive Z coordinate refused");
        }
        private static void NonfiniteCoordinates()
        {
            Reject(()=>new IsolatedPackagePoint(double.NaN,0,0),"NaN isolated coordinate refused");
            Reject(()=>new IsolatedPackagePoint(0,double.PositiveInfinity,0),"infinite isolated coordinate refused");
            Reject(()=>new IsolatedPackagePoint(0,0,double.NegativeInfinity),"negative infinite isolated coordinate refused");
        }
        private static void DistanceSymmetry()
        {
            var a=new IsolatedPackagePoint(0,0,0);
            var b=new IsolatedPackagePoint(.003,.004,0);
            Near(a.Distance(b),.005,"physical point distance uses SI Euclidean norm");
            Near(b.Distance(a),.005,"physical point distance symmetric");
            Near(a.Distance(a),0,"coincident point distance zero");
        }
        private static void PinNames()
        {
            var a=new IsolatedPackagePoint(0,0,0);
            var b=new IsolatedPackagePoint(0,0,.001);
            Reject(()=>new IsolatedPackagePin(null,1,a,b),"null physical label refused");
            Reject(()=>new IsolatedPackagePin(" ",1,a,b),"blank physical label refused");
            Reject(()=>new IsolatedPackagePin(new string('p',31),1,a,b),"oversized physical label refused");
            Check(new IsolatedPackagePin(new string('p',30),1,a,b).Id.Length==30,"maximum physical pin label accepted");
        }
        private static void PinNumbers()
        {
            var a=new IsolatedPackagePoint(0,0,0);
            var b=new IsolatedPackagePoint(0,0,.001);
            Reject(()=>new IsolatedPackagePin("p",0,a,b),"zero physical pin number refused");
            Reject(()=>new IsolatedPackagePin("p",17,a,b),"physical pin number above supported range refused");
            Check(new IsolatedPackagePin("p",16,a,b).Number==16,"standalone maximum physical number accepted");
        }
        private static void ExposedLead()
        {
            var a=new IsolatedPackagePoint(0,0,0);
            Reject(()=>new IsolatedPackagePin("p",1,a,a),"coincident isolated lead refused");
            Reject(()=>new IsolatedPackagePin("p",1,a,new IsolatedPackagePoint(0,0,.0000001)),"submicrometre exposed lead refused");
            Check(new IsolatedPackagePin("p",1,a,new IsolatedPackagePoint(0,0,.001)).End.Z==.001,"ordinary exposed lead retained");
        }
        private static void BodyDimensions()
        {
            var p=Package();
            Reject(()=>Build(p,length:0),"zero coupled body length refused");
            Reject(()=>Build(p,width:.20001),"oversized coupled body width refused");
            Reject(()=>Build(p,height:double.NaN),"NaN coupled body height refused");
            Check(p.Length==.024,"invalid body edits cannot resize source relay");
        }
        private static void LeadDiameter()
        {
            var p=Package();
            Reject(()=>Build(p,diameter:0),"zero coupled lead diameter refused");
            Reject(()=>Build(p,diameter:double.NaN),"NaN coupled lead diameter refused");
            Reject(()=>Build(p,diameter:Math.Min(p.Length,p.Width)*.31),"lead diameter beyond body-relative support refused");
            Check(Build(p,diameter:.00001).LeadDiameter==.00001,"minimum coupled lead diameter accepted");
        }
        private static void MotionBounds()
        {
            var p=Package();
            Reject(()=>Build(p,motion:-.001),"negative armature clearance refused");
            Reject(()=>Build(p,motion:p.Length*.31),"armature clearance above body-relative support refused");
            Reject(()=>Build(p,motion:double.PositiveInfinity),"infinite armature clearance refused");
            Check(Build(p,motion:0).MotionClearance==0,"independent zero clearance allowed before relay-fit validation");
        }
        private static void NonmovingFamily()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>().Where(x=>x!=CoupledDeviceFamily.Relay))
            {
                var p=Package(family);
                Reject(()=>Build(p,motion:.0001),"stationary coupled family cannot acquire fictitious motion");
                Check(p.MotionClearance==0,"stationary source clearance unchanged");
            }
        }
        private static void StyleMismatch()
        {
            Reject(()=>Build(Package(),style:IsolatedBodyStyle.Cartridge),"relay cannot reuse fuse style");
            Reject(()=>Build(Package(CoupledDeviceFamily.Fuse),style:IsolatedBodyStyle.RelayBox),"fuse cannot reuse relay style");
            Reject(()=>Build(Package(),style:(IsolatedBodyStyle)999),"unknown isolated style refused");
        }
        private static void Evidence()
        {
            var p=Package();
            Reject(()=>new IsolatedFamilyPackage(p.Id,p.Family,p.Style,p.Length,p.Width,p.Height,p.LeadDiameter,p.MotionClearance,p.Pins,null),"coupled physical package requires attribution");
            Check(p.Provenance.Source==SourceKind.UserDefined,"representative coupled package evidence remains assumed");
            Check(p.Provenance.Reference.Contains("not manufacturer CAD"),"physical package keeps qualification disclaimer");
        }
        private static void Identity()
        {
            var p=Package();
            Reject(()=>new IsolatedFamilyPackage(" ",p.Family,p.Style,p.Length,p.Width,p.Height,p.LeadDiameter,p.MotionClearance,p.Pins,p.Provenance),"blank coupled package identity refused");
            Reject(()=>new IsolatedFamilyPackage(new string('p',101),p.Family,p.Style,p.Length,p.Width,p.Height,p.LeadDiameter,p.MotionClearance,p.Pins,p.Provenance),"overbudget coupled package identity refused");
        }
        private static void AnchorOutside()
        {
            var p=Package();
            var pins=p.Pins.ToArray();
            var old=pins[0];
            pins[0]=new IsolatedPackagePin(old.Id,old.Number,new IsolatedPackagePoint(.1,0,0),old.End);
            Reject(()=>Copy(p,pins),"bounded producer repair retains actual body anchor fit");
            Check(p.Pins[0].BodyAnchor.X!=.1,"invalid anchor cannot move source pin");
        }
        private static void CollidingEnds()
        {
            var p=Package();
            var pins=p.Pins.ToArray();
            var old=pins[1];
            pins[1]=new IsolatedPackagePin(old.Id,old.Number,old.BodyAnchor,pins[0].End);
            Reject(()=>Copy(p,pins),"distinct coupled terminal endpoints cannot overlap");
            Check(p.Pins[1].End.Distance(p.Pins[0].End)>0,"collision refusal cannot collapse source geometry");
        }
        private static void Span()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Package(family);
                Check(p.MaximumSpan>=p.Length,"coupled span covers independent body length");
                Check(p.MaximumSpan>=p.Width,"coupled span covers independent body width");
                Check(p.MaximumSpan>=p.Height,"coupled span covers independent body height");
                Check(p.Pins.All(x=>p.MaximumSpan>=2*Math.Abs(x.End.Z)),"coupled span covers exposed Z endpoints");
            }
        }
        private static void Description()
        {
            var p=Package();
            string text=p.Describe();
            Check(text.Contains(p.Id),"physical description identifies actual package");
            Check(text.Contains("1=coil+"),"physical description includes explicit numbered pinout");
            Check(text.Contains("Electrical coefficients never derive"),"physical description preserves geometry/law separation");
        }
        private static void RelayFit()
        {
            var p=Package();
            p.RequireRelayFit(Relay());
            Reject(()=>Build(p,motion:.0001).RequireRelayFit(Relay()),"actual gap/travel cannot exceed independent body clearance");
            Reject(()=>p.RequireRelayFit(null),"relay fit requires explicit electromechanical model");
            Reject(()=>Package(CoupledDeviceFamily.Fuse).RequireRelayFit(Relay()),"relay model cannot bind unrelated physical family");
        }
    }
}
