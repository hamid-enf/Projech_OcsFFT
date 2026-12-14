using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalBranchReceipt
    {
        public string Component { get; }
        public string Branch { get; }
        public string Origin { get; }
        public InfrastructureBranchKind Kind { get; }
        public double Start { get; }
        public double End { get; }
        public double Voltage { get; }
        public double Current { get; }
        public double Power { get; }
        public double Work { get; }
        public double? StoredBefore { get; }
        public double? StoredAfter { get; }
        public double? MethodDefect { get; }
        public double? DissipatedWork { get; }
        public double? SourceWork { get; }
        public double? RegulatorExport { get; }
        public double? MutualExchangeWork { get; }
        public double IdentityResidual { get; }
        public PhysicalBranchReceipt(AssemblyComponent component,InfrastructureBranch branch,
            PhysicalAssemblySnapshot before,PhysicalAssemblySnapshot after)
        {
            Component=component.Id;
            Branch=branch.Id;
            Origin=branch.Origin;
            Kind=branch.Kind;
            Start=before.Seconds;
            End=after.Seconds;
            if(!double.IsFinite(Start)||!double.IsFinite(End)||End<=Start)
                throw new ArgumentException("Strict accepted interval required for infrastructure receipt.");
            string prefix=component.Id+"."+branch.Id+".";
            double Read(string key)
            {
                if(!after.Observations.TryGetValue(prefix+key,out var observation)||!double.IsFinite(observation.Value))
                    throw new ArgumentException("Missing/nonfinite accepted infrastructure receipt: "+prefix+key);
                return observation.Value;
            }
            Voltage=Read("voltage");
            Current=Read("current");
            Power=Read("terminal-power");
            Work=Power*(End-Start);
            if(branch.JunctionLaw?.Dynamics!=null||branch.JunctionLaw?.Optics!=null)
            {
                StoredAfter=Read("stored");
                StoredBefore=branch.JunctionLaw.Dynamics==null?0:Read("storage-before");
                MethodDefect=Read("method-defect");
                DissipatedWork=Read("joule")*(End-Start);
                SourceWork=Read("optical-source-work-rate")*(End-Start);
                IdentityResidual=Work+SourceWork.Value-DissipatedWork.Value-(StoredAfter.Value-StoredBefore.Value)-MethodDefect.Value;
            }
            else if(branch.Kind==InfrastructureBranchKind.Capacitance||branch.Kind==InfrastructureBranchKind.Inductance)
            {
                StoredAfter=Read("stored");
                MethodDefect=Read("method-defect");
                if(before.Observations.TryGetValue(prefix+"stored",out var previous))
                    StoredBefore=previous.Value;
                else if(branch.Kind==InfrastructureBranchKind.Inductance)
                    StoredBefore=0;
                else
                {
                    double v=InitialVoltage(component,branch.Positive,before)-InitialVoltage(component,branch.Negative,before);
                    StoredBefore=branch.StorageLaw==null?.5*branch.Value*v*v:branch.StorageLaw.Energy(branch.Value,v);
                }
                if(component.Infrastructure.MutualFields.Any(field=>field.Windings.Contains(branch.Id)))
                    MutualExchangeWork=Read("mutual-exchange-work");
                IdentityResidual=Work-(StoredAfter.Value-StoredBefore.Value)-MethodDefect.Value-MutualExchangeWork.GetValueOrDefault();
            }
            else
            {
                DissipatedWork=Read("joule")*(End-Start);
                if(branch.Kind==InfrastructureBranchKind.Generator||branch.Kind==InfrastructureBranchKind.Supply)
                    SourceWork=Read("source-work-rate")*(End-Start);
                if(branch.Kind==InfrastructureBranchKind.Supply)
                    RegulatorExport=Read("regulator-export")*(End-Start);
                IdentityResidual=Work+SourceWork.GetValueOrDefault()-DissipatedWork.Value-RegulatorExport.GetValueOrDefault();
            }
            foreach(double value in new[] {Work,IdentityResidual,StoredBefore.GetValueOrDefault(),StoredAfter.GetValueOrDefault(),MethodDefect.GetValueOrDefault(),DissipatedWork.GetValueOrDefault(),SourceWork.GetValueOrDefault(),RegulatorExport.GetValueOrDefault(),MutualExchangeWork.GetValueOrDefault()})
                if(!double.IsFinite(value)) throw new ArgumentException("Infrastructure receipt exceeds finite arithmetic support.");
        }
        private static double InitialVoltage(AssemblyComponent component,string nodeId,PhysicalAssemblySnapshot sample)
        {
            var node=component.Infrastructure.Nodes.Single(n=>n.Id==nodeId);
            return node.Pin==null?node.Initial:sample.NodeVolts[component.Node(node.Pin)];
        }
    }
    public sealed class PhysicalCopperReceipt
    {
        public string Component { get; }
        public string Node { get; }
        public string Origin { get; }
        public string InterfacePin { get; }
        public double Seconds { get; }
        public double Voltage { get; }
        public double BranchCurrentSum { get; }
        public double? IntoNetworkCurrent { get; }
        public double Residual { get; }
        public PhysicalCopperReceipt(AssemblyComponent component,InfrastructureNode node,PhysicalAssemblySnapshot sample)
        {
            Component=component.Id;
            Node=node.Id;
            Origin=node.Origin;
            InterfacePin=node.Pin;
            Seconds=sample.Seconds;
            if(!sample.Observations.TryGetValue(component.Id+"."+node.Id+".voltage",out var volts))
                throw new ArgumentException("Accepted copper voltage receipt is missing.");
            Voltage=volts.Value;
            double sum=0;
            foreach(var branch in component.Infrastructure.Branches)
            {
                if(branch.Positive==node.Id) sum+=Current(sample,component,branch);
                if(branch.Negative==node.Id) sum-=Current(sample,component,branch);
            }
            BranchCurrentSum=sum;
            if(node.Pin!=null)
            {
                string key=component.Id+":"+node.Pin;
                if(!sample.TerminalCurrents.TryGetValue(key,out double current))
                    throw new ArgumentException("Accepted infrastructure interface current is missing: "+key);
                IntoNetworkCurrent=current;
                Residual=sum-current;
            }
            else Residual=sum;
            if(!double.IsFinite(Residual)||!double.IsFinite(Voltage))
                throw new ArgumentException("Nonfinite accepted copper receipt.");
        }
        private static double Current(PhysicalAssemblySnapshot sample,AssemblyComponent component,InfrastructureBranch branch)
        {
            string key=component.Id+"."+branch.Id+".current";
            if(!sample.Observations.TryGetValue(key,out var observation))
                throw new ArgumentException("Accepted attributed branch current is missing: "+key);
            return observation.Value;
        }
    }
    public sealed class PhysicalBranchSummary
    {
        public string Component { get; }
        public string Branch { get; }
        public string Origin { get; }
        public int Intervals { get; }
        public double Seconds { get; }
        public double Charge { get; }
        public double Work { get; }
        public double MinimumVoltage { get; }
        public double MaximumVoltage { get; }
        public double MinimumCurrent { get; }
        public double MaximumCurrent { get; }
        public double RmsVoltage { get; }
        public double RmsCurrent { get; }
        public double PeakPower { get; }
        public double DissipatedWork { get; }
        public double SourceWork { get; }
        public double MethodDefect { get; }
        public double RegulatorExport { get; }
        public double MutualExchangeWork { get; }
        public double StorageChange { get; }
        public double IdentityResidual { get; }
        public double MaximumIntervalResidual { get; }
        internal PhysicalBranchSummary(IReadOnlyList<PhysicalBranchReceipt> rows)
        {
            if(rows==null||rows.Count==0) throw new ArgumentException("Accepted branch intervals required.");
            var first=rows[0];
            Component=first.Component;
            Branch=first.Branch;
            Origin=first.Origin;
            double charge=0,work=0,v2=0,i2=0,loss=0,source=0,defect=0,regulator=0,storage=0,residual=0;
            double minV=double.PositiveInfinity,maxV=double.NegativeInfinity,minI=double.PositiveInfinity,maxI=double.NegativeInfinity,peak=0,worst=0;
            double previous=first.Start;
            double exchange=0;
            foreach(var row in rows)
            {
                if(row.Component!=Component||row.Branch!=Branch||row.Start!=previous)
                    throw new ArgumentException("Summary cannot join different branches or disjoint accepted intervals.");
                double step=row.End-row.Start;
                previous=row.End;
                charge+=step*row.Current;
                work+=row.Work;
                v2+=step*row.Voltage*row.Voltage;
                i2+=step*row.Current*row.Current;
                loss+=row.DissipatedWork.GetValueOrDefault();
                source+=row.SourceWork.GetValueOrDefault();
                defect+=row.MethodDefect.GetValueOrDefault();
                regulator+=row.RegulatorExport.GetValueOrDefault();
                exchange+=row.MutualExchangeWork.GetValueOrDefault();
                storage+=row.StoredAfter.GetValueOrDefault()-row.StoredBefore.GetValueOrDefault();
                residual+=row.IdentityResidual;
                worst=Math.Max(worst,Math.Abs(row.IdentityResidual));
                minV=Math.Min(minV,row.Voltage);
                maxV=Math.Max(maxV,row.Voltage);
                minI=Math.Min(minI,row.Current);
                maxI=Math.Max(maxI,row.Current);
                peak=Math.Max(peak,Math.Abs(row.Power));
            }
            Intervals=rows.Count;
            Seconds=rows.Last().End-first.Start;
            Charge=charge;
            Work=work;
            RmsVoltage=Math.Sqrt(v2/Seconds);
            RmsCurrent=Math.Sqrt(i2/Seconds);
            MinimumVoltage=minV;
            MaximumVoltage=maxV;
            MinimumCurrent=minI;
            MaximumCurrent=maxI;
            PeakPower=peak;
            DissipatedWork=loss;
            SourceWork=source;
            MethodDefect=defect;
            RegulatorExport=regulator;
            MutualExchangeWork=exchange;
            StorageChange=storage;
            IdentityResidual=residual;
            MaximumIntervalResidual=worst;
        }
    }
    public static class PhysicalInfrastructureReceipts
    {
        private static AssemblyComponent[] Components(ProjectPhysicalRun run)
        {
            if(run==null||run.Samples.Count<2)
                throw new ArgumentException("Accepted physical history is required; prescribed initials have no interval work/current receipt.");
            var parts=run.Run.Document.Components.Where(c=>c.Infrastructure!=null).ToArray();
            if(parts.Length==0) throw new ArgumentException("No finite attributed infrastructure or linear passive equivalent in this actual solve.");
            return parts;
        }
        public static IEnumerable<PhysicalBranchReceipt> Branches(ProjectPhysicalRun run)
        {
            var parts=Components(run);
            for(int index=1;index<run.Samples.Count;index++)
                foreach(var component in parts)
                    foreach(var branch in component.Infrastructure.Branches)
                        yield return new PhysicalBranchReceipt(component,branch,run.Run.Samples[index-1],run.Run.Samples[index]);
        }
        public static IEnumerable<PhysicalCopperReceipt> Nodes(ProjectPhysicalRun run)
        {
            var parts=Components(run);
            for(int index=1;index<run.Samples.Count;index++)
                foreach(var component in parts)
                    foreach(var node in component.Infrastructure.Nodes)
                        yield return new PhysicalCopperReceipt(component,node,run.Run.Samples[index]);
        }
        public static IReadOnlyList<PhysicalBranchSummary> Summaries(ProjectPhysicalRun run)
        {
            Components(run);
            // Process one branch at a time rather than retaining a second full
            // interval-by-branch matrix beside the already bounded trajectory.
            var summaries=new List<PhysicalBranchSummary>();
            foreach(var component in run.Run.Document.Components.Where(c=>c.Infrastructure!=null))
                foreach(var branch in component.Infrastructure.Branches)
                {
                    var rows=new List<PhysicalBranchReceipt>();
                    for(int index=1;index<run.Samples.Count;index++)
                        rows.Add(new PhysicalBranchReceipt(component,branch,run.Run.Samples[index-1],run.Run.Samples[index]));
                    summaries.Add(new PhysicalBranchSummary(rows));
                }
            return summaries.AsReadOnly();
        }
        public static string Describe(ProjectPhysicalRun run)
        {
            var text=new StringBuilder();
            text.AppendLine(run.IsComplete?"COMPLETE retained infrastructure record":"ACCEPTED PREFIX ONLY; finite record incomplete");
            text.AppendLine("Independent attributed R/C/L, bench regulator and generator interval receipts. Positive current enters each branch's positive endpoint. Work uses backward-Euler accepted endpoint quadrature, not exact continuous-time energy.");
            foreach(var summary in Summaries(run))
            {
                text.Append(summary.Component).Append('/').Append(summary.Branch).Append(" → ").AppendLine(summary.Origin);
                text.Append("  ").Append(summary.Intervals).Append(" intervals / ").Append(N(summary.Seconds)).AppendLine(" s");
                text.Append("  V min/max/RMS ").Append(N(summary.MinimumVoltage)).Append('/').Append(N(summary.MaximumVoltage)).Append('/').AppendLine(N(summary.RmsVoltage));
                text.Append("  A min/max/RMS ").Append(N(summary.MinimumCurrent)).Append('/').Append(N(summary.MaximumCurrent)).Append('/').AppendLine(N(summary.RmsCurrent));
                text.Append("  terminal work ").Append(N(summary.Work)).Append(" J; source work ").Append(N(summary.SourceWork)).Append(" J; loss ").Append(N(summary.DissipatedWork)).AppendLine(" J");
                text.Append("  storage change ").Append(N(summary.StorageChange)).Append(" J; BE defect ").Append(N(summary.MethodDefect)).Append(" J; regulator export ").Append(N(summary.RegulatorExport)).AppendLine(" J");
                if(summary.MutualExchangeWork!=0) text.Append("  signed inter-winding field exchange ").Append(N(summary.MutualExchangeWork)).AppendLine(" J; not dissipation or an external source; cancels only across the complete reciprocal field");
                text.Append("  identity residual ").Append(N(summary.IdentityResidual)).Append(" J; largest interval ").Append(N(summary.MaximumIntervalResidual)).AppendLine(" J");
            }
            double worst=0;
            PhysicalCopperReceipt location=null;
            foreach(var receipt in Nodes(run))
                if(location==null||Math.Abs(receipt.Residual)>worst)
                {
                    worst=Math.Abs(receipt.Residual);
                    location=receipt;
                }
            text.Append("Maximum independently reconstructed internal/interface KCL residual: ").Append(N(worst)).AppendLine(" A");
            if(location!=null) text.Append(location.Component).Append('/').Append(location.Node).Append(" → ").Append(location.Origin).Append(" at ").Append(N(location.Seconds)).AppendLine(" s");
            text.AppendLine("These are represented-law identities, not numerical convergence certificates, thermal ratings, destructive fault validation, hardware calibration or manufacturer qualification. Opposite signed residuals can cancel; inspect worst interval and per-node exports as well as totals.");
            return text.ToString();
        }
        public static void WriteBranches(ProjectPhysicalRun run,TextWriter writer)
        {
            if(writer==null) throw new ArgumentNullException(nameof(writer));
            Header(run,writer);
            writer.WriteLine("component,branch,origin,kind,start_s,end_s,voltage_V,into_positive_A,power_W,work_J,stored_before_J,stored_after_J,BE_defect_J,dissipated_J,source_work_J,regulator_export_J,identity_residual_J,mutual_exchange_J");
            foreach(var r in Branches(run))
            {
                writer.Write(Q(r.Component));
                writer.Write(',');
                writer.Write(Q(r.Branch));
                writer.Write(',');
                writer.Write(Q(r.Origin));
                writer.Write(',');
                writer.Write(r.Kind);
                foreach(double? value in new double?[] {r.Start,r.End,r.Voltage,r.Current,r.Power,r.Work,r.StoredBefore,r.StoredAfter,r.MethodDefect,r.DissipatedWork,r.SourceWork,r.RegulatorExport,r.IdentityResidual,r.MutualExchangeWork})
                {
                    writer.Write(',');
                    if(value.HasValue) writer.Write(N(value.Value));
                }
                writer.WriteLine();
            }
        }
        public static void WriteNodes(ProjectPhysicalRun run,TextWriter writer)
        {
            if(writer==null) throw new ArgumentNullException(nameof(writer));
            Header(run,writer);
            writer.WriteLine("time_s,component,node,origin,interface_pin,voltage_V,branch_current_sum_A,into_network_current_A,KCL_residual_A");
            foreach(var r in Nodes(run))
                writer.WriteLine(string.Join(",",N(r.Seconds),Q(r.Component),Q(r.Node),Q(r.Origin),Q(r.InterfacePin??""),N(r.Voltage),N(r.BranchCurrentSum),r.IntoNetworkCurrent.HasValue?N(r.IntoNetworkCurrent.Value):"",N(r.Residual)));
        }
        public static void WriteSummaries(ProjectPhysicalRun run,TextWriter writer)
        {
            if(writer==null) throw new ArgumentNullException(nameof(writer));
            Header(run,writer);
            writer.WriteLine("component,branch,origin,intervals,duration_s,charge_C,work_J,min_V,max_V,RMS_V,min_A,max_A,RMS_A,peak_abs_W,dissipated_J,source_J,storage_change_J,BE_defect_J,regulator_export_J,residual_J,max_interval_residual_J,mutual_exchange_J");
            foreach(var r in Summaries(run))
                writer.WriteLine(string.Join(",",Q(r.Component),Q(r.Branch),Q(r.Origin),r.Intervals.ToString(CultureInfo.InvariantCulture),N(r.Seconds),N(r.Charge),N(r.Work),N(r.MinimumVoltage),N(r.MaximumVoltage),N(r.RmsVoltage),N(r.MinimumCurrent),N(r.MaximumCurrent),N(r.RmsCurrent),N(r.PeakPower),N(r.DissipatedWork),N(r.SourceWork),N(r.StorageChange),N(r.MethodDefect),N(r.RegulatorExport),N(r.IdentityResidual),N(r.MaximumIntervalResidual),N(r.MutualExchangeWork)));
        }
        private static void Header(ProjectPhysicalRun run,TextWriter writer)
        {
            Components(run);
            writer.WriteLine(run.IsComplete?"# COMPLETE retained physical history":"# ACCEPTED PREFIX ONLY; not complete");
            writer.WriteLine("# MAIN SHA-256: "+run.DocumentFingerprint);
            writer.WriteLine("# No interpolation of current/work across rejected trials; initials have no interval receipt.");
            writer.WriteLine("# Blank means not applicable, never zero or an inferred manufacturer specification.");
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
