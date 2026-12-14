using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationDomainWitness
    {
        public string Component { get; }
        public string Quantity { get; }
        public string Unit { get; }
        public double Seconds { get; }
        public double Actual { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double LowerMargin => Actual-Minimum;
        public double UpperMargin => Maximum-Actual;
        public double NearestMargin => Math.Min(LowerMargin,UpperMargin);
        public double ComparisonTolerance { get; }
        public bool Outside => NearestMargin< -ComparisonTolerance;
        public bool OnBoundary => Math.Abs(NearestMargin)<=ComparisonTolerance;
        public InstrumentationDomainWitness(string component,string quantity,string unit,double seconds,double actual,double minimum,double maximum,double tolerance)
        {
            if(new[] {seconds,actual,minimum,maximum,tolerance}.Any(v=>!double.IsFinite(v))||minimum>maximum||tolerance<0) throw new ArgumentException("Finite ordered actual instrumentation support witness required.");
            Component=component;
            Quantity=quantity;
            Unit=unit;
            Seconds=seconds;
            Actual=actual;
            Minimum=minimum;
            Maximum=maximum;
            ComparisonTolerance=tolerance;
        }
    }
    public sealed class InstrumentationSupportSummary
    {
        public string Component { get; }
        public string Quantity { get; }
        public string Unit { get; }
        public int AcceptedEndpoints { get; }
        public int OutsideEndpoints { get; }
        public int BoundaryEndpoints { get; }
        public InstrumentationDomainWitness Tightest { get; }
        internal InstrumentationSupportSummary(IEnumerable<InstrumentationDomainWitness> source)
        {
            var rows=source.ToArray();
            if(rows.Length==0) throw new ArgumentException("Actual accepted witnesses required, never empty success.");
            Component=rows[0].Component;
            Quantity=rows[0].Quantity;
            Unit=rows[0].Unit;
            if(rows.Any(r=>r.Component!=Component||r.Quantity!=Quantity||r.Unit!=Unit)) throw new ArgumentException("A support summary cannot mix quantities or components.");
            AcceptedEndpoints=rows.Length;
            OutsideEndpoints=rows.Count(r=>r.Outside);
            BoundaryEndpoints=rows.Count(r=>r.OnBoundary);
            Tightest=rows.OrderBy(r=>r.NearestMargin).ThenBy(r=>r.Seconds).First();
        }
    }
    public sealed class InstrumentationSupportAudit
    {
        public IReadOnlyList<InstrumentationDomainWitness> Witnesses { get; }
        public IReadOnlyList<InstrumentationSupportSummary> Summaries { get; }
        public int OutsideCount { get; }
        public bool CompleteRun { get; }
        public double RepresentedEndSeconds { get; }
        public InstrumentationSupportAudit(PhysicalAssemblyRun run,string componentId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted instrumentation trajectory required for represented support evidence.");
            var part=run.Document.Components.Single(c=>c.Id==componentId);
            var model=part.Analog?.Instrumentation??throw new ArgumentException("Independent actual three-stage instrumentation model required.");
            var witnesses=new List<InstrumentationDomainWitness>();
            foreach(var sample in run.Samples.Skip(1))
            {
                if(!sample.HasIntervalReceipt) throw new ArgumentException("Every inspected endpoint must have accepted interval evidence.");
                double Pin(string pin) => sample.NodeVolts[part.Node(pin)];
                double positive=Pin("V+"),negative=Pin("V-"),span=positive-negative;
                void Add(string quantity,string unit,double actual,double minimum,double maximum)
                {
                    double floor=unit=="A"?1e-12:1e-9;
                    double tolerance=floor+1e-12*Math.Max(Math.Abs(actual),Math.Max(Math.Abs(minimum),Math.Abs(maximum)));
                    witnesses.Add(new InstrumentationDomainWitness(componentId,quantity,unit,sample.Seconds,actual,minimum,maximum,tolerance));
                }
                Add("supply-span","V",span,model.Value("minimumSupply"),model.Value("maximumSupply"));
                foreach(string pin in new[] {"IN+","IN-","RG1","RG2"})
                    Add(pin+"-headroom","V",Pin(pin),negative+model.Value("inputHeadroom"),positive-model.Value("inputHeadroom"));
                Add("input-differential","V",Pin("IN+")-Pin("IN-"),-model.Value("maximumDifferential"),model.Value("maximumDifferential"));
                Add("actual-REF","V",Pin("REF"),negative,positive);
                Add("actual-OUT","V",Pin("OUT"),negative,positive);
                foreach(string key in new[] {ThreeStageInstrumentationModel.PlusOutput,ThreeStageInstrumentationModel.MinusOutput})
                    Add(key,"V",sample.State(run.Layout,part,key),0,span);
                foreach(string key in new[] {ThreeStageInstrumentationModel.PlusCommand,ThreeStageInstrumentationModel.MinusCommand,ThreeStageInstrumentationModel.OutputCommand})
                    Add(key,"V",sample.State(run.Layout,part,key),model.Value("outputHeadroom"),span-model.Value("outputHeadroom"));
                void Current(string stage,bool front)
                {
                    string key=part.Id+"."+stage+".delivered";
                    if(!sample.Observations.TryGetValue(key,out var value)||value.Unit!="A") throw new ArgumentException("Missing actual accepted stage current evidence.");
                    double limit=model.Value(front?"frontCurrentLimit":"outputCurrentLimit");
                    Add(stage+"-delivered","A",value.Value,-limit,limit);
                }
                Current("front-plus",true);
                Current("front-minus",true);
                Current("difference",false);
            }
            Witnesses=witnesses.AsReadOnly();
            Summaries=Array.AsReadOnly(witnesses.GroupBy(w=>w.Quantity,StringComparer.Ordinal).Select(g=>new InstrumentationSupportSummary(g)).ToArray());
            OutsideCount=witnesses.Count(w=>w.Outside);
            CompleteRun=run.IsComplete;
            RepresentedEndSeconds=run.Samples.Last().Seconds;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G10",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Represented actual instrumentation support audit\n");
            text.AppendLine("Complete run = "+CompleteRun+"; last represented endpoint = "+N(RepresentedEndSeconds)+" s; dimensional witnesses outside comparison tolerance = "+OutsideCount);
            foreach(var row in Summaries)
            {
                var w=row.Tightest;
                text.AppendLine(row.Quantity+" ["+row.Unit+"]: "+row.AcceptedEndpoints+" accepted endpoints; outside = "+row.OutsideEndpoints+"; boundary = "+row.BoundaryEndpoints);
                text.AppendLine("  tightest at "+N(w.Seconds)+" s: actual = "+N(w.Actual)+"; supported ["+N(w.Minimum)+", "+N(w.Maximum)+"]; nearest margin = "+N(w.NearestMargin)+"; comparison tolerance = "+N(w.ComparisonTolerance));
            }
            text.AppendLine("These are endpoint witnesses against the explicitly retained educational model contract, not manufacturer absolute maxima, safe-operating-area approval, a proof about unrepresented time, calibrated CMRR or measured transient fidelity. The command-source domain explicitly refuses unsupported rail-collapse recovery.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,quantity,unit,accepted_seconds,actual,supported_minimum,supported_maximum,lower_margin,upper_margin,nearest_margin,comparison_tolerance,outside,boundary\n");
            foreach(var w in Witnesses)
            {
                var fields=new List<string> {InstrumentationComplexSystem.Quote(w.Component),InstrumentationComplexSystem.Quote(w.Quantity),InstrumentationComplexSystem.Quote(w.Unit)};
                fields.AddRange(new[] {w.Seconds,w.Actual,w.Minimum,w.Maximum,w.LowerMargin,w.UpperMargin,w.NearestMargin,w.ComparisonTolerance}.Select(InstrumentationComplexSystem.Number));
                fields.Add(w.Outside?"true":"false");
                fields.Add(w.OnBoundary?"true":"false");
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
