using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    internal static class DcPowerSupplyJson
    {
        public static string Write(DcPowerSupply supply)
        {
            var rows=new List<object>();
            foreach(var c in supply.Channels)
                rows.Add(new { number=c.Number, range=c.Settings.Range.ToString(), voltage=c.Settings.Voltage,
                    currentLimit=c.Settings.CurrentLimit, outputResistance=c.Settings.OutputResistance,
                    outputCapacitance=c.Settings.OutputCapacitanceFarads,noiseRms=c.Settings.NoiseRmsVolts,
                    noiseKnotRate=c.Settings.NoiseKnotRateHz,noiseSeed=c.Settings.NoiseSeed,
                    overVoltage=c.Settings.OverVoltage, enabled=c.Settings.Enabled,
                    ocp=c.Settings.TripOnOverCurrent, bondNegative=c.Settings.BondNegativeToGround,
                    trip=c.Trip.ToString(), positive=Location(c.Positive), negative=Location(c.Negative) });
            return JsonSerializer.Serialize(rows);
        }
        internal static object Location(BreadboardContactLocation? tip)
        {
            if(!tip.HasValue) return null;
            var h=tip.Value;
            return new { board=h.BoardId.Value, strip=h.StripId.Value, position=h.Position, kind=h.Kind.ToString() };
        }
        internal static BreadboardContactLocation? ReadLocation(JsonElement value,BreadboardWorkspace boards)
        {
            if(value.ValueKind==JsonValueKind.Null) return null;
            BreadboardContactKind kind;
            if(!Enum.TryParse(value.GetProperty("kind").GetString(),out kind)||!Enum.IsDefined(typeof(BreadboardContactKind),kind))
                throw new ArgumentException("Invalid supply contact kind.");
            var location=new BreadboardContactLocation(new BoardId(value.GetProperty("board").GetString()),
                new NetId(value.GetProperty("strip").GetString()),value.GetProperty("position").GetInt32(),kind);
            BreadboardInstance board; double x,y;
            if(!boards.TryGet(location.BoardId,out board)||!board.Definition.TryGetHolePosition(location,out x,out y))
                throw new ArgumentException("Supply tip does not identify a physical hole.");
            return location;
        }
        public static DcPowerSupply Read(JsonElement rows,BreadboardWorkspace boards,BreadboardSeatMap seats)
        {
            try { return ReadRows(rows,boards,seats); }
            catch(Exception ex) when(ex is KeyNotFoundException || ex is FormatException || ex is OverflowException || ex is InvalidOperationException)
            { throw new ArgumentException("Malformed DC supply channel: "+ex.Message,ex); }
        }
        private static double OptionalNumber(JsonElement row,string key,double fallback)
        { return row.TryGetProperty(key,out var value)?value.GetDouble():fallback; }
        private static DcPowerSupply ReadRows(JsonElement rows,BreadboardWorkspace boards,BreadboardSeatMap seats)
        {
            if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()!=4)
                throw new ArgumentException("DC supply requires exactly four channels.");
            var supply=new DcPowerSupply(); var numbers=new HashSet<int>();
            foreach(var row in rows.EnumerateArray())
            {
                int number=row.GetProperty("number").GetInt32();
                if(!numbers.Add(number)) throw new ArgumentException("Duplicate supply channel.");
                var c=supply.Channel(number); DcSupplyRange range; DcSupplyTrip trip;
                if(!Enum.TryParse(row.GetProperty("range").GetString(),out range)
                    ||!Enum.TryParse(row.GetProperty("trip").GetString(),out trip)||!Enum.IsDefined(typeof(DcSupplyTrip),trip))
                    throw new ArgumentException("Invalid supply range or protection state.");
                c.Configure(new DcSupplySettings(range,row.GetProperty("voltage").GetDouble(),
                    row.GetProperty("currentLimit").GetDouble(),row.GetProperty("outputResistance").GetDouble(),
                    row.GetProperty("overVoltage").GetDouble(),row.GetProperty("enabled").GetBoolean(),
                    row.GetProperty("ocp").GetBoolean(),row.GetProperty("bondNegative").GetBoolean(),
                    OptionalNumber(row,"outputCapacitance",0),OptionalNumber(row,"noiseRms",0),OptionalNumber(row,"noiseKnotRate",10000),
                    row.TryGetProperty("noiseSeed",out var seed)?seed.GetUInt32():1));
                for(int end=0;end<2;end++)
                {
                    var h=ReadLocation(row.GetProperty(end==0?"positive":"negative"),boards);
                    if(h.HasValue&&(supply.IsOccupied(h.Value)||seats.IsOccupied(h.Value)||boards.IsJumperHoleOccupied(h.Value)))
                        throw new ArgumentException("Supply tip shares an occupied hole.");
                    c.Attach(end==0,h);
                }
                c.Trip=trip;
            }
            return supply;
        }
    }
}
