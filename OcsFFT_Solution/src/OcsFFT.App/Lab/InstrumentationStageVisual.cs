using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class InstrumentationStageVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var construction=part?.Analog??throw new ArgumentException("Independent actual analog instrumentation construction required.");
            var model=construction.Instrumentation??throw new ArgumentException("Actual three-stage law required, not an unrelated IC with the same external body.");
            var package=construction.Package;
            var group=new Model3DGroup();
            var black=Material(37,44,55);
            var silicon=Material(73,80,98);
            var copper=Material(194,121,66);
            var gold=Material(208,174,82);
            var silver=Material(172,185,196);
            var ceramic=Material(161,153,131);
            double l=package.Length,w=package.Width,h=package.Height;
            if(!cutaway)
            {
                Box(group,0,0,0,l,w,h,black);
                Box(group,-l*.39,-w*.30,h*.505,l*.055,w*.09,h*.018,gold);
                Box(group,-l*.45,0,h*.505,l*.025,w*.25,h*.018,ceramic);
                return group;
            }
            Box(group,0,0,-h*.44,l,w,h*.12,black);
            Box(group,0,0,-h*.30,l*.69,w*.72,h*.10,ceramic);
            double z=-h*.16;
            var frontPlus=new Point3D(-l*.20,w*.20,z);
            var frontMinus=new Point3D(-l*.20,-w*.20,z);
            var difference=new Point3D(l*.22,0,z);
            Triangle(group,frontPlus,l*.20,w*.24,h*.045,silicon);
            Triangle(group,frontMinus,l*.20,w*.24,h*.045,silicon);
            Triangle(group,difference,l*.20,w*.24,h*.045,silicon);
            Point3D Junction(string pin)
            {
                return pin switch {
                    "IN+"=>new Point3D(frontPlus.X-l*.10,frontPlus.Y+w*.06,z),
                    "RG1"=>new Point3D(frontPlus.X-l*.10,frontPlus.Y-w*.06,z),
                    "IN-"=>new Point3D(frontMinus.X-l*.10,frontMinus.Y-w*.06,z),
                    "RG2"=>new Point3D(frontMinus.X-l*.10,frontMinus.Y+w*.06,z),
                    "REF"=>new Point3D(difference.X-l*.10,0,z),
                    "OUT"=>new Point3D(difference.X+l*.10,0,z),
                    "V+"=>new Point3D(0,w*.34,z),
                    "V-"=>new Point3D(0,-w*.34,z),
                    _=>throw new ArgumentException("Unexpected independent instrumentation pin identity.")
                };
            }
            foreach(var pin in package.Pins)
            {
                var anchor=new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z);
                var intermediate=new Point3D(pin.Anchor.X*.78,pin.Anchor.Y*.78,z+h*.15);
                Rod(group,anchor,intermediate,h*.010,gold);
                Rod(group,intermediate,Junction(pin.Id),h*.010,gold);
            }
            var plusOut=new Point3D(frontPlus.X+l*.10,frontPlus.Y,z);
            var minusOut=new Point3D(frontMinus.X+l*.10,frontMinus.Y,z);
            var plusDifference=new Point3D(difference.X-l*.10,w*.06,z);
            var minusDifference=new Point3D(difference.X-l*.10,-w*.06,z);
            Rod(group,plusOut,plusDifference,h*.012,copper);
            Rod(group,minusOut,minusDifference,h*.012,copper);
            Feedback(group,plusOut,Junction("RG1"),w*.12,h*.018,copper,ceramic);
            Feedback(group,minusOut,Junction("RG2"),-w*.12,h*.018,copper,ceramic);
            Rod(group,new Point3D(-l*.37,w*.34,z),new Point3D(l*.38,w*.34,z),h*.012,silver);
            Rod(group,new Point3D(-l*.37,-w*.34,z),new Point3D(l*.38,-w*.34,z),h*.012,silver);
            if(sample!=null&&sample.HasIntervalReceipt&&run!=null)
            {
                double negative=sample.NodeVolts[part.Node("V-")];
                double span=sample.NodeVolts[part.Node("V+")]-negative;
                if(span>0)
                {
                    double plus=sample.State(run.Layout,part,ThreeStageInstrumentationModel.PlusOutput);
                    double minus=sample.State(run.Layout,part,ThreeStageInstrumentationModel.MinusOutput);
                    double output=sample.NodeVolts[part.Node("OUT")]-negative;
                    Bar(group,frontPlus,plus/span,h,Material(76,168,211));
                    Bar(group,frontMinus,minus/span,h,Material(171,116,218));
                    Bar(group,difference,output/span,h,Material(81,190,151));
                }
            }
            return group;
        }
        private static void Feedback(Model3DGroup group,Point3D output,Point3D input,double offset,double radius,Material copper,Material resistor)
        {
            var start=new Point3D(output.X,output.Y+offset,output.Z);
            var end=new Point3D(input.X,input.Y+offset,input.Z);
            Rod(group,output,start,radius,copper);
            Rod(group,start,end,radius,copper);
            Rod(group,end,input,radius,copper);
            Box(group,(start.X+end.X)*.5,(start.Y+end.Y)*.5,start.Z,Math.Abs(end.X-start.X)*.4,Math.Abs(offset)*.38,radius*3,resistor);
        }
        private static void Bar(Model3DGroup group,Point3D stage,double fraction,double height,Material color)
        {
            double scaled=Math.Clamp(fraction,0,1)*height*.5;
            if(scaled<=1e-12) return;
            Box(group,stage.X,stage.Y,stage.Z+height*.12+scaled*.5,height*.16,height*.16,scaled,color);
        }
        private static void Triangle(Model3DGroup group,Point3D center,double length,double width,double thickness,Material material)
        {
            Point3D Vertex(double x,double y,double z) => new Point3D(center.X+x,center.Y+y,center.Z+z);
            var mesh=new MeshGeometry3D();
            foreach(double z in new[] {-thickness*.5,thickness*.5})
            {
                mesh.Positions.Add(Vertex(-length*.5,-width*.5,z));
                mesh.Positions.Add(Vertex(-length*.5,width*.5,z));
                mesh.Positions.Add(Vertex(length*.5,0,z));
            }
            foreach(int index in new[] {0,2,1,3,4,5,0,1,4,0,4,3,1,2,5,1,5,4,2,0,3,2,3,5}) mesh.TriangleIndices.Add(index);
            PotentiometerVisual.Add(group,mesh,material);
        }
        private static Material Material(byte red,byte green,byte blue) => PotentiometerVisual.Material(Color.FromRgb(red,green,blue));
        private static void Box(Model3DGroup group,double x,double y,double z,double length,double width,double height,Material material)
        {
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,length,width,height),material);
        }
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            Vector3D direction=end-start;
            double length=direction.Length;
            if(length<1e-12) return;
            direction.Normalize();
            var cylinder=new Model3DGroup();
            PotentiometerVisual.Add(cylinder,PotentiometerVisual.Cylinder(0,0,0,radius,length,10),material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            double degrees=Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI;
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,degrees)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            cylinder.Transform=transform;
            group.Children.Add(cylinder);
        }
    }
}
