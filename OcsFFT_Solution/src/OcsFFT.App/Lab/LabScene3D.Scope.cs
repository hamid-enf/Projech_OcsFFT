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
        public BenchOscilloscope Scope { get; set; }=new BenchOscilloscope();
        private void AddBenchScope(BreadboardWorkspace workspace)
        {
            var offset=InstrumentOffset("$scope"); _instrumentDrawingOffset=offset;
            const string identity="$scope";
            var shell=MakeMaterial(Color.FromRgb(195,204,212),Colors.White,55);
            var bezel=MakeMaterial(Color.FromRgb(20,29,39),Color.FromRgb(125,144,162),38);
            var metal=MakeMaterial(Color.FromRgb(172,183,196),Colors.White,90);
            var rubber=MakeMaterial(Color.FromRgb(27,32,39),null,10);
            SupplyBox(new Point3D(-.145,.132,.035),.218,.102,.084,shell,identity);
            SupplyBox(new Point3D(-.145,.080,.035),.209,.002,.077,bezel,identity);
            foreach(double x in new[]{-.239,-.051})
            {
                SupplyBox(new Point3D(x,.106,-.009),.016,.020,.008,rubber,identity);
                SupplyBox(new Point3D(x,.164,-.009),.016,.020,.008,rubber,identity);
            }
            for(int i=0;i<14;i++) SupplyBox(new Point3D(-.236+i*.014,.145,.0773),.007,.042,.0005,bezel,identity);
            SupplyLabel("CIRCUIT SCOPE / 4   ·   SIMULATED",-.145,.0787,.069,.196,.008,Colors.LightSteelBlue,17,identity);
            SupplyBox(new Point3D(-.173,.078,.040),.152,.002,.048,rubber,identity);
            AddScopeScreen();
            foreach(double z in new[]{.053,.033})
            {
                SupplyMesh(Sphere(.006,18,new Point3D(-.064,.075,z)),metal,identity);
                SupplyBox(new Point3D(-.064,.0689,z+.003),.0008,.001,.0025,bezel,identity);
            }
            SupplyLabel("TIME\nTRIG",-.064,.074,.018,.028,.012,Colors.LightSteelBlue,19,identity);
            foreach(var c in Scope.Channels)
            {
                _instrumentDrawingOffset=offset;
                double x=-.222+(c.Number-1)*.051;
                Color colour=SupplyColours[c.Number-1]; var accent=MakeMaterial(colour,Colors.White,36);
                string tipId="$scope:"+c.Number+":p",groundId="$scope:"+c.Number+":g";
                SupplyMesh(Sphere(.0035,14,new Point3D(x,.076,.006)),metal,tipId);
                SupplyMesh(Sphere(.0026,12,new Point3D(x,.074,.006)),accent,tipId);
                SupplyLabel("CH "+c.Number,x,.076,.013,.035,.005,colour,24,"$scope:edit:"+c.Number);
                _instrumentDrawingOffset=new Vector3D();
                Point3D tip,ground;
                if(!c.Tip.HasValue||!TryJumperPoint(workspace,c.Tip.Value,out tip)) tip=new Point3D(-.218-(c.Number-1)*.017,-.055,-.006)+offset;
                if(!c.Ground.HasValue||!TryJumperPoint(workspace,c.Ground.Value,out ground)) ground=new Point3D(-.218-(c.Number-1)*.017,-.084,-.006)+offset;
                var socket=new Point3D(x,.071,.006)+offset; var top=new Point3D(tip.X,tip.Y,tip.Z+.009);
                AddScopeLead(socket,new Point3D(x,.027,.020)+offset,new Point3D(tip.X,tip.Y-.035,tip.Z+.040),top,.0008,rubber,tipId);
                SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.006),.0026,.0026,.009,rubber,tipId);
                SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.010),.0031,.0031,.0014,accent,tipId);
                SupplyBox(new Point3D(tip.X,tip.Y,tip.Z+.001),.0005,.0005,.002,metal,tipId);
                SupplyMesh(Sphere(.0035,10,new Point3D(tip.X,tip.Y,tip.Z+.006)),new DiffuseMaterial(Brushes.Transparent),tipId);
                AddScopeLead(new Point3D(tip.X,tip.Y,tip.Z+.007),new Point3D(tip.X+.013,tip.Y-.010,tip.Z+.014),
                    new Point3D(ground.X+.012,ground.Y-.015,ground.Z+.012),new Point3D(ground.X,ground.Y,ground.Z+.003),.0004,rubber,groundId);
                SupplyBox(new Point3D(ground.X,ground.Y,ground.Z+.003),.0018,.0032,.003,rubber,groundId);
                SupplyBox(new Point3D(ground.X,ground.Y,ground.Z+.0008),.0006,.001,.0016,metal,groundId);
                SupplyBox(new Point3D(ground.X,ground.Y,ground.Z+.005),.0022,.0025,.001,accent,groundId);
                SupplyMesh(Sphere(.0035,10,new Point3D(ground.X,ground.Y,ground.Z+.004)),new DiffuseMaterial(Brushes.Transparent),groundId);
            }
        }
        private void AddScopeLead(Point3D start,Point3D a,Point3D b,Point3D end,double radius,Material material,string identity)
        {
            var path=new List<Point3D>();
            for(int i=0;i<=32;i++)
            {
                double t=i/32.0,u=1-t;
                path.Add(new Point3D(u*u*u*start.X+3*u*u*t*a.X+3*u*t*t*b.X+t*t*t*end.X,
                    u*u*u*start.Y+3*u*u*t*a.Y+3*u*t*t*b.Y+t*t*t*end.Y,
                    u*u*u*start.Z+3*u*u*t*a.Z+3*u*t*t*b.Z+t*t*t*end.Z));
            }
            SupplyMesh(CreateTubePath(path,radius,8),material,identity);
        }
        private void AddScopeScreen()
        {
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(8,18,26)),null,new Rect(0,0,640,360));
                var grid=new Pen(new SolidColorBrush(Color.FromRgb(42,62,77)),1);
                for(int i=0;i<=10;i++) dc.DrawLine(grid,new Point(28+i*58,36),new Point(28+i*58,308));
                for(int i=0;i<=8;i++) dc.DrawLine(grid,new Point(28,36+i*34),new Point(608,36+i*34));
                var frame=Scope.LastFrame;
                dc.DrawText(new FormattedText(frame==null?"SIMULATED · NO ACQUISITION":frame.Ok?frame.IsStatic?"SIMULATED · DC SNAPSHOT":frame.Triggered?"SIMULATED · TRIGGERED":"SIMULATED · AUTO":"SIMULATED · NO TRACE",
                    CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),16,Brushes.LightSteelBlue,1),new Point(28,7));
                dc.DrawText(new FormattedText(Scope.Settings.SecondsPerDivision.ToString("G3",CultureInfo.InvariantCulture)+" s/div"+(Scope.Hold?" HOLD":""),
                    CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),14,Brushes.LightSteelBlue,1),new Point(430,9));
                if(frame!=null&&frame.Ok)
                {
                    double[] time=frame.Time; double left=-Scope.Settings.PretriggerFraction*10*Scope.Settings.SecondsPerDivision,span=10*Scope.Settings.SecondsPerDivision;
                    dc.PushClip(new RectangleGeometry(new Rect(28,36,580,272)));
                    foreach(var trace in frame.Traces)
                    {
                        var c=Scope.Channel(trace.Channel); double[] values=trace.Samples;
                        var pen=new Pen(new SolidColorBrush(SupplyColours[trace.Channel-1]),2);
                        // Min/max envelope per texture column preserves narrow
                        // peaks without allocating tens of thousands of drawing objects.
                        double Y(double v) { return 172-34*Math.Max(-1000,Math.Min(1000,(v+c.Settings.PositionVolts)/c.Settings.VoltsPerDivision)); }
                        Point? previous=null;
                        for(int first=0;first<time.Length;)
                        {
                            int column=(int)Math.Floor(580*(time[first]-left)/span),last=first;
                            double lo=values[first],hi=lo;
                            while(last+1<time.Length&&(int)Math.Floor(580*(time[last+1]-left)/span)==column)
                            { last++; lo=Math.Min(lo,values[last]); hi=Math.Max(hi,values[last]); }
                            var begin=new Point(28+580*(time[first]-left)/span,Y(values[first]));
                            if(previous.HasValue) dc.DrawLine(pen,previous.Value,begin);
                            dc.DrawLine(pen,new Point(28+column+.5,Y(lo)),new Point(28+column+.5,Y(hi)));
                            previous=new Point(28+580*(time[last]-left)/span,Y(values[last])); first=last+1;
                        }
                    }
                    dc.Pop();
                }
                for(int i=1;i<=4;i++) dc.DrawText(new FormattedText("CH"+i+" "+Scope.Channel(i).Settings.VoltsPerDivision.ToString("G3",CultureInfo.InvariantCulture)+"V/div",
                    CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),14,new SolidColorBrush(SupplyColours[i-1]),1),new Point(18+(i-1)*154,326));
            }
            var brush=new DrawingBrush(drawing); brush.Freeze();
            var mesh=new MeshGeometry3D
            {
                Positions=new Point3DCollection {new Point3D(-.244,.0768,.018),new Point3D(-.102,.0768,.018),new Point3D(-.102,.0768,.062),new Point3D(-.244,.0768,.062)},
                TextureCoordinates=new PointCollection {new Point(0,1),new Point(1,1),new Point(1,0),new Point(0,0)},
                TriangleIndices=new Int32Collection {0,1,2,0,2,3}
            };
            SupplyMesh(mesh,new EmissiveMaterial(brush),"$scope");
        }
    }
}
