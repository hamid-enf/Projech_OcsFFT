using System;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class DiscretePassiveNetworkTests
    {
        public static void Run()
        {
            const string native="* SYNTHETIC TEST ONLY; not a manufacturer model\n.subckt DEMO A B\nR1 A 0 10\nR2 0 B 20\nC1 0 B 1u\nL1 A B 1m\n.ends DEMO\n";
            byte[] bytes=Encoding.UTF8.GetBytes(native);
            var library=LocalPassiveNetworkLibrary.Parse(bytes);
            string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            SelfTestHost.Check(library.SourceSha256==hash&&library.Choices.Count==1,"native parser receipts original bytes and inventories exact two-terminal identity");
            var network=library.Extract("DEMO",1,1e6);
            SelfTestHost.Check(network.Branches.Count==4&&network.Nodes.Count==3,"literal native branches retained without single-value reduction");
            Reject(()=>library.Extract("demo",1,1e6),"native model selection is exact, not case/prefix approximation");
            Reject(()=>library.Extract("DEMO",0,1e6),"native frequency lower bound is explicit and positive");
            Reject(()=>LocalPassiveNetworkLibrary.Parse(Encoding.UTF8.GetBytes(".include remote.lib\n"+native)),"global native dependencies are not silently ignored");
            Reject(()=>LocalPassiveNetworkLibrary.Parse(Encoding.UTF8.GetBytes(native.Replace("R1 A 0 10","R1 A 0 {Rnom}"))).Extract("DEMO",1,1e6),"native expression evaluation refused");
            Reject(()=>LocalPassiveNetworkLibrary.Parse(Encoding.UTF8.GetBytes(native.Replace("R1 A 0 10","K1 L1 L2 .9"))).Extract("DEMO",1,1e6),"mutual coupling is not reduced to uncoupled native inductors");
            Reject(()=>LocalPassiveNetworkLibrary.Parse(Encoding.UTF8.GetBytes(native.Replace("R2 0 B 20","R1 0 B 20"))).Extract("DEMO",1,1e6),"duplicate case-insensitive native branch identities refused");
            SelfTestHost.Check(LocalPassiveNetworkLibrary.LiteralSi("1M",ElementKind.Resistor)==1e-3,"SPICE M means milli, never mega");
            SelfTestHost.Check(LocalPassiveNetworkLibrary.LiteralSi("1meg",ElementKind.Resistor)==1e6,"native meg suffix explicit");
            SelfTestHost.Check(LocalPassiveNetworkLibrary.LiteralSi("1uF",ElementKind.Capacitor)==1e-6,"native multiplier and matching unit accepted");
            Reject(()=>LocalPassiveNetworkLibrary.LiteralSi("1uH",ElementKind.Capacitor),"mismatched trailing native unit refused");
            var audit=DiscreteNetworkTopologyAudit.Inspect(network);
            SelfTestHost.Check(audit.DcPortsConnected&&audit.DcPortsShortedByInductors&&audit.IndependentGraphCycles==2,"native topology audit preserves exact DC inductor constraint and graph cycles");
            var point=PassiveNetworkFrequencyPoint.Evaluate(network,1000);
            double w=2*Math.PI*1000;
            Complex rc=10+Complex.One/(.05+new Complex(0,w*1e-6));
            Complex expected=Complex.One/(Complex.One/rc+Complex.One/new Complex(0,w*.001));
            SelfTestHost.Check((point.Ohms-expected).Magnitude<1e-10,"native nodal preview agrees with hand-derived parallel RL/RC fixture");
            SelfTestHost.Check(point.Branches.Count==4&&point.RelativeKclResidual<1e-10&&point.PowerResidualVA.Magnitude<1e-9,"native branch KCL and RMS complex power close without hidden main branch");
            SelfTestHost.Check(point.AverageStoredJoules>0&&point.DissipatedWatts>0,"native physical branch storage and resistor loss remain distinct");
            SelfTestHost.Check(point.Csv().Contains(hash)&&point.Csv().Contains("frequency_hz"),"native branch CSV carries original-byte receipt and frequency");
            Reject(()=>PassiveNetworkFrequencyPoint.Evaluate(network,0),"native frequency preview never substitutes epsilon for exact DC");
            Reject(()=>PassiveNetworkFrequencyPoint.Evaluate(network,1e7),"native declared maximum frequency enforced");
            using(var doc=JsonDocument.Parse(network.Json))
                SelfTestHost.Check(DiscretePassiveNetwork.Read(doc.RootElement,hash).Json==network.Json,"native topology strict JSON round trip");
            string fixture=DiscreteSourceTests.Fixture().Replace(new string('a',64),hash);
            var source=DiscreteSourceDefinition.Parse(fixture);
            var attached=source.WithNetwork(network,true);
            SelfTestHost.Check(attached.Footprint.BodyLengthM==source.Footprint.BodyLengthM&&attached.Footprint.PackageId==source.Footprint.PackageId,"native topology attachment retains physical package geometry");
            SelfTestHost.Check(attached.Network.SourceSha256==hash&&!attached.ManufacturerAuthenticated,"native receipt never upgrades source authenticity");
            Reject(()=>source.WithNetwork(network,false),"native equivalent replacement requires explicit approval");
            Reject(()=>DiscreteSourceDefinition.Parse(DiscreteSourceTests.Fixture()).WithNetwork(network,true),"native topology source bytes must match selected source identity");
            var value=attached.CreateValue();
            SelfTestHost.Check(attached.HasOriginalElectricalValues(value),"native source creates unmodified immutable-network binding");
            var owner=new ComponentInstanceId("r1"); var a=new NetId("a"); var b=new NetId("b");
            var graph=new CircuitGraph(); graph.AddNet(a,false); graph.AddNet(b,true);
            var values=new ValueMap(); values.Set(owner,value);
            var raw=new[] {new LabElement(owner,ElementKind.Resistor,a,b,value.Primary)};
            var compiled=PassiveNetwork.Compile(graph,raw,values,25);
            SelfTestHost.Check(compiled.Elements.Count==5&&compiled.TerminalBindings.Single().Primitives.Count==4,"native compiler stamps only four physical branches plus zero-current readout");
            SelfTestHost.Check(compiled.Graph.Nets.Count()==3&&compiled.Graph.Nets.Count(n=>n.IsGround)==1,"native node named 0 is private, never an implicit global ground or physical pin");
            SelfTestHost.Check(!compiled.Elements.Any(e=>e.Primary?.Typ==1000),"native nominal identity label is not double stamped as generic resistor");
            foreach(var e in compiled.Elements) if(e.Primary!=null) Reject(()=>e.CheckRange(1e7),"compiled native branch enforces source frequency range");
            var accepted=new System.Collections.Generic.List<TransientBranchState>();
            foreach(var e in compiled.Elements)
            {
                double current=e.Kind==ElementKind.Inductor?.02:0;
                double energy=e.Kind==ElementKind.Inductor?.5*e.Primary.Typ*current*current:0;
                accepted.Add(new TransientBranchState(e.Owner,e.NetA,e.NetB,1,0,current,energy,e.Kind==ElementKind.Capacitor||e.Kind==ElementKind.Inductor,kind:e.Kind));
            }
            var publication=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=accepted};
            var endpoint=PassiveNetworkEndpointEvidence.Inspect(owner,value,compiled.TerminalBindings.Single(),compiled.Elements,publication);
            SelfTestHost.Check(endpoint.Branches.Count==4&&Math.Abs(endpoint.CurrentIntoA-.02)<1e-14&&endpoint.StoredEnergyJoules>0,"accepted native endpoint retains physical inductor current/storage without RMS substitution");
            SelfTestHost.Check(endpoint.Csv().Contains("time_s")&&endpoint.Describe().Contains("does not certify"),"native endpoint export discloses time and trajectory-evidence limits");
            var missing=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=accepted.Take(3).ToArray()};
            Reject(()=>PassiveNetworkEndpointEvidence.Inspect(owner,value,compiled.TerminalBindings.Single(),compiled.Elements,missing),"native accepted endpoint refuses partial physical branch inventories");
            var shifted=new TransientResult {Ok=true,Time=new[] {2.0},BranchStates=accepted};
            Reject(()=>PassiveNetworkEndpointEvidence.Inspect(owner,value,compiled.TerminalBindings.Single(),compiled.Elements,shifted),"native accepted endpoint refuses timestamp mismatch");
            var edited=new PartValue(ParameterSpec.Exact("R","ohm",2000,new Provenance(SourceKind.UserDefined,"Synthetic edited label")),passive:value.Passive,sourceDefinition:attached);
            values.Set(owner,edited);
            Reject(()=>PassiveNetwork.Compile(graph,new[] {new LabElement(owner,ElementKind.Resistor,a,b,edited.Primary)},values,25),"native compiler refuses nominal label scaling instead of silently ignoring edits");
            var shelf=new DiscreteSourceShelf(); shelf.Add(source);
            shelf.ReplaceReviewed(source,attached);
            Reject(()=>shelf.ReplaceReviewed(source,attached),"native shelf replacement refuses stale reviewed definition");
            SelfTestHost.Check(shelf.Find(source.Identity).Definition.Network!=null,"reviewed native topology replacement stays on exact session identity");
            var project=new LabProject();
            var template=PartLibrary.Find(new ComponentDefinitionId(attached.BaseDefinition));
            var component=project.Graph.AddComponent(owner,template.Definition,"R1");
            project.Graph.SetPins(component.Id,template.Pins); project.Values.Set(owner,value);
            var loaded=LabProject.FromJson(project.ToJson());
            PartValue restored=null;
            SelfTestHost.Check(loaded.Project!=null&&loaded.Project.Values.TryGet(owner,out restored)&&restored.SourceDefinition?.Network?.Json==network.Json,"native topology and exact receipts survive project persistence without extra physical pins");
        }
        private static void Reject(Action action,string message)
        {
            bool rejected=false;
            try { action(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,message);
        }
    }
}
