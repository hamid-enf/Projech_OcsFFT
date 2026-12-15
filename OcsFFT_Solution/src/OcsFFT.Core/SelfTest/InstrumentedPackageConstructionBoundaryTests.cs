using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentedPackageConstructionBoundaryTests
    {
        public static void Run()
        {
            Materials();
            Attribution();
            Identity();
            BodyDimensions();
            NonfiniteBody();
            LeadDiameter();
            OpticalWindow();
            NonopticalWindow();
            MovingClearance();
            ConnectorClearance();
            AnchorOutside();
            AnchorInside();
            InwardLead();
            TangentialLead();
            OverlappingEnds();
            NonsequentialNumbers();
            FamilyMismatch();
            ConnectorCount();
            ConnectorOrder();
            PinContractIsolation();
            SpanIncludesLeadDiameter();
            SpanIncludesMovingHalf();
            InvalidFamily();
            InvalidMetadataBeforePins();
            PackageEvidenceIsolation();
        }
        private static InstrumentedPackage Build(InstrumentedPackage p,string id=null,double? length=null,double? width=null,double? height=null,
            double? diameter=null,double? window=null,double? moving=null,string body=null,string lead=null,Provenance evidence=null,IEnumerable<InstrumentedPin> pins=null)
        {
            return new InstrumentedPackage(id??p.Id,p.Family,length??p.Length,width??p.Width,height??p.Height,diameter??p.LeadDiameter,
                window??p.WindowDiameter,moving??p.MovingClearance,body??p.BodyMaterial,lead??p.LeadMaterial,pins??p.Pins,evidence??p.Evidence);
        }
        private static InstrumentedPin Move(InstrumentedPin pin,double? x=null,double? y=null,double? z=null,double? ex=null,double? ey=null,double? ez=null,int? number=null)
        {
            return new InstrumentedPin(pin.Id,number??pin.Number,x??pin.X,y??pin.Y,z??pin.Z,ex??pin.EndX,ey??pin.EndY,ez??pin.EndZ);
        }
        private static void Materials()
        {
            var source=Package();
            Reject(()=>Build(source,body:" "),"blank body composition refused");
            Reject(()=>Build(source,lead:" "),"blank lead composition refused");
            Reject(()=>Build(source,body:new string('b',201)),"oversized body composition refused");
            Reject(()=>Build(source,lead:new string('l',201)),"oversized lead composition refused");
            Check(Build(source,body:new string('b',200)).BodyMaterial.Length==200,"maximum body composition accepted");
            Check(Build(source,lead:new string('l',200)).LeadMaterial.Length==200,"maximum lead composition accepted");
        }
        private static void Attribution()
        {
            var source=Package();
            var blank=new Provenance(SourceKind.UserDefined,"");
            Reject(()=>Build(source,evidence:blank),"unattributed physical construction refused");
            Reject(()=>new InstrumentedPackage(source.Id,source.Family,source.Length,source.Width,source.Height,source.LeadDiameter,
                source.WindowDiameter,source.MovingClearance,source.BodyMaterial,source.LeadMaterial,source.Pins,null),"null physical evidence refused");
            Check(source.Evidence.Reference.Length>0,"refusal cannot erase source attribution");
        }
        private static void Identity()
        {
            var source=Package();
            Reject(()=>Build(source,id:" "),"blank instrumented package identity refused");
            Reject(()=>Build(source,id:new string('x',121)),"oversized package identity refused");
            Check(Build(source,id:new string('x',120)).Id.Length==120,"maximum declared package identity accepted");
            Check(source.Id!=new string('x',120),"functional construction cannot rewrite original identity");
        }
        private static void BodyDimensions()
        {
            var source=Package();
            Reject(()=>Build(source,length:0),"zero body length refused");
            Reject(()=>Build(source,width:0),"zero body width refused");
            Reject(()=>Build(source,height:0),"zero body height refused");
            Reject(()=>Build(source,length:.200001),"unsupported body length refused");
            Reject(()=>Build(source,width:.200001),"unsupported body width refused");
            Reject(()=>Build(source,height:.200001),"unsupported body height refused");
        }
        private static void NonfiniteBody()
        {
            var source=Package();
            Reject(()=>Build(source,length:double.NaN),"NaN body length refused");
            Reject(()=>Build(source,width:double.PositiveInfinity),"infinite body width refused");
            Reject(()=>Build(source,height:double.NegativeInfinity),"negative infinite body height refused");
            Check(source.Pins.Count==2,"nonfinite body refusal cannot erase original leads");
        }
        private static void LeadDiameter()
        {
            var source=Package();
            Reject(()=>Build(source,diameter:0),"zero physical lead diameter refused");
            Reject(()=>Build(source,diameter:double.NaN),"NaN lead diameter refused");
            Reject(()=>Build(source,diameter:Math.Min(source.Length,source.Width)*.41),"lead diameter beyond body-relative support refused");
            Check(Build(source,diameter:.00001).LeadDiameter==.00001,"minimum supported lead diameter accepted");
            Check(source.LeadDiameter>.00001,"minimum-diameter copy cannot rewrite source");
        }
        private static void OpticalWindow()
        {
            var source=Package(InstrumentedFamily.Photodiode);
            Reject(()=>Build(source,window:0),"photodiode cannot omit independent optical aperture");
            Reject(()=>Build(source,window:-.001),"negative optical aperture refused");
            Reject(()=>Build(source,window:Math.Min(source.Length,source.Width)+.001),"optical aperture cannot exceed body support");
            Check(Build(source).WindowDiameter>0,"existing educational optical aperture retained");
        }
        private static void NonopticalWindow()
        {
            var source=Package();
            Reject(()=>Build(source,window:.001),"NTC cannot acquire invented optical aperture");
            Check(Build(source,window:0).WindowDiameter==0,"nonoptical zero aperture retained");
            var regulator=Package(InstrumentedFamily.LinearRegulator);
            Reject(()=>Build(regulator,window:.001),"regulator cannot acquire photodiode aperture");
        }
        private static void MovingClearance()
        {
            var source=Package();
            Reject(()=>Build(source,moving:.001),"nonconnector cannot acquire moving-half geometry");
            Reject(()=>Build(source,moving:-.001),"negative moving clearance refused");
            Reject(()=>Build(source,moving:double.NaN),"NaN moving clearance refused");
            Check(Build(source,moving:0).MovingClearance==0,"stationary body retains zero moving clearance");
        }
        private static void ConnectorClearance()
        {
            var source=Package(InstrumentedFamily.MatedConnector);
            Check(Build(source,moving:.2).MovingClearance==.2,"maximum supported connector moving clearance accepted");
            Reject(()=>Build(source,moving:.200001),"connector motion beyond explicit support refused");
            Check(Build(source,moving:0).MovingClearance==0,"independent zero moving envelope allowed pending connector-fit validation");
            Check(source.MovingClearance>0,"copy cannot clear original moving clearance");
        }
        private static void AnchorOutside()
        {
            var source=Package(InstrumentedFamily.LinearRegulator);
            var first=source.Pins[0];
            var pins=source.Pins.ToArray();
            pins[0]=Move(first,x:source.Length);
            Reject(()=>Build(source,pins:pins),"anchor beyond independent body dimensions refused");
            Check(source.Pins[0].X==first.X,"invalid anchor cannot move source pin");
        }
        private static void AnchorInside()
        {
            var source=Package(InstrumentedFamily.LinearRegulator);
            var pins=source.Pins.ToArray();
            pins[0]=Move(pins[0],x:0,y:0,z:0);
            Reject(()=>Build(source,pins:pins),"buried lead anchor cannot replace actual body surface anchor");
            Check(source.Pins[0].X!=0||source.Pins[0].Y!=0||source.Pins[0].Z!=0,"source anchor remains on surface");
        }
        private static void InwardLead()
        {
            var source=Package(InstrumentedFamily.LinearRegulator);
            var pins=source.Pins.ToArray();
            var first=pins[0];
            pins[0]=Move(first,ex:0,ey:0,ez:0);
            Reject(()=>Build(source,pins:pins),"lead entering body interior refused");
            Check(source.Pins[0].EndX==first.EndX,"inward-copy refusal cannot change original lead endpoint");
        }
        private static void TangentialLead()
        {
            var source=Package(InstrumentedFamily.LinearRegulator);
            var pins=source.Pins.ToArray();
            var p=pins[0];
            pins[0]=Move(p,ex:p.X,ey:p.Y+.001,ez:p.Z);
            Reject(()=>Build(source,pins:pins),"surface-tangent straight lead cannot claim outward exposure");
            Check(source.Pins[0].EndY==p.EndY,"tangent refusal cannot move source endpoint");
        }
        private static void OverlappingEnds()
        {
            var source=Package(InstrumentedFamily.HallVoltageSensor);
            var pins=source.Pins.ToArray();
            var first=pins[0];
            var second=pins[1];
            pins[1]=Move(second,ex:first.EndX,ey:first.EndY,ez:first.EndZ);
            Reject(()=>Build(source,pins:pins),"distinct physical leads cannot terminate at same exposed point");
            Check(source.Pins[1].EndY==second.EndY,"overlap refusal cannot collapse original endpoint");
        }
        private static void NonsequentialNumbers()
        {
            var source=Package();
            var pins=source.Pins.ToArray();
            pins[0]=Move(pins[0],number:63);
            pins[1]=Move(pins[1],number:64);
            var next=Build(source,pins:pins);
            Check(next.Pins[0].Number==63,"explicit distinct numbers need not be rewritten as array indices");
            Check(next.Pins[1].Number==64,"explicit maximum number retained independently");
            Check(source.Pins[0].Number==1,"number remapping cannot rewrite source package");
        }
        private static void FamilyMismatch()
        {
            var source=Package();
            Reject(()=>new InstrumentedPackage(source.Id,InstrumentedFamily.Photodiode,source.Length,source.Width,source.Height,
                source.LeadDiameter,.001,0,source.BodyMaterial,source.LeadMaterial,source.Pins,source.Evidence),"NTC labels cannot satisfy photodiode family");
            Check(source.Family==InstrumentedFamily.NtcThermistor,"family mismatch refusal cannot relabel original package");
        }
        private static void ConnectorCount()
        {
            Reject(()=>InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,0),"connector needs explicit nonempty pair inventory");
            Reject(()=>InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,1),"single connector endpoint refused");
            Reject(()=>InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,3),"odd connector endpoint inventory refused");
            Reject(()=>InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,34),"overbudget connector pin contract refused");
            Check(InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,32).Count==32,"maximum connector contract accepted");
        }
        private static void ConnectorOrder()
        {
            var names=InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,6);
            Check(names.SequenceEqual(new[] {"P1.A","P1.B","P2.A","P2.B","P3.A","P3.B"}),"connector path endpoints paired explicitly in order");
            var source=Package(InstrumentedFamily.MatedConnector);
            Reject(()=>Copy(source,source.Pins.Reverse()),"connector pin order cannot reverse path/end mapping");
            Check(source.Pins[0].Id=="P1.A","refused reorder retains first connector endpoint");
        }
        private static void PinContractIsolation()
        {
            var names=InstrumentedPackage.PinContract(InstrumentedFamily.NtcThermistor);
            var list=(IList<string>)names;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list[0]="other","pin contract exposes read-only inventory");
            Check(InstrumentedPackage.PinContract(InstrumentedFamily.NtcThermistor)[0]=="1","failed contract mutation cannot affect subsequent package");
            Check(names[1]=="2","failed contract mutation cannot erase other terminal");
        }
        private static void SpanIncludesLeadDiameter()
        {
            var source=Package();
            double extent=Math.Max(source.Length,Math.Max(source.Width,source.Height));
            foreach(var pin in source.Pins)
                extent=Math.Max(extent,2*Math.Max(Math.Abs(pin.EndX),Math.Max(Math.Abs(pin.EndY),Math.Abs(pin.EndZ))));
            Near(source.MaximumSpan,extent+source.LeadDiameter,"stationary span includes body/lead endpoint extent plus lead diameter");
            Check(source.MaximumSpan>source.Length,"source span cannot silently omit exposed leads");
        }
        private static void SpanIncludesMovingHalf()
        {
            var source=Package(InstrumentedFamily.MatedConnector);
            var stationary=Build(source,moving:0);
            Check(source.MaximumSpan>stationary.MaximumSpan,"connector span includes independent moving-half clearance");
            Check(source.Pins.Count==stationary.Pins.Count,"moving clearance does not invent extra electrical pins");
            Check(source.Length==stationary.Length,"moving clearance does not rewrite body dimensions");
        }
        private static void InvalidFamily()
        {
            Reject(()=>InstrumentedPackage.Educational((InstrumentedFamily)int.MaxValue),"unknown family cannot create educational construction");
            Reject(()=>InstrumentedPackage.PinContract((InstrumentedFamily)int.MaxValue),"unknown family cannot invent terminal inventory");
            Check(Package().Family==InstrumentedFamily.NtcThermistor,"unknown family refusal cannot affect valid default family");
        }
        private static void InvalidMetadataBeforePins()
        {
            var source=Package();
            var pins=new Producer<InstrumentedPin>(i=>source.Pins[i%2]);
            Reject(()=>Build(source,length:double.NaN,pins:pins),"invalid scalar metadata fails before external pin enumeration");
            Check(pins.Reads==0,"invalid metadata does not consume external pins");
            Check(pins.Enumerations==0,"invalid metadata does not open external producer");
        }
        private static void PackageEvidenceIsolation()
        {
            var source=Package();
            var next=Build(source,evidence:Evidence);
            Check(ReferenceEquals(next.Evidence,Evidence),"copy retains exact supplied immutable attribution");
            Check(!ReferenceEquals(next.Evidence,source.Evidence),"copy does not replace independently supplied attribution with source evidence");
            Check(next.Evidence.Source==SourceKind.UserDefined,"copy cannot promote educational evidence");
            Check(source.Evidence.Reference!=Evidence.Reference,"copy cannot rewrite original attribution reference");
        }
    }
}
