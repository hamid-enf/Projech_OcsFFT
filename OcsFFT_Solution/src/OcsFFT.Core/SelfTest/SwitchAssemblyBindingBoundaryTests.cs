using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchAssemblyBindingBoundaryTests
    {
        public static void Run()
        {
            ExactBinding();
            ReorderedPins();
            MissingPin();
            UnknownPin();
            CaseMismatch();
            NullModel();
            ExcessTravel();
            ExactTravel();
            BankAction();
            ReedAction();
            NullElectrical();
            NullPhysical();
            NullBounce();
            DocumentNullAssembly();
            DocumentNullPlan();
            DocumentNullSettings();
            ForeignElectrical();
            ForeignBounce();
            ExactHorizon();
            ShortHorizon();
            IndependentTopology();
            FailedBindingRecovery();
        }
        private static SwitchPackageModel Copy(SwitchPackageModel p,System.Collections.Generic.IEnumerable<SwitchPackagePin> pins)
        {
            return new SwitchPackageModel(p.Id,p.Style,p.BodyMaterial,p.Length,p.Width,p.Height,p.ActuatorLength,p.ActuatorWidth,p.ActuatorHeight,p.ActuatorAngleRadians,pins,p.Provenance);
        }
        private static void ExactBinding()
        {
            var a=Assembly();
            a.Physical.RequireBinding(a.Electrical);
            Check(a.Physical.Pins.Count==a.Electrical.TerminalIds.Count,"exact physical inventory satisfies electrical terminal set");
            Check(a.Physical.Pins.All(p=>a.Electrical.TerminalIds.Contains(p.Id)),"binding covers every actual physical terminal");
        }
        private static void ReorderedPins()
        {
            var a=Assembly();
            var p=Copy(a.Physical,a.Physical.Pins.Reverse());
            p.RequireBinding(a.Electrical);
            Check(p.Pins[0].Id==a.Physical.Pins.Last().Id,"set binding cannot silently reorder physical declarations");
            Check(p.Pins.Count==a.Electrical.TerminalIds.Count,"permuted complete binding remains exact");
        }
        private static void MissingPin()
        {
            var a=Assembly();
            var p=Copy(a.Physical,a.Physical.Pins.Skip(1));
            Reject(()=>p.RequireBinding(a.Electrical),"missing physical common terminal cannot be inferred");
            Check(a.Physical.Pins.Count==3,"failed binding leaves source inventory");
        }
        private static void UnknownPin()
        {
            var a=Assembly();
            var pins=a.Physical.Pins.ToArray();
            var first=pins[0];
            pins[0]=new SwitchPackagePin("unknown",first.BodyAnchor,first.TerminalEnd,first.Diameter);
            var p=Copy(a.Physical,pins);
            Reject(()=>p.RequireBinding(a.Electrical),"unknown physical label cannot cover missing electrical common");
        }
        private static void CaseMismatch()
        {
            var a=Assembly();
            var pins=a.Physical.Pins.ToArray();
            var first=pins[0];
            pins[0]=new SwitchPackagePin(first.Id.ToUpperInvariant(),first.BodyAnchor,first.TerminalEnd,first.Diameter);
            Reject(()=>Copy(a.Physical,pins).RequireBinding(a.Electrical),"binding identity ordinal case-sensitive");
        }
        private static void NullModel()
        {
            var a=Assembly();
            Reject(()=>a.Physical.RequireBinding(null),"physical binding requires explicit electrical model");
            Check(a.Physical.Pins.Count==3,"null binding cannot clear physical inventory");
        }
        private static void ExcessTravel()
        {
            var a=Assembly(SwitchPackageStyle.PushButton);
            var m=a.Electrical.With("travelMetres",a.Physical.ActuatorHeight*.9,Evidence);
            Reject(()=>a.Physical.RequireBinding(m),"push travel cannot consume independently retained actuator");
        }
        private static void ExactTravel()
        {
            var a=Assembly(SwitchPackageStyle.PushButton);
            var m=a.Electrical.With("travelMetres",a.Physical.ActuatorHeight*.8,Evidence);
            a.Physical.RequireBinding(m);
            Check(m["travelMetres"].Typ==a.Physical.ActuatorHeight*.8,"push travel fit boundary inclusive");
        }
        private static void BankAction()
        {
            var a=Assembly(SwitchPackageStyle.DipBank);
            var m=new ContactSwitchModel(a.Electrical.Id,ContactSwitchAction.Maintained,a.Electrical.Transfer,1,2,0,a.Electrical.Routes,Inputs(a.Electrical));
            Reject(()=>a.Physical.RequireBinding(m),"DIP visualization cannot silently represent ganged selector action");
        }
        private static void ReedAction()
        {
            var a=Assembly(SwitchPackageStyle.GlassReed);
            var m=new ContactSwitchModel(a.Electrical.Id,ContactSwitchAction.Momentary,a.Electrical.Transfer,1,2,0,a.Electrical.Routes,Inputs(a.Electrical));
            Reject(()=>a.Physical.RequireBinding(m),"reed visualization requires actual magnetic action");
        }
        private static void NullElectrical()
        {
            var a=Assembly();
            Reject(()=>new SwitchEducationalAssembly(null,a.Physical,a.Bounce),"assembly cannot infer electrical model");
        }
        private static void NullPhysical()
        {
            var a=Assembly();
            Reject(()=>new SwitchEducationalAssembly(a.Electrical,null,a.Bounce),"assembly cannot infer physical body");
        }
        private static void NullBounce()
        {
            var a=Assembly();
            Reject(()=>new SwitchEducationalAssembly(a.Electrical,a.Physical,null),"assembly requires explicit bounce definition");
        }
        private static void DocumentNullAssembly()
        {
            var p=Document();
            Reject(()=>new SwitchExperimentDocument(null,p.Plan,p.Settings),"document cannot infer assembly authority");
        }
        private static void DocumentNullPlan()
        {
            var p=Document();
            Reject(()=>new SwitchExperimentDocument(p.Assembly,null,p.Settings),"document cannot infer actuation plan");
        }
        private static void DocumentNullSettings()
        {
            var p=Document();
            Reject(()=>new SwitchExperimentDocument(p.Assembly,p.Plan,null),"document cannot infer experiment network/clock");
        }
        private static void ForeignElectrical()
        {
            var p=Document();
            var other=Rebuild(p.Assembly.Electrical);
            var plan=new SwitchActuationPlan(other,p.Assembly.Bounce,p.Plan.Commands);
            Reject(()=>new SwitchExperimentDocument(p.Assembly,plan,p.Settings),"equal-looking but independent electrical authority cannot compete with retained assembly");
        }
        private static void ForeignBounce()
        {
            var p=Document();
            var bounce=new SwitchBouncePattern(p.Assembly.Bounce.NormalizedToggleTimes);
            var plan=new SwitchActuationPlan(p.Assembly.Electrical,bounce,p.Plan.Commands);
            Reject(()=>new SwitchExperimentDocument(p.Assembly,plan,p.Settings),"equal-looking but independent bounce authority cannot compete with retained assembly");
        }
        private static void ExactHorizon()
        {
            var p=Document();
            var s=p.Settings;
            var exact=new Enf.OcsFFT.Core.Lab.Analysis.SwitchExperimentSettings(s.Load,s.SupplyVolts,s.SourceResistance,s.LoadResistance,s.StorageValue,s.BleederResistance,s.AmbientCelsius,s.StepSeconds,p.Plan.EndSeconds,s.Method);
            Reject(()=>new SwitchExperimentDocument(p.Assembly,p.Plan,exact),"experiment must extend beyond complete plan rather than end exactly on final edge");
        }
        private static void ShortHorizon()
        {
            var p=Document();
            var s=p.Settings;
            var shortRun=new Enf.OcsFFT.Core.Lab.Analysis.SwitchExperimentSettings(s.Load,s.SupplyVolts,s.SourceResistance,s.LoadResistance,s.StorageValue,s.BleederResistance,s.AmbientCelsius,s.StepSeconds,.001,s.Method);
            Reject(()=>new SwitchExperimentDocument(p.Assembly,p.Plan,shortRun),"short experiment cannot silently truncate retained commands");
        }
        private static void IndependentTopology()
        {
            var a=Assembly();
            int before=a.Electrical.TerminalIds.Count;
            a.Physical.RequireBinding(a.Electrical);
            Check(a.Electrical.TerminalIds.Count==before,"physical binding does not edit electrical terminal inventory");
            Check(a.Physical.Pins.Count==before,"physical binding does not synthesize geometry");
        }
        private static void FailedBindingRecovery()
        {
            var a=Assembly();
            Reject(()=>a.Physical.RequireBinding(null),"invalid intermediate binding refused");
            var p=Document(a);
            Check(ReferenceEquals(p.Plan.Model,a.Electrical),"valid binding remains available after refusal");
            Check(p.Assembly.Physical.Pins.Count==3,"recovery retains complete physical body");
        }
    }
}
