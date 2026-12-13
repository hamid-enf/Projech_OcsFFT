using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private static void AppendParameterConstraints(StringBuilder text,ParameterSpec parameter)
        {
            if(!string.IsNullOrEmpty(parameter.Provenance.PageOrFigure))
                text.Append(", \"pageOrFigure\": ").Append(Quote(parameter.Provenance.PageOrFigure));
            if(!string.IsNullOrEmpty(parameter.Provenance.Revision))
                text.Append(", \"revision\": ").Append(Quote(parameter.Provenance.Revision));
            if(parameter.Validity!=null) AppendParameterRange(text,"validity",parameter.Validity);
            if(parameter.FrequencyValidity!=null) AppendParameterRange(text,"frequencyValidity",parameter.FrequencyValidity);
        }
        private static void AppendParameterRange(StringBuilder text,string key,ValidityRange range)
        {
            if(range==null) throw new ArgumentNullException(nameof(range));
            if(range.Min.HasValue&&!double.IsFinite(range.Min.Value)||range.Max.HasValue&&!double.IsFinite(range.Max.Value)
                ||range.Min.HasValue&&range.Max.HasValue&&range.Min.Value>range.Max.Value)
                throw new ArgumentException("Project parameter range needs finite ordered optional endpoints.");
            text.Append(", ").Append(Quote(key)).Append(": {\"quantity\":").Append(Quote(range.Quantity))
                .Append(",\"unit\":").Append(Quote(range.Unit)).Append(",\"min\":").Append(range.Min.HasValue?Number(range.Min.Value):"null")
                .Append(",\"max\":").Append(range.Max.HasValue?Number(range.Max.Value):"null").Append('}');
        }
        private static ParameterSpec RestoreParameterConstraints(JsonElement record,ParameterSpec parameter,string owner)
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!seen.Add(field.Name)) throw new ArgumentException("Duplicate parameter field for "+owner+": "+field.Name);
            if(record.TryGetProperty("validity",out var valueRange)) parameter.Validity=ReadParameterRange(valueRange,owner);
            if(record.TryGetProperty("frequencyValidity",out var frequencyRange))
            {
                var range=ReadParameterRange(frequencyRange,owner);
                if(range.Quantity!="frequency"||range.Unit!="Hz"||!range.Min.HasValue||!range.Max.HasValue)
                    throw new ArgumentException("Frequency validity needs explicit frequency/Hz dimension and two finite endpoints: "+owner);
                parameter.ValidWithinFrequency(range.Min.Value,range.Max.Value);
            }
            return parameter;
        }
        private static ValidityRange ReadParameterRange(JsonElement record,string owner)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Parameter validity must be an explicit range object: "+owner);
            var keys=new HashSet<string>(new[] {"quantity","unit","min","max"},StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!keys.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate validity field: "+owner+" / "+field.Name);
            if(keys.Count!=0) throw new ArgumentException("Incomplete parameter validity range: "+owner);
            if(record.GetProperty("quantity").ValueKind!=JsonValueKind.String||record.GetProperty("unit").ValueKind!=JsonValueKind.String)
                throw new ArgumentException("Parameter validity dimension must be text: "+owner);
            return new ValidityRange(ReadString(record,"quantity"),ReadString(record,"unit"),
                ReadRangeEndpoint(record.GetProperty("min"),owner),ReadRangeEndpoint(record.GetProperty("max"),owner));
        }
        private static double? ReadRangeEndpoint(JsonElement value,string owner)
        {
            if(value.ValueKind==JsonValueKind.Null) return null;
            if(value.ValueKind!=JsonValueKind.Number||!value.TryGetDouble(out double number)||!double.IsFinite(number))
                throw new ArgumentException("Range endpoint must be a finite number or explicit null: "+owner);
            return number;
        }
        private static string OptionalParameterText(JsonElement record,string key,string owner)
        {
            if(!record.TryGetProperty(key,out var field)) return "";
            if(field.ValueKind!=JsonValueKind.String) throw new ArgumentException("Parameter attribution field must be text: "+owner+" / "+key);
            return field.GetString();
        }
    }
}
