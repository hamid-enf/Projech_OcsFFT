using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ResistorCrossNoiseTests
    {
        private static ParameterSpec P(double r)=>NonlinearStorageModelTests.P("R","ohm",r);
        private static ResistorNoisePlan Plan(bool independent=false)
        {
            var graph=new CircuitGraph(); var a=new NetId("a"); var b=new NetId("b"); var g=new NetId("g");
            graph.AddNet(a,false); graph.AddNet(g,true);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("ra"),ElementKind.Resistor,a,g,P(1000))};
            if(independent)
            {
                graph.AddNet(b,false);
                elements.Add(new LabElement(new ComponentInstanceId("rb"),ElementKind.Resistor,b,g,P(2000)));
            }
            return ResistorNoisePlan.Create(graph,elements,new ValueMap(),25);
        }
        public static void Run()
        {
            CommonAndReversed(); IndependentAndReceivers(); BoundsAndCovariance();
        }
        private static void CommonAndReversed()
        {
            var a=new NoiseOutputPair(new NetId("a"),new NetId("g")); var reversed=new NoiseOutputPair(new NetId("g"),new NetId("a"));
            var common=Plan().IntegrateCross(100,1000,5,a,a);
            double expected=4*1.380649e-23*298.15*1000*900;
            bool valid=Math.Abs(common.Variance1/expected-1)<1e-12&&common.DifferentialVariance==0&&Math.Abs(common.IntegratedRealCorrelation.Value-1)<1e-12;
            foreach(var point in common.Points) valid&=Math.Abs(point.MagnitudeSquaredCoherence.Value-1)<1e-12&&point.DifferentialDensity==0;
            SelfTestHost.Check(valid,"resistor cross noise: identical outputs share the same primitive source, yield unit coherence and cancel directly, not as two independent noise powers");
            var opposite=Plan().IntegrateCross(100,1000,5,a,reversed);
            SelfTestHost.Check(Math.Abs(opposite.DifferentialVariance/expected-4)<1e-12&&Math.Abs(opposite.IntegratedRealCorrelation.Value+1)<1e-12
                &&opposite.CrossIntegral12.Real<0,"resistor cross noise: polarity reversal changes cross sign and gives fourfold difference variance");
            SelfTestHost.Check(common.ToCsv().Contains("cross_phase_deg")&&common.ToText().Contains("NOT an imaginary real-process covariance"),
                "cross-noise reports retain complex phase, real-covariance interpretation and finite-band assumptions");
        }
        private static void IndependentAndReceivers()
        {
            var a=new NoiseOutputPair(new NetId("a"),new NetId("g")); var b=new NoiseOutputPair(new NetId("b"),new NetId("g"));
            var independent=Plan(true).IntegrateCross(100,1000,5,a,b);
            SelfTestHost.Check(independent.CrossIntegral12.Magnitude==0&&independent.IntegratedRealCorrelation==0
                &&Math.Abs(independent.DifferentialVariance/(independent.Variance1+independent.Variance2)-1)<1e-12,
                "resistor cross noise: truly independent resistor islands have zero cross spectrum and additive differential variances");
            var filtered=Plan().IntegrateCross(100,1000,5,a,a,0,1000);
            var end=filtered.Points[filtered.Points.Count-1];
            SelfTestHost.Check(Math.Abs(end.Density2/end.Density1-.5)<1e-12&&Math.Abs(end.CrossPhaseDegrees.Value-45)<1e-10
                &&Math.Abs(end.DifferentialDensity/end.Density1-.5)<1e-12&&Math.Abs(end.MagnitudeSquaredCoherence.Value-1)<1e-12,
                "resistor cross noise: separate complex receiver phase is retained; at its pole H2=(1-j)/2 gives +45 degree S12 and nonzero difference despite one shared source");
        }
        private static void BoundsAndCovariance()
        {
            var a=new NoiseOutputPair(new NetId("a"),new NetId("g")); bool refused=false;
            try { Plan().IntegrateCross(100,1000,4,a,a); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"cross noise: even nested-quadrature sample count refused");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); refused=false;
            try { Plan().IntegrateCross(100,1000,5,a,a,cancellation:cancel.Token); } catch(OperationCanceledException) { refused=true; } cancel.Dispose();
            SelfTestHost.Check(refused,"cross noise: pre-cancelled band returns no partial successful spectrum");
            refused=false;
            try { NoiseCovarianceDiagnostics.Analyze(1,1,new System.Numerics.Complex(2,0),0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"cross noise: non-positive-semidefinite covariance is refused, not silently clipped to a plausible spectrum");
            var zero=NoiseCovarianceDiagnostics.Analyze(0,0,System.Numerics.Complex.Zero,0);
            SelfTestHost.Check(zero.ZeroScale&&!zero.RelativeDifferenceIdentityResidual.HasValue,
                "cross covariance: zero scale leaves normalized diagnostic undefined rather than reporting an artificial zero error");
        }
    }
}
