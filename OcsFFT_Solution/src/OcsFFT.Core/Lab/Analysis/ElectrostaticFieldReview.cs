using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticFieldRow
    {
        public double Seconds { get; }
        public double OldGap { get; }
        public double Gap { get; }
        public double OldCapacitance { get; }
        public double Capacitance { get; }
        public double GapChargeChange { get; }
        public double GapBranchWork { get; }
        public double GapFieldIncrement { get; }
        public double GeometricForceWork { get; }
        public double SignedDiscreteRemainder { get; }
        public double AbsorptionDefect { get; }
        public double ReconstructionDifference { get; }
        public double ChargeSplitDifference { get; }
        public double ForceVelocityWork { get; }
        public double KinematicWorkDifference => GeometricForceWork-ForceVelocityWork;
        internal ElectrostaticFieldRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Actual variable-gap capacitor required.");
            var p=new ElectrostaticInterval(run,component,endpoint).Reconstructed;
            var old=run.Samples[endpoint-1];
            double ox=old.State(run.Layout,part,ElectrostaticModel.Position);
            double ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            double oa=old.State(run.Layout,part,ElectrostaticModel.Absorption);
            Seconds=run.Samples[endpoint].Seconds;
            OldGap=m.Gap(ox);
            Gap=m.Gap(p.Position);
            OldCapacitance=m.Capacitance(ox);
            Capacitance=m.Capacitance(p.Position);
            GapChargeChange=Capacitance*p.Volts-OldCapacitance*ov;
            GapBranchWork=p.Volts*GapChargeChange;
            GapFieldIncrement=.5*(Capacitance*p.Volts*p.Volts-OldCapacitance*ov*ov);
            GeometricForceWork=m.Force(p.Volts,p.Position)*(p.Position-ox);
            SignedDiscreteRemainder=GapBranchWork-GapFieldIncrement-GeometricForceWork;
            AbsorptionDefect=.5*m.V("absorptionFarads")*(p.AbsorptionVolts-oa)*(p.AbsorptionVolts-oa);
            ReconstructionDifference=p.FieldDefect-SignedDiscreteRemainder-AbsorptionDefect;
            ChargeSplitDifference=p.Step*(p.ClampedAmps+p.MotionAmps)-GapChargeChange;
            ForceVelocityWork=p.Step*p.ElectricForce*p.Velocity;
        }
    }
    public sealed class ElectrostaticFieldReview
    {
        public IReadOnlyList<ElectrostaticFieldRow> Rows { get; }
        public double PositiveRemainder => Rows.Where(p=>p.SignedDiscreteRemainder>0).Sum(p=>p.SignedDiscreteRemainder);
        public double NegativeRemainder => Rows.Where(p=>p.SignedDiscreteRemainder<0).Sum(p=>p.SignedDiscreteRemainder);
        public ElectrostaticFieldReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained variable-gap intervals required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrostaticFieldRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrostatic gap-field / mechanical work decomposition\n");
            text.AppendLine("Gap-field branch input / stored increment / geometric endpoint-force work "+N(Rows.Sum(p=>p.GapBranchWork))+" / "+N(Rows.Sum(p=>p.GapFieldIncrement))+" / "+N(Rows.Sum(p=>p.GeometricForceWork))+" J");
            text.AppendLine("Positive / negative signed gap discretization remainder "+N(PositiveRemainder)+" / "+N(NegativeRemainder)+" J; dielectric capacitor BE defect "+N(Rows.Sum(p=>p.AbsorptionDefect))+" J");
            text.AppendLine("Maximum charge-split identity residual "+N(Rows.Max(p=>Math.Abs(p.ChargeSplitDifference)))+" C; field-remainder reconstruction difference "+N(Rows.Max(p=>Math.Abs(p.ReconstructionDifference)))+" J");
            text.AppendLine("Unlike a fixed linear capacitor, variable-gap endpoint charge/force discretization does not guarantee a nonnegative field remainder. It is retained signed and is not physical heat, energy clipping, a damping law or proof of passive numerical time evolution. In particular fixed voltage and nonzero displacement change can give a negative geometric remainder. Kinetic and convex suspension defects remain separately nonnegative in exact arithmetic. Actual refinement is required to assess trajectory error. The gap branch excludes the distinct dielectric relaxation capacitor and direct leakage. This report is not a discrete-gradient integrator, pull-in landing simulation or continuous-time accuracy certificate.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,old_gap_m,gap_m,old_C_F,C_F,gap_charge_change_C,gap_branch_work_J,gap_field_increment_J,geometric_force_work_J,signed_gap_remainder_J,absorption_BE_J,field_reconstruction_J,charge_split_difference_C,force_velocity_work_J,kinematic_work_difference_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.OldGap),N(p.Gap),N(p.OldCapacitance),N(p.Capacitance),N(p.GapChargeChange),N(p.GapBranchWork),N(p.GapFieldIncrement),N(p.GeometricForceWork),N(p.SignedDiscreteRemainder),N(p.AbsorptionDefect),N(p.ReconstructionDifference),N(p.ChargeSplitDifference),N(p.ForceVelocityWork),N(p.KinematicWorkDifference)));
            return text.ToString();
        }
    }
}
