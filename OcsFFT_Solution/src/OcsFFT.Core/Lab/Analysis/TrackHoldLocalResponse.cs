using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldLocalResponse
    {
        private readonly Complex[,] _matrix;
        public IReadOnlyList<string> Pins { get; }
        public double Hertz { get; }
        public int Endpoint { get; }
        public int Command { get; }
        public double MaximumKclColumnSum { get; }
        public double MaximumGaugeRowSum { get; }
        public TrackHoldLocalResponse(PhysicalAssemblyRun run,string component,int endpoint,double hertz)
        {
            if(!double.IsFinite(hertz)||hertz<=0||hertz>1e10) throw new ArgumentException("Explicit bounded positive separate frequency required.");
            var interval=new TrackHoldInterval(run,component,endpoint);
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.TrackHold;
            var point=run.Samples[endpoint];
            double Bias(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            var law=interval.Reconstructed;
            Pins=Enf.OcsFFT.Core.Lab.IntegratedCircuits.TrackHoldModel.Pins;
            Hertz=hertz;
            Endpoint=endpoint;
            Command=law.Command;
            double supply=Bias("VDD"),hold=Bias("H"),output=Bias("OUT");
            if(Math.Abs(law.GateVolts-m.V("gateFull"))<1e-10) throw new ArgumentException("Actual gate at full-conduction derivative corner; unique local slope refused.");
            if(Command>=0&&(supply<=0||Math.Abs(hold)<1e-10||Math.Abs(hold-supply)<1e-10)) throw new ArgumentException("Buffer ratio/clipping derivative is not uniquely defined at actual rail corner.");
            double fraction=supply>0?Math.Clamp(hold/supply,0,1):0;
            double scale=Command>=0?1/m.V("outputOhms"):0;
            double gh=1/m.V(Command==1?"gateOnOhms":"gateOffOhms"),gl=1/m.V(Command==1?"gateOffOhms":"gateOnOhms");
            double dG=law.GateVolts>m.V("gateThreshold")&&law.GateVolts<m.V("gateFull")?2*m.Weight(law.GateVolts)/(m.ChannelResistance(law.Kelvin)*(m.V("gateFull")-m.V("gateThreshold"))):0;
            _matrix=new Complex[Pins.Count,Pins.Count];
            Complex s=new Complex(0,2*Math.PI*hertz);
            for(int column=0;column<Pins.Count;column++)
            {
                var volts=new Complex[Pins.Count];
                var amps=new Complex[Pins.Count];
                volts[column]=Complex.One;
                Complex V(string pin) => volts[Index(pin)];
                Complex Relative(string pin) => V(pin)-V("VSS");
                void Pair(string from,string to,Complex current)
                {
                    amps[Index(from)]+=current;
                    amps[Index(to)]-=current;
                }
                Complex denominator=gh+gl+s*(m.V("gateFarads")+2*m.V("feedthroughFarads"));
                Complex gate=(gh*Relative("VDD")+s*m.V("feedthroughFarads")*(Relative("H")+Relative("IN")))/denominator;
                Complex high=gh*(Relative("VDD")-gate);
                Pair("VDD","VSS",high);
                Pair("H","VSS",-s*m.V("feedthroughFarads")*(gate-Relative("H")));
                Pair("IN","VSS",-s*m.V("feedthroughFarads")*(gate-Relative("IN")));
                Complex channel=law.ChannelSiemens*(Relative("IN")-Relative("H"))+dG*(Bias("IN")-hold)*gate;
                Pair("IN","H",channel);
                Pair("H","VSS",s*m.V("holdFarads")*Relative("H"));
                Complex da=Relative("H")/(1+s*m.V("absorptionOhms")*m.V("absorptionFarads"));
                Pair("H","VSS",(Relative("H")-da)/m.V("absorptionOhms"));
                Complex df=Command>=0&&hold>0&&hold<supply?(Relative("H")-fraction*Relative("VDD"))/supply:Complex.Zero;
                Complex source=(1/m.V("outputOffOhms")+scale*fraction)*(Relative("VDD")-Relative("OUT"))+(supply-output)*scale*df;
                Complex sink=(1/m.V("outputOffOhms")+scale*(1-fraction))*Relative("OUT")-output*scale*df;
                Pair("VDD","OUT",source);
                Pair("OUT","VSS",sink);
                foreach(string pin in Pins.Where(p=>p!="VDD"&&p!="VSS")) Pair(pin,"VSS",(1/m.V(pin=="TRACK"?"logicLeakOhms":"signalLeakOhms")+s*m.V("pinFarads"))*Relative(pin));
                Pair("VDD","VSS",Relative("VDD")/m.V("supplyLeakOhms"));
                for(int row=0;row<Pins.Count;row++) _matrix[row,column]=amps[row];
            }
            double rowResidual=0,columnResidual=0;
            for(int row=0;row<Pins.Count;row++)
            {
                Complex rows=Complex.Zero,columns=Complex.Zero;
                for(int column=0;column<Pins.Count;column++)
                {
                    rows+=_matrix[row,column];
                    columns+=_matrix[column,row];
                }
                rowResidual=Math.Max(rowResidual,rows.Magnitude);
                columnResidual=Math.Max(columnResidual,columns.Magnitude);
            }
            MaximumGaugeRowSum=rowResidual;
            MaximumKclColumnSum=columnResidual;
        }
        private int Index(string pin)
        {
            for(int index=0;index<Pins.Count;index++) if(Pins[index]==pin) return index;
            throw new ArgumentException("Existing exact six-port pin required.");
        }
        public Complex Entry(string response,string excitation) => _matrix[Index(response),Index(excitation)];
        public IReadOnlyDictionary<string,Complex> Currents(IReadOnlyDictionary<string,Complex> peakVolts)
        {
            if(peakVolts==null||peakVolts.Count!=Pins.Count||Pins.Any(p=>!peakVolts.ContainsKey(p))||peakVolts.Values.Any(v=>!double.IsFinite(v.Real)||!double.IsFinite(v.Imaginary))) throw new ArgumentException("Complete finite explicit peak voltages including VSS required.");
            var currents=Pins.ToDictionary(p=>p,p=>Complex.Zero,StringComparer.Ordinal);
            foreach(string response in Pins)
                foreach(string excitation in Pins) currents[response]+=Entry(response,excitation)*peakVolts[excitation];
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(currents);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate frozen-command/temperature six-port differential track/hold response\n");
            text.AppendLine("Actual coefficient origin #"+Endpoint+"; used command "+Command+"; frequency "+N(Hertz)+" Hz");
            text.AppendLine("Maximum all-terminal KCL/gauge matrix residual "+N(MaximumKclColumnSum)+" / "+N(MaximumGaugeRowSum)+" S");
            text.AppendLine("Internal sampling-gate and dielectric R-C phasors are analytically eliminated, while H hold C and actual pin C remain explicit. Sampling current includes actual bias IN-H times gate-dependent conductance derivative. Powered output rail currents include the actual H/VDD ratio derivative within its unclipped branch. Thus the matrix need not be reciprocal/passive: bias supply can provide incremental power. Actual TRACK command and die temperature do not respond here. A transient origin need not be equilibrium. This is not sampled-data acquisition bandwidth, noise, aperture jitter, FFT, measured precision or manufacturer hold transfer. Clipping derivative corners are refused rather than assigned invented slopes. No local phasor result enters accepted transient energy ledgers.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("response_pin,excitation_pin,hertz,real_S,imaginary_S\n");
            foreach(string response in Pins)
                foreach(string excitation in Pins)
                {
                    Complex y=Entry(response,excitation);
                    text.AppendLine(string.Join(",",response,excitation,N(Hertz),N(y.Real),N(y.Imaginary)));
                }
            return text.ToString();
        }
    }
}
