using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DevicePackageViewport : Grid
    {
        private readonly Viewport3D _viewport=new Viewport3D();
        private readonly ModelVisual3D _model=new ModelVisual3D();
        private readonly PerspectiveCamera _camera=new PerspectiveCamera();
        private readonly Slider _orbit=new Slider {Minimum=-180,Maximum=180,Value=-65,Width=110,Margin=new Thickness(4)};
        private readonly Slider _elevation=new Slider {Minimum=0,Maximum=85,Value=22,Width=100,Margin=new Thickness(4)};
        private readonly Slider _zoom=new Slider {Minimum=1,Maximum=5,Value=2,Width=100,Margin=new Thickness(4)};
        private readonly TextBlock _caption=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(6)};
        private DeviceExperiment _experiment;
        public DevicePackageViewport()
        {
            Background=new SolidColorBrush(Color.FromRgb(18,26,38));
            RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            _camera.FieldOfView=38;
            _camera.NearPlaneDistance=.00001;
            _camera.FarPlaneDistance=10;
            _viewport.Camera=_camera;
            _viewport.Children.Add(_model);
            Children.Add(_viewport);
            var controls=new WrapPanel();
            controls.Children.Add(Label("Orbit"));
            controls.Children.Add(_orbit);
            controls.Children.Add(Label("Elevation"));
            controls.Children.Add(_elevation);
            controls.Children.Add(Label("Zoom"));
            controls.Children.Add(_zoom);
            Grid.SetRow(controls,1);
            Children.Add(controls);
            Grid.SetRow(_caption,2);
            Children.Add(_caption);
            _orbit.ValueChanged+=(s,e)=>Camera();
            _elevation.ValueChanged+=(s,e)=>Camera();
            _zoom.ValueChanged+=(s,e)=>Camera();
        }
        private static TextBlock Label(string text)
        {
            return new TextBlock {Text=text,Foreground=Brushes.LightGray,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)};
        }
        public void ShowExperiment(DeviceExperiment experiment)
        {
            _experiment=experiment;
            Rebuild();
            Camera();
        }
        public void ShowSample(DeviceAcceptedSample sample)
        {
            if(_experiment==null) return;
            if(sample==null) { _caption.Text="Independent external geometry. No accepted circuit sample selected."; return; }
            var state=sample.Devices[0];
            _caption.Text="Accepted t="+sample.Seconds.ToString("G6",System.Globalization.CultureInfo.InvariantCulture)+" s · "+state.Region+
                "\nColors identify explicit terminal mapping, not electron velocity, die temperature or package material constants.";
        }
        private void Camera()
        {
            if(_experiment==null) return;
            var p=_experiment.Package;
            double span=Math.Max(p.WidthMetres,Math.Max(p.DepthMetres,p.HeightMetres+p.TabHeightMetres))+.009;
            double radius=span*_zoom.Value;
            double angle=_orbit.Value*Math.PI/180,elevation=_elevation.Value*Math.PI/180;
            var target=new Point3D(0,0,-.002);
            var position=new Point3D(radius*Math.Cos(elevation)*Math.Cos(angle),radius*Math.Cos(elevation)*Math.Sin(angle),radius*Math.Sin(elevation));
            _camera.Position=position;
            _camera.LookDirection=target-position;
            _camera.UpDirection=new Vector3D(0,0,1);
        }
        private void Rebuild()
        {
            var scene=new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(100,110,125)));
            scene.Children.Add(new DirectionalLight(Colors.White,new Vector3D(-1,1,-2)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(150,175,210),new Vector3D(1,-1,-.5)));
            _model.Content=scene;
            if(_experiment==null) return;
            var p=_experiment.Package;
            var dark=Material(p.Material==DeviceBodyMaterial.Ceramic?Color.FromRgb(206,199,178):Color.FromRgb(45,48,53));
            var silver=Material(Color.FromRgb(174,187,198));
            if(p.Style==DeviceBodyStyle.RoundedThroughHole) Add(scene,RoundedBody(p.WidthMetres,p.DepthMetres,p.HeightMetres),dark);
            else Add(scene,Box(0,0,0,p.WidthMetres,p.DepthMetres,p.HeightMetres),dark);
            if(p.Style==DeviceBodyStyle.PowerTab)
            {
                Add(scene,Box(0,p.DepthMetres*.5, p.HeightMetres*.5+p.TabHeightMetres*.3,p.TabWidthMetres,p.TabThicknessMetres,p.TabHeightMetres),silver);
                Add(scene,Box(0,p.DepthMetres*.5+p.TabThicknessMetres*.6,p.HeightMetres*.5+p.TabHeightMetres*.45,p.TabWidthMetres*.18,p.TabThicknessMetres*.15,p.TabHeightMetres*.18),dark);
            }
            Brush[] colors={Brushes.Orange,Brushes.LightGreen,Brushes.SkyBlue};
            foreach(var pin in p.Pins)
            {
                Add(scene,Lead(pin),silver);
                var c=((SolidColorBrush)colors[pin.TerminalIndex]).Color;
                Add(scene,Box(pin.End.X,pin.End.Y,pin.End.Z,.00065,.00065,.00065),Material(c));
            }
            Add(scene,Box(-p.WidthMetres*.3,-p.DepthMetres*.505,p.HeightMetres*.28,p.WidthMetres*.1,.00003,p.HeightMetres*.08),silver);
            _caption.Text=p.Describe(_experiment.Model);
        }
        private static Material Material(Color color)
        {
            var material=new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            material.Children.Add(new SpecularMaterial(Brushes.LightGray,25));
            return material;
        }
        private static void Add(Model3DGroup scene,MeshGeometry3D mesh,Material material)
        {
            scene.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int index=mesh.Positions.Count;
            mesh.Positions.Add(a);
            mesh.Positions.Add(b);
            mesh.Positions.Add(c);
            mesh.Positions.Add(d);
            foreach(int offset in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(index+offset);
        }
        private static MeshGeometry3D Box(double x,double y,double z,double width,double depth,double height)
        {
            var mesh=new MeshGeometry3D();
            var p=new Point3D[8];
            for(int i=0;i<8;i++) p[i]=new Point3D(x+((i&1)==0?-.5:.5)*width,y+((i&2)==0?-.5:.5)*depth,z+((i&4)==0?-.5:.5)*height);
            Quad(mesh,p[0],p[2],p[3],p[1]);
            Quad(mesh,p[4],p[5],p[7],p[6]);
            Quad(mesh,p[0],p[1],p[5],p[4]);
            Quad(mesh,p[2],p[6],p[7],p[3]);
            Quad(mesh,p[0],p[4],p[6],p[2]);
            Quad(mesh,p[1],p[3],p[7],p[5]);
            return mesh;
        }
        private static MeshGeometry3D RoundedBody(double width,double depth,double height)
        {
            var mesh=new MeshGeometry3D();
            const int count=40;
            for(int i=0;i<count;i++)
            {
                double a=Math.PI*i/count,b=Math.PI*(i+1)/count;
                Func<double,double,Point3D> point=(angle,z)=>new Point3D(width*.5*Math.Cos(angle),depth*Math.Sin(angle)-depth*.5,z);
                Quad(mesh,point(a,-height*.5),point(b,-height*.5),point(b,height*.5),point(a,height*.5));
                Quad(mesh,new Point3D(0,-depth*.5,height*.5),point(a,height*.5),point(b,height*.5),new Point3D(0,-depth*.5,height*.5));
                Quad(mesh,new Point3D(0,-depth*.5,-height*.5),point(b,-height*.5),point(a,-height*.5),new Point3D(0,-depth*.5,-height*.5));
            }
            Quad(mesh,new Point3D(-width*.5,-depth*.5,-height*.5),new Point3D(-width*.5,-depth*.5,height*.5),new Point3D(width*.5,-depth*.5,height*.5),new Point3D(width*.5,-depth*.5,-height*.5));
            return mesh;
        }
        private static MeshGeometry3D Lead(DevicePhysicalPin pin)
        {
            var mesh=Box(0,0,0,pin.WidthMetres,pin.ThicknessMetres,pin.Anchor.Distance(pin.End));
            var direction=new Vector3D(pin.End.X-pin.Anchor.X,pin.End.Y-pin.Anchor.Y,pin.End.Z-pin.Anchor.Z);
            direction.Normalize();
            var z=new Vector3D(0,0,1);
            var axis=Vector3D.CrossProduct(z,direction);
            double angle=Vector3D.AngleBetween(z,direction);
            if(axis.Length<1e-12) axis=new Vector3D(1,0,0);
            var rotate=new RotateTransform3D(new AxisAngleRotation3D(axis,angle));
            var move=new TranslateTransform3D((pin.Anchor.X+pin.End.X)*.5,(pin.Anchor.Y+pin.End.Y)*.5,(pin.Anchor.Z+pin.End.Z)*.5);
            for(int i=0;i<mesh.Positions.Count;i++) mesh.Positions[i]=move.Transform(rotate.Transform(mesh.Positions[i]));
            return mesh;
        }
    }
}
