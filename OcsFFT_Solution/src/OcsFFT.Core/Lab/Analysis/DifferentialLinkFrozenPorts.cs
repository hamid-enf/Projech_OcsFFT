using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkFrozenPortRow
    {
        public string Pin { get; }
        public Complex Volts { get; }
        public Complex AmpsInto { get; }
        public Complex AbsorbedPower => .5*Volts*Complex.Conjugate(AmpsInto);
        internal DifferentialLinkFrozenPortRow(string pin,Complex volts,Complex amps)
        {
            Pin=pin;
            Volts=volts;
            AmpsInto=amps;
        }
    }
    public sealed class DifferentialLinkFrozenPorts
    {
        private readonly Complex[,] _matrix;
        public string Component { get; }
        public int Endpoint { get; }
        public double Frequency { get; }
        public double MaximumRowSum { get; }
        public double MaximumColumnSum { get; }
        public double MaximumReciprocityResidual { get; }
        public IReadOnlyList<string> Pins => DifferentialLinkModel.Pins;
        public DifferentialLinkFrozenPorts(PhysicalAssemblyRun run,string component,int endpoint,double frequency)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Accepted actual link interval required for a separately frozen port law.");
            if(!double.IsFinite(frequency)||frequency<=0||frequency>1e10) throw new ArgumentException("Explicit finite positive frozen-port frequency <= 10 GHz required; this is not frequency qualification.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.DifferentialLink??throw new ArgumentException("Actual independent differential link required.");
            var receipt=new DifferentialLinkInterval(run,component,endpoint);
            Component=component;
            Endpoint=endpoint;
            Frequency=frequency;
            _matrix=new Complex[Pins.Count,Pins.Count];
            int Index(string pin)
            {
                for(int i=0;i<Pins.Count;i++) if(Pins[i]==pin) return i;
                throw new ArgumentException("Existing exact link port required.");
            }
            void Pair(string from,string to,Complex admittance)
            {
                int a=Index(from),b=Index(to);
                _matrix[a,a]+=admittance;
                _matrix[b,b]+=admittance;
                _matrix[a,b]-=admittance;
                _matrix[b,a]-=admittance;
            }
            foreach(var path in receipt.Paths) Pair(path.From,path.To,new Complex(path.Siemens,0));
            foreach(string pin in Pins.Where(p=>p!="VDD"&&p!="VSS")) Pair(pin,"VSS",new Complex(0,2*Math.PI*frequency*model.V("pinFarads")));
            Pair("A","B",new Complex(0,2*Math.PI*frequency*model.V("busDifferentialFarads")));
            double row=0,column=0,reciprocal=0;
            for(int i=0;i<Pins.Count;i++)
            {
                Complex rowSum=Complex.Zero,columnSum=Complex.Zero;
                for(int j=0;j<Pins.Count;j++)
                {
                    rowSum+=_matrix[i,j];
                    columnSum+=_matrix[j,i];
                    reciprocal=Math.Max(reciprocal,Complex.Abs(_matrix[i,j]-_matrix[j,i]));
                }
                row=Math.Max(row,Complex.Abs(rowSum));
                column=Math.Max(column,Complex.Abs(columnSum));
            }
            MaximumRowSum=row;
            MaximumColumnSum=column;
            MaximumReciprocityResidual=reciprocal;
        }
        public Complex Entry(string responsePin,string excitationPin)
        {
            int row=-1,column=-1;
            for(int i=0;i<Pins.Count;i++)
            {
                if(Pins[i]==responsePin) row=i;
                if(Pins[i]==excitationPin) column=i;
            }
            if(row<0||column<0) throw new ArgumentException("Exact existing response and excitation port identities required.");
            return _matrix[row,column];
        }
        public IReadOnlyList<DifferentialLinkFrozenPortRow> Excite(IReadOnlyDictionary<string,Complex> peakVolts)
        {
            if(peakVolts==null||peakVolts.Count!=Pins.Count||Pins.Any(p=>!peakVolts.ContainsKey(p))) throw new ArgumentException("Complete all-eight-port complex PEAK voltage inventory required; missing ports are not silently grounded.");
            foreach(var value in peakVolts.Values)
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite actual separate frozen-port phasors required.");
            var rows=new List<DifferentialLinkFrozenPortRow>();
            for(int i=0;i<Pins.Count;i++)
            {
                Complex amps=Complex.Zero;
                for(int j=0;j<Pins.Count;j++) amps+=_matrix[i,j]*peakVolts[Pins[j]];
                rows.Add(new DifferentialLinkFrozenPortRow(Pins[i],peakVolts[Pins[i]],amps));
            }
            return rows.AsReadOnly();
        }
        public IReadOnlyDictionary<string,Complex> DifferentialExcitation(double peak)
        {
            if(!double.IsFinite(peak)||peak<=0) throw new ArgumentException("Explicit positive differential peak voltage required.");
            var voltages=Pins.ToDictionary(p=>p,p=>Complex.Zero,StringComparer.Ordinal);
            voltages["A"]=new Complex(peak*.5,0);
            voltages["B"]=new Complex(-peak*.5,0);
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(voltages);
        }
        public string Describe(IReadOnlyDictionary<string,Complex> peakVolts)
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var rows=Excite(peakVolts);
            Complex current=rows.Aggregate(Complex.Zero,(sum,p)=>sum+p.AmpsInto);
            Complex power=rows.Aggregate(Complex.Zero,(sum,p)=>sum+p.AbsorbedPower);
            var text=new StringBuilder(Component+" SEPARATE frozen electrical port admittance at retained endpoint #"+Endpoint+"\n");
            text.AppendLine("Explicit frequency "+N(Frequency)+" Hz; peak phasors, average complex power = 0.5*V*conj(I)");
            foreach(var row in rows)
                text.AppendLine(row.Pin+" | V "+N(row.Volts.Real)+" + j"+N(row.Volts.Imaginary)+" | I into "+N(row.AmpsInto.Real)+" + j"+N(row.AmpsInto.Imaginary)+" A | P+jQ "+N(row.AbsorbedPower.Real)+" + j"+N(row.AbsorbedPower.Imaginary));
            text.AppendLine("Port current sum "+N(current.Real)+" + j"+N(current.Imaginary)+" A; absorbed power "+N(power.Real)+" W; reactive power "+N(power.Imaginary)+" var");
            text.AppendLine("Matrix max row/column sums "+N(MaximumRowSum)+" / "+N(MaximumColumnSum)+" S; reciprocity residual "+N(MaximumReciprocityResidual)+" S");
            text.AppendLine("Every finite resistor and internal pin/differential capacitor is included with interval-used gate/bit and actual endpoint conduction weight/temperature FROZEN. The constant bias current has zero incremental admittance. Driver weight, receiver decisions/delays, temperature, source programs and external wiring do NOT respond in this calculation. Thus this is a passive reciprocal local frozen network, not the live transceiver transfer function, power-supply rejection, protocol bandwidth, stability, cable impedance or manufacturer AC qualification. Phasors are a separate mathematical excitation, never imported as transient evidence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("response_pin,excitation_pin,frequency_Hz,real_S,imaginary_S\n");
            for(int i=0;i<Pins.Count;i++)
                for(int j=0;j<Pins.Count;j++)
                    text.AppendLine(string.Join(",",Pins[i],Pins[j],N(Frequency),N(_matrix[i,j].Real),N(_matrix[i,j].Imaginary)));
            return text.ToString();
        }
    }
}
