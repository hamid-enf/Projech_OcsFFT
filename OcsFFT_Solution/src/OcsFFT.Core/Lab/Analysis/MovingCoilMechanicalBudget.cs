using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilMechanicalRow
    {
        public double Seconds { get; }
        public double ElectromagneticWork { get; }
        public double SpringWork { get; }
        public double CavityWork { get; }
        public double SuspensionLoss { get; }
        public double RadiationExport { get; }
        public double KineticIncrement { get; }
        public double InertialDefect { get; }
        public double PositionIdentity { get; }
        public double Closure => ElectromagneticWork-SpringWork-CavityWork-SuspensionLoss-RadiationExport-KineticIncrement-InertialDefect;
        internal MovingCoilMechanicalRow(MovingCoilModel m,double seconds,double dt,double i,double x,double oldX,double u,double oldU,double pressure)
        {
            Seconds=seconds;
            double bl=m.V("forceFactor")/(1+x*x/(m.V("factorLength")*m.V("factorLength")));
            ElectromagneticWork=dt*bl*i*u;
            SpringWork=dt*(m.V("stiffness")*x+m.V("cubicStiffness")*x*x*x)*u;
            CavityWork=dt*m.V("pistonArea")*pressure*u;
            SuspensionLoss=dt*m.V("suspensionDamping")*u*u;
            RadiationExport=dt*m.V("acousticDamping")*u*u;
            KineticIncrement=.5*m.V("mass")*(u*u-oldU*oldU);
            InertialDefect=.5*m.V("mass")*(u-oldU)*(u-oldU);
            PositionIdentity=x-oldX-dt*u;
        }
    }
    public sealed class MovingCoilMechanicalBudget
    {
        public IReadOnlyList<MovingCoilMechanicalRow> Rows { get; }
        public MovingCoilMechanicalBudget(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained moving-coil trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent reciprocal moving coil required.");
            var rows=new List<MovingCoilMechanicalRow>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var p=run.Samples[index];
                var old=run.Samples[index-1];
                rows.Add(new MovingCoilMechanicalRow(m,p.Seconds,p.Seconds-old.Seconds,p.State(run.Layout,part,MovingCoilModel.Current),p.State(run.Layout,part,MovingCoilModel.Position),old.State(run.Layout,part,MovingCoilModel.Position),
                    p.State(run.Layout,part,MovingCoilModel.Velocity),old.State(run.Layout,part,MovingCoilModel.Velocity),p.State(run.Layout,part,MovingCoilModel.Pressure)));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual moving-mass signed force-work budget\n");
            text.AppendLine("Electromagnetic input "+N(Rows.Sum(p=>p.ElectromagneticWork))+" J; suspension spring work "+N(Rows.Sum(p=>p.SpringWork))+" J; back-volume pressure work "+N(Rows.Sum(p=>p.CavityWork))+" J");
            text.AppendLine("Internal suspension loss "+N(Rows.Sum(p=>p.SuspensionLoss))+" J; external radiation viscous export "+N(Rows.Sum(p=>p.RadiationExport))+" J");
            text.AppendLine("Kinetic increment "+N(Rows.Sum(p=>p.KineticIncrement))+" J; numerical inertia defect "+N(Rows.Sum(p=>p.InertialDefect))+" J; accumulated force-work residual "+N(Rows.Sum(p=>p.Closure))+" J");
            text.AppendLine("Maximum absolute kinematic residual "+N(Rows.Max(p=>Math.Abs(p.PositionIdentity)))+" m");
            text.AppendLine("Spring work differs from stored suspension-energy increment by convex method defect and kinematic residual work. Cavity work may reverse and is not all acoustic loss: it splits into compressive storage, numerical pressure defect and vent export. Internal suspension loss heats the coil; radiation damping exports energy. These categories must not be collapsed into one fictitious heat source or added twice to the whole-device ledger. Signed electromagnetic exchange can be regenerative; no imposed force waveform or magnet energy source is invented.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,electromagnetic_J,spring_work_J,cavity_work_J,suspension_loss_J,radiation_export_J,kinetic_increment_J,inertia_BE_J,kinematic_m,force_work_closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.ElectromagneticWork),N(p.SpringWork),N(p.CavityWork),N(p.SuspensionLoss),N(p.RadiationExport),N(p.KineticIncrement),N(p.InertialDefect),N(p.PositionIdentity),N(p.Closure)));
            return text.ToString();
        }
    }
}
