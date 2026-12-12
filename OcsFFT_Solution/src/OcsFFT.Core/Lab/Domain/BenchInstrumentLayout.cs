using System;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Presentation-only bench placement; never changes circuit contacts.</summary>
    public sealed class BenchInstrumentLayout
    {
        private readonly double[] _x={.125,-.405,-.145};
        private readonly double[] _y={.132,.132,.132};
        public static int Index(string id)
        { return id=="$supply"?0:id=="$generator"?1:id=="$scope"?2:throw new ArgumentException("Unknown bench instrument."); }
        public double X(string id) { return _x[Index(id)]; }
        public double Y(string id) { return _y[Index(id)]; }
        public bool TryPlace(string id,double x,double y)
        {
            int n=Index(id); double half=n==1?.118:.109;
            if(double.IsNaN(x)||double.IsInfinity(x)||double.IsNaN(y)||double.IsInfinity(y)
                ||Math.Abs(x)+half>.98||Math.Abs(y)+.051>.67) return false;
            for(int i=0;i<3;i++) if(i!=n&&Math.Abs(x-_x[i])<half+(i==1?.118:.109)+.012&&Math.Abs(y-_y[i])<.114) return false;
            _x[n]=x; _y[n]=y; return true;
        }
        public BenchInstrumentLayout Clone()
        { var v=new BenchInstrumentLayout(); Array.Copy(_x,v._x,3); Array.Copy(_y,v._y,3); return v; }
        public string ToJson()
        {
            var sb=new StringBuilder("[");
            for(int i=0;i<3;i++) { if(i>0) sb.Append(','); sb.Append('[').Append(_x[i].ToString("R",CultureInfo.InvariantCulture)).Append(',').Append(_y[i].ToString("R",CultureInfo.InvariantCulture)).Append(']'); }
            return sb.Append(']').ToString();
        }
        public static BenchInstrumentLayout Read(JsonElement rows)
        {
            if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()!=3) throw new ArgumentException("Instrument layout requires three positions.");
            var result=new BenchInstrumentLayout(); int i=0;
            foreach(var row in rows.EnumerateArray())
            {
                if(row.ValueKind!=JsonValueKind.Array||row.GetArrayLength()!=2) throw new ArgumentException("Instrument position requires x/y.");
                result._x[i]=row[0].GetDouble(); result._y[i]=row[1].GetDouble(); i++;
            }
            foreach(string id in new[]{"$supply","$generator","$scope"})
                if(!result.TryPlace(id,result.X(id),result.Y(id))) throw new ArgumentException("Instrument layout is nonfinite, overlapping or outside the desk.");
            return result;
        }
    }
}
