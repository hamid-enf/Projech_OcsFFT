using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private OxideCapacitorGeometry ConfiguredOxideCapacitor(ComponentInstance component,PartFootprint footprint)
        {
            if(PartValues==null||!PartValues.TryGet(component.Id,out var value)||value.Passive?.Oxide==null) return null;
            var model=value.Passive.Oxide;
            model.ValidateDefinition(component.Definition.Value); model.ValidatePrimary(value.Primary);
            return OxideCapacitorGeometry.Create(model,footprint);
        }
        private static MeshGeometry3D OxidePackageBody(Placement pose,OxideCapacitorGeometry geometry)
        {
            var f=geometry.Footprint;
            if(geometry.Model.IsCarrier) return SmdCarrierBase(pose,f);
            // Open support/enclosure cutaway, not an active electrode surface.
            var mesh=LocalPackageBox(pose,0,0,-f.BodyHeightM*.46,f.BodyLengthM*.9,f.BodyWidthM*.9,f.BodyHeightM*.08);
            if(geometry.Model.IsPellet)
                AppendMesh(mesh,LocalPackageBox(pose,0,-f.BodyWidthM*.44,0,f.BodyLengthM*.9,f.BodyWidthM*.08,f.BodyHeightM*.85));
            return mesh;
        }
        private static Point3D OxideWorld(Placement pose,OxideCapacitorGeometry geometry,double x,double y,double axial)
        {
            var p=geometry.ToPackage(x,y,axial);
            return TuningWorld(pose,p.X,p.Y,p.Z);
        }
        private static MeshGeometry3D OxideFoil(Placement pose,OxideCapacitorGeometry geometry,IReadOnlyList<WindingPoint> spiral,double offset,double thickness)
        {
            var mesh=new MeshGeometry3D();
            double half=geometry.Model["activeWidth"].Typ*.5;
            for(int i=1;i<spiral.Count;i++)
            {
                double a=Math.Atan2(spiral[i-1].Y,spiral[i-1].X),b=Math.Atan2(spiral[i].Y,spiral[i].X);
                if(FilmRollGeometry.IsCutawayAngle((a+b)*.5+2*Math.PI)) continue;
                var p=spiral[i-1]; var q=spiral[i];
                double rp=Math.Sqrt(p.X*p.X+p.Y*p.Y),rq=Math.Sqrt(q.X*q.X+q.Y*q.Y);
                var pl=OxideWorld(pose,geometry,p.X*(1+offset/rp),p.Y*(1+offset/rp),-half);
                var ph=OxideWorld(pose,geometry,p.X*(1+offset/rp),p.Y*(1+offset/rp),half);
                var ql=OxideWorld(pose,geometry,q.X*(1+offset/rq),q.Y*(1+offset/rq),-half);
                var qh=OxideWorld(pose,geometry,q.X*(1+offset/rq),q.Y*(1+offset/rq),half);
                var pol=OxideWorld(pose,geometry,p.X*(1+(offset+thickness)/rp),p.Y*(1+(offset+thickness)/rp),-half);
                var poh=OxideWorld(pose,geometry,p.X*(1+(offset+thickness)/rp),p.Y*(1+(offset+thickness)/rp),half);
                var qol=OxideWorld(pose,geometry,q.X*(1+(offset+thickness)/rq),q.Y*(1+(offset+thickness)/rq),-half);
                var qoh=OxideWorld(pose,geometry,q.X*(1+(offset+thickness)/rq),q.Y*(1+(offset+thickness)/rq),half);
                TuningQuad(mesh,pl,ql,qh,ph); TuningQuad(mesh,pol,poh,qoh,qol);
                TuningQuad(mesh,pl,pol,qol,ql); TuningQuad(mesh,ph,qh,qoh,poh);
            }
            return mesh;
        }
        private static MeshGeometry3D OxideContactTransition(Placement pose,OxideCapacitorGeometry geometry,WindingPoint start,WindingPoint end)
        {
            var mesh=new MeshGeometry3D();
            double metal=geometry.Model["foilThickness"].Typ*.25;
            double transverse=geometry.Model["separatorThickness"].Typ*.15;
            var a=TuningWorld(pose,start.X-metal,start.Y-transverse,start.Z);
            var b=TuningWorld(pose,start.X+metal,start.Y+transverse,start.Z);
            var c=TuningWorld(pose,end.X+metal,end.Y+transverse,end.Z);
            var d=TuningWorld(pose,end.X-metal,end.Y-transverse,end.Z);
            if(geometry.Model.IsAxial)
            {
                a=TuningWorld(pose,start.X,start.Y-metal,start.Z-transverse);
                b=TuningWorld(pose,start.X,start.Y+metal,start.Z+transverse);
                c=TuningWorld(pose,end.X,end.Y+metal,end.Z+transverse);
                d=TuningWorld(pose,end.X,end.Y-metal,end.Z-transverse);
            }
            TuningQuad(mesh,a,b,c,d);
            return mesh;
        }
        private bool AddOxideCapacitorFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var geometry=ConfiguredOxideCapacitor(component,template.Footprint);
            if(geometry==null) return false;
            var model=geometry.Model;
            var anode=MakeMaterial(Color.FromRgb(183,190,202),Color.FromRgb(244,248,253),60);
            var cathode=MakeMaterial(Color.FromRgb(134,115,88),Color.FromRgb(219,197,159),40);
            var oxide=MakeMaterial(Color.FromRgb(208,170,76),null,16);
            if(model.IsPellet)
            {
                double l=model["pelletLength"].Typ,w=model["pelletWidth"].Typ,h=model["pelletHeight"].Typ;
                double z=geometry.CentreHeight;
                var pellet=LocalPackageBox(pose,-l*.15,0,z,l*.7,w,h);
                AppendMesh(pellet,LocalPackageBox(pose,l*.35,-w*.2,z,l*.3,w*.6,h));
                AddTuningMesh(component,pellet,anode);
                // Display channels expose the homogenized conducting phase;
                // their number/size is deliberately not used in active area.
                for(int i=0;i<5;i++)
                {
                    double x=(i/4.0-.5)*l*.6;
                    AddTuningMesh(component,LocalPackageBox(pose,x,-w*.305,z+h*.505,l*.035,w*.38,h*.012),oxide);
                }
                AddTuningMesh(component,LocalPackageBox(pose,0,-w*.51,z,l,w*.02,h),cathode);
            }
            else
            {
                double t=model["foilThickness"].Typ,d=model["separatorThickness"].Typ;
                AddTuningMesh(component,OxideFoil(pose,geometry,geometry.AnodeSpiral,0,t),anode);
                AddTuningMesh(component,OxideFoil(pose,geometry,geometry.ReturnSpiral,0,t),cathode);
                AddTuningMesh(component,OxideFoil(pose,geometry,geometry.AnodeSpiral,t,model["oxideThickness"].Typ),oxide);
                AddTuningMesh(component,OxideFoil(pose,geometry,geometry.AnodeSpiral,-model["oxideThickness"].Typ,model["oxideThickness"].Typ),oxide);
                var separator=OxideFoil(pose,geometry,geometry.AnodeSpiral,t+model["oxideThickness"].Typ,d-model["oxideThickness"].Typ);
                AppendMesh(separator,OxideFoil(pose,geometry,geometry.ReturnSpiral,t,d-model["oxideThickness"].Typ));
                AddTuningMesh(component,separator,MakeMaterial(Color.FromRgb(88,128,130),null,15));
            }
            foreach(bool positive in new[] {true,false})
            {
                var points=new List<Point3D>();
                var path=geometry.TerminalPath(positive);
                if(!model.IsPellet)
                    AddTuningMesh(component,OxideContactTransition(pose,geometry,path[0],path[1]),positive?anode:cathode);
                for(int i=model.IsPellet?0:1;i<path.Count;i++)
                {
                    var p=path[i];
                    points.Add(TuningWorld(pose,p.X,p.Y,p.Z));
                }
                AddTuningMesh(component,CreateTubePath(points,template.Footprint.LeadDiameterM*.16,8),positive?anode:cathode);
            }
            double markZ=geometry.CentreHeight+geometry.Height*.5+template.Footprint.LeadDiameterM*.2;
            AddPackagePlus(pose,template.Footprint,-geometry.HalfLength*.7,markZ,oxide);
            return true;
        }
    }
}
