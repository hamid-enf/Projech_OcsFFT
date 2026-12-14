using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayContactRefinement
    {
        public string Component { get; }
        public RelayContactHistory Coarse { get; }
        public RelayContactHistory Fine { get; }
        public IReadOnlyList<DielectricRefinementPair> Pairs { get; }
        public double TimeMatchingTolerance { get; }
        public int MatchedEndpoints { get; }
        public int UnmatchedCoarseEndpoints { get; }
        public double CoarseActualMaximumStep { get; }
        public double FineActualMaximumStep { get; }
        public bool ActualMaximumStepReduced => FineActualMaximumStep<CoarseActualMaximumStep-TimeMatchingTolerance;
        public RelayContactRefinement(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,string component)
        {
            if(coarse==null||fine==null||!(fine.MaximumStep<coarse.MaximumStep)) throw new ArgumentException("Two actual retained runs with a smaller second requested maximum step required; this report never launches a solve.");
            if(PhysicalAssemblyJson.Write(coarse.Document)!=PhysicalAssemblyJson.Write(fine.Document)) throw new ArgumentException("Relay refinement must retain the exact complete document, evidence, geometry, source/load network, timing and initial states; only the solve-step override may differ.");
            Coarse=new RelayContactHistory(coarse,component);
            Fine=new RelayContactHistory(fine,component);
            double tolerance=Math.Max(1e-15,Math.Max(Coarse.Intervals.Last().End,Fine.Intervals.Last().End)*1e-12);
            if(Math.Abs(Coarse.Intervals.Last().End-Fine.Intervals.Last().End)>tolerance||Math.Abs(Coarse.Intervals.First().Start-Fine.Intervals.First().Start)>tolerance) throw new ArgumentException("Actual represented histories must cover identical finite endpoints before cumulative work is compared.");
            var pairs=new List<DielectricRefinementPair>();
            int cursor=0,matched=0;
            foreach(var c in Coarse.Intervals)
            {
                while(cursor<Fine.Intervals.Count-1&&Fine.Intervals[cursor].End<c.End-tolerance) cursor++;
                var f=Fine.Intervals[cursor];
                if(Math.Abs(f.End-c.End)>tolerance) continue;
                matched++;
                void Add(string quantity,string unit,double cv,double fv,double floor) => pairs.Add(new DielectricRefinementPair(c.End,f.End,quantity,unit,cv,fv,floor));
                Add("armature-position","m",c.Position,f.Position,1e-12);
                Add("BE-displacement-rate","m/s",c.IntervalVelocity,f.IntervalVelocity,1e-9);
                Add("coil-linkage","V.s",c.Linkage,f.Linkage,1e-12);
                Add("coil-frame-temperature","K",c.CoilKelvin,f.CoilKelvin,1e-7);
                Add("NO-temperature","K",c.NoKelvin,f.NoKelvin,1e-7);
                Add("NC-temperature","K",c.NcKelvin,f.NcKelvin,1e-7);
                Add("NO-normal-force","N",c.No.NormalForce,f.No.NormalForce,1e-12);
                Add("NC-normal-force","N",c.Nc.NormalForce,f.Nc.NormalForce,1e-12);
                Add("NO-pressure-conductance","S",c.No.Conductance,f.No.Conductance,1e-12);
                Add("NC-pressure-conductance","S",c.Nc.Conductance,f.Nc.Conductance,1e-12);
                Add("coil-current","A",c.CoilAmps,f.CoilAmps,1e-12);
                Add("NO-current","A",c.NoAmps,f.NoAmps,1e-12);
                Add("NC-current","A",c.NcAmps,f.NcAmps,1e-12);
            }
            if(matched<2) throw new ArgumentException("Insufficient shared actual accepted relay endpoints; no interpolated agreement is invented.");
            Component=component;
            TimeMatchingTolerance=tolerance;
            MatchedEndpoints=matched;
            UnmatchedCoarseEndpoints=Coarse.Intervals.Count-matched;
            Pairs=pairs.AsReadOnly();
            CoarseActualMaximumStep=Coarse.Intervals.Max(p=>p.Seconds);
            FineActualMaximumStep=Fine.Intervals.Max(p=>p.Seconds);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual same-document compliant relay refinement / "+Component+"\n");
            text.AppendLine("Actual largest coarse/fine interval = "+N(CoarseActualMaximumStep)+" / "+N(FineActualMaximumStep)+" s; actual maximum reduced = "+ActualMaximumStepReduced);
            text.AppendLine("A smaller requested parent step can leave actual intervals unchanged under this model's own maximumStep cap or event edges. Such a pair is NOT evidence of additional time resolution.");
            text.AppendLine("Shared actual accepted interval endpoints = "+MatchedEndpoints+"; unmatched coarse endpoints = "+UnmatchedCoarseEndpoints+"; time tolerance = "+N(TimeMatchingTolerance)+" s");
            foreach(var group in Pairs.GroupBy(p=>p.Quantity,StringComparer.Ordinal))
            {
                var worst=group.OrderByDescending(p=>p.ScaledDisagreement).First();
                text.AppendLine(group.Key+" ["+worst.Unit+"]: maximum scaled disagreement = "+N(worst.ScaledDisagreement)+" at "+N(worst.CoarseSeconds)+" s; signed fine-minus-coarse = "+N(worst.Difference)+"; normalization floor = "+N(worst.NormalizationFloor));
            }
            void Work(string key,double c,double f) => text.AppendLine(key+": coarse / fine / signed difference = "+N(c)+" / "+N(f)+" / "+N(f-c)+" J");
            Work("Core terminal work",Coarse.CoreWork,Fine.CoreWork);
            Work("Thermal storage increment",Coarse.ThermalIncrement,Fine.ThermalIncrement);
            Work("Physical hard-stop heat",Coarse.PhysicalHardStopHeat,Fine.PhysicalHardStopHeat);
            Work("Physical damping heat",Coarse.PhysicalDampingHeat,Fine.PhysicalDampingHeat);
            Work("Numerical method defect",Coarse.MethodDefect,Fine.MethodDefect);
            Work("Core combined closure",Coarse.Closure,Fine.Closure);
            text.AppendLine("Shared endpoint values only; no hidden contact-event localization, interpolated velocity, extrapolated error order, pass percentage or hardware truth. BE displacement rates describe each run's own interval; impact-adjacent rates are not identical-duration physical averages. Different represented pressure transitions must be reviewed separately.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,quantity,unit,coarse_endpoint_s,fine_endpoint_s,coarse,fine,signed_difference,normalization_floor,scaled_disagreement\n");
            foreach(var p in Pairs)
                text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),p.Quantity,p.Unit,N(p.CoarseSeconds),N(p.FineSeconds),N(p.Coarse),N(p.Fine),N(p.Difference),N(p.NormalizationFloor),N(p.ScaledDisagreement)}));
            return text.ToString();
        }
    }
}
