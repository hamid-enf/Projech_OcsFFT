using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Finite, time-weighted moments of the raw piecewise-linear record.
    /// The sample-count mean is exposed separately; adaptive solver sampling
    /// density must not silently bias the reported physical-time mean.</summary>
    public sealed class ScopeRawRecordStatistics
    {
        public int SampleCount { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double DurationSeconds { get { return EndSeconds-StartSeconds; } }
        public double MinimumVolts { get; }
        public double MaximumVolts { get; }
        public double MinimumAtSeconds { get; }
        public double MaximumAtSeconds { get; }
        public double FirstVolts { get; }
        public double LastVolts { get; }
        public double MeanVolts { get; }
        public double SampleMeanVolts { get; }
        public double RmsVolts { get; }
        public double AcRmsVolts { get; }
        public double IntegralVoltSeconds { get; }
        public double MinimumStepSeconds { get; }
        public double MaximumStepSeconds { get; }
        public bool HasUniformSpacing { get; }
        public double? UniformSampleRateHz { get; }
        public double PeakToPeakVolts
        {
            get
            {
                double span=MaximumVolts-MinimumVolts;
                return double.IsFinite(span)?span:double.NaN;
            }
        }

        public ScopeRawRecordStatistics(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage)
        {
            Validate(time,voltage);
            SampleCount=time.Length;
            StartSeconds=time[0];
            EndSeconds=time[time.Length-1];
            FirstVolts=voltage[0];
            LastVolts=voltage[voltage.Length-1];
            double minimum=voltage[0];
            double maximum=voltage[0];
            int minimumIndex=0;
            int maximumIndex=0;
            double minimumStep=double.PositiveInfinity;
            double maximumStep=0;
            for(int i=1;i<voltage.Length;i++)
            {
                if(voltage[i]<minimum) { minimum=voltage[i]; minimumIndex=i; }
                if(voltage[i]>maximum) { maximum=voltage[i]; maximumIndex=i; }
                double step=time[i]-time[i-1];
                minimumStep=Math.Min(minimumStep,step);
                maximumStep=Math.Max(maximumStep,step);
            }
            MinimumVolts=minimum;
            MaximumVolts=maximum;
            MinimumAtSeconds=time[minimumIndex];
            MaximumAtSeconds=time[maximumIndex];
            MinimumStepSeconds=minimumStep;
            MaximumStepSeconds=maximumStep;
            HasUniformSpacing=maximumStep-minimumStep<=maximumStep*1e-8;
            double nominalStep=DurationSeconds/(SampleCount-1);
            double nominalRate=1/nominalStep;
            if(HasUniformSpacing&&double.IsFinite(nominalRate)) UniformSampleRateHz=nominalRate;
            if(minimum==maximum)
            {
                MeanVolts=minimum;
                SampleMeanVolts=minimum;
                RmsVolts=Math.Abs(minimum);
                double constantIntegral=minimum*DurationSeconds;
                IntegralVoltSeconds=double.IsFinite(constantIntegral)?constantIntegral:double.NaN;
                return;
            }
            double scale=Math.Max(Math.Abs(minimum),Math.Abs(maximum));
            if(scale==0) return;
            var mean=new CompensatedSum();
            var sampleMean=new CompensatedSum();
            foreach(double value in voltage) sampleMean.Add(value/scale/voltage.Length);
            for(int i=1;i<time.Length;i++)
            {
                double weight=(time[i]-time[i-1])/DurationSeconds;
                mean.Add((voltage[i-1]/scale+voltage[i]/scale)*.5*weight);
            }
            double normalizedMean=Math.Clamp(mean.Value,-1,1);
            var variance=new CompensatedSum();
            for(int i=1;i<time.Length;i++)
            {
                double a=voltage[i-1]/scale-normalizedMean;
                double b=voltage[i]/scale-normalizedMean;
                // Integrating the squared linear segment exactly avoids
                // treating sparse endpoint samples as a zero-order hold.
                double moment=(a*a+a*b+b*b)/3;
                variance.Add(moment*((time[i]-time[i-1])/DurationSeconds));
            }
            double normalizedVariance=Math.Clamp(variance.Value,0,1);
            MeanVolts=normalizedMean*scale;
            SampleMeanVolts=Math.Clamp(sampleMean.Value,-1,1)*scale;
            AcRmsVolts=Math.Sqrt(normalizedVariance)*scale;
            RmsVolts=Math.Sqrt(Math.Clamp(normalizedVariance+normalizedMean*normalizedMean,0,1))*scale;
            double integral=MeanVolts*DurationSeconds;
            IntegralVoltSeconds=double.IsFinite(integral)?integral:double.NaN;
        }

        internal static void Validate(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage)
        {
            if(time.Length!=voltage.Length||time.Length<2)
                throw new ArgumentException("Raw analysis requires at least two paired time/voltage samples.");
            for(int i=0;i<time.Length;i++)
            {
                if(!double.IsFinite(time[i])||!double.IsFinite(voltage[i]))
                    throw new ArgumentException("Raw analysis cannot use nonfinite samples.");
                if(i>0&&(time[i]<=time[i-1]||!double.IsFinite(time[i]-time[i-1])))
                    throw new ArgumentException("Raw analysis requires increasing, representable physical intervals.");
            }
            if(!double.IsFinite(time[time.Length-1]-time[0]))
                throw new ArgumentException("Raw analysis duration is not representable.");
        }

        private struct CompensatedSum
        {
            private double _sum;
            private double _correction;
            internal double Value { get { return _sum; } }
            internal void Add(double value)
            {
                double corrected=value-_correction;
                double total=_sum+corrected;
                _correction=(total-_sum)-corrected;
                _sum=total;
            }
        }
    }
}
