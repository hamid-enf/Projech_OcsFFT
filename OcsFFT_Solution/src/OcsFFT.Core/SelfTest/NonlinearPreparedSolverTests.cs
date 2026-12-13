using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NonlinearPreparedSolverTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return NonlinearStorageModelTests.P(name,unit,value); }
        internal static void Run()
        {
            foreach(bool cap in new[]{true,false})
                foreach(bool reverse in new[]{false,true})
                    foreach(double h in new[]{0.0,1e-6,.001})
                        foreach(bool junction in new[]{false,true})
                        {
                            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("g");
                            // Deliberately differ graph insertion and element-touch orders.
                            graph.AddNet(ground,true); graph.AddNet(output,false); graph.AddNet(input,false);
                            var storage=new ComponentInstanceId("storage"); var source=new ComponentInstanceId("source");
                            var kind=cap?ElementKind.Capacitor:ElementKind.Inductor;
                            var primary=P("X",cap?"F":"H",cap?1e-6:.01);
                            var elements=new List<LabElement>
                            {
                                null,new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",.1)),
                                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,P("R","ohm",100)),
                                new LabElement(storage,kind,reverse?ground:output,reverse?output:ground,primary)
                            };
                            var binding=new NonlinearStorageBinding(storage,storage,primary,NonlinearStorageModelTests.Law(kind,cap?.03:.001,.2,cap?1:.05));
                            var history=new Dictionary<ComponentInstanceId,double>{{storage,reverse?-.0001:.0001}};
                            var diodes=junction?new[]{new DiodeElement(new ComponentInstanceId("d"),output,ground,
                                new DiodeModel(P("Is","A",1e-8),P("n","",1),null,300))}:null;
                            var actual=NonlinearStorageSolver.Solve(elements,graph,diodes,h,IntegrationMethod.BackwardEuler,history,history,new[]{binding});
                            var expected=LegacyNonlinearStorageSolver.Solve(elements,graph,diodes,h,IntegrationMethod.BackwardEuler,history,history,new[]{binding});
                            Compare(actual,expected);
                            var cancelled=NonlinearStorageSolver.Solve(elements,graph,diodes,h,IntegrationMethod.BackwardEuler,history,history,new[]{binding},cancellation:new CancellationToken(true));
                            var cancelledOld=LegacyNonlinearStorageSolver.Solve(elements,graph,diodes,h,IntegrationMethod.BackwardEuler,history,history,new[]{binding},cancellation:new CancellationToken(true));
                            Compare(cancelled,cancelledOld);
                            if(actual.Ok)
                            {
                                var linear=NonlinearStorageSolver.LinearizeAtBias(elements,new[]{binding},actual);
                                var oldLinear=LegacyNonlinearStorageSolver.LinearizeAtBias(elements,new[]{binding},expected);
                                SelfTestHost.Check(linear.Count==oldLinear.Count&&linear[3].Primary.Typ==oldLinear[3].Primary.Typ,
                                    "prepared storage: subsequent small-signal linearization retains original bias tangent");
                            }
                        }
        }
        private static void Compare(OperatingPointResult a,OperatingPointResult b)
        {
            bool same=a.Ok==b.Ok&&a.FailureDetail==b.FailureDetail&&a.Iterations==b.Iterations&&a.Residual==b.Residual;
            same&=(a.X==null)==(b.X==null)&&(a.System==null)==(b.System==null);
            if(a.X!=null&&b.X!=null)
            {
                same&=a.X.Length==b.X.Length;
                for(int i=0;same&&i<a.X.Length;i++) same&=a.X[i]==b.X[i];
            }
            if(a.System!=null&&b.System!=null)
            {
                same&=a.System.Order==b.System.Order&&a.System.NodeRows==b.System.NodeRows;
                for(int i=0;same&&i<a.System.Order;i++)
                {
                    same&=a.System.B[i]==b.System.B[i]&&a.System.RowLabels[i]==b.System.RowLabels[i]&&a.System.RowNet[i]==b.System.RowNet[i];
                    for(int j=0;same&&j<a.System.Order;j++) same&=a.System.A[i,j]==b.System.A[i,j];
                }
                foreach(var pair in a.System.CapacitorGeq) same&=b.System.CapacitorGeq[pair.Key]==pair.Value;
                foreach(var pair in a.System.CapacitorIeq) same&=b.System.CapacitorIeq[pair.Key]==pair.Value;
            }
            SelfTestHost.Check(same,"prepared storage candidate: original solution, iterations, residual, complete stamped matrix and refusal retained");
        }
    }
}
