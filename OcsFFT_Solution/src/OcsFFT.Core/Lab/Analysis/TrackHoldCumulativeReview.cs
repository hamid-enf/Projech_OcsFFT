using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldCumulativeRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double TerminalWork { get; }
        public double FieldIncrement { get; }
        public double Defect { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double HeatWork { get; }
        public double InternalResidualWork { get; }
        public double CombinedClosure => TerminalWork-FieldIncrement-Defect-ThermalIncrement-AmbientWork;
        internal TrackHoldCumulativeRow(int endpoint,double seconds,double terminal,double field,double defect,double thermal,double ambient,double heat,double gateResidual)
        {
            Endpoint=endpoint;
            Seconds=seconds;
            TerminalWork=terminal;
            FieldIncrement=field;
            Defect=defect;
            ThermalIncrement=thermal;
            AmbientWork=ambient;
            HeatWork=heat;
            InternalResidualWork=gateResidual;
        }
    }
    public sealed class TrackHoldCumulativeReview
    {
        public IReadOnlyList<TrackHoldCumulativeRow> Rows { get; }
        public double MaximumAbsoluteClosure => Rows.Max(p=>Math.Abs(p.CombinedClosure));
        public double WorstClosureSeconds => Rows.OrderByDescending(p=>Math.Abs(p.CombinedClosure)).First().Seconds;
        public TrackHoldCumulativeReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty cumulative track/hold window required.");
            var rows=new List<TrackHoldCumulativeRow>();
            double terminal=0,field=0,defect=0,thermal=0,ambient=0,heat=0,gate=0;
            rows.Add(new TrackHoldCumulativeRow(first,run.Samples[first].Seconds,0,0,0,0,0,0,0));
            for(int endpoint=first+1;endpoint<=end;endpoint++)
            {
                var interval=new TrackHoldInterval(run,component,endpoint);
                var p=interval.Reconstructed;
                terminal+=interval.TerminalWork;
                field+=p.FieldIncrement;
                defect+=p.FieldDefect;
                thermal+=p.ThermalIncrement;
                ambient+=p.AmbientWork;
                heat+=interval.Step*p.Heat;
                gate+=p.ResidualWork;
                rows.Add(new TrackHoldCumulativeRow(endpoint,interval.End,terminal,field,defect,thermal,ambient,heat,gate));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual running track/hold energy inventory from explicit window origin\n");
            text.AppendLine("Maximum absolute accumulated combined closure "+N(MaximumAbsoluteClosure)+" J at "+N(WorstClosureSeconds)+" s");
            foreach(var p in Rows.Where((p,index)=>index==0||index==Rows.Count-1||Math.Abs(p.CombinedClosure)==MaximumAbsoluteClosure)) text.AppendLine("#"+p.Endpoint+" at "+N(p.Seconds)+" s | terminal "+N(p.TerminalWork)+" J | field/BE "+N(p.FieldIncrement)+" / "+N(p.Defect)+" J | sensible/ambient "+N(p.ThermalIncrement)+" / "+N(p.AmbientWork)+" J | gate plus dielectric residual work "+N(p.InternalResidualWork)+" J | combined "+N(p.CombinedClosure)+" J");
            text.AppendLine("Every running sum starts at zero at the explicit retained origin; that row has no current receipt. Stored initialization is accounted through subsequent increments, never booked as delivered source energy. Signed cumulative work can decrease when sources absorb. Near-zero final closure can hide larger intermediate errors, so the maximum absolute running residual is reported separately. Gate residual work is disclosed but is not reassigned to die heat or hidden source power. Shared evaluator reconstruction remains a consistency check, not independent constitutive validation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,terminal_J,field_increment_J,BE_defect_J,thermal_increment_J,ambient_export_J,physical_heat_J,internal_residual_work_J,combined_closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),N(p.TerminalWork),N(p.FieldIncrement),N(p.Defect),N(p.ThermalIncrement),N(p.AmbientWork),N(p.HeatWork),N(p.InternalResidualWork),N(p.CombinedClosure)));
            return text.ToString();
        }
    }
}
