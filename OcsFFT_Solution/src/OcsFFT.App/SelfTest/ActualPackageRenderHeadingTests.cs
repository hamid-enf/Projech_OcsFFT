using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App
{
    /// <summary>
    /// Builds the actual production geometry at each requested pose. Unlike
    /// rotating a single zero-heading preview, this can detect a native body
    /// builder which ignores its Placement heading while its pins still rotate.
    /// </summary>
    internal static class ActualPackageRenderHeadingTests
    {
        private static readonly ComponentInstanceId Owner=new ComponentInstanceId("actual.render");
        internal static void Run()
        {
            if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA) { RunSta(); return; }
            Exception failure=null;
            var thread=new Thread(()=> { try { RunSta(); } catch(Exception error) { failure=error; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start(); thread.Join();
            if(failure!=null) throw new InvalidOperationException("Actual package heading contracts failed.",failure);
        }
        private static void RunSta()
        {
            foreach(var template in PartLibrary.All)
            {
                try
                {
                    var source=new LabProject();
                    source.Graph.AddComponent(Owner,template.Definition,"N1");
                    source.Graph.SetPins(Owner,template.Pins);
                    source.Values.Set(Owner,template.NewValue());
                    source.Placements.Set(Owner,new Placement(.2,-.2,.04,0));
                    Inspect(source,"native / "+template.Definition.Value);
                }
                catch(Exception error) { Failure("native / "+template.Definition.Value,error); }
            }
            foreach(var entry in new ProjectPhysicalCatalog().Entries)
            {
                try
                {
                    var part=entry.Create();
                    InspectRetained(part,entry.Id);
                    ProjectPhysicalPart carrier=null;
                    if(part.Carrier==null)
                    {
                        try { carrier=part.WithCarrier(); }
                        catch(ArgumentException) { }
                    }
                    if(carrier!=null) InspectRetained(carrier,entry.Id+" / carrier");
                }
                catch(Exception error) { Failure("retained / "+entry.Id,error); }
            }
            InspectMarker();
            InspectMeasurementOverlay();
        }
        private static void InspectRetained(ProjectPhysicalPart part,string name)
        {
            var source=ProjectPhysicalEdits.Add(new LabProject(),Owner,part,new Placement(.2,-.2,.04,0),"P1");
            Inspect(source,"retained / "+name);
        }
        private static void InspectMarker()
        {
            try
            {
                var source=new LabProject();
                var board=source.Breadboards.Boards.First();
                var strip=board.Definition.Strips.First(s=>s.Kind==BreadboardContactKind.TerminalStrip);
                var hole=new BreadboardContactLocation(board.Id,new NetId(strip.Id),0,strip.Kind);
                source=WorkbenchTopologyCommands.PlaceReference(source,Owner,"REF1",hole).After();
                Inspect(source,"reference marker");
            }
            catch(Exception error) { Failure("reference marker",error); }
        }
        private static void InspectMeasurementOverlay()
        {
            try
            {
                var source=new LabProject();
                source.Graph.AddComponent(Owner,new ComponentDefinitionId(MeasurementOverlayMotion.Definition),"PR1");
                source.Graph.SetPins(Owner,new[]{new PinDefinition("tip",PinElectricalType.Passive,1),
                    new PinDefinition("ref",PinElectricalType.Passive,2)});
                source.Placements.Set(Owner,new Placement(.2,-.2,.04,0));
                Inspect(source,"passive measurement overlay");
            }
            catch(Exception error) { Failure("passive measurement overlay",error); }
        }
        private static void Inspect(LabProject source,string label)
        {
            string before=source.ToJson();
            var zero=new Placement(.04,-.03,.06,0);
            var original=LabScene3D.InspectActualPackage(source,Owner,zero);
            Check(original.Meshes.Count>0,label+" / actual mesh inventory");
            var reference=LocalBounds(original);
            for(int step=0;step<8;step++)
            {
                using var checks=PackagePoseChecks.Begin(label,step);
                try
                {
                    var pose=new Placement(zero.X,zero.Y,zero.Z,step*Math.PI/4);
                    var rendered=step==0?original:LabScene3D.InspectActualPackage(source,Owner,pose);
                    Check(rendered.Meshes.Count==original.Meshes.Count,label+" / mesh inventory preserved at heading "+step);
                    Check(rendered.Meshes.Any(m=>m.WorldPositions.Count>0),label+" / nonempty actual exterior "+step);
                    Check(rendered.Meshes.All(m=>m.Pickable&&m.Owner==Owner),
                        label+" / every actual body/finish/lead mesh has original selection identity "+step);
                    Check(rendered.Meshes.All(m=>m.HasMaterial),label+" / exterior finish assigned "+step);
                    Check(rendered.Meshes.All(ValidMesh),label+" / finite actual vertices and valid faces "+step);
                    var comparison=PackageHeadingComparison.Compare(original,rendered,.00005);
                    Check(comparison.Passed,label+" / per-mesh heading covariance "+step+": "+comparison);
                    var bounds=LocalBounds(rendered);
                    // Native tube/sphere tessellation uses world-frame rings;
                    // allow its small faceting difference, not millimetre-scale
                    // body rotation errors. This is not a CAD clearance margin.
                    const double faceting=.00005;
                    Check(NearBounds(bounds,reference,faceting),
                        label+" / actual exterior rotates rigidly with pins "+step);
                    var component=source.Graph.Component(Owner);
                    Check(rendered.TerminalCentres.Count==component.Pins.Count,label+" / each actual selectable terminal appears once "+step);
                    for(int index=0;index<component.Pins.Count;index++)
                    {
                        string name=component.Pins[index].Name;
                        bool present=rendered.TerminalCentres.TryGetValue(name,out var centre);
                        Check(present,label+" / original terminal tag "+name+" / "+step);
                        if(!present) continue;
                        var expected=Endpoint(source,pose,index);
                        Check((centre-expected).Length<1e-8,label+" / actual terminal centre agrees with physical endpoint "+name+" / "+step);
                    }
                    InspectActualPicking(rendered,label,step);
                    Check(source.ToJson()==before,label+" / rendering does not edit circuit "+step);
                    PackageRenderEvidence.Capture(label,step,rendered);
                }
                catch(Exception error)
                {
                    PackageRenderEvidence.Failure(label,step,error);
                    Check(false,label+" / actual heading "+step+" / "+error.GetType().Name+": "+error.Message);
                }
            }
        }
        private static void InspectActualPicking(PackageSceneAudit audit,string label,int step)
        {
            foreach(var terminal in audit.TerminalCentres)
            {
                bool selectable=false;
                // Approach the real tip from six orthogonal directions. The
                // caller is testing WPF's actual ray/mesh selection map, not a
                // parallel nearest-pin heuristic or the audit metadata alone.
                foreach(var direction in new[]{new Vector3D(0,0,1),new Vector3D(0,0,-1),
                    new Vector3D(1,0,0),new Vector3D(-1,0,0),new Vector3D(0,1,0),new Vector3D(0,-1,0)})
                {
                    var hit=audit.PickRay(terminal.Value-direction*.0015,direction);
                    if(hit.Hit&&hit.Component==Owner&&hit.Pin==PinId.Of(Owner,terminal.Key))
                    {
                        selectable=true;
                        Check(double.IsFinite(hit.Distance)&&hit.Distance>=0,
                            label+" / actual terminal hit has finite forward depth "+terminal.Key);
                        break;
                    }
                }
                Check(selectable,label+" / actual WPF ray can select original terminal "+terminal.Key+" / "+step);
            }
            bool body=false;
            foreach(var mesh in audit.Meshes.Where(m=>m.Pin.IsEmpty))
            {
                for(int index=0;index+2<mesh.TriangleIndices.Count;index+=3)
                {
                    var a=mesh.WorldPositions[mesh.TriangleIndices[index]];
                    var b=mesh.WorldPositions[mesh.TriangleIndices[index+1]];
                    var c=mesh.WorldPositions[mesh.TriangleIndices[index+2]];
                    var normal=Vector3D.CrossProduct(b-a,c-a);
                    if(normal.LengthSquared<1e-22) continue;
                    normal.Normalize();
                    var centre=new Point3D((a.X+b.X+c.X)/3,(a.Y+b.Y+c.Y)/3,(a.Z+b.Z+c.Z)/3);
                    var hit=audit.PickRay(centre+normal*.00001,-normal);
                    if(hit.Hit&&hit.Component==Owner) { body=true; break; }
                }
                if(body) break;
            }
            Check(body,label+" / actual WPF ray can select visible component exterior "+step);
        }

        private static Point3D Endpoint(LabProject source,Placement pose,int index)
        {
            var component=source.Graph.Component(Owner);
            if(source.PhysicalParts.TryGet(Owner,out var part))
            {
                var p=part.LocalEndpoint(component.Pins[index].Name);
                return World(pose,p.X,p.Y,p.Z);
            }
            if(ReferenceMarkerPlacement.IsMarker(component)) return World(pose,0,0,0);
            var template=PartLibrary.Resolve(component,source.Values);
            if(template!=null)
            {
                var lead=NativeLeadGeometry.Create(component,template.Footprint,pose,index,
                    source.BreadboardSeats,source.Breadboards,source.Graph.NetOf(PinId.Of(Owner,component.Pins[index].Name)),true);
                return new Point3D(lead.Tip.X,lead.Tip.Y,lead.Tip.Z);
            }
            double along=(index/(double)(component.Pins.Count-1)-.5)*.0063*1.24;
            return World(pose,along,0,0);
        }
        private static Point3D World(Placement pose,double x,double y,double z)
        {
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            return new Point3D(pose.X+x*c-y*s,pose.Y+x*s+y*c,pose.Z+z);
        }
        private static Rect3D LocalBounds(PackageSceneAudit audit)
        {
            double c=Math.Cos(audit.Pose.RotationRadians),s=Math.Sin(audit.Pose.RotationRadians);
            var result=Rect3D.Empty;
            foreach(var mesh in audit.Meshes)
                foreach(var point in mesh.WorldPositions)
                {
                    double x=point.X-audit.Pose.X,y=point.Y-audit.Pose.Y;
                    result.Union(new Point3D(x*c+y*s,-x*s+y*c,point.Z-audit.Pose.Z));
                }
            return result;
        }
        private static bool NearBounds(Rect3D a,Rect3D b,double tolerance)
            =>!a.IsEmpty&&!b.IsEmpty&&Math.Abs(a.X-b.X)<tolerance&&Math.Abs(a.Y-b.Y)<tolerance
                &&Math.Abs(a.Z-b.Z)<tolerance&&Math.Abs(a.SizeX-b.SizeX)<2*tolerance
                &&Math.Abs(a.SizeY-b.SizeY)<2*tolerance&&Math.Abs(a.SizeZ-b.SizeZ)<2*tolerance;
        private static bool ValidMesh(PackageMeshAudit mesh)
            =>mesh.WorldPositions.All(p=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Z))
                &&mesh.TriangleIndices.Count%3==0
                &&mesh.TriangleIndices.All(i=>i>=0&&i<mesh.WorldPositions.Count);
        private static void Failure(string label,Exception error)
        {
            PackageRenderEvidence.Failure(label,-1,error);
            Check(false,label+" / "+error.GetType().Name+": "+error.Message);
        }
        private static void Check(bool condition,string label)
        {
            PackagePoseChecks.Record(condition,label);
            SelfTestHost.Check(condition,"actual package renderer heading: "+label);
        }
    }
}
