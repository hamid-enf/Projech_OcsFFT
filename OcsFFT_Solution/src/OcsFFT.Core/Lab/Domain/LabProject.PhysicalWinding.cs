using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private static void AppendPhysicalWinding(StringBuilder text,WoundInductorModel model)
        {
            text.Append(",\"physicalWinding\":{\"definition\":").Append(Quote(model.Definition));
            text.Append(",\"law\":").Append(Quote(model.Law.ToString())).Append(",\"settings\":{");
            bool first=true;
            foreach(string key in WoundInductorModel.Keys) first=AppendParameter(text,key,model[key],first);
            text.Append("}}");
        }
        private static WoundInductorModel ReadPhysicalWinding(JsonElement passive,string owner)
        {
            if(!passive.TryGetProperty("physicalWinding",out var record)) return null;
            RequireWindingFields(record,new[] {"definition","law","settings"});
            string definition=ReadString(record,"definition");
            string name=ReadString(record,"law");
            if(!Enum.TryParse(name,false,out WoundInductorKind law)||law.ToString()!=name||!Enum.IsDefined(typeof(WoundInductorKind),law))
                throw new ArgumentException("Unknown physical winding law: "+owner);
            var settings=record.GetProperty("settings");
            var keys=new List<string>(WoundInductorModel.Keys);
            RequireWindingFields(settings,keys.ToArray());
            var values=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in keys) values.Add(key,ReadParameter(settings,key,owner));
            return new WoundInductorModel(definition,law,values);
        }
        private static void RequireWindingFields(JsonElement record,string[] names)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Physical winding record must be a complete explicit object.");
            var remaining=new HashSet<string>(names,StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!remaining.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate winding field: "+field.Name);
            if(remaining.Count!=0) throw new ArgumentException("Incomplete physical winding record; geometry is not fitted from a nominal value on load.");
        }
    }
}
