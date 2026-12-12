using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public DcPowerSupply DcSupply { get; set; } = new DcPowerSupply();
        private static readonly Color[] SupplyColours={Color.FromRgb(241,181,63),Color.FromRgb(75,196,224),
            Color.FromRgb(187,140,239),Color.FromRgb(105,212,149)};
        private void SupplyMesh(MeshGeometry3D mesh,Material material,string identity="$supply")
        {
            var model=new GeometryModel3D(mesh,material) { BackMaterial=material, Transform=new TranslateTransform3D(_instrumentDrawingOffset) };
            FreezeGeometryAndMaterial(model); _scene.Children.Add(model);
            _pickables.Add(new MeshHit(model,identity));
        }
        private void SupplyBox(Point3D p,double x,double y,double z,Material material,string identity="$supply")
        { SupplyMesh(Box(p,x,y,z),material,identity); }
        private void SupplyLabel(string text,double x,double y,double z,double width,double height,Color colour,double fontSize=13,string identity="$supply")
        {
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(10,20,28)),null,new Rect(0,0,240,100));
                dc.DrawText(new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                    new Typeface("Consolas"),fontSize,new SolidColorBrush(colour),1),new Point(8,4));
            }
            var brush=new DrawingBrush(drawing); brush.Freeze();
            var mesh=new MeshGeometry3D
            {
                Positions=new Point3DCollection { new Point3D(x-width/2,y,z-height/2),new Point3D(x+width/2,y,z-height/2),
                    new Point3D(x+width/2,y,z+height/2),new Point3D(x-width/2,y,z+height/2) },
                TextureCoordinates=new PointCollection { new Point(0,1),new Point(1,1),new Point(1,0),new Point(0,0) },
                TriangleIndices=new Int32Collection {0,1,2,0,2,3}
            };
            SupplyMesh(mesh,new EmissiveMaterial(brush),identity);
        }
        private void AddDcSupply(BreadboardWorkspace workspace)
        {
            var offset=InstrumentOffset("$supply"); _instrumentDrawingOffset=offset;
            Material shell=MakeMaterial(Color.FromRgb(180,190,200),Color.FromRgb(242,245,249),65);
            Material dark=MakeMaterial(Color.FromRgb(23,30,39),Color.FromRgb(125,139,151),42);
            Material rubber=MakeMaterial(Color.FromRgb(29,31,36),null,10);
            Material metal=MakeMaterial(Color.FromRgb(180,185,192),Colors.White,85);
            SupplyBox(new Point3D(.125,.132,.035),.218,.102,.082,shell);
            SupplyBox(new Point3D(.125,.0802,.035),.210,.002,.074,dark);
            SupplyBox(new Point3D(.125,.079,.070),.202,.001,.003,metal);
            foreach(double x in new[]{.034,.216})
            {
                SupplyBox(new Point3D(x,.105,-.008),.016,.020,.008,rubber);
                SupplyBox(new Point3D(x,.160,-.008),.016,.020,.008,rubber);
            }
            // Ventilation grooves, guarded side handles and stepped bezel.
            for(int i=0;i<13;i++) SupplyBox(new Point3D(.046+i*.013,.145,.0763),.007,.042,.0005,dark);
            foreach(double x in new[]{.011,.239})
                SupplyBox(new Point3D(x,.087,.034),.006,.013,.055,rubber);
            SupplyLabel("CIRCUIT LABORATORY    /    DC 4",.125,.0788,.065,.196,.008,Colors.LightSteelBlue,18);
            foreach(var c in DcSupply.Channels)
            {
                _instrumentDrawingOffset=offset;
                double x=.047+(c.Number-1)*.052;
                Color colour=SupplyColours[c.Number-1];
                Material accent=MakeMaterial(colour,Colors.White,38);
                SupplyBox(new Point3D(x,.0787,.055),.046,.001,.001,accent);
                string v=c.HasReadback?c.MeasuredVoltage.ToString("F3",CultureInfo.InvariantCulture):"--.---";
                string a=c.HasReadback?c.MeasuredCurrent.ToString("F4",CultureInfo.InvariantCulture):"-.----";
                string state=c.Trip!=DcSupplyTrip.None?"TRIP":c.HasReadback?c.Mode.ToString():"NOT RUN";
                SupplyLabel("CH "+c.Number+"  "+state+"\n"+v+" V\n"+a+" A\nSET "+c.Settings.Voltage.ToString("F2",CultureInfo.InvariantCulture)+" V\nLIM "+c.Settings.CurrentLimit.ToString("G3",CultureInfo.InvariantCulture)+" A",
                    x,.078,.038,.046,.029,colour,16,"$supply:edit:"+c.Number);
                SupplyBox(new Point3D(x,.078,.018),.024,.002,.003,c.Settings.Enabled?accent:rubber);
                for(int end=0;end<2;end++)
                {
                    bool positive=end==0; double sx=x+(positive?-.010:.010);
                    string identity="$supply:"+c.Number+":"+(positive?"p":"n");
                    Material insulator=MakeMaterial(positive?Color.FromRgb(215,65,62):Color.FromRgb(35,38,43),Colors.Gray,36);
                    _instrumentDrawingOffset=offset;
                    var socket=new Point3D(sx,.077,.009);
                    SupplyMesh(Sphere(.0033,12,socket),metal,identity);
                    SupplyMesh(Sphere(.0025,12,new Point3D(sx,.075,.009)),insulator,identity);
                    _instrumentDrawingOffset=new Vector3D();
                    BreadboardContactLocation? hole=positive?c.Positive:c.Negative;
                    Point3D tip;
                    if(!hole.HasValue||!TryJumperPoint(workspace,hole.Value,out tip))
                        tip=new Point3D(.264+(c.Number-1)*.012,positive? .020 : -.003,-.006)+offset;
                    // Smooth flexible cable with real end insertion; endpoint
                    // always resolves from board-local location on each redraw.
                    Point3D start=new Point3D(sx,.073,.009)+offset;
                    var path=new List<Point3D>();
                    var control1=new Point3D(sx,.035,.012)+offset;
                    var control2=new Point3D(tip.X,tip.Y-.030,tip.Z+.035);
                    var above=new Point3D(tip.X,tip.Y,tip.Z+.006);
                    for(int sample=0;sample<=28;sample++)
                    {
                        double t=sample/28.0,u=1-t;
                        path.Add(new Point3D(u*u*u*start.X+3*u*u*t*control1.X+3*u*t*t*control2.X+t*t*t*above.X,
                            u*u*u*start.Y+3*u*u*t*control1.Y+3*u*t*t*control2.Y+t*t*t*above.Y,
                            u*u*u*start.Z+3*u*u*t*control1.Z+3*u*t*t*control2.Z+t*t*t*above.Z));
                    }
                    SupplyMesh(CreateTubePath(path,.00065,8),insulator,identity);
                    SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.004),.0018,.0018,.006,insulator,identity);
                    SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.001),.00055,.00055,.002,metal,identity);
                    // Generous invisible selection target; does not change physical contact geometry.
                    SupplyMesh(Sphere(.0035,10,new Point3D(tip.X,tip.Y,tip.Z+.005)),new DiffuseMaterial(Brushes.Transparent),identity);
                    SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.007),.0021,.0021,.0012,accent,identity);
                }
            }
        }
    }
}
