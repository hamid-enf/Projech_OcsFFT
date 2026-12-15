using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class PiezoelectricVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.Piezoelectric??throw new ArgumentException("Independent piezoelectric bender required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual deformed geometry needs authoritative retained run layout.");
            var package=part.Analog.Package;
            double l=package.Length,w=package.Width,h=package.Height;
            double x=sample==null?m.V("initialPosition"):sample.State(run.Layout,part,PiezoelectricModel.Position);
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,PiezoelectricModel.Temperature);
            double absorption=sample==null?m.V("initialAbsorptionVolts"):sample.State(run.Layout,part,PiezoelectricModel.Absorption);
            double warmth=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
            double field=Math.Clamp(absorption/m.V("maximumVolts"),-1,1);
            var group=new Model3DGroup();
            var clamp=Material(77,85,94);
            var metal=Material(168,178,187);
            var ceramic=Material((byte)(150+80*warmth),(byte)(165-55*warmth),153);
            var lower=Material((byte)(145+70*Math.Max(0,field)),130,(byte)(145+70*Math.Max(0,-field)));
            Box(group,-l*.5,-w*.5,-h*.5,l*.15,w,h,clamp);
            Box(group,-l*.495,-w*.47,h*.5,l*.14,w*.94,h*.035,metal);
            double start=-l*.35,length=l*.83;
            Blade(group,start,length,w*.82,-h*.27,h*.20,x,lower,cutaway?-.03*w:-.41*w,cutaway?.02*w:.41*w);
            Blade(group,start,length,w*.82,-h*.07,h*.10,x,metal,-w*.41,w*.41);
            Blade(group,start,length,w*.82,h*.03,h*.20,x,ceramic,-w*.41,cutaway?0:w*.41);
            Blade(group,start,length,w*.82,h*.23,h*.025,x,metal,-w*.41,cutaway?0:w*.41);
            Box(group,-l*.485,-w*.30,h*.54,l*.09,w*.025,h*.015,Material(222,205,167));
            Box(group,-l*.45,-w*.34,h*.54,l*.016,w*.105,h*.015,Material(222,205,167));
            Box(group,-l*.485,w*.23,h*.54,l*.09,w*.025,h*.015,Material(214,223,231));
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Blade(Model3DGroup group,double start,double length,double width,double bottom,double thickness,double tip,Material material,double left,double right)
        {
            if(width<=0||length<=0||right<=left||thickness<=0) throw new ArgumentException("Positive explanatory blade layer dimensions required.");
            var mesh=new MeshGeometry3D();
            const int segments=48;
            for(int i=0;i<=segments;i++)
            {
                double s=i/(double)segments,deflection=tip*s*s*(3-s)*.5;
                double longitudinal=start+length*s;
                mesh.Positions.Add(new Point3D(longitudinal,left,bottom+deflection));
                mesh.Positions.Add(new Point3D(longitudinal,right,bottom+deflection));
                mesh.Positions.Add(new Point3D(longitudinal,left,bottom+thickness+deflection));
                mesh.Positions.Add(new Point3D(longitudinal,right,bottom+thickness+deflection));
                if(i==0) continue;
                int k=4*i;
                foreach(int index in new[] {k-4,k-3,k,k,k-3,k+1,k-2,k+2,k-1,k-1,k+2,k+3,k-4,k,k-2,k-2,k,k+2,k-3,k-1,k+1,k+1,k-1,k+3}) mesh.TriangleIndices.Add(index);
            }
            foreach(int index in new[] {0,2,1,1,2,3}) mesh.TriangleIndices.Add(index);
            int end=segments*4;
            foreach(int index in new[] {end,end+1,end+2,end+1,end+3,end+2}) mesh.TriangleIndices.Add(index);
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
        {
            var mesh=new MeshGeometry3D();
            foreach(var point in new[] {
                new Point3D(x,y,z),new Point3D(x+l,y,z),new Point3D(x+l,y+w,z),new Point3D(x,y+w,z),
                new Point3D(x,y,z+h),new Point3D(x+l,y,z+h),new Point3D(x+l,y+w,z+h),new Point3D(x,y+w,z+h)}) mesh.Positions.Add(point);
            foreach(int index in new[] {0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7}) mesh.TriangleIndices.Add(index);
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
    }
}
