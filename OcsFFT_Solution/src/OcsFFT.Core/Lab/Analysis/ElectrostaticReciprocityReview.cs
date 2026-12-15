using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticReciprocityRow
    {
        public double Hertz { get; }
        public Complex VoltageToVelocity { get; }
        public Complex OpposingForceToCurrent { get; }
        public Complex ReciprocityResidual => VoltageToVelocity+OpposingForceToCurrent;
        public double MotionConductance { get; }
        public double AbsorptionConductance { get; }
        public double TotalConductance { get; }
        public double AnalyticMotionConductance { get; }
        public double ConductanceResidual => MotionConductance-AnalyticMotionConductance;
        internal ElectrostaticReciprocityRow(ElectrostaticLinearization local,double hertz)
        {
            var p=local.At(hertz);
            Hertz=hertz;
            double omega=2*Math.PI*hertz;
            VoltageToVelocity=Complex.ImaginaryOne*omega*p.DisplacementPerVolt;
            OpposingForceToCurrent=p.ShortCircuitCurrentPerOpposingForce;
            MotionConductance=p.MotionAdmittance.Real;
            AbsorptionConductance=p.AbsorptionAdmittance.Real;
            TotalConductance=p.TerminalAdmittance.Real;
            double theta=local.Transduction;
            AnalyticMotionConductance=omega*omega*theta*theta*local.Model.TotalDamping/(p.MechanicalDynamicStiffness.Magnitude*p.MechanicalDynamicStiffness.Magnitude);
        }
    }
    public sealed class ElectrostaticReciprocityReview
    {
        public IReadOnlyList<ElectrostaticReciprocityRow> Rows { get; }
        public ElectrostaticReciprocityReview(PhysicalAssemblyRun run,string component,int endpoint,IEnumerable<double> frequencies)
        {
            var frequency=new ElectrostaticFrequencyReview(run,component,endpoint,frequencies);
            Rows=Array.AsReadOnly(frequency.Points.Select(p=>new ElectrostaticReciprocityRow(frequency.Local,p.Hertz)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Frozen local reciprocal transduction and passive conductance identity\n");
            text.AppendLine("Maximum voltage-to-velocity plus opposing-force-to-current magnitude "+N(Rows.Max(p=>p.ReciprocityResidual.Magnitude))+" in consistent SI transfer units");
            text.AppendLine("Minimum motion / absorption / total conductance "+N(Rows.Min(p=>p.MotionConductance))+" / "+N(Rows.Min(p=>p.AbsorptionConductance))+" / "+N(Rows.Min(p=>p.TotalConductance))+" S");
            text.AppendLine("Maximum motion-conductance minus independent theta²*omega²*b/|dynamicStiffness|² identity "+N(Rows.Max(p=>Math.Abs(p.ConductanceResidual)))+" S");
            text.AppendLine("The opposing-force sign makes the two reciprocal transfer functions negatives. The same coupling coefficient must appear in both. At zero bias the local transduction vanishes; at DC both dynamic transfers vanish; relaxed compliance is a separate static quantity. Nonnegative damping and dielectric resistance yield passive frozen-temperature one-port conductance. These algebraic checks exclude thermal feedback and actual finite network terminations, and do not establish a commercial transducer's reciprocity, noise floor, acoustic loading or stability margin.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,voltage_velocity_real,voltage_velocity_imag,opposing_force_current_real,opposing_force_current_imag,reciprocity_residual_magnitude,motion_conductance_S,absorption_conductance_S,total_conductance_S,analytic_motion_conductance_S,conductance_identity_residual_S\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Hertz),N(p.VoltageToVelocity.Real),N(p.VoltageToVelocity.Imaginary),N(p.OpposingForceToCurrent.Real),N(p.OpposingForceToCurrent.Imaginary),N(p.ReciprocityResidual.Magnitude),N(p.MotionConductance),N(p.AbsorptionConductance),N(p.TotalConductance),N(p.AnalyticMotionConductance),N(p.ConductanceResidual)));
            return text.ToString();
        }
    }
}
