using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private const string DoubleLayerCapacitorLaw="matched-double-layer-v1";
        private static void AppendDoubleLayerCapacitor(StringBuilder text,DoubleLayerCapacitorModel model)
        {
            text.Append(",\"doubleLayerCapacitor\":{\"law\":").Append(Quote(DoubleLayerCapacitorLaw)).Append(",\"definition\":").Append(Quote(model.Definition)).Append(",\"settings\":{");
            bool first=true;
            foreach(string key in DoubleLayerCapacitorModel.Keys) first=AppendParameter(text,key,model[key],first);
            text.Append("}}");
        }
        private static DoubleLayerCapacitorModel ReadDoubleLayerCapacitor(JsonElement passive,string owner)
        {
            if(!passive.TryGetProperty("doubleLayerCapacitor",out var record)) return null;
            RequireDoubleLayerFields(record,new[] {"law","definition","settings"});
            if(ReadString(record,"law")!=DoubleLayerCapacitorLaw) throw new ArgumentException("Unknown double-layer-capacitor construction law: "+owner);
            string definition=ReadString(record,"definition");
            var keys=DoubleLayerCapacitorModel.Keys;
            var settings=record.GetProperty("settings");
            RequireDoubleLayerFields(settings,keys);
            var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in keys) inputs.Add(key,ReadParameter(settings,key,owner));
            return new DoubleLayerCapacitorModel(definition,inputs);
        }
        private static void RequireDoubleLayerFields(JsonElement record,IEnumerable<string> keys)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Oxide construction must be an explicit complete object.");
            var remaining=new HashSet<string>(keys,StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!remaining.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate double-layer construction field: "+field.Name);
            if(remaining.Count!=0) throw new ArgumentException("Incomplete layer inventory/material record; loading never refits a missing physical construction.");
        }
    }
}
