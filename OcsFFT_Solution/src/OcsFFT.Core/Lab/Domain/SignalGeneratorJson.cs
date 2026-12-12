using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    internal static class SignalGeneratorJson
    {
        public static string Write(SignalGenerator generator)
        {
            var rows=new List<object>();
            foreach(var c in generator.Channels) rows.Add(new {number=c.Number,settings=c.Settings,
                positive=DcPowerSupplyJson.Location(c.Positive),negative=DcPowerSupplyJson.Location(c.Negative)});
            return JsonSerializer.Serialize(rows);
        }
        public static SignalGenerator Read(JsonElement rows,BreadboardWorkspace boards,BreadboardSeatMap seats,DcPowerSupply supply)
        {
            try
            {
                if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()!=4) throw new ArgumentException("Generator needs exactly four channels.");
                var generator=new SignalGenerator(); var seen=new HashSet<int>();
                foreach(var row in rows.EnumerateArray())
                {
                    int number=row.GetProperty("number").GetInt32();
                    if(!seen.Add(number)) throw new ArgumentException("Duplicate generator channel.");
                    var c=generator.Channel(number);
                    c.Configure(JsonSerializer.Deserialize<GeneratorSettings>(row.GetProperty("settings").GetRawText()));
                    c.Attach(true,DcPowerSupplyJson.ReadLocation(row.GetProperty("positive"),boards));
                    c.Attach(false,DcPowerSupplyJson.ReadLocation(row.GetProperty("negative"),boards));
                }
                generator.ValidateLocations(boards,seats,supply);
                return generator;
            }
            catch(Exception ex) when(ex is KeyNotFoundException||ex is FormatException||ex is OverflowException||ex is JsonException)
            { throw new ArgumentException("Malformed generator settings: "+ex.Message,ex); }
        }
    }
}
