using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerPhasor
    {
        public string Pin { get; }
        public Complex PeakVolts { get; }
        public Complex AmpsInto { get; }
        public Complex IncrementalComplexPower => .5*PeakVolts*Complex.Conjugate(AmpsInto);
        internal OpticalCouplerPhasor(string pin,Complex volts,Complex amps)
        {
            Pin=pin;
            PeakVolts=volts;
            AmpsInto=amps;
        }
    }
    public sealed class OpticalCouplerLocalResponse
    {
        private readonly Complex[,] _y;
        public string Component { get; }
        public int Endpoint { get; }
        public double Hertz { get; }
        public double LedIncrementalSiemens { get; }
        public double EmissionDerivative { get; }
        public double OutputSiemens { get; }
        public double ConductancePerOpticalJoule { get; }
        public Complex OpticalJoulesPerInputVolt { get; }
        public Complex ControlledOutputAmpsPerInputVolt { get; }
        public double MaximumRowSum { get; }
        public double MaximumColumnSum { get; }
        public double MaximumReciprocityDifference { get; }
        public IReadOnlyList<string> Pins => OpticalCouplerModel.Pins;
        public OpticalCouplerLocalResponse(PhysicalAssemblyRun run,string component,int endpoint,double hertz)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual accepted optical interval required for a separate local linearization.");
            if(!double.IsFinite(hertz)||hertz<=0||hertz>1e10) throw new ArgumentException("Explicit positive separate response frequency <= 10 GHz required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.OpticalCoupler??throw new ArgumentException("Actual independent optical coupling required.");
            var point=new OpticalCouplerInterval(run,component,endpoint);
            Component=component;
            Endpoint=endpoint;
            Hertz=hertz;
            double vt=m.ThermalVolts(point.LedKelvin),is0=m.SaturationCurrent(point.LedKelvin);
            double gj=is0*Math.Exp(point.JunctionVolts/vt)/vt+1/m.V("ledShuntOhms");
            double junctionPerTerminal=1/(1+m.V("ledSeriesOhms")*gj);
            LedIncrementalSiemens=gj*junctionPerTerminal;
            double sem=m.SemiconductorCurrent(point.JunctionVolts,point.LedKelvin),semDerivative=is0*Math.Exp(point.JunctionVolts/vt)/vt;
            EmissionDerivative=point.JunctionVolts>0?m.V("radiantFraction")*(sem+point.JunctionVolts*semDerivative)*junctionPerTerminal:0;
            double tanh=Math.Tanh(point.Absorbed/m.V("photoScaleWatts"));
            ConductancePerOpticalJoule=m.V("photoMaximumSiemens")*(1-tanh*tanh)*m.V("absorbedFraction")/(m.V("opticalSeconds")*m.V("photoScaleWatts"));
            OpticalJoulesPerInputVolt=EmissionDerivative/new Complex(1/m.V("opticalSeconds"),2*Math.PI*hertz);
            ControlledOutputAmpsPerInputVolt=point.OutputVolts*ConductancePerOpticalJoule*OpticalJoulesPerInputVolt;
            OutputSiemens=point.OutputSiemens;
            _y=new Complex[4,4];
            void Pair(int a,int b,Complex admittance)
            {
                _y[a,a]+=admittance;
                _y[b,b]+=admittance;
                _y[a,b]-=admittance;
                _y[b,a]-=admittance;
            }
            Pair(0,1,new Complex(LedIncrementalSiemens,2*Math.PI*hertz*m.V("ledFarads")));
            Pair(2,3,new Complex(OutputSiemens,2*Math.PI*hertz*m.V("outputFarads")));
            foreach(int left in new[] {0,1})
                foreach(int right in new[] {2,3}) Pair(left,right,new Complex(1/m.V("isolationOhms"),2*Math.PI*hertz*m.V("isolationFarads")));
            _y[2,0]+=ControlledOutputAmpsPerInputVolt;
            _y[2,1]-=ControlledOutputAmpsPerInputVolt;
            _y[3,0]-=ControlledOutputAmpsPerInputVolt;
            _y[3,1]+=ControlledOutputAmpsPerInputVolt;
            double row=0,column=0,reciprocity=0;
            for(int i=0;i<4;i++)
            {
                Complex rs=Complex.Zero,cs=Complex.Zero;
                for(int j=0;j<4;j++)
                {
                    rs+=_y[i,j];
                    cs+=_y[j,i];
                    reciprocity=Math.Max(reciprocity,Complex.Abs(_y[i,j]-_y[j,i]));
                }
                row=Math.Max(row,Complex.Abs(rs));
                column=Math.Max(column,Complex.Abs(cs));
            }
            MaximumRowSum=row;
            MaximumColumnSum=column;
            MaximumReciprocityDifference=reciprocity;
        }
        private int PinIndex(string pin)
        {
            for(int i=0;i<Pins.Count;i++) if(Pins[i]==pin) return i;
            throw new ArgumentException("Exact existing four-port optical terminal required.");
        }
        public Complex Entry(string response,string excitation) => _y[PinIndex(response),PinIndex(excitation)];
        public IReadOnlyList<OpticalCouplerPhasor> Excite(IReadOnlyDictionary<string,Complex> peakVolts)
        {
            if(peakVolts==null||peakVolts.Count!=4||Pins.Any(p=>!peakVolts.ContainsKey(p))) throw new ArgumentException("Complete all-four-port PEAK voltage phasors required; independent K/E returns are not silently joined.");
            foreach(var value in peakVolts.Values)
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite explicit phasors required.");
            var rows=new List<OpticalCouplerPhasor>();
            for(int i=0;i<4;i++)
            {
                Complex amps=Complex.Zero;
                for(int j=0;j<4;j++) amps+=_y[i,j]*peakVolts[Pins[j]];
                rows.Add(new OpticalCouplerPhasor(Pins[i],peakVolts[Pins[i]],amps));
            }
            return rows.AsReadOnly();
        }
        public string Describe(IReadOnlyDictionary<string,Complex> peakVolts)
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Z(Complex value) => N(value.Real)+" + j"+N(value.Imaginary);
            var rows=Excite(peakVolts);
            var text=new StringBuilder(Component+" SEPARATE local electrical/optical linearization at endpoint #"+Endpoint+"\n");
            text.AppendLine("Frequency "+N(Hertz)+" Hz; fixed independent die temperatures; actual endpoint LED/output bias and optical inventory used as coefficient origin");
            text.AppendLine("LED incremental conductance "+N(LedIncrementalSiemens)+" S; emitted optical derivative "+N(EmissionDerivative)+" W/V; optical transfer "+Z(OpticalJoulesPerInputVolt)+" J/V");
            text.AppendLine("Output G "+N(OutputSiemens)+" S; dG/dU "+N(ConductancePerOpticalJoule)+" S/J; controlled output current derivative "+Z(ControlledOutputAmpsPerInputVolt)+" A/V");
            foreach(var row in rows)
                text.AppendLine(row.Pin+" | peak voltage "+Z(row.PeakVolts)+" V | current into "+Z(row.AmpsInto)+" A | separate incremental 0.5*V*conj(I) "+Z(row.IncrementalComplexPower));
            text.AppendLine("Matrix row/column-sum residuals "+N(MaximumRowSum)+" / "+N(MaximumColumnSum)+" S; nonreciprocity magnitude "+N(MaximumReciprocityDifference)+" S; actual imposed current sum "+Z(rows.Aggregate(Complex.Zero,(sum,p)=>sum+p.AmpsInto))+" A");
            text.AppendLine("Optical reservoir responds as 1/(j*omega+1/tau); thermal feedback is deliberately frozen. LED series resistance, diode differential slope, both terminal capacitances and all four barrier leakage/C paths remain explicit. Nonreciprocal photo-controlled current draws energy from actual detector bias: this is not a passive reciprocal network. At a transient endpoint the coefficient origin need not be equilibrium, so frequency response is a separately frozen local mathematical probe, not the Fourier transform of the retained trajectory, steady-state gain, stability, CTR, bandwidth or manufacturer qualification. All phasors are imposed port excitations; an external floating network must be solved separately.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("response_pin,excitation_pin,hertz,real_S,imaginary_S\n");
            for(int i=0;i<4;i++)
                for(int j=0;j<4;j++) text.AppendLine(string.Join(",",Pins[i],Pins[j],N(Hertz),N(_y[i,j].Real),N(_y[i,j].Imaginary)));
            return text.ToString();
        }
    }
}
