using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum BenchVisualTargetKind { Component, Jumper, InstrumentLead }

    public sealed class BenchElectricalVisualItem
    {
        public string Id { get; }
        public BenchVisualTargetKind TargetKind { get; }
        public string Orientation { get; }
        public double? VoltageVolts { get; }
        public double? CurrentAmps { get; }
        public int CurrentDirection { get { return CurrentAmps.HasValue?Math.Sign(CurrentAmps.Value):0; } }
        public int VoltagePolarity { get { return VoltageVolts.HasValue?Math.Sign(VoltageVolts.Value):0; } }
        public double VoltageLevel { get; }
        public double CurrentLevel { get; }
        public string Qualification { get; }
        internal BenchElectricalVisualItem(string id,BenchVisualTargetKind kind,string orientation,
            double? volts,double? amps,double voltageReference,double currentReference,string qualification)
        {
            Id=id;
            TargetKind=kind;
            Orientation=orientation;
            VoltageVolts=Finite(volts);
            CurrentAmps=Finite(amps);
            VoltageLevel=Level(VoltageVolts,voltageReference);
            CurrentLevel=Level(CurrentAmps,currentReference);
            Qualification=qualification;
        }
        private static double? Finite(double? value)
        {
            return value.HasValue&&double.IsFinite(value.Value)?value:null;
        }
        private static double Level(double? value,double reference)
        {
            if(!value.HasValue) return 0;
            double magnitude=Math.Abs(value.Value);
            // Bounded, overflow-resistant visual compression; not a unit
            // conversion, threshold of significance or calibrated brightness.
            return magnitude>reference?1/(1+reference/magnitude):(magnitude/reference)/(1+magnitude/reference);
        }
    }

    /// <summary>Original accepted endpoint only. No interpolation, extrapolated
    /// samples, wall-clock animation phase or particle-velocity claim.</summary>
    public sealed class BenchElectricalVisualFrame
    {
        public const int MaximumItems=256;
        public double PhysicalSeconds { get; }
        public bool IsStaticOperatingPoint { get; }
        public double? AcceptedPhysicalSeconds { get { return IsStaticOperatingPoint?(double?)null:PhysicalSeconds; } }
        public string ClockLabel { get { return IsStaticOperatingPoint?"DC operating point · no physical timestamp":"accepted t="+N(PhysicalSeconds)+" s"; } }
        public double SymbolicPeriodSeconds { get; }
        public double Phase { get; }
        public double VoltageReferenceVolts { get; }
        public double CurrentReferenceAmps { get; }
        public IReadOnlyList<BenchElectricalVisualItem> Items { get; }
        public int MissingItems { get; }
        public int OmittedByLimit { get; }
        public bool LastAcceptedBeforeFault { get; }
        public int UndeterminedCurrentItems { get; }
        public int KnownZeroCurrentItems { get; }
        public int ForwardCurrentItems { get; }
        public int ReverseCurrentItems { get; }
        public int UnavailableVoltageItems { get; }
        public int KnownZeroVoltageItems { get; }
        public int PositiveVoltageItems { get; }
        public int NegativeVoltageItems { get; }
        public string Summary { get; }
        private BenchElectricalVisualFrame(double time,double period,double voltageReference,double currentReference,
            List<BenchElectricalVisualItem> items,int missing,int omitted,bool fault,bool staticPoint=false)
        {
            PhysicalSeconds=time;
            IsStaticOperatingPoint=staticPoint;
            SymbolicPeriodSeconds=period;
            VoltageReferenceVolts=voltageReference;
            CurrentReferenceAmps=currentReference;
            Phase=staticPoint?0:(time%period)/period;
            Items=Array.AsReadOnly(items.ToArray());
            MissingItems=missing;
            OmittedByLimit=omitted;
            LastAcceptedBeforeFault=fault;
            int unknownCurrent=0,zeroCurrent=0,forward=0,reverse=0;
            int unknownVoltage=0,zeroVoltage=0,positive=0,negative=0;
            foreach(var item in items)
            {
                if(!item.CurrentAmps.HasValue) unknownCurrent++;
                else if(item.CurrentDirection==0) zeroCurrent++;
                else if(item.CurrentDirection>0) forward++;
                else reverse++;
                if(!item.VoltageVolts.HasValue) unknownVoltage++;
                else if(item.VoltagePolarity==0) zeroVoltage++;
                else if(item.VoltagePolarity>0) positive++;
                else negative++;
            }
            UndeterminedCurrentItems=unknownCurrent;
            KnownZeroCurrentItems=zeroCurrent;
            ForwardCurrentItems=forward;
            ReverseCurrentItems=reverse;
            UnavailableVoltageItems=unknownVoltage;
            KnownZeroVoltageItems=zeroVoltage;
            PositiveVoltageItems=positive;
            NegativeVoltageItems=negative;
            Summary=ClockLabel+" · "+items.Count+" electrical overlays · "+missing+" unavailable · "+omitted+" omitted by bound"
                +(fault?" · last accepted before fault":"")
                +". V is terminal A−B; arrows show signed conventional current A→B, not electrons or propagation. "
                +(staticPoint?"Static directions only; no fabricated animation clock.":"Phase advances one visual cycle per accepted simulation second — locked to the accepted clock, never to the display window; motion, not waveform reconstruction.");
        }
        internal static BenchElectricalVisualFrame StaticOperatingPoint(List<BenchElectricalVisualItem> items,int missing,int omitted,
            double voltageReference,double currentReference)
        {
            if(items==null||items.Count>MaximumItems||missing<0||omitted<0) throw new ArgumentException("Invalid static electrical inventory.");
            if(!double.IsFinite(voltageReference)||voltageReference<=0||!double.IsFinite(currentReference)||currentReference<=0)
                throw new ArgumentException("Static electrical graphics references must be finite and positive.");
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in items)
                if(item==null||!keys.Add(item.TargetKind+":"+item.Id)) throw new ArgumentException("Duplicated or null static visual item.");
            return new BenchElectricalVisualFrame(0,1,voltageReference,currentReference,items,missing,omitted,false,true);
        }
        public static BenchElectricalVisualFrame Create(TransientResult run,CircuitGraph graph,BreadboardWorkspace boards,
            ValueMap values,IReadOnlyList<PassiveTerminalBinding> passive,DcPowerSupply supply,SignalGenerator generator,BenchOscilloscope scope,
            double period,double voltageReference,double currentReference)
        {
            if(run==null||graph==null||boards==null||values==null) throw new ArgumentNullException();
            foreach(double value in new[]{period,voltageReference,currentReference})
                if(!double.IsFinite(value)||value<=0) throw new ArgumentException("Electrical visual period and magnitude references must be finite and positive.");
            if(run.Time==null||run.Time.Length==0||run.InstantaneousBalance==null)
                throw new ArgumentException("Electrical overlays need an accepted endpoint and branch inventory.");
            double time=run.Time[run.Time.Length-1];
            if(!double.IsFinite(time)||time<0||run.InstantaneousBalance.PhysicalSeconds!=time)
                throw new ArgumentException("Electrical overlay inventory and accepted clock do not match.");
            if(run.BranchStates==null) throw new ArgumentException("Accepted electrical branch inventory is missing.");
            var states=new Dictionary<ComponentInstanceId,TransientBranchState>();
            foreach(var state in run.BranchStates)
            {
                if(state==null||state.PhysicalSeconds!=time||!states.TryAdd(state.Owner,state))
                    throw new ArgumentException("Electrical overlay branch inventory is stale, duplicated or null.");
            }
            if(states.Count!=run.InstantaneousBalance.BranchCount)
                throw new ArgumentException("Electrical overlay branch count differs from accepted balance.");
            var bindings=new Dictionary<ComponentInstanceId,PassiveTerminalBinding>();
            if(passive!=null) foreach(var binding in passive)
            {
                if(binding==null||!bindings.TryAdd(binding.Owner,binding))
                    throw new ArgumentException("Duplicated or null passive terminal binding.");
            }
            var items=new List<BenchElectricalVisualItem>();
            int missing=0,omitted=0;
            var components=new List<ComponentInstance>(graph.Components);
            components.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id.Value,b.Id.Value));
            foreach(var part in components)
            {
                var template=PartLibrary.Find(part.Definition);
                if(template==null||part.Pins.Count!=2) continue;
                if(items.Count>=MaximumItems) { omitted++; continue; }
                if(!states.TryGetValue(part.Id,out var state)) { missing++; continue; }
                NetId a=graph.NetOf(PinId.Of(part.Id,part.Pins[0].Name));
                NetId b=graph.NetOf(PinId.Of(part.Id,part.Pins[1].Name));
                if(state.TerminalA!=a||state.TerminalB!=b) { missing++; continue; }
                double? current=state.IsCurrentDetermined?state.CurrentAtoBAmps:(double?)null;
                string qualification="Direct accepted branch; no averaging or display interpolation.";
                if(bindings.TryGetValue(part.Id,out var binding))
                {
                    if(binding.TerminalA!=a||binding.TerminalB!=b) { missing++; continue; }
                    current=binding.CurrentIntoA(states);
                    qualification="Terminal voltage readout; input current sums compiler-owned physical primitives at A, excluding the zero-current voltage readout. Not merely the main R/C/L current.";
                    var terminalB=binding.CurrentIntoB(states);
                    var residual=binding.TerminalCurrentResidual(states);
                    qualification+=" Current entering B="+(terminalB.HasValue?N(terminalB.Value)+" A":"undetermined")
                        +"; terminal current A+B diagnostic="+(residual.HasValue?N(residual.Value)+" A":"unavailable")
                        +". This residual is not a visual acceptance tolerance or integrated-energy certificate.";
                }
                else if(values.TryGet(part.Id,out var partValue)&&((partValue.Passive!=null&&!partValue.Passive.Ideal)||partValue.Junction?.Depletion!=null||partValue.Junction?.Diffusion!=null))
                {
                    current=null;
                    qualification="Composite terminal binding unavailable; a main-storage or conduction-only branch is NOT a complete terminal-current measurement.";
                }
                items.Add(new BenchElectricalVisualItem(part.Id.Value,BenchVisualTargetKind.Component,
                    part.Pins[0].Name+" → "+part.Pins[1].Name,state.VoltageAminusB,current,voltageReference,currentReference,qualification));
            }
            foreach(var jumper in boards.Jumpers)
            {
                if(items.Count>=MaximumItems) { omitted++; continue; }
                var owner=new ComponentInstanceId("$pbb.jumper."+jumper.Id);
                if(!states.TryGetValue(owner,out var state)) { missing++; continue; }
                double? volts=state.VoltageAminusB;
                double? current=state.IsCurrentDetermined?state.CurrentAtoBAmps:(double?)null;
                if(jumper.Conductor!=null&&jumper.Conductor.Inductance.Typ>0)
                {
                    if(states.TryGetValue(new ComponentInstanceId(owner.Value+".L"),out var inductance)
                        &&inductance.TerminalA==state.TerminalB)
                        volts=double.IsFinite(state.VoltageAminusB+inductance.VoltageAminusB)?state.VoltageAminusB+inductance.VoltageAminusB:(double?)null;
                    else volts=null;
                }
                items.Add(new BenchElectricalVisualItem(jumper.Id,BenchVisualTargetKind.Jumper,"start → end",volts,current,
                    voltageReference,currentReference,"Accepted conductor R plus optional series L voltage; endpoint contact drops excluded. No instrument-lead or strip current is invented."));
            }
            void Lead(string identity,NetId terminal,bool attached)
            {
                if(!attached) return;
                if(items.Count>=MaximumItems) { omitted++; return; }
                if(!states.TryGetValue(BreadboardPhysicalNetworkBuilder.InstrumentLeadOwner(terminal),out var lead)
                    ||lead.TerminalA!=terminal) { missing++; return; }
                items.Add(new BenchElectricalVisualItem(identity,BenchVisualTargetKind.InstrumentLead,"instrument → breadboard endpoint",
                    lead.VoltageAminusB,lead.IsCurrentDetermined?lead.CurrentAtoBAmps:(double?)null,voltageReference,currentReference,
                    "Accepted finite lead-resistance drop, NOT signal voltage to earth. Signed current includes the solved load/return topology even with a disabled display or output. Board contact drop excluded; no distributed cable field/velocity law."));
            }
            if(supply!=null) foreach(var channel in supply.Channels)
            {
                Lead("$supply:"+channel.Number+":p",DcSupplyNetwork.Terminal(channel.Number,true),channel.Positive.HasValue);
                Lead("$supply:"+channel.Number+":n",DcSupplyNetwork.Terminal(channel.Number,false),channel.Negative.HasValue);
            }
            if(generator!=null) foreach(var channel in generator.Channels)
            {
                Lead("$generator:"+channel.Number+":p",GeneratorNetwork.Terminal(channel.Number,true),channel.Positive.HasValue);
                Lead("$generator:"+channel.Number+":n",GeneratorNetwork.Terminal(channel.Number,false),channel.Negative.HasValue);
            }
            if(scope!=null) foreach(var channel in scope.Channels)
            {
                Lead("$scope:"+channel.Number+":p",BenchScopeNetwork.Terminal(channel.Number,true),channel.Tip.HasValue);
                Lead("$scope:"+channel.Number+":g",BenchScopeNetwork.Terminal(channel.Number,false),channel.Ground.HasValue);
            }
            return new BenchElectricalVisualFrame(time,period,voltageReference,currentReference,items,missing,omitted,!run.Ok);
        }
        public string ToText()
        {
            var text=new StringBuilder(Summary);
            text.AppendLine();
            text.Append("Current item inventory: forward ").Append(ForwardCurrentItems).Append(" / reverse ").Append(ReverseCurrentItems)
                .Append(" / known zero ").Append(KnownZeroCurrentItems).Append(" / undetermined ").AppendLine(UndeterminedCurrentItems.ToString(CultureInfo.InvariantCulture));
            text.Append("Voltage item inventory: positive ").Append(PositiveVoltageItems).Append(" / negative ").Append(NegativeVoltageItems)
                .Append(" / known zero ").Append(KnownZeroVoltageItems).Append(" / unavailable ").AppendLine(UnavailableVoltageItems.ToString(CultureInfo.InvariantCulture));
            if(IsStaticOperatingPoint) text.AppendLine("Static DC result: no acquisition time, symbolic period or temporal interpolation.");
            else text.Append("Visual cycle period: ").Append(N(SymbolicPeriodSeconds)).AppendLine(" accepted s per cycle; locked to the accepted clock, never to the display window; no wall-clock advancement.");
            text.Append("Visual magnitude references: ").Append(N(VoltageReferenceVolts)).Append(" V / ").Append(N(CurrentReferenceAmps)).AppendLine(" A; level=|value|/(reference+|value|). Geometry, not calibrated brightness/speed.");
            foreach(var item in Items)
            {
                text.Append(item.TargetKind).Append(' ').Append(item.Id).Append(" [").Append(item.Orientation).Append("] V=")
                    .Append(item.VoltageVolts.HasValue?N(item.VoltageVolts.Value):"unavailable").Append(" V; I=")
                    .Append(item.CurrentAmps.HasValue?N(item.CurrentAmps.Value):"undetermined").AppendLine(" A");
                text.AppendLine(item.Qualification);
            }
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G9",CultureInfo.InvariantCulture); }
    }
}
