using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentPresentationTests
    {
        public static void Run()
        {
            LayoutPermission();
            NoChangePermission();
            RotationPermission();
            RejectMetadata();
            RejectState();
            RejectPlacements();
            RejectValues();
            RejectAmbient();
            CombinedChangeNotPermission();
            StalePermission();
            PrivatePermission();
            NullDocuments();
            LayoutOnlyHost();
        }
        private static void LayoutPermission()
        {
            var source=Source();
            var candidate=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            Check(BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"layout-only candidate gets narrow presentation permission");
            Check(update!=null&&update.ChangesLayout,"permission records real layout change");
            Near(update.Layout(source).Y(Scope),.4,"permission exposes exact authorized layout");
            Check(update.MatchesAfter(candidate),"permission verifies complete adopted document");
            Check(!update.MatchesAfter(source),"permission does not mistake old document for applied update");
            Near(source.InstrumentLayout.Y(Scope),.132,"preparing permission never mutates live layout");
        }
        private static void NoChangePermission()
        {
            var source=Source();
            Check(BenchInstrumentPresentationUpdate.TryPrepare(source,source,out var update),"equal documents can use no-op presentation path");
            Check(!update.ChangesLayout,"equal-document permission is not a movement");
            Layout(update.Layout(source),source.InstrumentLayout,"equal-document permission yields identical layout");
            Check(update.MatchesAfter(source),"equal document already satisfies no-op readback");
        }
        private static void RotationPermission()
        {
            foreach(string id in Instruments)
            {
                var source=Source();
                var candidate=BenchInstrumentMotion.Rotate(source,id,90).After();
                Check(BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"body rotation is layout-only presentation update");
                Near(update.Layout(source).Angle(id),90,"rotation permission preserves exact heading");
                Near(update.Layout(source).X(id),source.InstrumentLayout.X(id),"rotation permission cannot translate X");
                Near(update.Layout(source).Y(id),source.InstrumentLayout.Y(id),"rotation permission cannot translate Y");
            }
        }
        private static void RejectMetadata()
        {
            var source=Source();
            var candidate=ProjectPhysicalEdits.Copy(source);
            candidate.Title="metadata-only edit";
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"metadata edit must use full document adoption");
            Check(update==null,"rejected metadata edit gets no layout permission");
            candidate=ProjectPhysicalEdits.Copy(source);
            candidate.AppVersion="new version";
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out update),"app-version edit cannot bypass adoption");
            Check(update==null,"rejected version edit leaves no permission");
        }
        private static void RejectState()
        {
            var source=Source();
            var candidate=ProjectPhysicalEdits.Copy(source);
            candidate.State=null;
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"saved-state invalidation is not layout-only");
            Check(update==null,"saved-state edit cannot get runtime-preserving shortcut");
            candidate=ProjectPhysicalEdits.Copy(source);
            candidate.State.Set(new StateVariableId("saved.capacitor.voltage"),2);
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out update),"new saved-state values cannot bypass adoption");
            Check(update==null,"new saved-state value has no layout permission");
        }
        private static void RejectPlacements()
        {
            var source=WorkbenchCommandFixture.Native();
            var candidate=ProjectPhysicalEdits.Copy(source);
            candidate.Placements.Set(CarrierBoundaryFixture.Owner,new Placement(.23,.12,.03,.3));
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"electronic package pose is not instrument layout");
            Check(update==null,"package placement edit cannot receive instrument shortcut");
            Check(source.Placements.TryGet(CarrierBoundaryFixture.Owner,out var pose)&&pose.X==.2,"permission inspection leaves actual component pose intact");
        }
        private static void RejectValues()
        {
            var source=WorkbenchCommandFixture.Native();
            var candidate=ProjectPhysicalEdits.Copy(source);
            candidate.Values.Set(CarrierBoundaryFixture.Owner,WorkbenchCommandFixture.Resistor(1234));
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"parameter edit cannot use instrument-only adoption");
            Check(update==null,"parameter edit gets no runtime-preserving layout shortcut");
            Check(WorkbenchCommandFixture.Value(source).Primary.Typ!=1234,"permission inspection leaves source parameter unchanged");
        }
        private static void RejectAmbient()
        {
            var source=Source();
            var candidate=ProjectPhysicalEdits.Copy(source);
            candidate.AmbientCelsius=35;
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"ambient change is not a body-presentation edit");
            Check(update==null,"ambient edit cannot preserve old runtime via layout shortcut");
            candidate=ProjectPhysicalEdits.Copy(source);
            candidate.State.ModelVersions["instrument.presentation.test"]=3;
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out update),"model-version change cannot bypass document adoption");
            Check(update==null,"compatibility edit gets no presentation permission");
        }
        private static void CombinedChangeNotPermission()
        {
            var source=Source();
            var candidate=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            candidate.Title="layout plus metadata";
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"one allowed section does not excuse another changed section");
            Check(update==null,"combined layout and metadata yields no narrow permission");
            candidate=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            candidate.State=null;
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out update),"layout plus state invalidation requires full adoption");
            Check(update==null,"combined state edit cannot preserve runtime objects by shortcut");
        }
        private static void StalePermission()
        {
            var source=Source();
            var candidate=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update);
            var newer=ProjectPhysicalEdits.Copy(source);
            newer.Title="changed after permission preparation";
            Bad(()=>update.Layout(newer),"narrow permission rechecks complete original at use time");
            Check(!update.MatchesAfter(newer),"newer metadata cannot be mistaken for successful layout readback");
            Near(newer.InstrumentLayout.Y(Scope),.132,"stale layout permission never mutates authoritative document");
        }
        private static void PrivatePermission()
        {
            var source=Source();
            var candidate=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update);
            var exported=update.Layout(source);
            Check(exported.TryPlace(Scope,-.145,.5),"layout permission export independently mutable");
            Near(update.Layout(source).Y(Scope),.4,"export mutation cannot rewrite authorized destination");
            Check(candidate.InstrumentLayout.TryPlace(Scope,-.145,.45),"caller candidate alias independently mutable");
            Near(update.Layout(source).Y(Scope),.4,"candidate alias cannot rewrite permission");
            Check(!update.MatchesAfter(candidate),"mutated candidate alias fails exact readback");
        }
        private static void NullDocuments()
        {
            Bad(()=>BenchInstrumentPresentationUpdate.TryPrepare(null,Source(),out _),"null original cannot receive presentation permission");
            Bad(()=>BenchInstrumentPresentationUpdate.TryPrepare(Source(),null,out _),"null candidate cannot receive presentation permission");
            var source=Source();
            BenchInstrumentPresentationUpdate.TryPrepare(source,source,out var update);
            Bad(()=>update.Layout(null),"null authoritative document cannot consume permission");
        }
        private static void LayoutOnlyHost()
        {
            var source=Source();
            var candidate=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            var liveScope=source.Scope;
            var liveSupply=source.DcSupply;
            var liveGenerator=source.Generator;
            var liveState=source.State;
            Check(BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var update),"host obtains narrow layout permission");
            source.InstrumentLayout=update.Layout(source);
            Check(update.MatchesAfter(source),"replacing only layout satisfies whole-document readback");
            Check(ReferenceEquals(source.Scope,liveScope),"layout-only host preserves live oscilloscope object");
            Check(ReferenceEquals(source.DcSupply,liveSupply),"layout-only host preserves live supply object");
            Check(ReferenceEquals(source.Generator,liveGenerator),"layout-only host preserves live generator object");
            Check(ReferenceEquals(source.State,liveState),"layout-only host preserves live saved-state object");
            Near(source.InstrumentLayout.Y(Scope),.4,"layout-only host adopts requested body destination");
        }
    }
}
