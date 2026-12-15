using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentedPinInventoryBudgetTests
    {
        public static void Run()
        {
            ExactInventory();
            NullInventory();
            NullHead();
            NullTail();
            EmptyInventory();
            MissingTerminal();
            AdditionalTerminal();
            ReorderedInventory();
            DuplicateIdentity();
            DuplicateNumber();
            UnknownIdentity();
            CaseMismatch();
            TooManyPins();
            InfinitePins();
            OnePassPins();
            ThrowingPins();
            CallerArray();
            CallerList();
            NumberBounds();
            LabelBounds();
            CoordinateBounds();
            NonfiniteCoordinates();
            DegenerateLead();
            ExcessiveLead();
            AllFamilies();
            MaximumConnector();
        }
        private static InstrumentedPin Change(InstrumentedPin p,string id=null,int? number=null)
        {
            return new InstrumentedPin(id??p.Id,number??p.Number,p.X,p.Y,p.Z,p.EndX,p.EndY,p.EndZ);
        }
        private static void ExactInventory()
        {
            var source=Package();
            var copy=Copy(source,source.Pins);
            Check(copy.Pins.Count==2,"exact NTC physical inventory accepted");
            Check(copy.Pins[0].Id=="1","exact NTC first terminal retained");
            Check(copy.Pins[1].Id=="2","exact NTC last terminal retained");
            Check(copy.Family==source.Family,"copy retains instrumented family contract");
            Check(copy.Id==source.Id,"copy retains physical package identity");
        }
        private static void NullInventory()
        {
            var source=Package();
            Reject(()=>Copy(source,null),"null instrumented pin inventory refused before materialization");
            Check(source.Pins.Count==2,"null refusal cannot clear existing package pins");
        }
        private static void NullHead()
        {
            var source=Package();
            Reject(()=>Copy(source,new[] {null,source.Pins[1]}),"null first physical terminal refused");
            Check(source.Pins[0].Id=="1","null terminal refusal cannot overwrite source head");
        }
        private static void NullTail()
        {
            var source=Package();
            Reject(()=>Copy(source,new[] {source.Pins[0],null}),"null last physical terminal refused");
            Check(source.Pins[1].Id=="2","null terminal refusal cannot overwrite source tail");
        }
        private static void EmptyInventory()
        {
            var source=Package();
            Reject(()=>Copy(source,Array.Empty<InstrumentedPin>()),"empty inventory cannot satisfy NTC contract");
            Check(source.Pins.Count==2,"empty inventory cannot remove existing physical leads");
        }
        private static void MissingTerminal()
        {
            var source=Package();
            Reject(()=>Copy(source,source.Pins.Take(1)),"incomplete instrumented inventory refused");
            Check(source.Pins.Count==2,"missing-terminal refusal keeps existing count");
        }
        private static void AdditionalTerminal()
        {
            var source=Package();
            Reject(()=>Copy(source,source.Pins.Concat(new[] {source.Pins[0]})),"extra terminal cannot be silently omitted");
            Check(source.Pins.Count==2,"extra-terminal refusal cannot append to existing package");
        }
        private static void ReorderedInventory()
        {
            var source=Package();
            Reject(()=>Copy(source,source.Pins.Reverse()),"instrumented physical order must match explicit electrical contract");
            Check(source.Pins[0].Id=="1","reorder refusal does not sort source inventory");
            Check(source.Pins[1].Id=="2","reorder refusal retains source last terminal");
        }
        private static void DuplicateIdentity()
        {
            var source=Package();
            var pins=new[] {source.Pins[0],Change(source.Pins[1],id:"1")};
            Reject(()=>Copy(source,pins),"duplicate instrumented label cannot hide missing electrical terminal");
            Check(source.Pins[1].Id=="2","duplicate-label refusal cannot rename source terminal");
        }
        private static void DuplicateNumber()
        {
            var source=Package();
            var pins=new[] {source.Pins[0],Change(source.Pins[1],number:source.Pins[0].Number)};
            Reject(()=>Copy(source,pins),"duplicate physical pin number refused");
            Check(source.Pins[0].Number!=source.Pins[1].Number,"source numbering remains distinct");
        }
        private static void UnknownIdentity()
        {
            var source=Package();
            Reject(()=>Copy(source,new[] {Change(source.Pins[0],id:"X"),source.Pins[1]}),"unknown label cannot substitute declared pin");
            Check(source.Pins[0].Id=="1","unknown label cannot rewrite original inventory");
        }
        private static void CaseMismatch()
        {
            var source=Package(InstrumentedFamily.Photodiode);
            var pins=source.Pins.Select((p,i)=>i==0?Change(p,id:"a"):p);
            Reject(()=>Copy(source,pins),"instrumented pin contract is ordinal case-sensitive");
            Check(source.Pins[0].Id=="A","case refusal cannot normalize source anode label");
        }
        private static void TooManyPins()
        {
            var source=Package();
            var pins=new Producer<InstrumentedPin>(i=>source.Pins[i%2],33);
            Reject(()=>Copy(source,pins),"33rd instrumented pin refused before family validation");
            Check(pins.Reads==33,"instrumented producer stops at first excess item");
            Check(pins.Disposed,"over-budget instrumented producer disposed");
            Check(pins.Enumerations==1,"over-budget instrumented producer not repeated");
        }
        private static void InfinitePins()
        {
            var source=Package();
            var pins=new Producer<InstrumentedPin>(i=>source.Pins[i%2]);
            Reject(()=>Copy(source,pins),"infinite instrumented pin stream bounded");
            Check(pins.Reads==33,"infinite instrumented stream stops at 33");
            Check(pins.Disposed,"infinite instrumented producer disposed after refusal");
            Check(source.Pins.Count==2,"infinite copy cannot mutate source pin count");
        }
        private static void OnePassPins()
        {
            var source=Package();
            var pins=new Producer<InstrumentedPin>(i=>source.Pins[i],2);
            var copy=Copy(source,pins);
            Check(copy.Pins.Count==2,"valid one-pass instrumented inventory accepted");
            Check(pins.Reads==2,"valid producer consumes exact inventory");
            Check(pins.Enumerations==1,"valid instrumented producer not re-enumerated");
            Check(pins.Disposed,"successful instrumented pin producer disposed");
        }
        private static void ThrowingPins()
        {
            var source=Package();
            var pins=new Producer<InstrumentedPin>(i=>source.Pins[i],2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Copy(source,pins),"instrumented pin producer failure propagates");
            Check(pins.Reads==2,"throwing instrumented producer stops at failure");
            Check(pins.Disposed,"throwing instrumented pin producer disposed");
            Check(source.Pins[1].Id=="2","throwing copy cannot change original terminal");
        }
        private static void CallerArray()
        {
            var source=Package();
            var pins=source.Pins.ToArray();
            var copy=Copy(source,pins);
            pins[0]=null;
            Check(copy.Pins[0]!=null,"caller replacing array entry cannot null retained pin");
            Check(copy.Pins[0].Id=="1","caller replacing entry cannot rename retained pin");
            Check(copy.Pins.Count==2,"caller array mutation cannot change retained count");
        }
        private static void CallerList()
        {
            var source=Package();
            var pins=source.Pins.ToList();
            var copy=Copy(source,pins);
            pins.Clear();
            Check(copy.Pins.Count==2,"caller clearing list cannot remove retained pins");
            Check(copy.Pins[1].Id=="2","caller clear cannot erase final terminal label");
        }
        private static void NumberBounds()
        {
            Reject(()=>new InstrumentedPin("p",0,0,0,0,.001,0,0),"physical pin number zero refused");
            Reject(()=>new InstrumentedPin("p",65,0,0,0,.001,0,0),"physical pin number above 64 refused");
            Check(new InstrumentedPin("p",1,0,0,0,.001,0,0).Number==1,"minimum supported physical pin number accepted");
            Check(new InstrumentedPin("p",64,0,0,0,.001,0,0).Number==64,"maximum supported physical pin number accepted");
        }
        private static void LabelBounds()
        {
            Reject(()=>new InstrumentedPin(null,1,0,0,0,.001,0,0),"null instrumented terminal label refused");
            Reject(()=>new InstrumentedPin(" ",1,0,0,0,.001,0,0),"blank instrumented terminal label refused");
            Reject(()=>new InstrumentedPin(new string('x',41),1,0,0,0,.001,0,0),"oversized instrumented terminal label refused");
            Check(new InstrumentedPin(new string('x',40),1,0,0,0,.001,0,0).Id.Length==40,"maximum instrumented label accepted");
        }
        private static void CoordinateBounds()
        {
            Reject(()=>new InstrumentedPin("p",1,.50001,0,0,.49,0,0),"anchor outside supported metre envelope refused");
            Reject(()=>new InstrumentedPin("p",1,0,0,0,.50001,0,0),"end outside supported metre envelope refused");
            var pin=new InstrumentedPin("p",1,.5,0,0,.49,0,0);
            Check(pin.X==.5,"finite coordinate boundary accepted");
            Check(pin.EndX==.49,"finite coordinate boundary retains lead end");
        }
        private static void NonfiniteCoordinates()
        {
            Reject(()=>new InstrumentedPin("p",1,double.NaN,0,0,.001,0,0),"NaN physical anchor refused");
            Reject(()=>new InstrumentedPin("p",1,0,0,0,double.PositiveInfinity,0,0),"infinite physical end refused");
            Reject(()=>new InstrumentedPin("p",1,0,0,0,0,0,double.NegativeInfinity),"negative infinite physical end refused");
        }
        private static void DegenerateLead()
        {
            Reject(()=>new InstrumentedPin("p",1,0,0,0,0,0,0),"coincident anchor/end refused");
            Reject(()=>new InstrumentedPin("p",1,0,0,0,.000001,0,0),"unsupported microscopic exposed lead refused");
            Check(new InstrumentedPin("p",1,0,0,0,.001,0,0).EndX==.001,"ordinary physical exposed lead retained");
        }
        private static void ExcessiveLead()
        {
            Reject(()=>new InstrumentedPin("p",1,0,0,0,.20001,0,0),"lead beyond explicit length support refused");
            var pin=new InstrumentedPin("p",1,0,0,0,.2,0,0);
            Check(pin.EndX==.2,"maximum supported physical lead length retained");
            Check(pin.X==0,"maximum lead length cannot move anchor");
        }
        private static void AllFamilies()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var source=Package(family);
                var copy=Copy(source,source.Pins);
                Check(copy.Family==family,"existing family contract survives bounded inventory repair");
                Check(copy.Pins.Count==source.Pins.Count,"existing family retains full pin cardinality");
                Check(copy.Pins.Select(p=>p.Id).SequenceEqual(source.Pins.Select(p=>p.Id)),"existing family retains explicit physical pin order");
                Check(copy.MaximumSpan==source.MaximumSpan,"existing family actual body/lead span retained");
            }
        }
        private static void MaximumConnector()
        {
            var source=InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,16);
            var copy=Copy(source,source.Pins);
            Check(copy.Pins.Count==32,"maximum supported connector physical count accepted");
            Check(copy.Pins[0].Id=="P1.A","maximum connector retains first endpoint");
            Check(copy.Pins[31].Id=="P16.B","maximum connector retains last endpoint");
            Check(copy.MovingClearance==source.MovingClearance,"bounded copy retains connector moving clearance");
        }
    }
}
