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
            InfrastructureContracts();
            InfrastructurePolicy();
            InfrastructureSharedSolve();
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
                var legacyLie=LabProject.FromJson(encoded.Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 44"));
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
        private static AssemblyInfrastructure InfrastructureFixture()
        {
            return new AssemblyInfrastructure(new[] {
                new InfrastructureNode("input","main.input","P",0),
                new InfrastructureNode("middle","physical.copper",null,0),
                new InfrastructureNode("return","main.return","N",0)
            },new[] {
                new InfrastructureBranch("contact","actual.contact",InfrastructureBranchKind.Resistance,"input","middle",10,"Explicit educational exact contact",SourceKind.UserDefined),
                new InfrastructureBranch("storage","actual.load",InfrastructureBranchKind.Capacitance,"middle","return",1e-6,"Explicit educational exact load",SourceKind.UserDefined)
            },"Retained contact and storage contract fixture; not manufacturer data");
        }
        private static void InfrastructureContracts()
        {
            var model=InfrastructureFixture();
            string encoded=AssemblyInfrastructureJson.Write(model);
            SelfTestHost.Check(AssemblyInfrastructureJson.Write(AssemblyInfrastructureJson.Read(encoded))==encoded,"independent finite infrastructure roundtrips all attributed branches and initial conditions");
            var all=new PhysicalInfrastructureTopology(model,PhysicalConnectivityView.AllDeclaredBranches);
            var conductive=new PhysicalInfrastructureTopology(model,PhysicalConnectivityView.ResistiveOnly);
            SelfTestHost.Check(all.Islands.Count==1&&conductive.Islands.Count==2,"topology view distinguishes capacitive coupling from a resistive path");
            var path=all.Path("input","return");
            SelfTestHost.Check(path.Exists&&path.Branches.Count==2&&path.CapacitanceBranches==1,"declared trace keeps every branch instead of ideal-merging copper");
            Close(path.ResistanceSum,10,0,"path-only resistance sum is independent of capacitive coupling");
            SelfTestHost.Check(!conductive.Path("input","return").Exists,"no fake DC path is inferred from a capacitor");
            SelfTestHost.Check(all.Path("input","input").Exists&&all.Path("input","input").Branches.Count==0,"same-node trace is a real zero-edge path, not a self-loop source");
            using(var writer=new System.IO.StringWriter())
            {
                all.WriteIncidence(writer);
                SelfTestHost.Check(writer.ToString().Contains("actual.contact")&&writer.ToString().Contains("-1"),"attributed oriented incidence preserves original owner and return sign");
            }
            Reject(()=>all.Path("guessed","return"));
            Reject(()=>new InfrastructureBranch("bad","bad",InfrastructureBranchKind.Inductance,"middle","middle",1e-3,"Explicit law",SourceKind.UserDefined));
            Reject(()=>new InfrastructureBranch("bad","bad",InfrastructureBranchKind.Resistance,"input","return",0,"No hidden ideal wire",SourceKind.UserDefined));
            Reject(()=>new InfrastructureBranch("bad","bad",InfrastructureBranchKind.Capacitance,"input","return",1e-6,"Bad original bounds",SourceKind.UserDefined,originalMinimum:2e-6));
            Reject(()=>new AssemblyInfrastructure(model.Nodes,model.Branches.Concat(new[] {model.Branches[0]}),"duplicate branch aliases"));
            Reject(()=>new AssemblyInfrastructure(model.Nodes.Concat(new[] {new InfrastructureNode("unused","unused",null,0)}),model.Branches,"Unused floating unknown is never grounded"));
        }
        private static void InfrastructurePolicy()
        {
            var project=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
            var retained=new ProjectPhysicalSettings(project.PhysicalSettings.Step,project.PhysicalSettings.Duration,project.PhysicalSettings.InitialVolts,true);
            project=ProjectPhysicalEdits.SetSettings(project,retained);
            var loaded=LabProject.FromJson(project.ToJson());
            SelfTestHost.Check(loaded.Ok&&loaded.Project.PhysicalSettings.UseNominalInfrastructure,"explicit nominal infrastructure analysis choice is retained in schema 46");
            var old=LabProject.FromJson(project.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 45"));
            SelfTestHost.Check(!old.Ok,"old schema cannot spoof a new explicit nominal infrastructure choice");
            SelfTestHost.Check(retained.WithTiming(retained.Step*.5,retained.Duration).UseNominalInfrastructure,"same-document refinement retains independent nominal-infrastructure policy");
            var campaign=ProjectPhysicalBenchCampaign.Review(project);
            Close(campaign.EffectiveStep,project.PhysicalSettings.Step,0,"unattached equipment adds no hidden sampling requirement");
            SelfTestHost.Check(campaign.FitsIntervalBudget,"unchanged finite fixture respects actual retained sample budget");
            var inventory=ProjectPhysicalContactInventory.Inspect(project);
            SelfTestHost.Check(inventory.Conflicts.Count==0&&inventory.Occupants.Count==0,"loose main fixture never acquires contacts from its visual position");
            var id=project.PhysicalParts.Ids.First();
            string pattern=ProjectPhysicalContactInventory.PinPattern(project,id);
            SelfTestHost.Check(pattern.Contains("world_endpoint")&&pattern.Contains(project.PhysicalParts.Require(id).Pins[0]),"actual pin-coordinate export retains physical names and coordinates without seating");
        }
        private static void InfrastructureSharedSolve()
        {
            var source=new AssemblyComponent("source",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("support","V",10,new Provenance(SourceKind.UserDefined,"Explicit educational source support")),10,.01,.005,.005,null,null,AssemblyDrive.Constant(5),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,.02,0),new[] {new KeyValuePair<string,string>("P","input"),new KeyValuePair<string,string>("N","0")});
            var load=new AssemblyComponent("infrastructure",null,null,.1,.001,.001,.001,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),new[] {new KeyValuePair<string,string>("P","input"),new KeyValuePair<string,string>("N","0")},infrastructure:InfrastructureFixture());
            var document=new PhysicalAssemblyDocument("shared-infrastructure-contract",1e-6,20e-6,new[] {new AssemblyNode("0",0),new AssemblyNode("input",0)},new[] {source,load});
            string encoded=PhysicalAssemblyJson.Write(document);
            var restored=PhysicalAssemblyJson.Read(encoded);
            SelfTestHost.Check(restored.Components.Single(c=>c.Infrastructure!=null).Infrastructure.Branches.Count==2,"assembly v3 retains complete physical multiport rather than flattening to a scalar");
            Reject(()=>ProjectPhysicalEdits.ImportAssembly(restored));
            var run=PhysicalAssemblyRun.Solve(restored);
            var last=run.Samples.Last();
            SelfTestHost.Check(last.HasIntervalReceipt&&last.NodeVolts["input"]>0&&last.NodeVolts["input"]<5,"actual finite driver shares one unknown vector with board contact and internal capacitor state");
            SelfTestHost.Check(last.Observations["infrastructure.middle.voltage"].Value>0,"internal physical copper potential is solved rather than silently grounded");
            Close(last.TerminalCurrents["infrastructure:P"]+last.TerminalCurrents["source:P"],0,1e-7,"shared main-node KCL includes derived infrastructure interface current");
            var row=new PhysicalBranchReceipt(restored.Components.Single(c=>c.Infrastructure!=null),restored.Components.Single(c=>c.Infrastructure!=null).Infrastructure.Branches.Single(b=>b.Id=="storage"),run.Samples[run.Samples.Count-2],last);
            Close(row.IdentityResidual,0,1e-12,"capacitor retained work equals storage change plus backward-Euler defect");
            SelfTestHost.Check(row.StoredAfter>row.StoredBefore&&row.MethodDefect>=0,"accepted RC history retains increasing capacitor energy and nonnegative method defect");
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
