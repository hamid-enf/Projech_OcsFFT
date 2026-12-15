using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Conditional local small-signal equivalent under an explicit
    /// imposed bias. This does not solve bias connectivity or signal amplitude.</summary>
    public sealed class DiscreteBiasedImpedance
    {
        public double BiasState { get; }
        public double AmbientCelsius { get; }
        public string BiasUnit { get; }
        public double? DifferentialStorage { get; }
        public double? JunctionCurrent { get; }
        public double? JunctionConductance { get; }
        public IReadOnlyList<DiscreteImpedancePoint> Points { get; }
        public string Interpretation { get; }
        private DiscreteBiasedImpedance(PartTemplate template,PartValue value,double state,double ambient,double minimumFrequency,double maximumFrequency,int count)
        {
            if(template==null||template.IsSource||value?.Primary==null)
                throw new ArgumentException("Choose a configured discrete model, not an independent source.");
            if(value.Junction?.Pin!=null) throw new ArgumentException("PIN impedance needs its independent carrier operating point and coupled dynamic Jacobian; use PIN state analysis or circuit biased AC.");
            if(value.Magnetic!=null) throw new ArgumentException("A multiwinding impedance needs the full magnetic matrix and explicit load topology, not a scalar storage tangent.");
            if(!double.IsFinite(state)||!double.IsFinite(ambient)||ambient< -73.15||ambient>226.85)
                throw new ArgumentException("Explicit state and ambient in 200..500 K numeric budget are required; these are not device ratings.");
            if(!double.IsFinite(minimumFrequency)||!double.IsFinite(maximumFrequency)||minimumFrequency<=0||minimumFrequency>=maximumFrequency||maximumFrequency>1e9)
                throw new ArgumentException("Frequency sweep needs 0 < start < end <= 1 GHz; this is a numeric ceiling, not a bandwidth claim.");
            if(count<3||count>1025) throw new ArgumentException("Biased impedance supports 3..1025 frequency points.");
            BiasState=state; AmbientCelsius=ambient;
            PartValue equivalent=null;
            DiodeModel diode=null;
            var coefficients=new List<ParameterSpec>();
            if(template.IsDiode)
            {
                if(value.Source==null) throw new ArgumentException("Junction emission parameter is missing.");
                diode=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,ambient+273.15,extension:value.Junction);
                diode.CheckValidity(state);
                double current=diode.Current(state,out double conductance);
                double junction=state-current*(value.SeriesResistance?.Typ??0);
                if(value.Junction?.SymmetricBreakdown!=true&&junction>diode.CriticalVoltage)
                    throw new InvalidOperationException("Biased preview refuses forward numerical continuation as a physical tangent.");
                if(value.Junction?.IsNumericalBreakdownContinuation(junction,diode.TemperatureKelvin,diode.ReferenceTemperatureKelvin)==true)
                    throw new InvalidOperationException("Biased preview refuses reverse numerical continuation as a physical tangent.");
                JunctionCurrent=current; JunctionConductance=conductance; BiasUnit="terminal V";
                if(value.Junction?.Depletion!=null)
                {
                    value.Junction.Depletion.ValidateState(state);
                    DifferentialStorage=value.Junction.Depletion.Differential(value.Junction.Depletion.ZeroBiasCapacitance.Typ,state);
                }
                if(value.Junction?.Diffusion!=null)
                {
                    var law=new DiffusionChargeLaw(value.Junction.Diffusion,diode); law.ValidateState(state);
                    DifferentialStorage=law.Differential(value.Junction.Diffusion.BaseCapacitance.Typ,state);
                }
                coefficients.AddRange(value.All());
                Interpretation="Imposed terminal bias, not a solved circuit operating point. Y=g_terminal+j*omega*Cdiff only when explicit reverse depletion or PN diffusion storage exists (which requires zero internal Rs); otherwise no junction charge is inferred. Bias source, loading, signal excursion, noise, thermal feedback and recovery are not solved.";
            }
            else
            {
                var model=value.Passive??PassiveModel.Estimated(template,true);
                if(model.Thermal!=null) throw new ArgumentException("Self-heating resistor needs a solved thermal operating point, not an imposed ambient-only preview.");
                model.DoubleLayer?.ValidatePrimary(value.Primary);
                model.Oxide?.ValidatePrimary(value.Primary);
                model.Layered?.ValidatePrimary(value.Primary);
                model.Layered?.CheckAmbient(ambient);
                model.FilmRoll?.ValidatePrimary(value.Primary);
                model.Construction?.ValidatePrimary(value.Primary);
                model.Winding?.ValidatePrimary(value.Primary);
                model.Tuning?.ValidatePrimary(value.Primary);
                var primary=model.Temperature==null?value.Primary:model.Temperature.AtAmbient(value.Primary,ambient);
                if(model.Kind==ElementKind.Resistor)
                {
                    if(state!=0) throw new ArgumentException("Resistor preview uses no internal storage state; enter zero. This is not a bias-dependent resistance law.");
                    double factor=1+model["tcr"].Typ*(ambient-25);
                    if(!double.IsFinite(factor)||factor<=0) throw new ArgumentException("Explicit resistor TCR gives nonpositive resistance.");
                    primary=ParameterSpec.Exact(primary.Name,primary.Unit,primary.Typ*factor,primary.Provenance);
                    BiasUnit="no storage state";
                }
                else
                {
                    BiasUnit=model.Kind==ElementKind.Capacitor?"internal V":"internal A";
                    model.NonlinearStorage?.ValidateState(state);
                    double factor=model.NonlinearStorage?.Differential(1,state)??1;
                    primary=ParameterSpec.Exact(primary.Name,primary.Unit,primary.Typ*factor,primary.Provenance);
                    DifferentialStorage=primary.Typ;
                }
                var parasitics=new Dictionary<string,ParameterSpec>();
                foreach(var key in PassiveModel.Keys) parasitics.Add(key,key=="seriesR"&&model.Construction!=null?model.Construction.ResistanceAtAmbient(ambient):key=="seriesR"&&model.Winding!=null?model.Winding.ResistanceAtAmbient(ambient):model[key]);
                var linear=new PassiveModel(model.Kind,model.Technology,model.Ideal,parasitics,leakageAcrossPrimary:model.LeakageAcrossPrimary);
                equivalent=new PartValue(primary,passive:linear);
                coefficients.AddRange(value.All());
                Interpretation="Explicit imposed INTERNAL storage voltage/current; not necessarily terminal bias because ESR/DCR, absorption and leakage remain separate. Ambient law and dQ/dV or dFlux/dI produce one local tangent. DC connectivity, signal amplitude, self-heating, hysteresis and coupling are not inferred.";
            }
            var points=new List<DiscreteImpedancePoint>(count);
            double logMinimum=Math.Log(minimumFrequency),logSpan=Math.Log(maximumFrequency)-logMinimum;
            for(int i=0;i<count;i++)
            {
                double frequency=i==0?minimumFrequency:i==count-1?maximumFrequency:Math.Exp(logMinimum+logSpan*i/(count-1));
                CheckCoefficients(coefficients,frequency);
                value.Passive?.DoubleLayer?.CheckFrequency(frequency);
                value.Passive?.Oxide?.CheckFrequency(frequency);
                value.Passive?.Layered?.CheckFrequency(frequency);
                value.Passive?.FilmRoll?.CheckFrequency(frequency);
                value.Passive?.Construction?.CheckFrequency(frequency);
                value.Passive?.Winding?.CheckFrequency(frequency);
                if(diode!=null)
                {
                    value.Junction?.CheckFrequency(frequency);
                    var admittance=new Complex(JunctionConductance.Value,2*Math.PI*frequency*(DifferentialStorage??0));
                    Complex? impedance=admittance==Complex.Zero?(Complex?)null:Complex.One/admittance;
                    if(impedance.HasValue&&(!double.IsFinite(impedance.Value.Real)||!double.IsFinite(impedance.Value.Imaginary)))
                        throw new InvalidOperationException("Junction impedance arithmetic is nonfinite.");
                    points.Add(new DiscreteImpedancePoint(frequency,impedance));
                }
                else points.Add(DiscreteImpedancePreview.AtFrequency(equivalent,frequency));
            }
            Points=new ReadOnlyCollection<DiscreteImpedancePoint>(points);
        }
        private static void CheckCoefficients(IEnumerable<ParameterSpec> parameters,double frequency)
        {
            foreach(var p in parameters)
            {
                if(!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)||p.Min>p.Typ||p.Typ>p.Max)
                    throw new InvalidOperationException("Coefficient has invalid finite ordered bounds: "+p.Name);
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new InvalidOperationException("Coefficient outside value validity: "+p.Name);
                if(p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequency))
                    throw new InvalidOperationException("Coefficient outside frequency validity: "+p.Name+"; "+p.FrequencyValidity.DescribeViolation(frequency));
            }
        }
        public static DiscreteBiasedImpedance Sweep(PartTemplate template,PartValue value,double bias,double ambient=25,double minimumHz=10,double maximumHz=1e6,int count=81)
        {
            return new DiscreteBiasedImpedance(template,value,bias,ambient,minimumHz,maximumHz,count);
        }
        public string Describe()
        {
            return Interpretation+"\nBias="+N(BiasState)+" "+BiasUnit+"; ambient="+N(AmbientCelsius)+" degC."
                +(DifferentialStorage.HasValue?"\nDifferential storage="+N(DifferentialStorage.Value):"")
                +(JunctionCurrent.HasValue?"\nJunction DC current="+N(JunctionCurrent.Value)+" A; g="+N(JunctionConductance.Value)+" S":"")
                +"\nNo manufacturer calibration, guaranteed bandwidth, permissible power, amplitude budget or source/probe de-embedding is established.";
        }
        public string ToCsv()
        {
            var text=new StringBuilder("frequency_Hz,state,bias_unit,ambient_degC,open,real_ohm,imag_ohm,magnitude_ohm,phase_deg\n");
            foreach(var p in Points)
            {
                text.Append(N(p.FrequencyHz)).Append(',').Append(N(BiasState)).Append(',').Append(BiasUnit).Append(',').Append(N(AmbientCelsius)).Append(',').Append(p.OpenCircuit?"true":"false");
                text.Append(',').Append(p.Ohms.HasValue?N(p.Ohms.Value.Real):"");
                text.Append(',').Append(p.Ohms.HasValue?N(p.Ohms.Value.Imaginary):"");
                text.Append(',').Append(p.MagnitudeOhms.HasValue?N(p.MagnitudeOhms.Value):"");
                text.Append(',').Append(p.PhaseDegrees.HasValue?N(p.PhaseDegrees.Value):"").Append('\n');
            }
            return text.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
