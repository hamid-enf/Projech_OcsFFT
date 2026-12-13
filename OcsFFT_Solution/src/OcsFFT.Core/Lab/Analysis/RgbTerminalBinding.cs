using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RgbChannelBinding
    {
        public int ChannelIndex { get; }
        public string ColorPin => RgbLedModel.ColorPin(ChannelIndex);
        public ComponentInstanceId Primitive { get; }
        public NetId Anode { get; }
        public NetId Cathode { get; }
        public bool Connected => !Anode.IsEmpty&&!Cathode.IsEmpty;
        internal RgbChannelBinding(ComponentInstanceId owner,int channel,NetId color,NetId common,bool commonAnode)
        {
            ChannelIndex=channel; Primitive=RgbLedModel.Branch(owner,channel);
            Anode=commonAnode?common:color; Cathode=commonAnode?color:common;
        }
    }
    /// <summary>Physical four-terminal owner to electrical three-branch mapping.
    /// No first/last pin shortcut and no synthetic common/ground connection.</summary>
    public sealed class RgbTerminalBinding
    {
        public ComponentInstanceId Owner { get; }
        public PartValue Value { get; }
        public NetId Common { get; }
        public bool CommonAnode => Value.Junction.Rgb.CommonAnode;
        public IReadOnlyList<RgbChannelBinding> Channels { get; }
        private RgbTerminalBinding(CircuitGraph graph,ComponentInstance component,PartValue value)
        {
            if(graph==null||component==null||!RgbLedModel.IsDefinition(component.Definition.Value)||value?.Junction?.Rgb==null)
                throw new ArgumentException("RGB terminal mapping needs a physical RGB component and explicit RGB values.");
            string[] names={"red","common","green","blue"};
            if(component.Pins.Count!=names.Length) throw new ArgumentException("RGB needs exactly four physical pins.");
            for(int i=0;i<names.Length;i++)
                if(component.Pins[i].Name!=names[i]) throw new ArgumentException("RGB pin sequence must be red/common/green/blue.");
            if(value.Junction.Rgb.CommonAnode!=(component.Definition.Value=="led.rgb.common-anode.educational"))
                throw new ArgumentException("RGB model polarity does not match physical definition.");
            if(value.Primary?.Name!="Is"||value.Primary.Unit!="A"||value.Source?.Name!="n"||value.Source.Unit!=""||value.SeriesResistance?.Name!="Rs"||value.SeriesResistance.Unit!="ohm")
                throw new ArgumentException("RGB red channel needs explicit attributed Is, n and Rs fields.");
            if(value.Junction.Photocurrent.Max!=0||value.Junction.SymmetricBreakdown||value.Junction.HasBreakdown||value.Junction.Depletion!=null)
                throw new ArgumentException("RGB does not support hidden uncertain optical drive, breakdown or shared storage.");
            Owner=component.Id; Value=value; Common=graph.NetOf(PinId.Of(Owner,"common"));
            var channels=new List<RgbChannelBinding>();
            for(int channel=0;channel<3;channel++)
                channels.Add(new RgbChannelBinding(Owner,channel,graph.NetOf(PinId.Of(Owner,RgbLedModel.ColorPin(channel))),Common,CommonAnode));
            Channels=new ReadOnlyCollection<RgbChannelBinding>(channels);
        }
        public static RgbTerminalBinding Create(CircuitGraph graph,ComponentInstance component,PartValue value)
        {
            return new RgbTerminalBinding(graph,component,value);
        }
        public IReadOnlyList<DiodeElement> Compile(double kelvin)
        {
            var result=new List<DiodeElement>();
            // Build all three models, even for unused colors. A bad blue model
            // must not make a silently accepted red/green partial component.
            var models=new DiodeModel[3];
            for(int i=0;i<3;i++) models[i]=Value.Junction.Rgb.Junction(Value,i,kelvin);
            foreach(var channel in Channels)
            {
                if(!channel.Connected) continue;
                result.Add(new DiodeElement(channel.Primitive,channel.Anode,channel.Cathode,models[channel.ChannelIndex]));
            }
            return new ReadOnlyCollection<DiodeElement>(result);
        }
        public void ValidateAcceptedEndpoint(TransientResult run)
        {
            if(run?.Time==null||run.Time.Length==0||run.BranchStates==null)
                throw new ArgumentException("RGB evidence needs an accepted endpoint inventory.");
            double time=run.Time[run.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Invalid accepted RGB clock.");
            var seen=new HashSet<ComponentInstanceId>();
            foreach(var state in run.BranchStates)
            {
                foreach(var channel in Channels)
                {
                    if(state.Owner!=channel.Primitive) continue;
                    if(!seen.Add(state.Owner)||!channel.Connected||!state.IsDiode||state.IsStorage||!state.IsCurrentDetermined
                        ||state.PhysicalSeconds!=time||state.TerminalA!=channel.Anode||state.TerminalB!=channel.Cathode)
                        throw new ArgumentException("RGB accepted state differs from current physical-terminal mapping.");
                    Value.Junction.CheckVoltage(state.VoltageAminusB);
                }
            }
            foreach(var channel in Channels)
                if(channel.Connected&&!seen.Contains(channel.Primitive)) throw new ArgumentException("Connected RGB color is absent from accepted endpoint inventory.");
        }
        public void ValidateCompiled(IList<DiodeElement> diodes)
        {
            if(diodes==null) throw new ArgumentNullException(nameof(diodes));
            var seen=new HashSet<ComponentInstanceId>();
            foreach(var diode in diodes)
                foreach(var channel in Channels)
                {
                    if(diode.Owner!=channel.Primitive) continue;
                    if(!seen.Add(diode.Owner)||!channel.Connected||diode.Anode!=channel.Anode||diode.Cathode!=channel.Cathode)
                        throw new ArgumentException("RGB compiled branches differ from physical-terminal mapping.");
                    var expected=Value.Junction.Rgb.Junction(Value,channel.ChannelIndex,diode.Model.TemperatureKelvin);
                    // The law object may be reconstructed, but all three active
                    // coefficient values must agree before historical inference.
                    if(diode.Model.SaturationCurrent.Typ!=expected.SaturationCurrent.Typ||diode.Model.Emission.Typ!=expected.Emission.Typ||diode.Model.SeriesResistance.Typ!=expected.SeriesResistance.Typ)
                        throw new ArgumentException("RGB compiled coefficients differ from configured channel values.");
                }
            foreach(var channel in Channels)
                if(channel.Connected&&!seen.Contains(channel.Primitive)) throw new ArgumentException("A connected RGB channel has no compiled branch.");
        }
    }
}
