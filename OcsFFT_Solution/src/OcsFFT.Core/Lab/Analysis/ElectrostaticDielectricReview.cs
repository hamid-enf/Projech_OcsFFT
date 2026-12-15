using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticDielectricRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double TerminalVolts { get; }
        public double ActualVolts { get; }
        public double BackwardEulerVolts { get; }
        public double FrozenContinuousVolts { get; }
        public double BeResidual => ActualVolts-BackwardEulerVolts;
        public double LocalMethodDifference => BackwardEulerVolts-FrozenContinuousVolts;
        public double HeatJoules { get; }
        public double StoredIncrement { get; }
        public double MethodDefect { get; }
        public double BranchWork { get; }
        public double EnergyResidual => BranchWork-HeatJoules-StoredIncrement-MethodDefect;
        internal ElectrostaticDielectricRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent lossy electrostatic construction required.");
            var p=new ElectrostaticInterval(run,component,endpoint).Reconstructed;
            double old=run.Samples[endpoint-1].State(run.Layout,part,ElectrostaticModel.Absorption);
            double r=m.AbsorptionResistance(p.Kelvin),c=m.V("absorptionFarads");
            Seconds=run.Samples[endpoint].Seconds;
            Step=p.Step;
            TerminalVolts=p.Volts;
            ActualVolts=p.AbsorptionVolts;
            BackwardEulerVolts=(old+Step*p.Volts/(r*c))/(1+Step/(r*c));
            FrozenContinuousVolts=p.Volts+(old-p.Volts)*Math.Exp(-Step/(r*c));
            HeatJoules=Step*p.DielectricHeat;
            StoredIncrement=.5*c*(ActualVolts*ActualVolts-old*old);
            MethodDefect=.5*c*(ActualVolts-old)*(ActualVolts-old);
            BranchWork=Step*p.Volts*p.AbsorptionAmps;
        }
    }
    public sealed class ElectrostaticDielectricReview
    {
        public IReadOnlyList<ElectrostaticDielectricRow> Rows { get; }
        public ElectrostaticDielectricReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted dielectric-relaxation intervals required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrostaticDielectricRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent dielectric absorption RC interval review\n");
            text.AppendLine("Maximum actual minus algebraic BE capacitor voltage "+N(Rows.Max(p=>Math.Abs(p.BeResidual)))+" V; maximum BE minus local frozen-continuous value "+N(Rows.Max(p=>Math.Abs(p.LocalMethodDifference)))+" V");
            text.AppendLine("Branch input / resistor heat / field increment / method defect "+N(Rows.Sum(p=>p.BranchWork))+" / "+N(Rows.Sum(p=>p.HeatJoules))+" / "+N(Rows.Sum(p=>p.StoredIncrement))+" / "+N(Rows.Sum(p=>p.MethodDefect))+" J; energy residual "+N(Rows.Sum(p=>p.EnergyResidual))+" J");
            text.AppendLine("Continuous comparison restarts from each actual previous state and freezes endpoint terminal voltage and temperature-dependent resistance only for that local interval. It is not a full reference trajectory or convergence estimate. Dielectric field recovery is an explicit single RC process, not ferroelectric hysteresis, domain switching, nonlinear permittivity, breakdown or a measured broad relaxation spectrum. The capacitor defect is numerical, not an added heater.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,terminal_V,actual_internal_V,algebraic_BE_V,frozen_continuous_V,BE_error_V,local_method_difference_V,branch_work_J,heat_J,field_increment_J,method_defect_J,energy_residual_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.TerminalVolts),N(p.ActualVolts),N(p.BackwardEulerVolts),N(p.FrozenContinuousVolts),N(p.BeResidual),N(p.LocalMethodDifference),N(p.BranchWork),N(p.HeatJoules),N(p.StoredIncrement),N(p.MethodDefect),N(p.EnergyResidual)));
            return text.ToString();
        }
    }
}
