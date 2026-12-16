using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ComponentAssemblyViewport : Grid
    {
        private readonly Viewport3D _view=new Viewport3D();
        private readonly ModelVisual3D _visual=new ModelVisual3D();
        private readonly PerspectiveCamera _camera=new PerspectiveCamera {FieldOfView=38,NearPlaneDistance=.00001,FarPlaneDistance=10};
        private readonly Slider _orbit=new Slider {Minimum=-180,Maximum=180,Value=-60,Width=130,Margin=new Thickness(5)};
        private readonly Slider _elevation=new Slider {Minimum=0,Maximum=85,Value=30,Width=100,Margin=new Thickness(5)};
        private readonly Slider _zoom=new Slider {Minimum=2.8,Maximum=7,Value=3.0,Width=100,Margin=new Thickness(5)};
        private readonly TextBlock _notice=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)};
        private double _span=.03;
        private Point3D _target=new Point3D(0,0,0);
        internal Point3D FramedTarget => _target;
        internal double FramedSpan => _span;
        public ComponentAssemblyViewport()
        {
            SetResourceReference(BackgroundProperty,"Brush.Surface");
            _notice.SetResourceReference(TextBlock.ForegroundProperty,"Brush.Text");
            RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            _view.Camera=_camera;
            _view.Children.Add(_visual);
            Children.Add(_view);
            var controls=new WrapPanel();
            foreach(var pair in new[] {("Orbit",_orbit),("Elevation",_elevation),("Zoom",_zoom)})
            {
                var label=new TextBlock {Text=pair.Item1,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5)};
                label.SetResourceReference(TextBlock.ForegroundProperty,"Brush.Text");
                controls.Children.Add(label);
                controls.Children.Add(pair.Item2);
                pair.Item2.ValueChanged+=(s,e)=>UpdateCamera();
            }
            Grid.SetRow(controls,1);
            Children.Add(controls);
            Grid.SetRow(_notice,2);
            Children.Add(_notice);
            Clear("No reviewed assembly.");
        }
        public void SetAssembly(Model3DGroup assembly,double span,string notice)
        {
            if(assembly==null||!double.IsFinite(span)||span<=0) throw new ArgumentException("Bounded physical assembly required.");
            Rect3D bounds=assembly.Bounds;
            if(bounds.IsEmpty||!double.IsFinite(bounds.X)||!double.IsFinite(bounds.Y)||!double.IsFinite(bounds.Z)
                ||!double.IsFinite(bounds.SizeX)||!double.IsFinite(bounds.SizeY)||!double.IsFinite(bounds.SizeZ))
                throw new ArgumentException("A finite, non-empty package envelope is required for preview framing.");
            _target=new Point3D(bounds.X+bounds.SizeX*.5,bounds.Y+bounds.SizeY*.5,bounds.Z+bounds.SizeZ*.5);
            _span=Math.Max(Math.Max(bounds.SizeX,Math.Max(bounds.SizeY,bounds.SizeZ)),Math.Max(.004,span));
            var scene=new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(100,110,125)));
            scene.Children.Add(new DirectionalLight(Colors.White,new Vector3D(-1,1,-2)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(140,170,200),new Vector3D(1,-1,-.5)));
            scene.Children.Add(assembly);
            _visual.Content=scene;
            _notice.Text=notice;
            UpdateCamera();
        }
        public void Clear(string notice)
        {
            _visual.Content=null;
            _notice.Text=notice;
        }
        private void UpdateCamera()
        {
            double distance=_span*_zoom.Value,a=_orbit.Value*Math.PI/180,e=_elevation.Value*Math.PI/180;
            var offset=new Vector3D(distance*Math.Cos(e)*Math.Cos(a),
                distance*Math.Cos(e)*Math.Sin(a),distance*Math.Sin(e));
            _camera.Position=_target+offset;
            _camera.LookDirection=_target-_camera.Position;
            _camera.UpDirection=new Vector3D(0,0,1);
        }
    }
}
