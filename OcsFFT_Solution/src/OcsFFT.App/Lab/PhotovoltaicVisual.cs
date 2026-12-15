using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class PhotovoltaicVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.Photovoltaic??throw new ArgumentException("Independent finite-carrier photovoltaic package required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual photovoltaic tint requires retained run layout.");
            var p=part.Analog.Package;
            double l=p.Length,w=p.Width,h=p.Height;
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,PhotovoltaicModel.Temperature);
            double carriers=sample==null?m.V("initialCarrierCoulombs"):sample.State(run.Layout,part,PhotovoltaicModel.Carrier);
            double irradiance=part.Drive.At(sample?.Seconds??0);
            double warmth=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
            double excitation=Math.Clamp(carriers/m.V("maximumCarrierCoulombs"),0,1);
            double illumination=Math.Clamp(irradiance/m.V("maximumIrradiance"),0,1);
            var group=new Model3DGroup();
            var ceramic=Material(121,125,133);
            var frame=Material(55,64,73);
            var silicon=Material((byte)(30+120*warmth),60,(byte)(110+100*excitation));
            var metal=Material(190,196,202);
            var glass=Material((byte)(50+55*illumination),(byte)(90+90*illumination),(byte)(120+90*illumination));
            Box(group,-l*.5,-w*.5,-h*.5,l,w,h*.22,ceramic);
            Box(group,-l*.5,-w*.5,-h*.3,l,w*.07,h*.8,frame);
            Box(group,-l*.5,w*.43,-h*.3,l,w*.07,h*.8,frame);
            Box(group,-l*.5,-w*.43,-h*.3,l*.055,w*.86,h*.8,frame);
            Box(group,l*.445,-w*.43,-h*.3,l*.055,w*.86,h*.8,frame);
            Box(group,-l*.40,-w*.35,-h*.25,l*.80,w*.70,h*.12,silicon);
            if(!cutaway) Box(group,-l*.43,-w*.40,h*.27,l*.86,w*.80,h*.07,glass);
            else
            {
                Box(group,-l*.40,-w*.35,-h*.13,l*.8,w*.34,h*.045,Material(82,110,165));
                Box(group,-l*.40,-w*.35,-h*.085,l*.8,w*.34,h*.025,Material(169,107,103));
                Box(group,-l*.43,-w*.40,h*.27,l*.86,w*.18,h*.07,glass);
                Box(group,-l*.40,-w*.01,-h*.13,l*.80,w*.02,h*.07,Material(180,130,190));
            }
            for(int finger=0;finger<9;finger++)
            {
                double x=-l*.36+finger*l*.09;
                Box(group,x,-w*.30,-h*.045,l*.008,w*(cutaway?.28:.60),h*.015,metal);
            }
            Box(group,-l*.39,-w*.31,-h*.035,l*.78,w*.025,h*.02,metal);
            Box(group,-l*.46,-w*.05,-h*.20,l*.06,w*.1,h*.07,metal);
            Box(group,l*.40,-w*.05,-h*.20,l*.06,w*.1,h*.07,metal);
            Box(group,-l*.49,-w*.48,h*.18,l*.09,w*.08,h*.05,Material(231,217,155));
            return group;
        }
        private static Material Material(byte red,byte green,byte blue) => PotentiometerVisual.Material(Color.FromRgb(red,green,blue));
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
