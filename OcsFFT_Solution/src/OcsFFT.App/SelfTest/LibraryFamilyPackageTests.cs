using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App
{
    /// <summary>
    /// Per-entry WPF/placement contracts, not a screenshot or circuit-law
    /// certificate. A safe beside-board result must never count as seating.
    /// Each family registers separately so section filtering cannot silently
    /// replace an unexecuted family with a successful aggregate count.
    /// </summary>
    internal static class LibraryFamilyPackageTests
    {
        internal static readonly string[] RequiredFamilies={
            "Connectors","Diodes","Inductors and magnetics","LEDs",
            "Lamps and transducers","Optical isolation","Regulators and power",
            "Resistors","Sensors","Switches and relays","Thyristors and protection",
            "Timers and comparators","Transistors"
        };
        // Enumerate the actual catalog, not just the historical thirteen-family
        // scope. Newly added families automatically join the acceptance runner.
        internal static readonly string[] Families=new AnalogCatalog().Entries
            .Select(e=>e.Family).Concat(RequiredFamilies).Distinct(StringComparer.Ordinal)
            .OrderBy(f=>f,StringComparer.Ordinal).ToArray();
        internal static void Run(string family)
        {
            if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA) { RunSta(family); return; }
            Exception failure=null;
            var thread=new Thread(()=> { try { RunSta(family); } catch(Exception ex) { failure=ex; } });
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
            if(failure!=null) throw new InvalidOperationException("Library family contract failed: "+family,failure);
        }
        private static void RunSta(string family)
        {
            if(!Families.Contains(family,StringComparer.Ordinal)) throw new ArgumentException("Explicit requested family required.");
            var entries=new AnalogCatalog().Entries.Where(e=>e.Family==family).ToArray();
            SelfTestHost.Check(entries.Length>0,"family coverage: at least one actual catalog row: "+family);
            foreach(var entry in entries)
            {
                // Do not stop after the first bad model and leave all later
                // members of the family silently unexamined.
                try { CheckEntry(entry); }
                catch(Exception error)
                {
                    SelfTestHost.Check(false,"family package entry failed: "+entry.Key+" / "+entry.Name+" / "+error.GetType().Name+": "+error.Message);
                }
            }
        }
        private static void Check(bool condition,AnalogCatalogEntry entry,string text)
            =>SelfTestHost.Check(condition,"family package ["+entry.Family+" / "+entry.Key+"]: "+text);
        private static bool Finite(double value)=>double.IsFinite(value);
        private static bool FiniteBounds(Rect3D box)=>!box.IsEmpty&&Finite(box.X)&&Finite(box.Y)&&Finite(box.Z)
            &&Finite(box.SizeX)&&Finite(box.SizeY)&&Finite(box.SizeZ)&&box.SizeX>0&&box.SizeY>0&&box.SizeZ>0;
        private static IEnumerable<GeometryModel3D> Geometry(Model3D model)
        {
            if(model is GeometryModel3D geometry) yield return geometry;
            else if(model is Model3DGroup group)
                foreach(var child in group.Children)
                    foreach(var item in Geometry(child)) yield return item;
        }
        private static void CheckEntry(AnalogCatalogEntry entry)
        {
            Check(entry.PinNames.Count==entry.PinCount&&entry.PinNames.Distinct(StringComparer.Ordinal).Count()==entry.PinCount,entry,"ordered terminal inventory has no duplicates");
            string original=entry.PhysicalPart==null?null:PhysicalAssemblyJson.WriteComponentConstruction(entry.PhysicalPart.Construction());
            var preview=LabScene3D.LibraryPreview(entry);
            Check(FiniteBounds(preview.Bounds),entry,"actual library renderer creates a finite nonempty body");
            var shapes=Geometry(preview).ToArray();
            Check(shapes.Length>0,entry,"library preview contains real geometry, not only metadata");
            // Exercise the same camera framing used by the interactive library.
            // Many retained packages have asymmetric lead/carrier envelopes;
            // aiming every preview at world origin can clip them even when the
            // mesh itself is valid.
            var bounds=preview.Bounds;
            var viewport=new ComponentAssemblyViewport();
            double previewSpan=Math.Max(bounds.SizeX,Math.Max(bounds.SizeY,bounds.SizeZ));
            viewport.SetAssembly(preview,Math.Max(.004,previewSpan),"acceptance preview");
            var expectedTarget=new Point3D(bounds.X+bounds.SizeX*.5,bounds.Y+bounds.SizeY*.5,bounds.Z+bounds.SizeZ*.5);
            Check((viewport.FramedTarget-expectedTarget).Length<1e-12,entry,"library preview camera targets the actual package bounds centre");
            Check(viewport.FramedSpan+1e-12>=Math.Max(.004,previewSpan),entry,"library preview camera uses the full package envelope");
            CheckProductionMainScene(entry);
            foreach(var shape in shapes)
            {
                if(!(shape.Geometry is MeshGeometry3D mesh)) continue;
                Check(mesh.Positions.All(p=>Finite(p.X)&&Finite(p.Y)&&Finite(p.Z)),entry,"mesh positions are finite");
                Check(mesh.TriangleIndices.Count%3==0&&mesh.TriangleIndices.All(i=>i>=0&&i<mesh.Positions.Count),entry,"mesh faces refer to actual vertices");
                Check(shape.Material!=null,entry,"surface has an assigned material");
            }
            // All eight 45-degree poses must remain finite and preserve body height.
            for(int quarter=0;quarter<8;quarter++)
            {
                var posed=new Model3DGroup(); posed.Children.Add(preview);
                var transform=new Transform3DGroup();
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),quarter*45)));
                transform.Children.Add(new TranslateTransform3D(.04,-.03,.02)); posed.Transform=transform;
                Check(FiniteBounds(posed.Bounds),entry,"preview remains finite at 45-degree step "+quarter);
                Check(Math.Abs(posed.Bounds.SizeZ-bounds.SizeZ)<1e-9,entry,"rotation preserves physical height "+quarter);
            }
            CheckFreeRotation(entry);
            if(entry.PhysicalPart!=null)
            {
                Check(PhysicalAssemblyJson.WriteComponentConstruction(entry.PhysicalPart.Construction())==original,entry,"rendering leaves full retained construction unchanged");
                CheckRetained(entry);
            }
            else CheckNative(entry);
        }
        private static void CheckProductionMainScene(AnalogCatalogEntry entry)
        {
            var source=new LabProject();
            var owner=new ComponentInstanceId("main.scene.package");
            var pose=new Placement(.08,-.06,.025,Math.PI/7);
            if(entry.PhysicalPart!=null)
                source=ProjectPhysicalEdits.Add(source,owner,entry.PhysicalPart,pose,entry.ReferencePrefix+"1");
            else
            {
                var template=entry.Template;
                source.Graph.AddComponent(owner,template.Definition,entry.ReferencePrefix+"1");
                source.Graph.SetPins(owner,template.Pins);
                source.Values.Set(owner,entry.CreateValue());
                source.Placements.Set(owner,pose);
            }
            // This audit invokes AddPlacedComponent on the real main-scene
            // renderer, including physical-part dispatch, native body builders,
            // exterior leads and per-terminal pick identities. LibraryPreview()
            // alone is insufficient: it can pass while the production scene
            // silently takes a different branch.
            var scene=LabScene3D.InspectActualPackage(source,owner,pose);
            Check(FiniteBounds(scene.Bounds),entry,"production main workbench renderer publishes a finite visible package");
            Check(scene.Meshes.Count>0,entry,"production main workbench scene contains actual package meshes");
            foreach(var mesh in scene.Meshes)
            {
                Check(mesh.WorldPositions.Count>=3&&mesh.TriangleIndices.Count>=3,
                    entry,"production package mesh has visible triangle geometry");
                Check(mesh.HasMaterial,entry,"production package mesh has a material");
                Check(mesh.WorldPositions.All(p=>Finite(p.X)&&Finite(p.Y)&&Finite(p.Z)),
                    entry,"production package world vertices remain finite");
                Check(mesh.TriangleIndices.All(i=>i>=0&&i<mesh.WorldPositions.Count),
                    entry,"production package triangles reference valid vertices");
            }
            foreach(string pin in entry.PinNames)
            {
                var identity=PinId.Of(owner,pin);
                Check(scene.Meshes.Any(mesh=>mesh.Pin==identity&&mesh.WorldPositions.Count>=3),
                    entry,"every named terminal has its own visible/pickable production mesh: "+pin);
            }
        }
        private static void CheckFreeRotation(AnalogCatalogEntry entry)
        {
            var source=new LabProject();
            var owner=new ComponentInstanceId("rotation.entry");
            var start=new Placement(.25,-.25,.03,0);
            if(entry.PhysicalPart!=null)
                source=ProjectPhysicalEdits.Add(source,owner,entry.PhysicalPart,start,entry.ReferencePrefix+"1");
            else
            {
                source.Graph.AddComponent(owner,entry.Template.Definition,entry.ReferencePrefix+"1");
                source.Graph.SetPins(owner,entry.Template.Pins);
                source.Values.Set(owner,entry.CreateValue());
                source.Placements.Set(owner,start);
            }
            string baseline=source.ToJson();
            foreach(int direction in new[]{1,-1})
            {
                // Every absolute heading starts from the same frozen source;
                // a failure at one heading must not skip the other seven.
                for(int step=1;step<=8;step++)
                {
                    double degrees=direction*step*45;
                    try
                    {
                        var plan=PackageRotation.Exact(source,owner,degrees);
                        var after=plan.After();
                        Check(after.Placements.TryGet(owner,out var actual),entry,"45-degree rotation retains authoritative placement");
                        Check(Math.Abs(NativePoseGeometry.Normalize(actual.RotationRadians-degrees*Math.PI/180))<1e-9,
                            entry,"actual motion accepts exact heading "+degrees);
                        Check(Math.Abs(actual.X-start.X)<1e-12&&Math.Abs(actual.Y-start.Y)<1e-12&&Math.Abs(actual.Z-start.Z)<1e-12,
                            entry,"free rotation preserves body centre "+degrees);
                        Check(!after.BreadboardSeats.ContainsOwner(owner),entry,"rotation invents no contacts "+degrees);
                        Check(!after.Breadboards.TryGetMount(owner,out _),entry,"rotation invents no mount "+degrees);
                        foreach(string name in entry.PinNames)
                            Check(after.Graph.NetOf(PinId.Of(owner,name))==source.Graph.NetOf(PinId.Of(owner,name)),
                                entry,"rotation preserves terminal identity "+name+" / "+degrees);
                        if(entry.PhysicalPart!=null)
                        {
                            var retained=after.PhysicalParts.Require(owner);
                            Check(PhysicalAssemblyJson.WriteComponentConstruction(retained.Construction())
                                ==PhysicalAssemblyJson.WriteComponentConstruction(entry.PhysicalPart.Construction()),
                                entry,"rotation preserves original exterior construction "+degrees);
                            var rendered=BreakoutCarrierVisual.Wrap(retained,
                                PhysicalAssemblyVisual.Body(retained.Construction(),null,null,false));
                            rendered.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),degrees));
                            Check(FiniteBounds(rendered.Bounds),entry,"actual retained body renders at heading "+degrees);
                        }
                        CheckRoundTrip(after,owner,entry);
                    }
                    catch(Exception error)
                    {
                        Check(false,entry,"actual 45-degree motion failed at "+degrees+": "+error.GetType().Name+": "+error.Message);
                    }
                    Check(source.ToJson()==baseline,entry,"rotation planning leaves source unchanged "+degrees);
                }
            }
        }
        private static void CheckRetained(AnalogCatalogEntry entry)
        {
            var source=new LabProject();
            string original=source.ToJson();
            // Use exactly the retained placement transaction used by the UI,
            // not a synthetic replacement footprint with a similar body.
            var transaction=AnalogLibraryPlacement.Prepare(source,entry,BreadboardWorkspace.MainBoardId);
            var after=transaction.Project;
            var owner=transaction.Owner;
            Check(source.ToJson()==original,entry,"placement planning leaves source unchanged");
            Check(after.Graph.Component(owner)!=null,entry,"placement publishes the actual graph owner");
            var actual=after.PhysicalParts.Require(owner);
            Check(actual.Pins.SequenceEqual(entry.PinNames,StringComparer.Ordinal),entry,"placed package preserves ordered terminal names");
            Check(PhysicalAssemblyJson.WriteComponentConstruction(actual.Construction())==PhysicalAssemblyJson.WriteComponentConstruction(entry.PhysicalPart.Construction()),entry,"native or adapter placement keeps original device construction");
            Check(after.Placements.TryGet(owner,out var pose),entry,"actual placement has a retained pose");
            string accepted=after.ToJson();
            var body=BreakoutCarrierVisual.Wrap(actual,PhysicalAssemblyVisual.Body(actual.Construction(),null,null,false));
            Check(FiniteBounds(body.Bounds),entry,"placed native/carrier body is renderable");
            if(transaction.Seated)
            {
                Check(after.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==owner)==actual.Pins.Count,entry,"seated result includes every terminal exactly once");
                foreach(string name in actual.Pins)
                {
                    var pin=PinId.Of(owner,name);
                    var seat=after.BreadboardSeats.Seats.Single(s=>s.Pin==pin);
                    Check(ProjectPhysicalSeating.Failure(after.Graph,after.Placements,after.Breadboards,after.PhysicalParts,seat)==null,entry,"actual hole/aperture/depth accepted for "+name);
                    Check(!after.Graph.NetOf(pin).IsEmpty,entry,"seated terminal has saved logical identity: "+name);
                }
            }
            else
            {
                // This is a safety contract, NOT proof that the part fits a
                // breadboard. Moving connector halves need a separate harness.
                Check(!string.IsNullOrWhiteSpace(transaction.Notice),entry,"beside-board fallback has an explicit explanation (not seating acceptance)");
                Check(!after.BreadboardSeats.Seats.Any(s=>s.Pin.Owner==owner),entry,"unseated result invents no pin contacts");
                Check(actual.Pins.All(p=>after.Graph.NetOf(PinId.Of(owner,p)).IsEmpty),entry,"unseated result invents no electrical wiring");

                // The safe fallback is only acceptable if the main workbench
                // camera can still show the complete staged package. Include
                // the transformed retained envelope, not a fixed 12 mm glyph.
                var camera=LabScene3D.InspectWorkbenchFit(after);
                var envelope=ProjectPhysicalEnvelope.Create(actual,pose);
                double maximumVertical=0;
                foreach(double x in new[]{envelope.MinX,envelope.MaxX})
                    foreach(double y in new[]{envelope.MinY,envelope.MaxY})
                        foreach(double z in new[]{envelope.MinZ,envelope.MaxZ})
                        {
                            double vertical=(x-camera.Target.X)*camera.Up.X
                                +(y-camera.Target.Y)*camera.Up.Y
                                +(z-camera.Target.Z)*camera.Up.Z;
                            maximumVertical=Math.Max(maximumVertical,Math.Abs(vertical));
                        }
                Check(maximumVertical<=camera.Distance*Math.Tan(21.0*Math.PI/180)+1e-9,
                    entry,"unseated fallback complete package envelope remains inside fitted workbench vertical view");
            }
            foreach(string name in actual.Pins)
            {
                var end=actual.LocalEndpoint(name);
                Check(Finite(end.X)&&Finite(end.Y)&&Finite(end.Z),entry,"saved endpoint remains finite: "+name);
            }
            Check(after.ToJson()==accepted,entry,"drawing cannot mutate accepted placement/contacts");
            CheckRoundTrip(after,owner,entry);
            if(transaction.Seated)
            {
                var detached=ProjectPhysicalSeating.Detach(after,owner);
                Check(!detached.BreadboardSeats.Seats.Any(s=>s.Pin.Owner==owner),entry,"detach clears all real contacts atomically");
                foreach(string name in actual.Pins)
                    Check(detached.Graph.NetOf(PinId.Of(owner,name))==after.Graph.NetOf(PinId.Of(owner,name)),entry,"detach preserves authored logical terminal identity: "+name);
                Check(after.ToJson()==accepted,entry,"detach planning does not mutate accepted source");
            }
        }
        private static void CheckNative(AnalogCatalogEntry entry)
        {
            var source=new LabProject();
            var owner=new ComponentInstanceId("family.native");
            var template=entry.Template;
            source.Graph.AddComponent(owner,template.Definition,entry.ReferencePrefix+"1");
            source.Graph.SetPins(owner,template.Pins);
            source.Values.Set(owner,entry.CreateValue());
            source.Placements.Set(owner,new Placement(.2,.1,.03,0));
            var poses=new Dictionary<ComponentInstanceId,Placement> {{owner,new Placement(.2,.1,.03,0)}};
            string before=source.ToJson();
            var found=BreadboardPlacementSearch.Find(source.Graph,poses,source.Breadboards,source.BreadboardSeats,
                owner,BreadboardWorkspace.MainBoardId,source.Values,source.DcSupply,source.Generator,source.Scope);
            Check(source.ToJson()==before,entry,"native board search does not change circuit");
            if(found.Found)
            {
                var insertion=NativeProjectInsertion.Prepare(source,owner,found.Plan().Placement);
                Check(insertion.Ready,entry,"native UI search result prepares actual insertion");
                if(!insertion.Ready) return;
                var seated=insertion.Candidate();
                Check(seated.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==owner)==entry.PinCount,entry,"native insertion has all pin contacts");
                foreach(string pin in entry.PinNames)
                    Check(!seated.Graph.NetOf(PinId.Of(owner,pin)).IsEmpty,entry,"native inserted pin has electrical identity: "+pin);
                CheckRoundTrip(seated,owner,entry);
                Check(source.ToJson()==before,entry,"prepared native insertion leaves source unchanged");
            }
            else
            {
                Check(found.Attempts>0,entry,"unseated native result follows actual candidate search, not a fitted-package claim");
                Check(!source.BreadboardSeats.Seats.Any(s=>s.Pin.Owner==owner),entry,"failed native search creates no contact");
                CheckRoundTrip(source,owner,entry);
            }

            // The raw search is not the complete UI path. The real button
            // publishes through WorkbenchNativePlacement, which must also pass
            // native body clearance, create every terminal net and atomically
            // seat the package. Every native catalog row is selectable, so a
            // fresh empty board must accept it or the library must not claim it
            // is ready for ordinary placement.
            var gateSource=new LabProject();
            string gateBefore=gateSource.ToJson();
            var gateOwner=new ComponentInstanceId("library.release.gate");
            var staged=WorkbenchNativePlacement.Prepare(gateSource,template,entry.CreateValue(),
                BreadboardWorkspace.MainBoardId,gateOwner,entry.ReferencePrefix+"1");
            Check(gateSource.ToJson()==gateBefore,entry,"production native placement planning leaves source document unchanged");
            Check(staged.Ready,entry,"selectable native model passes complete WorkbenchNativePlacement: "
                +(staged.SearchReport==null?staged.Result.ToString():staged.SearchReport.Describe()));
            if(staged.Ready)
            {
                var published=staged.Candidate();
                Check(published.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==gateOwner)==entry.PinCount,
                    entry,"production native placement seats every declared terminal");
                foreach(string pin in entry.PinNames)
                {
                    var terminal=PinId.Of(gateOwner,pin);
                    Check(published.BreadboardSeats.TryGet(terminal,out var contact),entry,
                        "production native placement records an actual board contact: "+pin);
                    Check(!published.Graph.NetOf(terminal).IsEmpty,entry,
                        "production native placement publishes a terminal net: "+pin);
                    Check(published.Breadboards.TryGetMount(gateOwner,out var mounted)&&mounted==contact.BoardId,
                        entry,"production native terminal and mechanical mount refer to the same board: "+pin);
                }
                Check(published.Placements.TryGet(gateOwner,out var publishedPose),entry,
                    "production native placement publishes a package pose");
                var rendered=LabScene3D.InspectActualPackage(published,gateOwner,publishedPose);
                Check(FiniteBounds(rendered.Bounds),entry,"fully inserted native model is visible in the production main scene");
                foreach(string pin in entry.PinNames)
                {
                    var terminal=PinId.Of(gateOwner,pin);
                    Check(rendered.Meshes.Any(mesh=>mesh.Pin==terminal&&mesh.WorldPositions.Count>=3),
                        entry,"fully inserted native model retains a separately selectable lead: "+pin);
                }
                CheckRoundTrip(published,gateOwner,entry);
            }
        }
        private static void CheckRoundTrip(LabProject source,ComponentInstanceId owner,AnalogCatalogEntry entry)
        {
            var opened=LabProject.FromJson(source.ToJson());
            Check(opened.Ok,entry,"placed document can be reopened");
            if(!opened.Ok) return;
            Check(opened.Project.Graph.Component(owner)!=null,entry,"reopened owner identity exists");
            foreach(string pin in entry.PinNames)
                Check(opened.Project.Graph.NetOf(PinId.Of(owner,pin))==source.Graph.NetOf(PinId.Of(owner,pin)),entry,"reopened terminal keeps node identity: "+pin);
            var oldSeats=source.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==owner).ToArray();
            var newSeats=opened.Project.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==owner).ToArray();
            Check(oldSeats.Length==newSeats.Length,entry,"reopened contact count matches");
            foreach(var seat in oldSeats)
                Check(newSeats.Any(s=>s.Pin==seat.Pin&&s.Location.Equals(seat.Location)),entry,"reopened physical hole identity matches: "+seat.Pin);
        }
    }
}
