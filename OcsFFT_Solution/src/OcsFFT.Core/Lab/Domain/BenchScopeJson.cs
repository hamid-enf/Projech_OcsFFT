using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    internal static class BenchScopeJson
    {
        public static string Write(BenchOscilloscope scope)
        {
            var channels=new List<object>();
            foreach(var c in scope.Channels) channels.Add(new {number=c.Number,settings=c.Settings,
                tip=DcPowerSupplyJson.Location(c.Tip),ground=DcPowerSupplyJson.Location(c.Ground)});
            return JsonSerializer.Serialize(new {settings=scope.Settings,inputTopology=scope.InputTopology,channels});
        }
        public static BenchOscilloscope Read(JsonElement value,BreadboardWorkspace boards,BreadboardSeatMap seats,DcPowerSupply supply,SignalGenerator generator)
        {
            try
            {
                var scope=new BenchOscilloscope(); scope.Configure(JsonSerializer.Deserialize<ScopeAcquisitionSettings>(value.GetProperty("settings").GetRawText()));
                JsonElement topology;
                if(value.TryGetProperty("inputTopology",out topology)) scope.ConfigureInputTopology(JsonSerializer.Deserialize<ScopeInputTopology>(topology.GetRawText()));
                var channels=value.GetProperty("channels");
                if(channels.ValueKind!=JsonValueKind.Array||channels.GetArrayLength()!=4) throw new ArgumentException("Scope needs exactly four channels.");
                var seen=new HashSet<int>();
                foreach(var row in channels.EnumerateArray())
                {
                    int number=row.GetProperty("number").GetInt32(); if(!seen.Add(number)) throw new ArgumentException("Duplicate scope channel.");
                    var c=scope.Channel(number); c.Configure(JsonSerializer.Deserialize<ScopeChannelSettings>(row.GetProperty("settings").GetRawText()));
                    c.Attach(true,DcPowerSupplyJson.ReadLocation(row.GetProperty("tip"),boards));
                    c.Attach(false,DcPowerSupplyJson.ReadLocation(row.GetProperty("ground"),boards));
                }
                scope.ValidateLocations(boards,seats,supply,generator); return scope;
            }
            catch(Exception ex) when(ex is KeyNotFoundException||ex is FormatException||ex is OverflowException||ex is JsonException)
            { throw new ArgumentException("Malformed scope settings: "+ex.Message,ex); }
        }
    }
}
