using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class RetainedPhysicalScalar
    {
        public string Name { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Selected { get; }
        public double Maximum { get; }
        public SourceKind Source { get; }
        public string Reference { get; }
        public string Page { get; }
        public string Revision { get; }
        public double? UncertaintyPercent { get; }
        [JsonConstructor]
        public RetainedPhysicalScalar(string name,string unit,double minimum,double selected,double maximum,SourceKind source,string reference,string page,string revision,double? uncertaintyPercent)
        {
            if(string.IsNullOrWhiteSpace(name)||name.Length>200||unit==null||unit.Length>40)
                throw new ArgumentException("Bounded attributed dimensional scalar required.");
            if(!double.IsFinite(minimum)||!double.IsFinite(selected)||!double.IsFinite(maximum)||minimum>selected||selected>maximum)
                throw new ArgumentException("Ordered finite original physical scalar interval required.");
            if(!Enum.IsDefined(source)||string.IsNullOrWhiteSpace(reference)||reference.Length>4000||page?.Length>1000||revision?.Length>1000)
                throw new ArgumentException("Original attributed physical scalar evidence required.");
            if(uncertaintyPercent.HasValue&&(!double.IsFinite(uncertaintyPercent.Value)||uncertaintyPercent.Value<0))
                throw new ArgumentException("Finite nonnegative stated uncertainty required when present.");
            if((source==SourceKind.Estimated||source==SourceKind.CurveExtracted)&&!(uncertaintyPercent>0))
                throw new ArgumentException("Estimated/extracted retained input must preserve original positive stated uncertainty; no replacement uncertainty is invented.");
            if(name!=name.Trim()||unit!=unit.Trim())
                throw new ArgumentException("Exact retained coefficient identity/unit cannot contain ambiguous outer whitespace.");
            Name=name;
            Unit=unit;
            Minimum=minimum;
            Selected=selected;
            Maximum=maximum;
            Source=source;
            Reference=reference;
            Page=page??"";
            Revision=revision??"";
            UncertaintyPercent=uncertaintyPercent;
        }
        public static RetainedPhysicalScalar Exact(ParameterSpec parameter)
        {
            if(parameter==null||!parameter.IsExact||parameter.FrequencyValidity!=null)
                throw new ArgumentException("Exact unrestricted-transient attributed coefficient required; no nominal or frequency-qualified substitution.");
            if(parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ))
                throw new ArgumentException("Retained physical coefficient is outside its declared scalar validity.");
            var p=parameter.Provenance??throw new ArgumentException("Original physical coefficient evidence required.");
            return new RetainedPhysicalScalar(parameter.Name,parameter.Unit,parameter.Min,parameter.Typ,parameter.Max,p.Source,p.Reference,p.PageOrFigure,p.Revision,p.UncertaintyPct);
        }
        public ParameterSpec RequireExact(string unit)
        {
            if(Unit!=unit||Minimum!=Selected||Maximum!=Selected)
                throw new ArgumentException("Constitutive law needs an exact retained "+unit+" coefficient; typical is not a limit.");
            var provenance=new Provenance(Source,Reference,Page,UncertaintyPercent,Revision);
            return ParameterSpec.Exact(Name,Unit,Selected,provenance);
        }
    }
    public sealed class InfrastructureStorageLaw
    {
        public ElementKind Kind { get; }
        public RetainedPhysicalScalar Knee { get; }
        public RetainedPhysicalScalar ResidualFraction { get; }
        public RetainedPhysicalScalar MaximumState { get; }
        private readonly NonlinearStorageModel _law;
        [JsonConstructor]
        public InfrastructureStorageLaw(ElementKind kind,RetainedPhysicalScalar knee,RetainedPhysicalScalar residualFraction,RetainedPhysicalScalar maximumState)
        {
            if(kind!=ElementKind.Capacitor&&kind!=ElementKind.Inductor)
                throw new ArgumentException("Independent nonlinear storage must be a charge-voltage or flux-current law.");
            string unit=kind==ElementKind.Capacitor?"V":"A";
            _law=new NonlinearStorageModel(kind,knee?.RequireExact(unit),residualFraction?.RequireExact("1"),maximumState?.RequireExact(unit));
            Kind=kind;
            Knee=knee;
            ResidualFraction=residualFraction;
            MaximumState=maximumState;
        }
        public static InfrastructureStorageLaw From(NonlinearStorageModel model)
        {
            if(model==null) return null;
            if(model.Depletion!=null||model.Diffusion!=null)
                throw new ArgumentException("Junction depletion/diffusion has independent electrical terminals/laws and cannot masquerade as a passive material curve.");
            return new InfrastructureStorageLaw(model.Kind,RetainedPhysicalScalar.Exact(model.Knee),RetainedPhysicalScalar.Exact(model.ResidualFraction),RetainedPhysicalScalar.Exact(model.MaximumAbsoluteState));
        }
        public double Storage(double nominal,double state) => _law.Storage(nominal,state);
        public double Differential(double nominal,double state) => _law.Differential(nominal,state);
        public void Validate(double state) => _law.ValidateState(state);
        public double Energy(double nominal,double state,bool strict=true)
        {
            if(strict) return _law.Energy(nominal,state);
            // Newton trials can exceed the accepted domain. The algebraic
            // energy expression stays finite without certifying the trial.
            if(!double.IsFinite(nominal)||nominal<=0||!double.IsFinite(state)) throw new ArgumentException("Finite trial storage state required.");
            double ratio=state/Knee.Selected;
            double energy=.5*nominal*(ResidualFraction.Selected*state*state+(1-ResidualFraction.Selected)*Knee.Selected*Knee.Selected*Math.Log(1+ratio*ratio));
            if(!double.IsFinite(energy)) throw new InvalidOperationException("Trial field energy exceeds finite support.");
            return energy;
        }
        public double StepDefect(double nominal,double before,double after,bool strict=true)
        {
            double energy=Energy(nominal,after,strict)-Energy(nominal,before,strict);
            return after*(Storage(nominal,after)-Storage(nominal,before))-energy;
        }
        public IEnumerable<RetainedPhysicalScalar> Coefficients()
        {
            yield return Knee;
            yield return ResidualFraction;
            yield return MaximumState;
        }
    }
    public sealed class InfrastructureThermalLaw
    {
        public RetainedPhysicalScalar NominalResistance { get; }
        public RetainedPhysicalScalar TemperatureCoefficient { get; }
        public RetainedPhysicalScalar ThermalResistance { get; }
        public RetainedPhysicalScalar ThermalCapacity { get; }
        public RetainedPhysicalScalar MaximumCelsius { get; }
        public double AmbientCelsius { get; }
        [JsonIgnore] public double InitialKelvin => AmbientCelsius+273.15;
        [JsonIgnore] public double CeilingKelvin => MaximumCelsius.Selected+273.15;
        [JsonIgnore] public double TimeConstant => ThermalResistance.Selected*ThermalCapacity.Selected;
        [JsonConstructor]
        public InfrastructureThermalLaw(RetainedPhysicalScalar nominalResistance,RetainedPhysicalScalar temperatureCoefficient,RetainedPhysicalScalar thermalResistance,RetainedPhysicalScalar thermalCapacity,RetainedPhysicalScalar maximumCelsius,double ambientCelsius)
        {
            var nominal=nominalResistance?.RequireExact("ohm")??throw new ArgumentException("Retained primary resistance required.");
            var tcr=temperatureCoefficient?.RequireExact("1/K")??throw new ArgumentException("Retained primary TCR required.");
            var model=new ResistorThermalModel(thermalResistance?.RequireExact("K/W"),thermalCapacity?.RequireExact("J/K"),maximumCelsius?.RequireExact("degC"));
            if(!double.IsFinite(ambientCelsius)||ambientCelsius<=-273.15||ambientCelsius>model.MaximumCelsius.Typ||nominal.Typ<=0)
                throw new ArgumentException("Actual ambient and primary resistance must lie inside the retained thermal law.");
            foreach(double celsius in new[] {ambientCelsius,model.MaximumCelsius.Typ})
                if(1+tcr.Typ*(celsius-25)<=0) throw new ArgumentException("TCR would produce nonpositive resistance over accepted heating support.");
            NominalResistance=nominalResistance;
            TemperatureCoefficient=temperatureCoefficient;
            ThermalResistance=thermalResistance;
            ThermalCapacity=thermalCapacity;
            MaximumCelsius=maximumCelsius;
            AmbientCelsius=ambientCelsius;
        }
        public static InfrastructureThermalLaw From(ResistorThermalBinding binding)
        {
            if(binding==null) return null;
            return new InfrastructureThermalLaw(RetainedPhysicalScalar.Exact(binding.Nominal),RetainedPhysicalScalar.Exact(binding.Tcr),RetainedPhysicalScalar.Exact(binding.Model.Resistance),RetainedPhysicalScalar.Exact(binding.Model.Capacity),RetainedPhysicalScalar.Exact(binding.Model.MaximumCelsius),binding.AmbientCelsius);
        }
        public double Resistance(double kelvin)
        {
            double factor=1+TemperatureCoefficient.Selected*(kelvin-273.15-25);
            double resistance=NominalResistance.Selected*factor;
            if(!double.IsFinite(resistance)||resistance<=0) throw new InvalidOperationException("TCR trial produced a nonpositive/nonfinite primary resistor; extrapolation refused.");
            return resistance;
        }
        public void Validate(double kelvin)
        {
            if(!double.IsFinite(kelvin)||kelvin<InitialKelvin-1e-7||kelvin>CeilingKelvin+1e-7)
                throw new InvalidOperationException("Accepted resistor temperature is outside its explicit ambient-to-model-ceiling support; no damage/aging law is fabricated.");
            Resistance(kelvin);
        }
        public double Stored(double kelvin) => ThermalCapacity.Selected*(kelvin-InitialKelvin);
        public double AmbientWatts(double kelvin) => (kelvin-InitialKelvin)/ThermalResistance.Selected;
        public double Residual(double previousKelvin,double kelvin,double watts,double seconds)
        {
            if(!double.IsFinite(seconds)||seconds<=0||!double.IsFinite(watts)||watts<0) throw new ArgumentException("Accepted positive thermal interval and nonnegative Joule heat required.");
            return ThermalCapacity.Selected*(kelvin-previousKelvin)/seconds-watts+AmbientWatts(kelvin);
        }
        public IEnumerable<RetainedPhysicalScalar> Coefficients()
        {
            yield return NominalResistance;
            yield return TemperatureCoefficient;
            yield return ThermalResistance;
            yield return ThermalCapacity;
            yield return MaximumCelsius;
        }
    }
}
