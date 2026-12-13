using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class CircuitAcAuditTests
    {
        private static ParameterSpec P(string name,string unit,double value)=>NonlinearStorageModelTests.P(name,unit,value);
        public static void Run()
        {
            SixOwnerCornerOrdering();
            JohnsonRcAndTemperature(); SeriesSourceNoise(); JointCornersActuallyChangePrimitives(); AllOwnersAndCancellation(); CornerBudgetIsExplicit();
        }
        private static void SixOwnerCornerOrdering()
        {
            var graph = new CircuitGraph();
            var ground = new NetId("g");
            graph.AddNet(ground, true);
            var nets = new NetId[6];
            for (int i = 0; i < nets.Length; i++)
            {
                nets[i] = new NetId("series" + i);
                graph.AddNet(nets[i], false);
            }
            var parts = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource,
                    nets[0], ground, null, P("V", "V", 0))
            };
            var values = new ValueMap();
            for (int i = 0; i < 6; i++)
            {
                var owner = new ComponentInstanceId("r" + i);
                var parameter = Interval("R", 100 + 10 * i, 200 + 10 * i, 300 + 10 * i);
                parts.Add(new LabElement(owner, ElementKind.Resistor, nets[i], i == 5 ? ground : nets[i + 1], parameter));
                values.Set(owner, new PartValue(parameter));
            }
            var audit = CircuitAcAudit.Analyze(graph, parts, values, 1000, 25, nets[5], ground);
            bool matches = audit.Corners.Count == 64;
            for (int mask = 0; mask < audit.Corners.Count; mask++)
            {
                double sum = 0, load = 0;
                for (int i = 0; i < 6; i++)
                {
                    double value = ((mask & (1 << i)) == 0 ? 100 : 300) + 10 * i;
                    sum += value;
                    if (i == 5) load = value;
                }
                var point = audit.Corners[mask].Response;
                matches &= point.HasValue && audit.Corners[mask].Failure == null;
                if (point.HasValue)
                    matches &= Math.Abs(point.Value.Real - load / sum) < 1e-12 && point.Value.Imaginary == 0;
            }
            for (int i = 0; i < 6; i++)
                matches &= parts[i + 1].Primary.Typ == 200 + 10 * i;
            SelfTestHost.Check(matches,
                "indexed AC corners: all 64 ordered six-owner assignments match analytic series divider without mutating original primaries");
        }
        private static void JohnsonRcAndTemperature()
        {
            var graph=new CircuitGraph(); var node=new NetId("n"); var ground=new NetId("g"); graph.AddNet(node,false); graph.AddNet(ground,true);
            var r=new ComponentInstanceId("r"); const double resistance=1000,capacitance=1e-6,frequency=1000,k=1.380649e-23;
            var elements=new List<LabElement>{new LabElement(r,ElementKind.Resistor,node,ground,P("R","ohm",resistance)),
                new LabElement(new ComponentInstanceId("c"),ElementKind.Capacitor,node,ground,P("C","F",capacitance))};
            var audit=CircuitAcAudit.Analyze(graph,elements,new ValueMap(),frequency,26.85,node,ground);
            double u=2*Math.PI*frequency*resistance*capacitance,expected=4*k*300*resistance/(1+u*u);
            SelfTestHost.Check(audit.NoiseFailure==null&&audit.Noise.Count==1&&Math.Abs(audit.OutputNoiseVoltsPerRootHz/Math.Sqrt(expected)-1)<1e-10,
                "whole-circuit noise: RC output Johnson PSD matches 4kTR/[1+(omega RC)^2], with no invented signal drive",audit.NoiseFailure);
            var hot=CircuitAcAudit.Analyze(graph,elements,new ValueMap(),frequency,326.85,node,ground);
            SelfTestHost.Check(Math.Abs(hot.OutputNoiseVoltsPerRootHz/audit.OutputNoiseVoltsPerRootHz-Math.Sqrt(2))<1e-12,
                "whole-circuit noise: absolute temperature, not Celsius, sets the independent resistor noise power");
            SelfTestHost.Check(audit.Baseline.Magnitude==0&&audit.CornerLimitation!=null&&audit.Coverage.Count>0,
                "whole-circuit audit: zero deterministic signal does not erase thermal noise; undeclared uncertainty is not claimed zero");
        }
        private static void SeriesSourceNoise()
        {
            var graph=new CircuitGraph(); var node=new NetId("n"); var ground=new NetId("g"); graph.AddNet(node,false); graph.AddNet(ground,true);
            var source=new ComponentInstanceId("v"); const double resistance=50,k=1.380649e-23;
            var elements=new List<LabElement>{new LabElement(source,ElementKind.VoltageSource,node,ground,null,P("V","V",5),P("Rs","ohm",resistance)),
                new LabElement(new ComponentInstanceId("load"),ElementKind.Resistor,node,ground,P("R","ohm",resistance))};
            var drives=new Dictionary<ComponentInstanceId,AcExcitation>{{source,new AcExcitation(.001,.002)}};
            var audit=CircuitAcAudit.Analyze(graph,elements,new ValueMap(),1000,26.85,node,ground,null,drives);
            SelfTestHost.Check(audit.NoiseFailure==null&&audit.Noise.Count==2&&Math.Abs(audit.OutputNoiseVoltsPerRootHz/Math.Sqrt(4*k*300*resistance/2)-1)<1e-10,
                "whole-circuit noise: source Rs and load R each contribute, source impedance is not noiseless or double-counted",audit.NoiseFailure);
            SelfTestHost.Check(Math.Abs(audit.Baseline.Real-.0005)<1e-12&&Math.Abs(audit.Baseline.Imaginary-.001)<1e-12,
                "whole-circuit noise: synthetic noise transfers suppress signal sources but never overwrite the report baseline excitation");
        }
        private static ParameterSpec Interval(string name,double lo,double typ,double hi)
        { return new ParameterSpec(name,"ohm",lo,typ,hi,new Provenance(SourceKind.UserDefined,"Endpoint sample fixture, not probability bounds")); }
        private static void JointCornersActuallyChangePrimitives()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("g");
            graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            var r1=new ComponentInstanceId("r1"); var r2=new ComponentInstanceId("r2"); var p=Interval("R",900,1000,1100);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,ground,null,P("V","V",5)),
                new LabElement(r1,ElementKind.Resistor,input,output,p),new LabElement(r2,ElementKind.Resistor,output,ground,p)};
            var values=new ValueMap(); values.Set(r1,new PartValue(p)); values.Set(r2,new PartValue(p));
            var audit=CircuitAcAudit.Analyze(graph,elements,values,1000,25,output,ground);
            double min=double.PositiveInfinity,max=0; bool ok=audit.Corners.Count==4;
            foreach(var row in audit.Corners) { ok&=row.Response.HasValue; if(row.Response.HasValue) { min=Math.Min(min,row.Response.Value.Real); max=Math.Max(max,row.Response.Value.Real); } }
            SelfTestHost.Check(ok&&Math.Abs(min-.45)<1e-12&&Math.Abs(max-.55)<1e-12,
                "whole-circuit corners: all four primary endpoint combinations alter actual stamped primitives, not just disconnected ValueMap metadata");
            SelfTestHost.Check(elements[1].Primary.Typ==1000&&p.Min==900&&values.Count==2,
                "whole-circuit corners: original primary parameters and document remain unchanged");
            values.Set(r1,new PartValue(P("R","ohm",2000))); bool refused=false;
            try { CircuitAcAudit.Analyze(graph,elements,values,1000,25,output,ground); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"whole-circuit audit: conflicting primitive/value primary declarations are refused before publishing misleading corners");
        }
        private static void AllOwnersAndCancellation()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("g");
            graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            var r=new ComponentInstanceId("r"); var c=new ComponentInstanceId("c"); var rp=P("R","ohm",1000); var cp=P("C","F",1e-6);
            var values=new ValueMap();
            var coefficients=new Dictionary<string,ParameterSpec>(); foreach(var key in PassiveModel.Keys)
            { string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F"; coefficients.Add(key,P(key,unit,0)); }
            coefficients["parallelC"]=P("parallelC","F",1e-9);
            values.Set(r,new PartValue(rp,null,null,new PassiveModel(ElementKind.Resistor,"Test resistor",false,coefficients)));
            values.Set(c,new PartValue(cp,null,null,NonlinearStorageModelTests.Model(ElementKind.Capacitor,NonlinearStorageModelTests.Law(ElementKind.Capacitor))));
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,ground,null,P("V","V",1)),
                new LabElement(r,ElementKind.Resistor,input,output,rp),new LabElement(c,ElementKind.Capacitor,output,ground,cp)};
            var audit=CircuitAcAudit.Analyze(graph,elements,values,1000,25,output,ground);
            bool hasR=false,hasC=false,valid=true; double last=double.PositiveInfinity;
            foreach(var row in audit.Effects) { hasR|=row.Component==r; hasC|=row.Component==c; valid&=row.Result.Failure==null&&row.Result.ComplexDeltaVolts<=last; last=row.Result.ComplexDeltaVolts; }
            SelfTestHost.Check(hasR&&hasC&&valid&&audit.NoiseFailure==null,
                "whole-circuit audit: configured resistor and nonlinear capacitor both appear in sorted ablations; zero-current compiler readouts do not break legacy unit-drive AC");
            SelfTestHost.Check(audit.ToText().Contains("OMISSIONS")&&audit.ToText().Contains("hysteresis")&&audit.ToText().Contains("not guaranteed extrema"),
                "whole-circuit report: unsupported physics and corner limitations remain visible, never omitted:none");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); bool refused=false;
            try { CircuitAcAudit.Analyze(graph,elements,values,1000,25,output,ground,cancellation:cancel.Token); } catch(OperationCanceledException) { refused=true; }
            SelfTestHost.Check(refused,"whole-circuit audit: pre-cancelled work never returns a partial successful report"); cancel.Dispose();
        }
        private static void CornerBudgetIsExplicit()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var elements=new List<LabElement>(); for(int i=0;i<7;i++) elements.Add(new LabElement(new ComponentInstanceId("r"+i),ElementKind.Resistor,n,g,Interval("R",900,1000,1100)));
            var report=CircuitAcAudit.Analyze(graph,elements,new ValueMap(),1000,25,n,g);
            SelfTestHost.Check(report.Corners.Count==0&&report.CornerLimitation!=null&&report.CornerLimitation.Contains("REFUSED"),
                "whole-circuit corners: exceeding complete-enumeration budget reports refusal, never silently drops uncertain components");
        }
    }
}
