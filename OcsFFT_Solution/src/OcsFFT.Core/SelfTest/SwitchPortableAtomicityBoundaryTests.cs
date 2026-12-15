using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPortableAtomicityBoundaryTests
    {
        public static void Run()
        {
            LateScalarRefusal();
            LatePinRefusal();
            LateCommandRefusal();
            SettingsRefusal();
            SupportRefusal();
            WriterUnknownSource();
            PhysicalUnknownSource();
            IndependentNoOp();
            IndependentChangedValue();
            ExportCannotInvalidatePlan();
            ExportCannotChangeWire();
            SourceRecordIsolation();
            DerivedReceiptIsolation();
            ClockAuthority();
            RoundtripAfterFailedEdit();
            SourceEvidenceAfterFailedWrite();
            EmptyPlanRoundtrip();
            ReorderedPinRoundtrip();
            ForeignSupportAcrossEdit();
            SourceTopologyAfterImport();
        }
        private static void LateScalarRefusal()
        {
            var source=Document();
            string before=source.ToJson();
            var root=Record(source);
            Setting(root,ContactSwitchModel.Keys.Last())["unit"]="invented";
            Refuse(root,"late scalar row refusal cannot partially adopt preceding valid coefficients");
            Check(source.ToJson()==before,"late scalar refusal preserves existing document");
        }
        private static void LatePinRefusal()
        {
            var source=Document();
            string before=source.ToJson();
            var root=Record(source);
            Pin(root,source.Assembly.Physical.Pins.Count-1)["diameter"]=0;
            Refuse(root,"late physical pin refusal cannot adopt partial geometry");
            Check(source.ToJson()==before,"late physical refusal leaves source document");
        }
        private static void LateCommandRefusal()
        {
            var source=Document();
            string before=source.ToJson();
            var root=Record(source);
            root["commands"].AsArray().Last().AsObject()["position"]=15;
            Refuse(root,"late invalid command cannot adopt prefix plan");
            Check(source.ToJson()==before,"late command refusal leaves source schedule");
        }
        private static void SettingsRefusal()
        {
            var source=Document();
            string before=source.ToJson();
            var root=Record(source);
            root["experiment"].AsObject()["method"]="invented";
            Refuse(root,"final experiment-field refusal cannot publish earlier parsed assembly");
            Check(source.ToJson()==before,"settings refusal cannot mutate original authority");
        }
        private static void SupportRefusal()
        {
            var source=Supported(.01,.1);
            string before=source.ToJson();
            var root=Record(source);
            Setting(root)["validitySupport"].AsObject()["minimum"]=.06;
            Refuse(root,"support excluding nominal refuses complete imported document");
            Check(source.ToJson()==before,"support refusal cannot clamp source coefficient");
        }
        private static void WriterUnknownSource()
        {
            var a=Assembly();
            var values=Inputs(a.Electrical);
            values["closedResistance"]=ParameterSpec.Exact("closedResistance","ohm",.05,new Provenance((SourceKind)999,"unknown source"));
            var m=Rebuild(a.Electrical,values:values);
            var source=Document(new SwitchEducationalAssembly(m,a.Physical,a.Bounce));
            Reject(()=>source.ToJson(),"writer refuses source enum reader cannot name");
            Check(source.Assembly.Electrical["closedResistance"].Typ==.05,"failed writer cannot change scalar value");
        }
        private static void PhysicalUnknownSource()
        {
            var a=Assembly();
            var p=a.Physical;
            var body=new SwitchPackageModel(p.Id,p.Style,p.BodyMaterial,p.Length,p.Width,p.Height,p.ActuatorLength,p.ActuatorWidth,p.ActuatorHeight,p.ActuatorAngleRadians,p.Pins,new Provenance((SourceKind)999,"unknown body source"));
            var doc=Document(new SwitchEducationalAssembly(a.Electrical,body,a.Bounce));
            Reject(()=>doc.ToJson(),"physical writer refuses unknown source enum too");
            Check(body.Pins.Count==3,"failed physical writer cannot clear actual terminals");
        }
        private static void IndependentNoOp()
        {
            var m=Supported(.01,.1).Assembly.Electrical;
            var next=m.With("closedResistance",.05,null);
            next["closedResistance"].Validity=null;
            CheckSupport(m["closedResistance"],.01,.1);
            CheckSupport(next["closedResistance"],.01,.1);
            Check(!ReferenceEquals(m,next),"no-op edit returns independent validated model");
        }
        private static void IndependentChangedValue()
        {
            var m=Supported(.01,.1).Assembly.Electrical;
            var next=m.With("closedResistance",.06,Evidence);
            next["closedResistance"].ValidWithinFrequency(1,1000);
            Check(next["closedResistance"].FrequencyValidity==null,"changed model still isolates scalar export");
            Check(m["closedResistance"].Typ==.05,"changed model cannot mutate original value");
            Check(next["closedResistance"].Typ==.06,"changed value retained only in returned model");
        }
        private static void ExportCannotInvalidatePlan()
        {
            var source=Document();
            int count=source.Plan.Edges.Count;
            source.Assembly.Electrical["operateDelay"].Validity=new ValidityRange("other","other",100,200);
            var rebuilt=new SwitchActuationPlan(source.Assembly.Electrical,source.Assembly.Bounce,source.Plan.Commands);
            Check(rebuilt.Edges.Count==count,"external scalar support cannot invalidate already validated plan model");
            Check(rebuilt.EndSeconds==source.Plan.EndSeconds,"external annotation cannot poison future schedule horizon");
        }
        private static void ExportCannotChangeWire()
        {
            var source=Supported(.01,null);
            string before=source.ToJson();
            foreach(var p in source.Assembly.Electrical.Parameters) p.Validity=null;
            Check(source.ToJson()==before,"bulk exported metadata mutation cannot erase portable support");
        }
        private static void SourceRecordIsolation()
        {
            var source=Document();
            var root=Record(source);
            Setting(root)["value"]=.06;
            var loaded=SwitchExperimentDocument.FromJson(root.ToJsonString());
            Check(loaded.Assembly.Electrical["closedResistance"].Typ==.06,"explicit record edit adopted by new model");
            Check(source.Assembly.Electrical["closedResistance"].Typ==.05,"record edit cannot mutate source model");
            Check(!ReferenceEquals(source.Plan.Model,loaded.Plan.Model),"loaded authority independently owned");
        }
        private static void DerivedReceiptIsolation()
        {
            var source=Document();
            var loaded=SwitchExperimentDocument.FromJson(source.ToJson());
            Check(!ReferenceEquals(source.Plan.Receipts[0],loaded.Plan.Receipts[0]),"separate imports own derived receipt instances");
            Check(source.Plan.Receipts[0].Id==loaded.Plan.Receipts[0].Id,"independent receipts retain exact command identity");
        }
        private static void ClockAuthority()
        {
            var source=Document();
            var loaded=SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Settings.DurationSeconds>loaded.Plan.EndSeconds,"loaded experiment horizon contains complete retained plan");
            Check(loaded.Plan.EndSeconds>=loaded.Plan.Commands.Last().Seconds,"loaded derived horizon contains last actual command");
            Check(loaded.Settings.StepSeconds==source.Settings.StepSeconds,"loaded clock not inferred from event spacing");
        }
        private static void RoundtripAfterFailedEdit()
        {
            var source=Supported(.01,.1);
            Reject(()=>source.Assembly.Electrical.With("closedResistance",.2,Evidence),"unsupported scalar edit refused");
            var loaded=SwitchExperimentDocument.FromJson(source.ToJson());
            CheckSupport(loaded.Assembly.Electrical["closedResistance"],.01,.1);
            Check(loaded.Assembly.Electrical["closedResistance"].Typ==.05,"failed edit cannot alter persisted nominal");
        }
        private static void SourceEvidenceAfterFailedWrite()
        {
            var source=Supported(quantity:new string('q',101));
            string evidence=source.Assembly.Electrical["closedResistance"].Provenance.Reference;
            Reject(()=>source.ToJson(),"unsupported metadata writer refused");
            Check(source.Assembly.Electrical["closedResistance"].Provenance.Reference==evidence,"failed writer cannot relabel evidence");
            Check(source.Plan.Commands.Count==2,"failed writer cannot truncate retained actuation history");
        }
        private static void EmptyPlanRoundtrip()
        {
            var source=Document(commands:Array.Empty<SwitchActuationCommand>());
            var loaded=SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Plan.Commands.Count==0,"explicit empty plan portable without injecting examples");
            Check(loaded.Plan.EndSeconds==0,"empty imported plan retains zero horizon");
            Check(loaded.Assembly.Electrical.Routes.Count==2,"empty plan cannot erase retained topology");
        }
        private static void ReorderedPinRoundtrip()
        {
            var a=Assembly();
            var p=a.Physical;
            var body=new SwitchPackageModel(p.Id,p.Style,p.BodyMaterial,p.Length,p.Width,p.Height,p.ActuatorLength,p.ActuatorWidth,p.ActuatorHeight,p.ActuatorAngleRadians,p.Pins.Reverse(),p.Provenance);
            var source=Document(new SwitchEducationalAssembly(a.Electrical,body,a.Bounce));
            var loaded=SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Assembly.Physical.Pins.First().Id==p.Pins.Last().Id,"portable physical declaration order retained without remap");
            Check(loaded.Assembly.Electrical.TerminalIds.SequenceEqual(a.Electrical.TerminalIds),"physical declaration order cannot rewrite electrical topology");
        }
        private static void ForeignSupportAcrossEdit()
        {
            var source=Supported(null,.1);
            var a=source.Assembly;
            var model=a.Electrical.With("operateDelay",.002,Evidence);
            var doc=Document(new SwitchEducationalAssembly(model,a.Physical,a.Bounce));
            var loaded=SwitchExperimentDocument.FromJson(doc.ToJson());
            CheckSupport(loaded.Assembly.Electrical["closedResistance"],null,.1);
            Check(loaded.Assembly.Electrical["operateDelay"].Typ==.002,"independent changed timing retained with untouched foreign support");
        }
        private static void SourceTopologyAfterImport()
        {
            var source=Document();
            string[] pins=source.Assembly.Electrical.TerminalIds.ToArray();
            var loaded=SwitchExperimentDocument.FromJson(source.ToJson());
            Check(source.Assembly.Electrical.TerminalIds.SequenceEqual(pins),"successful import cannot alter source terminal inventory");
            Check(loaded.Assembly.Electrical.TerminalIds.SequenceEqual(pins),"new document retains exact source terminal inventory");
        }
    }
}
