using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private DoubleLayerCapacitorGeometry ConfiguredDoubleLayerCapacitor(ComponentInstance component,PartFootprint footprint)
        {
            if(PartValues==null||!PartValues.TryGet(component.Id,out var value)||value.Passive?.DoubleLayer==null) return null;
            var model=value.Passive.DoubleLayer;
            model.ValidateDefinition(component.Definition.Value); model.ValidatePrimary(value.Primary);
            return DoubleLayerCapacitorGeometry.Create(model,footprint);
        }
        private static MeshGeometry3D DoubleLayerPackageBody(Placement pose,DoubleLayerCapacitorGeometry geometry)
        {
            var f=geometry.Footprint;
            var mesh=LocalPackageBox(pose,0,0,-f.BodyHeightM*.46,f.BodyLengthM*.9,f.BodyWidthM*.9,f.BodyHeightM*.08);
            if(geometry.Model.CellCount==2)
                AppendMesh(mesh,LocalPackageBox(pose,0,-f.BodyWidthM*.45,-f.BodyHeightM*.25,f.BodyLengthM*.9,f.BodyWidthM*.07,f.BodyHeightM*.45));
            return mesh;
        }
        private static Point3D DoubleLayerWorld(Placement pose,DoubleLayerCapacitorGeometry geometry,int cell,double x,double y,double axial)
        {
            var p=geometry.ToPackage(cell,x,y,axial);
            return TuningWorld(pose,p.X,p.Y,p.Z);
        }
        private static MeshGeometry3D DoubleLayerRibbon(Placement pose,DoubleLayerCapacitorGeometry geometry,int cell,IReadOnlyList<WindingPoint> spiral,double offset,double thickness)
        {
            var mesh=new MeshGeometry3D();
            double half=geometry.Model["activeWidth"].Typ*.5;
            for(int i=1;i<spiral.Count;i++)
            {
                double phase=(i-.5)/64*2*Math.PI;
                if(FilmRollGeometry.IsCutawayAngle(phase)) continue;
                var a=spiral[i-1]; var b=spiral[i];
                double ra=Math.Sqrt(a.X*a.X+a.Y*a.Y),rb=Math.Sqrt(b.X*b.X+b.Y*b.Y);
                double ai=1+offset/ra,ao=1+(offset+thickness)/ra,bi=1+offset/rb,bo=1+(offset+thickness)/rb;
                var al=DoubleLayerWorld(pose,geometry,cell,a.X*ai,a.Y*ai,-half);
                var ah=DoubleLayerWorld(pose,geometry,cell,a.X*ai,a.Y*ai,half);
                var bl=DoubleLayerWorld(pose,geometry,cell,b.X*bi,b.Y*bi,-half);
                var bh=DoubleLayerWorld(pose,geometry,cell,b.X*bi,b.Y*bi,half);
                var aol=DoubleLayerWorld(pose,geometry,cell,a.X*ao,a.Y*ao,-half);
                var aoh=DoubleLayerWorld(pose,geometry,cell,a.X*ao,a.Y*ao,half);
                var bol=DoubleLayerWorld(pose,geometry,cell,b.X*bo,b.Y*bo,-half);
                var boh=DoubleLayerWorld(pose,geometry,cell,b.X*bo,b.Y*bo,half);
                TuningQuad(mesh,al,bl,bh,ah); TuningQuad(mesh,aol,aoh,boh,bol);
                TuningQuad(mesh,al,aol,bol,bl); TuningQuad(mesh,ah,bh,boh,aoh);
            }
            return mesh;
        }
        private static MeshGeometry3D DoubleLayerThinContact(Placement pose,DoubleLayerCapacitorGeometry geometry,int cell,IReadOnlyList<WindingPoint> path)
        {
            var mesh=new MeshGeometry3D();
            var a=path[0]; var b=path[1];
            double t=geometry.Model["collectorThickness"].Typ*.25,w=geometry.Model["separatorThickness"].Typ*.15;
            TuningQuad(mesh,TuningWorld(pose,a.X-t,a.Y-w,a.Z),TuningWorld(pose,a.X+t,a.Y+w,a.Z),
                TuningWorld(pose,b.X+t,b.Y+w,b.Z),TuningWorld(pose,b.X-t,b.Y-w,b.Z));
            return mesh;
        }
        private void AddDoubleLayerRoute(ComponentInstance component,Placement pose,IReadOnlyList<WindingPoint> path,Material material,double radius,int start=0)
        {
            if(path.Count-start<2) return;
            var points=new List<Point3D>();
            for(int i=start;i<path.Count;i++) points.Add(TuningWorld(pose,path[i].X,path[i].Y,path[i].Z));
            AddTuningMesh(component,CreateTubePath(points,radius,8),material);
        }
        private bool AddDoubleLayerCapacitorFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var geometry=ConfiguredDoubleLayerCapacitor(component,template.Footprint);
            if(geometry==null) return false;
            var model=geometry.Model;
            double t=model["collectorThickness"].Typ,c=model["carbonThickness"].Typ,d=model["separatorThickness"].Typ;
            var positive=MakeMaterial(Color.FromRgb(188,197,210),Color.FromRgb(244,248,253),60);
            var negative=MakeMaterial(Color.FromRgb(188,128,84),Color.FromRgb(241,199,152),55);
            var carbon=MakeMaterial(Color.FromRgb(43,49,55),null,12);
            var separator=MakeMaterial(Color.FromRgb(76,128,126),null,18);
            for(int cell=0;cell<model.CellCount;cell++)
            {
                foreach(bool first in new[] {true,false})
                {
                    var spiral=first?geometry.PositiveSpiral:geometry.NegativeSpiral;
                    AddTuningMesh(component,DoubleLayerRibbon(pose,geometry,cell,spiral,0,t),first?positive:negative);
                    var coatings=DoubleLayerRibbon(pose,geometry,cell,spiral,-c,c);
                    AppendMesh(coatings,DoubleLayerRibbon(pose,geometry,cell,spiral,t,c));
                    AddTuningMesh(component,coatings,carbon);
                    AddTuningMesh(component,DoubleLayerRibbon(pose,geometry,cell,spiral,t+c,d),separator);
                    var contact=geometry.CellContact(cell,first);
                    AddTuningMesh(component,DoubleLayerThinContact(pose,geometry,cell,contact),first?positive:negative);
                    AddDoubleLayerRoute(component,pose,contact,first?positive:negative,template.Footprint.LeadDiameterM*.12,1);
                }
                var offset=geometry.CellOffset(cell);
                var markPose=new Placement(pose.X+offset*Math.Cos(pose.RotationRadians),pose.Y+offset*Math.Sin(pose.RotationRadians),pose.Z,pose.RotationRadians);
                AddPackagePlus(markPose,template.Footprint,-model.OutsideRadius*.65,model["activeWidth"].Typ*.5+template.Footprint.LeadDiameterM*.2,positive);
            }
            AddDoubleLayerRoute(component,pose,geometry.ModuleSeriesLink(),negative,template.Footprint.LeadDiameterM*.12);
            foreach(bool first in new[] {true,false})
                AddDoubleLayerRoute(component,pose,geometry.ExternalTerminal(first),first?positive:negative,template.Footprint.LeadDiameterM*.16);
            return true;
        }
    }
}
