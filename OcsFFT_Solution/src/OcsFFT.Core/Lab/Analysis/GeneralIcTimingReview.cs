using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcClockWitness
    {
        public double Lower { get; }
        public double Upper { get; }
        public string DataPin { get; }
        public string ClockPin { get; }
        public double LastRepresentedDataChange { get; }
        public double? PreviousRepresentedClock { get; }
        public double SetupSeparation => Upper-LastRepresentedDataChange;
        public double? ClockSeparation => PreviousRepresentedClock.HasValue?Upper-PreviousRepresentedClock.Value:null;
        public double RequiredSetup { get; }
        public double RequiredPeriod { get; }
        public bool ResetActive { get; }
        public bool DataGray { get; }
        public bool ClockGray { get; }
        internal GeneralIcClockWitness(double lower,double upper,string data,string clock,double lastData,double? priorClock,double setup,double period,bool reset,bool dataGray,bool clockGray)
        {
            Lower=lower;
            Upper=upper;
            DataPin=data;
            ClockPin=clock;
            LastRepresentedDataChange=lastData;
            PreviousRepresentedClock=priorClock;
            RequiredSetup=setup;
            RequiredPeriod=period;
            ResetActive=reset;
            DataGray=dataGray;
            ClockGray=clockGray;
        }
    }
    public sealed class GeneralIcTimingReview
    {
        public string Component { get; }
        public IReadOnlyList<GeneralIcClockWitness> Clocks { get; }
        public int RepresentedHoldViolations { get; }
        public int RepresentedSetupViolations { get; }
        public int RepresentedPeriodViolations { get; }
        public GeneralIcTimingReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted general IC sequence required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual general IC construction required.");
            bool flipFlop=model.Function==GeneralIcFunction.DFlipFlop,shift=model.Function==GeneralIcFunction.ShiftRegister8;
            if(!flipFlop&&!shift) throw new ArgumentException("Represented data/clock setup/hold review applies only to the explicitly clocked DFF/shift-register functions.");
            string data=flipFlop?"D":"SER",clock=flipFlop?"CLK":"SCLK";
            var clocks=new List<GeneralIcClockWitness>();
            double lastData=0,holdUntil=0;
            double? previousClock=null;
            int holdViolations=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var previous=run.Samples[index-1];
                var sample=run.Samples[index];
                double A(string key) => previous.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double B(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                bool enabled=B("powered")!=0&&B("shutdown")==0;
                bool reset=flipFlop?B("input.RESETN")==0||B("input.SETN")==0:B("input.CLEARN")==0;
                if(!enabled)
                {
                    lastData=sample.Seconds;
                    holdUntil=0;
                    previousClock=null;
                    continue;
                }
                bool changed=A("input."+data)!=B("input."+data);
                if(changed)
                {
                    if(sample.Seconds<holdUntil&&!reset) holdViolations++;
                    lastData=sample.Seconds;
                }
                if(reset) holdUntil=0;
                bool rising=A("input."+clock)==0&&B("input."+clock)!=0;
                if(!rising) continue;
                bool Gray(string pin) => sample.Observation(component,"general-ic.input."+pin+".gray-band")!=0;
                clocks.Add(new GeneralIcClockWitness(previous.Seconds,sample.Seconds,data,clock,lastData,previousClock,model.V("setupTime"),model.V("minimumClockPeriod"),reset,Gray(data),Gray(clock)));
                if(!reset)
                {
                    holdUntil=sample.Seconds+model.V("holdTime");
                    previousClock=sample.Seconds;
                }
            }
            Component=component;
            Clocks=clocks.AsReadOnly();
            RepresentedHoldViolations=holdViolations;
            RepresentedSetupViolations=clocks.Count(p=>!p.ResetActive&&p.SetupSeparation<p.RequiredSetup);
            RepresentedPeriodViolations=clocks.Count(p=>!p.ResetActive&&p.ClockSeparation.HasValue&&p.ClockSeparation.Value<p.RequiredPeriod);
        }
        public string Describe()
        {
            string N(double? v) => v?.ToString("G12",CultureInfo.InvariantCulture)??"unavailable";
            var text=new StringBuilder("Independent represented data/clock timing witnesses / "+Component+"\n");
            text.AppendLine("Represented setup / hold / period violations = "+RepresentedSetupViolations+" / "+RepresentedHoldViolations+" / "+RepresentedPeriodViolations);
            foreach(var p in Clocks)
            {
                text.AppendLine(p.ClockPin+" rising was represented within ("+N(p.Lower)+", "+N(p.Upper)+"] s; data pin = "+p.DataPin+"; reset/set/clear active = "+p.ResetActive);
                text.AppendLine("  separation from last represented data change = "+N(p.SetupSeparation)+" s; required retained setup = "+N(p.RequiredSetup)+" s");
                text.AppendLine("  represented clock separation = "+N(p.ClockSeparation)+" s; required minimum period = "+N(p.RequiredPeriod)+" s; data/clock gray = "+p.DataGray+" / "+p.ClockGray);
            }
            text.AppendLine("These are sampled endpoint separations, not continuous-time setup/hold proof. A data input can cross and return between endpoints without a represented change. Gray inputs retain prior sampled state; metastability is not simulated. Async recovery/removal, clock skew and manufacturer timing correlation remain unknown.");
            text.AppendLine("A complete successful trajectory should not contain retained setup/hold/clock violations because the commit adapter refuses them. The independent report is an evidence audit, not a relaxation of those checks or a fabricated hardware pass.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? v) => v?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("component,data_pin,clock_pin,lower_s,upper_s,last_represented_data_s,previous_clock_s,setup_separation_s,required_setup_s,clock_separation_s,required_period_s,reset_active,data_gray,clock_gray\n");
            foreach(var p in Clocks) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),p.DataPin,p.ClockPin,N(p.Lower),N(p.Upper),N(p.LastRepresentedDataChange),N(p.PreviousRepresentedClock),N(p.SetupSeparation),N(p.RequiredSetup),N(p.ClockSeparation),N(p.RequiredPeriod),p.ResetActive.ToString(),p.DataGray.ToString(),p.ClockGray.ToString()}));
            return text.ToString();
        }
    }
}
