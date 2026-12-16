using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed partial class DiscreteSourceDefinition
    {
        private readonly object _templateCacheGate = new object();
        private PartTemplate _originalTemplate;
        private PartTemplate _modifiedTemplate;

        public PartValue CreateValue()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId(BaseDefinition));
            var receipt=new Provenance(SourceKind.UserDefined,
                "Owner-reviewed source identity "+Identity+"; definition text SHA-256 "+Sha256,
                "Electrical: "+ElectricalUrl+" SHA-256 "+ElectricalSha256+" / "+ElectricalLocator,null,Revision);
            var primary=new ParameterSpec(template.IsDiode?"Is":template.Symbol,template.Unit,_minimum,_nominal,_maximum,receipt);
            if(template.IsDiode)
                return new PartValue(primary,ParameterSpec.Exact("n","",_emission,receipt),
                    ParameterSpec.Exact("Rs","ohm",_seriesResistance,receipt),sourceDefinition:this);
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            for(int i=0;i<PassiveModel.Keys.Count;i++)
            {
                string key=PassiveModel.Keys[i];
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                parameters.Add(key,ParameterSpec.Exact(key,unit,_coefficients[i],receipt));
            }
            var model=new PassiveModel(template.Kind,Technology,false,parameters,leakageAcrossPrimary:_innerLeakage);
            return new PartValue(primary,passive:model,sourceDefinition:this);
        }
        public void RequireBase(ComponentDefinitionId definition)
        {
            if(definition.Value!=BaseDefinition)
                throw new ArgumentException("Source-bound part base definition does not match the component. No family/package substitution.");
        }
        public bool HasOriginalElectricalValues(PartValue value)
        {
            if(value?.Primary==null||value.Junction!=null||value.Magnetic!=null||value.Primary.Min!=_minimum||value.Primary.Typ!=_nominal||value.Primary.Max!=_maximum)
                return false;
            var template=PartLibrary.Find(new ComponentDefinitionId(BaseDefinition));
            if(value.Primary.Unit!=template.Unit) return false;
            if(template.IsDiode)
                return value.Passive==null&&ExactValue(value.Source,_emission,"")&&ExactValue(value.SeriesResistance,_seriesResistance,"ohm");
            if(value.Source!=null||value.SeriesResistance!=null||value.Passive==null||value.Passive.Ideal||value.Passive.Kind!=template.Kind
                ||value.Passive.LeakageAcrossPrimary!=_innerLeakage||value.Passive.Thermal!=null||value.Passive.Temperature!=null||value.Passive.NonlinearStorage!=null)
                return false;
            for(int i=0;i<PassiveModel.Keys.Count;i++)
            {
                var parameter=value.Passive[PassiveModel.Keys[i]];
                if(parameter.Min!=_coefficients[i]||parameter.Typ!=_coefficients[i]||parameter.Max!=_coefficients[i]) return false;
            }
            return true;
        }
        private static bool ExactValue(ParameterSpec parameter,double number,string unit)
        {
            return parameter!=null&&parameter.Unit==unit&&parameter.Min==number&&parameter.Typ==number&&parameter.Max==number;
        }
        public PartTemplate ResolveTemplate(PartValue value)
        {
            bool original = HasOriginalElectricalValues(value);
            PartTemplate cached = original ? _originalTemplate : _modifiedTemplate;
            if (cached != null) return cached;

            lock (_templateCacheGate)
            {
                cached = original ? _originalTemplate : _modifiedTemplate;
                if (cached != null) return cached;

                var basis = PartLibrary.Find(new ComponentDefinitionId(BaseDefinition));
                var created = new PartTemplate(basis.Definition,
                    Manufacturer + " · " + PartNumber + " [source asserted]",
                    basis.Symbol, basis.Unit, basis.Default, false, basis.Kind,
                    basis.ReferencePrefix, basis.Pins, basis.Category, Footprint,
                    basis.IsDiode, basis.DiodeEmission, basis.DiodeSeriesResistance,
                    Technology + (original
                        ? " [declared coefficients]"
                        : " [MODIFIED electrical values]"));
                if (original) _originalTemplate = created;
                else _modifiedTemplate = created;
                return created;
            }
        }
        public string Describe(PartValue value=null)
        {
            var text=new StringBuilder();
            text.AppendLine("SOURCE-ASSERTED EXACT DISCRETE IDENTITY — NOT MANUFACTURER AUTHENTICATED");
            text.AppendLine(Identity);
            text.Append("Family / technology: ").Append(Family).Append(" / ").AppendLine(Technology);
            text.Append("Supported base definition: ").AppendLine(BaseDefinition);
            text.Append("Definition text SHA-256: ").AppendLine(Sha256);
            text.Append("Revision: ").AppendLine(Revision);
            text.Append("Permission assertion: ").AppendLine(Permission);
            text.Append("Electrical document: ").AppendLine(ElectricalUrl);
            text.Append("Electrical SHA-256 / locator: ").Append(ElectricalSha256).Append(" / ").AppendLine(ElectricalLocator);
            text.Append("Mechanical document: ").AppendLine(MechanicalUrl);
            text.Append("Mechanical SHA-256 / locator: ").Append(MechanicalSha256).Append(" / ").AppendLine(MechanicalLocator);
            text.Append("Conditions: ").AppendLine(Conditions);
            text.Append("Limitations: ").AppendLine(Limitations);
            text.Append("Declared body L×W×H [mm]: ").Append(Mm(Footprint.BodyLengthM)).Append(" × ").Append(Mm(Footprint.BodyWidthM)).Append(" × ").AppendLine(Mm(Footprint.BodyHeightM));
            text.Append("Declared placement pitch [mm]: ").AppendLine(Mm(Footprint.PinPitchM));
            text.Append("Declared lead diameter [mm]: ").AppendLine(Mm(Footprint.LeadDiameterM));
            if(value!=null)
                text.AppendLine(HasOriginalElectricalValues(value)?"Current numeric coefficients match the declared source definition. This is not independent verification of transcription or validity.":
                    "MODIFIED ELECTRICAL MODEL: current numeric coefficients/laws differ from the declared source definition. Source identity/geometry remains historical context, not a claim that these edited values are the original commercial model.");
            if(Network!=null)
            {
                text.AppendLine(Network.Describe());
                text.AppendLine(DiscreteNetworkTopologyAudit.Inspect(Network).Describe());
                text.AppendLine("The declared primary min/nominal/max is an identity label, not an independently stamped or scalable main R/C/L. Native branch values define the entire actual terminal network. Legacy parasitics are explicitly zero to prevent double stamping.");
            }
            text.AppendLine("Document digests are supplied metadata until bytes are explicitly checked. Nominal body geometry, not a full tolerance/courtyard/marking model. No automatic source fetch, curve fit, hidden parasitic estimate, failure law or manufacturer qualification. All parameter provenance is UserDefined.");
            return text.ToString();
        }
        private static string Mm(double value)
        {
            return (value*1000).ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
