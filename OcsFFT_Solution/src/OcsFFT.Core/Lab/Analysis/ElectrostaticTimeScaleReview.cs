using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticTimeScaleRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double MechanicalRadians { get; }
        public double DampingRatio { get; }
        public double DielectricRatio { get; }
        public double LeakageRatio { get; }
        public double ThermalRatio { get; }
        public double MaximumCapRatio { get; }
        internal ElectrostaticTimeScaleRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent coupled electrostatic required.");
            var p=new ElectrostaticInterval(run,component,endpoint).Reconstructed;
            Seconds=run.Samples[endpoint].Seconds;
            Step=p.Step;
            MechanicalRadians=Step*Math.Sqrt(m.SpringSlope(p.Position)/m.V("mass"));
            DampingRatio=Step*m.TotalDamping/m.V("mass");
            DielectricRatio=Step/(m.AbsorptionResistance(p.Kelvin)*m.V("absorptionFarads"));
            LeakageRatio=Step/(m.V("leakOhms")*m.Capacitance(p.Position));
            ThermalRatio=Step*m.V("ambientConductance")/m.V("thermalCapacity");
            MaximumCapRatio=Step/m.V("maximumStep");
        }
    }
    public sealed class ElectrostaticTimeScaleReview
    {
        public IReadOnlyList<ElectrostaticTimeScaleRow> Rows { get; }
        public ElectrostaticTimeScaleReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained electrostatic intervals required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrostaticTimeScaleRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrostatic accepted-step / local constitutive time-scale ratios\n");
            text.AppendLine("Maximum accepted step "+N(Rows.Max(p=>p.Step))+" s; model-cap ratio "+N(Rows.Max(p=>p.MaximumCapRatio)));
            text.AppendLine("Maximum mechanical radians per interval "+N(Rows.Max(p=>p.MechanicalRadians))+"; damping-decay ratio "+N(Rows.Max(p=>p.DampingRatio)));
            text.AppendLine("Maximum dielectric / direct-leakage / thermal-contact ratio "+N(Rows.Max(p=>p.DielectricRatio))+" / "+N(Rows.Max(p=>p.LeakageRatio))+" / "+N(Rows.Max(p=>p.ThermalRatio)));
            text.AppendLine("Local ratios describe declared coefficients at actual endpoints; none is a timestep-accuracy certificate. Actual finite electrical source/load and external capacitance add network modes absent here. A zero damping/contact coefficient gives zero corresponding decay ratio, not a division by infinity. Convex spring tangent changes with actual displacement. Event-aligned short intervals are retained, not replaced by nominal recipe step. A retained coarse/fine comparison must keep all graph assumptions identical except shared step.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,mechanical_radians,damping_decay_ratio,dielectric_ratio,leakage_ratio,thermal_contact_ratio,model_cap_ratio\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.MechanicalRadians),N(p.DampingRatio),N(p.DielectricRatio),N(p.LeakageRatio),N(p.ThermalRatio),N(p.MaximumCapRatio)));
            return text.ToString();
        }
    }
}
