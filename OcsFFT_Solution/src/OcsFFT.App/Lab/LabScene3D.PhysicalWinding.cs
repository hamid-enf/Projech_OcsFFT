using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private WoundInductorGeometry ConfiguredPhysicalWinding(ComponentInstance component,PartFootprint footprint)
        {
            if(PartValues==null||!PartValues.TryGet(component.Id,out var value)||value.Passive?.Winding==null) return null;
            var model=value.Passive.Winding;
            model.ValidateDefinition(component.Definition.Value);
            model.ValidatePrimary(value.Primary);
            return WoundInductorGeometry.Create(model,footprint);
        }
        private static MeshGeometry3D PhysicalWindingBody(Placement pose,WoundInductorGeometry geometry)
        {
            var model=geometry.Model;
            if(model.IsToroid)
                return TuningRing(pose,model["coreInnerRadius"].Typ,model["coreOuterRadius"].Typ,0,model["coreHeight"].Typ,false);
            if(model.Law==WoundInductorKind.LongAirSolenoid)
                return new MeshGeometry3D();
            if(model.IsVertical)
            {
                double wire=model["insulatedDiameter"].Typ,length=model["windingLength"].Typ;
                var drum=CylinderZ(model["coreOuterRadius"].Typ,length+4*wire,48,TuningWorld(pose,0,0,0)).Clone();
                double flange=Math.Min(geometry.Footprint.BodyWidthM*.45,model["windingRadius"].Typ+2*wire);
                foreach(int sign in new[] {-1,1})
                    AppendMesh(drum,CylinderZ(flange,wire*.5,48,TuningWorld(pose,0,0,sign*(length*.5+wire))));
                return drum;
            }
            return Cylinder(model["coreOuterRadius"].Typ,geometry.Footprint.BodyLengthM,64,
                new Point3D(pose.X,pose.Y,pose.Z),pose.RotationRadians);
        }
        private static List<Point3D> WindingWorldPath(Placement pose,IReadOnlyList<WindingPoint> local)
        {
            var points=new List<Point3D>(local.Count);
            foreach(var p in local) points.Add(TuningWorld(pose,p.X,p.Y,p.Z));
            return points;
        }
        private bool AddPhysicalWindingFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var geometry=ConfiguredPhysicalWinding(component,template.Footprint);
            if(geometry==null) return false;
            double outsideRadius=geometry.Model["insulatedDiameter"].Typ*.5;
            var enamel=MakeMaterial(Color.FromRgb(161,83,38),Color.FromRgb(234,163,96),55);
            var copper=MakeMaterial(Color.FromRgb(193,122,62),Color.FromRgb(246,200,134),65);
            AddTuningMesh(component,CreateTubePath(WindingWorldPath(pose,geometry.Winding),outsideRadius,8),enamel);
            foreach(var path in new[] {geometry.FirstTermination,geometry.SecondTermination})
                AddTuningMesh(component,CreateTubePath(WindingWorldPath(pose,path),outsideRadius,8),copper);
            // No animated field arrows, brightness or invented current rating:
            // geometry is fixed and circuit current is solved independently.
            return true;
        }
    }
}
