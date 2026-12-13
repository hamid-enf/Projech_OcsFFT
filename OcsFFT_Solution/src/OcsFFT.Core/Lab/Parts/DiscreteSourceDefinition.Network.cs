using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed partial class DiscreteSourceDefinition
    {
        public DiscretePassiveNetwork Network { get; private set; }
        public Provenance NetworkProvenance()
        {
            if(Network==null) throw new InvalidOperationException("No literal source topology is attached.");
            return new Provenance(SourceKind.UserDefined,"Owner-reviewed source topology "+Identity+"; native model "+Network.NativeModel,
                "Electrical source "+ElectricalUrl+"; original byte SHA-256 "+Network.SourceSha256+"; no publisher authentication",null,Revision);
        }
        public DiscreteSourceDefinition WithNetwork(DiscretePassiveNetwork network,bool explicitlyReplaceEquivalent)
        {
            if(network==null||!explicitlyReplaceEquivalent) throw new ArgumentException("Explicit replacement approval and literal native topology are required.");
            if(Family==DiscreteFamily.Diode||Family==DiscreteFamily.Led) throw new ArgumentException("Passive native R/C/L topology cannot replace a semiconductor junction law.");
            if(!network.SourceSha256.Equals(ElectricalSha256,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Selected native file bytes do not match this identity's electrical document digest. Review the source definition, not an unrelated file.");
            using(var original=JsonDocument.Parse(Json)) using(var stream=new MemoryStream())
            {
                using(var writer=new Utf8JsonWriter(stream))
                {
                    writer.WriteStartObject();
                    foreach(var field in original.RootElement.EnumerateObject())
                    {
                        if(field.Name=="network") continue;
                        if(field.Name=="schemaVersion") { writer.WriteNumber("schemaVersion",2); continue; }
                        if(field.Name=="electrical")
                        {
                            writer.WriteStartObject("electrical");
                            foreach(var coefficient in field.Value.EnumerateObject())
                            {
                                if(coefficient.Name=="leakageAcrossPrimary") { writer.WriteBoolean(coefficient.Name,false); continue; }
                                if(coefficient.Name=="passiveCoefficients")
                                {
                                    writer.WriteStartObject(coefficient.Name);
                                    foreach(string key in PassiveModel.Keys) writer.WriteNumber(key,0);
                                    writer.WriteEndObject(); continue;
                                }
                                coefficient.WriteTo(writer);
                            }
                            writer.WriteEndObject(); continue;
                        }
                        field.WriteTo(writer);
                    }
                    writer.WritePropertyName("network");
                    using(var native=JsonDocument.Parse(network.Json)) native.RootElement.WriteTo(writer);
                    writer.WriteEndObject();
                }
                return Parse(Encoding.UTF8.GetString(stream.ToArray()));
            }
        }
        private void ReadNetwork(JsonElement root,PartTemplate template)
        {
            if(!root.TryGetProperty("network",out var native)) return;
            if(template.IsDiode) throw new ArgumentException("Literal passive-network source schema does not represent a diode/LED model.");
            if(_innerLeakage) throw new ArgumentException("Literal native topology owns every branch; no additional legacy leakage flag is allowed.");
            foreach(double coefficient in _coefficients) if(coefficient!=0)
                throw new ArgumentException("Literal native topology cannot be combined with legacy seven-coefficient parasitics; that would double stamp losses/storage.");
            Network=DiscretePassiveNetwork.Read(native,ElectricalSha256);
        }
        public void RequireUnmodifiedNetwork(PartValue value)
        {
            if(Network==null) return;
            if(!ReferenceEquals(value?.SourceDefinition,this)||!HasOriginalElectricalValues(value))
                throw new ArgumentException("Literal source network is not scaled by a nominal label or edited generic equivalent. Restore declared source values or explicitly import a revised native topology.");
        }
    }
}
