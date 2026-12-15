using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyHybridClock
    {
        public static AssemblyMemory Prepare(AssemblyUnknownLayout layout,double time,double[] previous,AssemblyMemory memory)
        {
            var values=memory.Copy();
            var digital=AssemblyDigitalPotAdapter.Prepare(layout,time,previous,memory);
            foreach(var part in layout.Document.Components)
            {
                var buck=part.Instrumented?.Buck;
                if(buck==null) continue;
                double period=buck.Period,resolution=CoupledTimeGrid.Resolution(time,layout.Document.Duration);
                int cycle=(int)Math.Floor((time+resolution)/period);
                int previousCycle=(int)memory.Get(part.Id+".cycle",-1);
                if(cycle!=previousCycle)
                {
                    double supply=layout.Pin(previous,part,"VIN")-layout.Pin(previous,part,"GND");
                    double output=layout.Pin(previous,part,"VOUT")-layout.Pin(previous,part,"GND");
                    var control=buck.SampleControl(memory.Get(part.Id+".integrator"),output,supply);
                    values[part.Id+".duty"]=control.AppliedDuty;
                    values[part.Id+".integrator"]=control.IntegratorDuty;
                    values[part.Id+".cycle"]=cycle;
                }
                double edge=(cycle+values[part.Id+".duty"])*period;
                values[part.Id+".high"]=time<edge-resolution?1:0;
            }
            return new AssemblyMemory(values,digital);
        }
        public static double Next(AssemblyUnknownLayout layout,double time,double step,AssemblyMemory memory)
        {
            foreach(var component in layout.Document.Components)
            {
                if(component.Analog?.Motor!=null) step=Math.Min(step,component.Analog.Motor.Model.V("maximumStep"));
                if(component.Infrastructure!=null) step=component.Infrastructure.MaximumStep(step);
                if(component.Coupled?.RelayContacts!=null) step=Math.Min(step,component.Coupled.RelayContacts.Value("maximumStep"));
            }
            var edges=new List<double>();
            foreach(var part in layout.Document.Components)
            {
                if(part.Analog?.TrackHold!=null) step=Math.Min(step,part.Analog.TrackHold.V("maximumStep"));
                if(part.Analog?.Electrostatic!=null) step=Math.Min(step,part.Analog.Electrostatic.V("maximumStep"));
                if(part.Analog?.Piezoelectric!=null) step=Math.Min(step,part.Analog.Piezoelectric.V("maximumStep"));
                if(part.Analog?.ElectrochemicalCell!=null) step=Math.Min(step,part.Analog.ElectrochemicalCell.V("maximumStep"));
                if(part.Analog?.Photovoltaic!=null) step=Math.Min(step,part.Analog.Photovoltaic.V("maximumStep"));
                if(part.Analog?.ShuntReference!=null) step=Math.Min(step,part.Analog.ShuntReference.V("maximumStep"));
                if(part.Analog?.MovingCoil!=null) step=Math.Min(step,part.Analog.MovingCoil.V("maximumStep"));
                if(part.Analog?.Thermoelectric!=null) step=Math.Min(step,part.Analog.Thermoelectric.V("maximumStep"));
                if(part.Analog?.WeightedDac!=null) step=Math.Min(step,part.Analog.WeightedDac.V("maximumStep"));
                if(part.Analog?.Multiplexer!=null) step=Math.Min(step,part.Analog.Multiplexer.V("maximumStep"));
                if(part.Analog?.OpticalCoupler!=null) step=Math.Min(step,part.Analog.OpticalCoupler.V("maximumStep"));
                if(part.Analog?.DifferentialLink!=null)
                {
                    step=Math.Min(step,part.Analog.DifferentialLink.V("maximumStep"));
                    var due=DifferentialLinkHybrid.NextEvent(memory,part.Id,time);
                    if(due.HasValue) edges.Add(due.Value);
                }
                if(part.Analog?.ChargePump!=null)
                {
                    step=Math.Min(step,part.Analog.ChargePump.V("maximumStep"));
                    var due=ChargePumpHybrid.NextEvent(part.Analog.ChargePump,part.Id,memory,time,CoupledTimeGrid.Resolution(time,layout.Document.Duration));
                    if(due.HasValue) edges.Add(due.Value);
                }
                if(part.Analog?.GeneralIc!=null)
                {
                    step=Math.Min(step,part.Analog.GeneralIc.V("maximumStep"));
                    var due=GeneralIcHybrid.NextEvent(memory,part.Id,time);
                    if(due.HasValue) edges.Add(due.Value);
                }
                if(part.Analog?.Switch!=null)
                    foreach(var edge in part.Analog.Switch.Plan.Edges) edges.Add(edge.Seconds);
                foreach(var drive in new[] {part.Drive,part.Environment})
                {
                    if(drive.Timeline!=null)
                        foreach(var edge in drive.Timeline.Edges) edges.Add(edge.Seconds);
                    edges.Add(drive.On);
                    edges.Add(drive.Off);
                    edges.Add(Math.Min(layout.Document.Duration,drive.On+drive.RampSeconds));
                    edges.Add(Math.Min(layout.Document.Duration,drive.Off+drive.RampSeconds));
                }
                if(part.Instrumented?.Buck!=null)
                {
                    double period=part.Instrumented.Buck.Period;
                    double cycle=memory.Get(part.Id+".cycle");
                    edges.Add((cycle+memory.Get(part.Id+".duty"))*period);
                    edges.Add((cycle+1)*period);
                }
            }
            return CoupledTimeGrid.Next(time,layout.Document.Duration,step,edges.ToArray());
        }
        public static AssemblyMemory Commit(AssemblyUnknownLayout layout,AssemblyInterval interval,AssemblyNonlinearResult result)
        {
            var next=interval.Memory.Copy();
            var x=result.Evaluation;
            foreach(var part in layout.Document.Components)
            {
                AssemblyInfrastructureStamp.Commit(part,interval,x,next);
                double State(string key) => layout.State(result.Vector,part,key);
                double Observation(string key) => x.Observations[part.Id+"."+key].Value;
                if(part.Primitive==AssemblyPrimitive.Inductor) next[part.Id+".inductor-current"]=Observation("inductor-current");
                if(part.Instrumented?.Connector!=null)
                {
                    bool before=interval.Memory.Get(part.Id+".engaged")!=0;
                    next[part.Id+".engaged"]=part.Instrumented.Connector.Engaged(before,part.Drive.At(interval.End))?1:0;
                }
                if(part.Analog?.WeightedDac!=null)
                    WeightedDacHybrid.Commit(part.Analog.WeightedDac,part.Id,interval.End,pin=>layout.Pin(result.Vector,part,pin)-layout.Pin(result.Vector,part,"VSS"),next);
                if(part.Analog?.TrackHold!=null)
                    TrackHoldHybrid.Commit(part.Analog.TrackHold,part.Id,interval.End,pin=>layout.Pin(result.Vector,part,pin)-layout.Pin(result.Vector,part,"VSS"),next);
                if(part.Analog?.Multiplexer!=null)
                    MuxHybrid.Commit(part.Analog.Multiplexer,part.Id,interval.End,pin=>layout.Pin(result.Vector,part,pin)-layout.Pin(result.Vector,part,"VSS"),next);
                if(part.Analog?.GeneralIc!=null)
                {
                    double Relative(string pin) => layout.Pin(result.Vector,part,pin)-layout.Pin(result.Vector,part,"VSS");
                    GeneralIcHybrid.Commit(part.Analog.GeneralIc,part.Id,interval.End,Relative,State(Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcModel.Junction),next);
                }
                if(part.Analog?.DifferentialLink!=null)
                {
                    double Relative(string pin) => layout.Pin(result.Vector,part,pin)-layout.Pin(result.Vector,part,"VSS");
                    DifferentialLinkHybrid.Commit(part.Analog.DifferentialLink,part.Id,interval.End,Relative,
                        State(Enf.OcsFFT.Core.Lab.IntegratedCircuits.DifferentialLinkModel.Temperature),next);
                }
                if(part.Analog?.ChargePump!=null)
                {
                    double supply=layout.Pin(result.Vector,part,"VDD")-layout.Pin(result.Vector,part,"VSS");
                    double enable=layout.Pin(result.Vector,part,"EN")-layout.Pin(result.Vector,part,"VSS");
                    ChargePumpHybrid.Commit(part.Analog.ChargePump,part.Id,interval.End,supply,enable,
                        State(Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpModel.Temperature),next);
                }
                if(part.Analog?.LinearPass!=null)
                {
                    var m=part.Analog.LinearPass;
                    next[part.Id+".linear-pass-shutdown"]=m.NextShutdown(next.TryGetValue(part.Id+".linear-pass-shutdown",out var oldOff)&&oldOff!=0,State(Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassIcModel.TemperatureState))?1:0;
                    double input=m.Sign*(layout.Pin(result.Vector,part,"IN")-layout.Pin(result.Vector,part,"RETURN"));
                    next[part.Id+".linear-pass-enabled"]=m.NextEnabled(next.TryGetValue(part.Id+".linear-pass-enabled",out var wasEnabled)&&wasEnabled!=0,input)?1:0;
                }
                if(part.Instrumented?.Regulator!=null)
                {
                    bool before=interval.Memory.Get(part.Id+".shutdown")!=0;
                    next[part.Id+".shutdown"]=part.Instrumented.Regulator.NextShutdown(before,State("junction"))?1:0;
                }
                if(part.Coupled?.Relay!=null)
                {
                    var m=part.Coupled.Relay;
                    bool previous=interval.Memory.Get(part.Id+".operated")!=0;
                    double fraction=State("position")/m.Value("travel");
                    bool operated=previous?fraction>m.Value("releaseFraction"):fraction>=m.Value("pickupFraction");
                    next[part.Id+".operated"]=operated?1:0;
                }
                if(part.Coupled?.Fuse!=null)
                {
                    bool opened=interval.Memory.Get(part.Id+".opened")!=0||State("enthalpy")>=part.Coupled.Fuse.FinishMeltingJoules;
                    next[part.Id+".opened"]=opened?1:0;
                }
                if(part.Coupled?.Thyristor!=null) Thyristor(part,interval,Observation,next);
            }
            return new AssemblyMemory(next,interval.Memory.CopyDigital());
        }
        private static void Thyristor(AssemblyComponent part,AssemblyInterval interval,Func<string,double> observation,Dictionary<string,double> next)
        {
            var m=part.Coupled.Thyristor;
            var mode=(ThyristorMode)(int)interval.Memory.Get(part.Id+".mode");
            int direction=(int)interval.Memory.Get(part.Id+".direction",1);
            double volts=observation("main-voltage"),current=observation("main-current"),gate=observation("gate-current");
            bool gated=m.GateTriggers(gate,volts);
            double recovery=Math.Max(0,interval.Memory.Get(part.Id+".recovery")-interval.Step);
            double low=interval.Memory.Get(part.Id+".low-time");
            if(mode==ThyristorMode.Recovering&&recovery==0) mode=ThyristorMode.Blocking;
            if(mode==ThyristorMode.Blocking&&(gated||m.BreaksOver(volts)))
            {
                direction=m.Family==ThyristorFamily.Scr?1:volts>=0?1:-1;
                mode=ThyristorMode.GateConducting;
                low=0;
            }
            else if(mode==ThyristorMode.GateConducting&&direction*current>=m.Value("latchingAmps")) mode=ThyristorMode.Latched;
            else if(mode==ThyristorMode.GateConducting&&!gated&&m.Family!=ThyristorFamily.Diac)
            {
                mode=ThyristorMode.Recovering;
                recovery=m.Value("recoverySeconds");
            }
            else if(mode==ThyristorMode.Latched||mode==ThyristorMode.GateConducting&&m.Family==ThyristorFamily.Diac)
            {
                low=direction*current<m.Value("holdingAmps")?low+interval.Step:0;
                if(low>=m.Value("belowHoldingSeconds")&&direction*current<m.Value("holdingAmps"))
                {
                    mode=gated?ThyristorMode.GateConducting:ThyristorMode.Recovering;
                    recovery=gated?0:m.Value("recoverySeconds");
                }
            }
            next[part.Id+".mode"]=(int)mode;
            next[part.Id+".direction"]=direction;
            next[part.Id+".recovery"]=recovery;
            next[part.Id+".low-time"]=low;
        }
    }
}
