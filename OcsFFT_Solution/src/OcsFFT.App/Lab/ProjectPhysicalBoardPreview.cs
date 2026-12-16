using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Lab
{
    internal static class ProjectPhysicalBoardPreview
    {
        public static Model3DGroup Create(LabProject project,ProjectPhysicalRun run=null,int? sampleIndex=null,bool cutaway=false)
        {
            if(project==null||run!=null&&!run.Matches(project)) throw new ArgumentException("Matching actual main project required for board/package preview.");
            var result=new Model3DGroup();
            foreach(var board in project.Breadboards.Boards)
            {
                var shape=LabScene3D.CreateBoardModel(board.Definition);
                shape.Transform=Pose(board.Placement);
                result.Children.Add(shape);
                foreach(var seat in project.BreadboardSeats.Seats.Where(s=>s.Location.BoardId==board.Id))
                {
                    if(!board.Definition.TryGetHolePosition(seat.Location,out double x,out double y)) throw new ArgumentException("Persisted seat references a missing hole.");
                    var indicator=new Model3DGroup();
                    PotentiometerVisual.Add(indicator,PotentiometerVisual.Cylinder(x,y,.0003,board.Definition.HoleRadiusM*1.35,.00015,12),PotentiometerVisual.Material(Color.FromRgb(63,201,173)));
                    indicator.Transform=Pose(board.Placement);
                    result.Children.Add(indicator);
                }
                foreach(var channel in project.DcSupply.Channels)
                {
                    Tip(result,board,channel.Positive,Color.FromRgb(225,71,74));
                    Tip(result,board,channel.Negative,Color.FromRgb(43,50,65));
                }
                foreach(var channel in project.Generator.Channels)
                {
                    Tip(result,board,channel.Positive,Color.FromRgb(240,182,62));
                    Tip(result,board,channel.Negative,Color.FromRgb(88,94,110));
                }
                foreach(var channel in project.Scope.Channels)
                {
                    Tip(result,board,channel.Tip,Color.FromRgb(74,169,229));
                    Tip(result,board,channel.Ground,Color.FromRgb(114,125,147));
                }
            }
            foreach(var jumper in project.Breadboards.Jumpers)
            {
                var points=JumperAuthoredPath.Rounded(project.Breadboards,jumper);
                var material=PotentiometerVisual.Material((Color)ColorConverter.ConvertFromString(jumper.ColorHex));
                double radius=(jumper.Conductor?.Diameter.Typ??.0005)*.5;
                for(int i=1;i<points.Count;i++)
                    PhysicalAssemblyVisual.AddRod(result,new Point3D(points[i-1].X,points[i-1].Y,points[i-1].Z),new Point3D(points[i].X,points[i].Y,points[i].Z),radius,material);
            }
            foreach(var id in project.PhysicalParts.Ids)
            {
                if(!project.Placements.TryGet(id,out var pose)) throw new ArgumentException("Retained main part has no actual physical pose.");
                var construction=project.PhysicalParts.Require(id).Construction();
                PhysicalAssemblySnapshot sample=null;
                PhysicalAssemblyRun history=null;
                if(run!=null)
                {
                    string solver=run.ComponentKey(id);
                    construction=run.Run.Document.Components.Single(c=>c.Id==solver);
                    history=run.Run;
                    sample=history.Samples[Math.Clamp(sampleIndex??history.Samples.Count-1,0,history.Samples.Count-1)];
                }
                var body=BreakoutCarrierVisual.Wrap(project.PhysicalParts.Require(id),
                    PhysicalAssemblyVisual.Body(construction,history,sample,cutaway));
                body.Transform=Pose(pose);
                result.Children.Add(body);
            }
            var compilation=run?.Compilation??ProjectPhysicalCompiler.Compile(project);
            foreach(var component in project.Graph.Components.Where(c=>!project.PhysicalParts.TryGet(c.Id,out _)&&c.Definition.Value!="reference.voltage"))
            {
                if(!project.Values.TryGet(component.Id,out var value)||!project.Placements.TryGet(component.Id,out var pose)) continue;
                var template=PartLibrary.Resolve(component,project.Values);
                if(template==null) continue;
                Model3DGroup body=null;
                if(value.Passive!=null)
                {
                    double? kelvin=null;
                    if(run!=null)
                    {
                        try { kelvin=PhysicalPassiveOperatingPoint.At(project,run,component.Id,Math.Clamp(sampleIndex??run.Samples.Count-1,0,run.Samples.Count-1)).MaximumKelvin; }
                        catch(ArgumentException) { }
                    }
                    body=RetainedPassiveConstructionVisual.Create(value,template.Footprint,cutaway,kelvin,template.Definition.Value);
                }
                else if(compilation.Ok)
                {
                    var solver=compilation.ComponentOwners.Single(p=>p.Value==component.Id).Key;
                    var part=compilation.Assembly.Components.Single(c=>c.Id==solver);
                    var sample=run==null?null:run.Run.Samples[Math.Clamp(sampleIndex??run.Samples.Count-1,0,run.Samples.Count-1)];
                    body=part.Infrastructure?.Branches.Any(b=>b.JunctionLaw!=null)==true?RetainedJunctionConstructionVisual.Create(part,template.Footprint,sample,cutaway,template.Definition.Value):PhysicalAssemblyVisual.Body(part,run?.Run,sample,cutaway);
                }
                if(body==null) continue;
                body.Transform=Pose(pose);
                result.Children.Add(body);
            }
            if(compilation.Ok)
                foreach(var route in project.WireRoutes.Routes)
                {
                    Point3D End(PinId pin)
                    {
                        var entry=compilation.TerminalOwners.Single(p=>p.Value==pin);
                        int colon=entry.Key.IndexOf(':');
                        var part=compilation.Assembly.Components.Single(c=>c.Id==entry.Key.Substring(0,colon));
                        var local=part.LocalEnd(entry.Key.Substring(colon+1));
                        return Pose(new Placement(part.Pose.X,part.Pose.Y,part.Pose.Z,part.Pose.Degrees*Math.PI/180)).Transform(new Point3D(local.X,local.Y,local.Z));
                    }
                    var points=new System.Collections.Generic.List<Point3D> {End(route.StartPin)};
                    points.AddRange(route.ControlPoints.Select(p=>new Point3D(p.X,p.Y,p.Z)));
                    points.Add(End(route.EndPin));
                    uint argb=route.ColorArgb;
                    var material=PotentiometerVisual.Material(Color.FromArgb((byte)(argb>>24),(byte)(argb>>16),(byte)(argb>>8),(byte)argb));
                    for(int index=1;index<points.Count;index++)
                        if((points[index]-points[index-1]).Length>1e-15) PhysicalAssemblyVisual.AddRod(result,points[index-1],points[index],route.RadiusMetres,material);
                }
            return result;
        }
        public static double Span(LabProject project)
        {
            double span=.1;
            foreach(var board in project.Breadboards.Boards)
                span=Math.Max(span,2*Math.Max(Math.Abs(board.Placement.X),Math.Max(Math.Abs(board.Placement.Y),Math.Abs(board.Placement.Z)))+Math.Max(board.Definition.WidthM,board.Definition.DepthM)*1.5);
            foreach(var id in project.PhysicalParts.Ids)
                if(project.Placements.TryGet(id,out var p)) span=Math.Max(span,2*(Math.Max(Math.Abs(p.X),Math.Max(Math.Abs(p.Y),Math.Abs(p.Z)))+project.PhysicalParts.Require(id).Span));
            foreach(var id in project.Placements.Ids)
                if(project.Placements.TryGet(id,out var p)) span=Math.Max(span,2*(Math.Max(Math.Abs(p.X),Math.Max(Math.Abs(p.Y),Math.Abs(p.Z)))+.1));
            return span+.02;
        }
        private static Transform3DGroup Pose(Placement placement)
        {
            var transform=new Transform3DGroup();
            transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),placement.RotationRadians*180/Math.PI)));
            transform.Children.Add(new TranslateTransform3D(placement.X,placement.Y,placement.Z));
            return transform;
        }
        private static void Tip(Model3DGroup scene,BreadboardInstance board,BreadboardContactLocation? location,Color color)
        {
            if(!location.HasValue||location.Value.BoardId!=board.Id) return;
            if(!board.Definition.TryGetHolePosition(location.Value,out double x,out double y)) throw new ArgumentException("Instrument electrode is not over an actual board aperture.");
            var tip=new Model3DGroup();
            var metal=PotentiometerVisual.Material(Color.FromRgb(177,187,198));
            PotentiometerVisual.Add(tip,PotentiometerVisual.Cylinder(x,y,.0004,.00028,.0025,10),metal);
            PotentiometerVisual.Add(tip,PotentiometerVisual.Cylinder(x,y,.003,.00065,.004,12),PotentiometerVisual.Material(color));
            tip.Transform=Pose(board.Placement);
            scene.Children.Add(tip);
        }
    }
}
