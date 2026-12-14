using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationPortResponse
    {
        public IReadOnlyDictionary<string,Complex> Volts { get; }
        public IReadOnlyDictionary<string,Complex> IntoDeviceAmps { get; }
        public Complex PositiveFrontVolts { get; }
        public Complex NegativeFrontVolts { get; }
        public Complex PositiveCommandVolts { get; }
        public Complex NegativeCommandVolts { get; }
        public Complex DifferenceCommandVolts { get; }
        public double SignalPortRealPower { get; }
        public double SignalPortReactivePower { get; }
        internal InstrumentationPortResponse(Dictionary<string,Complex> volts,Dictionary<string,Complex> currents,Complex frontPlus,Complex frontMinus,Complex commandPlus,Complex commandMinus,Complex commandOutput)
        {
            Volts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(volts);
            IntoDeviceAmps=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(currents);
            PositiveFrontVolts=frontPlus;
            NegativeFrontVolts=frontMinus;
            PositiveCommandVolts=commandPlus;
            NegativeCommandVolts=commandMinus;
            DifferenceCommandVolts=commandOutput;
            Complex power=Complex.Zero;
            foreach(var pair in volts) power+=.5*pair.Value*Complex.Conjugate(currents[pair.Key]);
            SignalPortRealPower=power.Real;
            SignalPortReactivePower=power.Imaginary;
        }
    }
    public sealed class InstrumentationPortMatrix
    {
        public static IReadOnlyList<string> SignalPins { get; }=Array.AsReadOnly(new[] {"IN+","IN-","RG1","RG2","REF","OUT"});
        private readonly Complex[,] _matrix=new Complex[6,6];
        public InstrumentationOperatingPoint OperatingPoint { get; }
        public double Hertz { get; }
        public Complex PositiveCommandTransfer { get; }
        public Complex NegativeCommandTransfer { get; }
        public Complex DifferenceCommandTransfer { get; }
        private Complex S => new Complex(0,2*Math.PI*Hertz);
        public InstrumentationPortMatrix(InstrumentationOperatingPoint point,double hertz)
        {
            OperatingPoint=point??throw new ArgumentNullException(nameof(point));
            point.Model.CheckFrequency(hertz);
            Hertz=hertz;
            PositiveCommandTransfer=CommandTransfer(point.PositivePoleSlope,hertz);
            NegativeCommandTransfer=CommandTransfer(point.NegativePoleSlope,hertz);
            DifferenceCommandTransfer=CommandTransfer(point.DifferencePoleSlope,hertz);
            for(int column=0;column<SignalPins.Count;column++)
            {
                var excitation=SignalPins.ToDictionary(p=>p,p=>Complex.Zero,StringComparer.Ordinal);
                excitation[SignalPins[column]]=Complex.One;
                var response=Evaluate(excitation);
                for(int row=0;row<SignalPins.Count;row++) _matrix[row,column]=response.IntoDeviceAmps[SignalPins[row]];
            }
        }
        private static Complex CommandTransfer(double pole,double hertz)
        {
            if(pole==0)
            {
                if(hertz==0) throw new ArgumentException("A slew-limited command has no unique DC local frozen-state transfer; choose positive frequency or a settled accepted endpoint.");
                return Complex.Zero;
            }
            return pole/new Complex(pole,2*Math.PI*hertz);
        }
        public Complex Admittance(string receivingPin,string excitedPin)
        {
            return _matrix[Index(receivingPin),Index(excitedPin)];
        }
        private static int Index(string pin)
        {
            int index=SignalPins.ToList().IndexOf(pin);
            return index<0?throw new ArgumentException("An existing local signal terminal is required; the local matrix holds actual rails AC-fixed."):index;
        }
        public InstrumentationPortResponse Evaluate(IEnumerable<KeyValuePair<string,Complex>> voltages)
        {
            var list=voltages?.ToArray()??throw new ArgumentNullException(nameof(voltages));
            if(list.Length!=SignalPins.Count||list.Select(v=>v.Key).Distinct(StringComparer.Ordinal).Count()!=SignalPins.Count||list.Any(v=>!SignalPins.Contains(v.Key)))
                throw new ArgumentException("A complete unique six-signal-terminal local voltage vector is required; no missing port is silently grounded.");
            var volts=list.ToDictionary(v=>v.Key,v=>v.Value,StringComparer.Ordinal);
            foreach(var value in volts.Values) InstrumentationComplexSystem.Finite(value);
            var currents=SignalPins.ToDictionary(p=>p,p=>Complex.Zero,StringComparer.Ordinal);
            var model=OperatingPoint.Model;
            Complex plus=volts["IN+"],minus=volts["IN-"],rg1=volts["RG1"],rg2=volts["RG2"],reference=volts["REF"],output=volts["OUT"];
            double commonFactor=Math.Pow(10,-model.Value("cmrrDb")/20)*.5;
            Complex offsetError=(plus+minus)*commonFactor;
            Complex kp=PositiveCommandTransfer*OperatingPoint.PositiveTargetSlope;
            Complex km=NegativeCommandTransfer*OperatingPoint.NegativeTargetSlope;
            Complex cp=kp*(plus-rg1+offsetError*.5);
            Complex cm=km*(minus-rg2-offsetError*.5);
            double feedbackConductance=1/model.Value("feedbackOhms");
            double gp=OperatingPoint.StageConductance(OperatingPoint.PositiveStage,true);
            double gm=OperatingPoint.StageConductance(OperatingPoint.NegativeStage,true);
            double go=OperatingPoint.StageConductance(OperatingPoint.DifferenceStage,false);
            Complex frontPlus=(gp*cp+feedbackConductance*rg1)/(gp+feedbackConductance);
            Complex frontMinus=(gm*cm+feedbackConductance*rg2)/(gm+feedbackConductance);
            Complex co=DifferenceCommandTransfer*OperatingPoint.DifferenceTargetSlope*(reference+model.Value("differenceGain")*(frontPlus-frontMinus));
            void Pair(string a,string b,Complex admittance)
            {
                Complex current=admittance*(volts[a]-volts[b]);
                currents[a]+=current;
                currents[b]-=current;
            }
            Pair("IN+","IN-",1/model.Value("inputDifferentialOhms")+S*model.Value("differentialCapacitance"));
            Complex commonY=1/model.Value("inputCommonOhms")+S*model.Value("inputCapacitance");
            currents["IN+"]+=commonY*plus;
            currents["IN-"]+=commonY*minus;
            currents["RG1"]+=feedbackConductance*(rg1-frontPlus)+S*model.Value("gainPinCapacitance")*rg1;
            currents["RG2"]+=feedbackConductance*(rg2-frontMinus)+S*model.Value("gainPinCapacitance")*rg2;
            currents["REF"]+=reference/model.Value("referenceOhms");
            currents["OUT"]+=go*(output-co)+S*model.Value("outputCapacitance")*output;
            foreach(var value in currents.Values) InstrumentationComplexSystem.Finite(value);
            return new InstrumentationPortResponse(volts,currents,frontPlus,frontMinus,cp,cm,co);
        }
        public string Describe()
        {
            var text=new StringBuilder(OperatingPoint.Describe());
            text.AppendLine("\nFROZEN LOCAL SIX-PORT ADMITTANCE / fixed AC rails / "+Hertz.ToString("G10",CultureInfo.InvariantCulture)+" Hz");
            text.AppendLine("Each entry is current into the receiving terminal per one volt on the excited terminal, with the other five signal port voltages held at zero. This is a port characterization, NOT the actual connected circuit's gain. No gain resistor or load is included here.");
            for(int row=0;row<SignalPins.Count;row++)
            {
                text.AppendLine("Receiving terminal "+SignalPins[row]+":");
                for(int column=0;column<SignalPins.Count;column++)
                    text.AppendLine("  from "+SignalPins[column]+" = "+InstrumentationComplexSystem.Format(_matrix[row,column])+" S");
            }
            text.AppendLine("Peak phasor convention exp(+j omega t). Terminal C uses j omega C; finite command poles use omegaP/(j omega+omegaP). Actual saturation, slew and current-compliance derivatives come from this accepted operating endpoint. Absolute rail/current splitting and CMRR spectra are not inferred from this fixed-rail local matrix.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,accepted_seconds,local_frequency_hz,receiving_pin,excited_pin,real_siemens,imaginary_siemens,magnitude_siemens,phase_degrees,scope\n");
            for(int row=0;row<SignalPins.Count;row++)
                for(int column=0;column<SignalPins.Count;column++)
                {
                    Complex y=_matrix[row,column];
                    text.AppendLine(string.Join(",",new[] {
                        InstrumentationComplexSystem.Quote(OperatingPoint.Component.Id),InstrumentationComplexSystem.Number(OperatingPoint.Seconds),InstrumentationComplexSystem.Number(Hertz),
                        InstrumentationComplexSystem.Quote(SignalPins[row]),InstrumentationComplexSystem.Quote(SignalPins[column]),
                        InstrumentationComplexSystem.Number(y.Real),InstrumentationComplexSystem.Number(y.Imaginary),InstrumentationComplexSystem.Number(y.Magnitude),
                        InstrumentationComplexSystem.Number(y.Phase*180/Math.PI),"frozen_local_fixed_AC_rails_not_MAIN_rewiring"
                    }));
                }
            return text.ToString();
        }
    }
    internal static class InstrumentationComplexSystem
    {
        internal static void Finite(Complex value)
        {
            if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite local complex instrumentation quantity required.");
        }
        internal static string Number(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        internal static string Format(Complex value) => Number(value.Real)+(value.Imaginary<0?" - j":" + j")+Number(Math.Abs(value.Imaginary));
        internal static string Quote(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
        internal static Complex[] Solve(Complex[,] matrix,Complex[] rhs)
        {
            int count=rhs?.Length??throw new ArgumentNullException(nameof(rhs));
            if(count<1||count>32||matrix==null||matrix.GetLength(0)!=count||matrix.GetLength(1)!=count) throw new ArgumentException("Bounded square local instrumentation system required.");
            var a=(Complex[,])matrix.Clone();
            var b=(Complex[])rhs.Clone();
            for(int row=0;row<count;row++)
            {
                double scale=0;
                for(int column=0;column<count;column++)
                {
                    Finite(a[row,column]);
                    scale=Math.Max(scale,a[row,column].Magnitude);
                }
                Finite(b[row]);
                if(!(scale>0)) throw new ArgumentException("Floating/singular local instrumentation port. Supply explicit local terminations instead of an invented leak.");
                for(int column=0;column<count;column++) a[row,column]/=scale;
                b[row]/=scale;
            }
            for(int pivot=0;pivot<count;pivot++)
            {
                int best=pivot;
                double magnitude=a[pivot,pivot].Magnitude;
                for(int row=pivot+1;row<count;row++)
                    if(a[row,pivot].Magnitude>magnitude)
                    {
                        magnitude=a[row,pivot].Magnitude;
                        best=row;
                    }
                if(magnitude<1e-13) throw new ArgumentException("Ill-conditioned/floating local instrumentation termination system; no regularization resistor was inserted.");
                if(best!=pivot)
                {
                    for(int column=pivot;column<count;column++) (a[pivot,column],a[best,column])=(a[best,column],a[pivot,column]);
                    (b[pivot],b[best])=(b[best],b[pivot]);
                }
                for(int row=pivot+1;row<count;row++)
                {
                    Complex multiplier=a[row,pivot]/a[pivot,pivot];
                    a[row,pivot]=Complex.Zero;
                    for(int column=pivot+1;column<count;column++) a[row,column]-=multiplier*a[pivot,column];
                    b[row]-=multiplier*b[pivot];
                }
            }
            var result=new Complex[count];
            for(int row=count-1;row>=0;row--)
            {
                Complex sum=b[row];
                for(int column=row+1;column<count;column++) sum-=a[row,column]*result[column];
                result[row]=sum/a[row,row];
                Finite(result[row]);
            }
            double norm=0,reference=0;
            for(int row=0;row<count;row++)
            {
                Complex residual=-rhs[row];
                double scale=rhs[row].Magnitude;
                for(int column=0;column<count;column++)
                {
                    residual+=matrix[row,column]*result[column];
                    scale+=matrix[row,column].Magnitude*result[column].Magnitude;
                }
                norm=Math.Max(norm,residual.Magnitude);
                reference=Math.Max(reference,scale);
            }
            if(norm>1e-15+reference*1e-10) throw new InvalidOperationException("Local instrumentation complex solve exceeds explicit residual budget.");
            return result;
        }
    }
}
