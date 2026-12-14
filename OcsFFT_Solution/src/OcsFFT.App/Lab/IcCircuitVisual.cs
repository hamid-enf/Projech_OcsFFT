using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class IcCircuitVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,int endpoint,bool currentColor,bool fields)
        {
            if(part?.Analog?.GeneralIc==null) throw new ArgumentException("Actual general IC required for branch-level physical view.");
            var circuit=new IcCircuitGraph(run,part.Id,endpoint);
            var layout=new IcCircuitLayout(circuit,part.Analog.Package);
            var group=new Model3DGroup();
            double l=layout.Length,w=layout.Width,h=layout.Height;
            AddBox(group,0,0,-h*.22,l*.83,w*.83,h*.08,Material(53,67,87));
            AddBox(group,0,0,-h*.14,l*.74,w*.72,h*.06,Material(154,109,65));
            double peak=Math.Max(1e-30,circuit.Elements.Max(e=>currentColor?Math.Abs(e.Amps):Math.Abs(e.HeatWork/circuit.Step)));
            foreach(var glyph in layout.Glyphs)
            {
                var element=glyph.Element;
                if(!fields&&element.Kind==IcCircuitElementKind.Capacitor) continue;
                double value=currentColor?Math.Abs(element.Amps):Math.Abs(element.HeatWork/circuit.Step);
                double normalized=Math.Sqrt(Math.Clamp(value/peak,0,1));
                var color=currentColor?Material((byte)(65+160*normalized),(byte)(123+90*normalized),(byte)(192-90*normalized)):Material((byte)(72+175*normalized),(byte)(139-55*normalized),(byte)(190-125*normalized));
                var center=Point(glyph.Center);
                var metal=Material(176,132,80);
                double sx=l*.018,sy=w*.018,sz=h*.02;
                Rod(group,Point(glyph.Start),new Point3D(center.X-sx,center.Y,center.Z),h*.003,metal);
                Rod(group,new Point3D(center.X+sx,center.Y,center.Z),Point(glyph.Finish),h*.003,metal);
                if(element.Kind==IcCircuitElementKind.Capacitor)
                {
                    AddBox(group,center.X-sx*.22,center.Y,center.Z,sx*.18,sy*2,sz*2,color);
                    AddBox(group,center.X+sx*.22,center.Y,center.Z,sx*.18,sy*2,sz*2,color);
                }
                else if(element.Kind==IcCircuitElementKind.Resistor)
                {
                    AddBox(group,center.X,center.Y,center.Z,sx*1.3,sy*.8,sz,color);
                    AddBox(group,center.X-sx*.25,center.Y,center.Z+sz*.6,sx*.12,sy*.85,sz*.2,Material(214,195,149));
                    AddBox(group,center.X+sx*.25,center.Y,center.Z+sz*.6,sx*.12,sy*.85,sz*.2,Material(214,195,149));
                }
                else
                {
                    PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(center.X,center.Y,center.Z,Math.Min(sx,sy),sz,16),color);
                }
            }
            foreach(var pin in part.Analog.Package.Pins)
            {
                Rod(group,Point(pin.Anchor),Point(layout.PinLocations[pin.Id]),h*.005,Material(187,145,85));
                double fraction=Math.Clamp(circuit.Volts[pin.Id]/Math.Max(1e-9,circuit.Volts["VDD"]),0,1);
                AddBox(group,pin.Anchor.X,pin.Anchor.Y,h*.04,pin.Radius*1.5,pin.Radius*1.5,h*.04,Material((byte)(65+170*fraction),145,(byte)(205-145*fraction)));
            }
            return group;
        }
        private static Point3D Point(IsolatedPackagePoint p) => new Point3D(p.X,p.Y,p.Z);
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void AddBox(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        private static void Rod(Model3DGroup group,Point3D start,Point3D finish,double radius,Material material)
        {
            var direction=finish-start;
            double length=direction.Length;
            if(length<1e-12) return;
            direction.Normalize();
            var rod=new Model3DGroup();
            PotentiometerVisual.Add(rod,PotentiometerVisual.Cylinder(0,0,0,radius,length,8),material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+finish.X)*.5,(start.Y+finish.Y)*.5,(start.Z+finish.Z)*.5));
            rod.Transform=transform;
            group.Children.Add(rod);
        }
    }
}
