using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class ElectrostaticVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.Electrostatic??throw new ArgumentException("Independent variable-gap electrostatic construction required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual plate displacement needs authoritative retained run layout.");
            var body=part.Analog.Package;
            double l=body.Length,w=body.Width,h=body.Height;
            double x=sample==null?m.V("initialPosition"):sample.State(run.Layout,part,ElectrostaticModel.Position);
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,ElectrostaticModel.Temperature);
            double gap=m.Gap(x),rest=m.V("restGap");
            double voltage=sample==null?0:sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
            double warmth=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
            double signed=Math.Clamp(voltage/m.V("maximumVolts"),-1,1);
            var group=new Model3DGroup();
            var frame=Material(66,77,91);
            var dielectric=Material(162,153,125);
            var spring=Material(187,154,96);
            var fixedMetal=Material((byte)(150+65*Math.Max(0,-signed)),158,(byte)(160+65*Math.Max(0,signed)));
            var movingMetal=Material((byte)(165+65*Math.Max(0,signed)),(byte)(172-65*warmth),(byte)(182+55*Math.Max(0,-signed)));
            double thickness=Math.Min(h*.06,rest*.12),bottom=-rest*.5;
            double moving=bottom+gap;
            // Body dimensions define the explanatory frame, never the electrical C/g relation.
            Box(group,-l*.5,-w*.5,-h*.5,l,w*.12,h,frame);
            Box(group,-l*.5,w*.38,-h*.5,l,w*.12,h,frame);
            Box(group,-l*.5,-w*.38,-h*.5,l*.12,w*.76,h,frame);
            Box(group,l*.38,-w*.38,-h*.5,l*.12,w*.76,h,frame);
            Box(group,-l*.37,-w*.34,bottom-thickness*2,l*.74,w*.68,thickness,dielectric);
            double shownWidth=cutaway?w*.34:w*.68;
            Box(group,-l*.34,-w*.34,bottom-thickness,l*.68,shownWidth,thickness,fixedMetal);
            Box(group,-l*.32,-w*.32,moving,l*.64,cutaway?w*.32:w*.64,thickness,movingMetal);
            for(int side=-1;side<=1;side+=2)
            {
                double yy=side*w*.345;
                for(int i=0;i<8;i++)
                {
                    double a=-l*.30+i*l*.075,b=a+l*.075;
                    double za=i%2==0?moving+thickness:h*.35;
                    double zb=i%2==0?h*.35:moving+thickness;
                    Ribbon(group,a,yy,za,b,yy,zb,Math.Min(w*.012,thickness),spring);
                }
            }
            // The compliant electrical strap connects moving P to a fixed clamp contact.
            Ribbon(group,-l*.45,-w*.25,0,-l*.36,-w*.25,moving*.35,thickness*.6,movingMetal);
            Ribbon(group,-l*.36,-w*.25,moving*.35,-l*.30,-w*.25,moving,thickness*.6,movingMetal);
            Ribbon(group,-l*.45,w*.25,0,-l*.33,w*.25,bottom,thickness*.6,fixedMetal);
            // No force arrows, invented microscopic carriers or oscillation magnification.
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Ribbon(Model3DGroup group,double ax,double ay,double az,double bx,double by,double bz,double width,Material material)
        {
            var mesh=new MeshGeometry3D();
            mesh.Positions.Add(new Point3D(ax,ay-width*.5,az));
            mesh.Positions.Add(new Point3D(ax,ay+width*.5,az));
            mesh.Positions.Add(new Point3D(bx,by-width*.5,bz));
            mesh.Positions.Add(new Point3D(bx,by+width*.5,bz));
            foreach(int index in new[] {0,1,2,2,1,3}) mesh.TriangleIndices.Add(index);
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
        {
            if(l<=0||w<=0||h<=0) throw new ArgumentException("Positive explanatory frame/plate dimensions required.");
            var mesh=new MeshGeometry3D();
            foreach(var point in new[] {
                new Point3D(x,y,z),new Point3D(x+l,y,z),new Point3D(x+l,y+w,z),new Point3D(x,y+w,z),
                new Point3D(x,y,z+h),new Point3D(x+l,y,z+h),new Point3D(x+l,y+w,z+h),new Point3D(x,y+w,z+h)}) mesh.Positions.Add(point);
            foreach(int index in new[] {0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7}) mesh.TriangleIndices.Add(index);
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
    }
}
