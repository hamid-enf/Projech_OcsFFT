using System;
using System.Linq;
using System.Threading;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App
{
    /// <summary>
    /// Render every retained catalog definition, including discovery-hidden
    /// entries, in eight headings. Mesh contracts cannot replace screenshots,
    /// mouse interaction or human judgement of realistic exterior appearance.
    /// </summary>
    internal static class AllRetainedExteriorHeadingTests
    {
        internal static void Run()
        {
            if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA) { RunSta(); return; }
            Exception failure=null;
            var thread=new Thread(()=> { try { RunSta(); } catch(Exception error) { failure=error; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start(); thread.Join();
            if(failure!=null) throw new InvalidOperationException("Unfiltered exterior rendering contracts failed.",failure);
        }
        private static void RunSta()
        {
            var entries=new ProjectPhysicalCatalog().Entries;
            Check(entries.Count>0,"actual physical catalog is nonempty");
            foreach(var entry in entries)
            {
                try
                {
                    var part=entry.Create();
                    Inspect(part,entry.Id);
                    ProjectPhysicalPart adapted=null;
                    if(part.Carrier==null)
                    {
                        try { adapted=part.WithCarrier(); }
                        catch(ArgumentException)
                        {
                            // A forbidden rigid carrier is not a successful
                            // carrier test; the original exterior is still
                            // mandatory and was inspected immediately above.
                        }
                    }
                    if(adapted!=null) Inspect(adapted,entry.Id+" / separate carrier");
                }
                catch(Exception error)
                {
                    Check(false,entry.Id+" / "+error.GetType().Name+": "+error.Message);
                }
            }
        }
        private static void Inspect(ProjectPhysicalPart part,string label)
        {
            string construction=Enf.OcsFFT.Core.Lab.Analysis.PhysicalAssemblyJson.WriteComponentConstruction(part.Construction());
            var body=BreakoutCarrierVisual.Wrap(part,PhysicalAssemblyVisual.Body(part.Construction(),null,null,false));
            var bounds=body.Bounds;
            Check(Finite(bounds),label+" / actual complete exterior has finite bounds");
            Check(Meshes(body)>0,label+" / actual body contains validated triangles");
            for(int step=0;step<8;step++)
            {
                var pose=new Model3DGroup();
                pose.Children.Add(body);
                var transform=new Transform3DGroup();
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),step*45)));
                transform.Children.Add(new TranslateTransform3D(.03,-.02,.04));
                pose.Transform=transform;
                Check(Finite(pose.Bounds),label+" / finite exterior at 45-degree step "+step);
                Check(Math.Abs(pose.Bounds.SizeZ-bounds.SizeZ)<1e-9,label+" / invariant exterior height at step "+step);
                Check(Enf.OcsFFT.Core.Lab.Analysis.PhysicalAssemblyJson.WriteComponentConstruction(part.Construction())==construction,
                    label+" / renderer preserves source device construction at step "+step);
                foreach(string pin in part.Pins)
                {
                    var endpoint=part.LocalEndpoint(pin);
                    var world=transform.Transform(new Point3D(endpoint.X,endpoint.Y,endpoint.Z));
                    Check(double.IsFinite(world.X)&&double.IsFinite(world.Y)&&double.IsFinite(world.Z),
                        label+" / transformed original endpoint "+pin+" / step "+step);
                }
            }
        }
        private static int Meshes(Model3D model)
        {
            if(model is Model3DGroup group) return group.Children.Sum(Meshes);
            if(!(model is GeometryModel3D shape)||!(shape.Geometry is MeshGeometry3D mesh)) return 0;
            Check(mesh.Positions.Count>0,"exterior mesh has vertices");
            Check(mesh.Positions.All(p=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Z)),
                "exterior vertices are finite");
            Check(mesh.TriangleIndices.Count%3==0&&mesh.TriangleIndices.All(i=>i>=0&&i<mesh.Positions.Count),
                "exterior triangles reference actual vertices");
            Check(shape.Material!=null,"exterior has assigned finish material");
            return 1;
        }
        private static bool Finite(Rect3D bounds)
            =>!bounds.IsEmpty&&double.IsFinite(bounds.X)&&double.IsFinite(bounds.Y)&&double.IsFinite(bounds.Z)
                &&double.IsFinite(bounds.SizeX)&&double.IsFinite(bounds.SizeY)&&double.IsFinite(bounds.SizeZ)
                &&bounds.SizeX>0&&bounds.SizeY>0&&bounds.SizeZ>0;
        private static void Check(bool condition,string label)
            =>SelfTestHost.Check(condition,"unfiltered retained exterior headings: "+label);
    }
}
