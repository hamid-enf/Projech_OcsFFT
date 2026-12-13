using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class LabProject
    {
        private const string FilmRollLaw="two-foil-local-field-v1";
        private static void AppendFilmRoll(StringBuilder text,FilmRollModel model)
        {
            text.Append(",\"filmRoll\":{\"law\":").Append(Quote(FilmRollLaw)).Append(",\"definition\":").Append(Quote(model.Definition)).Append(",\"settings\":{");
            bool first=true;
            foreach(string key in FilmRollModel.Keys) first=AppendParameter(text,key,model[key],first);
            text.Append("}}");
        }
        private static FilmRollModel ReadFilmRoll(JsonElement passive,string owner)
        {
            if(!passive.TryGetProperty("filmRoll",out var record)) return null;
            RequireFilmFields(record,new[] {"law","definition","settings"});
            if(ReadString(record,"law")!=FilmRollLaw)
                throw new ArgumentException("Unknown foil/film construction law: "+owner);
            var settings=record.GetProperty("settings");
            var keys=new List<string>(FilmRollModel.Keys);
            RequireFilmFields(settings,keys.ToArray());
            var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in keys) inputs.Add(key,ReadParameter(settings,key,owner));
            return new FilmRollModel(ReadString(record,"definition"),inputs);
        }
        private static void RequireFilmFields(JsonElement record,string[] names)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Physical film record must be a complete object.");
            var remaining=new HashSet<string>(names,StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if(!remaining.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate foil/film field: "+field.Name);
            if(remaining.Count!=0) throw new ArgumentException("Incomplete film geometry; no inferred foil/film fit is fabricated on load.");
        }
    }
}
