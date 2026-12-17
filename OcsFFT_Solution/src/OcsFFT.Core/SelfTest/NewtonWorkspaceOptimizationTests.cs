using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NewtonWorkspaceOptimizationTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return NonlinearStorageModelTests.P(name,unit,value); }
        internal static void Run()
        {
            foreach(int count in new[]{1,2,9,17})
                foreach(double supply in new[]{.1,1.0,5.0})
                    foreach(double start in new[]{0.0,-10.0,100.0})
                        foreach(int budget in new[]{1,100})
                        {
                            var graph=new CircuitGraph(); var ground=new NetId("g"); var input=new NetId("in");
                            graph.AddNet(ground,true); graph.AddNet(input,false);
                            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,ground,null,P("V","V",supply))};
                            var diodes=new List<DiodeElement>();
                            for(int d=0;d<count;d++)
                            {
                                var node=new NetId("n"+d); graph.AddNet(node,false);
                                elements.Add(new LabElement(new ComponentInstanceId("r"+d),ElementKind.Resistor,input,node,P("R","ohm",1000+d*100)));
                                diodes.Add(new DiodeElement(new ComponentInstanceId("d"+d),node,ground,
                                    new DiodeModel(P("Is","A",1e-12*(1+d)),P("n","",1),null,300)));
                            }
                            AssemblyFailure failure; string detail;
                            var system=MnaAssembler.AssembleDc(elements,graph,out failure,out detail);
                            var initial=new double[system.Order];
                            for(int i=0;i<system.NodeRows;i++) initial[i]=start;
                            var matrix=(double[,])system.A.Clone(); var rhs=(double[])system.B.Clone();
                            var seed=new List<NewtonIteration>{new NewtonIteration{Index=0,Residual=123,StepFraction=.25}};
                            var actual=NewtonSolver.Solve(system,diodes,initial,maxIterations:budget,log:seed);
                            var expected=LegacyNewtonSolver.Solve(system,diodes,initial,maxIterations:budget,log:seed);
                            Compare(actual,expected);
                            bool unchanged=seed.Count==1&&seed[0].Residual==123;
                            for(int i=0;i<system.Order;i++)
                            {
                                unchanged&=system.B[i]==rhs[i]&&initial[i]==(i<system.NodeRows?start:0);
                                for(int j=0;j<system.Order;j++) unchanged&=system.A[i,j]==matrix[i,j];
                            }
                            SelfTestHost.Check(unchanged,"Newton workspace: caller matrix, rhs, initial guess and supplied history remain unchanged");
                        }
            LinearAndSingularParity();
        }
        private static void LinearAndSingularParity()
        {
            foreach(bool singular in new[]{false,true})
            {
                var system=new MnaSystem{A=new double[,]{{singular?0:2}},B=new[]{1.0},NodeRows=1,BranchRows=0,
                    RowNet=new[]{new NetId("n")},RowLabels=new[]{"n"}};
                Compare(NewtonSolver.Solve(system,null,maxIterations:2),LegacyNewtonSolver.Solve(system,null,maxIterations:2));
                Compare(NewtonSolver.Solve(system,new List<DiodeElement>(),maxIterations:0),LegacyNewtonSolver.Solve(system,new List<DiodeElement>(),maxIterations:0));
            }
        }
        private static void Compare(NewtonResult a,NewtonResult b)
        {
            // Failure wording is intentionally not part of numerical parity:
            // the production solver now reports the largest residual equation,
            // while this frozen oracle still reports the largest unknown.
            bool same=a.Status==b.Status&&a.Stage==b.Stage&&a.Iterations==b.Iterations&&
                a.FinalResidual==b.FinalResidual&&a.History.Count==b.History.Count&&
                a.X!=null&&b.X!=null&&a.X.Length==b.X.Length;
            if(a.Status==NewtonStatus.Failed) same&=!string.IsNullOrWhiteSpace(a.FailureDetail);
            if(b.Status==NewtonStatus.Failed) same&=!string.IsNullOrWhiteSpace(b.FailureDetail);
            for(int i=0;same&&i<a.X.Length;i++) same&=a.X[i]==b.X[i];
            for(int i=0;same&&i<a.History.Count;i++) same&=a.History[i].Index==b.History[i].Index&&
                a.History[i].Residual==b.History[i].Residual&&a.History[i].StepFraction==b.History[i].StepFraction;
            SelfTestHost.Check(same,"Newton workspace: original solution, stage/refusal and full damping/residual history retained",
                "status "+a.Status+"/"+b.Status+", stage "+a.Stage+"/"+b.Stage+", iterations "+a.Iterations+"/"+b.Iterations
                +", residual "+a.FinalResidual.ToString("R",System.Globalization.CultureInfo.InvariantCulture)
                +"/"+b.FinalResidual.ToString("R",System.Globalization.CultureInfo.InvariantCulture)
                +", history "+a.History.Count+"/"+b.History.Count+", solution length "
                +(a.X==null?-1:a.X.Length)+"/"+(b.X==null?-1:b.X.Length));
        }
    }
}
