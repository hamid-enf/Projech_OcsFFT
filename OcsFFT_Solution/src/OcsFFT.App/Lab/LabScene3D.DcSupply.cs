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
        private GeometryModel3D SupplyMesh(MeshGeometry3D mesh,Material material,string identity="$supply")
        {
            var model=new GeometryModel3D(mesh,material) { BackMaterial=material, Transform=InstrumentTransform(_instrumentDrawingId) };
            FreezeGeometryAndMaterial(model); _scene.Children.Add(model);
            if(_instrumentBodyMeshes!=null&&_instrumentDrawingId!=null) _instrumentBodyMeshes.Add(model);
            _pickables.Add(new MeshHit(model,identity)); return model;
        }
        private void SupplyBox(Point3D p,double x,double y,double z,Material material,string identity="$supply")
        { SupplyMesh(Box(p,x,y,z),material,identity); }
        private GeometryModel3D SupplyLabel(string text,double x,double y,double z,double width,double height,Color colour,double fontSize=13,string identity="$supply")
        {
            var material = InstrumentReadoutMaterial(text, colour, fontSize,width/height);
            var mesh=new MeshGeometry3D
            {
                Positions=new Point3DCollection { new Point3D(x-width/2,y,z-height/2),new Point3D(x+width/2,y,z-height/2),
                    new Point3D(x+width/2,y,z+height/2),new Point3D(x-width/2,y,z+height/2) },
                TextureCoordinates=new PointCollection { new Point(0,1),new Point(1,1),new Point(1,0),new Point(0,0) },
                TriangleIndices=new Int32Collection {0,1,2,0,2,3}
            };
            return SupplyMesh(mesh,material,identity);
        }
        // Match the physical panel aspect ratio: the previous fixed 240x100
        // artwork stretched header text and compressed multi-line readouts.
        // Vector artwork stays resolution-independent under camera zoom.
        private static Material InstrumentReadoutMaterial(string text, Color colour, double fontSize,double aspect=2.4)
        {
            double height=280,width=height*Math.Max(.5,aspect);
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open())
            {
                var background=new LinearGradientBrush(Color.FromRgb(17,31,49),Color.FromRgb(4,11,22),90);
                dc.DrawRoundedRectangle(background,new Pen(new SolidColorBrush(Color.FromRgb(65,88,112)),2),new Rect(1,1,width-2,height-2),10,10);
                dc.DrawRoundedRectangle(new SolidColorBrush(colour),null,new Rect(10,14,4,height-28),2,2);
                string[] lines=(text??"").Split('\n');
                double padding=24,lineHeight=(height-2*padding)/Math.Max(1,lines.Length);
                for(int i=0;i<lines.Length;i++)
                {
                    bool value=lines.Length>1&&(i==1||i==2);
                    var typeface=new Typeface(new FontFamily(value?"Cascadia Mono":"Segoe UI"),FontStyles.Normal,
                        value?FontWeights.SemiBold:FontWeights.Medium,FontStretches.Normal);
                    double size=lineHeight*(value?.77:.61);
                    Color ink=lines.Length==1?Color.FromRgb(226,235,247):i==0?colour:value?Color.FromRgb(239,249,255):Color.FromRgb(160,181,205);
                    var label=new FormattedText(lines[i],CultureInfo.InvariantCulture,FlowDirection.LeftToRight,typeface,size,new SolidColorBrush(ink),1);
                    if(label.WidthIncludingTrailingWhitespace>width-2*padding)
                    {
                        size*= (width-2*padding)/label.WidthIncludingTrailingWhitespace;
                        label=new FormattedText(lines[i],CultureInfo.InvariantCulture,FlowDirection.LeftToRight,typeface,size,new SolidColorBrush(ink),1);
                    }
                    dc.DrawText(label,new Point(padding,padding+i*lineHeight+(lineHeight-label.Height)*.5));
                }
            }
            drawing.Freeze();
            var brush=new DrawingBrush(drawing) {Stretch=Stretch.Fill};
            RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);
            brush.Freeze();
            var material=new EmissiveMaterial(brush); material.Freeze(); return material;
        }
        private static bool UpdateSupplyReadout(GeometryModel3D model, ref string previousText, string text, int channelIndex)
        {
            if (string.Equals(previousText, text, StringComparison.Ordinal)) return false;
            var material = InstrumentReadoutMaterial(text, SupplyColours[channelIndex], 16,.046/.029);
            model.Material = material;
            model.BackMaterial = material;
            // Record only after successful material creation/assignment. Rebuild
            // seeds this text for each newly created model below.
            previousText = text;
            return true;
        }
        private readonly GeometryModel3D[] _supplyDisplays=new GeometryModel3D[4];
        private readonly string[] _supplyDisplayText=new string[4];
        public void RefreshSupplyDisplays()
        {
            foreach(var c in DcSupply.Channels)
            {
                var model=_supplyDisplays[c.Number-1]; if(model==null) continue;
                string text="CH "+c.Number+"  "+(c.Trip!=DcSupplyTrip.None?"TRIP":c.HasReadback?c.Mode.ToString():"NOT RUN")
                    +"\n"+(c.HasReadback?c.MeasuredVoltage.ToString("F3",CultureInfo.InvariantCulture):"--.---")+" V"
                    +"\n"+(c.HasReadback?c.MeasuredCurrent.ToString("F4",CultureInfo.InvariantCulture):"-.----")+" A"
                    +"\nSET "+c.Settings.Voltage.ToString("F2",CultureInfo.InvariantCulture)+" V\nLIM "+c.Settings.CurrentLimit.ToString("G3",CultureInfo.InvariantCulture)+" A";
                UpdateSupplyReadout(model, ref _supplyDisplayText[c.Number-1], text, c.Number-1);
            }
        }
        private void AddDcSupply(BreadboardWorkspace workspace)
        {
            _instrumentDrawingId="$supply";
            Material shell=MakeMaterial(Color.FromRgb(180,190,200),Color.FromRgb(242,245,249),65);
            Material dark=MakeMaterial(Color.FromRgb(23,30,39),Color.FromRgb(125,139,151),42);
            Material rubber=MakeMaterial(Color.FromRgb(29,31,36),null,10);
            Material metal=MakeMaterial(Color.FromRgb(180,185,192),Colors.White,85);
            InstrumentShell(new Point3D(.125,.132,.035),.218,.102,.082,shell,"$supply");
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
                _instrumentDrawingId="$supply";
                double x=.047+(c.Number-1)*.052;
                Color colour=SupplyColours[c.Number-1];
                Material accent=MakeMaterial(colour,Colors.White,38);
                SupplyBox(new Point3D(x,.0787,.055),.046,.001,.001,accent);
                string v=c.HasReadback?c.MeasuredVoltage.ToString("F3",CultureInfo.InvariantCulture):"--.---";
                string a=c.HasReadback?c.MeasuredCurrent.ToString("F4",CultureInfo.InvariantCulture):"-.----";
                string state=c.Trip!=DcSupplyTrip.None?"TRIP":c.HasReadback?c.Mode.ToString():"NOT RUN";
                string displayText="CH "+c.Number+"  "+state+"\n"+v+" V\n"+a+" A\nSET "+c.Settings.Voltage.ToString("F2",CultureInfo.InvariantCulture)+" V\nLIM "+c.Settings.CurrentLimit.ToString("G3",CultureInfo.InvariantCulture)+" A";
                _supplyDisplays[c.Number-1]=SupplyLabel(displayText,
                    x,.078,.038,.046,.029,colour,16,"$supply:edit:"+c.Number);
                _supplyDisplayText[c.Number-1]=displayText;
                SupplyBox(new Point3D(x,.078,.018),.024,.002,.003,c.Settings.Enabled?accent:rubber);
                for(int end=0;end<2;end++)
                {
                    bool positive=end==0; double sx=x+(positive?-.010:.010);
                    string identity="$supply:"+c.Number+":"+(positive?"p":"n");
                    Material insulator=MakeMaterial(positive?Color.FromRgb(215,65,62):Color.FromRgb(35,38,43),Colors.Gray,36);
                    _instrumentDrawingId="$supply";
                    var socket=new Point3D(sx,.077,.009);
                    SupplyMesh(Sphere(.0033,12,socket),metal,identity);
                    SupplyMesh(Sphere(.0025,12,new Point3D(sx,.075,.009)),insulator,identity);
                    _instrumentDrawingId=null;
                    BreadboardContactLocation? hole=positive?c.Positive:c.Negative;
                    Point3D tip;
                    if(!hole.HasValue||!TryJumperPoint(workspace,hole.Value,out tip))
                        tip=InstrumentPoint(new Point3D(.264+(c.Number-1)*.012,positive? .020 : -.003,-.006),"$supply");
                    // Smooth flexible cable with real end insertion; endpoint
                    // always resolves from board-local location on each redraw.
                    Point3D start=InstrumentPoint(new Point3D(sx,.073,.009),"$supply");
                    var control1=InstrumentPoint(new Point3D(sx,.043,.012),"$supply");
                    var above=new Point3D(tip.X,tip.Y,tip.Z+.006);
                    var path=InstrumentCable(start,control1,above,.00065);
                    if(hole.HasValue) _electricalJumperPaths[identity]=path.ToArray();
                    SupplyMesh(CreateTubePath(path,.00065,8),insulator,identity+":cable");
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
