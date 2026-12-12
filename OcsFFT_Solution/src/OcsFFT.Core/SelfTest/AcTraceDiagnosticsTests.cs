using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcTraceDiagnosticsTests
    {
        private static AcBandRun Trace(double[] frequencies,double[] magnitudes,double[] phases=null,int missing=-1)
        {
            var cells=new List<AcBandCell>();
            for(int i=0;i<frequencies.Length;i++)
            {
                double phase=phases==null?0:phases[i];
                cells.Add(new AcBandCell
                {
                    FrequencyHz=frequencies[i],
                    Response=i==missing?(AcPoint?)null:new AcPoint {FrequencyHz=frequencies[i],Real=magnitudes[i]*Math.Cos(phase),Imaginary=magnitudes[i]*Math.Sin(phase)},
                    Failure=i==missing?"Synthetic refused fixture point":null
                });
            }
            return new AcBandRun {Index=1,Cells=cells.AsReadOnly(),RefusedPoints=missing<0?0:1};
        }
        public static void Run()
        {
            DelayAndGaps(); HalfPowerAndEdges(); NullAndBounds();
        }
        private static void DelayAndGaps()
        {
            var frequencies=new double[]{100,200,350,500,650};
            var magnitudes=new double[]{1,1,1,1,1};
            var phases=new double[frequencies.Length];
            for(int i=0;i<phases.Length;i++) phases[i]=-2*Math.PI*.001*frequencies[i];
            var result=AcTraceDiagnostics.Analyze(Trace(frequencies,magnitudes,phases));
            bool exact=true;
            foreach(var point in result.Points)
                exact&=point.GroupDelaySeconds.HasValue&&Math.Abs(point.GroupDelaySeconds.Value-.001)<1e-12;
            SelfTestHost.Check(exact,"AC trace: nearest-turn phase unwrap across atan2 branch reproduces a known pure delay on nonuniform frequency grid, including one-sided ends");
            result=AcTraceDiagnostics.Analyze(Trace(frequencies,magnitudes,phases,2));
            SelfTestHost.Check(!result.Points[2].GroupDelaySeconds.HasValue&&result.Points[1].Segment!=result.Points[3].Segment
                &&Math.Abs(result.Points[3].GroupDelaySeconds.Value-.001)<1e-12,
                "AC trace: refused point splits unwrap and derivative segments; no invented line or delay across missing solve");
            magnitudes[2]=0;
            result=AcTraceDiagnostics.Analyze(Trace(frequencies,magnitudes,phases));
            SelfTestHost.Check(!result.Points[2].UnwrappedPhaseRadians.HasValue&&result.Points[2].MagnitudeVolts==0
                &&result.Points[1].Segment!=result.Points[3].Segment,"AC trace: exact magnitude null remains visible but cannot provide phase or bridge unwrap segments");
        }
        private static void HalfPowerAndEdges()
        {
            double threshold=1/Math.Sqrt(2);
            var result=AcTraceDiagnostics.Analyze(Trace(new double[]{100,200,400,800,1600},new double[]{.2,threshold,1,threshold,.2}));
            SelfTestHost.Check(result.HalfPowerCrossings.Count==2&&result.EstimatedLowerHalfPowerHz==200&&result.EstimatedUpperHalfPowerHz==800
                &&Math.Abs(result.EstimatedBandwidthHz.Value-600)<1e-10&&Math.Abs(result.EstimatedQualityFactor.Value-2.0/3)<1e-12,
                "AC trace: exact half-power knots are not double-counted; width uses bracketing witnesses around sampled peak");
            result=AcTraceDiagnostics.Analyze(Trace(new double[]{100,200,400},new double[]{.5,1,.5}));
            double t=(threshold-.5)/.5;
            double expected=Math.Exp((1-t)*Math.Log(100)+t*Math.Log(200));
            SelfTestHost.Check(Math.Abs(result.EstimatedLowerHalfPowerHz.Value/expected-1)<1e-12,
                "AC trace: non-knot crossing is explicitly linear-magnitude versus log-frequency interpolation, not an unperformed circuit solve");
            result=AcTraceDiagnostics.Analyze(Trace(new double[]{100,200,400},new double[]{1,.8,.2}));
            SelfTestHost.Check(!result.EstimatedBandwidthHz.HasValue&&result.PeakQualification.Contains("band edge"),
                "AC trace: lowpass/band-edge maximum does not invent a two-sided resonance bandwidth or Q");
            result=AcTraceDiagnostics.Analyze(Trace(new double[]{100,200,400,800,1600},new double[]{.2,threshold,1,threshold,.2},missing:1));
            SelfTestHost.Check(!result.EstimatedLowerHalfPowerHz.HasValue&&!result.EstimatedBandwidthHz.HasValue,
                "AC trace: a half-power crossing beyond a refused gap is not used to certify the sampled peak segment width");
        }
        private static void NullAndBounds()
        {
            var result=AcTraceDiagnostics.Analyze(Trace(new double[]{100,200,400},new double[]{0,0,0}));
            SelfTestHost.Check(!result.HalfPowerMagnitude.HasValue&&!result.EstimatedQualityFactor.HasValue&&!result.Points[1].GroupDelaySeconds.HasValue,
                "AC trace: zero response does not become a zero-delay or finite-Q measurement");
            bool refused=false;
            try { AcTraceDiagnostics.Analyze(Trace(new double[]{100,100,400},new double[]{1,1,1})); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"AC trace: non-increasing frequencies refused before derivative division");
            refused=false;
            try { AcTraceDiagnostics.Analyze(Trace(new double[]{100,200,400},new double[]{1,1,1}),double.NaN); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"AC trace: nonfinite phase floor refused");
            SelfTestHost.Check(result.ToCsv().Contains("unwrap_segment")&&result.ToCsv().Contains("undefined")&&result.ToText().Contains("not a circuit re-solve"),
                "AC trace export: undefined values, segment identity and interpolation qualifications retained");
        }
    }
}
