using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// Every catalog entry must retain real whole-document Undo/Redo across
    /// diagonal poses. These are document publication tests, not WPF workflow
    /// approval or execution of the simulation engine.
    /// </summary>
    internal static class PackageHeadingHistoryTests
    {
        private static readonly ComponentInstanceId Owner=new ComponentInstanceId("history.heading");
        internal static void Run()
        {
            bool nativeCycle=true;
            foreach(var template in PartLibrary.All)
            {
                try
                {
                    var source=new LabProject();
                    source.Graph.AddComponent(Owner,template.Definition,"H1");
                    source.Graph.SetPins(Owner,template.Pins);
                    source.Values.Set(Owner,template.NewValue());
                    source.Placements.Set(Owner,new Placement(.22,-.22,.04,.17));
                    AddNamedNets(source);
                    Inspect(source,"native / "+template.Definition.Value,nativeCycle?8:1);
                    nativeCycle=false;
                }
                catch(Exception error) { Failure(template.Definition.Value,error); }
            }
            bool retainedCycle=true;
            foreach(var descriptor in new ProjectPhysicalCatalog().Entries)
            {
                try
                {
                    var part=descriptor.Create();
                    InspectRetained(part,descriptor.Id,retainedCycle?8:1);
                    retainedCycle=false;
                    ProjectPhysicalPart carried=null;
                    if(part.Carrier==null)
                    {
                        try { carried=part.WithCarrier(); }
                        catch(ArgumentException) { }
                    }
                    if(carried!=null) InspectRetained(carried,descriptor.Id+" / carrier");
                }
                catch(Exception error) { Failure(descriptor.Id,error); }
            }
        }
        private static void AddNamedNets(LabProject source)
        {
            int index=0;
            foreach(var pin in source.Graph.Component(Owner).Pins)
            {
                var net=new NetId("history.heading.net."+(index++));
                source.Graph.AddNet(net,false);
                source.Graph.Connect(PinId.Of(Owner,pin.Name),net);
            }
        }
        private static void InspectRetained(ProjectPhysicalPart part,string label,int steps=1)
        {
            var source=ProjectPhysicalEdits.Add(new LabProject(),Owner,part,
                new Placement(.22,-.22,.04,.17),"H1");
            AddNamedNets(source);
            Inspect(source,"retained / "+label,steps);
        }
        private static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal,
            PublicationFixture.Workspace workspace,ProjectPublicationPlan plan)
            =>journal.Apply(plan.Label,plan.Before(),ignored=>plan.After(),workspace.Read,workspace.Publish);
        private static void Inspect(LabProject input,string label,int steps)
        {
            var source=ProjectPhysicalEdits.Copy(input);
            string saved=source.ToJson();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var snapshots=new List<string> {saved};
            for(int step=1;step<=steps;step++)
            {
                var before=workspace.Read();
                var plan=PackageRotation.Exact(before,Owner,45);
                var receipt=Apply(journal,workspace,plan);
                receipt.RequireAccepted();
                var actual=workspace.Read();
                Check(plan.MatchesAfter(actual),label+" / published exact heading "+step);
                Check(journal.UndoCount==step&&journal.RedoCount==0,label+" / one history entry per actual turn");
                Check(source.ToJson()==saved,label+" / history never mutates external source");
                SameConnections(source,actual,label);
                snapshots.Add(actual.ToJson());
            }
            for(int step=steps-1;step>=0;step--)
            {
                journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
                Check(workspace.Read().ToJson()==snapshots[step],label+" / exact undo snapshot "+step);
                Check(journal.UndoCount==step&&journal.RedoCount==steps-step,label+" / undo cursor and retained redo");
            }
            int publications=workspace.Publications;
            var noTurn=PackageRotation.Exact(workspace.Read(),Owner,360);
            var noChange=Apply(journal,workspace,noTurn);
            Check(noChange.Outcome==ProjectPublicationOutcome.NoChange,label+" / full turn has no publication");
            Check(journal.RedoCount==steps&&workspace.Publications==publications,label+" / no-op retains complete redo stack");
            for(int step=1;step<=steps;step++)
            {
                journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
                Check(workspace.Read().ToJson()==snapshots[step],label+" / exact redo snapshot "+step);
                SameConnections(source,workspace.Read(),label);
            }
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var reverse=PackageRotation.Exact(workspace.Read(),Owner,-45);
            Apply(journal,workspace,reverse).RequireAccepted();
            Check(journal.RedoCount==0,label+" / accepted opposite turn replaces redo branch");
            Check(reverse.MatchesAfter(workspace.Read()),label+" / opposite turn publishes its own candidate");
            Check(source.ToJson()==saved,label+" / completed history leaves source immutable");
        }
        private static void SameConnections(LabProject source,LabProject actual,string label)
        {
            var a=source.Graph.Component(Owner);var b=actual.Graph.Component(Owner);
            Check(a.Definition==b.Definition,label+" / undo preserves original device definition");
            Check(a.Pins.Select(p=>p.Name).SequenceEqual(b.Pins.Select(p=>p.Name)),label+" / ordered named pins preserved");
            foreach(var pin in a.Pins)
                Check(source.Graph.NetOf(PinId.Of(Owner,pin.Name))==actual.Graph.NetOf(PinId.Of(Owner,pin.Name)),
                    label+" / authored connection remains on original terminal "+pin.Name);
            Check(!actual.BreadboardSeats.ContainsOwner(Owner),label+" / history invents no board aperture");
        }
        private static void Failure(string label,Exception error)
            =>Check(false,label+" / "+error.GetType().Name+": "+error.Message);
        private static void Check(bool condition,string text)
            =>SelfTestHost.Check(condition,"all-package heading history: "+text);
    }
}
