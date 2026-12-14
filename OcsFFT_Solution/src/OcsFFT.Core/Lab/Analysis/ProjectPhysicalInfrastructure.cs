using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ProjectPhysicalInfrastructure
    {
        public static readonly ComponentInstanceId Owner=new ComponentInstanceId("$physical.infrastructure");
        public AssemblyInfrastructure Model { get; }
        public IReadOnlyDictionary<string,NetId> Interfaces { get; }
        public string Report { get; }
        private ProjectPhysicalInfrastructure(AssemblyInfrastructure model,Dictionary<string,NetId> interfaces,string report)
        {
            Model=model;
            Interfaces=new System.Collections.ObjectModel.ReadOnlyDictionary<string,NetId>(interfaces);
            Report=report;
        }
        private static CircuitGraph GraphCopy(CircuitGraph source)
        {
            var graph=new CircuitGraph();
            graph.CopySolverReferencePolicy(source);
            foreach(var component in source.Components)
            {
                graph.AddComponent(component.Id,component.Definition,component.Reference);
                graph.SetPins(component.Id,component.Pins);
            }
            foreach(var node in source.Nets) graph.AddNet(node.Id,node.IsGround);
            foreach(var node in source.Nets)
                foreach(var pin in node.Pins) graph.Connect(pin,node.Id);
            return graph;
        }
        public static bool Needed(LabProject project)
        {
            return project.BreadboardSeats.Count>0||project.Breadboards.Jumpers.Count>0
                ||project.DcSupply.Channels.Any(c=>c.Positive.HasValue||c.Negative.HasValue)||project.Generator.HasTips||project.Scope.HasTips;
        }
        public static ProjectPhysicalInfrastructure Compile(LabProject project,NetId reference)
        {
            if(project.Graph.Component(Owner)!=null) throw new ArgumentException("Reserved derived-infrastructure identity collides with an actual main component.");
            foreach(var problem in project.BreadboardSeats.Validate(project.Graph,project.Placements,project.Breadboards,project.Values,project.PhysicalParts))
                if(problem.Severity=="error") throw new ArgumentException(problem.Object+": "+problem.Detail);
            var graph=GraphCopy(project.Graph);
            if(graph.Ground==null) graph.Net(reference).IsGround=true;
            var main=new HashSet<NetId>(project.Graph.Nets.Select(n=>n.Id));
            foreach(var node in main)
                if(node.Value.StartsWith("$pbb.",StringComparison.Ordinal)) throw new ArgumentException("Authoritative main graph contains a reserved derived copper identity; reopen a clean main project rather than persisting compiled nodes.");
            var passive=BreadboardPhysicalNetworkBuilder.Build(graph,project.BreadboardSeats,project.Breadboards,out var boardReport,project.DcSupply,project.Generator,project.Scope,project.AmbientCelsius);
            if(boardReport.RejectedSeats!=0) throw new ArgumentException("Physical copper compiler rejected "+boardReport.RejectedSeats+" seat(s); no partial board network may be used.");
            if(project.Scope.HasTips&&!project.Scope.HasRequiredReturns) throw new ArgumentException("Attached scope needs its actual shared return or each isolated pair's own return. No invisible common is added.");
            BenchScopeNetwork.AddElements(graph,passive,project.Scope);
            var branches=new List<InfrastructureBranch>();
            var nodeAliases=new Dictionary<NetId,string>();
            string Node(NetId id)
            {
                if(id.IsEmpty) throw new ArgumentException("Infrastructure branch has no declared physical node.");
                if(!nodeAliases.TryGetValue(id,out string alias))
                {
                    alias="j"+nodeAliases.Count.ToString(CultureInfo.InvariantCulture);
                    nodeAliases.Add(id,alias);
                }
                return alias;
            }
            Node(reference);
            int serial=0;
            string Id() => "branch"+(++serial).ToString(CultureInfo.InvariantCulture);
            void Passive(LabElement element)
            {
                if(element.RequiredStorageLaw!=null||element.Magnetic!=null||element.PinCarrier!=null||element.Source!=null||element.SeriesResistance!=null)
                    throw new ArgumentException("A board/load branch carries an unadapted extra constitutive law: "+element.Owner);
                var p=element.Primary??throw new ArgumentException("Missing physical interconnect coefficient.");
                if(!p.IsExact&&!project.PhysicalSettings.UseNominalInfrastructure) throw new ArgumentException("Infrastructure coefficient "+element.Owner+" has an interval. Explicitly select nominal infrastructure analysis, or enter an exact attributed profile; no typical value is silently substituted.");
                var kind=element.Kind switch {
                    ElementKind.Resistor=>InfrastructureBranchKind.Resistance,
                    ElementKind.Capacitor=>InfrastructureBranchKind.Capacitance,
                    ElementKind.Inductor=>InfrastructureBranchKind.Inductance,
                    _=>throw new ArgumentException("Unsupported source/device returned by passive copper/load compiler.")
                };
                string evidence=p.Provenance.Reference+" | "+p.Provenance.PageOrFigure+" | "+p.Provenance.Revision;
                branches.Add(new InfrastructureBranch(Id(),element.Owner.Value,kind,Node(element.NetA),Node(element.NetB),p.Typ,evidence,p.Provenance.Source,originalMinimum:p.Min,originalMaximum:p.Max,evidenceUncertaintyPercent:p.Provenance.UncertaintyPct));
            }
            foreach(var element in passive) Passive(element);
            var assumption=new Provenance(SourceKind.UserDefined,"Explicit fixed bench contact/bond/output modeling assumptions; not measurements or manufacturer calibration");
            void Scalar(string origin,InfrastructureBranchKind kind,NetId a,NetId b,double value,string evidence)
            {
                branches.Add(new InfrastructureBranch(Id(),origin,kind,Node(a),Node(b),value,evidence,assumption.Source,originalMinimum:value,originalMaximum:value));
            }
            foreach(var channel in project.DcSupply.Channels)
            {
                var settings=channel.Settings;
                var p=DcSupplyNetwork.Terminal(channel.Number,true);
                var n=DcSupplyNetwork.Terminal(channel.Number,false);
                string origin="$supply."+channel.Number;
                if(settings.BondNegativeToGround&&channel.Negative.HasValue) Scalar(origin+".bond",InfrastructureBranchKind.Resistance,n,reference,.001,"Explicit supply negative bond with retained legacy estimated 1 milliohm impedance");
                if(!channel.Connected) continue;
                branches.Add(new InfrastructureBranch(Id(),origin,InfrastructureBranchKind.Supply,Node(p),Node(n),0,"Retained single-quadrant finite-output CV/CC settings; 1 Tohm off/reverse leakage; trip at accepted endpoint affects NEXT interval",SourceKind.UserDefined,InfrastructureSupply.From(channel)));
                if(settings.OutputCapacitanceFarads>0) Scalar(origin+".cout",InfrastructureBranchKind.Capacitance,p,n,settings.OutputCapacitanceFarads,"Explicit retained supply output capacitor setting");
            }
            foreach(var channel in project.Generator.Channels)
            {
                var settings=channel.Settings;
                var p=GeneratorNetwork.Terminal(channel.Number,true);
                var n=GeneratorNetwork.Terminal(channel.Number,false);
                string origin="$generator."+channel.Number;
                if(settings.BondNegative&&channel.Negative.HasValue) Scalar(origin+".bond",InfrastructureBranchKind.Resistance,n,reference,.001,"Explicit generator negative bond with retained legacy estimated 1 milliohm impedance");
                if(!channel.Connected) continue;
                branches.Add(new InfrastructureBranch(Id(),origin,InfrastructureBranchKind.Generator,Node(p),Node(n),0,"Retained mathematical waveform, finite output R, seeded noise and disabled 1 Mohm output law; not vendor bandwidth",SourceKind.UserDefined,generator:settings));
                if(settings.OutputCapacitanceFarads>0) Scalar(origin+".cout",InfrastructureBranchKind.Capacitance,p,n,settings.OutputCapacitanceFarads,"Explicit retained generator output capacitor setting");
                if(project.Scope.HasTips&&settings.Enabled&&settings.MaximumFrequencyHz>100000) throw new ArgumentException("Attached legacy scope front-end equivalent is only declared through 100 kHz; higher-frequency mixed operation needs a qualified front end.");
            }
            var interfaces=new Dictionary<string,NetId>(StringComparer.Ordinal);
            var nodes=new List<InfrastructureNode>();
            foreach(var pair in nodeAliases)
            {
                string pin=null;
                double initial=0;
                if(main.Contains(pair.Key))
                {
                    pin="NET"+interfaces.Count.ToString(CultureInfo.InvariantCulture);
                    interfaces.Add(pin,pair.Key);
                    initial=project.PhysicalSettings.Initial(pair.Key);
                }
                nodes.Add(new InfrastructureNode(pair.Value,pair.Key.Value,pin,initial));
            }
            var context=new StringBuilder(boardReport.Summary());
            context.AppendLine();
            context.AppendLine("This is a DERIVED multiport physical interconnect, not a newly placed main component. Main pin nets remain separate from per-hole copper; finite contacts, lead R, strip R/L and coupling C are stamped without ideal net merges.");
            context.AppendLine(project.PhysicalSettings.UseNominalInfrastructure?"Explicit nominal-infrastructure analysis selected. Original scalar bounds and provenance remain in the derived branch ledger; this is not uncertainty propagation or manufacturer qualification.":"Exact retained infrastructure scalar analysis only; uncertain input intervals are refused.");
            context.AppendLine("Internal copper/input/output capacitor nodes initialize explicitly at zero volts; ideal series inductors initialize at zero current. These are construction initial conditions, not a solved operating point.");
            return new ProjectPhysicalInfrastructure(new AssemblyInfrastructure(nodes,branches,context.ToString()),interfaces,context.ToString());
        }
        public AssemblyComponent Bind(Func<NetId,string> node)
        {
            return new AssemblyComponent("infrastructure",null,null,.1,.001,.001,.001,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),Interfaces.Select(p=>new KeyValuePair<string,string>(p.Key,node(p.Value))),infrastructure:Model);
        }
    }
}
