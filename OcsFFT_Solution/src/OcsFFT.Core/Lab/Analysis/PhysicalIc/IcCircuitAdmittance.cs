using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitAdmittance
    {
        private readonly Complex[,] _matrix;
        public IReadOnlyList<string> Pins { get; }
        public double Hertz { get; }
        public double MaximumKclColumnSum { get; }
        public double MaximumGaugeRowSum { get; }
        public double MaximumNonreciprocity { get; }
        public IcCircuitAdmittance(IcCircuitGraph graph,double hertz)
        {
            if(graph==null||!double.IsFinite(hertz)||hertz<0||hertz>1e10) throw new ArgumentException("Actual circuit graph and finite bounded separate response frequency required.");
            Pins=graph.Pins;
            Hertz=hertz;
            _matrix=new Complex[Pins.Count,Pins.Count];
            foreach(var element in graph.Elements)
            {
                Complex y=element.Kind switch {
                    IcCircuitElementKind.Resistor=>new Complex(1/element.Coefficient,0),
                    IcCircuitElementKind.Capacitor=>new Complex(0,2*Math.PI*hertz*element.Coefficient),
                    IcCircuitElementKind.BiasCurrent=>Complex.Zero,
                    _=>throw new ArgumentException("Known explicit equivalent-circuit element required.")
                };
                int from=Index(element.From),to=Index(element.To);
                _matrix[from,from]+=y;
                _matrix[to,to]+=y;
                _matrix[from,to]-=y;
                _matrix[to,from]-=y;
            }
            double rowSum=0,columnSum=0,nonreciprocal=0;
            for(int row=0;row<Pins.Count;row++)
            {
                Complex rows=Complex.Zero,columns=Complex.Zero;
                for(int column=0;column<Pins.Count;column++)
                {
                    rows+=_matrix[row,column];
                    columns+=_matrix[column,row];
                    nonreciprocal=Math.Max(nonreciprocal,Complex.Abs(_matrix[row,column]-_matrix[column,row]));
                }
                rowSum=Math.Max(rowSum,Complex.Abs(rows));
                columnSum=Math.Max(columnSum,Complex.Abs(columns));
            }
            MaximumKclColumnSum=columnSum;
            MaximumGaugeRowSum=rowSum;
            MaximumNonreciprocity=nonreciprocal;
        }
        public int Index(string pin)
        {
            for(int index=0;index<Pins.Count;index++) if(Pins[index]==pin) return index;
            throw new ArgumentException("Exact retained circuit terminal required: "+pin);
        }
        public Complex Entry(string response,string excitation) => _matrix[Index(response),Index(excitation)];
        public Complex[,] CopyMatrix() => (Complex[,])_matrix.Clone();
        public IReadOnlyDictionary<string,Complex> Currents(IReadOnlyDictionary<string,Complex> volts)
        {
            if(volts==null||volts.Count!=Pins.Count||Pins.Any(p=>!volts.ContainsKey(p))) throw new ArgumentException("Complete explicit peak-voltage inventory required, including VSS.");
            var v=Pins.Select(p=>volts[p]).ToArray();
            if(v.Any(p=>!double.IsFinite(p.Real)||!double.IsFinite(p.Imaginary))) throw new ArgumentException("Finite explicit peak phasors required.");
            var i=IcCircuitLinearAlgebra.Multiply(_matrix,v);
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(Pins.Select((pin,index)=>(pin,index)).ToDictionary(p=>p.pin,p=>i[p.index],StringComparer.Ordinal));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate frozen-COEFFICIENT physical IC branch admittance\n");
            text.AppendLine("Frequency "+N(Hertz)+" Hz; all "+Pins.Count+" terminals including VSS retained");
            text.AppendLine("Maximum row/column sum "+N(MaximumGaugeRowSum)+" / "+N(MaximumKclColumnSum)+" S; nonreciprocity "+N(MaximumNonreciprocity)+" S");
            text.AppendLine("Every actual reconstructed resistor is frozen at its endpoint equivalent resistance. Capacitors contribute j*omega*C. Bias-current incremental derivative is zero. This is a deliberately passive reciprocal frozen-coefficient network, NOT the differential Jacobian of nonlinear rectifiers or electrothermal response, and NOT a switching transfer or logic gain. A rectifier equivalent resistance differs from its differential slope; use GeneralIcFrozenResponse for the declared nonlinear/electrothermal derivative. No source/load termination is implicit. Singular common-mode gauge is expected until an explicit reference is specified.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("response_pin,excitation_pin,hertz,real_S,imaginary_S\n");
            foreach(string response in Pins)
                foreach(string excitation in Pins)
                {
                    var entry=Entry(response,excitation);
                    text.AppendLine(string.Join(",",response,excitation,N(Hertz),N(entry.Real),N(entry.Imaginary)));
                }
            return text.ToString();
        }
    }
}
