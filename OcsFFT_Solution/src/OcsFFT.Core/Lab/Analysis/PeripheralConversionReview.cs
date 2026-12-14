using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AdcApertureWitness
    {
        public double LowerSeconds { get; }
        public double ApertureSeconds { get; }
        public double Signal { get; }
        public double Reference { get; }
        public int ExpectedCode { get; }
        public int RetainedCode { get; }
        public double ExpectedDue { get; }
        public double RetainedDue { get; }
        public bool CodeMatches => ExpectedCode==RetainedCode;
        public bool DeadlineMatches => Math.Abs(ExpectedDue-RetainedDue)<=1e-14;
        public double LowerBinVolts => Reference*ExpectedCode/256;
        public double UpperBinVolts => Reference*(ExpectedCode+1)/256;
        public bool Saturated => Signal>=Reference||Signal<=0;
        internal AdcApertureWitness(double lower,double seconds,double signal,double reference,int code,double retainedDue,double latency)
        {
            LowerSeconds=lower;
            ApertureSeconds=seconds;
            Signal=signal;
            Reference=reference;
            ExpectedCode=signal<=0?0:signal>=reference?255:Math.Min(255,(int)Math.Floor(256*signal/reference));
            RetainedCode=code;
            ExpectedDue=seconds+latency;
            RetainedDue=retainedDue;
            if(retainedDue<seconds) throw new ArgumentException("Aperture cannot have a deadline in its past.");
        }
    }
    public sealed class AdcCompletionWitness
    {
        public double Seconds { get; }
        public double Due { get; }
        public int ExpectedCode { get; }
        public int RetainedLatch { get; }
        public double Lateness => Seconds-Due;
        public bool CodeMatches => ExpectedCode==RetainedLatch;
        internal AdcCompletionWitness(double seconds,double due,int code,int latch)
        {
            Seconds=seconds;
            Due=due;
            ExpectedCode=code;
            RetainedLatch=latch;
        }
    }
    public sealed class PeripheralConversionReview
    {
        public string Component { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<AdcApertureWitness> Apertures { get; }
        public IReadOnlyList<AdcCompletionWitness> Completions { get; }
        public int MismatchCount { get; }
        public int SampleHoldMismatchCount { get; }
        public PeripheralConversionReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted ADC history required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual ADC construction required.");
            if(model.Function!=GeneralIcFunction.ParallelAdc8) throw new ArgumentException("Parallel ADC review cannot be applied to another function.");
            var apertures=new List<AdcApertureWitness>();
            var completions=new List<AdcCompletionWitness>();
            int holdMismatch=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var before=run.Samples[index-1];
                var sample=run.Samples[index];
                double Old(string key) => before.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double Now(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double V(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
                bool aperture=Now("peripheral.apertures")>Old("peripheral.apertures");
                bool completion=Now("peripheral.completions")>Old("peripheral.completions");
                if(aperture)
                {
                    double due=Now("peripheral.adc-due");
                    apertures.Add(new AdcApertureWitness(before.Seconds,sample.Seconds,V("AIN"),V("VREF"),(int)Now("peripheral.sampled-code"),due,model.V("conversionSeconds")));
                    if(Now("peripheral.sampled-input")!=V("AIN")||Now("peripheral.sampled-reference")!=V("VREF")) holdMismatch++;
                }
                if(completion)
                    completions.Add(new AdcCompletionWitness(sample.Seconds,Old("peripheral.adc-due"),(int)Old("peripheral.sampled-code"),(int)Now("latch")));
                if(!aperture&&Old("peripheral.adc-busy")!=0&&Now("peripheral.adc-busy")!=0)
                {
                    foreach(string key in new[] {"peripheral.sampled-input","peripheral.sampled-reference","peripheral.sampled-code","peripheral.adc-due"})
                        if(Old(key)!=Now(key)) holdMismatch++;
                }
            }
            Component=component;
            CompleteRun=run.IsComplete;
            Apertures=apertures.AsReadOnly();
            Completions=completions.AsReadOnly();
            SampleHoldMismatchCount=holdMismatch;
            MismatchCount=holdMismatch+apertures.Count(p=>!p.CodeMatches||!p.DeadlineMatches)+completions.Count(p=>!p.CodeMatches||p.Lateness< -1e-14);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual ADC aperture/completion review / "+Component+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; apertures / completions = "+Apertures.Count+" / "+Completions.Count+"; mismatches = "+MismatchCount);
            foreach(var p in Apertures)
            {
                text.AppendLine("Aperture in represented bracket ("+N(p.LowerSeconds)+", "+N(p.ApertureSeconds)+"] s; signal/reference = "+N(p.Signal)+" / "+N(p.Reference)+" V");
                text.AppendLine("Expected / retained code = "+p.ExpectedCode+" / "+p.RetainedCode+"; nominal bin ["+N(p.LowerBinVolts)+", "+N(p.UpperBinVolts)+") V; saturation = "+p.Saturated);
                text.AppendLine("Expected / retained due = "+N(p.ExpectedDue)+" / "+N(p.RetainedDue)+" s");
            }
            foreach(var p in Completions)
                text.AppendLine("Completion = "+N(p.Seconds)+" s; lateness = "+N(p.Lateness)+" s; expected / latched code = "+p.ExpectedCode+" / "+p.RetainedLatch);
            text.AppendLine("Held-sample mutation mismatches = "+SampleHoldMismatchCount+". Quantization bins describe this exact educational decision rule, not commercial INL/DNL or reconstructed analog accuracy. Completion does not mean finite delayed output pins have settled.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,kind,seconds,signal_V,reference_V,expected_code,retained_code,expected_due_s,retained_due_s,lateness_s\n");
            foreach(var p in Apertures)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),"aperture",N(p.ApertureSeconds),N(p.Signal),N(p.Reference),p.ExpectedCode,p.RetainedCode,N(p.ExpectedDue),N(p.RetainedDue),""));
            foreach(var p in Completions)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),"completion",N(p.Seconds),"","",p.ExpectedCode,p.RetainedLatch,N(p.Due),"",N(p.Lateness)));
            return text.ToString();
        }
    }
}
