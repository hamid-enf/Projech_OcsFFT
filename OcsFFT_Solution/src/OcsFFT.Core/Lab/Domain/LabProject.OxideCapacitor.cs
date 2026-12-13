using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private const string OxideCapacitorLaw="effective-oxide-transport-v1";
        private static void AppendOxideCapacitor(StringBuilder text,OxideCapacitorModel model)
        {
            text.Append(",\"oxideCapacitor\":{\"law\":").Append(Quote(OxideCapacitorLaw)).Append(",\"definition\":").Append(Quote(model.Definition)).Append(",\"settings\":{");
            bool first=true;
            foreach(string key in model.Keys) first=AppendParameter(text,key,model[key],first);
            text.Append("}}");
        }
        private static OxideCapacitorModel ReadOxideCapacitor(JsonElement passive,string owner)
        {
            if(!passive.TryGetProperty("oxideCapacitor",out var record)) return null;
            RequireOxideFields(record,new[] {"law","definition","settings"});
            if(ReadString(record,"law")!=OxideCapacitorLaw) throw new ArgumentException("Unknown oxide-capacitor construction law: "+owner);
            string definition=ReadString(record,"definition");
            var keys=OxideCapacitorModel.KeysFor(definition);
            var settings=record.GetProperty("settings");
            RequireOxideFields(settings,keys);
            var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in keys) inputs.Add(key,ReadParameter(settings,key,owner));
            return new OxideCapacitorModel(definition,inputs);
        }
        private static void RequireOxideFields(JsonElement record,IEnumerable<string> keys)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Oxide construction must be an explicit complete object.");
            var remaining=new HashSet<string>(keys,StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!remaining.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate oxide construction field: "+field.Name);
            if(remaining.Count!=0) throw new ArgumentException("Incomplete layer inventory/material record; loading never refits a missing physical construction.");
        }
    }
}
