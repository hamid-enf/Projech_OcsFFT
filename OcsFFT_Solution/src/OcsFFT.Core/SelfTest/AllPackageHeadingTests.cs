using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// Unfiltered inventory guard: includes sources and physical catalog rows
    /// currently hidden by the analog-only discovery UI. It does not enable
    /// their simulation models or claim that they can be inserted in a board.
    /// </summary>
    internal static class AllPackageHeadingTests
    {
        private static readonly ComponentInstanceId Owner=new ComponentInstanceId("heading.inventory");
        internal static void Run()
        {
            int nativeCount=0,retainedCount=0;
            foreach(var template in PartLibrary.All)
            {
                nativeCount++;
                try
                {
                    var source=new LabProject();
                    source.Graph.AddComponent(Owner,template.Definition,"N1");
                    source.Graph.SetPins(Owner,template.Pins);
                    source.Values.Set(Owner,template.NewValue());
                    source.Placements.Set(Owner,new Placement(.22,-.22,.04,0));
                    Inspect(source,"native / "+template.Definition.Value);
                }
                catch(Exception error) { Failure("native / "+template.Definition.Value,error); }
            }
            foreach(var descriptor in new ProjectPhysicalCatalog().Entries)
            {
                retainedCount++;
                try
                {
                    var part=descriptor.Create();
                    var source=ProjectPhysicalEdits.Add(new LabProject(),Owner,part,
                        new Placement(.22,-.22,.04,0),"P1");
                    Inspect(source,"retained / "+descriptor.Id);
                    // A compatible carrier is a separate rigid assembly whose
                    // original device geometry must survive the same eight poses.
                    if(part.Carrier==null)
                    {
                        ProjectPhysicalPart adapted=null;
                        try { adapted=part.WithCarrier(); }
                        catch(ArgumentException)
                        {
                            // Not every moving connector or complex terminal
                            // inventory can use a rigid DIP. The native device
                            // above remains mandatory; no fallback is counted as
                            // successful adapter construction.
                        }
                        if(adapted!=null)
                        {
                            var carried=ProjectPhysicalEdits.Add(new LabProject(),Owner,adapted,
                                new Placement(.22,-.22,.04,0),"P1");
                            Inspect(carried,"carrier / "+descriptor.Id);
                        }
                    }
                }
                catch(Exception error) { Failure("retained / "+descriptor.Id,error); }
            }
            Check(nativeCount==PartLibrary.All.Length&&nativeCount>0,"all native library rows attempted");
            Check(retainedCount==new ProjectPhysicalCatalog().Entries.Count&&retainedCount>0,
                "all retained catalog rows attempted without analog-only filter");
        }

        private static void Inspect(LabProject source,string label)
        {
            string original=source.ToJson();
            var component=source.Graph.Component(Owner);
            // Alternate direction while visiting each physical heading once:
            // 45,270,135,180,225,90,315,0. The former +/- loops visited
            // every pose twice and repeated all strict JSON publication work.
            for(int step=1;step<=8;step++)
                {
                    int direction=step%2==0?-1:1;
                    try
                    {
                        double degrees=direction*step*45;
                        var plan=PackageRotation.Exact(source,Owner,degrees);
                        var result=plan.After();
                        // Heading changes may invalidate accepted readbacks,
                        // but must not rewrite values, model settings, pin
                        // inventories, authored nets or instrument attachments.
                        ProjectDocumentChangeInventory.Inspect(source,result).RequireOnlySections(
                            new[]{"placements","state","scope","dcSupply"});
                        Check(result.Placements.TryGet(Owner,out var pose),label+" / heading placement "+degrees);
                        Check(Math.Abs(NativePoseGeometry.Normalize(pose.RotationRadians-degrees*Math.PI/180))<1e-9,
                            label+" / exact heading "+degrees);
                        Check(Math.Abs(pose.X-.22)<1e-12&&Math.Abs(pose.Y+.22)<1e-12&&Math.Abs(pose.Z-.04)<1e-12,
                            label+" / rigid datum "+degrees);
                        Check(result.Graph.Component(Owner).Definition==component.Definition,label+" / original model definition");
                        Check(result.Graph.Component(Owner).Pins.Select(p=>p.Name).SequenceEqual(component.Pins.Select(p=>p.Name)),
                            label+" / original ordered pin inventory");
                        foreach(var pin in component.Pins)
                            Check(result.Graph.NetOf(PinId.Of(Owner,pin.Name))==source.Graph.NetOf(PinId.Of(Owner,pin.Name)),
                                label+" / original net identity "+pin.Name);
                        if(source.PhysicalParts.TryGet(Owner,out var retained))
                            Check(Enf.OcsFFT.Core.Lab.Analysis.PhysicalAssemblyJson.WriteComponentConstruction(result.PhysicalParts.Require(Owner).Construction())
                                ==Enf.OcsFFT.Core.Lab.Analysis.PhysicalAssemblyJson.WriteComponentConstruction(retained.Construction()),
                                label+" / original native-device/carrier construction");
                        Check(!result.BreadboardSeats.ContainsOwner(Owner)&&!result.Breadboards.TryGetMount(Owner,out _),
                            label+" / no fictitious insertion");
                        Check(LabProject.FromJson(result.ToJson()).Ok,label+" / diagonal persistence "+degrees);
                    }
                    catch(Exception error) { Failure(label+" / step "+direction*step,error); }
                    Check(source.ToJson()==original,label+" / planning isolation");
                }
        }
        private static void Failure(string label,Exception error)
            =>Check(false,label+" / "+error.GetType().Name+": "+error.Message);
        private static void Check(bool condition,string label)
            =>SelfTestHost.Check(condition,"unfiltered package rotation: "+label);
    }
}
