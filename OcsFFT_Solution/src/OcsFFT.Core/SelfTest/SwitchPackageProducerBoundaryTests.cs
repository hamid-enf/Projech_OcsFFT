using System;
using System.Linq;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPackageProducerBoundaryTests
    {
        public static void Run()
        {
            Exact();
            Maximum();
            Excess();
            Infinite();
            OnePass();
            Throwing();
            Null();
            Empty();
            Single();
            NullItem();
            Duplicate();
            CaseDistinct();
            CallerArray();
            CallerList();
            ReadOnly();
            ScalarPreflight();
            InvalidEnums();
            AnchorOutside();
            CollidingEnds();
            IndependentEvidence();
            Recovery();
        }
        private static void Exact()
        {
            var p=Switch();
            Check(p.Pins.Count==2,"switch retains minimum complete physical inventory");
            Check(p.Pins[0].Id=="p0","switch retains first declared label");
            Check(p.Pins[1].Id=="p1","switch retains last declared label");
            Check(p.Style==SwitchPackageStyle.Toggle,"copy fixture uses existing toggle body");
        }
        private static void Maximum()
        {
            var p=Switch(Enumerable.Range(0,136).Select(SwitchPin));
            Check(p.Pins.Count==136,"existing switch maximum terminal budget remains accepted");
            Check(p.Pins[135].Id=="p135","maximum switch retains last label");
            Check(p.Pins.Select(x=>x.Id).Distinct().Count()==136,"maximum switch labels remain distinct");
            Check(p.Length==.05,"maximum pin count cannot resize body implicitly");
        }
        private static void Excess()
        {
            var input=new PackageBoundaryFixture.Producer<SwitchPackagePin>(SwitchPin,137);
            Reject(()=>Switch(input),"137th switch terminal refused before geometry collision loop");
            Check(input.Reads==137,"switch stops at first excess item");
            Check(input.Enumerations==1,"oversized switch producer consumed once");
            Check(input.Disposed,"oversized switch producer disposed");
        }
        private static void Infinite()
        {
            var input=new PackageBoundaryFixture.Producer<SwitchPackagePin>(i=>SwitchPin(i%136));
            Reject(()=>Switch(input),"infinite switch pin source bounded");
            Check(input.Reads==137,"infinite switch stops at existing budget plus one");
            Check(input.Disposed,"infinite switch producer disposed");
        }
        private static void OnePass()
        {
            var input=new PackageBoundaryFixture.Producer<SwitchPackagePin>(SwitchPin,2);
            var p=Switch(input);
            Check(p.Pins.Count==2,"one-pass switch input accepted");
            Check(input.Reads==2,"one-pass switch input exact reads");
            Check(input.Enumerations==1,"switch materializer not reopened for validation");
            Check(input.Disposed,"successful switch producer disposed");
        }
        private static void Throwing()
        {
            var input=new PackageBoundaryFixture.Producer<SwitchPackagePin>(SwitchPin,2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Switch(input),"switch producer failure cannot yield partial package");
            Check(input.Reads==2,"switch producer stops at exact failure");
            Check(input.Disposed,"failed switch producer disposed");
            Check(input.Enumerations==1,"failed switch producer not retried");
        }
        private static void Null()
        {
            Reject(()=>new SwitchPackageModel("fixture.switch",SwitchPackageStyle.Toggle,SwitchBodyMaterial.Polymer,.05,.05,.02,.01,.01,.01,.5,null,Evidence),"null switch pin source refused");
            Check(Switch().Pins.Count==2,"null source refusal cannot affect later default fixture");
        }
        private static void Empty()
        {
            Reject(()=>Switch(Array.Empty<SwitchPackagePin>()),"pinless switch refused");
            Check(Switch().Pins[0].Id=="p0","empty refusal cannot alter later valid head");
        }
        private static void Single()
        {
            Reject(()=>Switch(new[] {SwitchPin(0)}),"single physical terminal cannot describe existing switch");
            Check(Switch().Pins.Count==2,"minimum valid inventory remains accepted");
        }
        private static void NullItem()
        {
            Reject(()=>Switch(new[] {SwitchPin(0),null}),"switch null terminal refused");
            Reject(()=>Switch(new[] {null,SwitchPin(1)}),"switch null first terminal refused");
            Check(Switch().Pins[1].Id=="p1","null row refusal cannot poison fixture");
        }
        private static void Duplicate()
        {
            Reject(()=>Switch(new[] {SwitchPin(0),SwitchPin(0)}),"duplicate physical switch terminal refused");
            Check(Switch().Pins.Select(p=>p.Id).Distinct().Count()==2,"duplicate refusal preserves distinct later fixture");
        }
        private static void CaseDistinct()
        {
            var a=SwitchPin(0);
            var b=SwitchPin(1);
            var p=Switch(new[] {new SwitchPackagePin("A",a.BodyAnchor,a.TerminalEnd,a.Diameter),new SwitchPackagePin("a",b.BodyAnchor,b.TerminalEnd,b.Diameter)});
            Check(p.Pins.Count==2,"case-distinct actual switch terminal identities preserved");
            Check(p.Pin("A").Id=="A","uppercase lookup exact");
            Check(p.Pin("a").Id=="a","lowercase lookup exact");
        }
        private static void CallerArray()
        {
            var pins=new[] {SwitchPin(0),SwitchPin(1)};
            var p=Switch(pins);
            pins[0]=null;
            Check(p.Pins[0]!=null,"caller array cannot null retained switch pin");
            Check(p.Pins[0].Id=="p0","caller array cannot rename retained switch pin");
            Check(p.Pins.Count==2,"caller array cannot resize retained switch inventory");
        }
        private static void CallerList()
        {
            var pins=new List<SwitchPackagePin> {SwitchPin(0),SwitchPin(1)};
            var p=Switch(pins);
            pins.Clear();
            Check(p.Pins.Count==2,"caller list clear cannot erase switch pins");
            Check(p.Pins.Last().Id=="p1","caller list clear retains final switch label");
        }
        private static void ReadOnly()
        {
            var p=Switch();
            var pins=(IList<SwitchPackagePin>)p.Pins;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins.Clear(),"switch pins externally read-only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins[0]=null,"switch entry replacement refused");
            Check(p.Pins.Count==2,"failed external mutations preserve switch inventory");
        }
        private static void ScalarPreflight()
        {
            var input=new PackageBoundaryFixture.Producer<SwitchPackagePin>(SwitchPin);
            Reject(()=>new SwitchPackageModel("fixture.switch",SwitchPackageStyle.Toggle,SwitchBodyMaterial.Polymer,double.NaN,.05,.02,.01,.01,.01,.5,input,Evidence),"invalid body size preflight before source enumeration");
            Check(input.Reads==0,"invalid switch body consumes no pins");
            Check(input.Enumerations==0,"invalid switch body does not open producer");
        }
        private static void InvalidEnums()
        {
            var input=new PackageBoundaryFixture.Producer<SwitchPackagePin>(SwitchPin);
            Reject(()=>new SwitchPackageModel("fixture.switch",(SwitchPackageStyle)999,SwitchBodyMaterial.Polymer,.05,.05,.02,.01,.01,.01,.5,input,Evidence),"unknown switch style preflight refused");
            Check(input.Enumerations==0,"unknown style cannot open external pin producer");
            Reject(()=>new SwitchPackageModel("fixture.switch",SwitchPackageStyle.Toggle,(SwitchBodyMaterial)999,.05,.05,.02,.01,.01,.01,.5,input,Evidence),"unknown switch material refused");
            Check(input.Reads==0,"unknown material consumes no external pins");
        }
        private static void AnchorOutside()
        {
            var p=SwitchPin(0);
            var outside=new SwitchPackagePin(p.Id,new SwitchPoint(.1,0,0),new SwitchPoint(.11,0,0),p.Diameter);
            Reject(()=>Switch(new[] {outside,SwitchPin(1)}),"bounded materialization does not relax actual body anchor fit");
            Check(Switch().Length==.05,"anchor refusal cannot trigger display-only resizing");
        }
        private static void CollidingEnds()
        {
            var a=SwitchPin(0);
            var b=SwitchPin(1);
            var collision=new SwitchPackagePin(b.Id,b.BodyAnchor,a.TerminalEnd,b.Diameter);
            Reject(()=>Switch(new[] {a,collision}),"bounded materialization retains endpoint collision refusal");
            Check(Switch().Pins[1].TerminalEnd.X==b.TerminalEnd.X,"collision refusal cannot move source endpoint");
        }
        private static void IndependentEvidence()
        {
            var p=Switch();
            Check(ReferenceEquals(p.Provenance,Evidence),"switch retains independently supplied immutable evidence");
            Check(p.Provenance.Source==SourceKind.UserDefined,"switch construction cannot promote assumed evidence");
            Check(p.Provenance.Reference.Contains("Unrun"),"switch fixture attribution explicitly unrun");
        }
        private static void Recovery()
        {
            Reject(()=>Switch(Array.Empty<SwitchPackagePin>()),"invalid intermediate switch refused");
            var p=Switch();
            Check(p.Pin("p0").Id=="p0","valid switch lookup available after refusal");
            Check(p.Pin("p1").Diameter==.0005,"recovery preserves SI terminal diameter");
            Reject(()=>p.Pin("missing"),"missing terminal cannot fall back to first two");
        }
    }
}
