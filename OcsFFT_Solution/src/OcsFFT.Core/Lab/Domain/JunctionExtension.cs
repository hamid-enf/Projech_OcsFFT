using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Explicit conduction extension, not a recovery/charge model.
    /// Breakdown is a monotone soft knee; photocurrent is imposed optical DC.</summary>
    public sealed class JunctionExtension
    {
        public ParameterSpec BreakdownVoltage { get; }
        public ParameterSpec BreakdownCurrent { get; }
        public ParameterSpec BreakdownSlope { get; }
        public ParameterSpec BreakdownTemperatureCoefficient { get; }
        public ParameterSpec Photocurrent { get; }
        public ParameterSpec MinimumVoltage { get; }
        public ParameterSpec MaximumVoltage { get; }
        public string Basis { get; }
        public RgbLedModel Rgb { get; }
        public JunctionDepletionModel Depletion { get; }
        public JunctionDiffusionModel Diffusion { get; }
        public PinCarrierModel Pin { get; }
        public PhotodiodeIlluminationModel Illumination { get; }
        public bool SymmetricBreakdown { get; }
        public bool HasBreakdown { get { return BreakdownVoltage.Typ>0; } }
        public bool HasOpticalDrive { get { return Photocurrent.Typ>0; } }
        public IEnumerable<ParameterSpec> ConductionParameters
        {
            get { return new[]{BreakdownVoltage,BreakdownCurrent,BreakdownSlope,BreakdownTemperatureCoefficient,Photocurrent,MinimumVoltage,MaximumVoltage}; }
        }
        public IEnumerable<ParameterSpec> Parameters
        {
            get
            {
                foreach(var p in ConductionParameters) yield return p;
                if(Depletion!=null) foreach(var p in Depletion.Parameters) yield return p;
                if(Diffusion!=null) foreach(var p in Diffusion.Parameters) yield return p;
                if(Pin!=null) foreach(var p in Pin.Parameters) yield return p;
                if(Rgb!=null) foreach(var p in Rgb.Parameters) yield return p;
                if(Illumination!=null) foreach(var p in Illumination.Parameters) yield return p;
            }
        }
        public JunctionExtension(ParameterSpec breakdownVoltage,ParameterSpec breakdownCurrent,ParameterSpec breakdownSlope,
            ParameterSpec breakdownTemperatureCoefficient,ParameterSpec photocurrent,ParameterSpec minimumVoltage,ParameterSpec maximumVoltage,string basis,bool symmetricBreakdown=false,JunctionDepletionModel depletion=null,RgbLedModel rgb=null,JunctionDiffusionModel diffusion=null,PinCarrierModel pin=null,PhotodiodeIlluminationModel illumination=null)
        {
            if(breakdownVoltage?.Name!="BV"||breakdownCurrent?.Name!="IBV"||breakdownSlope?.Name!="VbrSlope"
                ||breakdownTemperatureCoefficient?.Name!="BVtemp"||photocurrent?.Name!="Iphoto"||minimumVoltage?.Name!="Vmin"||maximumVoltage?.Name!="Vmax")
                throw new ArgumentException("Junction extension parameter names are part of its versioned field contract.");
            Check(breakdownVoltage,"V",false);
            Check(breakdownCurrent,"A",false);
            Check(breakdownSlope,"V",false);
            Check(breakdownTemperatureCoefficient,"V/K",true);
            Check(photocurrent,"A",false);
            Check(minimumVoltage,"V",true);
            Check(maximumVoltage,"V",true);
            if(string.IsNullOrWhiteSpace(basis)||basis.Length>1024) throw new ArgumentException("Extended junction needs an explicit attributed model basis.");
            if(minimumVoltage.Typ>=maximumVoltage.Typ||minimumVoltage.Typ>0||maximumVoltage.Typ<0)
                throw new ArgumentException("Junction validity interval must be ordered and include zero terminal voltage.");
            if(illumination!=null)
            {
                illumination.RequirePhotocurrent(photocurrent);
                if(symmetricBreakdown||rgb!=null||diffusion!=null||pin!=null||breakdownVoltage.Max!=0)
                    throw new ArgumentException("Spectral photodiode collection excludes symmetric/RGB/injection/PIN/avalanche models.");
            }
            Illumination=illumination;
            bool enabled=breakdownVoltage.Typ>0;
            if(enabled!=(breakdownCurrent.Typ>0)||enabled!=(breakdownSlope.Typ>0))
                throw new ArgumentException("Breakdown requires BV, knee current and slope all positive, or all explicitly zero.");
            if(!enabled&&breakdownTemperatureCoefficient.Typ!=0)
                throw new ArgumentException("A disabled breakdown cannot carry an active breakdown temperature law.");
            if(enabled&&(breakdownVoltage.Min<=0||breakdownCurrent.Min<=0||breakdownSlope.Min<=0))
                throw new ArgumentException("Every breakdown parameter bound must stay positive.");
            if(breakdownSlope.Max>1000||breakdownVoltage.Max>1e6||breakdownCurrent.Max>1e3||photocurrent.Max>1e3
                ||Math.Abs(minimumVoltage.Typ)>1e6||Math.Abs(maximumVoltage.Typ)>1e6)
                throw new ArgumentException("Junction extension exceeds finite supported numeric budgets.");
            if(symmetricBreakdown&&(!enabled||photocurrent.Typ!=0))
                throw new ArgumentException("A symmetric clamp requires enabled breakdown and no optical current; it replaces the forward PN conduction law.");
            if(minimumVoltage.Max>0||maximumVoltage.Min<0||minimumVoltage.Max>=maximumVoltage.Min)
                throw new ArgumentException("All terminal interval coefficient bounds must contain zero and remain ordered.");
            if(!enabled&&(breakdownVoltage.Max!=0||breakdownCurrent.Max!=0||breakdownSlope.Max!=0||breakdownTemperatureCoefficient.Min!=0||breakdownTemperatureCoefficient.Max!=0))
                throw new ArgumentException("Disabled breakdown must be explicitly zero across its coefficient bounds.");
            if(symmetricBreakdown&&photocurrent.Max!=0)
                throw new ArgumentException("Symmetric clamp does not admit uncertain nonzero imposed optical current.");
            foreach(var parameter in new[]{breakdownVoltage,breakdownCurrent,breakdownSlope,breakdownTemperatureCoefficient,photocurrent,minimumVoltage,maximumVoltage})
            {
                if(parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ))
                    throw new ArgumentException("Extended junction coefficient lies outside its attributed value interval: "+parameter.Name);
                if(parameter.FrequencyValidity!=null)
                {
                    double lower=parameter.FrequencyValidity.Min??0;
                    double upper=parameter.FrequencyValidity.Max??double.MaxValue;
                    if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower<0||upper<lower)
                        throw new ArgumentException("Invalid extended junction frequency interval: "+parameter.Name);
                }
            }
            if(depletion!=null&&(symmetricBreakdown||enabled||maximumVoltage.Typ!=0||minimumVoltage.Typ<depletion.MinimumVoltage.Typ))
                throw new ArgumentException("Reverse depletion storage requires no breakdown, no symmetry and a terminal interval contained in [depletion minimum, 0].");
            if(rgb!=null&&(depletion!=null||enabled||symmetricBreakdown||photocurrent.Max!=0))
                throw new ArgumentException("RGB currently supports three forward electrical junctions only, not a shared breakdown/optical/charge law.");
            if(diffusion!=null&&(depletion!=null||rgb!=null||enabled||symmetricBreakdown||photocurrent.Max!=0
                ||minimumVoltage.Typ<diffusion.MinimumVoltage.Typ||maximumVoltage.Typ>diffusion.MaximumVoltage.Typ))
                throw new ArgumentException("Diffusion charge requires a standalone forward/reverse PN law within its declared voltage interval, without optical/breakdown/RGB/depletion extensions.");
            if(pin!=null&&(diffusion!=null||depletion!=null||rgb!=null||enabled||symmetricBreakdown||photocurrent.Max!=0
                ||minimumVoltage.Typ<pin.MinimumVoltage.Typ||maximumVoltage.Typ>pin.MaximumVoltage.Typ))
                throw new ArgumentException("PIN independent carrier control excludes simultaneous breakdown, optical, RGB and quasi-static charge laws, and requires contained voltage limits.");
            Pin=pin;
            Diffusion=diffusion;
            Rgb=rgb;
            Depletion=depletion;
            SymmetricBreakdown=symmetricBreakdown;
            BreakdownVoltage=breakdownVoltage; BreakdownCurrent=breakdownCurrent; BreakdownSlope=breakdownSlope;
            BreakdownTemperatureCoefficient=breakdownTemperatureCoefficient; Photocurrent=photocurrent;
            MinimumVoltage=minimumVoltage; MaximumVoltage=maximumVoltage; Basis=basis;
        }
        private static void Check(ParameterSpec parameter,string unit,bool signed)
        {
            if(parameter==null||parameter.Unit!=unit||!double.IsFinite(parameter.Min)||!double.IsFinite(parameter.Typ)||!double.IsFinite(parameter.Max)
                ||parameter.Min>parameter.Typ||parameter.Typ>parameter.Max||(!signed&&parameter.Min<0))
                throw new ArgumentException("Invalid attributed junction extension parameter in "+unit+".");
        }
        public void CheckFrequency(double frequencyHz)
        {
            if(!double.IsFinite(frequencyHz)||frequencyHz<0)
                throw new ArgumentException("Junction frequency must be finite and nonnegative.");
            Illumination?.CheckFrequency(frequencyHz); Depletion?.CheckFrequency(frequencyHz); Diffusion?.CheckFrequency(frequencyHz); Pin?.CheckFrequency(frequencyHz);
            foreach(var parameter in Parameters)
            {
                if(parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ))
                    throw new InvalidOperationException("Junction coefficient "+parameter.Name+" is outside its attributed value validity.");
                if(frequencyHz>0&&parameter.FrequencyValidity!=null&&!parameter.FrequencyValidity.Contains(frequencyHz))
                    throw new InvalidOperationException("Junction coefficient "+parameter.Name+" is outside its attributed frequency interval.");
            }
        }
        public void CheckTemperature(double kelvin,double referenceKelvin)
        {
            if(!double.IsFinite(kelvin)||!double.IsFinite(referenceKelvin)||kelvin<=0||referenceKelvin<=0)
                throw new ArgumentException("Junction extension temperatures must be finite absolute kelvin.");
            BreakdownAt(kelvin,referenceKelvin);
            CheckFrequency(0);
        }
        public bool IsNumericalBreakdownContinuation(double junctionVoltage,double kelvin,double referenceKelvin)
        {
            if(!double.IsFinite(junctionVoltage)) throw new ArgumentException("Junction voltage must be finite.");
            if(!HasBreakdown) return false;
            double reverse=SymmetricBreakdown?Math.Abs(junctionVoltage):-junctionVoltage;
            return reverse>BreakdownAt(kelvin,referenceKelvin)+40*BreakdownSlope.Typ;
        }
        public double BreakdownAt(double kelvin,double referenceKelvin)
        {
            double result=BreakdownVoltage.Typ+BreakdownTemperatureCoefficient.Typ*(kelvin-referenceKelvin);
            if(HasBreakdown&&(!double.IsFinite(result)||result<=0))
                throw new InvalidOperationException("Explicit breakdown temperature law gives a nonpositive/nonfinite knee voltage.");
            return result;
        }
        public void CheckVoltage(double voltage)
        {
            if(!double.IsFinite(voltage)||voltage<MinimumVoltage.Typ||voltage>MaximumVoltage.Typ)
                throw new InvalidOperationException("Extended junction terminal voltage is outside its explicit model interval; no damage or extrapolated safety result is invented.");
        }
        public JunctionExtension WithoutRgb()
        {
            return Rgb==null?this:new JunctionExtension(BreakdownVoltage,BreakdownCurrent,BreakdownSlope,BreakdownTemperatureCoefficient,
                Photocurrent,MinimumVoltage,MaximumVoltage,Basis,SymmetricBreakdown,Depletion,diffusion:Diffusion,pin:Pin,illumination:Illumination);
        }
        public JunctionExtension WithOpticalDrive(double incidentWatts,double responsivityAmpsPerWatt,Provenance provenance)
        {
            if(Illumination!=null) throw new InvalidOperationException("Edit the explicit spectral illumination settings instead of replacing geometry-owned photocurrent.");
            if(!double.IsFinite(incidentWatts)||!double.IsFinite(responsivityAmpsPerWatt)||incidentWatts<0||responsivityAmpsPerWatt<0)
                throw new ArgumentException("Optical drive requires nonnegative finite incident watts and responsivity A/W.");
            double current=incidentWatts*responsivityAmpsPerWatt;
            if(!double.IsFinite(current)) throw new ArgumentException("Optical drive arithmetic overflow.");
            return new JunctionExtension(BreakdownVoltage,BreakdownCurrent,BreakdownSlope,BreakdownTemperatureCoefficient,
                ParameterSpec.Exact("Iphoto","A",current,provenance),MinimumVoltage,MaximumVoltage,
                Basis+"; optical DC drive from explicit incident W × responsivity A/W",SymmetricBreakdown,Depletion,Rgb,Diffusion,Pin);
        }
        public JunctionExtension WithIllumination(PhotodiodeIlluminationModel illumination)
        {
            if(illumination==null) throw new ArgumentNullException(nameof(illumination));
            return new JunctionExtension(BreakdownVoltage,BreakdownCurrent,BreakdownSlope,BreakdownTemperatureCoefficient,
                illumination.Photocurrent(),MinimumVoltage,MaximumVoltage,Basis,SymmetricBreakdown,Depletion,Rgb,Diffusion,Pin,illumination);
        }
        public static JunctionExtension Educational(double bv,double kneeCurrent,double slope,double photo,double minimum,double maximum,string basis,bool symmetricBreakdown=false)
        {
            var provenance=new Provenance(SourceKind.Estimated,"Educational extended junction; NOT a manufacturer-qualified device. "+basis,null,100);
            return new JunctionExtension(ParameterSpec.Exact("BV","V",bv,provenance),ParameterSpec.Exact("IBV","A",kneeCurrent,provenance),
                ParameterSpec.Exact("VbrSlope","V",slope,provenance),ParameterSpec.Exact("BVtemp","V/K",0,provenance),
                ParameterSpec.Exact("Iphoto","A",photo,provenance),ParameterSpec.Exact("Vmin","V",minimum,provenance),
                ParameterSpec.Exact("Vmax","V",maximum,provenance),basis,symmetricBreakdown);
        }
        public string Describe()
        {
            return (Illumination==null?"":Illumination.Describe()+"\n")+(Pin==null?"":Pin.Describe()+"\n")+(Diffusion==null?"":Diffusion.Describe()+"\n")+(Rgb==null?"":Rgb.Describe()+"\n")+(Depletion==null?"":Depletion.Describe()+"\n")+(SymmetricBreakdown?"Symmetric two-terminal clamp; PN Is/n are inactive; no anode/cathode polarity. ":"")+"Explicit conduction extension: "+Basis+"\nBreakdown "+(HasBreakdown?N(BreakdownVoltage.Typ)+" V at "+N(BreakdownCurrent.Typ)+" A; slope scale "+N(BreakdownSlope.Typ)+" V":"disabled")
                +"; photocurrent "+N(Photocurrent.Typ)+" A cathode→anode; terminal interval ["+N(MinimumVoltage.Typ)+", "+N(MaximumVoltage.Typ)+"] V."
                +"\nNo calibrated recovery time, dynamic TVS energy rating, self-heating or optical spectral response. Diffusion/depletion storage exists only when its explicit law is attached; unsupported PIN transport is not inferred.";
        }
        private static string N(double value) { return value.ToString("G9",CultureInfo.InvariantCulture); }
    }
}
