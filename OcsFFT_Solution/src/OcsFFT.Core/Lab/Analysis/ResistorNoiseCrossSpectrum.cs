using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class NoiseOutputPair
    {
        public NetId Positive { get; }
        public NetId Negative { get; }
        public NoiseOutputPair(NetId positive,NetId negative)
        {
            if(positive.IsEmpty||negative.IsEmpty||positive==negative)
                throw new ArgumentException("Noise output needs two distinct nonempty nets.");
            Positive=positive;
            Negative=negative;
        }
    }
    public sealed class ResistorCrossNoisePoint
    {
        public double FrequencyHz { get; internal set; }
        public double AmplitudeDensity1=>Math.Sqrt(Density1);
        public double AmplitudeDensity2=>Math.Sqrt(Density2);
        public double DifferentialAmplitudeDensity=>Math.Sqrt(DifferentialDensity);
        public double? CrossPhaseDegrees=>CrossDensity12.Magnitude>0?Math.Atan2(CrossDensity12.Imaginary,CrossDensity12.Real)*180/Math.PI:(double?)null;
        public double Density1 { get; internal set; }
        public double Density2 { get; internal set; }
        public Complex CrossDensity12 { get; internal set; }
        public double DifferentialDensity { get; internal set; }
        public double? MagnitudeSquaredCoherence { get; internal set; }
        public double CumulativeVariance1 { get; internal set; }
        public double CumulativeVariance2 { get; internal set; }
        public double CumulativeDifferentialVariance { get; internal set; }
        public Complex CumulativeCrossCovariance { get; internal set; }
        public NoiseCovarianceDiagnostics CovarianceDiagnostics { get; internal set; }
    }
    public sealed class ResistorCrossNoiseContribution
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Model { get; internal set; }
        public double Variance1 { get; internal set; }
        public double Variance2 { get; internal set; }
        public double DifferentialVariance { get; internal set; }
        public Complex CrossIntegral12 { get; internal set; }
    }
    public sealed partial class ResistorCrossNoiseReport
    {
        public IReadOnlyList<ResistorCrossNoisePoint> Points { get; internal set; }
        public IReadOnlyList<ResistorCrossNoiseContribution> Contributions { get; internal set; }
        public NoiseOutputPair Output1 { get; internal set; }
        public NoiseOutputPair Output2 { get; internal set; }
        public double Pole1Hz { get; internal set; }
        public double Pole2Hz { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public double Variance1 { get; internal set; }
        public double Variance2 { get; internal set; }
        public double DifferentialVariance { get; internal set; }
        public Complex CrossIntegral12 { get; internal set; }
        public double? IntegratedRealCorrelation { get; internal set; }
        public double DifferentialQuadratureDifference { get; internal set; }
        public ElectrothermalDcResult ThermalEquilibrium { get; internal set; }
        public NoiseCovarianceDiagnostics IntegratedCovarianceDiagnostics { get; internal set; }
        public double MaximumSpectralIdentityResidual { get; internal set; }
    }
    public sealed partial class ResistorNoisePlan
    {
        private sealed class CrossRow
        {
            public double First;
            public double Second;
            public double Difference;
            public Complex Cross;
        }
        private static Complex Receiver(double frequency,double pole)
        {
            if(pole==0)
                return Complex.One;
            if(frequency<=pole)
            {
                double ratio=frequency/pole;
                return new Complex(1,-ratio)/(1+ratio*ratio);
            }
            double inverse=pole/frequency;
            return new Complex(inverse*inverse,-inverse)/(1+inverse*inverse);
        }
        private static Complex CrossChecked(Complex value)
        {
            if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)||!double.IsFinite(value.Magnitude))
                throw new ArgumentException("Cross-noise computation exceeds finite numeric support.");
            return value;
        }
        private static double CrossChecked(double value)
        {
            if(!double.IsFinite(value)||value<0)
                throw new ArgumentException("Cross-noise variance outside finite nonnegative support.");
            return value;
        }
        private static Complex Phasor(AcPoint value)=>new Complex(value.Real,value.Imaginary);
        private List<CrossRow> CrossAt(double frequency,NoiseOutputPair first,NoiseOutputPair second,double pole1,double pole2,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var zero=new Dictionary<ComponentInstanceId,AcExcitation>();
            AcRepeatedRightHandSides factors = null;
            List<LabElement> injected = null;
            // Validate both output pairs even when there are no noise generators.
            Response(_linear,_graph,frequency,first.Positive,first.Negative,zero,ref factors);
            Response(_linear,_graph,frequency,second.Positive,second.Negative,zero,ref factors);
            var rows=new List<CrossRow>();
            var receiver1=Receiver(frequency,pole1);
            var receiver2=Receiver(frequency,pole2);
            foreach(var transfer in _transfers)
            {
                token.ThrowIfCancellationRequested();
                var elements=TransferElements(transfer,ref injected);
                var h1=CrossChecked(Phasor(Response(elements,_graph,frequency,first.Positive,first.Negative,transfer.Drives,ref factors))*receiver1);
                var h2=CrossChecked(Phasor(Response(elements,_graph,frequency,second.Positive,second.Negative,transfer.Drives,ref factors))*receiver2);
                var difference=CrossChecked(h1-h2);
                rows.Add(new CrossRow
                {
                    First=CrossChecked(transfer.InputDensity*h1.Magnitude*h1.Magnitude),
                    Second=CrossChecked(transfer.InputDensity*h2.Magnitude*h2.Magnitude),
                    Cross=CrossChecked(transfer.InputDensity*h1*Complex.Conjugate(h2)),
                    Difference=CrossChecked(transfer.InputDensity*difference.Magnitude*difference.Magnitude)
                });
            }
            return rows;
        }
        public ResistorCrossNoiseReport IntegrateCross(double start,double stop,int points,NoiseOutputPair first,NoiseOutputPair second,
            double receiverPole1=0,double receiverPole2=0,CancellationToken cancellation=default(CancellationToken))
        {
            if(first==null||second==null)
                throw new ArgumentNullException();
            if(!double.IsFinite(start)||!double.IsFinite(stop)||start<=0||stop<=start||points<3||points>4097||points%2==0)
                throw new ArgumentException("Cross-noise integration requires finite 0 < start < stop and odd 3..4097 samples.");
            if(!double.IsFinite(receiverPole1)||!double.IsFinite(receiverPole2)||receiverPole1<0||receiverPole2<0)
                throw new ArgumentException("Receiver poles must be finite nonnegative Hz; zero disables a pole.");
            if(2.0*points*(1+_transfers.Count)*_order*_order*_order>2e8)
                throw new ArgumentException("Cross-noise whole-band dense work budget exceeded; reduce points or circuit size.");
            var sampled=new List<ResistorCrossNoisePoint>();
            var integral1=new double[_transfers.Count];
            var integral2=new double[_transfers.Count];
            var integralDifference=new double[_transfers.Count];
            var integralCross=new Complex[_transfers.Count];
            List<CrossRow> previous=null;
            double logStart=Math.Log(start),logStop=Math.Log(stop),coarse=0,coarseDensity=0,coarseFrequency=0;
            double variance1=0,variance2=0,differential=0,maximumIdentityResidual=0;
            Complex covariance=Complex.Zero;
            for(int i=0;i<points;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double f=i==0?start:i==points-1?stop:Math.Exp(logStart+(logStop-logStart)*i/(points-1));
                if(!double.IsFinite(f)||(i>0&&f<=sampled[i-1].FrequencyHz))
                    throw new ArgumentException("Cross-noise frequency grid is not numerically distinct.");
                var rows=CrossAt(f,first,second,receiverPole1,receiverPole2,cancellation);
                var point=new ResistorCrossNoisePoint {FrequencyHz=f};
                for(int j=0;j<rows.Count;j++)
                {
                    var row=rows[j];
                    point.Density1=CrossChecked(point.Density1+row.First);
                    point.Density2=CrossChecked(point.Density2+row.Second);
                    point.DifferentialDensity=CrossChecked(point.DifferentialDensity+row.Difference);
                    point.CrossDensity12=CrossChecked(point.CrossDensity12+row.Cross);
                    if(i>0)
                    {
                        double halfWidth=(f-sampled[i-1].FrequencyHz)/2;
                        integral1[j]=CrossChecked(integral1[j]+halfWidth*row.First+halfWidth*previous[j].First);
                        integral2[j]=CrossChecked(integral2[j]+halfWidth*row.Second+halfWidth*previous[j].Second);
                        integralDifference[j]=CrossChecked(integralDifference[j]+halfWidth*row.Difference+halfWidth*previous[j].Difference);
                        integralCross[j]=CrossChecked(integralCross[j]+halfWidth*row.Cross+halfWidth*previous[j].Cross);
                    }
                }
                variance1=variance2=differential=0;
                covariance=Complex.Zero;
                for(int j=0;j<rows.Count;j++)
                {
                    variance1=CrossChecked(variance1+integral1[j]);
                    variance2=CrossChecked(variance2+integral2[j]);
                    differential=CrossChecked(differential+integralDifference[j]);
                    covariance=CrossChecked(covariance+integralCross[j]);
                }
                point.CumulativeVariance1=variance1;
                point.CumulativeVariance2=variance2;
                point.CumulativeDifferentialVariance=differential;
                point.CumulativeCrossCovariance=covariance;
                point.CovarianceDiagnostics=NoiseCovarianceDiagnostics.Analyze(point.Density1,point.Density2,point.CrossDensity12,point.DifferentialDensity);
                if(point.CovarianceDiagnostics.RelativeDifferenceIdentityResidual.HasValue)
                    maximumIdentityResidual=Math.Max(maximumIdentityResidual,point.CovarianceDiagnostics.RelativeDifferenceIdentityResidual.Value);
                if(point.Density1>0&&point.Density2>0)
                {
                    double normalized=(point.CrossDensity12/Math.Sqrt(point.Density1)/Math.Sqrt(point.Density2)).Magnitude;
                    if(!double.IsFinite(normalized)||normalized>1+1e-8)
                        throw new ArgumentException("Cross-noise spectral covariance violates finite positive-semidefinite support.");
                    point.MagnitudeSquaredCoherence=Math.Min(1,normalized*normalized);
                }
                if(i%2==0)
                {
                    if(i>0)
                    {
                        double halfWidth=(f-coarseFrequency)/2;
                        coarse=CrossChecked(coarse+halfWidth*coarseDensity+halfWidth*point.DifferentialDensity);
                    }
                    coarseDensity=point.DifferentialDensity;
                    coarseFrequency=f;
                }
                sampled.Add(point);
                previous=rows;
            }
            var contributions=new List<ResistorCrossNoiseContribution>();
            for(int j=0;j<_transfers.Count;j++)
                contributions.Add(new ResistorCrossNoiseContribution
                {
                    Primitive=_transfers[j].Owner,Model=_transfers[j].Model,Variance1=integral1[j],Variance2=integral2[j],
                    DifferentialVariance=integralDifference[j],CrossIntegral12=integralCross[j]
                });
            contributions.Sort((a,b)=>b.DifferentialVariance.CompareTo(a.DifferentialVariance));
            double? correlation=null;
            if(variance1>0&&variance2>0)
            {
                double value=covariance.Real/Math.Sqrt(variance1)/Math.Sqrt(variance2);
                if(!double.IsFinite(value)||Math.Abs(value)>1+1e-8)
                    throw new ArgumentException("Integrated cross-noise correlation outside numerical support.");
                correlation=Math.Max(-1,Math.Min(1,value));
            }
            cancellation.ThrowIfCancellationRequested();
            return new ResistorCrossNoiseReport
            {
                Points=sampled.AsReadOnly(),Contributions=contributions.AsReadOnly(),Output1=first,Output2=second,
                Pole1Hz=receiverPole1,Pole2Hz=receiverPole2,AmbientCelsius=_ambient,Variance1=variance1,Variance2=variance2,
                DifferentialVariance=differential,CrossIntegral12=covariance,IntegratedRealCorrelation=correlation,
                DifferentialQuadratureDifference=Math.Abs(differential-coarse),ThermalEquilibrium=ThermalEquilibrium,
                IntegratedCovarianceDiagnostics=NoiseCovarianceDiagnostics.Analyze(variance1,variance2,covariance,differential),
                MaximumSpectralIdentityResidual=maximumIdentityResidual
            };
        }
    }
}
