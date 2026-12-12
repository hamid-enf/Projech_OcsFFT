using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public SignalGenerator Generator { get; set; }=new SignalGenerator();
        private void AddSignalGenerator(BreadboardWorkspace workspace)
        {
            var offset=InstrumentOffset("$generator"); _instrumentDrawingOffset=offset;
            const string body="$generator";
            var shell=MakeMaterial(Color.FromRgb(73,89,107),Color.FromRgb(195,205,220),55);
            var face=MakeMaterial(Color.FromRgb(18,26,36),Color.FromRgb(130,149,173),40);
            var metal=MakeMaterial(Color.FromRgb(169,180,196),Colors.White,85);
            var rubber=MakeMaterial(Color.FromRgb(23,27,34),null,8);
            SupplyBox(new Point3D(-.145,.260,.033),.236,.102,.080,shell,body);
            SupplyBox(new Point3D(-.145,.208,.033),.228,.003,.071,face,body);
            foreach(double x in new[]{-.249,-.041})
            {
                SupplyBox(new Point3D(x,.219,-.010),.015,.020,.008,rubber,body);
                SupplyBox(new Point3D(x,.293,-.010),.015,.020,.008,rubber,body);
                SupplyBox(new Point3D(x,.207,.032),.004,.010,.047,metal,body);
            }
            for(int vent=0;vent<14;vent++) SupplyBox(new Point3D(-.235+vent*.014,.275,.0732),.007,.043,.0007,face,body);
            SupplyLabel("WAVEFORM STUDIO   /   4 SYNC OUTPUTS",-.145,.2059,.064,.199,.008,Colors.LightSteelBlue,17,body);
            foreach(var c in Generator.Channels)
            {
                _instrumentDrawingOffset=offset;
                double x=-.224+(c.Number-1)*.052;
                Color colour=SupplyColours[c.Number-1]; var accent=MakeMaterial(colour,Colors.White,30);
                string edit="$generator:edit:"+c.Number;
                SupplyLabel("CH "+c.Number+" "+(c.Settings.Enabled?"ON":"OFF")+"\n"+c.Settings.Waveform+"\n"
                    +c.Settings.FrequencyHz.ToString("G4",CultureInfo.InvariantCulture)+" Hz\n"
                    +c.Settings.AmplitudeVpp.ToString("G3",CultureInfo.InvariantCulture)+" Vpp",x,.2055,.047,.047,.022,colour,18,edit);
                var trace=new List<Point3D>();
                for(int sample=0;sample<=48;sample++)
                {
                    double t=sample/48.0/c.Settings.FrequencyHz;
                    double scale=c.Settings.LoadDisplay==GeneratorLoadDisplay.Into50Ohm?2:1;
                    double normalized=(c.Settings.SourceVolts(t)/scale-c.Settings.OffsetVolts)/Math.Max(.001,c.Settings.AmplitudeVpp*.5);
                    trace.Add(new Point3D(x-.020+.040*sample/48,.205,.027+Math.Max(-1.5,Math.Min(1.5,normalized))*.004));
                }
                SupplyMesh(CreateTubePath(trace,.00024,6),accent,edit);
                SupplyBox(new Point3D(x,.205,.019),.043,.001,.001,accent,edit);
                for(int end=0;end<2;end++)
                {
                    _instrumentDrawingOffset=offset;
                    bool positive=end==0; string identity="$generator:"+c.Number+":"+(positive?"p":"n");
                    double socketX=x+(positive?-.009:.009);
                    var insulator=MakeMaterial(positive?colour:Color.FromRgb(31,35,43),Colors.LightGray,30);
                    SupplyMesh(Sphere(.0032,12,new Point3D(socketX,.204,.009)),metal,identity);
                    SupplyMesh(Sphere(.0024,12,new Point3D(socketX,.202,.009)),insulator,identity);
                    _instrumentDrawingOffset=new Vector3D();
                    var tipLocation=positive?c.Positive:c.Negative; Point3D tip;
                    if(!tipLocation.HasValue||!TryJumperPoint(workspace,tipLocation.Value,out tip))
                        tip=new Point3D(-.305-(c.Number-1)*.011,positive?.018:-.004,-.006)+offset;
                    Point3D start=new Point3D(socketX,.200,.009)+offset;
                    var a=new Point3D(-.285,.174,.014)+offset; var b=new Point3D(tip.X,tip.Y-.030,tip.Z+.028);
                    var endPoint=new Point3D(tip.X,tip.Y,tip.Z+.006); var path=new List<Point3D>();
                    for(int sample=0;sample<=32;sample++)
                    {
                        double t=sample/32.0,u=1-t;
                        path.Add(new Point3D(u*u*u*start.X+3*u*u*t*a.X+3*u*t*t*b.X+t*t*t*endPoint.X,
                            u*u*u*start.Y+3*u*u*t*a.Y+3*u*t*t*b.Y+t*t*t*endPoint.Y,
                            u*u*u*start.Z+3*u*u*t*a.Z+3*u*t*t*b.Z+t*t*t*endPoint.Z));
                    }
                    SupplyMesh(CreateTubePath(path,.0006,8),insulator,identity);
                    SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.004),.0019,.0019,.006,insulator,identity);
                    SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.001),.00055,.00055,.002,metal,identity);
                    // Generous invisible selection target; does not change physical contact geometry.
                    SupplyMesh(Sphere(.0035,10,new Point3D(tip.X,tip.Y,tip.Z+.005)),new DiffuseMaterial(Brushes.Transparent),identity);
                    SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.007),.0023,.0023,.001,accent,identity);
                }
            }
        }
    }
}
