using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class TransformerViewport : Grid
    {
        private readonly Viewport3D _view=new Viewport3D();
        private readonly ModelVisual3D _visual=new ModelVisual3D();
        private readonly PerspectiveCamera _camera=new PerspectiveCamera();
        private readonly Slider _azimuth=new Slider {Minimum=-180,Maximum=180,Value=-50,Width=100,Margin=new Thickness(4)};
        private readonly Slider _elevation=new Slider {Minimum=0,Maximum=85,Value=25,Width=100,Margin=new Thickness(4)};
        private readonly Slider _distance=new Slider {Minimum=1,Maximum=5,Value=2.2,Width=100,Margin=new Thickness(4)};
        private readonly TextBlock _notice=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(5)};
        private TransformerConstruction _construction;
        public TransformerViewport()
        {
            Background=new SolidColorBrush(Color.FromRgb(18,25,36));
            RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            _camera.FieldOfView=38;
            _camera.NearPlaneDistance=.00001;
            _camera.FarPlaneDistance=10;
            _view.Camera=_camera;
            _view.Children.Add(_visual);
            Children.Add(_view);
            var controls=new WrapPanel();
            controls.Children.Add(Label("Orbit"));
            controls.Children.Add(_azimuth);
            controls.Children.Add(Label("Elevation"));
            controls.Children.Add(_elevation);
            controls.Children.Add(Label("Zoom"));
            controls.Children.Add(_distance);
            Grid.SetRow(controls,1);
            Children.Add(controls);
            Grid.SetRow(_notice,2);
            Children.Add(_notice);
            _azimuth.ValueChanged+=(s,e)=>Camera();
            _elevation.ValueChanged+=(s,e)=>Camera();
            _distance.ValueChanged+=(s,e)=>Camera();
        }
        private static TextBlock Label(string text)
        {
            return new TextBlock {Text=text,Margin=new Thickness(4),Foreground=Brushes.LightGray,VerticalAlignment=VerticalAlignment.Center};
        }
        public void ShowConstruction(TransformerConstruction construction,PartFootprint footprint)
        {
            _construction=construction;
            var scene=new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(110,115,125)));
            scene.Children.Add(new DirectionalLight(Colors.White,new Vector3D(-1,1,-2)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(150,170,195),new Vector3D(1,-1,-.5)));
            scene.Children.Add(TransformerVisualBuilder.Create(construction,footprint));
            _visual.Content=scene;
            _notice.Text=new TransformerGeometry(construction).Describe()+"\nSame body and wire meshes are used in the actual project scene. The base footprint retains explicit external pin coordinates and placement envelope. No animated field lines or temperature colors are invented.";
            Camera();
        }
        private void Camera()
        {
            if(_construction==null) return;
            double span=Math.Max(_construction.Value("bodyLength"),Math.Max(_construction.Value("bodyWidth"),_construction.Value("bodyHeight")));
            double radius=span*_distance.Value;
            double azimuth=_azimuth.Value*Math.PI/180,elevation=_elevation.Value*Math.PI/180;
            var position=new Point3D(radius*Math.Cos(elevation)*Math.Cos(azimuth),radius*Math.Cos(elevation)*Math.Sin(azimuth),radius*Math.Sin(elevation));
            _camera.Position=position;
            _camera.LookDirection=new Point3D(0,0,0)-position;
            _camera.UpDirection=new Vector3D(0,0,1);
        }
    }
}
