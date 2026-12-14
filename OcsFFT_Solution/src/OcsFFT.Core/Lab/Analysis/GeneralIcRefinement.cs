using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcDiscretePair
    {
        public double CoarseSeconds { get; }
        public double FineSeconds { get; }
        public string Quantity { get; }
        public double Coarse { get; }
        public double Fine { get; }
        public bool Agrees => Coarse==Fine;
        internal GeneralIcDiscretePair(double coarseSeconds,double fineSeconds,string quantity,double coarse,double fine)
        {
            CoarseSeconds=coarseSeconds;
            FineSeconds=fineSeconds;
            Quantity=quantity;
            Coarse=coarse;
            Fine=fine;
        }
    }
    public sealed class GeneralIcRefinement
    {
        public string Component { get; }
        public GeneralIcHistory Coarse { get; }
        public GeneralIcHistory Fine { get; }
        public IReadOnlyList<DielectricRefinementPair> ContinuousPairs { get; }
        public IReadOnlyList<GeneralIcDiscretePair> DiscretePairs { get; }
        public double TimeTolerance { get; }
        public int MatchedEndpoints { get; }
        public int UnmatchedCoarseEndpoints { get; }
        public double CoarseLargestInterval { get; }
        public double FineLargestInterval { get; }
        public bool ActualMaximumStepReduced => FineLargestInterval<CoarseLargestInterval-TimeTolerance;
        public GeneralIcRefinement(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,string component)
        {
            if(coarse==null||fine==null||!(fine.MaximumStep<coarse.MaximumStep)) throw new ArgumentException("Two already-retained actual trajectories with a smaller second requested step required; this report does not launch a solve.");
            if(PhysicalAssemblyJson.Write(coarse.Document)!=PhysicalAssemblyJson.Write(fine.Document)) throw new ArgumentException("Refinement must retain the exact same complete document, package, model, initialization, source/load topology, evidence and timing; only solver maximum-step override may differ.");
            Coarse=new GeneralIcHistory(coarse,component);
            Fine=new GeneralIcHistory(fine,component);
            double tolerance=Math.Max(1e-15,Math.Max(Coarse.Intervals.Last().End,Fine.Intervals.Last().End)*1e-12);
            if(Math.Abs(Coarse.Intervals.First().Start-Fine.Intervals.First().Start)>tolerance||Math.Abs(Coarse.Intervals.Last().End-Fine.Intervals.Last().End)>tolerance) throw new ArgumentException("Actual represented histories must cover matching start/end boundaries before cumulative work is compared.");
            var continuous=new List<DielectricRefinementPair>();
            var discrete=new List<GeneralIcDiscretePair>();
            int cursor=0,matched=0;
            foreach(var c in Coarse.Intervals)
            {
                while(cursor<Fine.Intervals.Count-1&&Fine.Intervals[cursor].End<c.End-tolerance) cursor++;
                var f=Fine.Intervals[cursor];
                if(Math.Abs(c.End-f.End)>tolerance) continue;
                matched++;
                void C(string quantity,string unit,double cv,double fv,double floor) => continuous.Add(new DielectricRefinementPair(c.End,f.End,quantity,unit,cv,fv,floor));
                void D(string quantity,double cv,double fv) => discrete.Add(new GeneralIcDiscretePair(c.End,f.End,quantity,cv,fv));
                C("junction","K",c.Kelvin,f.Kelvin,1e-7);
                C("actual-supply","V",c.Supply,f.Supply,1e-8);
                foreach(var pin in c.PinVoltages)
                {
                    C("actual-pin-voltage."+pin.Key,"V",pin.Value,f.PinVoltages[pin.Key],1e-8);
                    C("actual-pin-current."+pin.Key,"A",c.ActualPinCurrents[pin.Key],f.ActualPinCurrents[pin.Key],1e-12);
                }
                D("interval-driven-word",c.DrivenWord,f.DrivenWord);
                D("next-driven-word",c.CommittedWord,f.CommittedWord);
                D("next-shift-word",c.CommittedShift,f.CommittedShift);
                D("next-storage-latch-word",c.CommittedLatch,f.CommittedLatch);
                D("interval-enabled",c.IntervalEnabled?1:0,f.IntervalEnabled?1:0);
                D("next-pending",c.CommittedPending?1:0,f.CommittedPending?1:0);
                D("actual-gray-input-count",c.GrayInputs,f.GrayInputs);
                if(c.CommittedDue.HasValue&&f.CommittedDue.HasValue) C("next-pending-due","s",c.CommittedDue.Value,f.CommittedDue.Value,tolerance);
            }
            if(matched<2) throw new ArgumentException("At least two shared actual accepted endpoints required; no interpolated digital agreement is fabricated.");
            Component=component;
            ContinuousPairs=continuous.AsReadOnly();
            DiscretePairs=discrete.AsReadOnly();
            TimeTolerance=tolerance;
            MatchedEndpoints=matched;
            UnmatchedCoarseEndpoints=Coarse.Intervals.Count-matched;
            CoarseLargestInterval=Coarse.Intervals.Max(p=>p.Step);
            FineLargestInterval=Fine.Intervals.Max(p=>p.Step);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual same-document finite-pin IC refinement / "+Component+"\n");
            text.AppendLine("Actual largest coarse/fine interval = "+N(CoarseLargestInterval)+" / "+N(FineLargestInterval)+" s; actual interval maximum reduced = "+ActualMaximumStepReduced);
            text.AppendLine("A smaller requested parent step can leave actual intervals unchanged under an existing IC maximumStep cap or scheduled event grid; that pair is not additional time-resolution evidence.");
            text.AppendLine("Shared actual endpoint pairs = "+MatchedEndpoints+"; unmatched coarse endpoints = "+UnmatchedCoarseEndpoints+"; matching tolerance = "+N(TimeTolerance)+" s");
            foreach(var group in ContinuousPairs.GroupBy(p=>p.Quantity,StringComparer.Ordinal))
            {
                var worst=group.OrderByDescending(p=>p.ScaledDisagreement).First();
                text.AppendLine(group.Key+" ["+worst.Unit+"]: largest scaled disagreement = "+N(worst.ScaledDisagreement)+"; signed fine-minus-coarse = "+N(worst.Difference)+" at "+N(worst.CoarseSeconds)+" s; explicit normalization floor = "+N(worst.NormalizationFloor));
            }
            foreach(var group in DiscretePairs.GroupBy(p=>p.Quantity,StringComparer.Ordinal))
            {
                var first=group.FirstOrDefault(p=>!p.Agrees);
                text.AppendLine(group.Key+": exact word/state disagreement count = "+group.Count(p=>!p.Agrees)+" / "+group.Count());
                if(first!=null) text.AppendLine("  first mismatch at coarse/fine endpoint "+N(first.CoarseSeconds)+" / "+N(first.FineSeconds)+" s; values "+N(first.Coarse)+" / "+N(first.Fine));
            }
            void Work(string key,double c,double f) => text.AppendLine(key+": coarse / fine / signed difference = "+N(c)+" / "+N(f)+" / "+N(f-c)+" J");
            Work("Actual terminal work",Coarse.TerminalWork,Fine.TerminalWork);
            Work("Pin capacitor increment",Coarse.CapacitorIncrement,Fine.CapacitorIncrement);
            Work("Thermal increment",Coarse.ThermalIncrement,Fine.ThermalIncrement);
            Work("Signed ambient export",Coarse.AmbientWork,Fine.AmbientWork);
            Work("Pin-capacitor method defect",Coarse.MethodDefect,Fine.MethodDefect);
            Work("Combined closure",Coarse.CombinedClosure,Fine.CombinedClosure);
            text.AppendLine("Shared endpoints only; no interpolated digital word, arbitrary tolerance-pass percentage, convergence order or manufacturer truth. Digital/sample decisions can shift with resolution, especially near comparator/timer crossings. Exact word equality does not establish correct hidden-event timing or continuous-time metastability behavior.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,kind,quantity,unit,coarse_seconds,fine_seconds,coarse,fine,signed_difference,normalization_floor,scaled_disagreement,exact_discrete_agreement\n");
            foreach(var p in ContinuousPairs) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),"continuous",p.Quantity,p.Unit,N(p.CoarseSeconds),N(p.FineSeconds),N(p.Coarse),N(p.Fine),N(p.Difference),N(p.NormalizationFloor),N(p.ScaledDisagreement),""}));
            foreach(var p in DiscretePairs) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),"discrete",p.Quantity,"integer",N(p.CoarseSeconds),N(p.FineSeconds),N(p.Coarse),N(p.Fine),N(p.Fine-p.Coarse),"","",p.Agrees?"true":"false"}));
            return text.ToString();
        }
    }
}
