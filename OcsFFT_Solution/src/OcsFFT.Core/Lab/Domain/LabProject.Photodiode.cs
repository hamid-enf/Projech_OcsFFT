using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private static void AppendPhotodiodeIllumination(StringBuilder text,PhotodiodeIlluminationModel model)
        {
            text.Append(",\"illumination\":{\"geometry\":{");
            bool first=true;
            foreach(var p in model.GeometryParameters) first=AppendParameter(text,p.Name,p,first);
            text.Append("},\"lines\":["); first=true;
            foreach(var line in model.Lines)
            {
                if(!first) text.Append(','); first=false;
                text.Append('{'); bool firstParameter=true;
                foreach(var p in line.Parameters) firstParameter=AppendParameter(text,p.Name,p,firstParameter);
                text.Append('}');
            }
            text.Append("]}");
        }
        private static void RequireOpticalFields(JsonElement record,params string[] names)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Optical record must be an object.");
            var required=new HashSet<string>(names,StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!required.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate optical field: "+field.Name);
            if(required.Count!=0) throw new ArgumentException("Incomplete explicit optical record.");
        }
        private static PhotodiodeIlluminationModel ReadPhotodiodeIllumination(JsonElement junction,string owner)
        {
            if(!junction.TryGetProperty("illumination",out var record)) return null;
            RequireOpticalFields(record,"geometry","lines");
            var geometry=record.GetProperty("geometry");
            RequireOpticalFields(geometry,"activeArea","incidenceAngle","azimuthAngle","maximumPhotocurrent","maximumFrequency");
            var lines=record.GetProperty("lines");
            if(lines.ValueKind!=JsonValueKind.Array||lines.GetArrayLength()<1||lines.GetArrayLength()>PhotodiodeIlluminationModel.MaximumLines)
                throw new ArgumentException("Explicit bounded nonempty optical spectrum required: "+owner);
            var result=new List<PhotodiodeSpectralLine>();
            foreach(var line in lines.EnumerateArray())
            {
                RequireOpticalFields(line,"wavelength","irradiance","quantumEfficiency","transmission");
                result.Add(new PhotodiodeSpectralLine(ReadParameter(line,"wavelength",owner),ReadParameter(line,"irradiance",owner),
                    ReadParameter(line,"quantumEfficiency",owner),ReadParameter(line,"transmission",owner)));
            }
            return new PhotodiodeIlluminationModel(ReadParameter(geometry,"activeArea",owner),ReadParameter(geometry,"incidenceAngle",owner),
                ReadParameter(geometry,"azimuthAngle",owner),ReadParameter(geometry,"maximumPhotocurrent",owner),ReadParameter(geometry,"maximumFrequency",owner),result);
        }
    }
}
