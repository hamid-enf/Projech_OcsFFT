using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ResistorThermalTests
    {
        private static readonly ComponentInstanceId R=new ComponentInstanceId("r");
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"analytic resistor electrothermal regression")); }
        private static ResistorThermalModel Thermal(double ceiling=200)
        { return new ResistorThermalModel(P("Rtheta","K/W",100),P("Ctheta","J/K",.01),P("Tmax","degC",ceiling)); }
        private static PassiveModel Model(double tcr=0,double ceiling=200)
        {
            var coefficients=new Dictionary<string,ParameterSpec>();
            foreach(string key in PassiveModel.Keys)
            { string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                coefficients.Add(key,P(key,unit,key=="tcr"?tcr:0)); }
            return new PassiveModel(ElementKind.Resistor,"thermal test equivalent",false,coefficients,Thermal(ceiling));
        }
        private static TransientSession Session(double tcr=0,double step=.01,double ceiling=200)
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var ground=new NetId("gnd"); graph.AddNet(input,false); graph.AddNet(ground,true);
            var elements=new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,ground,null,P("V","V",10)),
                new LabElement(R,ElementKind.Resistor,input,ground,P("R","ohm",100))
            };
            var values=new ValueMap(); values.Set(R,new PartValue(P("R","ohm",100),null,null,Model(tcr,ceiling)));
            var compiled=PassiveNetwork.Compile(graph,elements,values,25);
            return new TransientSession(compiled.Elements,compiled.Graph,null,step,1,thermal:compiled.ThermalBindings);
        }
        public static void Run()
        {
            TransientThermalEvidenceTests.Run();
            var thermal=Thermal();
            double analytic=25+100*(1-Math.Exp(-1));
            SelfTestHost.Check(Math.Abs(thermal.Advance(25,25,1,1)-analytic)<1e-12,
                "thermal: constant-power one-pole rise matches exact analytical solution");
            double cooled=thermal.Advance(125,25,0,1);
            SelfTestHost.Check(Math.Abs(cooled-(25+100/Math.E))<1e-12,
                "thermal: unpowered component cools toward ambient, not toward zero Celsius");
            SelfTestHost.Check(thermal.Advance(25,25,1,1e-12)>25,
                "thermal: tiny physical steps do not lose the entire exponential increment to cancellation");
            var session=Session();
            SelfTestHost.Check(session.Snapshot().TemperatureCelsiusByComponent[R]==25&&session.Time==0,
                "thermal: electrical DC initialization starts thermal mass at declared ambient, not preheated equilibrium");
            session.Play(); session.Advance(100); var run=session.Snapshot();
            SelfTestHost.Check(run.Ok&&Math.Abs(run.TemperatureCelsiusByComponent[R]-analytic)<1e-10,
                "thermal: solved V squared over R heats component on accepted simulation time",run.FailureDetail);
            var split=Session(); split.Play(); split.Advance(40); split.Pause(); double before=split.Snapshot().TemperatureCelsiusByComponent[R];
            split.Advance(10);
            SelfTestHost.Check(split.Snapshot().TemperatureCelsiusByComponent[R]==before,
                "thermal: Pause freezes actual temperature state");
            split.Play(); split.Advance(60);
            SelfTestHost.Check(split.Snapshot().TemperatureCelsiusByComponent[R]==run.TemperatureCelsiusByComponent[R],
                "thermal: pause and batch boundaries do not change thermal history");
            var feedback=Session(tcr:.001); feedback.Play(); feedback.Advance(100);
            double hotter=feedback.Snapshot().TemperatureCelsiusByComponent[R];
            SelfTestHost.Check(feedback.Snapshot().Ok&&hotter>25&&hotter<analytic,
                "thermal: positive TCR under fixed voltage lowers power and the final temperature relative to zero TCR",feedback.FailureDetail);
            var cancelled=Session(); cancelled.Play(); using(var token=new CancellationTokenSource())
            {
                token.Cancel(); cancelled.Advance(20,token.Token);
                SelfTestHost.Check(cancelled.Time==0&&cancelled.Snapshot().TemperatureCelsiusByComponent[R]==25,
                    "thermal: cancelled electrical work commits neither time nor heating");
            }
            var snapshot=feedback.Snapshot(); snapshot.TemperatureCelsiusByComponent[R]=999;
            SelfTestHost.Check(feedback.Snapshot().TemperatureCelsiusByComponent[R]!=999,
                "thermal: snapshot mutation cannot alter session temperature");
            var limited=Session(ceiling:25.5); limited.Play(); limited.Advance(1);
            SelfTestHost.Check(limited.State==SimulationRunState.Faulted&&limited.Time==0&&limited.AcceptedSteps==0
                &&limited.Snapshot().TemperatureCelsiusByComponent[R]==25,
                "thermal: model temperature ceiling refuses extrapolation atomically; no invented burnout model");
            bool rejected=false; try { Session(step:.1); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"thermal: coarse electrothermal splitting step is refused");
            var project=new LabProject(); var original=Model(.001); project.Values.Set(R,new PartValue(P("R","ohm",100),null,null,original));
            string json=project.ToJson(); var loaded=LabProject.FromJson(json); PartValue restored=null;
            bool found=loaded.Ok&&loaded.Project.Values.TryGet(R,out restored);
            SelfTestHost.Check(found&&restored.Passive.Thermal!=null&&restored.Passive.Thermal.TimeConstant==1&&loaded.Project.ToJson()==json,
                "thermal: attributed Rtheta/Ctheta/ceiling persist with the passive model",loaded.Detail);
            rejected=false;
            try { new ResistorThermalModel(P("Rtheta","K/W",0),P("Ctheta","J/K",.01),P("max","degC",155)); }
            catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"thermal: zero thermal resistance cannot produce an undefined integration model");
        }
    }
}
