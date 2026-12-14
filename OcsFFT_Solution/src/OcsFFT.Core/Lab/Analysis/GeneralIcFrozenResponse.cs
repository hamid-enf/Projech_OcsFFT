using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcLocalTermination
    {
        public string Pin { get; }
        public double? Ohms { get; }
        public Complex Source { get; }
        public bool IsOpen => !Ohms.HasValue;
        public GeneralIcLocalTermination(string pin,double? ohms,Complex source)
        {
            if(string.IsNullOrWhiteSpace(pin)||!double.IsFinite(source.Real)||!double.IsFinite(source.Imaginary)) throw new ArgumentException("Explicit actual pin identity and finite local peak-phasor source required.");
            if(ohms.HasValue&&(!double.IsFinite(ohms.Value)||ohms.Value<.001||ohms.Value>1e15)) throw new ArgumentException("Explicit finite positive local Thevenin resistance or open termination required.");
            if(!ohms.HasValue&&source!=Complex.Zero) throw new ArgumentException("An open pin cannot carry a hidden prescribed phasor source.");
            Pin=pin;
            Ohms=ohms;
            Source=source;
        }
    }
    public sealed class GeneralIcFrozenResponse
    {
        public string Component { get; }
        public double ActualSeconds { get; }
        public double Hertz { get; }
        public int FrozenDrivenWord { get; }
        public bool FrozenEnabled { get; }
        public IReadOnlyList<string> Pins { get; }
        public IReadOnlyList<GeneralIcLocalTermination> Terminations { get; }
        public IReadOnlyDictionary<string,Complex> Volts { get; }
        public IReadOnlyDictionary<string,Complex> IntoDeviceAmps { get; }
        public Complex JunctionKelvin { get; }
        public Complex AmbientKelvin { get; }
        public double MaximumElectricalResidual { get; }
        public double ThermalResidual { get; }
        private readonly Complex[,] _frozenThermalY;
        private readonly Complex[,] _fullY;
        public GeneralIcFrozenResponse(PhysicalAssemblyRun run,string component,int index,double hertz,IEnumerable<GeneralIcLocalTermination> terminations,Complex ambient)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted general IC operating endpoint required for a separate local frozen response.");
            if(!double.IsFinite(hertz)||hertz<0||hertz>1e9||!double.IsFinite(ambient.Real)||!double.IsFinite(ambient.Imaginary)) throw new ArgumentException("Finite bounded local frequency and ambient phasor required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual retained general IC required.");
            var point=new GeneralIcInterval(run,component,index);
            var pins=model.Pins.Where(p=>p!="VSS").ToArray();
            var terms=terminations?.ToArray()??throw new ArgumentNullException(nameof(terminations));
            if(terms.Length!=pins.Length||terms.Any(p=>p==null)||terms.Select(p=>p.Pin).Distinct(StringComparer.Ordinal).Count()!=pins.Length||pins.Any(pin=>!terms.Any(t=>t.Pin==pin))) throw new ArgumentException("Every actual non-VSS pin needs an explicit unique open or finite local Thevenin termination.");
            int count=pins.Length;
            var matrix=new Complex[count+1,count+1];
            var rhs=new Complex[count+1];
            var y=new Complex[count,count];
            var temperatureCurrent=new Complex[count];
            var heatVoltage=new Complex[count];
            double heatTemperature=0;
            int Pin(string name) => name=="VSS"?-1:Array.IndexOf(pins,name);
            foreach(var branch in point.Branches)
            {
                int a=Pin(branch.From),b=Pin(branch.To);
                double g=1/branch.Ohms;
                bool powerDerivative=PowerTransferBranches.LocalDerivatives(model,point,branch,out double powerG,out double powerTemperature);
                if(powerDerivative) g=powerG;
                if(a>=0) y[a,a]+=g;
                if(b>=0) y[b,b]+=g;
                if(a>=0&&b>=0) {y[a,b]-=g;y[b,a]-=g;}
                double dg=0;
                bool activeAnalog=model.IsAnalog&&point.IntervalEnabled&&(model.Function==GeneralIcFunction.BilateralSwitch?(point.DrivenWord&1)!=0&&branch.Name=="channel.A-B":(point.DrivenWord&4)!=0&&branch.Name=="channel.COM-X"+(point.DrivenWord&3));
                if(activeAnalog)
                {
                    double factor=1+model.V("switchAlpha")*(point.Kelvin-model.V("referenceKelvin"));
                    dg= -model.V("switchAlpha")/(model.V("switchOhms")*factor*factor);
                }
                double dCurrent=powerDerivative?powerTemperature:dg*branch.Voltage;
                double heatSlope=powerDerivative?branch.Amps+g*branch.Voltage:2*g*branch.Voltage;
                if(a>=0) {temperatureCurrent[a]+=dCurrent;heatVoltage[a]+=heatSlope;}
                if(b>=0) {temperatureCurrent[b]-=dCurrent;heatVoltage[b]-=heatSlope;}
                heatTemperature+=powerDerivative?branch.Voltage*dCurrent:dg*branch.Voltage*branch.Voltage;
            }
            heatVoltage[Pin("VDD")]+=point.IdleAmps;
            Complex s=new Complex(0,2*Math.PI*hertz);
            for(int row=0;row<count;row++)
            {
                if(pins[row]!="VDD") y[row,row]+=s*model.V("pinCapacitance");
                for(int col=0;col<count;col++) matrix[row,col]=y[row,col];
                matrix[row,count]=temperatureCurrent[row];
                matrix[count,row]= -heatVoltage[row];
                var termination=terms.Single(t=>t.Pin==pins[row]);
                if(termination.Ohms.HasValue)
                {
                    double conductance=1/termination.Ohms.Value;
                    matrix[row,row]+=conductance;
                    rhs[row]+=conductance*termination.Source;
                }
            }
            Complex denominator=s*model.V("thermalCapacity")+model.V("ambientConductance")-heatTemperature;
            if(denominator.Magnitude<1e-20) throw new ArgumentException("Frozen local thermal elimination is singular; no finite electrothermal port admittance is fabricated.");
            matrix[count,count]=denominator;
            rhs[count]=model.V("ambientConductance")*ambient;
            var solved=InstrumentationComplexSystem.Solve(matrix,rhs);
            var voltage=new Dictionary<string,Complex>(StringComparer.Ordinal);
            var current=new Dictionary<string,Complex>(StringComparer.Ordinal);
            double electricalResidual=0;
            for(int row=0;row<count;row++)
            {
                voltage.Add(pins[row],solved[row]);
                Complex amps=temperatureCurrent[row]*solved[count];
                for(int col=0;col<count;col++) amps+=y[row,col]*solved[col];
                current.Add(pins[row],amps);
                var termination=terms.Single(t=>t.Pin==pins[row]);
                Complex sourceCurrent=termination.Ohms.HasValue?(solved[row]-termination.Source)/termination.Ohms.Value:Complex.Zero;
                electricalResidual=Math.Max(electricalResidual,(amps+sourceCurrent).Magnitude);
            }
            Complex thermalResidual=denominator*solved[count]-rhs[count];
            for(int row=0;row<count;row++) thermalResidual-=heatVoltage[row]*solved[row];
            _frozenThermalY=y;
            _fullY=new Complex[count,count];
            for(int row=0;row<count;row++)
                for(int col=0;col<count;col++) _fullY[row,col]=y[row,col]+temperatureCurrent[row]*heatVoltage[col]/denominator;
            Component=component;
            ActualSeconds=point.End;
            Hertz=hertz;
            FrozenDrivenWord=point.DrivenWord;
            FrozenEnabled=point.IntervalEnabled;
            Pins=Array.AsReadOnly(pins);
            Terminations=Array.AsReadOnly(terms);
            Volts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(voltage);
            IntoDeviceAmps=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(current);
            JunctionKelvin=solved[count];
            AmbientKelvin=ambient;
            MaximumElectricalResidual=electricalResidual;
            ThermalResidual=thermalResidual.Magnitude;
        }
        public Complex Admittance(string receiving,string driven,bool electrothermal)
        {
            int row=Array.IndexOf(Pins.ToArray(),receiving),column=Array.IndexOf(Pins.ToArray(),driven);
            if(row<0||column<0) throw new ArgumentException("Existing actual non-VSS local port required.");
            return electrothermal?_fullY[row,column]:_frozenThermalY[row,column];
        }
        public string Describe()
        {
            var text=new StringBuilder("Separate LOCAL frozen-digital general IC electrothermal response / "+Component+"\n");
            string N(double value) => InstrumentationComplexSystem.Number(value);
            text.AppendLine("Actual endpoint = "+N(ActualSeconds)+" s; local frequency = "+N(Hertz)+" Hz; frozen interval word = "+FrozenDrivenWord+"; interval enabled = "+FrozenEnabled);
            text.AppendLine("Local VSS is the explicit AC reference. Every other actual pin has its own explicit finite Thevenin or open termination.");
            foreach(string pin in Pins)
            {
                var termination=Terminations.Single(p=>p.Pin==pin);
                text.AppendLine(pin+": local source "+InstrumentationComplexSystem.Format(termination.Source)+" V through "+(termination.IsOpen?"open":N(termination.Ohms.Value)+" ohm"));
                text.AppendLine("  local pin voltage = "+InstrumentationComplexSystem.Format(Volts[pin])+" V; into-device current = "+InstrumentationComplexSystem.Format(IntoDeviceAmps[pin])+" A");
            }
            text.AppendLine("Local junction / prescribed ambient = "+InstrumentationComplexSystem.Format(JunctionKelvin)+" / "+InstrumentationComplexSystem.Format(AmbientKelvin)+" K");
            text.AppendLine("Maximum local KCL residual = "+N(MaximumElectricalResidual)+" A; local heat residual = "+N(ThermalResidual)+" W");
            text.AppendLine("All accepted driven bits, selected analog channel, powered/shutdown state, timer/comparator decisions and pending event schedule are FROZEN. The response retains actual finite resistor/output paths, pin C, analog-channel R(T), junction capacity, Joule derivatives and ambient coupling. It is NOT a logic propagation transfer, timer loop oscillation spectrum, glitch/charge-injection model, measured PSRR or manufacturer bandwidth.");
            text.AppendLine("Perturbations are infinitesimal peak phasors around the selected actual operating point. Finite boundary values do not authorize crossing supply/logic/thermal support. Bias-to-small-signal electrothermal exchange is not certified by a naive AC-only power balance. MAIN topology, supplies, register contents and accepted history remain unchanged.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,actual_seconds,local_hz,inventory,receiving_pin,driven_pin,unit,real,imaginary,scope\n");
            void Row(string inventory,string receiver,string driver,string unit,Complex value)
                => text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),InstrumentationComplexSystem.Number(ActualSeconds),InstrumentationComplexSystem.Number(Hertz),inventory,receiver,driver,unit,InstrumentationComplexSystem.Number(value.Real),InstrumentationComplexSystem.Number(value.Imaginary),"LOCAL_FROZEN_DIGITAL_NOT_MAIN_REWIRING"}));
            foreach(string pin in Pins)
            {
                Row("solved-local-voltage",pin,"explicit-terminations","V",Volts[pin]);
                Row("solved-into-device-current",pin,"explicit-terminations","A",IntoDeviceAmps[pin]);
                foreach(string input in Pins)
                {
                    Row("isothermal-Y",pin,input,"S",Admittance(pin,input,false));
                    Row("electrothermal-Y",pin,input,"S",Admittance(pin,input,true));
                }
            }
            Row("solved-local-temperature","junction","explicit-terminations-and-ambient","K",JunctionKelvin);
            return text.ToString();
        }
    }
}
