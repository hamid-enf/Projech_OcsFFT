using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Portable schedule row with a topology witness. It is not a
    /// serialized executable delegate, netlist or complete circuit project.</summary>
    public sealed class TransientScheduleEntry
    {
        public string Id { get; }
        public double TimeSeconds { get; }
        public ComponentInstanceId Owner { get; }
        public ElementKind Kind { get; }
        public NetId TerminalA { get; }
        public NetId TerminalB { get; }
        public double Value { get; }
        public string Unit { get; }
        public double? SeriesResistanceOhms { get; }
        public string Description { get; }
        public string Label { get { return TransientScheduleReport.EntryLabel(this); } }

        public TransientScheduleEntry(string id,double timeSeconds,ComponentInstanceId owner,ElementKind kind,
            NetId terminalA,NetId terminalB,double value,double? seriesResistanceOhms,string description="")
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>160||owner.IsEmpty||terminalA.IsEmpty||terminalB.IsEmpty)
                throw new ArgumentException("Schedule rows need bounded IDs and existing nonempty owner/terminal identities.");
            if(!double.IsFinite(timeSeconds)||timeSeconds<0||!double.IsFinite(value))
                throw new ArgumentException("Schedule row time and value must be finite; time cannot be negative.");
            if(kind!=ElementKind.Resistor&&kind!=ElementKind.VoltageSource&&kind!=ElementKind.CurrentSource)
                throw new ArgumentException("A schedule row may describe only a resistor or independent source law.");
            if(kind==ElementKind.Resistor&&value<=0)
                throw new ArgumentException("Finite switch resistance must be strictly positive.");
            if(seriesResistanceOhms.HasValue&&(!double.IsFinite(seriesResistanceOhms.Value)||seriesResistanceOhms.Value<=0))
                throw new ArgumentException("Source series resistance must be finite and positive when present.");
            if(description!=null&&description.Length>4096) throw new ArgumentException("Event description exceeds its text budget.");
            Id=id;
            TimeSeconds=timeSeconds;
            Owner=owner;
            Kind=kind;
            TerminalA=terminalA;
            TerminalB=terminalB;
            Value=value;
            Unit=kind==ElementKind.Resistor?"ohm":kind==ElementKind.VoltageSource?"V":"A";
            SeriesResistanceOhms=seriesResistanceOhms;
            Description=description??"";
        }

        public static TransientScheduleEntry FromChange(TransientScheduledChange change)
        {
            if(change==null) throw new ArgumentNullException(nameof(change));
            var replacement=change.Replacement();
            double value=change.Kind==ElementKind.Resistor?replacement.Primary.Typ:replacement.Source.Typ;
            return new TransientScheduleEntry(change.Id,change.TimeSeconds,change.Owner,change.Kind,
                replacement.NetA,replacement.NetB,value,replacement.SeriesResistance?.Typ,change.Description);
        }

        public TransientScheduledChange Bind(TransientScheduleTarget target)
        {
            if(target==null||target.Owner!=Owner||target.Kind!=Kind||target.TerminalA!=TerminalA||target.TerminalB!=TerminalB
                ||target.SeriesResistanceOhms!=SeriesResistanceOhms)
                throw new ArgumentException("Event "+Id+" does not match the compiled owner, ordered terminals, kind or source impedance.");
            return target.CreateChange(Id,TimeSeconds,Value,Description);
        }
    }
}
