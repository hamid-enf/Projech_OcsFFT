using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Animation;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private readonly Model3DGroup _studioLights=new Model3DGroup();
        private bool _studioDetails=true;
        private bool _studioMotionActive;
        private PointLight _studioSoftbox;
        public void SetStudioMotion(bool active)
        {
            _studioMotionActive=active; if(_studioSoftbox==null) return;
            _studioSoftbox.BeginAnimation(PointLight.PositionProperty,null);
            if(active)
            {
                var drift=new Point3DAnimation(new Point3D(-.65,.45,.65),new Point3D(-.55,.40,.70),TimeSpan.FromSeconds(24))
                    {AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase {EasingMode=EasingMode.EaseInOut}};
                Timeline.SetDesiredFrameRate(drift,20); _studioSoftbox.BeginAnimation(PointLight.PositionProperty,drift);
            }
        }
        private string _surfaceTextureId="carbon-esd";
        public void ConfigureStudio(string profile,double exposure,double accent,bool details)
        {
            _studioDetails=details;
            if(_studioSoftbox!=null) _studioSoftbox.BeginAnimation(PointLight.PositionProperty,null);
            _studioLights.Children.Clear();
            Color key=Color.FromRgb(244,248,255),fill=Color.FromRgb(145,174,207),rim=Color.FromRgb(85,174,198);
            if(profile=="warm") { key=Color.FromRgb(255,223,183); fill=Color.FromRgb(159,175,193); rim=Color.FromRgb(222,152,88); }
            else if(profile=="night") { key=Color.FromRgb(186,215,248); fill=Color.FromRgb(98,121,169); rim=Color.FromRgb(108,149,235); }
            else if(profile=="gallery") { key=Color.FromRgb(255,248,239); fill=Color.FromRgb(192,204,215); rim=Color.FromRgb(186,168,207); }
            _studioLights.Children.Add(new AmbientLight(ScaleStudio(Color.FromRgb(100,110,126),exposure)));
            _studioLights.Children.Add(new DirectionalLight(ScaleStudio(key,exposure),new Vector3D(-.5,.6,-1)));
            _studioLights.Children.Add(new DirectionalLight(ScaleStudio(fill,exposure*.7),new Vector3D(.7,-.4,-.5)));
            _studioLights.Children.Add(new DirectionalLight(ScaleStudio(rim,accent*.8*exposure),new Vector3D(.2,.8,-.25)));
            // Local softbox analogue: presentation lighting, no circuit energy.
            _studioSoftbox=new PointLight(ScaleStudio(rim,accent*.75),new Point3D(-.65,.45,.65))
                {Range=2.5,ConstantAttenuation=1,LinearAttenuation=.9,QuadraticAttenuation=.4};
            if(details) _studioLights.Children.Add(_studioSoftbox); SetStudioMotion(_studioMotionActive);
            _viewport.InvalidateVisual();
        }
        private static Color ScaleStudio(Color color,double scale)
        { return Color.FromRgb((byte)Math.Max(0,Math.Min(255,color.R*scale)),(byte)Math.Max(0,Math.Min(255,color.G*scale)),(byte)Math.Max(0,Math.Min(255,color.B*scale))); }
        private void AddStudioLighting()
        {
            if(_studioLights.Children.Count==0) ConfigureStudio("precision",1,.45,true);
            _scene.Children.Add(_studioLights);
        }
        private void AddStudioSurface(WorkbenchSurfaceAppearance style)
        {
            // Opaque material texture, not a screenshot over the 3D work area.
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open())
            {
                dc.DrawRectangle(new SolidColorBrush(style.DeskTop),null,new Rect(0,0,1024,700));
                bool wood=_surfaceTextureId=="walnut"||_surfaceTextureId=="maple";
                bool alloy=_surfaceTextureId=="arctic-alloy"||_surfaceTextureId=="titanium-red"||_surfaceTextureId=="copper-workshop";
                var random=new Random(1701);
                int count=_studioDetails?(wood?200:alloy?260:420):32;
                for(int i=0;i<count;i++)
                {
                    byte alpha=(byte)(wood?random.Next(6,27):random.Next(3,16));
                    var pen=new Pen(new SolidColorBrush(Color.FromArgb(alpha,i%2==0?(byte)255:(byte)0,i%2==0?(byte)255:(byte)0,i%2==0?(byte)255:(byte)0)),wood?.7:.4);
                    double x=random.NextDouble()*1024,y=random.NextDouble()*700;
                    if(wood)
                    {
                        var path=new StreamGeometry();
                        using(var g=path.Open()) { g.BeginFigure(new Point(0,y),false,false); g.BezierTo(new Point(310,y-5),new Point(700,y+7),new Point(1024,y-1),true,false); }
                        dc.DrawGeometry(null,pen,path);
                    }
                    else if(alloy) dc.DrawLine(pen,new Point(0,y),new Point(1024,y));
                    else dc.DrawEllipse(pen.Brush,null,new Point(x,y),.5+random.NextDouble(),.5+random.NextDouble());
                }
                if(wood) for(int i=1;i<5;i++) dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(27,0,0,0)),1),new Point(0,i*140),new Point(1024,i*140));
            }
            AddStudioPlane(-.993,.993,-.693,.693,-.01135,new DrawingBrush(drawing),false,style.DeskSpecularPower);
            // Restore a real layered ESD mat (rather than only perimeter lines).
            AddEnvironmentBox(new Point3D(0,-.18,-.00965),1.88,.994,.0022,MakeMaterial(style.Mat,null,10));
            var matDrawing=new DrawingGroup();
            using(var dc=matDrawing.Open())
            {
                dc.DrawRectangle(new SolidColorBrush(style.Mat),null,new Rect(0,0,1200,640));
                var random=new Random(41);
                var ink=new SolidColorBrush(Color.FromArgb(10,240,250,255));
                for(int i=0;i<(_studioDetails?1700:80);i++) dc.DrawEllipse(ink,null,new Point(random.NextDouble()*1200,random.NextDouble()*640),.35,.35);
                var text=new FormattedText("CIRCUIT LABORATORY   /   PRECISION WORK SURFACE",CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,new Typeface("Consolas"),10,new SolidColorBrush(Color.FromArgb(120,180,198,206)),1);
                dc.DrawText(text,new Point(40,609));
                for(int i=0;i<=90;i++) dc.DrawLine(new Pen(new SolidColorBrush(style.MatGrid),.55),new Point(25+i*12.7,10),new Point(25+i*12.7,i%10==0?21:15));
            }
            AddStudioPlane(-.938,.938,-.675,.315,-.00849,new DrawingBrush(matDrawing),false,8);
            if(!_studioDetails) return;
            // Machined edge and recessed cable-management grommets, not instruments.
            var metal=MakeMaterial(style.DeskEdge,Color.FromRgb(210,221,229),75);
            AddEnvironmentBox(new Point3D(0,-.699,-.018),1.94,.002,.003,metal);
            var ring=MakeMaterial(Color.FromRgb(38,45,54),Color.FromRgb(144,158,174),45);
            foreach(double x in new[]{-.86,.86})
            {
                AddEnvironmentMesh(CylinderZ(.023,.0012,40,new Point3D(x,.53,-.0108)),metal);
                AddEnvironmentMesh(CylinderZ(.019,.0013,40,new Point3D(x,.53,-.0106)),ring);
                AddEnvironmentBox(new Point3D(x,.53,-.00985),.029,.002,.00025,metal);
            }
            var led=new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(45,105,125)));
            AddEnvironmentBox(new Point3D(0,-.697,-.028),1.87,.0006,.0012,led);
        }
        private void AddStudioPlane(double left,double right,double bottom,double top,double z,Brush brush,bool emissive,double power)
        {
            var mesh=new MeshGeometry3D
            {
                Positions=new Point3DCollection {new Point3D(left,bottom,z),new Point3D(right,bottom,z),new Point3D(right,top,z),new Point3D(left,top,z)},
                TextureCoordinates=new PointCollection {new Point(0,1),new Point(1,1),new Point(1,0),new Point(0,0)},
                TriangleIndices=new Int32Collection {0,1,2,0,2,3}
            };
            brush.Freeze(); var material=new MaterialGroup();
            if(emissive) material.Children.Add(new EmissiveMaterial(brush)); else material.Children.Add(new DiffuseMaterial(brush));
            material.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(35,210,224,235)),power));
            AddEnvironmentMesh(mesh,material);
        }
    }
}
