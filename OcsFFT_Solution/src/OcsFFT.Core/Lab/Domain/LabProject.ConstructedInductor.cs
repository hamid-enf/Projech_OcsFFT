using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private const string ConstructedInductorLaw="series-reluctance-printed-stack-v1";
        private static void AppendConstructedInductor(StringBuilder text,ConstructedInductorModel model)
        {
            text.Append(",\"constructedInductor\":{\"law\":").Append(Quote(ConstructedInductorLaw)).Append(",\"definition\":").Append(Quote(model.Definition)).Append(",\"settings\":{");
            bool first=true;
            foreach(string key in ConstructedInductorModel.Keys) first=AppendParameter(text,key,model[key],first);
            text.Append("}}");
        }
        private static ConstructedInductorModel ReadConstructedInductor(JsonElement passive,string owner)
        {
            if(!passive.TryGetProperty("constructedInductor",out var record)) return null;
            RequireConstructedInductorFields(record,new[] {"law","definition","settings"});
            if(ReadString(record,"law")!=ConstructedInductorLaw) throw new ArgumentException("Unknown constructed-inductor construction law: "+owner);
            string definition=ReadString(record,"definition");
            var keys=ConstructedInductorModel.Keys;
            var settings=record.GetProperty("settings");
            RequireConstructedInductorFields(settings,keys);
            var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in keys) inputs.Add(key,ReadParameter(settings,key,owner));
            return new ConstructedInductorModel(definition,inputs);
        }
        private static void RequireConstructedInductorFields(JsonElement record,IEnumerable<string> keys)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Constructed inductor construction must be an explicit complete object.");
            var remaining=new HashSet<string>(keys,StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!remaining.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate constructed-inductor construction field: "+field.Name);
            if(remaining.Count!=0) throw new ArgumentException("Incomplete layer inventory/material record; loading never refits a missing physical construction.");
        }
    }
}
