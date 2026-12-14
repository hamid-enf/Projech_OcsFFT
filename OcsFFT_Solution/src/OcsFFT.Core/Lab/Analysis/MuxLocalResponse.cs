using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxPhasor
    {
        public string Pin { get; }
        public Complex PeakVolts { get; }
        public Complex AmpsInto { get; }
        public Complex ComplexPower => .5*PeakVolts*Complex.Conjugate(AmpsInto);
        internal MuxPhasor(string pin,Complex volts,Complex amps)
        {
            Pin=pin;
            PeakVolts=volts;
            AmpsInto=amps;
        }
    }
    public sealed class MuxLocalResponse
    {
        private readonly Complex[,] _matrix;
        public string Component { get; }
        public int Endpoint { get; }
        public double Hertz { get; }
        public double MaximumRowSum { get; }
        public double MaximumColumnSum { get; }
        public double MaximumNonreciprocity { get; }
        public IReadOnlyList<string> Pins => AnalogMultiplexerModel.Pins;
        public MuxLocalResponse(PhysicalAssemblyRun run,string component,int endpoint,double hertz)
        {
            if(!double.IsFinite(hertz)||hertz<=0||hertz>1e10) throw new ArgumentException("Explicit bounded positive separate response frequency required.");
            var receipt=new MuxInterval(run,component,endpoint);
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.Multiplexer;
            Component=component;
            Endpoint=endpoint;
            Hertz=hertz;
            var law=receipt.Reconstructed;
            double Bias(string pin) => run.Samples[endpoint].NodeVolts[part.Node(pin)]-run.Samples[endpoint].NodeVolts[part.Node("VSS")];
            _matrix=new Complex[Pins.Count,Pins.Count];
            int Index(string pin)
            {
                for(int i=0;i<Pins.Count;i++) if(Pins[i]==pin) return i;
                throw new ArgumentException("Exact existing mux response pin required.");
            }
            Complex s=new Complex(0,2*Math.PI*hertz);
            for(int column=0;column<Pins.Count;column++)
            {
                var volts=new Complex[Pins.Count];
                var amps=new Complex[Pins.Count];
                volts[column]=Complex.One;
                Complex V(string pin) => volts[Index(pin)];
                void Pair(string a,string b,Complex current)
                {
                    amps[Index(a)]+=current;
                    amps[Index(b)]-=current;
                }
                Complex supply=V("VDD"),reference=V("VSS"),common=V("COM");
                for(int channel=0;channel<4;channel++)
                {
                    string signal="X"+channel;
                    double gh=1/m.V(law.Selected==channel?"gateOnOhms":"gateOffOhms"),gl=1/m.V(law.Selected==channel?"gateOffOhms":"gateOnOhms");
                    Complex denominator=gh+gl+s*(m.V("gateFarads")+2*m.V("feedthroughFarads"));
                    Complex gate=(gh*supply+(gl+s*m.V("gateFarads"))*reference+s*m.V("feedthroughFarads")*(common+V(signal)))/denominator;
                    Complex high=gh*(supply-gate),low=gl*(gate-reference),baseAmps=s*m.V("gateFarads")*(gate-reference);
                    Complex commonAmps=s*m.V("feedthroughFarads")*(gate-common),signalAmps=s*m.V("feedthroughFarads")*(gate-V(signal));
                    amps[Index("VDD")]+=high;
                    amps[Index("VSS")]-=low+baseAmps;
                    amps[Index("COM")]-=commonAmps;
                    amps[Index(signal)]-=signalAmps;
                    double actualGate=law.GateVolts[channel];
                    if(Math.Abs(actualGate-m.V("gateFull"))<1e-10) throw new ArgumentException("Actual gate sits at full-conduction piecewise derivative corner; a unique local response is not invented.");
                    double derivative=actualGate>m.V("gateThreshold")&&actualGate<m.V("gateFull")?2*m.Weight(actualGate)/((m.V("gateFull")-m.V("gateThreshold"))*m.ChannelResistance(law.Kelvin)):0;
                    Complex channelAmps=law.ChannelSiemens[channel]*(common-V(signal))+derivative*(Bias("COM")-Bias(signal))*(gate-reference);
                    Pair("COM",signal,channelAmps);
                }
                foreach(string pin in Pins.Where(p=>p!="VDD"&&p!="VSS"))
                {
                    bool logic=pin=="EN"||pin=="S0"||pin=="S1";
                    Complex admittance=1/m.V(logic?"logicLeakOhms":"signalLeakOhms")+s*m.V("pinFarads");
                    Pair(pin,"VSS",admittance*(V(pin)-reference));
                }
                Pair("VDD","VSS",(supply-reference)/m.V("supplyLeakOhms"));
                for(int row=0;row<Pins.Count;row++) _matrix[row,column]=amps[row];
            }
            double rowSum=0,columnSum=0,nonreciprocity=0;
            for(int i=0;i<Pins.Count;i++)
            {
                Complex rows=Complex.Zero,columns=Complex.Zero;
                for(int j=0;j<Pins.Count;j++)
                {
                    rows+=_matrix[i,j];
                    columns+=_matrix[j,i];
                    nonreciprocity=Math.Max(nonreciprocity,Complex.Abs(_matrix[i,j]-_matrix[j,i]));
                }
                rowSum=Math.Max(rowSum,Complex.Abs(rows));
                columnSum=Math.Max(columnSum,Complex.Abs(columns));
            }
            MaximumRowSum=rowSum;
            MaximumColumnSum=columnSum;
            MaximumNonreciprocity=nonreciprocity;
        }
        public Complex Entry(string response,string excitation)
        {
            int i=-1,j=-1;
            for(int k=0;k<Pins.Count;k++)
            {
                if(Pins[k]==response) i=k;
                if(Pins[k]==excitation) j=k;
            }
            if(i<0||j<0) throw new ArgumentException("Exact existing response/excitation terminal required.");
            return _matrix[i,j];
        }
        public IReadOnlyList<MuxPhasor> Excite(IReadOnlyDictionary<string,Complex> peakVolts)
        {
            if(peakVolts==null||peakVolts.Count!=Pins.Count||Pins.Any(p=>!peakVolts.ContainsKey(p))) throw new ArgumentException("Complete ten-port peak voltage inventory required; missing ports are not silently grounded.");
            foreach(var value in peakVolts.Values)
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite explicit peak phasors required.");
            var rows=new List<MuxPhasor>();
            for(int i=0;i<Pins.Count;i++)
            {
                Complex amps=Complex.Zero;
                for(int j=0;j<Pins.Count;j++) amps+=_matrix[i,j]*peakVolts[Pins[j]];
                rows.Add(new MuxPhasor(Pins[i],peakVolts[Pins[i]],amps));
            }
            return rows.AsReadOnly();
        }
        public string Describe(IReadOnlyDictionary<string,Complex> peakVolts)
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" SEPARATE local gate-charge ten-port response\n");
            text.AppendLine("Actual coefficient origin endpoint #"+Endpoint+"; frequency "+N(Hertz)+" Hz; die temperature and sampled command fixed");
            foreach(var row in Excite(peakVolts)) text.AppendLine(row.Pin+" | peak V "+N(row.PeakVolts.Real)+" + j"+N(row.PeakVolts.Imaginary)+" | into A "+N(row.AmpsInto.Real)+" + j"+N(row.AmpsInto.Imaginary));
            text.AppendLine("Matrix row/column sums "+N(MaximumRowSum)+" / "+N(MaximumColumnSum)+" S; nonreciprocity "+N(MaximumNonreciprocity)+" S");
            text.AppendLine("All four internal gate phasors are analytically eliminated through their actual finite rail R and gate/base/feedthrough C. Signal-dependent channel-current derivative includes actual COM-X bias and gate response. External pin leakage/C remains explicit. Bias current has zero incremental derivative. Command/thermal feedback do not respond here. A transient coefficient origin need not be equilibrium; this is not live switching transfer, FFT, settled insertion loss, bandwidth, stability or manufacturer crosstalk qualification. Incremental modulation can draw from actual DC bias; passivity/reciprocity is not automatically assumed. Peak phasors use 0.5*V*conj(I) for separate incremental complex power.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("response_pin,excitation_pin,hertz,real_S,imaginary_S\n");
            for(int i=0;i<Pins.Count;i++)
                for(int j=0;j<Pins.Count;j++) text.AppendLine(string.Join(",",Pins[i],Pins[j],N(Hertz),N(_matrix[i,j].Real),N(_matrix[i,j].Imaginary)));
            return text.ToString();
        }
    }
}
