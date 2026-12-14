using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalFamilyMemorySnapshot
    {
        public string Component { get; }
        public double Seconds { get; }
        public IReadOnlyDictionary<string,double> CommittedValues { get; }
        public bool HasDigitalIc { get; }
        public int? RegisterCode { get; }
        public bool? DigitalPowered { get; }
        public bool? DigitalShutdown { get; }
        public bool IsInitial { get; }
        public int? CapturedBits { get; }
        public int? CommittedCommands { get; }
        public double? LastLogicSeconds { get; }
        public PhysicalFamilyMemorySnapshot(PhysicalAssemblyRun run,string componentId,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Existing actual accepted physical endpoint required.");
            var component=run.Document.Components.Single(c=>c.Id==componentId);
            var sample=run.Samples[index];
            string prefix=componentId+".";
            var values=sample.NextMemory.Copy();
            var owned=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var value in values)
            {
                if(!value.Key.StartsWith(prefix,StringComparison.Ordinal)) continue;
                // Longest actual owner wins: component a.b must not leak its
                // committed state into a report for component a.
                var owner=run.Document.Components.Where(c=>value.Key.StartsWith(c.Id+".",StringComparison.Ordinal)).OrderByDescending(c=>c.Id.Length).FirstOrDefault();
                if(owner?.Id!=componentId) continue;
                if(!double.IsFinite(value.Value)) throw new ArgumentException("Committed physical memory must remain finite.");
                owned.Add(value.Key.Substring(prefix.Length),value.Value);
            }
            var digital=sample.NextMemory.Digital(componentId);
            if(component.Analog?.DigitalPot!=null&&digital==null&&!sample.HasIntervalReceipt)
            {
                // Initial IC defaults belong to its original explicit power-on
                // construction, but no sampled powered state is fabricated.
                HasDigitalIc=true;
                RegisterCode=component.Analog.DigitalPot.PowerOnCode;
            }
            else if(digital!=null)
            {
                HasDigitalIc=true;
                RegisterCode=digital.Code;
                DigitalPowered=digital.Pins==null?null:digital.Powered;
                DigitalShutdown=digital.Pins==null?null:digital.Shutdown;
                CapturedBits=digital.CapturedBits;
                CommittedCommands=digital.CommittedCommands;
                LastLogicSeconds=digital.Pins?.Seconds;
            }
            else if(component.Analog?.DigitalPot!=null)
                throw new ArgumentException("Actual digital-pot accepted memory is missing; no default register is substituted after an accepted step.");
            Component=componentId;
            Seconds=sample.Seconds;
            IsInitial=!sample.HasIntervalReceipt;
            CommittedValues=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(owned);
        }
        public string Describe()
        {
            var text=new StringBuilder("COMMITTED HYBRID / PROTOCOL MEMORY\n");
            text.Append(Component).Append(" | t=").Append(N(Seconds)).AppendLine(" s");
            text.AppendLine(IsInitial?"Explicit initialization only, not a committed electrical interval.":"Memory after this accepted endpoint; failed Newton trials cannot write this snapshot.");
            foreach(var entry in CommittedValues.OrderBy(p=>p.Key,StringComparer.Ordinal))
                text.Append(entry.Key).Append(" = ").AppendLine(N(entry.Value));
            if(HasDigitalIc)
            {
                text.Append("Independent digital IC register code: ").Append(RegisterCode).AppendLine();
                text.Append("Actual sampled powered state: ").Append(DigitalPowered.HasValue?DigitalPowered.Value.ToString():"unavailable before first accepted logic sample").AppendLine();
                if(CapturedBits.HasValue) text.Append("Actual partially captured frame bits: ").Append(CapturedBits.Value).AppendLine();
                if(CommittedCommands.HasValue) text.Append("Actual accepted completed commands: ").Append(CommittedCommands.Value).AppendLine();
                if(LastLogicSeconds.HasValue) text.Append("Last actual logic sampling time: ").Append(N(LastLogicSeconds.Value)).AppendLine(" s");
                text.Append("Actual sampled shutdown state: ").Append(DigitalShutdown.HasValue?DigitalShutdown.Value.ToString():"unavailable before first accepted logic sample").AppendLine();
            }
            if(CommittedValues.Count==0&&!HasDigitalIc) text.AppendLine("This construction has no retained discrete memory at this endpoint; continuous solved states are reported separately.");
            text.AppendLine("Discrete codes/flags are model memory, not temperatures, relay forces, current measurements or automatically localized event times. Pause retains this memory; resetting the trajectory discards it explicitly.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,time_s,inventory,key,value,status\n");
            foreach(var entry in CommittedValues.OrderBy(p=>p.Key,StringComparer.Ordinal)) Row(text,"committed-hybrid",entry.Key,N(entry.Value));
            if(HasDigitalIc)
            {
                Row(text,"digital-frame","captured_bits",CapturedBits?.ToString(CultureInfo.InvariantCulture)??"");
                Row(text,"digital-frame","committed_commands",CommittedCommands?.ToString(CultureInfo.InvariantCulture)??"");
                Row(text,"digital-frame","last_logic_s",LastLogicSeconds.HasValue?N(LastLogicSeconds.Value):"");
                Row(text,"digital-register","code",RegisterCode?.ToString(CultureInfo.InvariantCulture)??"");
                Row(text,"digital-powered","powered",DigitalPowered.HasValue?DigitalPowered.Value.ToString():"");
                Row(text,"digital-shutdown","shutdown",DigitalShutdown.HasValue?DigitalShutdown.Value.ToString():"");
            }
            return text.ToString();
        }
        private void Row(StringBuilder text,string inventory,string key,string value)
        {
            text.Append(Q(Component)).Append(',').Append(N(Seconds)).Append(',').Append(Q(inventory)).Append(',').Append(Q(key)).Append(',').Append(Q(value)).Append(',').Append(IsInitial?"explicit-initialization":"committed-after-accepted-step").AppendLine();
        }
        private static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
