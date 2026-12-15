using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticMechanicalRow
    {
        public double Seconds { get; }
        public double ElectricWork { get; }
        public double GeometricForceWork { get; }
        public double KinematicCouplingDifference => GeometricForceWork-ElectricWork;
        public double SpringWork { get; }
        public double SpringIncrement { get; }
        public double KineticIncrement { get; }
        public double KineticDefect { get; }
        public double SpringDefect { get; }
        public double InternalDamping { get; }
        public double ExternalDamping { get; }
        public double LoadWork { get; }
        public double ResidualWork { get; }
        public double Closure => ElectricWork-KineticIncrement-KineticDefect-SpringWork-InternalDamping-ExternalDamping-LoadWork;
        public double SpringClosure => SpringWork-SpringIncrement-SpringDefect;
        internal ElectrostaticMechanicalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Actual reciprocal mechanical coordinate required.");
            var p=new ElectrostaticInterval(run,component,endpoint).Reconstructed;
            double oldX=run.Samples[endpoint-1].State(run.Layout,part,ElectrostaticModel.Position);
            Seconds=run.Samples[endpoint].Seconds;
            ElectricWork=p.Step*m.Force(p.Volts,p.Position)*p.Velocity;
            GeometricForceWork=p.ElectricForce*(p.Position-oldX);
            SpringWork=p.Step*m.SpringForce(p.Position)*p.Velocity;
            SpringIncrement=p.PotentialIncrement;
            KineticIncrement=p.KineticIncrement;
            KineticDefect=p.KineticDefect;
            SpringDefect=m.SpringForce(p.Position)*(p.Position-oldX)-SpringIncrement;
            InternalDamping=p.Step*m.V("internalDamping")*p.Velocity*p.Velocity;
            ExternalDamping=p.DampingExport;
            LoadWork=p.LoadWork;
            ResidualWork=-p.Step*p.Velocity*p.MechanicalResidual;
        }
    }
    public sealed class ElectrostaticMechanicalReview
    {
        public IReadOnlyList<ElectrostaticMechanicalRow> Rows { get; }
        public ElectrostaticMechanicalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty mechanical work window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ElectrostaticMechanicalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrostatic momentum and reciprocal work review\n");
            text.AppendLine("Electric-force work "+N(Rows.Sum(p=>p.ElectricWork))+" J; geometric force-coordinate work "+N(Rows.Sum(p=>p.GeometricForceWork))+" J; signed difference "+N(Rows.Sum(p=>p.KinematicCouplingDifference))+" J");
            text.AppendLine("Kinetic increment / kinetic BE defect / endpoint spring-force work "+N(Rows.Sum(p=>p.KineticIncrement))+" / "+N(Rows.Sum(p=>p.KineticDefect))+" / "+N(Rows.Sum(p=>p.SpringWork))+" J");
            text.AppendLine("Spring-energy increment / convex BE defect "+N(Rows.Sum(p=>p.SpringIncrement))+" / "+N(Rows.Sum(p=>p.SpringDefect))+" J");
            text.AppendLine("Internal damping heat / exported damping / signed prescribed load "+N(Rows.Sum(p=>p.InternalDamping))+" / "+N(Rows.Sum(p=>p.ExternalDamping))+" / "+N(Rows.Sum(p=>p.LoadWork))+" J");
            text.AppendLine("Mechanical closure "+N(Rows.Sum(p=>p.Closure))+" J; maximum closure minus equation-work identity "+N(Rows.Max(p=>Math.Abs(p.Closure-p.ResidualWork)))+" J");
            text.AppendLine("Spring closure is zero only to the extent deltaPosition=dt*endpointVelocity; it is not silently forced to zero. Geometric force-coordinate work uses deltaPosition while force work uses endpoint velocity. The geometric force-coordinate work minus endpoint force-velocity work equals endpoint force times kinematic residual. Spring work and convex defect remain separate. Signed load work can inject energy; damping cannot. This lumped review is not a strain-field, clamp-stress, acoustic-radiation, fatigue or finite-element validation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,electric_force_J,geometric_force_J,coupling_difference_J,spring_force_J,spring_increment_J,kinetic_increment_J,kinetic_BE_J,spring_BE_J,internal_damping_J,external_damping_J,load_J,mechanical_closure_J,residual_work_J,spring_closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.ElectricWork),N(p.GeometricForceWork),N(p.KinematicCouplingDifference),N(p.SpringWork),N(p.SpringIncrement),N(p.KineticIncrement),N(p.KineticDefect),N(p.SpringDefect),N(p.InternalDamping),N(p.ExternalDamping),N(p.LoadWork),N(p.Closure),N(p.ResidualWork),N(p.SpringClosure)));
            return text.ToString();
        }
    }
}
