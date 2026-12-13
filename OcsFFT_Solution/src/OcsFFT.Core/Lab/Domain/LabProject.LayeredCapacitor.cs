using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private const string LayeredCapacitorLaw="parallel-gap-sheet-current-v1";
        private static void AppendLayeredCapacitor(StringBuilder text,LayeredCapacitorModel model)
        {
            text.Append(",\"layeredCapacitor\":{\"law\":").Append(Quote(LayeredCapacitorLaw)).Append(",\"definition\":").Append(Quote(model.Definition)).Append(",\"settings\":{");
            bool first=true;
            foreach(string key in model.Keys) first=AppendParameter(text,key,model[key],first);
            text.Append("}}");
        }
        private static LayeredCapacitorModel ReadLayeredCapacitor(JsonElement passive,string owner)
        {
            if(!passive.TryGetProperty("layeredCapacitor",out var record)) return null;
            RequireLayeredFields(record,new[] {"law","definition","settings"});
            if(ReadString(record,"law")!=LayeredCapacitorLaw) throw new ArgumentException("Unknown layered-capacitor construction law: "+owner);
            string definition=ReadString(record,"definition");
            var keys=LayeredCapacitorModel.KeysFor(definition);
            var settings=record.GetProperty("settings");
            RequireLayeredFields(settings,keys);
            var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in keys) inputs.Add(key,ReadParameter(settings,key,owner));
            return new LayeredCapacitorModel(definition,inputs);
        }
        private static void RequireLayeredFields(JsonElement record,IEnumerable<string> keys)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Layered construction must be an explicit complete object.");
            var remaining=new HashSet<string>(keys,StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!remaining.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate layered construction field: "+field.Name);
            if(remaining.Count!=0) throw new ArgumentException("Incomplete layer inventory/material record; loading never refits a missing physical construction.");
        }
    }
}
