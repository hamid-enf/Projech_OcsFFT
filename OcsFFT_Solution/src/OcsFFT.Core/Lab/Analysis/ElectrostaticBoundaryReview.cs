using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticBoundaryRow
    {
        public double Start { get; }
        public double End { get; }
        public double ForceAtStart { get; }
        public double ForceAtMidpoint { get; }
        public double ForceAtEnd { get; }
        public double AmbientAtStart { get; }
        public double AmbientAtMidpoint { get; }
        public double AmbientAtEnd { get; }
        public double LoadWork { get; }
        public double AmbientWork { get; }
        public double ExternalDamping { get; }
        public bool ForceEdge { get; }
        public bool AmbientEdge { get; }
        internal ElectrostaticBoundaryRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var p=new ElectrostaticInterval(run,component,endpoint);
            Start=p.Start;
            End=p.End;
            double midpoint=(Start+End)*.5;
            ForceAtStart=part.Drive.At(Start);
            ForceAtMidpoint=part.Drive.At(midpoint);
            ForceAtEnd=part.Drive.At(End);
            AmbientAtStart=part.Environment.At(Start);
            AmbientAtMidpoint=part.Environment.At(midpoint);
            AmbientAtEnd=part.Environment.At(End);
            ForceEdge=ForceAtStart!=ForceAtMidpoint||ForceAtMidpoint!=ForceAtEnd;
            AmbientEdge=AmbientAtStart!=AmbientAtMidpoint||AmbientAtMidpoint!=AmbientAtEnd;
            LoadWork=p.Reconstructed.LoadWork;
            AmbientWork=p.Reconstructed.AmbientWork;
            ExternalDamping=p.Reconstructed.DampingExport;
        }
    }
    public sealed class ElectrostaticBoundaryReview
    {
        public IReadOnlyList<ElectrostaticBoundaryRow> Rows { get; }
        public double MechanicalDelivery => -Rows.Where(p=>p.LoadWork<0).Sum(p=>p.LoadWork);
        public double MechanicalAbsorption => Rows.Where(p=>p.LoadWork>0).Sum(p=>p.LoadWork);
        public double ChamberDelivery => -Rows.Where(p=>p.AmbientWork<0).Sum(p=>p.AmbientWork);
        public double ChamberAbsorption => Rows.Where(p=>p.AmbientWork>0).Sum(p=>p.AmbientWork);
        public ElectrostaticBoundaryReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained noninitial electrostatic boundary receipts required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrostaticBoundaryRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual signed prescribed-force / chamber boundary inventory\n");
            text.AppendLine("Prescribed mechanical delivery / absorption "+N(MechanicalDelivery)+" / "+N(MechanicalAbsorption)+" J; external-damping absorption "+N(Rows.Sum(p=>p.ExternalDamping))+" J");
            text.AppendLine("Chamber delivery / absorption "+N(ChamberDelivery)+" / "+N(ChamberAbsorption)+" J");
            text.AppendLine("Intervals with different start/mid/end force / ambient values "+Rows.Count(p=>p.ForceEdge)+" / "+Rows.Count(p=>p.AmbientEdge));
            text.AppendLine("The force boundary is prescribed in newtons through the component Drive program; it is not a hidden electrical EMF. Positive force opposes positive velocity; work sign follows actual endpoint velocity. Thermal chamber is prescribed in Kelvin and sampled at midpoint. Separate gross supply and absorption are retained before cancellation. Different start/mid/end values can mark an aligned endpoint edge or a ramp, not necessarily a straddled discontinuity. Clock review separately inspects edge alignment. No boundary source capacity, controller dynamics, mechanical back reaction on the force generator, chamber inventory or acoustic field is invented.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,force_start_N,force_mid_N,force_end_N,ambient_start_K,ambient_mid_K,ambient_end_K,signed_load_export_J,signed_chamber_export_J,external_damping_export_J,force_changes,ambient_changes\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.ForceAtStart),N(p.ForceAtMidpoint),N(p.ForceAtEnd),N(p.AmbientAtStart),N(p.AmbientAtMidpoint),N(p.AmbientAtEnd),N(p.LoadWork),N(p.AmbientWork),N(p.ExternalDamping),p.ForceEdge,p.AmbientEdge));
            return text.ToString();
        }
    }
}
