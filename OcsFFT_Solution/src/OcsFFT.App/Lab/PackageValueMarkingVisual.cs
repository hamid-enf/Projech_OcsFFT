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

        public static bool TryResistorBands(PartValue value,out Color[] bands)
        {
            bands=null;
            var parameter=value?.Primary;
            if(parameter==null||!double.IsFinite(parameter.Typ)||parameter.Unit!="ohm"
                ||parameter.Typ<0) return false;
            double tolerance=0;
            if(parameter.Typ>0)
            {
                double lower=(parameter.Typ-parameter.Min)/parameter.Typ*100.0;
                double upper=(parameter.Max-parameter.Typ)/parameter.Typ*100.0;
                if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower<0||upper<0
                    ||Math.Abs(lower-upper)>1e-6) return false;
                tolerance=(lower+upper)*.5;
            }
            int[] code=ResistorColourCode.Encode(parameter.Typ,tolerance);
            if(code==null||code.Length==0) return false;
            var result=new Color[code.Length];
            for(int i=0;i<code.Length;i++)
                result[i]=BandColour(code[i]);
            bands=result;
            return true;
        }

        private static Color BandColour(int code)
        {
            switch(code)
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
                case 10: return Color.FromRgb(190,143,69);
                case 11: return Color.FromRgb(187,190,195);
                case 12: return Color.FromRgb(32,34,36);
                default: throw new ArgumentOutOfRangeException(nameof(code));
            }
        }

        public static int AddAxialResistorBands(Model3DGroup group,PartFootprint footprint,PartValue value)
        {
            if(group==null||footprint==null) throw new ArgumentNullException(group==null?nameof(group):nameof(footprint));
            if(!TryResistorBands(value,out var colors)) return 0;
            double length=footprint.BodyLengthM;
            double ry=footprint.BodyWidthM*.502;
            double rz=footprint.BodyHeightM*.502;
            double bandWidth=Math.Clamp(Math.Min(footprint.BodyWidthM,footprint.BodyHeightM)*.19,.00018,.00038);
            double[] positions=colors.Length==4
                ?new[]{-.30,-.10,.10,.35}
                :colors.Length==5
                    ?new[]{-.34,-.17,0,.22,.40}
                    :colors.Length==1?new[]{0.0}:null;
            if(positions==null) return 0;
            for(int i=0;i<colors.Length;i++)
            {
                double x=positions[i]*length;
                var mesh=Ring(x,bandWidth,ry,rz,32);
                var material=PotentiometerVisual.Material(colors[i]);
                var model=new GeometryModel3D(mesh,material) {BackMaterial=material};
                model.Freeze();
                group.Children.Add(model);
            }
            return colors.Length;
        }

        public static Model3DGroup CreateInductorMarking(PartFootprint footprint,string text)
        {
            if(footprint==null) throw new ArgumentNullException(nameof(footprint));
            var group=new Model3DGroup();
            if(string.IsNullOrWhiteSpace(text)) return group;
            var ink=Brushes.White;
            double labelWidth=Math.Min(footprint.BodyLengthM*.52,.0072);
            double labelHeight=Math.Min(footprint.BodyWidthM*.30,.0013);
            switch(footprint.Style)
            {
                case FootprintStyle.Axial:
                case FootprintStyle.AxialCan:
                case FootprintStyle.FerriteRod:
                    BreakoutCarrierVisual.AddLabelOnAxialCylinder(group,text,
                        footprint.BodyWidthM*.5,footprint.BodyHeightM*.5,0,
                        labelWidth,labelHeight,ink);
                    break;
                case FootprintStyle.RadialDrum:
                    BreakoutCarrierVisual.AddLabelOnUprightCylinder(group,text,
                        footprint.BodyWidthM*.5,footprint.BodyLengthM*.5,0,
                        labelWidth,Math.Min(footprint.BodyHeightM*.42,.003),ink);
                    break;
                case FootprintStyle.Bobbin:
                case FootprintStyle.LaminatedChoke:
                case FootprintStyle.CoinCan:
                case FootprintStyle.CeramicTrimmer:
                case FootprintStyle.SmdChipCarrier:
                case FootprintStyle.SmdCanCarrier:
                case FootprintStyle.SmdMoldedCarrier:
                case FootprintStyle.SmdShieldedCarrier:
                case FootprintStyle.Module:
                case FootprintStyle.AxialBox:
                case FootprintStyle.RadialBox:
                    BreakoutCarrierVisual.AddLabel(group,text,0,0,
                        footprint.BodyHeightM*.5+Math.Min(footprint.BodyHeightM*.01,.00005),
                        labelWidth,labelHeight,ink);
                    break;
                default:
                    // Open-air coils, toroids and mechanically open frames do
                    // not have a safe flat label face; do not float text in air.
                    break;
            }
            group.Freeze();
            return group;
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
