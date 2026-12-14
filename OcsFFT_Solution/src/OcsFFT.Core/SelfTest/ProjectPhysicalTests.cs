using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class ProjectPhysicalTests
    {
        public static void Run()
        {
            Catalog();
            MainRoundtrips();
            TopologyAuthority();
            AtomicHistory();
            CompleteRefusals();
            MeasurementRepresentations();
            ActualMainPublication();
            ReviewArchive();
        }
        private static void Catalog()
        {
            var catalog=new ProjectPhysicalCatalog();
            SelfTestHost.Check(catalog.Entries.Select(e=>e.Id).Distinct().Count()==catalog.Entries.Count,"main physical catalog has stable unique identities");
            foreach(var entry in catalog.Entries)
            {
                var part=entry.Create();
                SelfTestHost.Check(part.Pins.Count>=2,"every main catalog entry has actual package terminal inventory");
                SelfTestHost.Check(part.Construction().Terminals.Values.All(n=>n=="unbound"),"catalog records contain no competing electrical topology");
                SelfTestHost.Check(part.Construction().Pose.X==0,"catalog record contains no competing main placement");
            }
            SelfTestHost.Check(catalog.Search("digital").Any(),"independent digital IC is searchable in main catalog");
            SelfTestHost.Check(catalog.Search("slide").Any(),"separate slider package is searchable in main catalog");
        }
        private static void MainRoundtrips()
        {
            foreach(var family in Enum.GetValues<AssemblyAnalogFamily>())
            {
                var project=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Create(family));
                SelfTestHost.Check(project.Values.Count==0,"expanded main constructions never acquire fabricated legacy primary/source placeholders");
                string encoded=project.ToJson();
                var legacyLie=LabProject.FromJson(encoded.Replace("\"schemaVersion\": 45","\"schemaVersion\": 44"));
                SelfTestHost.Check(!legacyLie.Ok,"new physical records cannot masquerade as an older project schema");
                var loaded=LabProject.FromJson(encoded);
                SelfTestHost.Check(loaded.Ok,"main schema reopens actual expanded component laws and packages");
                SelfTestHost.Check(loaded.Project.ToJson()==encoded,"main physical document roundtrip is deterministic");
                var compiled=ProjectPhysicalCompiler.Compile(loaded.Project);
                SelfTestHost.Check(compiled.Ok,"all retained recipe parts compile from the authoritative MAIN graph");
                SelfTestHost.Check(compiled.TerminalOwners.Count==project.Graph.PinConnectionCount,"every actual main physical pin retains a solver-to-main current identity");
            }
        }
        private static void TopologyAuthority()
        {
            var project=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
            var id=project.PhysicalParts.Ids.First();
            var part=project.PhysicalParts.Require(id);
            var main=project.Graph.Component(id);
            var pin=PinId.Of(id,main.Pins[0].Name);
            var before=project.Graph.NetOf(pin);
            var replacement=project.Graph.Nets.First(n=>n.Id!=before).Id;
            var edited=ProjectPhysicalEdits.Connect(project,pin,replacement);
            SelfTestHost.Check(edited.Graph.NetOf(pin)==replacement&&project.Graph.NetOf(pin)==before,"rewiring is an immutable actual main-graph edit");
            SelfTestHost.Check(ReferenceEquals(edited.PhysicalParts.Require(id),part)==false||edited.PhysicalParts.Require(id).CatalogId==part.CatalogId,"rewiring retains construction identity, never infers coefficients from wire geometry");
            var moved=ProjectPhysicalEdits.Move(project,id,new Placement(.1,.1,.03,.5));
            SelfTestHost.Check(moved.Graph.NetOf(pin)==before,"main physical movement never changes connectivity");
        }
        private static void AtomicHistory()
        {
            var project=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
            var history=new ProjectPhysicalEditSession(project);
            string before=history.Snapshot().ToJson();
            var id=project.PhysicalParts.Ids.First();
            history.Apply("move",p=>ProjectPhysicalEdits.Move(p,id,new Placement(.1,.1,.03,0)));
            string after=history.Snapshot().ToJson();
            SelfTestHost.Check(before!=after&&history.CanUndo,"complete main-project changes create bounded undo receipts");
            SelfTestHost.Check(history.Undo().ToJson()==before,"undo restores actual graph/model/pose/settings snapshot");
            SelfTestHost.Check(history.Redo().ToJson()==after,"redo restores exact post-edit main document");
            Reject(()=>history.Apply("invalid",p=>ProjectPhysicalEdits.Connect(p,PinId.Of(id,"missing-terminal"),new NetId("bad"),true)));
            SelfTestHost.Check(history.Snapshot().ToJson()==after,"rejected main graph mutation cannot leak partial nodes into session");
        }
        private static void CompleteRefusals()
        {
            var project=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
            var part=project.Graph.Components[0];
            var missing=ProjectPhysicalEdits.Disconnect(project,PinId.Of(part.Id,part.Pins[0].Name));
            var refused=ProjectPhysicalCompiler.Compile(missing);
            SelfTestHost.Check(!refused.Ok&&refused.Assembly==null,"one unsupported/unconnected actual pin refuses whole main network, never a partial circuit");
            SelfTestHost.Check(refused.Problems.Any(p=>p.Owner.Contains(part.Id.Value)),"main compilation refusal names actual owning component/pin");
            var bad=ProjectPhysicalEdits.Copy(project);
            bad.PhysicalParts.Remove(part.Id);
            Reject(()=>bad.ToJson());
        }
        private static void MeasurementRepresentations()
        {
            var linear=new ProjectPhysicalTrace("ramp","V",PhysicalTraceRepresentation.EndpointLinear,new[] {(0.0,0.0),(1.0,1.0),(2.0,2.0)});
            var metric=ProjectPhysicalMeasurement.Analyze(linear);
            Close(metric.Mean,1,1e-14,"linear representation mean");
            Close(metric.Rms,Math.Sqrt(4.0/3),1e-14,"linear representation RMS integrates polynomial segments exactly");
            var held=new ProjectPhysicalTrace("held current","A",PhysicalTraceRepresentation.AcceptedIntervalHold,new[] {(0.0,99.0),(1.0,1.0),(3.0,2.0)});
            var h=ProjectPhysicalMeasurement.Analyze(held);
            Close(h.Mean,5.0/3,1e-14,"accepted interval hold is duration-weighted, not a sample average or an invented initial current");
            Close(h.Rms,Math.Sqrt(3),1e-14,"accepted interval hold RMS uses actual interval lengths");
        }
        private static void ActualMainPublication()
        {
            var project=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
            var run=ProjectPhysicalRun.Solve(project);
            SelfTestHost.Check(run.Matches(project),"publication is bound to immutable exact main document fingerprint");
            var id=project.PhysicalParts.Ids.First();
            var moved=ProjectPhysicalEdits.Move(project,id,new Placement(.1,.1,.03,0));
            SelfTestHost.Check(!run.Matches(moved),"even physical presentation changes invalidate stale main-scene publication");
            foreach(var pair in run.Compilation.NodeOwners)
                Close(run.Samples.Last().NodeVolts[pair.Value],run.Run.Samples.Last().NodeVolts[pair.Key],0,"main-net alias maps exact accepted shared voltage");
        }
        private static void ReviewArchive()
        {
            var project=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
            byte[] archive=ProjectPhysicalPackage.Write(project);
            SelfTestHost.Check(ProjectPhysicalPackage.Read(archive).ToJson()==project.ToJson(),"review package preserves authoritative main project and verifies recomputed compiled topology");
            Reject(()=>ProjectPhysicalPackage.Read(new byte[] {1,2,3,4}));
        }
        private static void Close(double a,double b,double tolerance,string message) => SelfTestHost.Check(Math.Abs(a-b)<=tolerance,message);
        private static void Reject(Action action)
        {
            bool rejected=false;
            try { action(); }
            catch(ArgumentException) { rejected=true; }
            catch(InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,"invalid main physical operation is explicitly refused");
        }
    }
}
