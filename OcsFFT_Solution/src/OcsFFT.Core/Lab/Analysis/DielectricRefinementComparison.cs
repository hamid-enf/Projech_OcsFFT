using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricRefinementPair
    {
        public double CoarseSeconds { get; }
        public double FineSeconds { get; }
        public string Quantity { get; }
        public string Unit { get; }
        public double Coarse { get; }
        public double Fine { get; }
        public double Difference => Fine-Coarse;
        public double NormalizationFloor { get; }
        public double ScaledDisagreement => Math.Abs(Difference)/Math.Max(NormalizationFloor,Math.Max(Math.Abs(Coarse),Math.Abs(Fine)));
        internal DielectricRefinementPair(double coarseSeconds,double fineSeconds,string quantity,string unit,double coarse,double fine,double floor)
        {
            if(new[] {coarseSeconds,fineSeconds,coarse,fine,floor}.Any(v=>!double.IsFinite(v))||floor<=0) throw new ArgumentException("Finite dimensioned actual dielectric refinement pair required.");
            CoarseSeconds=coarseSeconds;
            FineSeconds=fineSeconds;
            Quantity=quantity;
            Unit=unit;
            Coarse=coarse;
            Fine=fine;
            NormalizationFloor=floor;
        }
    }
    public sealed class DielectricRefinementComparison
    {
        public string Component { get; }
        public string Path { get; }
        public double CoarseMaximumStep { get; }
        public double FineMaximumStep { get; }
        public int CoarseEndpointCount { get; }
        public double TimeMatchingTolerance { get; }
        public int MatchedActualEndpoints { get; }
        public int UnmatchedCoarseEndpoints => CoarseEndpointCount-MatchedActualEndpoints;
        public IReadOnlyList<DielectricRefinementPair> Pairs { get; }
        public DielectricHistory CoarseHistory { get; }
        public DielectricHistory FineHistory { get; }
        public bool BothRunsComplete { get; }
        public DielectricRefinementComparison(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,string component,string path)
        {
            if(coarse==null||fine==null||coarse.Samples.Count<2||fine.Samples.Count<2) throw new ArgumentException("Two actual accepted trajectories required; this comparison never launches a solve.");
            if(!(fine.MaximumStep<coarse.MaximumStep)) throw new ArgumentException("The second retained run must use a strictly smaller positive actual maximum step.");
            if(PhysicalAssemblyJson.Write(coarse.Document)!=PhysicalAssemblyJson.Write(fine.Document)) throw new ArgumentException("Refinement must retain exactly the same complete document, topology, independent electrical/thermal/geometry evidence, sources and initial states. Only the run's maximum-step override may differ.");
            double tolerance=Math.Max(1e-15,1e-12*Math.Max(Math.Abs(coarse.Samples.Last().Seconds),Math.Abs(fine.Samples.Last().Seconds)));
            if(Math.Abs(coarse.Samples[0].Seconds-fine.Samples[0].Seconds)>tolerance||Math.Abs(coarse.Samples.Last().Seconds-fine.Samples.Last().Seconds)>tolerance)
                throw new ArgumentException("Both actual represented trajectories must cover the same finite start/end before cumulative work can be compared.");
            TimeMatchingTolerance=tolerance;
            CoarseHistory=new DielectricHistory(coarse,component,path);
            FineHistory=new DielectricHistory(fine,component,path);
            var pairs=new List<DielectricRefinementPair>();
            int cursor=0,matched=0;
            foreach(var c in CoarseHistory.Points)
            {
                while(cursor<FineHistory.Points.Count-1&&FineHistory.Points[cursor].Seconds<c.Seconds-tolerance) cursor++;
                var f=FineHistory.Points[cursor];
                if(Math.Abs(f.Seconds-c.Seconds)>tolerance) continue;
                matched++;
                void Add(string key,string unit,double coarseValue,double fineValue,double floor)
                    => pairs.Add(new DielectricRefinementPair(c.Seconds,f.Seconds,key,unit,coarseValue,fineValue,floor));
                Add("terminal-voltage","V",c.Volts,f.Volts,1e-9);
                Add("independent-polarization","V",c.Polarization,f.Polarization,1e-9);
                Add("dielectric-temperature","K",c.Temperature,f.Temperature,1e-7);
                Add("fast-terminal-charge","C",c.FastCharge,f.FastCharge,1e-18);
                Add("polarization-charge","C",c.PolarizationCharge,f.PolarizationCharge,1e-18);
                Add("stored-field-energy","J",c.StoredFieldEnergy,f.StoredFieldEnergy,1e-18);
                if(c.Interval!=null&&f.Interval!=null)
                {
                    Add("accepted-total-added-current","A",c.Interval.TotalAmps,f.Interval.TotalAmps,1e-12);
                    Add("accepted-relaxation-current","A",c.Interval.RelaxationAmps,f.Interval.RelaxationAmps,1e-12);
                }
            }
            if(matched<2) throw new ArgumentException("Fewer than two shared actual accepted endpoints; no interpolated refinement success is invented.");
            Component=component;
            Path=path;
            CoarseMaximumStep=coarse.MaximumStep;
            FineMaximumStep=fine.MaximumStep;
            CoarseEndpointCount=CoarseHistory.Points.Count;
            MatchedActualEndpoints=matched;
            Pairs=pairs.AsReadOnly();
            BothRunsComplete=coarse.IsComplete&&fine.IsComplete;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained dielectric step-refinement comparison / "+Component+" / "+Path+"\n");
            text.AppendLine("No solve is started by this analysis. Both runs complete = "+BothRunsComplete);
            text.AppendLine("Retained same document; actual maximum step "+N(CoarseMaximumStep)+" → "+N(FineMaximumStep)+" s");
            text.AppendLine("Actual endpoint time-matching tolerance = "+N(TimeMatchingTolerance)+" s");
            text.AppendLine("Shared actual accepted endpoints = "+MatchedActualEndpoints+" / "+CoarseEndpointCount+" coarse endpoints; unmatched = "+UnmatchedCoarseEndpoints);
            foreach(var group in Pairs.GroupBy(p=>p.Quantity,StringComparer.Ordinal))
            {
                var worst=group.OrderByDescending(p=>p.ScaledDisagreement).First();
                text.AppendLine(group.Key+" ["+worst.Unit+"]: largest represented scaled disagreement "+N(worst.ScaledDisagreement)+" at coarse/fine t = "+N(worst.CoarseSeconds)+" / "+N(worst.FineSeconds)+" s");
                text.AppendLine("  actual coarse/fine = "+N(worst.Coarse)+" / "+N(worst.Fine)+"; signed difference = "+N(worst.Difference)+"; normalization floor = "+N(worst.NormalizationFloor)+" "+worst.Unit);
            }
            void Work(string label,double a,double b) => text.AppendLine(label+": coarse / fine / signed difference = "+N(a)+" / "+N(b)+" / "+N(b-a)+" J");
            Work("Terminal work",CoarseHistory.TerminalWork,FineHistory.TerminalWork);
            Work("Field storage increment",CoarseHistory.FieldIncrement,FineHistory.FieldIncrement);
            Work("Method defect",CoarseHistory.MethodDefect,FineHistory.MethodDefect);
            Work("Thermal storage increment",CoarseHistory.ThermalIncrement,FineHistory.ThermalIncrement);
            Work("Signed ambient export",CoarseHistory.AmbientWork,FineHistory.AmbientWork);
            Work("Combined accounting closure",CoarseHistory.CombinedClosure,FineHistory.CombinedClosure);
            text.AppendLine("Paired values use actual accepted endpoints only within explicit finite time-comparison tolerance; no waveform interpolation, Richardson order, hardware truth or missing-event crossing is inferred. End-interval displacement currents depend on each run's own prior endpoint and therefore are represented discretization comparisons, not identical-duration current averages.");
            text.AppendLine("Scaled disagreement uses max(|coarse|, |fine|, stated dimensional floor), with no invented pass/fail percentage. Numerical self-consistency is not manufacturer qualification, nonlinear global convergence proof, complete family acceptance or a physical measurement.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,path,quantity,unit,coarse_time_s,fine_time_s,coarse,fine,signed_difference,normalization_floor,scaled_disagreement\n");
            foreach(var p in Pairs)
                text.AppendLine(string.Join(",",new[] {Q(Component),Q(Path),Q(p.Quantity),Q(p.Unit),N(p.CoarseSeconds),N(p.FineSeconds),N(p.Coarse),N(p.Fine),N(p.Difference),N(p.NormalizationFloor),N(p.ScaledDisagreement)}));
            return text.ToString();
        }
    }
}
