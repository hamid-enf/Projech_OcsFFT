using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private static void AppendMechanicalTuning(StringBuilder text,MechanicalTuningModel model)
        {
            text.Append(", \"mechanicalTuning\": {\"law\":").Append(Quote(model.Law.ToString())).Append(",\"settings\":{");
            bool first=true;
            foreach(string key in model.Keys) first=AppendParameter(text,key,model[key],first);
            text.Append("}}");
        }
        private static MechanicalTuningModel ReadMechanicalTuning(JsonElement passive,string owner)
        {
            if(!passive.TryGetProperty("mechanicalTuning",out var record)) return null;
            RequireMechanicalFields(record,"law","settings");
            string name=ReadString(record,"law");
            if(!Enum.TryParse(name,false,out MechanicalTuningKind law)||law.ToString()!=name||!Enum.IsDefined(typeof(MechanicalTuningKind),law))
                throw new ArgumentException("Unknown explicit mechanical law for "+owner);
            var settings=record.GetProperty("settings");
            var keys=law==MechanicalTuningKind.AnnularSectorCapacitor?MechanicalTuningModel.CapacitorKeys:MechanicalTuningModel.InductorKeys;
            var expected=new List<string>(keys);
            RequireMechanicalFields(settings,expected.ToArray());
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in keys) parameters.Add(key,ReadParameter(settings,key,owner));
            return new MechanicalTuningModel(law,parameters);
        }
        private static void RequireMechanicalFields(JsonElement record,params string[] fields)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Mechanical tuning requires an explicit object, not a null/default.");
            var allowed=new HashSet<string>(fields,StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!allowed.Contains(field.Name)||!seen.Add(field.Name)) throw new ArgumentException("Unknown/duplicate mechanical tuning field: "+field.Name);
            if(seen.Count!=allowed.Count) throw new ArgumentException("Mechanical tuning settings are incomplete; no fitted defaults are invented on load.");
        }
    }
}
