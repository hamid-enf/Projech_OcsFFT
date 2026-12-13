using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PassiveNetworkBranchPoint
    {
        public string Name { get; }
        public ElementKind Kind { get; }
        public Complex VoltageRms { get; }
        public Complex CurrentRms { get; }
        public Complex ComplexPowerVA { get; }
        public double AverageStoredJoules { get; }
        internal PassiveNetworkBranchPoint(DiscreteNetworkBranch row,Complex voltage,Complex current)
        {
            Name=row.Name; Kind=row.Kind; VoltageRms=voltage; CurrentRms=current;
            ComplexPowerVA=voltage*Complex.Conjugate(current);
            AverageStoredJoules=row.Kind==ElementKind.Capacitor?.5*row.Value*voltage.Magnitude*voltage.Magnitude:
                row.Kind==ElementKind.Inductor?.5*row.Value*current.Magnitude*current.Magnitude:0;
            PassiveNetworkFrequencyPoint.RequireFinite(ComplexPowerVA);
            if(!double.IsFinite(AverageStoredJoules)||AverageStoredJoules<0)
                throw new ArgumentException("Native branch storage arithmetic exceeds finite preview support.");
        }
    }
    /// <summary>Nominal positive-frequency nodal solve, driven by exactly
    /// one RMS ampere into declared port A and out of B. Not circuit data.</summary>
    public sealed class PassiveNetworkFrequencyPoint
    {
        public string NativeModel { get; }
        public double FrequencyHz { get; }
        public string SourceSha256 { get; }
        public double MinimumFrequencyHz { get; }
        public double MaximumFrequencyHz { get; }
        public Complex Ohms { get; }
        public IReadOnlyDictionary<string,Complex> NodeVoltagesRms { get; }
        public IReadOnlyList<PassiveNetworkBranchPoint> Branches { get; }
        public double MaximumKclResidualAmps { get; }
        public double RelativeKclResidual { get; }
        public Complex PowerResidualVA { get; }
        public double AverageStoredJoules { get; }
        public double DissipatedWatts { get; }
        private PassiveNetworkFrequencyPoint(DiscretePassiveNetwork network,double frequency)
        {
            if(network==null) throw new ArgumentNullException(nameof(network));
            network.CheckFrequency(frequency);
            if(frequency<=0) throw new ArgumentException("Native nodal preview requires strictly positive frequency. Use actual DC analysis for capacitor-open/inductor-constraint topology; no epsilon frequency is substituted.");
            NativeModel=network.NativeModel; FrequencyHz=frequency;
            SourceSha256=network.SourceSha256;
            MinimumFrequencyHz=network.MinimumFrequencyHz;
            MaximumFrequencyHz=network.MaximumFrequencyHz;
            var indices=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(string node in network.Nodes) if(!node.Equals(network.PortB,StringComparison.OrdinalIgnoreCase)) indices.Add(node,indices.Count);
            int n=indices.Count;
            var matrix=new Complex[n,n]; var rhs=new Complex[n];
            var admittances=new List<Complex>();
            double omega=2*Math.PI*frequency;
            if(!double.IsFinite(omega)) throw new ArgumentException("Nonfinite native preview angular frequency.");
            foreach(var branch in network.Branches)
            {
                Complex y=branch.Kind==ElementKind.Resistor?new Complex(1/branch.Value,0):
                    branch.Kind==ElementKind.Capacitor?new Complex(0,omega*branch.Value):new Complex(0,-1/(omega*branch.Value));
                RequireFinite(y);
                if(y==Complex.Zero) throw new ArgumentException("Native branch admittance underflow; no branch is deleted to manufacture a response.");
                admittances.Add(y);
                bool hasA=indices.TryGetValue(branch.A,out int a),hasB=indices.TryGetValue(branch.B,out int b);
                if(hasA) matrix[a,a]+=y;
                if(hasB) matrix[b,b]+=y;
                if(hasA&&hasB) { matrix[a,b]-=y; matrix[b,a]-=y; }
            }
            rhs[indices[network.PortA]]=Complex.One;
            Complex[] solution=Solve(matrix,rhs);
            var voltages=new Dictionary<string,Complex>(StringComparer.OrdinalIgnoreCase) {{network.PortB,Complex.Zero}};
            foreach(var entry in indices) voltages.Add(entry.Key,solution[entry.Value]);
            Ohms=voltages[network.PortA]; RequireFinite(Ohms);
            var points=new List<PassiveNetworkBranchPoint>();
            var kcl=new Dictionary<string,Complex>(StringComparer.OrdinalIgnoreCase);
            foreach(string node in network.Nodes) kcl.Add(node,Complex.Zero);
            Complex totalPower=Complex.Zero; double energy=0,dissipation=0,scale=1;
            for(int i=0;i<network.Branches.Count;i++)
            {
                var branch=network.Branches[i];
                Complex voltage=voltages[branch.A]-voltages[branch.B];
                Complex current=admittances[i]*voltage;
                RequireFinite(voltage); RequireFinite(current);
                var point=new PassiveNetworkBranchPoint(branch,voltage,current);
                points.Add(point); totalPower+=point.ComplexPowerVA;
                energy+=point.AverageStoredJoules;
                if(branch.Kind==ElementKind.Resistor)
                {
                    double loss=branch.Value*current.Magnitude*current.Magnitude;
                    if(!double.IsFinite(loss)||loss<0) throw new ArgumentException("Nonfinite native branch dissipation.");
                    dissipation+=loss;
                }
                kcl[branch.A]+=current; kcl[branch.B]-=current;
                scale+=current.Magnitude;
            }
            kcl[network.PortA]-=Complex.One; kcl[network.PortB]+=Complex.One;
            double maxResidual=0;
            foreach(var residual in kcl.Values) { RequireFinite(residual); maxResidual=Math.Max(maxResidual,residual.Magnitude); }
            MaximumKclResidualAmps=maxResidual;
            RelativeKclResidual=maxResidual/scale;
            PowerResidualVA=totalPower-Ohms;
            RequireFinite(PowerResidualVA);
            double powerScale=Math.Max(1,Math.Max(totalPower.Magnitude,Ohms.Magnitude));
            if(!double.IsFinite(scale)||!double.IsFinite(energy)||!double.IsFinite(dissipation)
                ||RelativeKclResidual>1e-9||PowerResidualVA.Magnitude>powerScale*1e-8||Ohms.Real < -powerScale*1e-10)
                throw new ArgumentException("Native preview failed finite KCL/passive-power residual checks; no partially accepted table is published.");
            NodeVoltagesRms=new ReadOnlyDictionary<string,Complex>(voltages);
            Branches=new ReadOnlyCollection<PassiveNetworkBranchPoint>(points);
            AverageStoredJoules=energy; DissipatedWatts=dissipation;
        }
        public static PassiveNetworkFrequencyPoint Evaluate(DiscretePassiveNetwork network,double frequency)
        {
            return new PassiveNetworkFrequencyPoint(network,frequency);
        }
        private static Complex[] Solve(Complex[,] matrix,Complex[] rhs)
        {
            int n=rhs.Length;
            // Equilibrate each complex KCL equation before forming the real
            // block matrix. Scaling changes neither topology nor solution.
            var real=new double[n*n]; var imaginary=new double[n*n]; var b=new double[2*n];
            for(int row=0;row<n;row++)
            {
                double scale=0;
                for(int col=0;col<n;col++) { RequireFinite(matrix[row,col]); scale=Math.Max(scale,matrix[row,col].Magnitude); }
                if(!double.IsFinite(scale)||scale<=0) throw new ArgumentException("Native preview has an empty/nonfinite nodal equation; no gmin ground is inserted.");
                for(int col=0;col<n;col++)
                {
                    Complex value=matrix[row,col]/scale;
                    real[row*n+col]=value.Real; imaginary[row*n+col]=value.Imaginary;
                }
                b[row]=rhs[row].Real/scale; b[row+n]=rhs[row].Imaginary/scale;
                if(!double.IsFinite(b[row])||!double.IsFinite(b[row+n])) throw new ArgumentException("Native preview forcing overflow after equation scaling.");
            }
            var lu=new DenseLu(2*n); lu.SetComplexBlockMatrix(real,imaginary);
            lu.Factor(); double[] x=lu.Solve(b);
            var result=new Complex[n];
            for(int i=0;i<n;i++) { result[i]=new Complex(x[i],x[i+n]); RequireFinite(result[i]); }
            return result;
        }
        internal static void RequireFinite(Complex value)
        {
            if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)||!double.IsFinite(value.Magnitude))
                throw new ArgumentException("Nonfinite native-network preview arithmetic; no clamped value is substituted.");
        }
        public string Describe()
        {
            var text=new StringBuilder("NATIVE PASSIVE TOPOLOGY · NOMINAL ONE-RMS-AMPERE PREVIEW\n");
            text.Append("Original byte SHA-256 ").AppendLine(SourceSha256);
            text.Append("Owner-declared interval ").Append(N(MinimumFrequencyHz)).Append(" .. ").Append(N(MaximumFrequencyHz)).AppendLine(" Hz");
            text.Append(NativeModel).Append(" at ").Append(N(FrequencyHz)).AppendLine(" Hz");
            text.Append("Z = ").Append(N(Ohms.Real)).Append(" + j ").Append(N(Ohms.Imaginary)).AppendLine(" ohm");
            text.Append("Maximum KCL residual ").Append(N(MaximumKclResidualAmps)).Append(" A; relative ").AppendLine(N(RelativeKclResidual));
            text.Append("Power residual ").Append(N(PowerResidualVA.Real)).Append(" + j ").Append(N(PowerResidualVA.Imaginary)).AppendLine(" VA");
            text.Append("Total average storage ").Append(N(AverageStoredJoules)).Append(" J; resistor dissipation ").Append(N(DissipatedWatts)).AppendLine(" W");
            foreach(var row in Branches)
                text.Append(row.Name).Append(" · ").Append(row.Kind).Append(" · Vrms ").Append(N(row.VoltageRms.Magnitude))
                    .Append(" V; Irms ").Append(N(row.CurrentRms.Magnitude)).Append(" A; P ").Append(N(row.ComplexPowerVA.Real))
                    .Append(" W; Q ").Append(N(row.ComplexPowerVA.Imaginary)).Append(" var; average storage ").Append(N(row.AverageStoredJoules)).AppendLine(" J");
            text.AppendLine("One ampere is a mathematical linear normalization, not an allowed operating current. No rating, electrothermal response, saturation, bias dependence or accepted live circuit state follows from this table.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("native_model,source_sha256,frequency_hz,minimum_hz,maximum_hz,drive_a_rms,branch,kind,voltage_real_v_rms,voltage_imag_v_rms,current_real_a_rms,current_imag_a_rms,real_power_w,reactive_power_var,average_storage_j\r\n");
            foreach(var row in Branches)
                text.Append(NativeModel).Append(',').Append(SourceSha256).Append(',').Append(N(FrequencyHz)).Append(',')
                    .Append(N(MinimumFrequencyHz)).Append(',').Append(N(MaximumFrequencyHz)).Append(",1,").Append(row.Name).Append(',').Append(row.Kind).Append(',').Append(N(row.VoltageRms.Real)).Append(',').Append(N(row.VoltageRms.Imaginary))
                    .Append(',').Append(N(row.CurrentRms.Real)).Append(',').Append(N(row.CurrentRms.Imaginary)).Append(',').Append(N(row.ComplexPowerVA.Real))
                    .Append(',').Append(N(row.ComplexPowerVA.Imaginary)).Append(',').Append(N(row.AverageStoredJoules)).Append("\r\n");
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
