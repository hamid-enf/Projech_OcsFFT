using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    /// <summary>Rotating a package must neither turn nor disable its shaft.</summary>
    internal static class PotentiometerHeadingControlTests
    {
        private static readonly ComponentInstanceId Owner=new ComponentInstanceId("pot.heading");
        internal static void Run()
        {
            int inspected=0;
            foreach(var template in PartLibrary.All)
            {
                if(template.NewValue().Potentiometer==null) continue;
                try
                {
                    var source=new LabProject();
                    source.Graph.AddComponent(Owner,template.Definition,"VR1");
                    source.Graph.SetPins(Owner,template.Pins);
                    source.Values.Set(Owner,template.NewValue());
                    source.Placements.Set(Owner,new Placement(.22,-.22,.04,0));
                    Inspect(source,template.Definition.Value);
                    inspected++;
                }
                catch(Exception error) { Failure(template.Definition.Value,error); }
            }
            foreach(var descriptor in new ProjectPhysicalCatalog().Entries)
            {
                try
                {
                    var part=descriptor.Create();
                    if(part.Construction().Analog?.Potentiometer==null) continue;
                    var source=ProjectPhysicalEdits.Add(new LabProject(),Owner,part,
                        new Placement(.22,-.22,.04,0),"VR1");
                    Inspect(source,descriptor.Id);
                    inspected++;
                    if(part.Carrier!=null) continue;
                    ProjectPhysicalPart carried=null;
                    try { carried=part.WithCarrier(); } catch(ArgumentException) { }
                    if(carried!=null)
                        Inspect(ProjectPhysicalEdits.Add(new LabProject(),Owner,carried,
                            new Placement(.22,-.22,.04,0),"VR1"),descriptor.Id+" / carrier");
                }
                catch(Exception error) { Failure(descriptor.Id,error); }
            }
            Check(inspected>0,"inventory includes actual adjustable potentiometers");
        }
        private static void Inspect(LabProject source,string label)
        {
            string saved=source.ToJson();
            Check(WorkbenchPotentiometerEdit.TryPosition(source,Owner,out var original),label+" / actual manual position available");
            for(int step=0;step<8;step++)
            {
                var turned=PackageRotation.Exact(source,Owner,step*45).After();
                Check(WorkbenchPotentiometerEdit.TryPosition(turned,Owner,out var position),label+" / rotated package still adjustable");
                Near(position,original,label+" / body heading never acts as shaft command");
                turned.Placements.TryGet(Owner,out var pose);
                foreach(bool fine in new[]{false,true})
                    foreach(int direction in new[]{-1,1})
                    {
                        var adjusted=WorkbenchPotentiometerEdit.Prepare(turned,Owner,direction,fine);
                        Check(WorkbenchPotentiometerEdit.TryPosition(adjusted,Owner,out var actual),label+" / adjusted position resolves");
                        Near(actual,WorkbenchPotentiometerEdit.Destination(position,direction,fine),
                            label+" / Left-Right or A-D shaft command keeps direction and step at heading "+step);
                        adjusted.Placements.TryGet(Owner,out var after);
                        Check(NativePoseGeometry.Same(after,pose),label+" / shaft command does not rotate translate or lift package");
                        Check(adjusted.Graph.Component(Owner).Pins.Select(p=>p.Name)
                            .SequenceEqual(turned.Graph.Component(Owner).Pins.Select(p=>p.Name)),label+" / original wiper pin names preserved");
                        foreach(var pin in turned.Graph.Component(Owner).Pins)
                            Check(turned.Graph.NetOf(PinId.Of(Owner,pin.Name))==adjusted.Graph.NetOf(PinId.Of(Owner,pin.Name)),
                                label+" / shaft never rewires terminal "+pin.Name);
                        Check(LabProject.FromJson(adjusted.ToJson()).Ok,label+" / adjusted diagonal package strictly reopens");
                        var plan=new ProjectPublicationPlan("Adjust rotated potentiometer",turned,adjusted);
                        var workspace=new PublicationFixture.Workspace(turned);
                        var journal=new ProjectPublicationJournal(turned);
                        var receipt=journal.Apply(plan.Label,plan.Before(),ignored=>plan.After(),workspace.Read,workspace.Publish);
                        receipt.RequireAccepted();
                        if(plan.ChangesDocument)
                        {
                            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
                            Check(plan.MatchesBefore(workspace.Read()),label+" / undo restores shaft without changing rotated pose");
                            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
                            Check(plan.MatchesAfter(workspace.Read()),label+" / redo restores exact adjusted diagonal state");
                        }
                    }
                Check(source.ToJson()==saved,label+" / all heading control candidates preserve external source");
            }
        }
        private static void Near(double actual,double expected,string text)
            =>Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-12,text);
        private static void Failure(string label,Exception error)
            =>Check(false,label+" / "+error.GetType().Name+": "+error.Message);
        private static void Check(bool value,string text)
            =>SelfTestHost.Check(value,"potentiometer heading controls: "+text);
    }
}
