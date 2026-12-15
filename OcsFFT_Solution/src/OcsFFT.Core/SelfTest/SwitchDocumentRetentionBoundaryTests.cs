using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchDocumentRetentionBoundaryTests
    {
        public static void Run()
        {
            EveryStyle();
            EveryAction();
            TransferModes();
            IndependentPoles();
            MultiplePositions();
            PhysicalDimensions();
            ActuatorDimensions();
            EndpointCoordinates();
            RouteIdentities();
            ScalarValues();
            ScalarEvidence();
            PhysicalEvidence();
            Commands();
            Bounce();
            Settings();
            BindingIdentity();
            IndependentReads();
            SourceUnchanged();
            DerivedSchedule();
            Description();
            SupportedSource();
            SupportedPhysical();
        }
        private static SwitchExperimentDocument R(SwitchExperimentDocument p) => SwitchExperimentDocument.FromJson(p.ToJson());
        private static void EveryStyle()
        {
            foreach(var style in Enum.GetValues<SwitchPackageStyle>())
            {
                var p=Document(Assembly(style));
                var next=R(p);
                Check(next.Assembly.Physical.Style==style,"all existing switch styles retain physical identity");
                Check(next.Assembly.Electrical.Action==p.Assembly.Electrical.Action,"style roundtrip retains actual action");
                Check(next.ToJson()==p.ToJson(),"existing style canonical roundtrip");
            }
        }
        private static void EveryAction()
        {
            foreach(var action in Enum.GetValues<ContactSwitchAction>())
            {
                var style=action==ContactSwitchAction.IndependentBank?SwitchPackageStyle.DipBank:action==ContactSwitchAction.MagneticHysteresis?SwitchPackageStyle.GlassReed:SwitchPackageStyle.PushButton;
                var p=Document(Assembly(style,action:action));
                var next=R(p);
                Check(next.Assembly.Electrical.Action==action,"all existing action types retain semantics");
                Check(next.Plan.Receipts.Count==p.Plan.Receipts.Count,"action roundtrip preserves command accounting");
            }
        }
        private static void TransferModes()
        {
            foreach(var transfer in Enum.GetValues<ContactTransfer>())
            {
                var a=SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle,transfer:transfer);
                var p=Document(a);
                var next=R(p);
                Check(next.Assembly.Electrical.Transfer==transfer,"explicit transfer mode retained");
                Check(next.Plan.Edges.Count==p.Plan.Edges.Count,"transfer mode retains actual schedule cardinality");
            }
        }
        private static void IndependentPoles()
        {
            var p=Document(Assembly(SwitchPackageStyle.DipBank,poles:8));
            var next=R(p);
            Check(next.Assembly.Electrical.PoleCount==8,"maximum educational bank poles retained");
            Check(next.Assembly.Physical.Pins.Count==16,"eight independent bank paths retain sixteen actual terminals");
            Check(next.Plan.Commands.Count==8,"bank command retains explicit per-pole selection");
        }
        private static void MultiplePositions()
        {
            var p=Document(Assembly(SwitchPackageStyle.Rotary,positions:8));
            var next=R(p);
            Check(next.Assembly.Electrical.PositionCount==8,"maximum educational selector positions retained");
            Check(next.Assembly.Electrical.Routes.Count==8,"all selector throws retained");
            Check(next.Plan.PositionAt(0,next.Plan.EndSeconds)==0,"complete example returns selector to explicit rest");
        }
        private static void PhysicalDimensions()
        {
            var p=Document();
            var a=p.Assembly.Physical;
            var b=R(p).Assembly.Physical;
            Check(a.Length==b.Length,"independent body length retained exactly");
            Check(a.Width==b.Width,"independent body width retained exactly");
            Check(a.Height==b.Height,"independent body height retained exactly");
            Check(a.BodyMaterial==b.BodyMaterial,"independent material retained");
        }
        private static void ActuatorDimensions()
        {
            var p=Document();
            var a=p.Assembly.Physical;
            var b=R(p).Assembly.Physical;
            Check(a.ActuatorLength==b.ActuatorLength,"actuator length retained");
            Check(a.ActuatorWidth==b.ActuatorWidth,"actuator width retained");
            Check(a.ActuatorHeight==b.ActuatorHeight,"actuator height retained");
            Check(a.ActuatorAngleRadians==b.ActuatorAngleRadians,"actuator angular travel retained");
        }
        private static void EndpointCoordinates()
        {
            var p=Document();
            var next=R(p);
            foreach(var pin in p.Assembly.Physical.Pins)
            {
                var loaded=next.Assembly.Physical.Pin(pin.Id);
                Near(pin.BodyAnchor.Distance(loaded.BodyAnchor),0,"actual body anchor retained");
                Near(pin.TerminalEnd.Distance(loaded.TerminalEnd),0,"actual exposed endpoint retained");
                Check(pin.Diameter==loaded.Diameter,"actual lead diameter retained");
            }
        }
        private static void RouteIdentities()
        {
            var p=Document();
            var next=R(p);
            for(int i=0;i<p.Assembly.Electrical.Routes.Count;i++)
            {
                var a=p.Assembly.Electrical.Routes[i];
                var b=next.Assembly.Electrical.Routes[i];
                Check(a.Id==b.Id,"route identity retained rather than inferred index");
                Check(a.CommonPin==b.CommonPin&&a.ThrowPin==b.ThrowPin,"route terminal map retained exactly");
                Check(a.Pole==b.Pole&&a.Throw==b.Throw,"route pole/throw indices retained");
                Check(a.ClosedPositions.SequenceEqual(b.ClosedPositions),"explicit closure membership retained");
            }
        }
        private static void ScalarValues()
        {
            var p=Document();
            var next=R(p);
            foreach(string key in ContactSwitchModel.Keys)
            {
                var a=p.Assembly.Electrical[key];
                var b=next.Assembly.Electrical[key];
                Check(a.Typ==b.Typ,"every exact switch coefficient retained");
                Check(a.Unit==b.Unit,"every exact switch SI unit retained");
                Check(b.IsExact,"portable scalar cannot become uncertain");
            }
        }
        private static void ScalarEvidence()
        {
            var a=Assembly();
            var values=Inputs(a.Electrical);
            var evidence=new Provenance(SourceKind.UserDefined,"scalar source","page",4,"revision");
            values["closedResistance"]=ParameterSpec.Exact("closedResistance","ohm",.05,evidence);
            var m=Rebuild(a.Electrical,values:values);
            var next=R(Document(new SwitchEducationalAssembly(m,a.Physical,a.Bounce))).Assembly.Electrical["closedResistance"];
            Check(next.Provenance.Reference=="scalar source","scalar evidence reference retained");
            Check(next.Provenance.PageOrFigure=="page","scalar evidence page retained");
            Check(next.Provenance.Revision=="revision","scalar evidence revision retained");
            Check(next.Provenance.UncertaintyPct==4,"scalar evidence uncertainty retained independently of exactness");
        }
        private static void PhysicalEvidence()
        {
            var p=Document();
            var next=R(p);
            Check(next.Assembly.Physical.Provenance.Reference==p.Assembly.Physical.Provenance.Reference,"physical evidence retained independently");
            Check(next.Assembly.Physical.Provenance.Source==SourceKind.UserDefined,"representative body evidence not promoted");
            Check(next.Assembly.Physical.Provenance.Reference.Contains("no manufacturer"),"physical qualification limitation retained");
        }
        private static void Commands()
        {
            var p=Document();
            var next=R(p);
            for(int i=0;i<p.Plan.Commands.Count;i++)
            {
                var a=p.Plan.Commands[i];
                var b=next.Plan.Commands[i];
                Check(a.Id==b.Id&&a.Seconds==b.Seconds,"command identity and physical time retained");
                Check(a.Kind==b.Kind&&a.Position==b.Position,"command kind and explicit target retained");
                Check(a.Pole==b.Pole&&a.FieldTesla==b.FieldTesla,"command optional pole/field retained");
            }
        }
        private static void Bounce()
        {
            var p=Document();
            var next=R(p);
            Check(next.Assembly.Bounce.NormalizedToggleTimes.SequenceEqual(p.Assembly.Bounce.NormalizedToggleTimes),"actual retained bounce sequence portable");
            Check(ReferenceEquals(next.Assembly.Bounce,next.Plan.Bounce),"loaded plan references loaded bounce authority");
        }
        private static void Settings()
        {
            var p=Document();
            var a=p.Settings;
            var b=R(p).Settings;
            Check(a.Load==b.Load,"load network kind retained");
            Check(a.SupplyVolts==b.SupplyVolts,"source voltage retained");
            Check(a.SourceResistance==b.SourceResistance,"source resistance retained");
            Check(a.LoadResistance==b.LoadResistance,"load resistance retained");
            Check(a.StorageValue==b.StorageValue,"explicit storage coefficient retained");
            Check(a.BleederResistance==b.BleederResistance,"explicit storage leakage retained");
            Check(a.AmbientCelsius==b.AmbientCelsius,"imposed ambient retained");
            Check(a.StepSeconds==b.StepSeconds&&a.DurationSeconds==b.DurationSeconds,"configured clock retained");
            Check(a.Method==b.Method,"configured integration method retained without executing it");
        }
        private static void BindingIdentity()
        {
            var next=R(Document());
            Check(ReferenceEquals(next.Assembly.Electrical,next.Plan.Model),"loaded model identity authoritative for loaded plan");
            next.Assembly.Physical.RequireBinding(next.Plan.Model);
            Check(next.Assembly.Physical.Pins.Count==next.Plan.Model.TerminalIds.Count,"loaded physical/electrical inventory complete");
        }
        private static void IndependentReads()
        {
            string wire=Document().ToJson();
            var a=SwitchExperimentDocument.FromJson(wire);
            var b=SwitchExperimentDocument.FromJson(wire);
            Check(!ReferenceEquals(a,b),"independent imports own document instances");
            Check(!ReferenceEquals(a.Assembly.Electrical,b.Assembly.Electrical),"independent imports own electrical models");
            a.Assembly.Electrical["closedResistance"].Validity=new ValidityRange("other","other",null,null);
            Check(b.Assembly.Electrical["closedResistance"].Validity==null,"one imported export cannot annotate another import");
        }
        private static void SourceUnchanged()
        {
            var p=Document();
            string before=p.ToJson();
            var loaded=R(p);
            loaded.Assembly.Electrical["closedResistance"].ValidWithinFrequency(1,1000);
            Check(p.ToJson()==before,"loaded export annotation cannot mutate source document");
            Check(loaded.ToJson()==before,"loaded export annotation cannot mutate loaded document either");
        }
        private static void DerivedSchedule()
        {
            var p=Document();
            var next=R(p);
            Check(next.Plan.Edges.Select(e=>e.Seconds).SequenceEqual(p.Plan.Edges.Select(e=>e.Seconds)),"derived contact event times rebuilt from retained inputs");
            Check(next.Plan.Edges.Select(e=>e.ClosedAfter).SequenceEqual(p.Plan.Edges.Select(e=>e.ClosedAfter)),"derived contact states retain exact event sequence");
            Check(next.Plan.EndSeconds==p.Plan.EndSeconds,"derived complete horizon retained");
        }
        private static void Description()
        {
            var p=R(Document());
            string text=p.Assembly.Electrical.Describe();
            Check(text.Contains("No arc"),"portable model description cannot imply arc simulation");
            Check(text.Contains("kinematic"),"portable actuator description discloses prescribed mechanics");
        }
        private static void SupportedSource()
        {
            var p=Supported(.01,null);
            var next=R(p);
            CheckSupport(next.Assembly.Electrical["closedResistance"],.01,null);
            Check(next.Plan.Commands.Count==p.Plan.Commands.Count,"support extension cannot invent commands");
        }
        private static void SupportedPhysical()
        {
            var p=Supported();
            var next=R(p);
            Check(next.Assembly.Physical.Length==p.Assembly.Physical.Length,"support extension cannot resize independent physical body");
            Check(next.Assembly.Physical.Pins.Select(x=>x.Id).SequenceEqual(p.Assembly.Physical.Pins.Select(x=>x.Id)),"support extension cannot remap actual physical pins");
        }
    }
}
