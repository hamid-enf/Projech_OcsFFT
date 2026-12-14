using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalPassiveThermalInterval
    {
        public string Branch { get; }
        public string Origin { get; }
        public double Start { get; }
        public double End { get; }
        public double Kelvin { get; }
        public double PreviousKelvin { get; }
        public double Resistance { get; }
        public double JouleWork { get; }
        public double AmbientWork { get; }
        public double StorageChange { get; }
        public double Residual { get; }
        public double DomainHeadroom { get; }
        public PhysicalPassiveThermalInterval(AssemblyComponent component,InfrastructureBranch branch,PhysicalAssemblySnapshot before,PhysicalAssemblySnapshot after)
        {
            var law=branch?.ThermalLaw??throw new ArgumentException("Actual heated primary resistor branch required.");
            if(component?.Infrastructure==null||!component.Infrastructure.Branches.Contains(branch)||!after.HasIntervalReceipt||after.Seconds<=before.Seconds)
                throw new ArgumentException("Matching retained infrastructure and one accepted thermal interval required.");
            double Read(PhysicalAssemblySnapshot sample,string key)
            {
                if(!sample.Observations.TryGetValue(component.Id+"."+branch.Id+"."+key,out var quantity)) throw new ArgumentException("Missing actual accepted thermal receipt: "+key);
                return quantity.Value;
            }
            Branch=branch.Id;
            Origin=branch.Origin;
            Start=before.Seconds;
            End=after.Seconds;
            Kelvin=Read(after,"temperature");
            PreviousKelvin=before.HasIntervalReceipt?Read(before,"temperature"):law.InitialKelvin;
            Resistance=Read(after,"resistance");
            JouleWork=Read(after,"joule")*(End-Start);
            AmbientWork=Read(after,"thermal-ambient")*(End-Start);
            StorageChange=law.ThermalCapacity.Selected*(Kelvin-PreviousKelvin);
            Residual=JouleWork-AmbientWork-StorageChange;
            DomainHeadroom=law.CeilingKelvin-Kelvin;
        }
    }
    public sealed class PhysicalPassiveBranchPoint
    {
        public InfrastructureBranch Branch { get; }
        public double Voltage { get; }
        public double? Current { get; }
        public double? Power { get; }
        public double? StoredEnergy { get; }
        public double? DifferentialStorage { get; }
        public double? Kelvin { get; }
        public double? Resistance { get; }
        public double? DomainHeadroom { get; }
        internal PhysicalPassiveBranchPoint(AssemblyComponent component,InfrastructureBranch branch,PhysicalAssemblySnapshot sample)
        {
            Branch=branch;
            double Node(string id)
            {
                var n=component.Infrastructure.Nodes.Single(n=>n.Id==id);
                return sample.HasIntervalReceipt?sample.Observations[component.Id+"."+id+".voltage"].Value:n.Pin==null?n.Initial:sample.NodeVolts[component.Node(n.Pin)];
            }
            Voltage=Node(branch.Positive)-Node(branch.Negative);
            if(!sample.HasIntervalReceipt)
            {
                if(branch.ThermalLaw!=null)
                {
                    Kelvin=branch.ThermalLaw.InitialKelvin;
                    Resistance=branch.ThermalLaw.Resistance(Kelvin.Value);
                    DomainHeadroom=branch.ThermalLaw.CeilingKelvin-Kelvin;
                }
                if(branch.Kind==InfrastructureBranchKind.Capacitance)
                    StoredEnergy=branch.StorageLaw==null?.5*branch.Value*Voltage*Voltage:branch.StorageLaw.Energy(branch.Value,Voltage);
                else if(branch.Kind==InfrastructureBranchKind.Inductance) StoredEnergy=0;
                return;
            }
            string prefix=component.Id+"."+branch.Id+".";
            Func<string,double?> read=key=>sample.Observations.TryGetValue(prefix+key,out var q)?q.Value:null;
            Current=read("current");
            Power=read("terminal-power");
            StoredEnergy=read("stored");
            DifferentialStorage=read("differential");
            Kelvin=read("temperature");
            Resistance=read("resistance");
            if(Kelvin.HasValue) DomainHeadroom=branch.ThermalLaw.CeilingKelvin-Kelvin.Value;
            else if(branch.StorageLaw!=null)
            {
                double state=branch.Kind==InfrastructureBranchKind.Capacitance?Voltage:Current??throw new ArgumentException("Actual accepted inductor current required.");
                DomainHeadroom=branch.StorageLaw.MaximumState.Selected-Math.Abs(state);
            }
        }
    }
    public sealed class PhysicalPassiveOperatingPoint
    {
        public ComponentInstanceId MainId { get; }
        public string SolverId { get; }
        public double Seconds { get; }
        public bool HasInterval { get; }
        public IReadOnlyList<PhysicalPassiveBranchPoint> Branches { get; }
        public double? MaximumKelvin { get; }
        public double FieldEnergy { get; }
        public double? AbsorbedPower { get; }
        public string Fingerprint { get; }
        private PhysicalPassiveOperatingPoint(LabProject project,ProjectPhysicalRun run,ComponentInstanceId id,int index)
        {
            if(project==null||run==null||!run.Matches(project)||index<0||index>=run.Samples.Count)
                throw new ArgumentException("Matching immutable main document and exact accepted sample index required.");
            if(!project.Values.TryGet(id,out var value)||value.Passive==null)
                throw new ArgumentException("Select an actual legacy passive, not a package-equivalent replacement.");
            var component=run.Run.Document.Components.Single(c=>c.Id==run.ComponentKey(id));
            if(component.Infrastructure==null) throw new ArgumentException("This passive is an ideal primitive; no internal physical network exists to inspect.");
            var sample=run.Run.Samples[index];
            MainId=id;
            SolverId=component.Id;
            Seconds=sample.Seconds;
            HasInterval=sample.HasIntervalReceipt;
            Fingerprint=run.DocumentFingerprint;
            Branches=Array.AsReadOnly(component.Infrastructure.Branches.Select(b=>new PhysicalPassiveBranchPoint(component,b,sample)).ToArray());
            var heated=Branches.Where(b=>b.Kelvin.HasValue).Select(b=>b.Kelvin.Value).ToArray();
            MaximumKelvin=heated.Length==0?null:heated.Max();
            FieldEnergy=Branches.Sum(b=>b.StoredEnergy.GetValueOrDefault());
            if(HasInterval) AbsorbedPower=Branches.Sum(b=>b.Power.GetValueOrDefault());
        }
        public static PhysicalPassiveOperatingPoint At(LabProject project,ProjectPhysicalRun run,ComponentInstanceId id,int index)
        {
            return new PhysicalPassiveOperatingPoint(project,run,id,index);
        }
        public string Describe()
        {
            var text=new StringBuilder(MainId+" | "+SolverId+" | "+N(Seconds)+" s\n");
            text.AppendLine(HasInterval?"Exact accepted endpoint; currents/work describe preceding interval":"Prescribed initial state only; no fictitious initial branch current");
            text.Append("Field energy: ").Append(N(FieldEnergy)).AppendLine(" J");
            if(MaximumKelvin.HasValue) text.Append("Heated primary: ").Append(N(MaximumKelvin.Value)).Append(" K / ").Append(N(MaximumKelvin.Value-273.15)).AppendLine(" degC");
            foreach(var point in Branches)
            {
                text.Append(point.Branch.Id).Append(" → ").Append(point.Branch.Origin).Append(" | ").AppendLine(point.Branch.Kind.ToString());
                text.Append("  ").Append(N(point.Voltage)).Append(" V | ").Append(point.Current.HasValue?N(point.Current.Value)+" A":"initial current absent").AppendLine();
                if(point.Kelvin.HasValue) text.Append("  ").Append(N(point.Kelvin.Value)).Append(" K | R(T) ").Append(N(point.Resistance.Value)).AppendLine(" ohm");
                if(point.StoredEnergy.HasValue) text.Append("  stored ").Append(N(point.StoredEnergy.Value)).AppendLine(" J");
                if(point.DifferentialStorage.HasValue) text.Append("  differential ").Append(N(point.DifferentialStorage.Value)).AppendLine(point.Branch.Kind==InfrastructureBranchKind.Capacitance?" F":" H");
                if(point.DomainHeadroom.HasValue) text.Append("  represented-domain headroom ").Append(N(point.DomainHeadroom.Value)).AppendLine(" (branch's K/V/A state unit; not a manufacturer rating)");
            }
            text.AppendLine("Each state comes from the same actual shared-network solve. A colored body is a visualization of retained temperature, not optical pyrometry, radiation, microscopic field reconstruction or hardware qualification.");
            return text.ToString();
        }
        public static IEnumerable<PhysicalPassiveThermalInterval> ThermalHistory(ProjectPhysicalRun run,ComponentInstanceId id)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var component=run.Run.Document.Components.Single(c=>c.Id==run.ComponentKey(id));
            if(component.Infrastructure==null) throw new ArgumentException("Actual retained passive network required.");
            for(int index=1;index<run.Samples.Count;index++)
                foreach(var branch in component.Infrastructure.Branches.Where(b=>b.ThermalLaw!=null))
                    yield return new PhysicalPassiveThermalInterval(component,branch,run.Run.Samples[index-1],run.Run.Samples[index]);
        }
        public static string ThermalSummary(ProjectPhysicalRun run,ComponentInstanceId id)
        {
            var rows=ThermalHistory(run,id).ToArray();
            if(rows.Length==0) return "No actual self-heated primary resistor in this retained passive network. No artificial thermal state is inferred from the body material.";
            var text=new StringBuilder("Actual primary resistor thermal bookkeeping\n");
            text.AppendLine(run.IsComplete?"Complete finite record":"Accepted prefix only");
            foreach(var group in rows.GroupBy(r=>r.Branch))
            {
                text.Append(group.Key).Append(" → ").AppendLine(group.First().Origin);
                text.Append("Peak temperature: ").Append(N(group.Max(r=>r.Kelvin))).AppendLine(" K");
                text.Append("Joule heat: ").Append(N(group.Sum(r=>r.JouleWork))).AppendLine(" J");
                text.Append("Ambient exchange: ").Append(N(group.Sum(r=>r.AmbientWork))).AppendLine(" J");
                text.Append("Thermal storage change: ").Append(N(group.Sum(r=>r.StorageChange))).AppendLine(" J");
                text.Append("Net identity residual: ").Append(N(group.Sum(r=>r.Residual))).AppendLine(" J");
                text.Append("Largest interval residual: ").Append(N(group.Max(r=>Math.Abs(r.Residual)))).AppendLine(" J");
                text.Append("Smallest model-domain headroom: ").Append(N(group.Min(r=>r.DomainHeadroom))).AppendLine(" K");
            }
            text.AppendLine("Only the primary resistor's explicitly retained thermal mass is represented. ESR, lead and leakage losses remain electrical heat receipts and are not silently assigned to this mass. No shared-board heating, radiation, aging, damage or manufacturer rating is inferred.");
            return text.ToString();
        }
        public static void WriteThermalHistory(ProjectPhysicalRun run,ComponentInstanceId id,TextWriter writer)
        {
            if(writer==null) throw new ArgumentNullException(nameof(writer));
            writer.WriteLine("# "+(run.IsComplete?"COMPLETE finite record":"ACCEPTED PREFIX ONLY"));
            writer.WriteLine("component,branch,origin,start_s,end_s,previous_K,temperature_K,resistance_ohm,Joule_J,ambient_J,thermal_storage_change_J,residual_J,domain_headroom_K");
            foreach(var r in ThermalHistory(run,id))
                writer.WriteLine(string.Join(",",Q(id.Value),Q(r.Branch),Q(r.Origin),N(r.Start),N(r.End),N(r.PreviousKelvin),N(r.Kelvin),N(r.Resistance),N(r.JouleWork),N(r.AmbientWork),N(r.StorageChange),N(r.Residual),N(r.DomainHeadroom)));
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
