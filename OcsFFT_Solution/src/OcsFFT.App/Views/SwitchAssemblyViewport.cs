using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class SwitchAssemblyViewport : Grid
    {
        private readonly Viewport3D _viewport=new Viewport3D();
        private readonly ModelVisual3D _visual=new ModelVisual3D();
        private readonly PerspectiveCamera _camera=new PerspectiveCamera();
        private readonly Slider _azimuth=new Slider {Minimum=-180,Maximum=180,Value=35,Width=110,Margin=new Thickness(4)};
        private readonly Slider _elevation=new Slider {Minimum=5,Maximum=85,Value=30,Width=90,Margin=new Thickness(4)};
        private readonly Slider _zoom=new Slider {Minimum=.7,Maximum=3,Value=1.5,Width=90,Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Contact cutaway",IsChecked=false,Margin=new Thickness(5),VerticalAlignment=VerticalAlignment.Center};
        private SwitchGeometrySnapshot _snapshot;
        public SwitchAssemblyViewport()
        {
            Background=new SolidColorBrush(Color.FromRgb(18,26,38));
            RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            _camera.FieldOfView=38;
            _camera.NearPlaneDistance=.00001;
            _camera.FarPlaneDistance=10;
            _viewport.Camera=_camera;
            _viewport.Children.Add(_visual);
            Children.Add(_viewport);
            var controls=new WrapPanel();
            controls.Children.Add(Label("Orbit"));
            controls.Children.Add(_azimuth);
            controls.Children.Add(Label("Elevation"));
            controls.Children.Add(_elevation);
            controls.Children.Add(Label("Zoom"));
            controls.Children.Add(_zoom);
            controls.Children.Add(_cutaway);
            Grid.SetRow(controls,1);
            Children.Add(controls);
            _azimuth.ValueChanged+=(s,e)=>UpdateCamera();
            _elevation.ValueChanged+=(s,e)=>UpdateCamera();
            _zoom.ValueChanged+=(s,e)=>UpdateCamera();
            _cutaway.Checked+=(s,e)=>Rebuild();
            _cutaway.Unchecked+=(s,e)=>Rebuild();
        }
        private static TextBlock Label(string text)
        {
            return new TextBlock {Text=text,Foreground=Brushes.LightGray,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)};
        }
        public void SetSnapshot(SwitchGeometrySnapshot snapshot)
        {
            _snapshot=snapshot;
            Rebuild();
            UpdateCamera();
        }
        private void UpdateCamera()
        {
            if(_snapshot==null) return;
            var p=_snapshot.Package;
            double radius=Math.Max(p.Length,Math.Max(p.Width,p.Height+p.ActuatorHeight))*_zoom.Value*2;
            double a=_azimuth.Value*Math.PI/180,e=_elevation.Value*Math.PI/180;
            var target=new Point3D(0,0,p.Height*.15);
            var location=new Point3D(radius*Math.Cos(e)*Math.Cos(a),radius*Math.Cos(e)*Math.Sin(a),radius*Math.Sin(e));
            _camera.Position=location;
            _camera.LookDirection=target-location;
            _camera.UpDirection=new Vector3D(0,0,1);
        }
        private void Rebuild()
        {
            var group=new Model3DGroup();
            group.Children.Add(new AmbientLight(Color.FromRgb(110,110,110)));
            group.Children.Add(new DirectionalLight(Colors.White,new Vector3D(-1,1,-2)));
            group.Children.Add(new DirectionalLight(Color.FromRgb(140,165,200),new Vector3D(1,-1,-.5)));
            if(_snapshot==null) { _visual.Content=group; return; }
            var p=_snapshot.Package;
            var body=Material(p.BodyMaterial==SwitchBodyMaterial.MetalPanel?Color.FromRgb(125,139,150):Color.FromRgb(47,63,79));
            var silver=Material(Color.FromRgb(188,201,214));
            var copper=Material(Color.FromRgb(193,128,65));
            var red=Material(Color.FromRgb(173,48,48));
            var gold=Material(Color.FromRgb(219,178,75));
            bool cutaway=_cutaway.IsChecked==true;
            if(p.Style==SwitchPackageStyle.GlassReed)
            {
                var glass=Material(Color.FromArgb(70,140,198,211));
                Add(group,CylinderX(new SwitchPoint(0,0,0),p.Width*.5,p.Length,48),glass);
            }
            else if(cutaway)
            {
                Add(group,Box(new SwitchPoint(0,0,-p.Height*.43),p.Length,p.Width,p.Height*.14),body);
                Add(group,Box(new SwitchPoint(0,p.Width*.43,0),p.Length,p.Width*.14,p.Height),body);
                Add(group,Box(new SwitchPoint(-p.Length*.45,0,0),p.Length*.1,p.Width,p.Height),body);
            }
            else Add(group,Box(new SwitchPoint(0,0,0),p.Length,p.Width,p.Height),body);
            foreach(var pin in p.Pins)
                Add(group,Tube(pin.BodyAnchor,pin.TerminalEnd,pin.Diameter*.5),silver);
            if(cutaway||p.Style==SwitchPackageStyle.GlassReed)
                foreach(var contact in _snapshot.Contacts)
                {
                    Add(group,Tube(contact.Common,contact.MovingContact,.00018),copper);
                    Add(group,Box(contact.FixedContact,.0007,.0007,.0003),gold);
                    Add(group,Box(contact.MovingContact,.00065,.00065,.00025),contact.Closed?gold:silver);
                }
            foreach(var actuator in _snapshot.Actuators)
            {
                if(p.Style==SwitchPackageStyle.GlassReed) continue;
                var moving=new Model3DGroup();
                double length=p.Style==SwitchPackageStyle.DipBank?p.Length/Math.Max(1,_snapshot.Actuators.Count)*.65:p.ActuatorLength;
                if(p.Style==SwitchPackageStyle.Toggle)
                {
                    Add(moving,Tube(new SwitchPoint(0,0,-p.ActuatorHeight*.5),new SwitchPoint(0,0,p.ActuatorHeight*.7),p.ActuatorWidth*.15),silver);
                    Add(moving,Box(new SwitchPoint(0,0,p.ActuatorHeight*.8),length*.45,p.ActuatorWidth*.6,p.ActuatorHeight*.5),red);
                }
                else if(p.Style==SwitchPackageStyle.Rotary)
                {
                    Add(moving,CylinderZ(new SwitchPoint(0,0,0),Math.Min(length,p.ActuatorWidth)*.5,p.ActuatorHeight,48),body);
                    Add(moving,Box(new SwitchPoint(length*.2,0,p.ActuatorHeight*.52),length*.45,p.ActuatorWidth*.12,p.ActuatorHeight*.06),silver);
                }
                else if(p.Style==SwitchPackageStyle.MicroLever||p.Style==SwitchPackageStyle.LimitLever)
                {
                    Add(moving,Box(new SwitchPoint(length*.35,0,0),length*1.5,p.ActuatorWidth*.3,p.ActuatorHeight*.12),silver);
                    Add(moving,CylinderX(new SwitchPoint(length,0,0),p.ActuatorHeight*.3,p.ActuatorWidth*.45,32),body);
                }
                else Add(moving,Box(new SwitchPoint(0,0,0),length,p.ActuatorWidth,p.ActuatorHeight),red);
                var transform=new Transform3DGroup();
                var axis=p.Style==SwitchPackageStyle.Rotary?new Vector3D(0,0,1):new Vector3D(0,1,0);
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,actuator.AngleRadians*180/Math.PI)));
                transform.Children.Add(new TranslateTransform3D(actuator.Centre.X,actuator.Centre.Y,actuator.Centre.Z));
                moving.Transform=transform;
                group.Children.Add(moving);
            }
            _visual.Content=group;
        }
        private static Material Material(Color color)
        {
            var group=new MaterialGroup();
            group.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(color.A,210,218,225)),35));
            return group;
        }
        private static void Add(Model3DGroup group,MeshGeometry3D mesh,Material material)
        {
            var model=new GeometryModel3D(mesh,material) {BackMaterial=material};
            group.Children.Add(model);
        }
        private static Point3D Point(SwitchPoint p) => new Point3D(p.X,p.Y,p.Z);
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int i=mesh.Positions.Count;
            mesh.Positions.Add(a);
            mesh.Positions.Add(b);
            mesh.Positions.Add(c);
            mesh.Positions.Add(d);
            mesh.TriangleIndices.Add(i);
            mesh.TriangleIndices.Add(i+1);
            mesh.TriangleIndices.Add(i+2);
            mesh.TriangleIndices.Add(i);
            mesh.TriangleIndices.Add(i+2);
            mesh.TriangleIndices.Add(i+3);
        }
        private static MeshGeometry3D Box(SwitchPoint centre,double length,double width,double height)
        {
            var mesh=new MeshGeometry3D();
            var points=new Point3D[8];
            for(int i=0;i<8;i++) points[i]=new Point3D(centre.X+((i&1)==0?-1:1)*length*.5,centre.Y+((i&2)==0?-1:1)*width*.5,centre.Z+((i&4)==0?-1:1)*height*.5);
            Quad(mesh,points[0],points[1],points[3],points[2]);
            Quad(mesh,points[4],points[6],points[7],points[5]);
            Quad(mesh,points[0],points[4],points[5],points[1]);
            Quad(mesh,points[2],points[3],points[7],points[6]);
            Quad(mesh,points[0],points[2],points[6],points[4]);
            Quad(mesh,points[1],points[5],points[7],points[3]);
            return mesh;
        }
        private static MeshGeometry3D Tube(SwitchPoint a,SwitchPoint b,double radius)
        {
            var mesh=new MeshGeometry3D();
            Vector3D axis=Point(b)-Point(a);
            if(axis.Length<1e-15) return mesh;
            axis.Normalize();
            var normal=Vector3D.CrossProduct(axis,new Vector3D(0,0,1));
            if(normal.Length<.01) normal=Vector3D.CrossProduct(axis,new Vector3D(0,1,0));
            normal.Normalize();
            var second=Vector3D.CrossProduct(axis,normal);
            for(int i=0;i<12;i++)
            {
                double x=2*Math.PI*i/12,y=2*Math.PI*(i+1)/12;
                var first=(normal*Math.Cos(x)+second*Math.Sin(x))*radius;
                var next=(normal*Math.Cos(y)+second*Math.Sin(y))*radius;
                Quad(mesh,Point(a)+first,Point(a)+next,Point(b)+next,Point(b)+first);
            }
            return mesh;
        }
        private static MeshGeometry3D CylinderX(SwitchPoint centre,double radius,double length,int segments)
        {
            return Cylinder(centre,radius,length,segments,true);
        }
        private static MeshGeometry3D CylinderZ(SwitchPoint centre,double radius,double length,int segments)
        {
            return Cylinder(centre,radius,length,segments,false);
        }
        private static MeshGeometry3D Cylinder(SwitchPoint centre,double radius,double length,int segments,bool axisX)
        {
            var mesh=new MeshGeometry3D();
            Func<double,double,Point3D> point=(angle,axial)=>axisX?
                new Point3D(centre.X+axial,centre.Y+radius*Math.Cos(angle),centre.Z+radius*Math.Sin(angle)):
                new Point3D(centre.X+radius*Math.Cos(angle),centre.Y+radius*Math.Sin(angle),centre.Z+axial);
            for(int i=0;i<segments;i++)
            {
                double a=2*Math.PI*i/segments,b=2*Math.PI*(i+1)/segments;
                Quad(mesh,point(a,-length*.5),point(b,-length*.5),point(b,length*.5),point(a,length*.5));
                Point3D low=axisX?new Point3D(centre.X-length*.5,centre.Y,centre.Z):new Point3D(centre.X,centre.Y,centre.Z-length*.5);
                Point3D high=axisX?new Point3D(centre.X+length*.5,centre.Y,centre.Z):new Point3D(centre.X,centre.Y,centre.Z+length*.5);
                Quad(mesh,low,point(b,-length*.5),point(a,-length*.5),low);
                Quad(mesh,high,point(a,length*.5),point(b,length*.5),high);
            }
            return mesh;
        }
    }
}
