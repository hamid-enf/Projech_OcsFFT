using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum AssemblyProbeKind { DifferentialVoltage, TerminalCurrent, ComponentPower, InternalState, Observation }
    public sealed class AssemblyProbeDefinition
    {
        public string Id { get; }
        public AssemblyProbeKind Kind { get; }
        public string Component { get; }
        public string First { get; }
        public string Second { get; }
        public AssemblyProbeDefinition(string id,AssemblyProbeKind kind,string component,string first,string second="0")
        {
            PhysicalAssemblyDocument.Identifier(id,"probe");
            if(!Enum.IsDefined(kind)||string.IsNullOrWhiteSpace(first)) throw new ArgumentException("Named supported physical probe target required.");
            Id=id;
            Kind=kind;
            Component=component;
            First=first;
            Second=second;
        }
        public AssemblyProbeSeries Extract(PhysicalAssemblyRun run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            AssemblyComponent part=null;
            if(Kind!=AssemblyProbeKind.DifferentialVoltage) part=run.Document.Components.SingleOrDefault(c=>c.Id==Component)??throw new ArgumentException("Probe references no stable physical component.");
            string unit;
            Func<PhysicalAssemblySnapshot,double?> read;
            switch(Kind)
            {
                case AssemblyProbeKind.DifferentialVoltage:
                    if(!run.Document.Nodes.Any(n=>n.Id==First)||!run.Document.Nodes.Any(n=>n.Id==Second)) throw new ArgumentException("Voltage probe requires two explicit nodes, including reference if intended.");
                    unit="V";
                    read=s=>s.NodeVolts[First]-s.NodeVolts[Second];
                    break;
                case AssemblyProbeKind.TerminalCurrent:
                    if(!part.PinIds.Contains(First)) throw new ArgumentException("Current probe requires an actual physical pin, not a guessed two-terminal branch direction.");
                    unit="A";
                    read=s=>s.HasIntervalReceipt?s.TerminalCurrents[part.Id+":"+First]:null;
                    break;
                case AssemblyProbeKind.ComponentPower:
                    unit="W";
                    read=s=>s.HasIntervalReceipt?s.Observation(part.Id,"terminal-power"):null;
                    break;
                case AssemblyProbeKind.InternalState:
                    var variable=run.Layout.Variables.SingleOrDefault(v=>v.Key==part.Id+"."+First)??throw new ArgumentException("No such retained physical internal state.");
                    unit=variable.Unit;
                    read=s=>s.State(run.Layout,part,First);
                    break;
                case AssemblyProbeKind.Observation:
                    string key=part.Id+"."+First;
                    if(!run.Samples[1].Observations.TryGetValue(key,out var observation)) throw new ArgumentException("No such physical observation channel.");
                    unit=observation.Unit;
                    read=s=>s.HasIntervalReceipt?s.Observations[key].Value:null;
                    break;
                default:
                    throw new ArgumentException("Unsupported probe kind.");
            }
            return new AssemblyProbeSeries(this,unit,run.Samples.Select(s=>s.Seconds),run.Samples.Select(read));
        }
    }
    public sealed class AssemblyRepresentedCrossing
    {
        public double BracketStart { get; }
        public double BracketEnd { get; }
        public double LinearRepresentationSeconds { get; }
        public bool Rising { get; }
        public AssemblyRepresentedCrossing(double start,double end,double represented,bool rising)
        {
            BracketStart=start;
            BracketEnd=end;
            LinearRepresentationSeconds=represented;
            Rising=rising;
        }
    }
    public sealed class AssemblyProbeSeries
    {
        private readonly double[] _times;
        private readonly double?[] _values;
        public AssemblyProbeDefinition Probe { get; }
        public string Unit { get; }
        public IReadOnlyList<double> Times { get; }
        public IReadOnlyList<double?> Values { get; }
        public double AcceptedIntervalMean { get; }
        public double AcceptedIntervalRms { get; }
        public double SampledMinimum { get; }
        public double SampledMaximum { get; }
        public double AcceptedIntervalIntegral { get; }
        internal AssemblyProbeSeries(AssemblyProbeDefinition probe,string unit,IEnumerable<double> times,IEnumerable<double?> values)
        {
            Probe=probe;
            Unit=unit;
            _times=times.ToArray();
            _values=values.ToArray();
            if(_times.Length<2||_times.Length!=_values.Length||_times[0]!=0||_times.Any(t=>!double.IsFinite(t))||_values.Any(v=>v.HasValue&&!double.IsFinite(v.Value))) throw new ArgumentException("Complete finite accepted probe history required.");
            double integral=0,square=0;
            for(int index=1;index<_times.Length;index++)
            {
                double dt=_times[index]-_times[index-1];
                if(dt<=0||!_values[index].HasValue) throw new ArgumentException("Every strictly advancing accepted interval must have this probe receipt.");
                double value=_values[index].Value;
                integral+=dt*value;
                square+=dt*value*value;
            }
            if(!double.IsFinite(integral)||!double.IsFinite(square)) throw new InvalidOperationException("Probe statistics overflowed.");
            AcceptedIntervalIntegral=integral;
            AcceptedIntervalMean=integral/_times.Last();
            AcceptedIntervalRms=Math.Sqrt(square/_times.Last());
            SampledMinimum=_values.Where(v=>v.HasValue).Min(v=>v.Value);
            SampledMaximum=_values.Where(v=>v.HasValue).Max(v=>v.Value);
            Times=Array.AsReadOnly(_times);
            Values=Array.AsReadOnly(_values);
        }
        private int CeilingIndex(double seconds)
        {
            InstrumentedInputs.Range(seconds,0,_times.Last(),"Probe sample time");
            int lo=0,hi=_times.Length-1;
            while(lo<hi)
            {
                int mid=(lo+hi)/2;
                if(_times[mid]<seconds) lo=mid+1; else hi=mid;
            }
            return lo;
        }
        public double? AcceptedIntervalHoldAt(double seconds)
        {
            int index=CeilingIndex(seconds);
            return _values[index];
        }
        public double? LinearRepresentationAt(double seconds)
        {
            int index=CeilingIndex(seconds);
            if(_times[index]==seconds) return _values[index];
            if(index==0||!_values[index-1].HasValue) return null;
            double fraction=(seconds-_times[index-1])/(_times[index]-_times[index-1]);
            return _values[index-1].Value+fraction*(_values[index].Value-_values[index-1].Value);
        }
        public IReadOnlyList<AssemblyRepresentedCrossing> RepresentedCrossings(double level,bool rising)
        {
            InstrumentedInputs.Finite(level,"Explicit probe threshold");
            var crossings=new List<AssemblyRepresentedCrossing>();
            for(int index=1;index<_times.Length;index++)
            {
                if(!_values[index-1].HasValue) continue;
                double a=_values[index-1].Value,b=_values[index].Value;
                bool crossed=rising?a<level&&b>=level:a>level&&b<=level;
                if(!crossed) continue;
                double fraction=(level-a)/(b-a);
                double represented=_times[index-1]+fraction*(_times[index]-_times[index-1]);
                crossings.Add(new AssemblyRepresentedCrossing(_times[index-1],_times[index],represented,rising));
            }
            return crossings.AsReadOnly();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Positive terminal current is INTO the component. Initial unavailable interval current/power is blank, never guessed zero.\n");
            text.AppendLine("time_s,value,unit,has_receipt");
            for(int index=0;index<_times.Length;index++)
                text.AppendLine(N(_times[index])+","+(_values[index].HasValue?N(_values[index].Value):"")+",\""+Unit+"\","+(_values[index].HasValue?"true":"false"));
            return text.ToString();
        }
        public string Describe(double threshold)
        {
            var text=new StringBuilder(Probe.Id+" | "+Probe.Kind+" | "+Unit+"\n");
            text.AppendLine("Accepted endpoint-held interval mean="+N(AcceptedIntervalMean)+"; RMS="+N(AcceptedIntervalRms)+"; integral="+N(AcceptedIntervalIntegral)+" "+Unit+".s");
            text.AppendLine("Sampled extrema: "+N(SampledMinimum)+" .. "+N(SampledMaximum)+" "+Unit);
            text.AppendLine("Interval hold represents accepted endpoint receipts over their preceding BE intervals. Linear interpolation is a separate plot representation, NOT another accepted physical state.");
            foreach(bool rising in new[] {true,false})
                foreach(var crossing in RepresentedCrossings(threshold,rising))
                    text.AppendLine((rising?"Rising":"Falling")+" represented threshold crossing: bracket ["+N(crossing.BracketStart)+", "+N(crossing.BracketEnd)+"] s; linear representation="+N(crossing.LinearRepresentationSeconds)+" s");
            text.AppendLine("These are sample-representation crossing brackets, not continuous-event localization, propagation-delay certification or instrument bandwidth calibration.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
