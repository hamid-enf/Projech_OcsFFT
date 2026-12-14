using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitNoiseCovariance
    {
        private readonly Complex[,] _spectrum;
        public IReadOnlyList<string> Pins { get; }
        public string Reference { get; }
        public double Hertz { get; }
        public double MaximumHermitianResidual { get; }
        public double MaximumDiagonalImaginary { get; }
        public IcCircuitNoiseCovariance(IcCircuitGraph graph,string reference,double hertz,IReadOnlyDictionary<string,double> noiselessShuntOhms)
        {
            if(graph==null||!graph.Pins.Contains(reference)||noiselessShuntOhms==null) throw new ArgumentException("Actual graph, explicit reference and explicit noiseless loading required.");
            var pins=graph.Pins.Where(p=>p!=reference).ToArray();
            if(noiselessShuntOhms.Keys.Any(p=>!pins.Contains(p))||noiselessShuntOhms.Values.Any(r=>!double.IsFinite(r)||r<=0||r>1e15)) throw new ArgumentException("Bounded positive loads on exact nonreference pins required.");
            var y=new IcCircuitAdmittance(graph,hertz);
            var matrix=new Complex[pins.Length,pins.Length];
            for(int i=0;i<pins.Length;i++)
            {
                for(int j=0;j<pins.Length;j++) matrix[i,j]=y.Entry(pins[i],pins[j]);
                if(noiselessShuntOhms.TryGetValue(pins[i],out double r)) matrix[i,i]+=1/r;
            }
            _spectrum=new Complex[pins.Length,pins.Length];
            foreach(var resistor in graph.Elements.Where(e=>e.Kind==IcCircuitElementKind.Resistor))
            {
                var rhs=new Complex[pins.Length];
                int from=Array.IndexOf(pins,resistor.From),to=Array.IndexOf(pins,resistor.To);
                if(from>=0) rhs[from]+=Complex.One;
                if(to>=0) rhs[to]-=Complex.One;
                var response=IcCircuitLinearAlgebra.Solve(matrix,rhs);
                double density=4*1.380649e-23*graph.Kelvin/resistor.Coefficient;
                for(int row=0;row<pins.Length;row++)
                    for(int column=0;column<pins.Length;column++) _spectrum[row,column]+=density*response[row]*Complex.Conjugate(response[column]);
            }
            double hermitian=0,imaginary=0;
            for(int row=0;row<pins.Length;row++)
            {
                imaginary=Math.Max(imaginary,Math.Abs(_spectrum[row,row].Imaginary));
                for(int column=0;column<pins.Length;column++) hermitian=Math.Max(hermitian,Complex.Abs(_spectrum[row,column]-Complex.Conjugate(_spectrum[column,row])));
            }
            Pins=Array.AsReadOnly(pins);
            Reference=reference;
            Hertz=hertz;
            MaximumHermitianResidual=hermitian;
            MaximumDiagonalImaginary=imaginary;
        }
        private int Index(string pin)
        {
            for(int index=0;index<Pins.Count;index++) if(Pins[index]==pin) return index;
            throw new ArgumentException("Exact nonreference noise-spectrum pin required.");
        }
        public Complex Entry(string row,string column) => _spectrum[Index(row),Index(column)];
        public double CoherenceSquared(string first,string second)
        {
            int a=Index(first),b=Index(second);
            double denominator=_spectrum[a,a].Real*_spectrum[b,b].Real;
            if(denominator<=0) throw new ArgumentException("Noise coherence is undefined at zero/nonpositive autospectrum.");
            return _spectrum[a,b].Magnitude*_spectrum[a,b].Magnitude/denominator;
        }
        public double DifferentialDensity(string positive,string negative)
        {
            int a=Index(positive),b=Index(negative);
            double value=(_spectrum[a,a]+_spectrum[b,b]-_spectrum[a,b]-_spectrum[b,a]).Real;
            double scale=Math.Max(_spectrum[a,a].Real,_spectrum[b,b].Real);
            if(value< -1e-12*scale) throw new ArgumentException("Materially negative differential noise density refused.");
            return Math.Max(0,value);
        }
        public double WeightedDensity(IReadOnlyDictionary<string,Complex> weights)
        {
            if(weights==null||weights.Keys.Any(p=>!Pins.Contains(p))||weights.Values.Any(p=>!double.IsFinite(p.Real)||!double.IsFinite(p.Imaginary))) throw new ArgumentException("Finite explicit linear noise-combination weights required.");
            Complex total=Complex.Zero;
            foreach(var a in weights)
                foreach(var b in weights) total+=a.Value*Entry(a.Key,b.Key)*Complex.Conjugate(b.Value);
            if(total.Real<0||Math.Abs(total.Imaginary)>1e-12*Math.Max(1e-300,Math.Abs(total.Real))) throw new ArgumentException("Nonphysical weighted spectral result refused.");
            return total.Real;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate correlated multi-pin resistor-noise spectrum\n");
            text.AppendLine("Reference "+Reference+"; frequency "+N(Hertz)+" Hz; Hermitian residual "+N(MaximumHermitianResidual)+" V^2/Hz; diagonal imaginary residual "+N(MaximumDiagonalImaginary));
            foreach(string pin in Pins) text.AppendLine(pin+" autospectrum "+N(Entry(pin,pin).Real)+" V^2/Hz");
            text.AppendLine("Convention S_ab = E[V_a*conj(V_b)] per positive-Hz bandwidth. Each uncorrelated resistor Norton generator drives every retained pin, so output noises are correlated even though generators are independent. Differential noise includes both cross terms; summing two autospectra alone is generally wrong. The covariance is a sum of positive semidefinite outer products, not an independently measured cross-spectrum. Equivalent-resistance, fixed-die-temperature and noiseless-external-load limitations apply. Rectifier/active physical shot or flicker spectra and digital switching are absent. No noise is injected into the accepted solver trajectory.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("row_pin,column_pin,real_V2_per_Hz,imaginary_V2_per_Hz\n");
            foreach(string row in Pins)
                foreach(string column in Pins)
                {
                    Complex value=Entry(row,column);
                    text.AppendLine(string.Join(",",row,column,N(value.Real),N(value.Imaginary)));
                }
            return text.ToString();
        }
    }
}
