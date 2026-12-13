using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private MechanicalTuningGeometry ConfiguredTuningGeometry(ComponentInstance component,PartFootprint footprint)
        {
            if(PartValues==null||!PartValues.TryGet(component.Id,out var value)||value.Passive?.Tuning==null) return null;
            var tuning=value.Passive.Tuning;
            tuning.ValidateDefinition(component.Definition.Value); tuning.ValidatePrimary(value.Primary);
            return MechanicalTuningGeometry.Create(tuning,footprint);
        }
        private static Point3D TuningWorld(Placement pose,double x,double y,double z)
        {
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            return new Point3D(pose.X+x*c-y*s,pose.Y+x*s+y*c,pose.Z+z);
        }
        private static Point3D TuningRingPoint(Placement pose,double radius,double angle,double axial,bool horizontal)
        {
            return horizontal?TuningWorld(pose,radius*Math.Cos(angle),axial,radius*Math.Sin(angle)):
                TuningWorld(pose,radius*Math.Cos(angle),radius*Math.Sin(angle),axial);
        }
        private static void TuningQuad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int i=mesh.Positions.Count;
            mesh.Positions.Add(a); mesh.Positions.Add(b); mesh.Positions.Add(c); mesh.Positions.Add(d);
            mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i+1); mesh.TriangleIndices.Add(i+2);
            mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i+2); mesh.TriangleIndices.Add(i+3);
        }
        private static MeshGeometry3D TuningRing(Placement pose,double inner,double outer,double axial,double thickness,bool horizontal,double start=0,double sweep=2*Math.PI)
        {
            if(inner<=0||outer<=inner||thickness<=0||!double.IsFinite(sweep)||sweep<=0||sweep>2*Math.PI)
                throw new ArgumentException("Finite positive nonintersecting annular mechanical mesh dimensions are required.");
            var mesh=new MeshGeometry3D(); int segments=sweep<2*Math.PI?40:64;
            double low=axial-thickness*.5,high=axial+thickness*.5;
            for(int k=0;k<segments;k++)
            {
                double a=start+sweep*k/segments,b=start+sweep*(k+1)/segments;
                var ilA=TuningRingPoint(pose,inner,a,low,horizontal); var ilB=TuningRingPoint(pose,inner,b,low,horizontal);
                var olA=TuningRingPoint(pose,outer,a,low,horizontal); var olB=TuningRingPoint(pose,outer,b,low,horizontal);
                var ihA=TuningRingPoint(pose,inner,a,high,horizontal); var ihB=TuningRingPoint(pose,inner,b,high,horizontal);
                var ohA=TuningRingPoint(pose,outer,a,high,horizontal); var ohB=TuningRingPoint(pose,outer,b,high,horizontal);
                TuningQuad(mesh,ilA,ilB,olB,olA); TuningQuad(mesh,ihA,ohA,ohB,ihB);
                TuningQuad(mesh,olA,olB,ohB,ohA); TuningQuad(mesh,ilA,ihA,ihB,ilB);
            }
            if(sweep<2*Math.PI)
            {
                foreach(double angle in new[] {start,start+sweep})
                    TuningQuad(mesh,TuningRingPoint(pose,inner,angle,low,horizontal),TuningRingPoint(pose,outer,angle,low,horizontal),
                        TuningRingPoint(pose,outer,angle,high,horizontal),TuningRingPoint(pose,inner,angle,high,horizontal));
            }
            return mesh;
        }
        private static MeshGeometry3D TunedPackageBody(Placement pose,MechanicalTuningGeometry geometry)
        {
            var f=geometry.Footprint;
            if(geometry.Model.Law==MechanicalTuningKind.InsertedCoreInductor)
            {
                double inner=geometry.CoreRadiusMetres*1.1;
                var mesh=TuningRing(pose,inner,f.BodyWidthM*.5,-f.BodyHeightM*.45,f.BodyHeightM*.1,false);
                AppendMesh(mesh,TuningRing(pose,inner,f.BodyWidthM*.5,f.BodyHeightM*.45,f.BodyHeightM*.1,false));
                AppendMesh(mesh,TuningRing(pose,inner,geometry.CoreRadiusMetres*1.25,0,f.BodyHeightM*.8,false));
                return mesh;
            }
            if(f.Style==FootprintStyle.CeramicTrimmer)
                return CylinderZ(f.BodyWidthM*.5,f.BodyHeightM*.65,48,TuningWorld(pose,0,0,-f.BodyHeightM*.175));
            var frame=LocalPackageBox(pose,0,0,-f.BodyHeightM*.455,f.BodyLengthM,f.BodyWidthM,f.BodyHeightM*.09);
            foreach(int sign in new[] {-1,1})
                AppendMesh(frame,LocalPackageBox(pose,0,sign*f.BodyWidthM*.45,-f.BodyHeightM*.2,f.BodyLengthM*.12,f.BodyWidthM*.08,f.BodyHeightM*.5));
            return frame;
        }
        private void AddTuningMesh(ComponentInstance owner,MeshGeometry3D mesh,Material material)
        {
            var model=new GeometryModel3D(mesh,material) {BackMaterial=material};
            FreezeGeometryAndMaterial(model); _scene.Children.Add(model);
            _pickables.Add(new MeshHit(model,owner.Id,default(PinId)));
        }
        private bool AddMechanicalTuningFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var geometry=ConfiguredTuningGeometry(component,template.Footprint);
            if(geometry==null) return false;
            var f=template.Footprint;
            var stator=MakeMaterial(Color.FromRgb(180,185,190),Color.FromRgb(240,242,245),75);
            var rotor=MakeMaterial(Color.FromRgb(139,178,193),Color.FromRgb(224,243,248),80);
            var insulation=MakeMaterial(Color.FromRgb(39,46,51),null,8);
            if(geometry.Model.Law==MechanicalTuningKind.AnnularSectorCapacitor)
            {
                foreach(var plate in geometry.Plates)
                {
                    double axial=plate.AxialCentreMetres+(geometry.HorizontalShaft?0:f.BodyHeightM*.32);
                    var mesh=TuningRing(pose,plate.HubRadiusMetres,plate.OuterRadiusMetres,axial,plate.ThicknessMetres,geometry.HorizontalShaft,plate.AngleRadians,Math.PI);
                    AddTuningMesh(component,mesh,plate.Rotor?rotor:stator);
                }
                if(!geometry.HorizontalShaft&&geometry.Model["relativePermittivity"].Typ>1)
                {
                    var dielectric=MakeMaterial(Color.FromRgb(218,209,177),null,10);
                    for(int i=0;i<geometry.Plates.Count-1;i++)
                    {
                        var lower=geometry.Plates[i]; var upper=geometry.Plates[i+1];
                        double axial=(lower.AxialCentreMetres+upper.AxialCentreMetres)*.5+f.BodyHeightM*.32;
                        AddTuningMesh(component,TuningRing(pose,lower.HubRadiusMetres,lower.OuterRadiusMetres,axial,
                            geometry.Model["plateGap"].Typ,false),dielectric);
                    }
                }
                double hub=geometry.Model["hubRadius"].Typ;
                if(geometry.HorizontalShaft)
                {
                    // An insulating mechanical shaft is not an electrical
                    // bridge across every stator/rotor electrode gap.
                    AddTuningMesh(component,Cylinder(hub*.6,f.BodyWidthM*.88,24,TuningWorld(pose,0,0,0),pose.RotationRadians+Math.PI/2),insulation);
                    double angle=geometry.Model.RotorAngleRadians;
                    var pointer=new[] {TuningWorld(pose,0,-f.BodyWidthM*.46,0),TuningWorld(pose,Math.Cos(angle)*hub*1.5,-f.BodyWidthM*.46,Math.Sin(angle)*hub*1.5)};
                    AddTuningMesh(component,CreateTubePath(pointer,hub*.12,8),rotor);
                }
                else
                {
                    AddTuningMesh(component,CylinderZ(hub*.7,f.BodyHeightM*.28,24,TuningWorld(pose,0,0,f.BodyHeightM*.3)),insulation);
                    double angle=geometry.Model.RotorAngleRadians;
                    var direction=new[] {TuningWorld(pose,-hub*.6*Math.Cos(angle),-hub*.6*Math.Sin(angle),f.BodyHeightM*.45),
                        TuningWorld(pose,hub*.6*Math.Cos(angle),hub*.6*Math.Sin(angle),f.BodyHeightM*.45)};
                    AddTuningMesh(component,CreateTubePath(direction,hub*.13,8),stator);
                }
            }
            else
            {
                var winding=new List<Point3D>(geometry.WindingCentreline.Count);
                foreach(var p in geometry.WindingCentreline) winding.Add(TuningWorld(pose,p.X,p.Y,p.Z));
                var copper=MakeMaterial(Color.FromRgb(185,104,43),Color.FromRgb(245,184,110),50);
                AddTuningMesh(component,CreateTubePath(winding,geometry.WireRadiusMetres,8),copper);
                foreach(var termination in new[] {geometry.StartTermination,geometry.EndTermination})
                {
                    var path=new List<Point3D>();
                    foreach(var point in termination) path.Add(TuningWorld(pose,point.X,point.Y,point.Z));
                    AddTuningMesh(component,CreateTubePath(path,geometry.WireRadiusMetres,8),copper);
                }
                AddTuningMesh(component,CylinderZ(geometry.CoreRadiusMetres,geometry.CoreTopMetres-geometry.CoreBottomMetres,32,
                    TuningWorld(pose,0,0,(geometry.CoreTopMetres+geometry.CoreBottomMetres)*.5)),MakeMaterial(Color.FromRgb(60,64,68),null,14));
                double shaftLength=geometry.ShaftTopMetres-geometry.CoreTopMetres;
                AddTuningMesh(component,CylinderZ(geometry.CoreRadiusMetres*.45,shaftLength,24,TuningWorld(pose,0,0,geometry.CoreTopMetres+shaftLength*.5)),stator);
                AddTuningMesh(component,LocalPackageBox(pose,0,0,geometry.ShaftTopMetres,geometry.CoreRadiusMetres*.8,f.BodyWidthM*.025,f.BodyHeightM*.01),insulation);
            }
            return true;
        }
    }
}
