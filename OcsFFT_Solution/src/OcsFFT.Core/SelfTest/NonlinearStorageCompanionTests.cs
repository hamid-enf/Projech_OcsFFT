using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NonlinearStorageCompanionTests
    {
        public static void Run()
        {
            NonlinearPreparedSolverTests.Run();
            foreach(var kind in new[]{ElementKind.Capacitor,ElementKind.Inductor})
            {
                bool cap=kind==ElementKind.Capacitor; double nominal=cap?1e-6:.001;
                var law=NonlinearStorageModelTests.Law(kind);
                var graph=new CircuitGraph(); var node=new NetId("state"); var ground=new NetId("gnd"); graph.AddNet(node,false); graph.AddNet(ground,true);
                var owner=new ComponentInstanceId("storage"); var source=new ComponentInstanceId("source");
                var primary=NonlinearStorageModelTests.P("X",cap?"F":"H",nominal);
                var element=new LabElement(owner,kind,node,ground,primary);
                var binding=new NonlinearStorageBinding(owner,owner,primary,law);
                var elements=new List<LabElement>{element,cap?
                    new LabElement(source,ElementKind.VoltageSource,node,ground,null,NonlinearStorageModelTests.P("V","V",2)):
                    new LabElement(source,ElementKind.CurrentSource,ground,node,null,NonlinearStorageModelTests.P("I","A",2))};
                var oldV=new Dictionary<ComponentInstanceId,double>{{owner,0}}; var oldI=new Dictionary<ComponentInstanceId,double>{{owner,0}};
                var op=NonlinearStorageSolver.Solve(elements,graph,null,.001,IntegrationMethod.BackwardEuler,oldV,oldI,new[]{binding});
                double expected=law.Storage(nominal,2)/.001;
                double observed=op.Ok?(cap?-TransientSolver.BranchCurrent(op.System,op.X,elements[1]):op.VoltsAt(node)):double.NaN;
                SelfTestHost.Check(op.Ok&&Math.Abs(observed-expected)<1e-9,
                    "nonlinear "+kind+": prescribed state step solves integrated charge/flux, not X(state)*state",op.FailureDetail);
                double wrong=law.Differential(nominal,2)*2/.001;
                SelfTestHost.Check(Math.Abs(observed-wrong)>Math.Abs(expected)*.1,"nonlinear "+kind+": regression distinguishes conserved storage from a differential-value shortcut");
            }
            TinyCapacitanceIsNotIgnored(); TemperatureAndAcBias();
        }
        private static void TinyCapacitanceIsNotIgnored()
        {
            var graph=new CircuitGraph(); var node=new NetId("n"); var ground=new NetId("g"); graph.AddNet(node,false); graph.AddNet(ground,true);
            var law=NonlinearStorageModelTests.Law(ElementKind.Capacitor); var cap=new ComponentInstanceId("c"); var source=new ComponentInstanceId("v");
            var primary=NonlinearStorageModelTests.P("C","F",1e-18);
            var elements=new List<LabElement>{new LabElement(cap,ElementKind.Capacitor,node,ground,primary),new LabElement(source,ElementKind.VoltageSource,node,ground,null,NonlinearStorageModelTests.P("V","V",2))};
            var history=new Dictionary<ComponentInstanceId,double>{{cap,0}};
            var op=NonlinearStorageSolver.Solve(elements,graph,null,.001,IntegrationMethod.BackwardEuler,history,history,new[]{new NonlinearStorageBinding(cap,cap,primary,law)});
            double current=op.Ok?-TransientSolver.BranchCurrent(op.System,op.X,elements[1]):double.NaN,expected=law.Storage(1e-18,2)/.001;
            SelfTestHost.Check(op.Ok&&Math.Abs(current/expected-1)<1e-7,
                "nonlinear capacitor: tiny charge does not disappear below a fixed global ampere convergence tolerance",op.FailureDetail);
        }
        private static void TemperatureAndAcBias()
        {
            foreach(var kind in new[]{ElementKind.Capacitor,ElementKind.Inductor})
            {
                bool cap=kind==ElementKind.Capacitor; double nominal=cap?1e-6:.001,resistance=cap?1000:10,sourceVolts=cap?2:1;
                var law=NonlinearStorageModelTests.Law(kind,cap?1:.05,.2,cap?10:.5);
                var temp=new PassiveTemperatureModel(NonlinearStorageModelTests.P("alpha","1/K",.01),0,100);
                var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("gnd");
                graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
                var id=new ComponentInstanceId("dut"); var primary=NonlinearStorageModelTests.P("X",cap?"F":"H",nominal);
                var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,ground,null,NonlinearStorageModelTests.P("V","V",sourceVolts)),
                    new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,NonlinearStorageModelTests.P("R","ohm",resistance)),new LabElement(id,kind,output,ground,primary)};
                var values=new ValueMap(); values.Set(id,new PartValue(primary,null,null,NonlinearStorageModelTests.Model(kind,law,temp)));
                var network=PassiveNetwork.Compile(graph,elements,values,75);
                var linear=NonlinearStorageSolver.Linearize(network.Graph,network.Elements,network.StorageBindings);
                double state=cap?2:.1,expected=law.Differential(nominal*1.5,state),actual=0;
                foreach(var e in linear) if(e.Owner==network.StorageBindings[0].Primitive) actual=e.Primary.Typ;
                SelfTestHost.Check(Math.Abs(actual-expected)<nominal*1e-9&&network.StorageBindings[0].Nominal.Typ==nominal*1.5,
                    "nonlinear "+kind+": temperature-adjusted nominal and solved DC bias jointly determine local AC tangent");
                AssemblyFailure failure; string detail; const double f=1000;
                // DC bias sets the tangent; the AC phasor is an independent input.
                var drives=new Dictionary<ComponentInstanceId,AcExcitation>
                {
                    {new ComponentInstanceId("v"),new AcExcitation(sourceVolts,0)}
                };
                var point=AcAnalysis.AtFrequency(linear,network.Graph,f,output,ground,out failure,out detail,drives);
                double reactance=cap?1/(2*Math.PI*f*expected):2*Math.PI*f*expected;
                double magnitude=sourceVolts*reactance/Math.Sqrt(resistance*resistance+reactance*reactance);
                SelfTestHost.Check(point.HasValue&&Math.Abs(point.Value.Magnitude-magnitude)<1e-8,
                    "nonlinear "+kind+": re-biased small-signal AC transfer follows the analytic tangent network",
                    "Expected magnitude="+magnitude+"; actual="+(point.HasValue?point.Value.Magnitude.ToString():"unavailable")+"; "+detail);
                var report=PassiveEffectAnalysis.Analyze(graph,elements,values,id,f,75,output,ground); bool ablated=false;
                foreach(var row in report.Effects) if(row.Effect=="nonlinear storage") ablated=row.Failure==null&&row.ComplexDeltaVolts>1e-6;
                SelfTestHost.Check(ablated,"nonlinear "+kind+": effect report actually re-biases/re-solves curve removal without dropping other coefficients");
            }
        }
    }
}
