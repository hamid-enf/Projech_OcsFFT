using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcPinSnapshot
    {
        public string Pin { get; }
        public IsolatedPackagePoint Anchor { get; }
        public IsolatedPackagePoint End { get; }
        public double Radius { get; }
        public double? RelativeVolts { get; }
        public double? IntoDeviceAmps { get; }
        public bool IsInput { get; }
        public bool IsOutput { get; }
        internal GeneralIcPinSnapshot(AssemblyAnalogPin pin,double? volts,double? amps,bool input,bool output)
        {
            Pin=pin.Id;
            Anchor=pin.Anchor;
            End=pin.End;
            Radius=pin.Radius;
            RelativeVolts=volts;
            IntoDeviceAmps=amps;
            IsInput=input;
            IsOutput=output;
        }
    }
    public sealed class GeneralIcPhysicalSnapshot
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public double Seconds { get; }
        public bool HasAcceptedInterval { get; }
        public double Kelvin { get; }
        public double? Supply { get; }
        public int CommittedDrivenWord { get; }
        public int CommittedShiftWord { get; }
        public int CommittedLatchWord { get; }
        public bool Pending { get; }
        public double? Due { get; }
        public IReadOnlyList<GeneralIcPinSnapshot> Pins { get; }
        public GeneralIcPhysicalSnapshot(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample)
        {
            var model=part?.Analog?.GeneralIc??throw new ArgumentException("Actual independently retained general IC physical construction required.");
            if(sample!=null&&run==null) throw new ArgumentException("A sample requires its authoritative layout; no missing node potentials are guessed.");
            Component=part.Id;
            Function=model.Function;
            Seconds=sample?.Seconds??0;
            HasAcceptedInterval=sample?.HasIntervalReceipt==true;
            Kelvin=sample==null?model.V("initialKelvin"):sample.State(run.Layout,part,GeneralIcModel.Junction);
            Supply=sample==null?null:sample.NodeVolts[part.Node("VDD")]-sample.NodeVolts[part.Node("VSS")];
            double Memory(string key,double fallback) => sample==null?fallback:sample.NextMemory.Get(GeneralIcHybrid.Key(part.Id,key));
            CommittedDrivenWord=(int)Memory("driven",model.V("initialOutputWord"));
            CommittedShiftWord=(int)Memory("shift",model.V("initialShiftWord"));
            CommittedLatchWord=(int)Memory("latch",model.V("initialOutputWord"));
            Pending=Memory("pending",0)!=0;
            Due=Pending?Memory("due",0):null;
            Pins=Array.AsReadOnly(part.Analog.Package.Pins.Select(pin=>new GeneralIcPinSnapshot(pin,
                sample==null?null:sample.NodeVolts[part.Node(pin.Id)]-sample.NodeVolts[part.Node("VSS")],
                HasAcceptedInterval?sample.TerminalCurrents[part.Id+":"+pin.Id]:null,
                model.DigitalInputs.Contains(pin.Id)||model.AnalogPins.Contains(pin.Id),model.OutputPins.Contains(pin.Id)||(model.Function==GeneralIcFunction.ParallelDac8&&pin.Id=="OUT"))).ToArray());
        }
        public string Describe()
        {
            string N(double? v) => v?.ToString("G12",CultureInfo.InvariantCulture)??"Unavailable";
            var text=new StringBuilder("Independent general IC geometry and actual pin-state snapshot / "+Component+"\n");
            text.AppendLine("Function = "+Function+"; time = "+N(Seconds)+" s; has accepted interval = "+HasAcceptedInterval);
            text.AppendLine("Actual supply = "+N(Supply)+" V; retained junction = "+N(Kelvin)+" K");
            text.AppendLine("Committed driven / shift / storage latch words = "+CommittedDrivenWord+" / "+CommittedShiftWord+" / "+CommittedLatchWord+"; pending = "+Pending+"; due = "+N(Due)+" s");
            foreach(var p in Pins) text.AppendLine(p.Pin+": relative voltage = "+N(p.RelativeVolts)+" V; actual into-device current = "+N(p.IntoDeviceAmps)+" A; input/output = "+p.IsInput+" / "+p.IsOutput);
            text.AppendLine("Positions, dimensions and lead shape belong to the retained independent macro package. Explanatory internal die/logic cells do not claim manufacturer CAD, transistor placement or gate-level field physics. No actual current/work is fabricated at initialization.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? v) => v?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("component,function,time_s,has_interval,pin,anchor_x_m,anchor_y_m,anchor_z_m,end_x_m,end_y_m,end_z_m,radius_m,relative_voltage_V,into_device_A,junction_K,committed_word\n");
            foreach(var p in Pins) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),Function.ToString(),N(Seconds),HasAcceptedInterval?"true":"false",p.Pin,N(p.Anchor.X),N(p.Anchor.Y),N(p.Anchor.Z),N(p.End.X),N(p.End.Y),N(p.End.Z),N(p.Radius),N(p.RelativeVolts),N(p.IntoDeviceAmps),N(Kelvin),CommittedDrivenWord.ToString(CultureInfo.InvariantCulture)}));
            return text.ToString();
        }
    }
}
