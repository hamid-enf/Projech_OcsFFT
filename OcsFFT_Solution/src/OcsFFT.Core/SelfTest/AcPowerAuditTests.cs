using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcPowerAuditTests
    {
        private static ParameterSpec P(string n,string u,double x)=>NonlinearStorageModelTests.P(n,u,x);
        private static CircuitGraph Graph()
        {
            var graph=new CircuitGraph(); graph.AddNet(new NetId("n"),false); graph.AddNet(new NetId("g"),true); return graph;
        }
        private static AcPowerBranch Find(AcPowerReport report,string id)
        {
            foreach(var row in report.Branches) if(row.Owner.Value==id) return row;
            throw new ArgumentException("Missing test branch "+id);
        }
        public static void Run()
        {
            ResistivePeakAndSeriesLoss(); ReactivePowerAndKcl(); CurrentDriveAndMultiSource(); UndefinedAndCancellation();
        }
        private static void ResistivePeakAndSeriesLoss()
        {
            var graph=Graph(); var n=new NetId("n"); var g=new NetId("g"); var v=new ComponentInstanceId("v");
            var elements=new[]{new LabElement(v,ElementKind.VoltageSource,n,g,null,P("V","V",5),P("Rs","ohm",100)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",900))};
            var drive=new Dictionary<ComponentInstanceId,AcExcitation>{{v,new AcExcitation(2,0)}};
            var report=AcPowerAudit.Run(graph,elements,new ValueMap(),null,1000,25,drive);
            var r=Find(report,"r"); var source=Find(report,"v");
            SelfTestHost.Check(Math.Abs(r.CurrentPeak.Real-.002)<1e-12&&Math.Abs(r.AbsorbedPower.Real-.0018)<1e-12
                &&Math.Abs(source.AbsorbedPower.Real+.0018)<1e-12&&Math.Abs(source.SourceSeriesLossWatts-.0002)<1e-12
                &&Math.Abs(source.IdealSourceAbsorbedPower.Value.Real+.002)<1e-12,
                "AC power: explicit peak phasor gives factor-half RMS power, passive source sign and non-double-counted internal Rs decomposition");
            SelfTestHost.Check(report.TotalAbsorbedPower.Magnitude<1e-12&&report.RelativePowerImbalance<1e-10&&source.SingleDriveLoadImpedance.HasValue
                &&Math.Abs(source.SingleDriveLoadImpedance.Value.Real-900)<1e-8&&report.MaximumRelativeBackwardError<1e-10,
                "AC power: terminal power balance and one-source external load impedance follow actual matrix current orientation");
            SelfTestHost.Check(report.ToCsv().Contains("relative_constitutive_residual")&&report.ToText().Contains("NOT junction DC heat")
                &&report.ToCsv().Contains("PEAK phasors"),"AC power report preserves residuals, peak convention and nonlinear-heating limitations");
        }
        private static void ReactivePowerAndKcl()
        {
            var graph=Graph(); var n=new NetId("n"); var g=new NetId("g");
            var elements=new[]{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("l"),ElementKind.Inductor,n,g,P("L","H",.01)),
                new LabElement(new ComponentInstanceId("c"),ElementKind.Capacitor,n,g,P("C","F",1e-6)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000))};
            var report=AcPowerAudit.Run(graph,elements,new ValueMap(),null,1000,25);
            double w=2*Math.PI*1000;
            SelfTestHost.Check(Math.Abs(Find(report,"l").AbsorbedPower.Imaginary-1/(2*w*.01))<1e-12
                &&Math.Abs(Find(report,"c").AbsorbedPower.Imaginary+w*1e-6/2)<1e-12&&report.TotalAbsorbedPower.Magnitude<1e-12,
                "AC power: inductive var positive, capacitive var negative, source cancels both reactive and active terminal powers");
            bool kcl=true; foreach(var node in report.Nodes) kcl&=node.LeavingCurrentResidual.Magnitude<1e-12;
            foreach(var row in report.Branches) kcl&=row.ConstitutiveResidual.Magnitude<1e-10;
            SelfTestHost.Check(kcl,"AC power: independently summed reconstructed branch KCL includes ground and inductor/source constitutive equations");
        }
        private static void CurrentDriveAndMultiSource()
        {
            var graph=Graph(); var n=new NetId("n"); var g=new NetId("g"); var id=new ComponentInstanceId("i");
            var elements=new List<LabElement>{new LabElement(id,ElementKind.CurrentSource,n,g,null,P("I","A",.001)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000))};
            var drive=new Dictionary<ComponentInstanceId,AcExcitation>{{id,new AcExcitation(.001,0)}};
            var report=AcPowerAudit.Run(graph,elements,new ValueMap(),null,1000,25,drive);
            SelfTestHost.Check(Math.Abs(Find(report,"i").VoltagePeak.Real+1)<1e-12&&Math.Abs(Find(report,"r").AbsorbedPower.Real-.0005)<1e-12
                &&Math.Abs(Find(report,"i").SingleDriveLoadImpedance.Value.Real-1000)<1e-8,
                "AC power: A-to-B current source orientation agrees with MNA and one-source external -V/I");
            var other=new ComponentInstanceId("i2");
            elements.Add(new LabElement(other,ElementKind.CurrentSource,n,g,null,P("I","A",0)));
            drive.Add(other,new AcExcitation(0,.001));
            report=AcPowerAudit.Run(graph,elements,new ValueMap(),null,1000,25,drive);
            SelfTestHost.Check(!Find(report,"i").SingleDriveLoadImpedance.HasValue&&!Find(report,"i2").SingleDriveLoadImpedance.HasValue,
                "AC power: multiple active source phases suppress ambiguous driving-point impedance interpretation");
        }
        private static void UndefinedAndCancellation()
        {
            var graph=Graph(); graph.AddNet(new NetId("unused"),false); var n=new NetId("n"); var g=new NetId("g");
            var elements=new[]{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000))};
            var report=AcPowerAudit.Run(graph,elements,new ValueMap(),null,1000,25,new Dictionary<ComponentInstanceId,AcExcitation>());
            bool undefined=!Find(report,"r").TerminalImpedance.HasValue&&!Find(report,"r").SignedPowerFactor.HasValue&&!report.RelativePowerImbalance.HasValue;
            foreach(var node in report.Nodes) if(node.Net.Value=="unused") undefined&=!node.VoltageDefined;
            SelfTestHost.Check(undefined,"AC power: zero-drive PF/impedance/balance and unused declared net voltage remain undefined, not invented finite measurements");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); bool refused=false;
            try { AcPowerAudit.Run(graph,elements,new ValueMap(),null,1000,25,cancellation:cancel.Token); } catch(OperationCanceledException) { refused=true; } cancel.Dispose();
            SelfTestHost.Check(refused,"AC power: cancelled analysis returns no partial successful report");
        }
    }
}
