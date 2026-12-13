using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MaterialStoragePoint
    {
        public double State { get; }
        public double DifferentialValue { get; }
        public double StoredChargeOrFlux { get; }
        public double StoredEnergyJoules { get; }
        public double IdealReferenceEnergyJoules { get; }
        public double DifferentialFraction { get; }
        internal MaterialStoragePoint(double nominal,double state,NonlinearStorageModel law)
        {
            law?.ValidateState(state);
            State=state;
            DifferentialValue=law==null?nominal:law.Differential(nominal,state);
            StoredChargeOrFlux=law==null?nominal*state:law.Storage(nominal,state);
            StoredEnergyJoules=law==null?.5*nominal*state*state:law.Energy(nominal,state);
            IdealReferenceEnergyJoules=.5*nominal*state*state;
            DifferentialFraction=DifferentialValue/nominal;
            foreach(double number in new[]{State,DifferentialValue,StoredChargeOrFlux,StoredEnergyJoules,IdealReferenceEnergyJoules,DifferentialFraction})
                if(!double.IsFinite(number)) throw new InvalidOperationException("Material characteristic arithmetic is nonfinite; no partial curve published.");
            if(DifferentialValue<=0||StoredEnergyJoules<0)
                throw new InvalidOperationException("Material characteristic violates positive differential storage/energy contract.");
        }
    }
    /// <summary>Reads the saved passive model. No coefficient is inferred from
    /// a family label, silhouette, part number or color.</summary>
    public sealed class MaterialStorageCharacteristic
    {
        public ElementKind Kind { get; }
        public string Technology { get; }
        public double AmbientCelsius { get; }
        public double OriginalNominal { get; }
        public double AdjustedNominal { get; }
        public double MinimumState { get; }
        public double MaximumState { get; }
        public bool HasNonlinearLaw { get; }
        public bool HasTemperatureLaw { get; }
        public bool IsExplicitIdeal { get; }
        public double? MaximumAbsoluteState { get; }
        public double? Knee { get; }
        public double? ResidualFraction { get; }
        public string StateUnit { get { return Kind==ElementKind.Capacitor?"V":"A"; } }
        public string DifferentialUnit { get { return Kind==ElementKind.Capacitor?"F":"H"; } }
        public string StorageUnit { get { return Kind==ElementKind.Capacitor?"C":"Wb-turn"; } }
        public IReadOnlyList<MaterialStoragePoint> Points { get; }
        public IReadOnlyList<ParameterSpec> Coefficients { get; }
        private MaterialStorageCharacteristic(PartValue value,double minimum,double maximum,double ambient,int count)
        {
            if(value?.Primary==null||value.Source!=null||value.Junction!=null)
                throw new ArgumentException("Material curve needs an explicitly configured passive C/L model.");
            if(value.SourceDefinition?.Network!=null) throw new ArgumentException("Literal multi-branch source topology has multiple independent storage states; no scalar main-value material curve is substituted.");
            if(value.Magnetic!=null) throw new ArgumentException("Shared magnetic energy needs all winding currents; a scalar storage curve is not the assembly model.");
            var model=value.Passive??IdealStorage(value.Primary);
            if(model.Kind!=ElementKind.Capacitor&&model.Kind!=ElementKind.Inductor)
                throw new ArgumentException("Material curve is Q(V) for capacitors or flux(I) for inductors, not resistor self-heating.");
            if(!double.IsFinite(ambient)||ambient<=-273.15||ambient>2000)
                throw new ArgumentException("Ambient must be finite and within the supported absolute-temperature budget.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum||Math.Abs(minimum)>1e6||Math.Abs(maximum)>1e6)
                throw new ArgumentException("Material state endpoints must be finite, ordered and within the 1e6 V/A numeric ceiling; not a safety rating.");
            if(count<3||count>1025) throw new ArgumentException("Material curve needs 3..1025 samples.");
            model.Tuning?.ValidatePrimary(value.Primary);
            var primary=model.Temperature==null?value.Primary:model.Temperature.AtAmbient(value.Primary,ambient);
            if(primary.Unit!=(model.Kind==ElementKind.Capacitor?"F":"H")||!double.IsFinite(primary.Typ)||primary.Typ<=0)
                throw new ArgumentException("Material curve requires a positive finite primary in its exact SI unit.");
            var specification=new List<ParameterSpec> {value.Primary};
            specification.AddRange(model.Parameters);
            if(model.NonlinearStorage!=null) specification.AddRange(model.NonlinearStorage.Parameters);
            if(model.Temperature!=null) specification.Add(model.Temperature.Coefficient);
            foreach(var parameter in specification)
            {
                if(!double.IsFinite(parameter.Min)||!double.IsFinite(parameter.Typ)||!double.IsFinite(parameter.Max)
                    ||parameter.Min>parameter.Typ||parameter.Typ>parameter.Max)
                    throw new ArgumentException("Material coefficient has invalid finite ordered bounds: "+parameter.Name);
                if(parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ))
                    throw new InvalidOperationException("Material coefficient lies outside its declared value interval: "+parameter.Name);
            }
            var law=model.NonlinearStorage;
            law?.ValidateState(minimum); law?.ValidateState(maximum);
            var points=new List<MaterialStoragePoint>(count);
            for(int i=0;i<count;i++)
            {
                double state=i==0?minimum:i==count-1?maximum:minimum+(maximum-minimum)*i/(count-1);
                points.Add(new MaterialStoragePoint(primary.Typ,state,law));
            }
            Kind=model.Kind; Technology=model.Technology;
            AmbientCelsius=ambient; OriginalNominal=value.Primary.Typ; AdjustedNominal=primary.Typ;
            MinimumState=minimum; MaximumState=maximum;
            HasNonlinearLaw=law!=null; HasTemperatureLaw=model.Temperature!=null; IsExplicitIdeal=model.Ideal;
            MaximumAbsoluteState=law?.MaximumAbsoluteState.Typ;
            Knee=law?.Knee.Typ; ResidualFraction=law?.ResidualFraction.Typ;
            Points=new ReadOnlyCollection<MaterialStoragePoint>(points);
            var coefficients=new List<ParameterSpec>();
            if(law!=null) coefficients.AddRange(law.Parameters);
            if(model.Temperature!=null) coefficients.Add(model.Temperature.Coefficient);
            Coefficients=new ReadOnlyCollection<ParameterSpec>(coefficients);
        }
        private static PassiveModel IdealStorage(ParameterSpec primary)
        {
            ElementKind kind;
            if(primary.Unit=="F") kind=ElementKind.Capacitor;
            else if(primary.Unit=="H") kind=ElementKind.Inductor;
            else throw new ArgumentException("Linear storage needs an explicit primary unit F or H.");
            var coefficients=new Dictionary<string,ParameterSpec>();
            var provenance=new Provenance(SourceKind.UserDefined,"Exact zero coefficients represent the saved bare ideal primitive; no physical parasitics are estimated.");
            foreach(var key in PassiveModel.Keys)
            {
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                coefficients.Add(key,ParameterSpec.Exact(key,unit,0,provenance));
            }
            return new PassiveModel(kind,"Bare ideal storage primitive; no parasitic/material law saved",true,coefficients);
        }
        public static MaterialStorageCharacteristic Sample(PartValue value,double minimum,double maximum,double ambientCelsius=25,int count=129)
        {
            return new MaterialStorageCharacteristic(value,minimum,maximum,ambientCelsius,count);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("EXPLICIT PASSIVE MATERIAL STORAGE — NOT ACCEPTED CIRCUIT DATA");
            text.AppendLine(Technology);
            text.AppendLine("Ambient: "+N(AmbientCelsius)+" degC; nominal: "+N(OriginalNominal)+" "+DifferentialUnit
                +"; adjusted zero-state value: "+N(AdjustedNominal)+" "+DifferentialUnit);
            text.AppendLine("State: "+N(MinimumState)+" .. "+N(MaximumState)+" "+StateUnit);
            if(HasNonlinearLaw)
            {
                text.AppendLine("Reversible monotone law with knee="+N(Knee.Value)+" "+StateUnit+", differential residual="+N(ResidualFraction.Value));
                text.AppendLine("Accepted |state| <= "+N(MaximumAbsoluteState.Value)+" "+StateUnit+"; this is a model interval, not a breakdown/current/damage rating.");
            }
            else text.AppendLine("No nonlinear bias/saturation law is attached. This curve stays linear even if a family name suggests a nonlinear material.");
            if(!HasTemperatureLaw) text.AppendLine("No ambient temperature law is attached; changing preview ambient does not invent a temperature coefficient.");
            text.AppendLine("Energy is integral state*dStorage; differential C/L times state²/2 is not used for nonlinear energy.");
            text.AppendLine("Dashed/reference ideal energy uses the same ambient-adjusted nominal, not a second physical element.");
            text.AppendLine("This is the internal storage primitive only. Terminal ESR/DCR, ESL, leakage, core-loss equivalent and dielectric absorption are separate network elements.");
            text.AppendLine("No hysteresis, remanence, frequency-dependent material permeability, magnetic coupling, aging, irreversible damage or manufacturer qualification is inferred.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var text=new StringBuilder("state_"+StateUnit+",differential_"+DifferentialUnit+",storage_"+StorageUnit+",integrated_energy_J,ideal_reference_energy_J,differential_over_zero_state,ambient_degC\n");
            foreach(var point in Points)
            {
                text.Append(N(point.State)).Append(',');
                text.Append(N(point.DifferentialValue)).Append(',');
                text.Append(N(point.StoredChargeOrFlux)).Append(',');
                text.Append(N(point.StoredEnergyJoules)).Append(',');
                text.Append(N(point.IdealReferenceEnergyJoules)).Append(',');
                text.Append(N(point.DifferentialFraction)).Append(',');
                text.Append(N(AmbientCelsius)).Append('\n');
            }
            return text.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
