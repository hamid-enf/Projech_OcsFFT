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
        private readonly double[] _angles=new double[3];
        public double Angle(string id) { return _angles[Index(id)]; }
        public bool TryRotate(string id,double delta)
        {
            if(double.IsNaN(delta)||double.IsInfinity(delta)||delta%45!=0) return false;
            int n=Index(id); double old=_angles[n]; _angles[n]=((_angles[n]+delta)%360+360)%360;
            if(TryPlace(id,_x[n],_y[n])) return true; _angles[n]=old; return false;
        }
        // Axis-aligned broad-phase bounds of the actual rotated rectangular body.
        // Swapping width/depth is valid only at cardinal headings, not diagonals.
        public double HalfX(string id)
        {
            int n=Index(id);
            double radians=_angles[n]*Math.PI/180;
            return Math.Abs(Math.Cos(radians))*(n==1?.118:.109)
                +Math.Abs(Math.Sin(radians))*.051;
        }
        public double HalfY(string id)
        {
            int n=Index(id);
            double radians=_angles[n]*Math.PI/180;
            return Math.Abs(Math.Sin(radians))*(n==1?.118:.109)
                +Math.Abs(Math.Cos(radians))*.051;
        }
        public static int Index(string id)
        { return id=="$supply"?0:id=="$generator"?1:id=="$scope"?2:throw new ArgumentException("Unknown bench instrument."); }
        public double X(string id) { return _x[Index(id)]; }
        public double Y(string id) { return _y[Index(id)]; }
        public bool TryPlace(string id,double x,double y)
        {
            int n=Index(id); double half=HalfX(id), depth=HalfY(id);
            if(double.IsNaN(x)||double.IsInfinity(x)||double.IsNaN(y)||double.IsInfinity(y)
                ||Math.Abs(x)+half>.98||Math.Abs(y)+depth>.67) return false;
            for(int i=0;i<3;i++) if(i!=n&&Math.Abs(x-_x[i])<half+HalfX(i==0?"$supply":i==1?"$generator":"$scope")+.012&&Math.Abs(y-_y[i])<depth+HalfY(i==0?"$supply":i==1?"$generator":"$scope")+.012) return false;
            _x[n]=x; _y[n]=y; return true;
        }
        public BenchInstrumentLayout Clone()
        { var v=new BenchInstrumentLayout(); Array.Copy(_x,v._x,3); Array.Copy(_y,v._y,3); Array.Copy(_angles,v._angles,3); return v; }
        public string ToJson()
        {
            var sb=new StringBuilder("[");
            for(int i=0;i<3;i++) { if(i>0) sb.Append(','); sb.Append('[').Append(_x[i].ToString("R",CultureInfo.InvariantCulture)).Append(',').Append(_y[i].ToString("R",CultureInfo.InvariantCulture)).Append(',').Append(_angles[i].ToString("R",CultureInfo.InvariantCulture)).Append(']'); }
            return sb.Append(']').ToString();
        }
        public static BenchInstrumentLayout Read(JsonElement rows)
        {
            if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()!=3) throw new ArgumentException("Instrument layout requires three positions.");
            var result=new BenchInstrumentLayout(); int i=0;
            foreach(var row in rows.EnumerateArray())
            {
                if(row.ValueKind!=JsonValueKind.Array||(row.GetArrayLength()!=2&&row.GetArrayLength()!=3)) throw new ArgumentException("Instrument position requires x/y.");
                result._x[i]=row[0].GetDouble(); result._y[i]=row[1].GetDouble();
                if(row.GetArrayLength()==3) { double a=row[2].GetDouble(); if(double.IsNaN(a)||double.IsInfinity(a)||a%45!=0) throw new ArgumentException("Instrument rotation requires finite 45-degree steps."); result._angles[i]=((a%360)+360)%360; } i++;
            }
            foreach(string id in new[]{"$supply","$generator","$scope"})
                if(!result.TryPlace(id,result.X(id),result.Y(id))) throw new ArgumentException("Instrument layout is nonfinite, overlapping or outside the desk.");
            return result;
        }
    }
}
