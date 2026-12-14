using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitNoiseContribution
    {
        public string Resistor { get; }
        public double Ohms { get; }
        public double Kelvin { get; }
        public double NortonDensity { get; }
        public Complex Transimpedance { get; }
        public double OutputDensity => NortonDensity*Transimpedance.Magnitude*Transimpedance.Magnitude;
        internal IcCircuitNoiseContribution(string resistor,double ohms,double kelvin,Complex impedance)
        {
            Resistor=resistor;
            Ohms=ohms;
            Kelvin=kelvin;
            NortonDensity=4*1.380649e-23*kelvin/ohms;
            Transimpedance=impedance;
        }
    }
    public sealed class IcCircuitNoise
    {
        public IReadOnlyList<IcCircuitNoiseContribution> Contributions { get; }
        public string Output { get; }
        public string Reference { get; }
        public double Hertz { get; }
        public double Density => Contributions.Sum(p=>p.OutputDensity);
        public double AmplitudeDensity => Math.Sqrt(Density);
        public double MaximumSolveResidual { get; }
        public IcCircuitNoise(IcCircuitGraph graph,string output,string reference,double hertz,IReadOnlyDictionary<string,double> shuntOhms)
        {
            if(graph==null||output==reference||shuntOhms==null) throw new ArgumentException("Actual graph, distinct output/reference and explicit noiseless loading required.");
            var admittance=new IcCircuitAdmittance(graph,hertz);
            admittance.Index(output);
            admittance.Index(reference);
            if(shuntOhms.Keys.Any(p=>!graph.Pins.Contains(p)||p==reference)||shuntOhms.Values.Any(r=>!double.IsFinite(r)||r<=0||r>1e15)) throw new ArgumentException("Finite positive explicit reference-shunt loads on existing nonreference pins required.");
            var pins=graph.Pins.Where(p=>p!=reference).ToArray();
            var matrix=new Complex[pins.Length,pins.Length];
            for(int row=0;row<pins.Length;row++)
            {
                for(int column=0;column<pins.Length;column++) matrix[row,column]=admittance.Entry(pins[row],pins[column]);
                if(shuntOhms.TryGetValue(pins[row],out double r)) matrix[row,row]+=1/r;
            }
            var contributions=new List<IcCircuitNoiseContribution>();
            double residual=0;
            foreach(var resistor in graph.Elements.Where(p=>p.Kind==IcCircuitElementKind.Resistor))
            {
                var rhs=new Complex[pins.Length];
                int from=Array.IndexOf(pins,resistor.From),to=Array.IndexOf(pins,resistor.To);
                if(from>=0) rhs[from]+=Complex.One;
                if(to>=0) rhs[to]-=Complex.One;
                var volts=IcCircuitLinearAlgebra.Solve(matrix,rhs);
                residual=Math.Max(residual,IcCircuitLinearAlgebra.MaximumResidual(matrix,volts,rhs));
                contributions.Add(new IcCircuitNoiseContribution(resistor.Id,resistor.Coefficient,graph.Kelvin,volts[Array.IndexOf(pins,output)]));
            }
            Contributions=contributions.OrderByDescending(p=>p.OutputDensity).ToList().AsReadOnly();
            Output=output;
            Reference=reference;
            Hertz=hertz;
            MaximumSolveResidual=residual;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate resistor Johnson-noise equivalent-circuit projection\n");
            text.AppendLine(Output+" relative to "+Reference+" at "+N(Hertz)+" Hz | one-sided voltage density "+N(Density)+" V^2/Hz | amplitude "+N(AmplitudeDensity)+" V/sqrt(Hz)");
            foreach(var p in Contributions) text.AppendLine(p.Resistor+" | "+N(p.Ohms)+" ohm at "+N(p.Kelvin)+" K | Norton "+N(p.NortonDensity)+" A^2/Hz | |Z| "+N(p.Transimpedance.Magnitude)+" ohm | contribution "+N(p.OutputDensity)+" V^2/Hz");
            text.AppendLine("Maximum unit-current linear solve residual "+N(MaximumSolveResidual));
            text.AppendLine("Independent uncorrelated thermal resistor generators use exact SI Boltzmann constant and the actual lumped die temperature. This is a separate frozen-equivalent-resistance educational noise projection. The external shunt loads are explicitly noiseless mathematical terminations; their own Johnson noise is NOT included. Rectifier equivalent R is not a physical equilibrium resistor noise model; active shot/flicker, avalanche, digital switching noise, source noise, correlations and electrothermal fluctuations are excluded. Consequently the result is not total device noise, manufacturer ENOB/SNR or a transient random waveform. No random samples or runtime trajectory are generated.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("resistor,ohms,kelvin,Norton_A2_per_Hz,Z_real_ohm,Z_imag_ohm,output_V2_per_Hz\n");
            foreach(var p in Contributions) text.AppendLine(string.Join(",",p.Resistor,N(p.Ohms),N(p.Kelvin),N(p.NortonDensity),N(p.Transimpedance.Real),N(p.Transimpedance.Imaginary),N(p.OutputDensity)));
            return text.ToString();
        }
    }
}
