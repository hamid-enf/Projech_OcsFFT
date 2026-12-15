using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private readonly Dictionary<ComponentInstanceId,GeometryModel3D> _ledBodies=new Dictionary<ComponentInstanceId,GeometryModel3D>();
        public void SetLedObservation(ComponentInstanceId owner,LedOperatingObservation observation)
        {
            if(observation!=null) SetLedDisplayLevel(owner,observation.DisplayLevel);
        }
        public void ResetLedObservations()
        { foreach(var owner in _ledBodies.Keys) SetLedDisplayLevel(owner,0); }
        private void SetLedDisplayLevel(ComponentInstanceId owner,double level)
        {
            GeometryModel3D body;
            if(!_ledBodies.TryGetValue(owner,out body)) return;
            if(!double.IsFinite(level)) level=0;
            level=Math.Clamp(level,0,1);
            var component=_activeGraph?.Component(owner);
            var profile=DiscreteLibraryProfiles.Find(component?.Definition.Value);
            if(profile?.BodyFinish=="infrared"||profile?.BodyFinish=="uv") level=0;
            Color colour=DiscreteBodyColour(component?.Definition.Value,Color.FromRgb(185,53,47));
            var material=new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb((byte)(colour.R*.55),(byte)(colour.G*.55),(byte)(colour.B*.55)))));
            material.Children.Add(new SpecularMaterial(new SolidColorBrush(Colors.LightGray),65));
            material.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb((byte)(colour.R*level),(byte)(colour.G*level),(byte)(colour.B*level)))));
            material.Freeze(); body.Material=material; body.BackMaterial=material;
        }
        private static MeshGeometry3D LedCathodeFlange(Placement pose,PartFootprint footprint)
        {
            var mesh=CylinderZ(footprint.BodyWidthM*.48,.00045,48,
                new Point3D(pose.X,pose.Y,pose.Z-footprint.BodyHeightM*.46)).Clone();
            // CylinderZ returns a frozen shared-ready mesh. The cathode flat is
            // a per-instance deformation and must modify a deep mutable clone.
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians),flat=footprint.BodyWidthM*.40;
            for(int i=0;i<mesh.Positions.Count;i++)
            {
                var point=mesh.Positions[i]; double x=point.X-pose.X,y=point.Y-pose.Y;
                double along=x*c+y*s;
                if(along>flat) mesh.Positions[i]=new Point3D(point.X-(along-flat)*c,point.Y-(along-flat)*s,point.Z);
            }
            return mesh;
        }
        private void AddCanPolarityMarks(Placement pose,PartFootprint footprint)
        {
            // Pin 2 is negative, located on the +local-X side. Marks rotate
            // with the package, not with the camera or a fixed world axis.
            double radius=footprint.BodyWidthM*.5;
            var band=new MeshGeometry3D();
            for(int row=0;row<2;row++) for(int k=0;k<=16;k++)
            {
                double a=pose.RotationRadians+(k/16.0-.5)*.85;
                band.Positions.Add(new Point3D(pose.X+Math.Cos(a)*radius*.975,pose.Y+Math.Sin(a)*radius*.975,
                    pose.Z+(row==0?-.43:.43)*footprint.BodyHeightM));
            }
            for(int k=0;k<16;k++) foreach(int index in new[]{k,k+1,k+17,k+1,k+18,k+17}) band.TriangleIndices.Add(index);
            AddDynamicMesh(band,MakeMaterial(Color.FromRgb(193,198,189),null,8));
            var white=MakeMaterial(Color.FromRgb(35,39,42),null,8);
            for(int row=0;row<4;row++)
            {
                var centre=AlongComponentAxis(pose,radius*.965,0);
                double z=pose.Z+footprint.BodyHeightM*(row/5.0-.3);
                double dx=-Math.Sin(pose.RotationRadians)*radius*.22,dy=Math.Cos(pose.RotationRadians)*radius*.22;
                AddDynamicMesh(CreateTubePath(new[]{new Point3D(centre.X-dx,centre.Y-dy,z),new Point3D(centre.X+dx,centre.Y+dy,z)},.000065,8),white);
            }
        }
    }
}
