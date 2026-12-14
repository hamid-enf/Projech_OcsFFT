using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private ConstructedInductorGeometry ConfiguredConstructedInductor(ComponentInstance component,PartFootprint footprint)
        {
            if(PartValues==null||!PartValues.TryGet(component.Id,out var value)||value.Passive?.Construction==null) return null;
            value.Passive.Construction.ValidateDefinition(component.Definition.Value);
            value.Passive.Construction.ValidatePrimary(value.Primary);
            return ConstructedInductorGeometry.Create(value.Passive.Construction,footprint);
        }
        private static MeshGeometry3D ConstructedInductorBody(Placement pose,ConstructedInductorGeometry geometry)
        {
            var model=geometry.Model; var mesh=new MeshGeometry3D(); var f=geometry.Footprint;
            if(model.IsCarrier)
                AppendMesh(mesh,LocalPackageBox(pose,0,0,-f.BodyHeightM*.36,f.BodyLengthM*.9,f.BodyWidthM*.85,f.BodyHeightM*.12));
            return mesh;
        }
        private static MeshGeometry3D ConstructedCentreLimb(Placement pose,ConstructedInductorGeometry geometry)
        {
            var model=geometry.Model; var mesh=new MeshGeometry3D();
            double centre=model["centreRadius"].Typ,half=model.CentrePath*.5,gap=model["totalGap"].Typ;
            if(model.IsFrame)
            {
                foreach(int sign in new[] {-1,1})
                {
                    double h=half-gap*.5;
                    AppendMesh(mesh,LocalPackageBox(pose,0,0,geometry.CentreHeight+sign*(gap*.5+h*.5),centre*2,centre*2,h));
                }
            }
            else
                foreach(int sign in new[] {-1,1})
                {
                    double h=half-gap*.5;
                    AppendMesh(mesh,CylinderZ(centre,h,48,TuningWorld(pose,0,0,geometry.CentreHeight+sign*(gap*.5+h*.5))));
                }
            return mesh;
        }
        private static MeshGeometry3D ConstructedReturnSection(Placement pose,ConstructedInductorGeometry geometry,double inner,double outer,double z,double height)
        {
            if(!geometry.Model.IsFrame) return TuningRing(pose,inner,outer,z,height,false,.35,2*Math.PI-.7);
            // Open front wall is a cutaway, not an electrical air gap. The
            // retained model uses the complete four-wall mean return path.
            var mesh=LocalPackageBox(pose,-(outer+inner)*.5,0,z,outer-inner,inner*2,height);
            foreach(int sign in new[] {-1,1})
                AppendMesh(mesh,LocalPackageBox(pose,0,sign*(outer+inner)*.5,z,outer*2,outer-inner,height));
            return mesh;
        }
        private static MeshGeometry3D ConstructedRectangularConductor(Placement pose,IReadOnlyList<WindingPoint> path,double width,double thickness)
        {
            var mesh=new MeshGeometry3D();
            for(int i=1;i<path.Count;i++)
            {
                var a=path[i-1]; var b=path[i];
                var direction=new Vector3D(b.X-a.X,b.Y-a.Y,b.Z-a.Z);
                if(direction.Length<1e-15) continue;
                direction.Normalize();
                var radial=Vector3D.CrossProduct(direction,new Vector3D(0,0,1));
                if(radial.Length<1e-8) radial=new Vector3D(1,0,0); else radial.Normalize();
                var axial=Vector3D.CrossProduct(radial,direction); axial.Normalize();
                radial*=width*.5; axial*=thickness*.5;
                var vertices=new Point3D[8];
                for(int end=0;end<2;end++)
                    for(int corner=0;corner<4;corner++)
                    {
                        var p=end==0?a:b;
                        var offset=radial*(corner==0||corner==3?-1:1)+axial*(corner<2?-1:1);
                        vertices[end*4+corner]=TuningWorld(pose,p.X+offset.X,p.Y+offset.Y,p.Z+offset.Z);
                    }
                TuningQuad(mesh,vertices[0],vertices[3],vertices[2],vertices[1]);
                TuningQuad(mesh,vertices[4],vertices[5],vertices[6],vertices[7]);
                for(int side=0;side<4;side++)
                {
                    int next=(side+1)%4;
                    TuningQuad(mesh,vertices[side],vertices[next],vertices[next+4],vertices[side+4]);
                }
            }
            return mesh;
        }
        private bool AddConstructedInductorFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var geometry=ConfiguredConstructedInductor(component,template.Footprint);
            if(geometry==null) return false;
            var model=geometry.Model;
            var metal=MakeMaterial(Color.FromRgb(195,126,66),Color.FromRgb(244,194,129),60);
            var insulation=MakeMaterial(Color.FromRgb(115,68,38),null,18);
            var core=MakeMaterial(model.IsFrame?Color.FromRgb(99,108,118):Color.FromRgb(62,69,78),null,24);
            double w=model["conductorWidth"].Typ,t=model["conductorThickness"].Typ,coat=model["insulationThickness"].Typ;
            // Thin edge rails show insulation without hiding all retained metal
            // under an opaque enlarged tube. Exact copper area stays w*t.
            AddTuningMesh(component,ConstructedRectangularConductor(pose,geometry.Winding,w,t),metal);
            var rail=new List<WindingPoint>();
            foreach(var p in geometry.Winding)
            {
                double r=Math.Sqrt(p.X*p.X+p.Y*p.Y),offset=w*.5+coat*.5;
                rail.Add(new WindingPoint(p.X*(1+offset/r),p.Y*(1+offset/r),p.Z));
            }
            AddTuningMesh(component,ConstructedRectangularConductor(pose,rail,coat,t+coat*2),insulation);
            foreach(var path in new[] {geometry.FirstTermination,geometry.SecondTermination})
                AddTuningMesh(component,ConstructedRectangularConductor(pose,path,w,t),metal);
            if(model.IsCarrier)
            {
                var solder=MakeMaterial(Color.FromRgb(183,192,199),Color.FromRgb(245,248,250),70);
                double boardTop=-template.Footprint.BodyHeightM*.3;
                foreach(int sign in new[] {-1,1})
                {
                    double x=sign*template.Footprint.PinPitchM*.5,diameter=template.Footprint.LeadDiameterM;
                    AddTuningMesh(component,LocalPackageBox(pose,x,0,boardTop+diameter*.08,diameter*2,diameter*2,diameter*.16),metal);
                    AddTuningMesh(component,LocalPackageBox(pose,x,0,-template.Footprint.BodyHeightM*.4,diameter*1.25,diameter*1.25,template.Footprint.BodyHeightM*.2),solder);
                }
            }
            if(model.IsPrinted)
            {
                var ceramic=MakeMaterial(Color.FromRgb(183,181,163),null,12);
                AddTuningMesh(component,LocalPackageBox(pose,0,model.Radius*.65,geometry.CentreHeight,model.Radius*2,model.Radius*.45,model.Height),ceramic);
            }
            if(!model.IsPrinted)
            {
                AddTuningMesh(component,ConstructedCentreLimb(pose,geometry),core);
                double inside=model["returnInnerRadius"].Typ,outside=model["returnOuterRadius"].Typ;
                double yoke=model["yokeThickness"].Typ,half=model.CentrePath*.5;
                if(model.IsFrame)
                {
                    // Lamination count is a display sampling choice. Iron area
                    // comes solely from retained stackingFraction, not stripes.
                    int slices=12; double step=model.CentrePath/slices;
                    for(int i=0;i<slices;i++)
                        AddTuningMesh(component,ConstructedReturnSection(pose,geometry,inside,outside,geometry.CentreHeight-half+(i+.5)*step,step*model["stackingFraction"].Typ),core);
                }
                else AddTuningMesh(component,ConstructedReturnSection(pose,geometry,inside,outside,geometry.CentreHeight,model.CentrePath),core);
                foreach(int sign in new[] {-1,1})
                    AddTuningMesh(component,ConstructedReturnSection(pose,geometry,model["centreRadius"].Typ,outside,geometry.CentreHeight+sign*(half+yoke*.5),yoke),core);
            }
            return true;
        }
    }
}
