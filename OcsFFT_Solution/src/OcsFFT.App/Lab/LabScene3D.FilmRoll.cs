using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private FilmRollGeometry ConfiguredFilmRoll(ComponentInstance component,PartFootprint footprint)
        {
            if(PartValues==null||!PartValues.TryGet(component.Id,out var value)||value.Passive?.FilmRoll==null) return null;
            var model=value.Passive.FilmRoll;
            model.ValidateDefinition(component.Definition.Value);
            model.ValidatePrimary(value.Primary);
            return FilmRollGeometry.Create(model,footprint);
        }
        private static Point3D FilmWorld(Placement pose,FilmRollGeometry geometry,FilmRollSection section,bool outer,double axial)
        {
            var p=geometry.SurfacePoint(section,outer,axial);
            return TuningWorld(pose,p.X,p.Y,p.Z);
        }
        private static MeshGeometry3D FilmSpiralMesh(Placement pose,FilmRollGeometry geometry,IReadOnlyList<FilmRollSection> sections,bool cutaway)
        {
            var mesh=new MeshGeometry3D();
            double low=-geometry.Width*.5,high=geometry.Width*.5;
            for(int i=1;i<sections.Count;i++)
            {
                var a=sections[i-1];
                var b=sections[i];
                if(cutaway&&FilmRollGeometry.IsCutawayAngle((a.Angle+b.Angle)*.5)) continue;
                var ai=FilmWorld(pose,geometry,a,false,low);
                var ao=FilmWorld(pose,geometry,a,true,low);
                var bi=FilmWorld(pose,geometry,b,false,low);
                var bo=FilmWorld(pose,geometry,b,true,low);
                var ah=FilmWorld(pose,geometry,a,false,high);
                var aoh=FilmWorld(pose,geometry,a,true,high);
                var bh=FilmWorld(pose,geometry,b,false,high);
                var boh=FilmWorld(pose,geometry,b,true,high);
                TuningQuad(mesh,ai,bi,bo,ao);
                TuningQuad(mesh,ah,aoh,boh,bh);
                TuningQuad(mesh,ai,ah,bh,bi);
                TuningQuad(mesh,ao,bo,boh,aoh);
            }
            return mesh;
        }
        private static MeshGeometry3D FilmPackageBody(Placement pose,FilmRollGeometry geometry)
        {
            var f=geometry.Footprint;
            if(f.Style==FootprintStyle.RadialBox)
            {
                // The open top/front is an explicit illustrative cutaway,
                // not a missing dielectric or a different active capacitance.
                var frame=LocalPackageBox(pose,0,0,-f.BodyHeightM*.46,f.BodyLengthM,f.BodyWidthM,f.BodyHeightM*.08);
                AppendMesh(frame,LocalPackageBox(pose,0,-f.BodyWidthM*.46,0,f.BodyLengthM,f.BodyWidthM*.08,f.BodyHeightM));
                foreach(int sign in new[] {-1,1})
                    AppendMesh(frame,LocalPackageBox(pose,sign*f.BodyLengthM*.46,0,-f.BodyHeightM*.2,f.BodyLengthM*.08,f.BodyWidthM,f.BodyHeightM*.6));
                return frame;
            }
            return new MeshGeometry3D();
        }
        private bool AddFilmRollFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var geometry=ConfiguredFilmRoll(component,template.Footprint);
            if(geometry==null) return false;
            var first=MakeMaterial(Color.FromRgb(185,192,203),Color.FromRgb(244,248,253),65);
            var second=MakeMaterial(Color.FromRgb(191,126,71),Color.FromRgb(242,207,153),55);
            var film=MakeMaterial(geometry.Model.Polypropylene?Color.FromRgb(219,196,127):Color.FromRgb(185,132,67),null,20);
            AddTuningMesh(component,FilmSpiralMesh(pose,geometry,geometry.FirstFoil,true),first);
            AddTuningMesh(component,FilmSpiralMesh(pose,geometry,geometry.SecondFoil,true),second);
            var dielectric=FilmSpiralMesh(pose,geometry,geometry.FirstDielectric,true);
            AppendMesh(dielectric,FilmSpiralMesh(pose,geometry,geometry.SecondDielectric,true));
            AddTuningMesh(component,dielectric,film);
            AddTuningMesh(component,Cylinder(geometry.Model["mandrelRadius"].Typ,geometry.Width,48,
                new Point3D(pose.X,pose.Y,pose.Z),pose.RotationRadians),MakeMaterial(Color.FromRgb(51,56,62),null,8));
            var tab=MakeMaterial(Color.FromRgb(197,180,141),Color.FromRgb(245,232,203),45);
            foreach(var path in new[] {geometry.FirstTab,geometry.SecondTab})
            {
                var start=path[0];
                var end=path[1];
                double half=geometry.Model["foilThickness"].Typ*.5;
                double narrow=geometry.Model["filmThickness"].Typ*.2;
                var transition=new MeshGeometry3D();
                TuningQuad(transition,TuningWorld(pose,start.X,start.Y-half,-narrow),TuningWorld(pose,end.X,end.Y-half,-narrow),
                    TuningWorld(pose,end.X,end.Y+half,narrow),TuningWorld(pose,start.X,start.Y+half,narrow));
                AddTuningMesh(component,transition,tab);
                var external=new List<WindingPoint>();
                for(int i=1;i<path.Count;i++) external.Add(path[i]);
                AddTuningMesh(component,CreateTubePath(WindingWorldPath(pose,external),template.Footprint.LeadDiameterM*.18,8),tab);
            }
            return true;
        }
    }
}
