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
        public double Kelvin { get; }
        public double ReferenceKelvin { get; }
        [JsonIgnore] public DiodeModel Model { get; }
        [JsonConstructor]
        public InfrastructureJunctionLaw(RetainedPhysicalScalar saturationCurrent,RetainedPhysicalScalar emission,RetainedPhysicalScalar seriesResistance,IReadOnlyList<RetainedPhysicalScalar> extensionParameters,bool symmetricBreakdown,string basis,double kelvin,double referenceKelvin)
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
                extension=new JunctionExtension(Find("BV").RequireExact("V"),Find("IBV").RequireExact("A"),Find("VbrSlope").RequireExact("V"),Find("BVtemp").RequireExact("V/K"),Find("Iphoto").RequireExact("A"),Find("Vmin").RequireExact("V"),Find("Vmax").RequireExact("V"),basis,symmetricBreakdown);
                if(extension.HasOpticalDrive) throw new ArgumentException("Illumination needs an independent optical energy/collection law; conduction-only infrastructure cannot discard it.");
            }
            else if(symmetricBreakdown) throw new ArgumentException("Symmetric clamp must retain its explicit breakdown construction.");
            SaturationCurrent=saturationCurrent??throw new ArgumentException("Actual saturation current required.");
            Emission=emission??throw new ArgumentException("Actual emission coefficient required; no implicit n=1 substitution.");
            SeriesResistance=seriesResistance??throw new ArgumentException("Explicit actual series resistance required, including declared zero.");
            var emissionParameter=Emission.RequireExact(Emission.Unit);
            if(emissionParameter.Unit!=""&&emissionParameter.Unit!="1") throw new ArgumentException("Junction emission must be dimensionless.");
            Model=new DiodeModel(SaturationCurrent.RequireExact("A"),emissionParameter,SeriesResistance.RequireExact("ohm"),kelvin,referenceKelvin,extension);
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
            if(extension?.Rgb!=null||extension?.Depletion!=null||extension?.Diffusion!=null||extension?.Pin!=null||extension?.Illumination!=null||extension?.HasOpticalDrive==true)
                throw new ArgumentException("This junction owns RGB, depletion/diffusion, independent PIN carriers or optical collection. Its complete dynamic/terminal model must not be replaced by conduction-only infrastructure.");
            return new InfrastructureJunctionLaw(RetainedPhysicalScalar.Exact(value.Primary),RetainedPhysicalScalar.Exact(value.Source),RetainedPhysicalScalar.Exact(value.SeriesResistance),
                extension?.ConductionParameters.Select(RetainedPhysicalScalar.Exact).ToArray(),extension?.SymmetricBreakdown??false,extension?.Basis??"Retained actual Shockley Is/n/Rs; reverse-breakdown validity remains independently refused",ambientCelsius+273.15,300);
        }
        public double Current(double terminalVoltage,out double conductance,bool strict)
        {
            if(strict) Model.CheckValidity(terminalVoltage);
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
        }
    }
}
