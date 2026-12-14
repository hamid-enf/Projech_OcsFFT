using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class PotentiometerVisual
    {
        public static Model3DGroup Create(PotentiometerPackage package,PartFootprint footprint,double position)
        {
            if(package==null) throw new ArgumentNullException(nameof(package));
            package.RequireEnvelope(footprint);
            var result=new Model3DGroup();
            var fixedBody=new Model3DGroup();
            var actuator=new Model3DGroup();
            double z=-footprint.BodyHeightM*.5+package.Height*.5;
            var metal=Material(Color.FromRgb(152,162,171));
            var polymer=Material(Color.FromRgb(47,58,67));
            var phenolic=Material(Color.FromRgb(125,76,46));
            var dark=Material(Color.FromRgb(22,27,33));
            var copper=Material(Color.FromRgb(180,114,56));
            if(package.Style==PotentiometerBodyStyle.RotaryCan)
            {
                Add(fixedBody,Cylinder(0,0,z,package.Width*.48,package.Height,48),metal);
                Add(fixedBody,Cylinder(0,0,z-package.Height*.48,package.Width*.46,.0005,48),phenolic);
                Add(fixedBody,Cylinder(0,0,z+package.Height*.52,package.ActuatorWidth*.8,.0007,32),dark);
                Add(actuator,Cylinder(0,0,footprint.BodyHeightM*.5-package.ActuatorHeight*.5,package.ActuatorWidth*.5,package.ActuatorHeight,32),metal);
                Add(actuator,Box(package.ActuatorWidth*.25,0,footprint.BodyHeightM*.5+.00002,package.ActuatorWidth*.48,.00045,.0001),dark);
                actuator.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),package.ActuatorAngle(position)*180/Math.PI));
            }
            else if(package.Style==PotentiometerBodyStyle.LinearSlider)
            {
                Add(fixedBody,Box(0,0,z,package.Length,package.Width,package.Height),metal);
                Add(fixedBody,Box(0,0,z+package.Height*.51,package.Travel+package.ActuatorWidth,package.ActuatorWidth*.65,.0003),dark);
                double x=package.ActuatorX(position);
                Add(actuator,Box(x,0,footprint.BodyHeightM*.5-package.ActuatorHeight*.5,package.ActuatorWidth,package.ActuatorWidth,package.ActuatorHeight),polymer);
                for(int i=-1;i<=1;i++)
                    Add(actuator,Box(x+i*package.ActuatorWidth*.22,0,footprint.BodyHeightM*.5+.00002,.0002,package.ActuatorWidth*.85,.0001),metal);
                for(int tick=0;tick<=10;tick++)
                    Add(fixedBody,Box((tick/10.0-.5)*package.Travel,package.Width*.36,z+package.Height*.505,.00025,package.Width*.12,.0001),dark);
            }
            else
            {
                Add(fixedBody,Box(0,0,z,package.Length,package.Width,package.Height),Material(Color.FromRgb(42,93,155)));
                Add(actuator,Cylinder(0,0,footprint.BodyHeightM*.5-package.ActuatorHeight*.5,package.ActuatorWidth*.5,package.ActuatorHeight,32),metal);
                Add(actuator,Box(0,0,footprint.BodyHeightM*.5+.00002,package.ActuatorWidth*.8,.00045,.0001),dark);
                actuator.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),package.ActuatorAngle(position)*180/Math.PI));
            }
            for(int pin=0;pin<3;pin++)
            {
                double x=(pin/2.0-.5)*footprint.PinPitchM;
                Add(fixedBody,Box(x,0,-footprint.BodyHeightM*.5,footprint.LeadDiameterM,footprint.LeadDiameterM,.001),metal);
                Add(fixedBody,Box(x,0,z-package.Height*.5+.0003,.0012,.0012,.0006),copper);
                if(pin==1) Add(fixedBody,Box(x,-package.Width*.49,z,.0006,.0003,package.Height*.6),metal);
            }
            result.Children.Add(fixedBody);
            result.Children.Add(actuator);
            return result;
        }
        internal static Material Material(Color color)
        {
            var group=new MaterialGroup();
            group.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(210,215,220)),35));
            return group;
        }
        internal static void Add(Model3DGroup group,MeshGeometry3D mesh,Material material)
        {
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int index=mesh.Positions.Count;
            foreach(var point in new[] {a,b,c,d}) mesh.Positions.Add(point);
            foreach(int offset in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(index+offset);
        }
        internal static MeshGeometry3D Box(double x,double y,double z,double length,double width,double height)
        {
            var mesh=new MeshGeometry3D();
            var p=new Point3D[8];
            for(int i=0;i<8;i++) p[i]=new Point3D(x+((i&1)==0?-.5:.5)*length,y+((i&2)==0?-.5:.5)*width,z+((i&4)==0?-.5:.5)*height);
            foreach(var face in new[] {new[] {0,2,3,1},new[] {4,5,7,6},new[] {0,1,5,4},new[] {2,6,7,3},new[] {0,4,6,2},new[] {1,3,7,5}})
                Quad(mesh,p[face[0]],p[face[1]],p[face[2]],p[face[3]]);
            return mesh;
        }
        internal static MeshGeometry3D Cylinder(double x,double y,double z,double radius,double height,int sides)
        {
            var mesh=new MeshGeometry3D();
            for(int side=0;side<sides;side++)
            {
                double a=2*Math.PI*side/sides,b=2*Math.PI*(side+1)/sides;
                var p=new Point3D(x+radius*Math.Cos(a),y+radius*Math.Sin(a),z-height*.5);
                var q=new Point3D(x+radius*Math.Cos(b),y+radius*Math.Sin(b),z-height*.5);
                var r=new Point3D(q.X,q.Y,z+height*.5);
                var s=new Point3D(p.X,p.Y,z+height*.5);
                Quad(mesh,p,q,r,s);
                Quad(mesh,new Point3D(x,y,z-height*.5),q,p,new Point3D(x,y,z-height*.5));
                Quad(mesh,new Point3D(x,y,z+height*.5),s,r,new Point3D(x,y,z+height*.5));
            }
            return mesh;
        }
    }
    public sealed partial class LabScene3D
    {
        private void AddPotentiometer(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var model=PartValues!=null&&PartValues.TryGet(component.Id,out var value)?value.Potentiometer:null;
            if(model==null) model=PotentiometerModel.Educational(component.Definition.Value);
            var group=PotentiometerVisual.Create(PotentiometerPackage.ForDefinition(component.Definition.Value),template.Footprint,model.Position);
            AddPotentiometerGroup(group,Transform3D.Identity,pose,component.Id);
        }
        private void AddPotentiometerGroup(Model3DGroup group,Transform3D parent,Placement pose,ComponentInstanceId owner)
        {
            var transform=new Transform3DGroup();
            transform.Children.Add(group.Transform);
            transform.Children.Add(parent);
            foreach(var child in group.Children)
            {
                if(child is Model3DGroup nested) AddPotentiometerGroup(nested,transform,pose,owner);
                else if(child is GeometryModel3D geometry)
                {
                    var mesh=((MeshGeometry3D)geometry.Geometry).Clone();
                    for(int index=0;index<mesh.Positions.Count;index++)
                    {
                        var p=transform.Transform(mesh.Positions[index]);
                        mesh.Positions[index]=StorageLocalPoint(pose,p.X,p.Y,p.Z);
                    }
                    var rendered=new GeometryModel3D(mesh,geometry.Material) {BackMaterial=geometry.Material};
                    FreezeGeometryAndMaterial(rendered);
                    _scene.Children.Add(rendered);
                    _pickables.Add(new MeshHit(rendered,owner,default(PinId)));
                }
            }
        }
    }
}
