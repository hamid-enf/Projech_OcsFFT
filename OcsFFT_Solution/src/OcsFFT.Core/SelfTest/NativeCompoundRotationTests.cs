using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    /// <summary>Actual construction and motion contracts, not a visual certificate.</summary>
    internal static class NativeCompoundRotationTests
    {
        internal static void Run()
        {
            var templates=PartLibrary.All.Where(t=>t.Footprint!=null&&Compound(t.NewValue())).ToArray();
            Check(templates.Length>0,"compound rotation inventory is nonempty");
            foreach(var template in templates)
            {
                // Record a failure per owner and continue inspecting all later
                // library rows instead of abandoning the catalog on one error.
                try { Inspect(template); }
                catch(Exception error)
                {
                    Check(false,"compound rotation failed: "+template.Definition+" / "+error.GetType().Name+": "+error.Message);
                }
            }
        }

        private static bool Compound(PartValue value)
        {
            var p=value.Passive;
            return value.Magnetic!=null||p?.FilmRoll!=null||p?.Oxide!=null||p?.DoubleLayer!=null
                ||p?.Tuning!=null||p?.Winding!=null||p?.Construction!=null;
        }

        private static void Inspect(PartTemplate template)
        {
            var source=AddNative(new LabProject(),Owner,new Placement(.24,-.24,.035,0),template);
            string before=source.ToJson();
            var local=NativeBodyBounds.Inspect(source,Owner,new Placement());
            Check(local.Bodies!=null,"configured construction supplies real reserve: "+template.Definition);
            if(local.Bodies==null) return;
            Check(local.Bodies.Boxes.All(b=>b.Role!="declared-native-package-reserve"),
                "configured compound has no generic footprint substitute: "+template.Definition);
            var samples=ConstructionSamples(template.NewValue(),template.Footprint).ToArray();
            Check(samples.Length>0,"configured reserve has independent geometry witnesses: "+template.Definition);
            foreach(int step in Enumerable.Range(0,8))
            {
                double angle=step*Math.PI/4;
                var pose=new Placement(.24,-.24,.035,angle);
                var reserve=NativeBodyBounds.Inspect(source,Owner,pose);
                double c=Math.Cos(angle),s=Math.Sin(angle);
                bool encloses=true;
                foreach(var sample in samples)
                {
                    var world=new IsolatedPackagePoint(pose.X+sample.X*c-sample.Y*s,
                        pose.Y+sample.X*s+sample.Y*c,pose.Z+sample.Z);
                    if(!reserve.Bodies.Boxes.Any(b=>b.Contains(world,1e-10))) { encloses=false; break; }
                }
                Check(encloses,"configured construction points inside rotated reserve at step "+step+": "+template.Definition);
                Near(reserve.Bodies.Boxes[0].HalfLength,local.Bodies.Boxes[0].HalfLength,
                    "45-degree pose preserves original reserve length: "+template.Definition);
                Near(reserve.Bodies.Boxes[0].HalfWidth,local.Bodies.Boxes[0].HalfWidth,
                    "45-degree pose preserves original reserve width: "+template.Definition);
                Near(reserve.Bodies.Boxes[0].HalfHeight,local.Bodies.Boxes[0].HalfHeight,
                    "45-degree pose preserves original reserve height: "+template.Definition);
                var plan=PackageRotation.Exact(source,Owner,step*45);
                var after=plan.After();
                Check(after.Placements.TryGet(Owner,out var actual)&&NativePoseGeometry.Same(actual,pose),
                    "configured native actual motion at step "+step+": "+template.Definition);
                Check(!after.BreadboardSeats.ContainsOwner(Owner),"configured native rotation invents no seats");
                Check(after.Values.TryGet(Owner,out var saved),"configured native rotation retains actual value");
                Check(LabProject.FromJson(after.ToJson()).Ok,"configured diagonal document reopens: "+template.Definition);
                Check(source.ToJson()==before,"configured native rotation planning preserves source: "+template.Definition);
            }
        }

        private static IEnumerable<WindingPoint> ConstructionSamples(PartValue value,PartFootprint f)
        {
            // Closed enclosure corners are witnesses even when the public
            // exterior hides the internal physical construction.
            foreach(int x in new[]{-1,1})
                foreach(int y in new[]{-1,1})
                    foreach(int z in new[]{-1,1})
                        yield return new WindingPoint(x*f.BodyLengthM*.5,y*f.BodyWidthM*.5,z*f.BodyHeightM*.5);
            var p=value.Passive;
            if(p?.FilmRoll!=null)
            {
                var g=FilmRollGeometry.Create(p.FilmRoll,f);
                foreach(var path in new[]{g.FirstTab,g.SecondTab}) foreach(var point in path) yield return point;
                foreach(var section in g.FirstFoil.Concat(g.SecondFoil).Concat(g.FirstDielectric).Concat(g.SecondDielectric))
                    foreach(int sign in new[]{-1,1}) yield return g.SurfacePoint(section,true,sign*g.Width*.5);
            }
            if(p?.Oxide!=null)
            {
                var g=OxideCapacitorGeometry.Create(p.Oxide,f);
                foreach(var path in new[]{g.TerminalPath(true),g.TerminalPath(false)}) foreach(var point in path) yield return point;
                foreach(var point in g.AnodeSpiral.Concat(g.ReturnSpiral))
                    foreach(int sign in new[]{-1,1})
                        yield return g.ToPackage(point.X,point.Y,sign*g.Model["activeWidth"].Typ*.5);
            }
            if(p?.DoubleLayer!=null)
            {
                var g=DoubleLayerCapacitorGeometry.Create(p.DoubleLayer,f);
                for(int cell=0;cell<g.Model.CellCount;cell++)
                {
                    foreach(var path in new[]{g.CellContact(cell,true),g.CellContact(cell,false)})
                        foreach(var point in path) yield return point;
                    foreach(var point in g.PositiveSpiral.Concat(g.NegativeSpiral))
                        foreach(int sign in new[]{-1,1})
                            yield return g.ToPackage(cell,point.X,point.Y,sign*g.Model["activeWidth"].Typ*.5);
                }
                foreach(var path in new[]{g.ModuleSeriesLink(),g.ExternalTerminal(true),g.ExternalTerminal(false)})
                    foreach(var point in path) yield return point;
            }
            if(p?.Winding!=null)
            {
                var g=WoundInductorGeometry.Create(p.Winding,f);
                foreach(var path in new[]{g.Winding,g.FirstTermination,g.SecondTermination})
                    foreach(var point in path) yield return point;
            }
            if(p?.Construction!=null)
            {
                var g=ConstructedInductorGeometry.Create(p.Construction,f);
                foreach(var path in new[]{g.Winding,g.FirstTermination,g.SecondTermination})
                    foreach(var point in path) yield return point;
            }
            if(p?.Tuning!=null)
            {
                var g=MechanicalTuningGeometry.Create(p.Tuning,f);
                foreach(var path in new[]{g.WindingCentreline,g.StartTermination,g.EndTermination})
                    foreach(var point in path) yield return new WindingPoint(point.X,point.Y,point.Z);
                foreach(var plate in g.Plates)
                    foreach(var point in g.PlateBoundary(plate,64))
                        yield return new WindingPoint(point.X,point.Y,point.Z);
            }
            if(value.Magnetic?.Transformer!=null)
            {
                var g=new TransformerGeometry(value.Magnetic.Transformer);
                foreach(var path in g.Windings)
                    foreach(var point in path.Points) yield return new WindingPoint(point.X,point.Y,point.Z);
                foreach(var point in g.CoreRing) yield return new WindingPoint(point.X,point.Y,point.Z);
                foreach(var box in g.CoreBoxes)
                    foreach(int x in new[]{-1,1})
                        foreach(int y in new[]{-1,1})
                            foreach(int z in new[]{-1,1})
                                yield return new WindingPoint(box.Centre.X+x*box.Length*.5,
                                    box.Centre.Y+y*box.Width*.5,box.Centre.Z+z*box.Height*.5);
            }
        }
    }
}
