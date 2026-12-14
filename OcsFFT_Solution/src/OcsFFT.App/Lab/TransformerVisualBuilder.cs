using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class TransformerVisualBuilder
    {
        public static Model3DGroup Create(TransformerConstruction construction,PartFootprint footprint)
        {
            TransformerGeometry.RequirePackageEnvelope(construction,footprint);
            var geometry=new TransformerGeometry(construction);
            var group=new Model3DGroup();
            var core=Material(construction.Style==TransformerBodyStyle.LaminatedShell?Color.FromRgb(91,97,104):Color.FromRgb(46,50,54));
            var bobbin=Material(Color.FromRgb(212,194,129));
            var copper=Material(Color.FromRgb(188,112,48));
            var enamel=Material(Color.FromRgb(156,72,37));
            var third=Material(Color.FromRgb(175,137,65));
            var terminal=Material(Color.FromRgb(174,185,196));
            var dot=Material(Color.FromRgb(236,227,194));
            foreach(var box in geometry.CoreBoxes)
            {
                Add(group,Box(box.Centre,box.Length,box.Width,box.Height),box.IsBobbin?bobbin:core);
                if(!box.IsBobbin&&construction.Style==TransformerBodyStyle.LaminatedShell)
                {
                    for(int layer=1;layer<10;layer++)
                    {
                        double y=box.Centre.Y-box.Width*.5+layer*box.Width/10;
                        Add(group,Box(new TransformerPoint(box.Centre.X,y,box.Centre.Z+box.Height*.502),box.Length,Math.Min(.00004,box.Width/100),.000025),terminal);
                    }
                }
            }
            if(geometry.CoreRing.Count>0) Add(group,Tube(geometry.CoreRing,geometry.CoreRingTubeRadius,16),core);
            foreach(var winding in geometry.Windings)
            {
                var material=winding.Winding==0?copper:winding.Winding==1?enamel:third;
                Add(group,Tube(winding.Points,winding.WireRadius,8),material);
                for(int end=0;end<2;end++)
                {
                    int index=winding.Winding*2+end;
                    double x=((double)index/(construction.WindingCount*2-1)-.5)*footprint.PinPitchM;
                    bool firstPath=end==winding.DotPathEnd;
                    var start=winding.Points[firstPath?0:winding.Points.Count-1];
                    var exit=new TransformerPoint(x,0,-footprint.BodyHeightM*.5);
                    var bend=new TransformerPoint(x,construction.Value("windingRadius")*1.1,-construction.Value("bodyHeight")*.35);
                    Add(group,Tube(new[] {start,bend,exit},construction.Value("leadDiameter")*.5,10),terminal);
                    if(end==0)
                        Add(group,Box(new TransformerPoint(x,-construction.Value("bodyWidth")*.45,construction.Value("bodyHeight")*.45),.0008,.0008,.0002),dot);
                }
            }
            return group;
        }
        private static Material Material(Color color)
        {
            var result=new MaterialGroup();
            result.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            result.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(220,222,225)),35));
            return result;
        }
        private static void Add(Model3DGroup group,MeshGeometry3D mesh,Material material)
        {
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int start=mesh.Positions.Count;
            mesh.Positions.Add(a);
            mesh.Positions.Add(b);
            mesh.Positions.Add(c);
            mesh.Positions.Add(d);
            foreach(int index in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(start+index);
        }
        private static MeshGeometry3D Box(TransformerPoint centre,double length,double width,double height)
        {
            var mesh=new MeshGeometry3D();
            var p=new Point3D[8];
            for(int i=0;i<8;i++)
                p[i]=new Point3D(centre.X+((i&1)==0?-.5:.5)*length,centre.Y+((i&2)==0?-.5:.5)*width,centre.Z+((i&4)==0?-.5:.5)*height);
            Quad(mesh,p[0],p[2],p[3],p[1]);
            Quad(mesh,p[4],p[5],p[7],p[6]);
            Quad(mesh,p[0],p[1],p[5],p[4]);
            Quad(mesh,p[2],p[6],p[7],p[3]);
            Quad(mesh,p[0],p[4],p[6],p[2]);
            Quad(mesh,p[1],p[3],p[7],p[5]);
            return mesh;
        }
        private static Point3D Point(TransformerPoint p) => new Point3D(p.X,p.Y,p.Z);
        private static MeshGeometry3D Tube(IReadOnlyList<TransformerPoint> path,double radius,int sides)
        {
            var mesh=new MeshGeometry3D();
            var points=new Point3D[path.Count,sides];
            Vector3D lastNormal=new Vector3D(0,0,1);
            for(int index=0;index<path.Count;index++)
            {
                Vector3D tangent=Point(path[Math.Min(index+1,path.Count-1)])-Point(path[Math.Max(index-1,0)]);
                if(tangent.Length<1e-15) throw new ArgumentException("Degenerate transformer wire path.");
                tangent.Normalize();
                var normal=lastNormal-tangent*Vector3D.DotProduct(lastNormal,tangent);
                if(normal.Length<1e-8) normal=Vector3D.CrossProduct(tangent,new Vector3D(0,1,0));
                if(normal.Length<1e-8) normal=Vector3D.CrossProduct(tangent,new Vector3D(1,0,0));
                normal.Normalize();
                var second=Vector3D.CrossProduct(tangent,normal);
                for(int side=0;side<sides;side++)
                {
                    double angle=2*Math.PI*side/sides;
                    points[index,side]=Point(path[index])+radius*(Math.Cos(angle)*normal+Math.Sin(angle)*second);
                }
                lastNormal=normal;
            }
            for(int index=1;index<path.Count;index++)
                for(int side=0;side<sides;side++)
                    Quad(mesh,points[index-1,side],points[index-1,(side+1)%sides],points[index,(side+1)%sides],points[index,side]);
            return mesh;
        }
    }
    public sealed partial class LabScene3D
    {
        private void AddTransformerConstruction(ComponentInstance component,PartTemplate template,Placement pose,TransformerConstruction construction)
        {
            var visual=TransformerVisualBuilder.Create(construction,template.Footprint);
            foreach(var child in visual.Children.OfType<GeometryModel3D>())
            {
                var mesh=((MeshGeometry3D)child.Geometry).Clone();
                for(int index=0;index<mesh.Positions.Count;index++)
                {
                    var p=mesh.Positions[index];
                    mesh.Positions[index]=StorageLocalPoint(pose,p.X,p.Y,p.Z);
                }
                AddDynamicMesh(mesh,child.Material);
            }
        }
    }
}
