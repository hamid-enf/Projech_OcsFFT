using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ProjectPhysicalBenchReadback
    {
        private static AssemblyComponent Infrastructure(ProjectPhysicalRun run)
        {
            return run?.Run.Document.Components.SingleOrDefault(c=>c.Id=="infrastructure"&&c.Infrastructure!=null)??throw new ArgumentException("No complete retained bench/copper infrastructure was compiled into this run.");
        }
        private static double Node(ProjectPhysicalRun run,AssemblyComponent component,int sample,NetId net)
        {
            var node=component.Infrastructure.Nodes.SingleOrDefault(n=>n.Origin==net.Value)??throw new ArgumentException("Actual instrument node is absent from the retained network: "+net);
            if(sample==0) return node.Pin==null?node.Initial:run.Run.Samples[0].NodeVolts[component.Node(node.Pin)];
            if(!run.Run.Samples[sample].Observations.TryGetValue(component.Id+"."+node.Id+".voltage",out var observation)) throw new ArgumentException("Accepted physical copper-node receipt is absent.");
            return observation.Value;
        }
        public static double Branch(ProjectPhysicalRun run,int sample,string origin,string key)
        {
            var component=Infrastructure(run);
            if(sample<1||sample>=run.Samples.Count) throw new ArgumentException("A real accepted infrastructure interval is required; initial conditions have no branch-current/readback receipt.");
            var branch=component.Infrastructure.Branches.SingleOrDefault(b=>b.Origin==origin)??throw new ArgumentException("No actual infrastructure branch with this original identity: "+origin);
            return run.Run.Samples[sample].Observations[component.Id+"."+branch.Id+"."+key].Value;
        }
        public static ScopeFrame Scope(LabProject project,ProjectPhysicalRun run,bool latest=true)
        {
            if(project==null||run==null||!run.Matches(project)) throw new ArgumentException("Matching immutable main project/run required for physical scope acquisition.");
            if(run.Samples.Count<2) throw new ArgumentException("Physical scope needs accepted intervals, not only initial prescribed potentials.");
            var scope=project.Scope;
            if(!scope.HasTips||!scope.HasRequiredReturns) return new ScopeFrame("NO PHYSICAL RETURN: every attached scope input must retain its actual shared/isolated return.");
            var component=Infrastructure(run);
            var time=run.Samples.Select(s=>s.Seconds).ToArray();
            var retained=new TransientResult {Ok=true,Time=time,ReceiverInputTopology=scope.InputTopology,MaximumStepSeconds=run.Run.MaximumStep};
            foreach(var channel in scope.Channels.Where(c=>c.Tip.HasValue&&c.Settings.Enabled))
            {
                var values=new double[time.Length];
                var positive=BenchScopeNetwork.Input(scope,channel);
                var negative=BenchScopeNetwork.Return(scope,channel);
                for(int i=0;i<values.Length;i++) values[i]=Node(run,component,i,positive)-Node(run,component,i,negative);
                retained.ReceiverSettingsByChannel.Add(channel.Number,channel.Settings);
                retained.ReceiverVoltageByChannel.Add(channel.Number,ScopeReceiver.Process(channel.Settings,time,values));
            }
            var frame=BenchScopeAcquisition.FromTransient(scope,retained,latest);
            if(!frame.Ok) return frame;
            return new ScopeFrame((run.IsComplete?"COMPLETE MAIN PHYSICAL · ":"MAIN PHYSICAL ACCEPTED PREFIX · ")+frame.Status,frame.Time,frame.Traces,frame.Triggered,frame.IsStatic,
                frame.ChannelSettings.ToDictionary(p=>p.Key,p=>p.Value),frame.Acquisition,frame.TriggerAbsoluteSeconds,frame.InputTopology,
                integrationStepSeconds:frame.IntegrationStepSeconds,triggerCrossing:frame.TriggerCrossing,maximumIntegrationStepSeconds:run.Run.MaximumStep);
        }
        public static void Supply(LabProject project,ProjectPhysicalRun run,DcPowerSupply destination)
        {
            if(project==null||run==null||destination==null||!run.Matches(project)||run.Samples.Count<2) throw new ArgumentException("Matching accepted physical history required for bench supply readback.");
            var component=Infrastructure(run);
            int index=run.Samples.Count-1;
            foreach(var channel in destination.Channels)
            {
                var source=project.DcSupply.Channel(channel.Number);
                if(!source.Connected)
                {
                    channel.HasReadback=false;
                    channel.Mode=DcSupplyMode.Disconnected;
                    continue;
                }
                string origin="$supply."+channel.Number;
                channel.MeasuredVoltage=Branch(run,index,origin,"voltage");
                channel.MeasuredCurrent=Branch(run,index,origin,"delivered")-channel.MeasuredVoltage/1e12;
                var branch=component.Infrastructure.Branches.Single(b=>b.Origin==origin);
                double trip=run.Run.Samples[index].NextMemory.Get(component.Id+"."+branch.Id+".trip",(int)source.Trip);
                channel.Trip=(DcSupplyTrip)(int)trip;
                int mode=(int)Branch(run,index,origin,"mode");
                channel.Mode=trip!=0?DcSupplyMode.Tripped:mode==1?DcSupplyMode.CV:mode==2?DcSupplyMode.CC:mode==3?DcSupplyMode.ReverseBlocked:DcSupplyMode.Off;
                channel.HasReadback=true;
            }
        }
        public static string Describe(ProjectPhysicalRun run)
        {
            var part=Infrastructure(run);
            var text=new StringBuilder("Retained physical infrastructure — actual independent branch inventory\n");
            text.AppendLine(part.Infrastructure.Description);
            text.AppendLine("Derived solver aliases below do not represent extra authored main components or manufacturer data. Reference and net names come from the immutable original project.");
            foreach(var node in part.Infrastructure.Nodes)
                text.Append(node.Id).Append(" → ").Append(node.Origin).Append(node.Pin==null?" [internal copper/bench state]":" [actual main-net interface "+node.Pin+"]").AppendLine();
            foreach(var branch in part.Infrastructure.Branches)
                text.Append(branch.Id).Append(" → ").Append(branch.Origin).Append(" | ").Append(branch.Kind).Append(" | selected ").Append(N(branch.Value)).Append(" | original interval ").Append(N(branch.OriginalMinimum)).Append("..").Append(N(branch.OriginalMaximum)).Append(" | ").AppendLine(branch.Evidence);
            text.AppendLine("Supply trips are accepted-endpoint decisions for the NEXT interval. Voltages/currents shown at the decision endpoint describe the preceding interval, not a post-trip re-solve. No arc, destructive fault or reverse-polarity clamp law is fabricated.");
            text.AppendLine("Scope receiver replay uses the complete retained accepted history and the existing filter/noise/ADC/trigger pipeline; it does not back-inject receiver noise into the electrical network.");
            return text.ToString();
        }
        public static string Csv(ProjectPhysicalRun run)
        {
            var part=Infrastructure(run);
            var text=new StringBuilder("# Derived physical branch receipts; initial branch currents absent; never manufacturer qualification\n");
            text.AppendLine("time_s,interval_start_s,derived_branch,original_physical_owner,kind,positive_node_origin,negative_node_origin,voltage_V,into_positive_current_A,terminal_power_W");
            var nodes=part.Infrastructure.Nodes.ToDictionary(n=>n.Id,n=>n.Origin,StringComparer.Ordinal);
            for(int i=1;i<run.Samples.Count;i++)
                foreach(var branch in part.Infrastructure.Branches)
                {
                    var observations=run.Run.Samples[i].Observations;
                    string prefix=part.Id+"."+branch.Id+".";
                    text.Append(N(run.Samples[i].Seconds)).Append(',').Append(N(run.Samples[i-1].Seconds)).Append(',').Append(Q(branch.Id)).Append(',').Append(Q(branch.Origin)).Append(',').Append(branch.Kind).Append(',')
                        .Append(Q(nodes[branch.Positive])).Append(',').Append(Q(nodes[branch.Negative])).Append(',').Append(N(observations[prefix+"voltage"].Value)).Append(',')
                        .Append(N(observations[prefix+"current"].Value)).Append(',').Append(N(observations[prefix+"terminal-power"].Value)).AppendLine();
                }
            return text.ToString();
        }
        public static string NodesCsv(ProjectPhysicalRun run)
        {
            var part=Infrastructure(run);
            var text=new StringBuilder("time_s,derived_node,original_node_origin,main_interface,voltage_V\n");
            for(int i=0;i<run.Samples.Count;i++)
                foreach(var node in part.Infrastructure.Nodes)
                    text.Append(N(run.Samples[i].Seconds)).Append(',').Append(Q(node.Id)).Append(',').Append(Q(node.Origin)).Append(',').Append(Q(node.Pin??"")).Append(',')
                        .Append(N(Node(run,part,i,new NetId(node.Origin)))).AppendLine();
            return text.ToString();
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
