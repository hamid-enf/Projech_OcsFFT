using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class ElectrochemicalCellVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell package required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual cell-state tint requires authoritative retained run.");
            var package=part.Analog.Package;
            double l=package.Length,w=package.Width,h=package.Height;
            double fraction=sample==null?m.V("initialFraction"):sample.State(run.Layout,part,ElectrochemicalCellModel.Charge);
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,ElectrochemicalCellModel.Temperature);
            double fast=sample==null?m.V("initialFastVolts"):sample.State(run.Layout,part,ElectrochemicalCellModel.Fast);
            double slow=sample==null?m.V("initialSlowVolts"):sample.State(run.Layout,part,ElectrochemicalCellModel.Slow);
            double chargeTint=Math.Clamp((fraction-m.V("minimumFraction"))/(m.V("maximumFraction")-m.V("minimumFraction")),0,1);
            double warmth=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
            double polarization=Math.Clamp((fast+slow)/(2*m.V("maximumPolarization")),-1,1);
            var group=new Model3DGroup();
            var caseMaterial=Material((byte)(80+110*warmth),91,101);
            var positive=Material(171,106,66);
            var negative=Material(72,83,98);
            var separator=Material(204,202,176);
            var chargeMaterial=Material((byte)(175-100*chargeTint),(byte)(80+120*chargeTint),95);
            var polMaterial=Material((byte)(100+100*Math.Max(0,polarization)),110,(byte)(100+100*Math.Max(0,-polarization)));
            Box(group,-l*.5,-w*.5,-h*.5,l,w,h*.10,caseMaterial);
            if(!cutaway) Box(group,-l*.5,-w*.5,-h*.4,l,w,h*.9,caseMaterial);
            else
            {
                Box(group,-l*.5,-w*.5,-h*.4,l,w*.06,h*.9,caseMaterial);
                Box(group,-l*.5,-w*.44,-h*.4,l*.045,w*.88,h*.9,caseMaterial);
                Box(group,l*.455,-w*.44,-h*.4,l*.045,w*.88,h*.9,caseMaterial);
                for(int layer=0;layer<6;layer++)
                {
                    double z=-h*.32+layer*h*.105;
                    Box(group,-l*.43,-w*.39,z,l*.86,w*.78,h*.035,positive);
                    Box(group,-l*.43,-w*.39,z+h*.035,l*.86,w*.78,h*.017,separator);
                    Box(group,-l*.43,-w*.39,z+h*.052,l*.86,w*.78,h*.035,negative);
                }
                Box(group,-l*.34,-w*.02,-h*.28,l*.10,w*.04,h*.62,polMaterial);
                Box(group,l*.24,-w*.02,-h*.28,l*.10,w*.04,h*.62,chargeMaterial);
            }
            Box(group,-l*.5,-w*.5,h*.40,l,w,h*.1,caseMaterial);
            Box(group,-l*.32,-w*.10,h*.50,l*.14,w*.2,h*.035,positive);
            Box(group,l*.18,-w*.10,h*.50,l*.14,w*.2,h*.035,negative);
            Box(group,-l*.30,-w*.035,h*.54,l*.10,w*.025,h*.012,Material(236,222,198));
            Box(group,-l*.26,-w*.075,h*.54,l*.02,w*.10,h*.012,Material(236,222,198));
            Box(group,l*.20,-w*.035,h*.54,l*.10,w*.025,h*.012,Material(218,224,232));
            Box(group,-l*.38,-w*.505,-h*.25,l*.76,w*.012,h*.18,chargeMaterial);
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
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
