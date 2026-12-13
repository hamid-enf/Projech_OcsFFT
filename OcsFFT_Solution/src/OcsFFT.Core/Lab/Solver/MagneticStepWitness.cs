using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MagneticWindingStepWitness
    {
        public int Winding { get; }
        public double StartCurrentAmps { get; }
        public double EndCurrentAmps { get; }
        public double FluxChangeWeberTurns { get; }
        public double AppliedVoltSeconds { get; }
        public double FluxEquationResidual { get; }
        public double TerminalQuadratureWorkJoules { get; }
        public double CopperQuadratureWorkJoules { get; }
        internal MagneticWindingStepWitness(int index,double startCurrent,double endCurrent,double flux,double voltSeconds,double work,double copper)
        {
            Winding=index+1; StartCurrentAmps=startCurrent; EndCurrentAmps=endCurrent; FluxChangeWeberTurns=flux;
            AppliedVoltSeconds=voltSeconds; FluxEquationResidual=voltSeconds-flux;
            TerminalQuadratureWorkJoules=work; CopperQuadratureWorkJoules=copper;
            foreach(double x in new[]{flux,voltSeconds,work,copper,FluxEquationResidual})
                if(!double.IsFinite(x)) throw new ArgumentException("Magnetic step witness arithmetic overflow.");
        }
    }
    /// <summary>Independent constitutive observation of ONE accepted BE/TR
    /// step. Never treats sparsely published intervals as individual steps.</summary>
    public sealed class MagneticStepWitness
    {
        public ComponentInstanceId Owner { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public IntegrationMethod Method { get; }
        public double SharedEnergyChangeJoules { get; }
        public double InductiveQuadratureWorkJoules { get; }
        public double CopperQuadratureWorkJoules { get; }
        public double NumericalStorageDefectJoules { get; }
        public double ExpectedMethodDefectJoules { get; }
        public double DefectIdentityResidualJoules { get; }
        public double MaximumFluxEquationResidual { get; }
        public IReadOnlyList<MagneticWindingStepWitness> Windings { get; }
        private MagneticStepWitness(MagneticAssemblyBinding binding,TransientResult before,TransientResult after)
        {
            if(binding==null||before==null||after==null||before.Time==null||after.Time==null||before.Time.Length==0||after.Time.Length==0)
                throw new ArgumentException("Magnetic single-step witness requires two accepted endpoints and their physical binding.");
            binding.ValidateEndpoint(before); binding.ValidateEndpoint(after);
            double start=before.Time[before.Time.Length-1],end=after.Time[after.Time.Length-1];
            if(end<=start||!double.IsFinite(end-start)||after.LastStepWork==null||after.LastStepWork.StartSeconds!=start||after.LastStepWork.EndSeconds!=end)
                throw new ArgumentException("Published endpoints do not bracket exactly the last accepted integration step; no many-step quadrature is invented.");
            if(after.LastStepWork.StartsAtAcceptedLawBoundary)
                throw new ArgumentException("Single-step magnetic witness withholds cross-boundary endpoint mixing; inspect accepted solver work records.");
            if(!Enum.IsDefined(typeof(IntegrationMethod),after.Method)||after.LastStepWork.Method!=after.Method)
                throw new ArgumentException("Accepted magnetic integration-method metadata differs.");
            Owner=binding.Owner; StartSeconds=start; EndSeconds=end; Method=after.Method;
            var model=binding.Value.Magnetic; double primary=binding.Value.Primary.Typ;
            int n=model.WindingCount;
            var a=new TransientBranchState[n]; var b=new TransientBranchState[n];
            foreach(var state in before.BranchStates)
                for(int i=0;i<n;i++) if(state.Owner==MagneticWinding.Id(Owner,i)) a[i]=state;
            foreach(var state in after.BranchStates)
                for(int i=0;i<n;i++) if(state.Owner==MagneticWinding.Id(Owner,i)) b[i]=state;
            var startCurrent=new double[n]; var endCurrent=new double[n]; var delta=new double[n];
            for(int i=0;i<n;i++)
            {
                startCurrent[i]=a[i].CurrentAtoBAmps; endCurrent[i]=b[i].CurrentAtoBAmps;
                delta[i]=endCurrent[i]-startCurrent[i];
            }
            var flux=model.Flux(primary,delta);
            SharedEnergyChangeJoules=model.Energy(primary,endCurrent)-model.Energy(primary,startCurrent);
            var rows=new List<MagneticWindingStepWitness>(); double work=0,copperWork=0,maximumResidual=0;
            double dt=end-start;
            for(int i=0;i<n;i++)
            {
                double voltage=Method==IntegrationMethod.BackwardEuler?b[i].VoltageAminusB:.5*a[i].VoltageAminusB+.5*b[i].VoltageAminusB;
                double power=Method==IntegrationMethod.BackwardEuler?b[i].AbsorbedPowerWatts:.5*a[i].AbsorbedPowerWatts+.5*b[i].AbsorbedPowerWatts;
                double copperPower=model.WindingResistance.Typ*(Method==IntegrationMethod.BackwardEuler?endCurrent[i]*endCurrent[i]:.5*startCurrent[i]*startCurrent[i]+.5*endCurrent[i]*endCurrent[i]);
                var row=new MagneticWindingStepWitness(i,startCurrent[i],endCurrent[i],flux[i],voltage*dt,power*dt,copperPower*dt);
                rows.Add(row); work+=row.TerminalQuadratureWorkJoules; copperWork+=row.CopperQuadratureWorkJoules;
                maximumResidual=Math.Max(maximumResidual,Math.Abs(row.FluxEquationResidual));
            }
            InductiveQuadratureWorkJoules=work; CopperQuadratureWorkJoules=copperWork;
            NumericalStorageDefectJoules=work-SharedEnergyChangeJoules;
            double trapezoidalPowerDefect=0;
            for(int i=0;i<n;i++) trapezoidalPowerDefect+=dt*.25*delta[i]*(b[i].VoltageAminusB-a[i].VoltageAminusB);
            ExpectedMethodDefectJoules=Method==IntegrationMethod.BackwardEuler?model.Energy(primary,delta):trapezoidalPowerDefect;
            DefectIdentityResidualJoules=NumericalStorageDefectJoules-ExpectedMethodDefectJoules;
            MaximumFluxEquationResidual=maximumResidual;
            foreach(double x in new[]{work,copperWork,SharedEnergyChangeJoules,NumericalStorageDefectJoules,DefectIdentityResidualJoules})
                if(!double.IsFinite(x)) throw new ArgumentException("Magnetic step aggregate overflow.");
            Windings=new ReadOnlyCollection<MagneticWindingStepWitness>(rows);
        }
        public static MagneticStepWitness Create(MagneticAssemblyBinding binding,TransientResult before,TransientResult after)
        {
            return new MagneticStepWitness(binding,before,after);
        }
        public string Describe()
        {
            var text=new StringBuilder("ONE ACCEPTED MAGNETIC STEP — independent constitutive witness\n");
            text.Append(Owner).Append(" · ").Append(N(StartSeconds)).Append(" → ").Append(N(EndSeconds)).Append(" s · ").AppendLine(Method.ToString());
            text.AppendLine("winding\tstart_A\tend_A\tdelta_flux_Wb_turn\tquadrature_Vs\tflux_residual_Wb_turn\tinductive_work_J\tcopper_work_J");
            foreach(var row in Windings)
                text.Append(row.Winding).Append('\t').Append(N(row.StartCurrentAmps)).Append('\t').Append(N(row.EndCurrentAmps)).Append('\t').Append(N(row.FluxChangeWeberTurns)).Append('\t')
                    .Append(N(row.AppliedVoltSeconds)).Append('\t').Append(N(row.FluxEquationResidual)).Append('\t').Append(N(row.TerminalQuadratureWorkJoules)).Append('\t').AppendLine(N(row.CopperQuadratureWorkJoules));
            text.Append("Shared energy change ").Append(N(SharedEnergyChangeJoules)).Append(" J; inductive quadrature work ").Append(N(InductiveQuadratureWorkJoules)).AppendLine(" J");
            text.Append("Numerical storage defect ").Append(N(NumericalStorageDefectJoules)).Append(" J; expected method-specific quadrature defect ").Append(N(ExpectedMethodDefectJoules)).AppendLine(" J");
            text.Append("Defect-identity residual ").Append(N(DefectIdentityResidualJoules)).Append(" J; maximum flux-equation residual ").Append(N(MaximumFluxEquationResidual)).AppendLine(" Wb-turn");
            text.AppendLine("For a constant linear magnetic matrix, BE's work-minus-field-energy change equals 0.5*deltaI^T*L*deltaI; trapezoidal endpoint-power quadrature has dt/4*sum(deltaI*deltaV), which is not generally zero even though its average-voltage constitutive step is centered. Neither quadrature defect is core loss or copper heat. Residuals do not establish timestep accuracy, saturation, material calibration or real hardware validity. External source/load work is outside this assembly witness.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("owner,start_s,end_s,method,winding,start_A,end_A,delta_flux_Wb_turn,quadrature_Vs,flux_residual_Wb_turn,inductive_work_J,copper_work_J\n");
            foreach(var row in Windings)
                csv.Append(Owner.Value).Append(',').Append(N(StartSeconds)).Append(',').Append(N(EndSeconds)).Append(',').Append(Method).Append(',').Append(row.Winding).Append(',')
                    .Append(N(row.StartCurrentAmps)).Append(',').Append(N(row.EndCurrentAmps)).Append(',').Append(N(row.FluxChangeWeberTurns)).Append(',').Append(N(row.AppliedVoltSeconds)).Append(',')
                    .Append(N(row.FluxEquationResidual)).Append(',').Append(N(row.TerminalQuadratureWorkJoules)).Append(',').AppendLine(N(row.CopperQuadratureWorkJoules));
            return csv.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
