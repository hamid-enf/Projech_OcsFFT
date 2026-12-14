using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationLocalTermination
    {
        public string Pin { get; }
        public double? Ohms { get; }
        public Complex OpenCircuitVolts { get; }
        public bool IsOpen => !Ohms.HasValue;
        public InstrumentationLocalTermination(string pin,double? ohms,Complex openCircuitVolts)
        {
            if(!InstrumentationPortMatrix.SignalPins.Contains(pin)) throw new ArgumentException("Local termination must name an existing independent instrumentation signal port.");
            if(ohms.HasValue&&(!double.IsFinite(ohms.Value)||ohms.Value<.001||ohms.Value>1e15)) throw new ArgumentException("Positive finite explicit local resistance in [.001,1e15] ohm, or an explicit open, required.");
            InstrumentationComplexSystem.Finite(openCircuitVolts);
            if(!ohms.HasValue&&openCircuitVolts!=Complex.Zero) throw new ArgumentException("An open local terminal has no physically connected Thevenin excitation.");
            Pin=pin;
            Ohms=ohms;
            OpenCircuitVolts=openCircuitVolts;
        }
    }
    public sealed class InstrumentationLoadedPorts
    {
        public InstrumentationPortMatrix Matrix { get; }
        public IReadOnlyList<InstrumentationLocalTermination> Terminations { get; }
        public double? GainResistorOhms { get; }
        public InstrumentationPortResponse Response { get; }
        public Complex GainResistorCurrent { get; }
        public double GainResistorAveragePower { get; }
        public double TerminationAverageHeat { get; }
        public double SourceDeliveredAveragePower { get; }
        public double LocalPowerBalance { get; }
        public double MaximumKclResidual { get; }
        public Complex ActualDifferentialInput => Response.Volts["IN+"]-Response.Volts["IN-"];
        public Complex ActualCommonInput => .5*(Response.Volts["IN+"]+Response.Volts["IN-"]);
        public Complex OutputRelativeReference => Response.Volts["OUT"]-Response.Volts["REF"];
        public Complex? DifferentialTransfer => ActualDifferentialInput.Magnitude>1e-15?OutputRelativeReference/ActualDifferentialInput:null;
        public Complex? CommonTransfer => ActualCommonInput.Magnitude>1e-15?OutputRelativeReference/ActualCommonInput:null;
        public InstrumentationLoadedPorts(InstrumentationPortMatrix matrix,IEnumerable<InstrumentationLocalTermination> terminations,double? gainResistorOhms)
        {
            Matrix=matrix??throw new ArgumentNullException(nameof(matrix));
            var terms=terminations?.ToArray()??throw new ArgumentNullException(nameof(terminations));
            if(terms.Length!=6||terms.Any(t=>t==null)||terms.Select(t=>t.Pin).Distinct(StringComparer.Ordinal).Count()!=6)
                throw new ArgumentException("Every local signal terminal requires exactly one explicit open or finite Thevenin termination.");
            if(gainResistorOhms.HasValue&&(!double.IsFinite(gainResistorOhms.Value)||gainResistorOhms.Value<.001||gainResistorOhms.Value>1e15))
                throw new ArgumentException("Explicit positive finite local RG1-to-RG2 resistor or explicit absence required.");
            var ordered=InstrumentationPortMatrix.SignalPins.Select(pin=>terms.Single(t=>t.Pin==pin)).ToArray();
            Terminations=Array.AsReadOnly(ordered);
            GainResistorOhms=gainResistorOhms;
            var a=new Complex[6,6];
            var b=new Complex[6];
            for(int row=0;row<6;row++)
            {
                for(int column=0;column<6;column++) a[row,column]=matrix.Admittance(ordered[row].Pin,ordered[column].Pin);
                if(ordered[row].Ohms.HasValue)
                {
                    double conductance=1/ordered[row].Ohms.Value;
                    a[row,row]+=conductance;
                    b[row]+=conductance*ordered[row].OpenCircuitVolts;
                }
            }
            int rg1=InstrumentationPortMatrix.SignalPins.ToList().IndexOf("RG1");
            int rg2=InstrumentationPortMatrix.SignalPins.ToList().IndexOf("RG2");
            if(gainResistorOhms.HasValue)
            {
                double conductance=1/gainResistorOhms.Value;
                a[rg1,rg1]+=conductance;
                a[rg2,rg2]+=conductance;
                a[rg1,rg2]-=conductance;
                a[rg2,rg1]-=conductance;
            }
            var voltages=InstrumentationComplexSystem.Solve(a,b);
            var vector=InstrumentationPortMatrix.SignalPins.Select((pin,index)=>new KeyValuePair<string,Complex>(pin,voltages[index]));
            Response=matrix.Evaluate(vector);
            GainResistorCurrent=gainResistorOhms.HasValue?(Response.Volts["RG1"]-Response.Volts["RG2"])/gainResistorOhms.Value:Complex.Zero;
            GainResistorAveragePower=gainResistorOhms.HasValue ? .5*GainResistorCurrent.Magnitude*GainResistorCurrent.Magnitude*gainResistorOhms.Value:0;
            double terminationHeat=0,sourceWork=0,maximumResidual=0;
            foreach(var term in ordered)
            {
                Complex supplied=term.Ohms.HasValue?(term.OpenCircuitVolts-Response.Volts[term.Pin])/term.Ohms.Value:Complex.Zero;
                if(term.Ohms.HasValue)
                {
                    terminationHeat+=.5*supplied.Magnitude*supplied.Magnitude*term.Ohms.Value;
                    sourceWork+=.5*(term.OpenCircuitVolts*Complex.Conjugate(supplied)).Real;
                }
                Complex residual=Response.IntoDeviceAmps[term.Pin]-supplied;
                if(term.Pin=="RG1") residual+=GainResistorCurrent;
                if(term.Pin=="RG2") residual-=GainResistorCurrent;
                maximumResidual=Math.Max(maximumResidual,residual.Magnitude);
            }
            TerminationAverageHeat=terminationHeat;
            SourceDeliveredAveragePower=sourceWork;
            MaximumKclResidual=maximumResidual;
            LocalPowerBalance=sourceWork-terminationHeat-GainResistorAveragePower-Response.SignalPortRealPower;
            if(Math.Abs(LocalPowerBalance)>1e-15+1e-9*(Math.Abs(sourceWork)+terminationHeat+GainResistorAveragePower+Math.Abs(Response.SignalPortRealPower)))
                throw new InvalidOperationException("Local instrumentation phasor port/source/resistor accounting does not close.");
        }
        public static IReadOnlyList<InstrumentationLocalTermination> Differential(double sourceOhms,double loadOhms,double referenceOhms)
        {
            return Array.AsReadOnly(new[] {
                new InstrumentationLocalTermination("IN+",sourceOhms,new Complex(.5,0)),
                new InstrumentationLocalTermination("IN-",sourceOhms,new Complex(-.5,0)),
                new InstrumentationLocalTermination("RG1",null,Complex.Zero),
                new InstrumentationLocalTermination("RG2",null,Complex.Zero),
                new InstrumentationLocalTermination("REF",referenceOhms,Complex.Zero),
                new InstrumentationLocalTermination("OUT",loadOhms,Complex.Zero)
            });
        }
        public static IReadOnlyList<InstrumentationLocalTermination> CommonMode(double sourceOhms,double loadOhms,double referenceOhms)
        {
            return Array.AsReadOnly(Differential(sourceOhms,loadOhms,referenceOhms).Select(t=>t.Pin=="IN+"||t.Pin=="IN-"?new InstrumentationLocalTermination(t.Pin,t.Ohms,Complex.One):t).ToArray());
        }
        public string Describe()
        {
            var text=new StringBuilder("Explicitly terminated LOCAL instrumentation six-port / not MAIN rewiring\n");
            text.AppendLine("Accepted source endpoint "+InstrumentationComplexSystem.Number(Matrix.OperatingPoint.Seconds)+" s; frozen local "+InstrumentationComplexSystem.Number(Matrix.Hertz)+" Hz");
            text.AppendLine("Every excitation is a peak small-signal normalization, NOT a new large-signal drive or an absolute operating input. Linear extrapolation does not authorize full-scale input support.");
            text.AppendLine("RG1-to-RG2 resistor = "+(GainResistorOhms.HasValue?InstrumentationComplexSystem.Number(GainResistorOhms.Value)+" ohm":"explicitly absent"));
            foreach(var term in Terminations)
            {
                string resistance=term.Ohms.HasValue?InstrumentationComplexSystem.Number(term.Ohms.Value)+" ohm":"explicit open";
                text.AppendLine(term.Pin+": "+resistance+"; local source = "+InstrumentationComplexSystem.Format(term.OpenCircuitVolts)+" V");
                text.AppendLine("  actual local terminal = "+InstrumentationComplexSystem.Format(Response.Volts[term.Pin])+" V; into device = "+InstrumentationComplexSystem.Format(Response.IntoDeviceAmps[term.Pin])+" A");
            }
            text.AppendLine("Local front plus = "+InstrumentationComplexSystem.Format(Response.PositiveFrontVolts)+" V");
            text.AppendLine("Local front minus = "+InstrumentationComplexSystem.Format(Response.NegativeFrontVolts)+" V");
            text.AppendLine("Local final command = "+InstrumentationComplexSystem.Format(Response.DifferenceCommandVolts)+" V");
            text.AppendLine("Output minus reference = "+InstrumentationComplexSystem.Format(OutputRelativeReference)+" V");
            if(DifferentialTransfer.HasValue) text.AppendLine("Output/input-difference ratio = "+InstrumentationComplexSystem.Format(DifferentialTransfer.Value));
            if(CommonTransfer.HasValue) text.AppendLine("Output/input-common ratio = "+InstrumentationComplexSystem.Format(CommonTransfer.Value));
            text.AppendLine("Ratios above describe this explicit excitation vector; mixed differential/common inputs must not be labeled pure CMRR measurements.");
            text.AppendLine("Peak local gain-port resistor current = "+InstrumentationComplexSystem.Format(GainResistorCurrent)+" A");
            text.AppendLine("Average external gain resistor heat = "+InstrumentationComplexSystem.Number(GainResistorAveragePower)+" W");
            text.AppendLine("Average Thevenin resistor heat = "+InstrumentationComplexSystem.Number(TerminationAverageHeat)+" W");
            text.AppendLine("Average local source delivered work rate = "+InstrumentationComplexSystem.Number(SourceDeliveredAveragePower)+" W");
            text.AppendLine("Average signal-port absorbed real power = "+InstrumentationComplexSystem.Number(Response.SignalPortRealPower)+" W; this active device can export power from AC-fixed rails.");
            text.AppendLine("Local source/resistor/port balance = "+InstrumentationComplexSystem.Number(LocalPowerBalance)+" W");
            text.AppendLine("Maximum local terminal KCL residual = "+InstrumentationComplexSystem.Number(MaximumKclResidual)+" A");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,accepted_seconds,hertz,pin,termination_ohms,source_real_v,source_imag_v,terminal_real_v,terminal_imag_v,into_device_real_a,into_device_imag_a,gain_resistor_ohms,scope\n");
            foreach(var term in Terminations)
            {
                Complex v=Response.Volts[term.Pin],i=Response.IntoDeviceAmps[term.Pin];
                text.AppendLine(string.Join(",",new[] {
                    InstrumentationComplexSystem.Quote(Matrix.OperatingPoint.Component.Id),InstrumentationComplexSystem.Number(Matrix.OperatingPoint.Seconds),InstrumentationComplexSystem.Number(Matrix.Hertz),InstrumentationComplexSystem.Quote(term.Pin),
                    term.Ohms.HasValue?InstrumentationComplexSystem.Number(term.Ohms.Value):"open",InstrumentationComplexSystem.Number(term.OpenCircuitVolts.Real),InstrumentationComplexSystem.Number(term.OpenCircuitVolts.Imaginary),
                    InstrumentationComplexSystem.Number(v.Real),InstrumentationComplexSystem.Number(v.Imaginary),InstrumentationComplexSystem.Number(i.Real),InstrumentationComplexSystem.Number(i.Imaginary),
                    GainResistorOhms.HasValue?InstrumentationComplexSystem.Number(GainResistorOhms.Value):"absent","local_only_peak_small_signal_fixed_rails"
                }));
            }
            return text.ToString();
        }
    }
}
