using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpPinSnapshot
    {
        public string Pin { get; }
        public string Node { get; }
        public double RelativeVolts { get; }
        public double? IntoDeviceAmps { get; }
        public double? TerminalPower { get; }
        public double WorldX { get; }
        public double WorldY { get; }
        public double WorldZ { get; }
        internal PumpPinSnapshot(string pin,string node,double volts,double? amps,double x,double y,double z)
        {
            Pin=pin;
            Node=node;
            RelativeVolts=volts;
            IntoDeviceAmps=amps;
            TerminalPower=amps.HasValue?volts*amps.Value:null;
            WorldX=x;
            WorldY=y;
            WorldZ=z;
        }
    }
    public sealed class ChargePumpSnapshot
    {
        public string Component { get; }
        public double Seconds { get; }
        public double Kelvin { get; }
        public bool HasInterval { get; }
        public ChargePumpPhase? IntervalPhase { get; }
        public bool NextEnabled { get; }
        public bool NextShutdown { get; }
        public double NextOrigin { get; }
        public double InternalPinEnergy { get; }
        public double SignedThermalReference { get; }
        public double? DeviceTerminalPower { get; }
        public double? DeviceHeat { get; }
        public IReadOnlyList<PumpPinSnapshot> Pins { get; }
        public ChargePumpSnapshot(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual retained pump endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.ChargePump??throw new ArgumentException("Actual autonomous pump required.");
            var point=run.Samples[index];
            Component=component;
            Seconds=point.Seconds;
            Kelvin=point.State(run.Layout,part,ChargePumpModel.Temperature);
            HasInterval=point.HasIntervalReceipt;
            if(HasInterval)
            {
                IntervalPhase=(ChargePumpPhase)(int)point.Observation(component,"charge-pump.phase");
                DeviceHeat=point.Observation(component,"charge-pump.heat");
            }
            NextEnabled=ChargePumpHybrid.Enabled(point.NextMemory,component);
            NextShutdown=ChargePumpHybrid.Shutdown(point.NextMemory,component);
            NextOrigin=ChargePumpHybrid.Origin(point.NextMemory,component);
            var rows=new List<PumpPinSnapshot>();
            double energy=0;
            foreach(string pin in ChargePumpModel.Pins)
            {
                double volts=point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double? amps=HasInterval?point.TerminalCurrents[component+":"+pin]:null;
                var geometry=part.Analog.Package.Pins.Single(p=>p.Id==pin);
                var world=part.Pose.Apply(geometry.End.X,geometry.End.Y,geometry.End.Z);
                rows.Add(new PumpPinSnapshot(pin,part.Node(pin),volts,amps,world.X,world.Y,world.Z));
                if(pin!="VDD"&&pin!="VSS") energy+=.5*model.V("pinFarads")*volts*volts;
            }
            Pins=rows.AsReadOnly();
            InternalPinEnergy=energy;
            SignedThermalReference=model.V("thermalCapacity")*(Kelvin-model.V("referenceKelvin"));
            DeviceTerminalPower=HasInterval?rows.Sum(p=>p.TerminalPower.Value):null;
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unavailable: initialization has no interval receipt";
            var text=new StringBuilder(Component+" actual retained autonomous pump snapshot\n");
            text.AppendLine("Endpoint "+N(Seconds)+" s; actual junction "+N(Kelvin)+" K; has interval receipt "+HasInterval);
            text.AppendLine("Interval-used actual phase "+(IntervalPhase?.ToString()??"Unavailable at initialization")+"; NEXT committed enabled/shutdown = "+NextEnabled+" / "+NextShutdown+"; NEXT origin "+N(NextOrigin)+" s");
            foreach(var pin in Pins)
                text.AppendLine(pin.Pin+" on node "+pin.Node+" | "+N(pin.RelativeVolts)+" V relative to actual VSS | into device "+N(pin.IntoDeviceAmps)+" A | fixed world endpoint ("+N(pin.WorldX)+", "+N(pin.WorldY)+", "+N(pin.WorldZ)+") m");
            text.AppendLine("Actual total device terminal power "+N(DeviceTerminalPower)+" W; reconstructed stamp heat receipt "+N(DeviceHeat)+" W; internal pin stored field "+N(InternalPinEnergy)+" J");
            text.AppendLine("Signed thermal reference offset "+N(SignedThermalReference)+" J, not absolute thermodynamic energy or available recoverable work. External flying/output/input fields are separate graph components, not this internal pin-storage inventory. Initial state is explicitly assumed, not solved equilibrium. Next committed hybrid flags are not interval-used phase. All body/leads remain physically fixed; a highlighted switch path indicates accepted conduction state, not moving metal or a manufacturer die photograph.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("component,seconds,has_receipt,pin,node,relative_V,into_device_A,terminal_W,world_x_m,world_y_m,world_z_m\n");
            foreach(var p in Pins)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(Seconds),HasInterval?"true":"false",p.Pin,InstrumentationComplexSystem.Quote(p.Node),N(p.RelativeVolts),N(p.IntoDeviceAmps),N(p.TerminalPower),N(p.WorldX),N(p.WorldY),N(p.WorldZ)));
            return text.ToString();
        }
    }
}
