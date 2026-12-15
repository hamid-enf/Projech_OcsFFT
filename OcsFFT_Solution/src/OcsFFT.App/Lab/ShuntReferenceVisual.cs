using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class ShuntReferenceVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.ShuntReference??throw new ArgumentException("Independent avalanche-reference package required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual field tint requires authoritative retained run.");
            var p=part.Analog.Package;
            double l=p.Length,w=p.Width,h=p.Height;
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,ShuntReferenceModel.Temperature);
            double junction=sample==null?m.V("initialJunctionVolts"):sample.State(run.Layout,part,ShuntReferenceModel.Junction);
            double warmth=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
            double field=Math.Clamp(Math.Abs(junction)/m.V("maximumReverseVolts"),0,1);
            var body=ColorMaterial(48,55,61);
            var stripe=ColorMaterial(211,218,221);
            var metal=ColorMaterial(154,161,167);
            var ceramic=ColorMaterial(170,156,125);
            var die=ColorMaterial((byte)(80+170*warmth),(byte)(91-40*warmth),80);
            var fieldMaterial=ColorMaterial((byte)(65+150*field),95,(byte)(175-100*field));
            var group=new Model3DGroup();
            if(!cutaway)
            {
                Box(group,-l*.5,-w*.5,-h*.5,l,w,h,body);
                Box(group,-l*.39,-w*.505,-h*.505,l*.08,w*1.01,h*1.01,stripe);
            }
            else
            {
                Box(group,-l*.5,-w*.5,-h*.5,l,w,h*.16,body);
                Box(group,-l*.5,-w*.5,-h*.5,l,w*.14,h,body);
                Box(group,-l*.39,-w*.51,-h*.51,l*.08,w*.16,h*1.02,stripe);
                Box(group,-l*.37,-w*.28,-h*.32,l*.74,w*.56,h*.12,ceramic);
                Box(group,-l*.15,-w*.19,-h*.20,l*.30,w*.38,h*.24,die);
                Box(group,-l*.025,-w*.195,-h*.20,l*.05,w*.39,h*.245,fieldMaterial);
                Box(group,-l*.41,-w*.1,-h*.18,l*.26,w*.2,h*.08,metal);
                Box(group,l*.15,-w*.1,-h*.18,l*.26,w*.2,h*.08,metal);
                foreach(var pin in p.Pins)
                {
                    double sign=pin.Id=="P"?-1:1;
                    Rod(group,new Point3D(sign*l*.4,0,-h*.12),new Point3D(sign*l*.13,0,h*.08),Math.Min(w,h)*.025,metal);
                    Rod(group,new Point3D(sign*l*.13,0,h*.08),new Point3D(sign*l*.1,0,h*.04),Math.Min(w,h)*.025,metal);
                }
            }
            return group;
        }
        private static Material ColorMaterial(byte red,byte green,byte blue) => PotentiometerVisual.Material(Color.FromRgb(red,green,blue));
        private static void Box(Model3DGroup group,double x,double y,double z,double length,double width,double height,Material material)
        {
            var mesh=new MeshGeometry3D();
            foreach(var p in new[] {
                new Point3D(x,y,z),new Point3D(x+length,y,z),new Point3D(x+length,y+width,z),new Point3D(x,y+width,z),
                new Point3D(x,y,z+height),new Point3D(x+length,y,z+height),new Point3D(x+length,y+width,z+height),new Point3D(x,y+width,z+height)}) mesh.Positions.Add(p);
            foreach(int i in new[] {0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7}) mesh.TriangleIndices.Add(i);
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var direction=end-start;
            double length=direction.Length;
            if(length<=0) throw new ArgumentException("Positive explanatory bond segment required.");
            direction.Normalize();
            var rod=new Model3DGroup();
            PotentiometerVisual.Add(rod,PotentiometerVisual.Cylinder(0,0,0,radius,length,24),material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            rod.Transform=transform;
            group.Children.Add(rod);
        }
    }
}
