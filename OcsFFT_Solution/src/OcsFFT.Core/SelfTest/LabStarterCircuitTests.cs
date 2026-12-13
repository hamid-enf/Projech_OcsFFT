using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LabStarterCircuitTests
    {
        public static void Run()
        {
            foreach(var guide in LabStarterCircuits.All)
            {
                var starter=LabStarterProjectBuilder.Create(guide.Kind);
                var document=starter.Project;
                SelfTestHost.Check(document.Graph.ComponentCount>=1,"starter has explicit parts: "+guide.Kind);
                SelfTestHost.Check(document.BreadboardSeats.Count==2*document.Graph.ComponentCount,"starter seats every lead: "+guide.Kind);
                SelfTestHost.Check(document.Placements.Count==document.Graph.ComponentCount,"starter saves every placement: "+guide.Kind);
                var occupied=new HashSet<BreadboardContactLocation>();
                foreach(var seat in document.BreadboardSeats.Seats)
                    SelfTestHost.Check(occupied.Add(seat.Location),"starter pin holes unique: "+guide.Kind);
                foreach(var jumper in document.Breadboards.Jumpers)
                {
                    SelfTestHost.Check(occupied.Add(jumper.Start)&&occupied.Add(jumper.End),"starter jumper holes unique: "+guide.Kind);
                    SelfTestHost.Check(jumper.Resistance.Typ>0,"starter jumper is finite modeled connection, not ideal union");
                }
                foreach(var channel in document.DcSupply.Channels)
                {
                    if(channel.Positive.HasValue) SelfTestHost.Check(occupied.Add(channel.Positive.Value),"starter supply + hole unique");
                    if(channel.Negative.HasValue) SelfTestHost.Check(occupied.Add(channel.Negative.Value),"starter supply - hole unique");
                }
                foreach(var channel in document.Generator.Channels)
                {
                    if(channel.Positive.HasValue) SelfTestHost.Check(occupied.Add(channel.Positive.Value),"starter generator + hole unique");
                    if(channel.Negative.HasValue) SelfTestHost.Check(occupied.Add(channel.Negative.Value),"starter generator - hole unique");
                }
                foreach(var channel in document.Scope.Channels)
                {
                    if(channel.Tip.HasValue) SelfTestHost.Check(occupied.Add(channel.Tip.Value),"starter scope tip hole unique");
                    if(channel.Ground.HasValue) SelfTestHost.Check(occupied.Add(channel.Ground.Value),"starter scope return hole unique");
                }
                var report=BenchConnectionInspection.Inspect(document);
                SelfTestHost.Check(report.Errors==0&&report.Warnings==0,"starter connection inspection clear without solving: "+guide.Kind);
                var loaded=LabProject.FromJson(document.ToJson());
                SelfTestHost.Check(loaded.Ok,"starter roundtrip load: "+guide.Kind);
                if(!loaded.Ok) continue;
                SelfTestHost.Check(loaded.Project.ToJson()==document.ToJson(),"starter deterministic document roundtrip: "+guide.Kind);
                BuildReport build;
                var elements=CircuitBuilder.Build(document.Graph,document.Values,out build,298.15);
                SelfTestHost.Check(build.Defaulted.Count==0&&build.Skipped.Count==0,"starter retains explicit values and supported definitions");
                BreadboardPhysicalNetworkReport physical;
                elements.AddRange(BreadboardPhysicalNetworkBuilder.Build(document.Graph,document.BreadboardSeats,document.Breadboards,
                    out physical,document.DcSupply,document.Generator,document.Scope,25));
                string description;
                var referenced=BenchReference.Prepare(document.Graph,document.DcSupply,document.Generator,out description);
                GeneratorNetwork.AddElements(referenced,elements,document.Generator);
                BenchScopeNetwork.AddElements(referenced,elements,document.Scope);
                var compiled=PassiveNetwork.Compile(referenced,elements,document.Values,25);
                SelfTestHost.Check(compiled.Graph.Ground!=null&&compiled.Elements.Count>document.Graph.ComponentCount,
                    "starter reaches ordinary physical/passive compiler: "+guide.Kind);
                var bundle=BenchCheckBundle.Create(loaded.Project,report,starter,"unexecuted fixture context");
                SelfTestHost.Check(bundle.ContainsKey("current-bench.ocslab")&&bundle.ContainsKey("original-starter-wiring.txt"),"bundle separates current document from original wiring");
                SelfTestHost.Check(bundle.ContainsKey("inventory-parameters.csv")&&bundle["inventory-parameters.csv"].Contains("source_kind"),"bundle preserves parameter provenance inventory");
                SelfTestHost.Check(bundle["owner-observations.txt"].Contains("blanks mean unknown"),"bundle does not turn empty observations into pass");
                var independent=LabStarterProjectBuilder.Create(guide.Kind);
                independent.Project.Scope.Channel(1).Attach(true,null);
                SelfTestHost.Check(starter.Project.Scope.Channel(1).Tip.HasValue,"starter calls do not share mutable instrument state");
            }
            PresentationAttachments();
            ProbeModes();
            MissingReturn();
            OccupancyError();
            BypassedLoad();
        }
        private static void PresentationAttachments()
        {
            var project=LabStarterProjectBuilder.Create(LabStarterKind.Divider).Project;
            var inspection=BenchConnectionInspection.Inspect(project);
            var attachments=new Dictionary<string,string> { ["selected/publications.txt"]="original observation" };
            var bundle=BenchCheckBundle.Create(project,inspection,null,"fixture",attachments);
            attachments["selected/publications.txt"]="later mutation";
            SelfTestHost.Check(bundle["electrical-presentation/selected/publications.txt"]=="original observation","owner bundle pins detached presentation strings under explicit prefix");
            SelfTestHost.Check(bundle["README.txt"].Contains("not raw scope waveforms"),"combined owner bundle distinguishes display dots from raw scope waveforms");
            foreach(string unsafeName in new[]{"../escape.txt","/root.txt","nested/../escape.txt","a\\b.txt","a:b.txt","a//b.txt","a/./b.txt","bad\nname.txt"})
            {
                bool refused=false;
                try { BenchCheckBundle.Create(project,inspection,null,"fixture",new Dictionary<string,string> { [unsafeName]="text" }); }
                catch(ArgumentException) { refused=true; }
                SelfTestHost.Check(refused,"owner bundle refuses unsafe presentation artifact path");
            }
            var many=new Dictionary<string,string>();
            for(int i=0;i<65;i++) many.Add("artifact-"+i+".txt","fixture");
            bool bounded=false;
            try { BenchCheckBundle.Create(project,inspection,null,"fixture",many); }
            catch(ArgumentException) { bounded=true; }
            SelfTestHost.Check(bounded,"combined bundle presentation attachment inventory is bounded");
        }
        private static void ProbeModes()
        {
            var document=LabStarterProjectBuilder.Create(LabStarterKind.Divider).Project;
            foreach(string mode in new[]{"Ideal","Realistic","RealisticButExcluded"})
            {
                document.ProbeLoading=mode;
                var loaded=LabProject.FromJson(document.ToJson());
                SelfTestHost.Check(loaded.Ok&&loaded.Project.ProbeLoading==mode,"project preserves named legacy probe mode: "+mode);
            }
            document.ProbeLoading="Realistic";
            string original=document.ToJson();
            foreach(string unknown in new[]{"Unknown","1","realistic"})
            {
                string malformed=original.Replace("\"probeLoading\": \"Realistic\"","\"probeLoading\": \""+unknown+"\"");
                var refused=LabProject.FromJson(malformed);
                SelfTestHost.Check(!refused.Ok&&refused.Outcome==ProjectLoadOutcome.InvalidContent,
                    "unknown/numeric legacy probe mode does not silently become realistic: "+unknown);
            }
            document.ProbeLoading="Unknown";
            bool rejected=false;
            try { document.ToJson(); }
            catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"serializer refuses unknown legacy mode before writing a misleading file");
        }
        private static void MissingReturn()
        {
            var document=LabStarterProjectBuilder.Create(LabStarterKind.Divider).Project;
            document.Scope.ConfigureInputTopology(ScopeInputTopology.IsolatedPairs);
            document.Scope.Channel(1).Attach(false,null);
            var report=BenchConnectionInspection.Inspect(document);
            bool found=false;
            foreach(var finding in report.Findings) found|=finding.Detail.Contains("no return");
            SelfTestHost.Check(found&&report.Warnings>0,"inspection names missing isolated return without solving");
        }
        private static void OccupancyError()
        {
            var document=LabStarterProjectBuilder.Create(LabStarterKind.Divider).Project;
            document.Scope.Channel(2).Attach(true,document.Scope.Channel(1).Tip);
            var report=BenchConnectionInspection.Inspect(document);
            SelfTestHost.Check(report.Errors>0,"inspection rejects duplicate physical tip hole without inventing a clean report");
        }
        private static void BypassedLoad()
        {
            var starter=LabStarterProjectBuilder.Create(LabStarterKind.SupplyCurrentLimit);
            var document=starter.Project;
            var supply=document.DcSupply.Channel(1);
            // Reuse distinct free holes already on the input network: no
            // duplicate occupancy is needed to expose a near-short topology.
            var oldReturn=supply.Negative;
            var scopeTip=document.Scope.Channel(2).Tip;
            document.Scope.Channel(2).Attach(true,null);
            supply.Attach(false,scopeTip);
            var report=BenchConnectionInspection.Inspect(document);
            bool found=false;
            foreach(var finding in report.Findings) found|=finding.Detail.Contains("possible near-short");
            SelfTestHost.Check(found,"continuity inspector identifies source leads on the same strip/jumper region");
            supply.Attach(false,oldReturn);
            SelfTestHost.Check(report.ToText().Contains("not compilation"),"immutable report remains qualified after source document edit");
        }
    }
}
