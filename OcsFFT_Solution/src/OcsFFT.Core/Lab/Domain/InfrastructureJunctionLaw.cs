using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class InfrastructureJunctionLaw
    {
        public RetainedPhysicalScalar SaturationCurrent { get; }
        public RetainedPhysicalScalar Emission { get; }
        public RetainedPhysicalScalar SeriesResistance { get; }
        public IReadOnlyList<RetainedPhysicalScalar> ExtensionParameters { get; }
        public bool SymmetricBreakdown { get; }
        public string Basis { get; }
        public InfrastructureJunctionDynamics Dynamics { get; }
        public InfrastructureJunctionOptics Optics { get; }
        [JsonIgnore] public DiffusionChargeLaw DiffusionLaw { get; }
        [JsonIgnore] public PinCarrierLaw PinLaw { get; }
        public double Kelvin { get; }
        public double ReferenceKelvin { get; }
        [JsonIgnore] public DiodeModel Model { get; }
        [JsonConstructor]
        public InfrastructureJunctionLaw(RetainedPhysicalScalar saturationCurrent,RetainedPhysicalScalar emission,RetainedPhysicalScalar seriesResistance,IReadOnlyList<RetainedPhysicalScalar> extensionParameters,bool symmetricBreakdown,string basis,double kelvin,double referenceKelvin,InfrastructureJunctionDynamics dynamics=null,InfrastructureJunctionOptics optics=null)
        {
            if(string.IsNullOrWhiteSpace(basis)||basis.Length>4000||!double.IsFinite(kelvin)||!double.IsFinite(referenceKelvin)||kelvin<=0||referenceKelvin<=0)
                throw new ArgumentException("Explicit attributed conduction basis and absolute junction/reference temperatures required.");
            var coefficients=extensionParameters?.ToArray()??Array.Empty<RetainedPhysicalScalar>();
            if(coefficients.Any(p=>p==null)||coefficients.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=coefficients.Length)
                throw new ArgumentException("Distinct complete retained junction extension coefficients required.");
            JunctionExtension extension=null;
            if(coefficients.Length>0)
            {
                if(coefficients.Length!=7) throw new ArgumentException("All seven independent conduction-extension parameters required.");
                RetainedPhysicalScalar Find(string name) => coefficients.SingleOrDefault(p=>p.Name==name)??throw new ArgumentException("Missing actual junction parameter: "+name);
                extension=new JunctionExtension(Find("BV").RequireExact("V"),Find("IBV").RequireExact("A"),Find("VbrSlope").RequireExact("V"),Find("BVtemp").RequireExact("V/K"),Find("Iphoto").RequireExact("A"),Find("Vmin").RequireExact("V"),Find("Vmax").RequireExact("V"),basis,symmetricBreakdown,depletion:dynamics?.Depletion,diffusion:dynamics?.Diffusion,pin:dynamics?.Pin,illumination:optics?.Model);
                if(extension.HasOpticalDrive&&optics==null) throw new ArgumentException("Photocurrent must retain its original independent spectral collection authority.");
            }
            else if(symmetricBreakdown) throw new ArgumentException("Symmetric clamp must retain its explicit breakdown construction.");
            if(coefficients.Length==0&&(dynamics!=null||optics!=null)) throw new ArgumentException("Junction dynamics/optics require their original full terminal validity extension.");
            Dynamics=dynamics;
            Optics=optics;
            SaturationCurrent=saturationCurrent??throw new ArgumentException("Actual saturation current required.");
            Emission=emission??throw new ArgumentException("Actual emission coefficient required; no implicit n=1 substitution.");
            SeriesResistance=seriesResistance??throw new ArgumentException("Explicit actual series resistance required, including declared zero.");
            var emissionParameter=Emission.RequireExact(Emission.Unit);
            if(emissionParameter.Unit!=""&&emissionParameter.Unit!="1") throw new ArgumentException("Junction emission must be dimensionless.");
            Model=new DiodeModel(SaturationCurrent.RequireExact("A"),emissionParameter,SeriesResistance.RequireExact("ohm"),kelvin,referenceKelvin,extension);
            DiffusionLaw=dynamics?.Diffusion==null?null:new DiffusionChargeLaw(dynamics.Diffusion,Model);
            PinLaw=dynamics?.Pin==null?null:new PinCarrierLaw(dynamics.Pin,Model);
            ExtensionParameters=Array.AsReadOnly(coefficients);
            SymmetricBreakdown=symmetricBreakdown;
            Basis=basis;
            Kelvin=kelvin;
            ReferenceKelvin=referenceKelvin;
        }
        public static InfrastructureJunctionLaw From(PartValue value,double ambientCelsius)
        {
            if(value==null||value.Primary==null||value.Source==null||value.SeriesResistance==null||value.Passive!=null||value.SourceDefinition!=null||value.Magnetic!=null||value.Potentiometer!=null)
                throw new ArgumentException("Complete independent actual junction Is/n/Rs construction required.");
            var extension=value.Junction;
            if(extension?.Rgb!=null||(extension?.HasOpticalDrive==true&&extension?.Illumination==null))
                throw new ArgumentException("RGB must compile three original color/common branches; imposed photocurrent without original spectral authority is not retained by this optical adapter.");
            return new InfrastructureJunctionLaw(RetainedPhysicalScalar.Exact(value.Primary),RetainedPhysicalScalar.Exact(value.Source),RetainedPhysicalScalar.Exact(value.SeriesResistance),
                extension?.ConductionParameters.Select(RetainedPhysicalScalar.Exact).ToArray(),extension?.SymmetricBreakdown??false,extension?.Basis??"Retained actual Shockley Is/n/Rs; no avalanche-breakdown behavior is claimed without an explicit junction extension",ambientCelsius+273.15,300,InfrastructureJunctionDynamics.From(extension),InfrastructureJunctionOptics.From(extension?.Illumination));
        }
        public double Current(double terminalVoltage,out double conductance,bool strict)
        {
            if(PinLaw!=null) throw new ArgumentException("Independent PIN current requires its actual accepted population; no equilibrium population is guessed from terminal voltage.");
            if(strict)
            {
                Model.CheckValidity(terminalVoltage);
                Dynamics?.Depletion?.ValidateState(terminalVoltage);
                DiffusionLaw?.ValidateState(terminalVoltage);
            }
            double current=Model.Current(terminalVoltage,out conductance);
            if(!double.IsFinite(current)||!double.IsFinite(conductance)||conductance<0)
                throw new InvalidOperationException("Actual junction returned a nonfinite/nonmonotone conduction point.");
            return current;
        }
        public bool UsesContinuation(double terminalVoltage,double current)
        {
            double junctionVoltage=terminalVoltage-current*SeriesResistance.Selected;
            bool forward=Model.Extension?.SymmetricBreakdown!=true&&junctionVoltage>Model.CriticalVoltage;
            bool reverse=Model.Extension?.IsNumericalBreakdownContinuation(junctionVoltage,Kelvin,ReferenceKelvin)??false;
            return forward||reverse;
        }
        public IEnumerable<RetainedPhysicalScalar> Coefficients()
        {
            yield return SaturationCurrent;
            yield return Emission;
            yield return SeriesResistance;
            foreach(var coefficient in ExtensionParameters) yield return coefficient;
            if(Dynamics!=null) foreach(var coefficient in Dynamics.Parameters) yield return coefficient;
            if(Optics!=null) foreach(var coefficient in Optics.Coefficients()) yield return coefficient;
        }
    }
}
