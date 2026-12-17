using System;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Cosmetic inscriptions generated only from saved, attributed electrical
    /// values. No rated voltage, tolerance, ordering code or manufacturer mark
    /// is inferred from a generic library definition.
    /// </summary>
    internal static class PackageValueMarkingVisual
    {
        public static string Format(PartValue value)
        {
            if(value?.Primary==null) return null;
            return Format(value.Primary.Typ,value.Primary.Unit);
        }

        public static string Format(double value,string unit)
        {
            if(!double.IsFinite(value)||string.IsNullOrWhiteSpace(unit)) return null;
            string suffix=unit=="ohm"?"Ω":unit;
            double magnitude=Math.Abs(value);
            if(magnitude==0) return "0"+suffix;
            double scale=1;
            string prefix=string.Empty;
            if(magnitude>=1e9) {scale=1e9;prefix="G";}
            else if(magnitude>=1e6) {scale=1e6;prefix="M";}
            else if(magnitude>=1e3) {scale=1e3;prefix="k";}
            else if(magnitude>=1) {scale=1;}
            else if(magnitude>=1e-3) {scale=1e-3;prefix="m";}
            else if(magnitude>=1e-6) {scale=1e-6;prefix="µ";}
            else if(magnitude>=1e-9) {scale=1e-9;prefix="n";}
            else if(magnitude>=1e-12) {scale=1e-12;prefix="p";}
            else return value.ToString("0.##E+0",CultureInfo.InvariantCulture)+suffix;
            string number=(value/scale).ToString("0.##",CultureInfo.InvariantCulture);
            return number+prefix+suffix;
        }

        public static bool TryResistorBands(double ohms,out Color[] bands)
        {
            bands=null;
            if(!double.IsFinite(ohms)||ohms<.1||ohms>990e6) return false;
            int exponent=(int)Math.Floor(Math.Log10(ohms));
            int multiplier=exponent-1;
            if(multiplier< -2||multiplier>9) return false;
            double quantum=Math.Pow(10,multiplier);
            int significant=(int)Math.Round(ohms/quantum,MidpointRounding.AwayFromZero);
            if(significant<10) {significant*=10;multiplier--;quantum/=10;}
            if(significant>=100) {significant=(int)Math.Round(significant/10.0);multiplier++;quantum*=10;}
            if(significant<10||significant>99||multiplier< -2||multiplier>9) return false;
            double represented=significant*quantum;
            if(Math.Abs(represented-ohms)/ohms>.015) return false;
            int first=significant/10,second=significant%10;
            bands=new[] {Digit(first),Digit(second),Multiplier(multiplier)};
            return true;
        }

        private static Color Digit(int digit)
        {
            switch(digit)
            {
                case 0: return Color.FromRgb(28,29,31);
                case 1: return Color.FromRgb(119,70,42);
                case 2: return Color.FromRgb(186,47,45);
                case 3: return Color.FromRgb(225,111,42);
                case 4: return Color.FromRgb(230,194,44);
                case 5: return Color.FromRgb(65,132,78);
                case 6: return Color.FromRgb(43,105,181);
                case 7: return Color.FromRgb(119,76,151);
                case 8: return Color.FromRgb(129,133,137);
                case 9: return Color.FromRgb(239,235,221);
                default: throw new ArgumentOutOfRangeException(nameof(digit));
            }
        }

        private static Color Multiplier(int multiplier)
        {
            if(multiplier==-2) return Color.FromRgb(187,190,195);
            if(multiplier==-1) return Color.FromRgb(190,143,69);
            return Digit(multiplier);
        }

        public static int AddAxialResistorBands(Model3DGroup group,PartFootprint footprint,double ohms)
        {
            if(group==null||footprint==null) throw new ArgumentNullException(group==null?nameof(group):nameof(footprint));
            if(!TryResistorBands(ohms,out var colors)) return 0;
            double length=footprint.BodyLengthM;
            double ry=footprint.BodyWidthM*.502;
            double rz=footprint.BodyHeightM*.502;
            double bandWidth=Math.Clamp(Math.Min(footprint.BodyWidthM,footprint.BodyHeightM)*.19,.00018,.00038);
            double[] positions={-length*.255,-length*.075,length*.105};
            for(int i=0;i<colors.Length;i++)
            {
                var mesh=Ring(positions[i],bandWidth,ry,rz,32);
                var material=PotentiometerVisual.Material(colors[i]);
                var model=new GeometryModel3D(mesh,material) {BackMaterial=material};
                model.Freeze();
                group.Children.Add(model);
            }
            return colors.Length;
        }

        private static MeshGeometry3D Ring(double centreX,double width,double radiusY,double radiusZ,int segments)
        {
            var mesh=new MeshGeometry3D();
            double left=centreX-width*.5,right=centreX+width*.5;
            for(int side=0;side<segments;side++)
            {
                double angle=2*Math.PI*side/segments;
                double next=2*Math.PI*(side+1)/segments;
                mesh.Positions.Add(new Point3D(left,radiusY*Math.Cos(angle),radiusZ*Math.Sin(angle)));
                mesh.Positions.Add(new Point3D(left,radiusY*Math.Cos(next),radiusZ*Math.Sin(next)));
                mesh.Positions.Add(new Point3D(right,radiusY*Math.Cos(next),radiusZ*Math.Sin(next)));
                mesh.Positions.Add(new Point3D(right,radiusY*Math.Cos(angle),radiusZ*Math.Sin(angle)));
                int at=side*4;
                foreach(int offset in new[]{0,1,2,0,2,3}) mesh.TriangleIndices.Add(at+offset);
            }
            mesh.Freeze();
            return mesh;
        }
    }
}
