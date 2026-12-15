using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class LinearPassInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Input { get; }
        public double Output { get; }
        public double Feedback { get; }
        public double JunctionKelvin { get; }
        public double AmbientKelvin { get; }
        public double Startup { get; }
        public double Command { get; }
        public double PassAmps { get; }
        public double AdjustAmps { get; }
        public double DeliveredAmps { get; }
        public double DeviceHeatWatts { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double ActualTerminalWork { get; }
        public double ElectricalClosure => ActualTerminalWork-(End-Start)*DeviceHeatWatts;
        public double CombinedClosure => ActualTerminalWork-ThermalIncrement-AmbientWork;
        public double Reference { get; }
        public double CurrentLimit { get; }
        public bool IntervalShutdown { get; }
        public bool IntervalEnabled { get; }
        public bool CommittedShutdown { get; }
        public bool CommittedEnabled { get; }
        public string Region { get; }
        public LinearPassInterval(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted signed linear regulator interval required; initialization has no solved current/work.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.LinearPass??throw new ArgumentException("Independent signed linear pass construction required.");
            var sample=run.Samples[index];
            var before=run.Samples[index-1];
            if(!sample.HasIntervalReceipt||sample.Seconds<=before.Seconds) throw new ArgumentException("Increasing actual accepted endpoints required.");
            double State(string key) => sample.State(run.Layout,part,key);
            double Voltage(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("RETURN")];
            double Observation(string key,string unit)
            {
                if(!sample.Observations.TryGetValue(part.Id+".linear-pass."+key,out var value)||value.Unit!=unit) throw new ArgumentException("Missing dimensioned signed pass operating witness: "+key);
                return value.Value;
            }
            Component=component;
            Start=before.Seconds;
            End=sample.Seconds;
            Input=Voltage("IN");
            Output=Voltage("OUT");
            Feedback=model.Adjustable?Voltage("ADJ"):0;
            JunctionKelvin=State(LinearPassIcModel.TemperatureState);
            AmbientKelvin=part.Environment.At(Start+(End-Start)*.5);
            Startup=State(LinearPassIcModel.StartupState);
            Command=State(LinearPassIcModel.CommandState);
            IntervalShutdown=Observation("interval-shutdown","1")!=0;
            IntervalEnabled=Observation("interval-enabled","1")!=0;
            CommittedShutdown=sample.NextMemory.Get(part.Id+".linear-pass-shutdown")!=0;
            CommittedEnabled=sample.NextMemory.Get(part.Id+".linear-pass-enabled")!=0;
            double vi=model.Sign*Input,vo=model.Sign*Output,va=model.Sign*Feedback;
            double pass=model.Pass(vi,vo,Command,IntervalShutdown||!IntervalEnabled);
            // Independently reconstruct the finite-compliance reference branch.
            double adjust=model.Adjustable?Math.Min(pass,model.V("adjustAmps")*Math.Clamp((vo-va)/model.V("reference"),0,1)):0;
            double idle=vi>0?model.V("idleAmps"):0,leak=vo/model.V("outputLeakOhms");
            PassAmps=model.Sign*pass;
            AdjustAmps=model.Sign*adjust;
            DeliveredAmps=model.Sign*(pass-adjust-leak);
            Reference=model.Sign*Startup*model.Reference(JunctionKelvin);
            CurrentLimit=model.Limit(vo);
            DeviceHeatWatts=(vi-vo)*pass+vi*idle+vo*leak+(vo-va)*adjust;
            ThermalIncrement=model.V("heatCapacity")*(JunctionKelvin-before.State(run.Layout,part,LinearPassIcModel.TemperatureState));
            AmbientWork=(End-Start)*(JunctionKelvin-AmbientKelvin)/model.V("thermalResistance");
            ActualTerminalWork=(End-Start)*part.PinIds.Sum(pin=>sample.NodeVolts[part.Node(pin)]*sample.TerminalCurrents[part.Id+":"+pin]);
            Region=IntervalShutdown?"thermal-shutdown":!IntervalEnabled?"uvlo-disabled":pass>=CurrentLimit*(1-1e-8)?"current-limit-or-foldback":Observation("dropout-limited","1")!=0?"dropout-limited":Startup<.99?"startup":"finite-transconductance-regulation";
            if(Math.Abs(Observation("heat","W")-DeviceHeatWatts)>1e-10+1e-9*Math.Abs(DeviceHeatWatts)) throw new ArgumentException("Independent reconstructed regulator power differs from accepted actual stamp evidence.");
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual signed linear-pass interval / "+Component+"\n");
            text.AppendLine("("+N(Start)+", "+N(End)+"] s; region = "+Region);
            text.AppendLine("Actual IN / OUT / ADJ relative to actual RETURN = "+N(Input)+" / "+N(Output)+" / "+N(Feedback)+" V");
            text.AppendLine("Pass / adjust branch / delivered output currents = "+N(PassAmps)+" / "+N(AdjustAmps)+" / "+N(DeliveredAmps)+" A; polarity is explicitly retained, not absolute-valued output power.");
            text.AppendLine("Startup = "+N(Startup)+"; current command = "+N(Command)+" A; reference = "+N(Reference)+" V; limit magnitude = "+N(CurrentLimit)+" A");
            text.AppendLine("Actual junction / prescribed midpoint ambient = "+N(JunctionKelvin)+" / "+N(AmbientKelvin)+" K; dissipative input = "+N(DeviceHeatWatts)+" W");
            text.AppendLine("Actual terminal work / junction thermal increment / signed ambient export = "+N(ActualTerminalWork)+" / "+N(ThermalIncrement)+" / "+N(AmbientWork)+" J");
            text.AppendLine("Electrical reconstruction closure / combined thermal closure = "+N(ElectricalClosure)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Interval enabled/shutdown = "+IntervalEnabled+" / "+IntervalShutdown+"; next committed enabled/shutdown = "+CommittedEnabled+" / "+CommittedShutdown);
            text.AppendLine("External divider and capacitor/ESR belong to actual main nodes, not the IC energy receipt. Their storage and resistor heat must be inspected separately. State lags are behavioral control memory, not invented additional electrical-energy reservoirs.");
            text.AppendLine("This educational macro has no manufacturer PN binding, measured PSRR/noise, capacitor stability certification, reverse protection or physical package qualification. Four-terminal adjustable RETURN is intentional and must not masquerade as a three-pin LM317/LM337.");
            return text.ToString();
        }
        public static string HistoryCsv(PhysicalAssemblyRun run,string component)
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,start_s,end_s,input_V,output_V,feedback_V,pass_A,adjust_A,delivered_A,startup,command_A,junction_K,ambient_K,heat_W,terminal_work_J,thermal_increment_J,ambient_work_J,electrical_closure_J,combined_closure_J,interval_enabled,interval_shutdown,next_enabled,next_shutdown,region\n");
            for(int index=1;index<run.Samples.Count;index++)
            {
                var p=new LinearPassInterval(run,component,index);
                var fields=new List<string> {InstrumentationComplexSystem.Quote(p.Component)};
                fields.AddRange(new[] {p.Start,p.End,p.Input,p.Output,p.Feedback,p.PassAmps,p.AdjustAmps,p.DeliveredAmps,p.Startup,p.Command,p.JunctionKelvin,p.AmbientKelvin,p.DeviceHeatWatts,p.ActualTerminalWork,p.ThermalIncrement,p.AmbientWork,p.ElectricalClosure,p.CombinedClosure}.Select(N));
                fields.AddRange(new[] {p.IntervalEnabled,p.IntervalShutdown,p.CommittedEnabled,p.CommittedShutdown}.Select(v=>v?"true":"false"));
                fields.Add(p.Region);
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
