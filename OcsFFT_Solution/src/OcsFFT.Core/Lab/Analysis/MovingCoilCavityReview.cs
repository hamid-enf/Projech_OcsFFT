using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilCavityRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double Pressure { get; }
        public double PistonFlow { get; }
        public double VentFlow { get; }
        public double CompressionFlow { get; }
        public double FlowResidual => CompressionFlow-PistonFlow+VentFlow;
        public double PistonWork { get; }
        public double VentWork { get; }
        public double FieldIncrement { get; }
        public double MethodDefect { get; }
        public double Closure => PistonWork-VentWork-FieldIncrement-MethodDefect;
        internal MovingCoilCavityRow(MovingCoilModel m,double seconds,double dt,double pressure,double previous,double velocity)
        {
            Seconds=seconds;
            Step=dt;
            Pressure=pressure;
            PistonFlow=m.V("pistonArea")*velocity;
            VentFlow=pressure/m.V("ventOhms");
            double compliance=m.V("backVolume")/(m.V("airDensity")*m.V("soundSpeed")*m.V("soundSpeed"));
            CompressionFlow=compliance*(pressure-previous)/dt;
            PistonWork=dt*pressure*PistonFlow;
            VentWork=dt*pressure*VentFlow;
            FieldIncrement=.5*compliance*(pressure*pressure-previous*previous);
            MethodDefect=.5*compliance*(pressure-previous)*(pressure-previous);
        }
    }
    public sealed class MovingCoilCavityReview
    {
        public IReadOnlyList<MovingCoilCavityRow> Rows { get; }
        public double Compliance { get; }
        public double LeakTimeConstant { get; }
        public double HighFrequencyStiffness { get; }
        public MovingCoilCavityReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual moving-coil trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent finite-cavity moving coil required.");
            Compliance=m.AcousticCompliance;
            LeakTimeConstant=Compliance*m.V("ventOhms");
            HighFrequencyStiffness=m.V("pistonArea")*m.V("pistonArea")/Compliance;
            var rows=new List<MovingCoilCavityRow>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var p=run.Samples[index];
                var old=run.Samples[index-1];
                rows.Add(new MovingCoilCavityRow(m,p.Seconds,p.Seconds-old.Seconds,p.State(run.Layout,part,MovingCoilModel.Pressure),old.State(run.Layout,part,MovingCoilModel.Pressure),p.State(run.Layout,part,MovingCoilModel.Velocity)));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual back-volume pressure/flow/work\n");
            text.AppendLine("Declared Ca=V/(rho*c²) "+N(Compliance)+" m³/Pa; frozen-piston leak RC "+N(LeakTimeConstant)+" s; sealed/high-frequency added stiffness Sd²/Ca "+N(HighFrequencyStiffness)+" N/m");
            text.AppendLine("Maximum absolute flow residual "+N(Rows.Max(p=>Math.Abs(p.FlowResidual)))+" m³/s; piston work "+N(Rows.Sum(p=>p.PistonWork))+" J; vent loss export "+N(Rows.Sum(p=>p.VentWork))+" J");
            text.AppendLine("Compressive field increment "+N(Rows.Sum(p=>p.FieldIncrement))+" J; numerical pressure BE defect "+N(Rows.Sum(p=>p.MethodDefect))+" J; cavity work closure "+N(Rows.Sum(p=>p.Closure))+" J");
            text.AppendLine("Positive velocity compresses the defined back volume; pressure force opposes it. Vent flow can reverse while p*flow remains dissipative and exported. Compliance is linear acoustic gauge-pressure storage around an unspecified operating atmospheric pressure; no nonlinear gas compression, jet flow, port inertia, Helmholtz tube resonance, enclosure leakage calibration or room sound field is inferred. Added stiffness is a conditional asymptotic coefficient, not a full system resonance. Pressure method defect is not sound power or coil heat.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,gauge_pressure_Pa,piston_flow_m3ps,vent_flow_m3ps,compression_flow_m3ps,flow_residual_m3ps,piston_work_J,vent_export_J,field_increment_J,pressure_BE_J,closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.Pressure),N(p.PistonFlow),N(p.VentFlow),N(p.CompressionFlow),N(p.FlowResidual),N(p.PistonWork),N(p.VentWork),N(p.FieldIncrement),N(p.MethodDefect),N(p.Closure)));
            return text.ToString();
        }
    }
}
