using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public BenchInstrumentLayout InstrumentLayout { get; set; }=new BenchInstrumentLayout();
        private string _instrumentDrawingId;
        private Transform3D InstrumentTransform(string id)
        {
            if(id==null) return Transform3D.Identity;
            double x=id=="$supply"?.125:-.145,y=id=="$generator"?.260:.132;
            var t=new Transform3DGroup();
            t.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),InstrumentLayout.Angle(id)),x,y,0));
            t.Children.Add(new TranslateTransform3D(InstrumentLayout.X(id)-x,InstrumentLayout.Y(id)-y,0));
            return t;
        }
        private Point3D InstrumentPoint(Point3D p,string id) { return InstrumentTransform(id).Transform(p); }
    }
}
