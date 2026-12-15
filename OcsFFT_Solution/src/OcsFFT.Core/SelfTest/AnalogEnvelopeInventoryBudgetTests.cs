using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class AnalogEnvelopeInventoryBudgetTests
    {
        public static void Run()
        {
            ExactPins();
            EmptyPins();
            OnePin();
            NullPins();
            NullItem();
            DuplicatePins();
            MaximumPins();
            TooManyPins();
            InfinitePins();
            OnePassPins();
            ThrowingPins();
            CallerArray();
            CallerList();
            DuplicateOrdinal();
            MaterialBoundaries();
            EvidenceBoundaries();
            IdentityBoundaries();
            PinRadius();
            PinExposure();
            SpanUsesEndpoint();
            SpanUsesBody();
            NoImplicitTopology();
            PhysicalPinLabels();
        }
        private static AssemblyAnalogPin Pin(int i)
        {
            return new AssemblyAnalogPin("p"+i,new IsolatedPackagePoint(i*.0001,0,-.002),new IsolatedPackagePoint(i*.0001,0,-.008),.0003);
        }
        private static void ExactPins()
        {
            var pins=new[] {Pin(0),Pin(1)};
            var result=Envelope(pins);
            Check(result.Pins.Count==2,"exact analog pin inventory accepted");
            Check(result.Pins[0].Id=="p0","exact analog first pin retained");
            Check(result.Pins[1].Id=="p1","exact analog second pin retained");
            Check(result.Length==.02,"exact analog body length retained");
        }
        private static void EmptyPins()
        {
            Reject(()=>Envelope(Array.Empty<AssemblyAnalogPin>()),"analog envelope cannot be pinless");
            Check(Envelope().Pins.Count==2,"empty refusal cannot alter later envelope");
        }
        private static void OnePin()
        {
            Reject(()=>Envelope(new[] {Pin(0)}),"analog envelope requires at least two pins");
            Check(Pin(0).Id=="p0","one-pin refusal does not rename standalone physical pin");
        }
        private static void NullPins()
        {
            Reject(()=>new AssemblyAnalogEnvelope("fixture",.02,.01,.004,"body","lead",Evidence,null),"null analog pin producer refused");
            Check(Envelope().Id=="fixture.package","null inventory cannot affect later valid package identity");
        }
        private static void NullItem()
        {
            Reject(()=>Envelope(new[] {Pin(0),null}),"null analog terminal refused");
            Reject(()=>Envelope(new[] {null,Pin(1)}),"null first analog terminal refused");
            Check(Envelope().Pins.Count==2,"null item cannot create partial retained envelope");
        }
        private static void DuplicatePins()
        {
            Reject(()=>Envelope(new[] {Pin(0),Pin(0)}),"same analog pin identity cannot occur twice");
            Reject(()=>Envelope(new[] {Pin(0),Pin(1),Pin(0)}),"later repeated analog terminal refused");
            Check(Envelope().Pins.Count==2,"duplicate pin refusal has no shared inventory mutation");
        }
        private static void MaximumPins()
        {
            var result=Envelope(Enumerable.Range(0,32).Select(Pin));
            Check(result.Pins.Count==32,"exact supported analog maximum accepted");
            Check(result.Pins[0].Id=="p0","maximum retains first terminal");
            Check(result.Pins[31].Id=="p31","maximum retains last terminal");
            Check(result.Pins.Select(p=>p.Id).Distinct().Count()==32,"maximum retains distinct ids");
        }
        private static void TooManyPins()
        {
            var pins=new Producer<AssemblyAnalogPin>(Pin,33);
            Reject(()=>Envelope(pins),"33rd analog physical terminal refused");
            Check(pins.Reads==33,"analog envelope stops at first excess item");
            Check(pins.Disposed,"over-budget analog producer disposed");
            Check(pins.Enumerations==1,"over-budget analog producer consumed once");
        }
        private static void InfinitePins()
        {
            var pins=new Producer<AssemblyAnalogPin>(i=>Pin(i%32));
            Reject(()=>Envelope(pins),"unbounded analog physical producer bounded");
            Check(pins.Reads==33,"infinite analog producer stops at budget boundary");
            Check(pins.Disposed,"infinite analog producer disposed");
            Check(pins.Enumerations==1,"infinite analog producer not retried");
        }
        private static void OnePassPins()
        {
            var pins=new Producer<AssemblyAnalogPin>(Pin,2);
            var result=Envelope(pins);
            Check(result.Pins.Count==2,"one-pass analog physical pins accepted");
            Check(pins.Reads==2,"one-pass analog input read exactly");
            Check(pins.Enumerations==1,"analog input not re-enumerated for validation");
            Check(pins.Disposed,"successful analog producer disposed");
        }
        private static void ThrowingPins()
        {
            var pins=new Producer<AssemblyAnalogPin>(Pin,2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Envelope(pins),"analog producer failure propagated");
            Check(pins.Reads==2,"analog producer stops at authored failure");
            Check(pins.Disposed,"failed analog producer disposed");
            Check(pins.Enumerations==1,"failed analog producer not retried");
        }
        private static void CallerArray()
        {
            var pins=new[] {Pin(0),Pin(1)};
            var result=Envelope(pins);
            pins[0]=null;
            Check(result.Pins[0]!=null,"caller array cannot clear retained analog pin");
            Check(result.Pins[0].Id=="p0","caller array cannot rename retained analog pin");
            Check(result.Pins.Count==2,"caller array cannot change count");
        }
        private static void CallerList()
        {
            var pins=new System.Collections.Generic.List<AssemblyAnalogPin> {Pin(0),Pin(1)};
            var result=Envelope(pins);
            pins.Clear();
            Check(result.Pins.Count==2,"caller list clear cannot erase retained analog pins");
            Check(result.Pins[1].Id=="p1","caller clear retains last analog terminal");
        }
        private static void DuplicateOrdinal()
        {
            var a=new AssemblyAnalogPin("A",new IsolatedPackagePoint(0,0,0),new IsolatedPackagePoint(0,0,.006),.0003);
            var b=new AssemblyAnalogPin("a",new IsolatedPackagePoint(.001,0,0),new IsolatedPackagePoint(.001,0,.006),.0003);
            var result=Envelope(new[] {a,b});
            Check(result.Pins.Count==2,"case-distinct actual analog pins retain ordinal identity");
            result.RequirePins(new[] {"a","A"});
            Reject(()=>result.RequirePins(new[] {"a","a"}),"case-distinct inventory cannot be covered by duplicate lower-case name");
        }
        private static void MaterialBoundaries()
        {
            var pins=Inline().Pins;
            Reject(()=>new AssemblyAnalogEnvelope("fixture",.02,.01,.004,null,"lead",Evidence,pins),"null analog body material refused");
            Reject(()=>new AssemblyAnalogEnvelope("fixture",.02,.01,.004,"body"," ",Evidence,pins),"blank analog lead material refused");
            Reject(()=>new AssemblyAnalogEnvelope("fixture",.02,.01,.004,new string('x',301),"lead",Evidence,pins),"oversized analog material refused");
            Check(new AssemblyAnalogEnvelope("fixture",.02,.01,.004,new string('x',300),"lead",Evidence,pins).BodyMaterial.Length==300,"maximum analog material description accepted");
        }
        private static void EvidenceBoundaries()
        {
            var pins=Inline().Pins;
            Reject(()=>new AssemblyAnalogEnvelope("fixture",.02,.01,.004,"body","lead",null,pins),"analog package requires independent evidence");
            var blank=new Provenance(SourceKind.UserDefined," ");
            Reject(()=>new AssemblyAnalogEnvelope("fixture",.02,.01,.004,"body","lead",blank,pins),"blank analog package attribution refused");
            Check(Envelope().Evidence.Reference==Evidence.Reference,"valid analog attribution retained");
        }
        private static void IdentityBoundaries()
        {
            var pins=Inline().Pins;
            Reject(()=>new AssemblyAnalogEnvelope("bad id",.02,.01,.004,"body","lead",Evidence,pins),"invalid physical package identity refused");
            Reject(()=>new AssemblyAnalogEnvelope("",.02,.01,.004,"body","lead",Evidence,pins),"missing package identity refused");
            Check(Envelope().Id=="fixture.package","valid dotted package identity retained");
        }
        private static void PinRadius()
        {
            var a=new IsolatedPackagePoint(0,0,0);
            var b=new IsolatedPackagePoint(0,0,.006);
            Reject(()=>new AssemblyAnalogPin("P",a,b,0),"zero analog terminal radius refused");
            Reject(()=>new AssemblyAnalogPin("P",a,b,double.NaN),"nonfinite analog radius refused");
            Reject(()=>new AssemblyAnalogPin("P",a,b,.005001),"analog radius beyond supported maximum refused");
            Check(new AssemblyAnalogPin("P",a,b,.00001).Radius==.00001,"minimum analog terminal radius accepted");
        }
        private static void PinExposure()
        {
            var a=new IsolatedPackagePoint(0,0,0);
            Reject(()=>new AssemblyAnalogPin("P",a,a,.0003),"coincident analog anchor/end refused");
            Reject(()=>new AssemblyAnalogPin("P",a,new IsolatedPackagePoint(0,0,.0001),.0003),"exposure shorter than physical radius refused");
            Check(Pin(0).End.Z<Pin(0).Anchor.Z,"ordinary analog exposure remains outward in fixture");
        }
        private static void SpanUsesEndpoint()
        {
            var pins=new[] {new AssemblyAnalogPin("P",new IsolatedPackagePoint(0,0,0),new IsolatedPackagePoint(.05,0,0),.0003),Pin(1)};
            var result=Envelope(pins);
            Near(result.Span,.1,"conservative analog span uses far physical endpoint");
            Check(result.Length==.02,"far lead endpoint cannot resize independent body");
            Check(result.Pins[0].End.X==.05,"span calculation cannot clamp endpoint to body");
        }
        private static void SpanUsesBody()
        {
            var result=new AssemblyAnalogEnvelope("fixture",.03,.04,.05,"body","lead",Evidence,new[] {Pin(0),Pin(1)});
            Near(result.Span,.05,"conservative span covers largest body dimension");
            Check(result.Pins.Count==2,"span does not synthesize extra physical terminals");
            Check(result.Height==.05,"span preserves explicit body height");
        }
        private static void NoImplicitTopology()
        {
            var result=Envelope();
            Check(result.Pins.Count==2,"envelope defines physical inventory only");
            Check(result.Pins.Select(p=>p.Id).Distinct().Count()==2,"envelope retains distinct physical terminal identities");
            Check(result.Evidence.Source==SourceKind.UserDefined,"geometry creation cannot promote electrical evidence");
        }
        private static void PhysicalPinLabels()
        {
            var a=new IsolatedPackagePoint(0,0,0);
            var b=new IsolatedPackagePoint(0,0,.006);
            Reject(()=>new AssemblyAnalogPin(null,a,b,.0003),"null analog terminal name refused");
            Reject(()=>new AssemblyAnalogPin("bad name",a,b,.0003),"whitespace analog terminal name refused");
            Check(new AssemblyAnalogPin("IN+",a,b,.0003).Id=="IN+","existing analog plus terminal name retained");
            Check(new AssemblyAnalogPin("IN-",a,b,.0003).Id=="IN-","existing analog minus terminal name retained");
        }
    }
}
