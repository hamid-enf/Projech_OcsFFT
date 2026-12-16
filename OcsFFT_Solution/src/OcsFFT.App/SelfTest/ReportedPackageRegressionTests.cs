using System;
using System.Linq;
using System.Threading;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App
{
    /// <summary>Focused guards for the concrete Windows failure report.</summary>
    internal static class ReportedPackageRegressionTests
    {
        private static readonly ComponentInstanceId Owner=new ComponentInstanceId("reported.package");
        internal static void Run()
        {
            if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA) { Inspect();return; }
            Exception failure=null;
            var worker=new Thread(()=> {try {Inspect();} catch(Exception error) {failure=error;} });
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();worker.Join();
            if(failure!=null) throw new InvalidOperationException("Reported package regression failed.",failure);
        }
        private static void Inspect()
        {
            foreach(string definition in new[]{"inductor.radial.drum.generic","inductor.air.solenoid.educational",
                "inductor.ferrite.bobbin.educational","inductor.laminated.choke.educational"})
            {
                try
                {
                    var template=PartLibrary.Find(new ComponentDefinitionId(definition));
                    var source=new LabProject();
                    source.Graph.AddComponent(Owner,template.Definition,"L1");
                    source.Graph.SetPins(Owner,template.Pins);
                    source.Values.Set(Owner,template.NewValue());
                    var pose=new Placement(.1,-.1,.04,Math.PI/4);
                    source.Placements.Set(Owner,pose);
                    var actual=LabScene3D.InspectActualPackage(source,Owner,pose);
                    Check(actual.Meshes.Count>0,definition+" / real visible winding or core remains present");
                    Check(actual.Meshes.All(m=>m.WorldPositions.Count>=3&&m.TriangleIndices.Count>=3),
                        definition+" / no empty pickable placeholder is published");
                    // A second build catches accidental mutation of frozen or
                    // shared source collections, not just first-instance success.
                    var second=LabScene3D.InspectActualPackage(source,Owner,pose);
                    Check(PackageHeadingComparison.Compare(actual,second,1e-10).Passed,
                        definition+" / rebuilding the same package is immutable and repeatable");
                }
                catch(Exception error) { Check(false,definition+" / "+error); }
            }
            var catalog=new ProjectPhysicalCatalog();
            foreach(string id in new[]{"analog.electrochemicalcell","analog.movingcoiltransducer","analog.thermoelectricmodule"})
            {
                try
                {
                    var descriptor=catalog.Entries.Single(e=>e.Id==id);
                    var source=ProjectPhysicalEdits.Add(new LabProject(),Owner,descriptor.Create(),
                        new Placement(.1,-.1,.04,Math.PI/4),"P1");
                    source.Placements.TryGet(Owner,out var pose);
                    var audit=LabScene3D.InspectActualPackage(source,Owner,pose);
                    foreach(var pin in source.Graph.Component(Owner).Pins)
                    {
                        var identity=PinId.Of(Owner,pin.Name);
                        var meshes=audit.Meshes.Where(m=>m.Pin==identity).ToArray();
                        Check(meshes.Length>1,id+" / actual exposed contact and endpoint both own terminal "+pin.Name);
                        bool picked=false;
                        var centre=audit.TerminalCentres[pin.Name];
                        foreach(var direction in new[]{new Vector3D(1,0,0),new Vector3D(-1,0,0),
                            new Vector3D(0,1,0),new Vector3D(0,-1,0),new Vector3D(0,0,1),new Vector3D(0,0,-1)})
                        {
                            var hit=audit.PickRay(centre-direction*.0015,direction);
                            if(hit.Hit&&hit.Component==Owner&&hit.Pin==identity) {picked=true;break;}
                        }
                        Check(picked,id+" / visible pad no longer masks its real terminal with body identity "+pin.Name);
                    }
                }
                catch(Exception error) { Check(false,id+" / "+error); }
            }
        }
        private static void Check(bool condition,string text)
            =>SelfTestHost.Check(condition,"reported Windows package regression: "+text);
    }
}
