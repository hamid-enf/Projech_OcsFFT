using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>Unbranded educational moulding details inside retained package dimensions.</summary>
    internal static class MoldedIcPackageVisual
    {
        internal static Model3DGroup Create(double length,double width,double height,string label)
        {
            var group=new Model3DGroup();
            var plastic=PotentiometerVisual.Material(Color.FromRgb(35,37,40));
            var seam=PotentiometerVisual.Material(Color.FromRgb(24,25,28));
            var face=PotentiometerVisual.Material(Color.FromRgb(46,48,51));
            var recess=PotentiometerVisual.Material(Color.FromRgb(16,17,19));
            double bevel=Math.Min(height*.22,Math.Min(length,width)*.07);
            var mesh=new MeshGeometry3D();
            Point3D[] bottom=Ring(length-2*bevel,width-2*bevel,-height*.5);
            Point3D[] lower=Ring(length,width,-height*.5+bevel);
            Point3D[] upper=Ring(length,width,height*.5-bevel);
            Point3D[] top=Ring(length-2*bevel,width-2*bevel,height*.5);
            Stitch(mesh,bottom,lower);
            Stitch(mesh,lower,upper);
            Stitch(mesh,upper,top);
            Quad(mesh,bottom[3],bottom[2],bottom[1],bottom[0]);
            Quad(mesh,top[0],top[1],top[2],top[3]);
            mesh.Freeze();
            group.Children.Add(new GeometryModel3D(mesh,plastic) {BackMaterial=plastic});
            BreakoutCarrierVisual.Box(group,0,0,0,length*1.001,width*1.001,
                Math.Min(.00008,height*.025),seam);
            double marker=Math.Min(length,width)*.065;
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-length*.34,-width*.29,
                height*.5+height*.004,marker,height*.015,28),recess);
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-length*.34,-width*.29,
                height*.5+height*.012,marker*.58,height*.008,24),face);
            // An end-face index bar, rather than a commercial manufacturer mark.
            BreakoutCarrierVisual.Box(group,-length*.44,0,height*.5+height*.006,
                Math.Max(length*.018,.00006),width*.26,height*.012,recess);
            double markWidth=Math.Min(length*.66,.026);
            BreakoutCarrierVisual.AddLabel(group,label,0,0,height*.5+height*.025,
                markWidth,Math.Min(width*.22,.0024));
            BreakoutCarrierVisual.AddLabel(group,"EDUCATIONAL",length*.06,width*.25,
                height*.5+height*.025,markWidth*.8,Math.Min(width*.12,.0012));
            return group;
        }
        internal static Model3DGroup CreateCad(double length,double width,double height,string label)
        {
            var group=new Model3DGroup();
            // Vendor body mesh only; pin geometry remains document-owned.
            group.Children.Add(PackageAssetLibrary.Create("dip-body",length,width,height));
            var face=PotentiometerVisual.Material(Color.FromRgb(46,48,51));
            var recess=PotentiometerVisual.Material(Color.FromRgb(16,17,19));
            double marker=Math.Min(length,width)*.065;
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-length*.34,-width*.29,
                height*.5+height*.004,marker,height*.015,28),recess);
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-length*.34,-width*.29,
                height*.5+height*.012,marker*.58,height*.008,24),face);
            // An end-face index bar, rather than a commercial manufacturer mark.
            BreakoutCarrierVisual.Box(group,-length*.44,0,height*.5+height*.006,
                Math.Max(length*.018,.00006),width*.26,height*.012,recess);
            double markWidth=Math.Min(length*.66,.026);
            BreakoutCarrierVisual.AddLabel(group,label,0,0,height*.5+height*.025,
                markWidth,Math.Min(width*.22,.0024));
            BreakoutCarrierVisual.AddLabel(group,"EDUCATIONAL",length*.06,width*.25,
                height*.5+height*.025,markWidth*.8,Math.Min(width*.12,.0012));
            return group;
        }
        private static Point3D[] Ring(double length,double width,double z)
        {
            return new[] {
                new Point3D(-length*.5,-width*.5,z),
                new Point3D(length*.5,-width*.5,z),
                new Point3D(length*.5,width*.5,z),
                new Point3D(-length*.5,width*.5,z)};
        }
        private static void Stitch(MeshGeometry3D mesh,Point3D[] first,Point3D[] second)
        {
            for(int i=0;i<4;i++)
            {
                int next=(i+1)%4;
                Quad(mesh,first[i],first[next],second[next],second[i]);
            }
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int at=mesh.Positions.Count;
            mesh.Positions.Add(a);
            mesh.Positions.Add(b);
            mesh.Positions.Add(c);
            mesh.Positions.Add(d);
            mesh.TriangleIndices.Add(at);
            mesh.TriangleIndices.Add(at+1);
            mesh.TriangleIndices.Add(at+2);
            mesh.TriangleIndices.Add(at);
            mesh.TriangleIndices.Add(at+2);
            mesh.TriangleIndices.Add(at+3);
        }
    }
}
