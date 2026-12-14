using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Analysis.InstrumentedNumerics;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class InstrumentedPowerRun
    {
        public static double ConnectorDepth(InstrumentedExperiment e,double time)
        {
            var f=e.Fixture;
            double full=e.Model["fullEngagement"],ramp=f["rampSeconds"];
            double inserted=Math.Clamp((time-f["on"])/ramp,0,1);
            double withdrawn=Math.Clamp((time-f["off"])/ramp,0,1);
            return full*Math.Max(0,inserted-withdrawn);
        }
        public static InstrumentedRun Connector(InstrumentedExperiment e,double maximumStep,CancellationToken cancellation)
        {
            var m=e.Connector;
            var p=m.Inputs;
            var f=e.Fixture;
            double time=0,ambient=f["ambientK"],source=f["sourceV"],external=f["sourceR"]+f["loadR"];
            var t=Enumerable.Repeat(ambient,m.Paths.Count).ToArray();
            var heat=new double[t.Length];
            var cooling=new double[t.Length];
            bool engaged=false;
            var channels=new List<InstrumentedChannel> {
                Channel("depth","m","Prescribed moving-half insertion depth, not force-solved displacement"),
                Channel("engaged","1","Endpoint hysteretic mating contact state")
            };
            foreach(var path in m.Paths)
            {
                channels.Add(Channel(path.Id+".temperature","K","Independent path metal temperature"));
                channels.Add(Channel(path.Id+".resistance","ohm","Actual per-path lead plus constriction/temperature resistance"));
                channels.Add(Channel(path.Id+".current","A","Actual isolated loop current"));
                channels.Add(Channel(path.Id+".load","V","Actual isolated load potential"));
                channels.Add(Channel(path.Id+".joule","W","Actual metal-path Joule power"));
                channels.Add(Channel(path.Id+".thermal-residual","J","Per-path cumulative heat minus cooling minus stored energy"));
            }
            var states=new List<InstrumentedSample>();
            InstrumentedSample Sample(double depth)
            {
                var values=new List<(string,double)> {("depth",depth),("engaged",engaged?1:0)};
                for(int i=0;i<t.Length;i++)
                {
                    string id=m.Paths[i].Id;
                    double r=m.Resistance(i,t[i],depth,engaged),current=m.Current(i,source,external,t[i],depth,engaged);
                    values.Add((id+".temperature",t[i]));
                    values.Add((id+".resistance",r));
                    values.Add((id+".current",current));
                    values.Add((id+".load",current*f["loadR"]));
                    values.Add((id+".joule",current*current*r));
                    values.Add((id+".thermal-residual",heat[i]-cooling[i]-m.Paths[i].ThermalCapacity*(t[i]-ambient)));
                }
                return new InstrumentedSample(time,engaged?"mated":"unmated",values.ToArray());
            }
            states.Add(Sample(0));
            while(time<f["duration"])
            {
                Budget(states.Count,cancellation);
                double step=maximumStep;
                double depth;
                for(int i=0;i<t.Length;i++)
                {
                    double slope=source*source*m.ResistanceSlope(i,p["minimumEngagement"],true)/(external*external);
                    double loss=m.Paths[i].AmbientConductance;
                    if(slope>loss) step=Math.Min(step,m.Paths[i].ThermalCapacity/(2*(slope-loss)));
                }
                if(step<1e-10) throw new InvalidOperationException("Connector unique thermal root needs sub-resolution intervals.");
                double next=e.Next(time,step),dt=next-time;
                depth=ConnectorDepth(e,next);
                engaged=m.Engaged(engaged,depth);
                for(int i=0;i<t.Length;i++)
                {
                    int index=i;
                    var path=m.Paths[i];
                    double old=t[i];
                    m.Current(i,source,external,old,depth,engaged);
                    double Residual(double kelvin)
                    {
                        double trialResistance=m.Resistance(index,kelvin,depth,engaged);
                        double trialCurrent=source/(external+trialResistance);
                        return path.ThermalCapacity*(kelvin-old)/dt+path.AmbientConductance*(kelvin-ambient)-trialCurrent*trialCurrent*trialResistance;
                    }
                    t[i]=Root(Residual,p["minimumKelvin"],p["maximumKelvin"]);
                    double current=m.Current(i,source,external,t[i],depth,engaged),r=m.Resistance(i,t[i],depth,engaged);
                    heat[i]+=dt*current*current*r;
                    cooling[i]+=dt*path.AmbientConductance*(t[i]-ambient);
                    Balance(heat[i]-cooling[i]-path.ThermalCapacity*(t[i]-ambient),heat[i]+Math.Abs(cooling[i]),"connector individual thermal");
                    Balance(source*current-current*current*(external+r),Math.Abs(source*current),"connector isolated loop electrical");
                }
                time=next;
                states.Add(Sample(depth));
            }
            return new InstrumentedRun(e,maximumStep,channels,states,"Independent connector path electrical loops and implicit lumped thermal states; prescribed insertion kinematics and endpoint hysteretic engagement. Open insulation leakage heats the same effective path. No insertion force, arcing, bounce, fretting, mutual capacitance, crosstalk or certified contact rating is modeled.");
        }
        public static InstrumentedRun Regulator(InstrumentedExperiment e,double maximumStep,CancellationToken cancellation)
        {
            var m=e.Regulator;
            var p=m.Inputs;
            var f=e.Fixture;
            double time=0,output=0,t=f["ambientK"],ambient=t,cap=f["outputC"],load=f["loadR"];
            double sourceWork=0,loadHeat=0,deviceHeat=0,thermalLoss=0,defect=0,initialTemperature=t;
            bool shutdown=false;
            var channels=new[] {
                Channel("input","V","Imposed input potential over accepted interval"),
                Channel("output","V","Actual output capacitor voltage"),
                Channel("pass-current","A","Actual limited unidirectional pass-stage current"),
                Channel("input-current","A","Pass current plus assumed input idle current"),
                Channel("junction","K","Actual effective junction temperature"),
                Channel("device-heat","W","Pass, idle and leakage dissipation"),
                Channel("capacitor-energy","J","Actual output capacitor energy"),
                Channel("shutdown","1","Next interval endpoint thermal shutdown state"),
                Channel("interval-shutdown","1","Shutdown state actually used during this accepted interval"),
                Channel("kcl-residual","A","Pass current minus load, leakage and capacitor current"),
                Channel("electrical-residual","J","Cumulative input energy minus device/load heat, C and numerical defect"),
                Channel("thermal-residual","J","Cumulative device heat minus ambient loss and sensible energy"),
                Channel("method-defect","J","Cumulative capacitor backward-Euler defect, not device heat")
            };
            var states=new List<InstrumentedSample>();
            InstrumentedSample Sample(double input,double pass,double watts,bool intervalShutdown,double kcl,double er,double tr,string mode)
            {
                return new InstrumentedSample(time,mode,("input",input),("output",output),("pass-current",pass),("input-current",pass+p["idleAmps"]),("junction",t),("device-heat",watts),("capacitor-energy",.5*cap*output*output),("shutdown",shutdown?1:0),("interval-shutdown",intervalShutdown?1:0),("kcl-residual",kcl),("electrical-residual",er),("thermal-residual",tr),("method-defect",defect));
            }
            states.Add(Sample(f["inputLow"],0,f["inputLow"]*p["idleAmps"],false,0,0,0,"initial-uncharged"));
            while(time<f["duration"])
            {
                Budget(states.Count,cancellation);
                double next=e.Next(time,maximumStep),dt=next-time,input=e.Pulse(time+dt*.5)?f["inputHigh"]:f["inputLow"],old=output;
                bool intervalShutdown=shutdown;
                double Residual(double v) => v/load+v/p["offOhms"]+cap*(v-old)/dt-m.PassCurrent(input,v,intervalShutdown);
                output=Root(Residual,0,p["maximumOutputV"]);
                double pass=m.PassCurrent(input,output,intervalShutdown),watts=m.PassHeat(input,output,pass);
                t=(p["heatCapacity"]*t/dt+ambient/p["thermalResistance"]+watts)/(p["heatCapacity"]/dt+1/p["thermalResistance"]);
                shutdown=m.NextShutdown(shutdown,t);
                sourceWork+=dt*input*(pass+p["idleAmps"]);
                loadHeat+=dt*output*output/load;
                deviceHeat+=dt*watts;
                thermalLoss+=dt*(t-ambient)/p["thermalResistance"];
                defect+=.5*cap*Math.Pow(output-old,2);
                double kcl=pass-output/load-output/p["offOhms"]-cap*(output-old)/dt;
                double er=sourceWork-loadHeat-deviceHeat-.5*cap*output*output-defect;
                double tr=deviceHeat-thermalLoss-p["heatCapacity"]*(t-initialTemperature);
                Balance(kcl,Math.Abs(pass),"linear regulator output KCL");
                Balance(er,Math.Abs(sourceWork)+deviceHeat,"linear regulator electrical");
                Balance(tr,deviceHeat+Math.Abs(thermalLoss),"linear regulator thermal");
                string mode=m.Mode(input,output,intervalShutdown);
                if(shutdown!=intervalShutdown) mode+=shutdown?" -> shutdown-next":" -> restart-next";
                time=next;
                states.Add(Sample(input,pass,watts,intervalShutdown,kcl,er,tr,mode));
            }
            return new InstrumentedRun(e,maximumStep,channels,states,"Implicit real output C/load/pass solve followed by exact implicit lumped thermal balance. Endpoint thermal hysteresis applies to NEXT interval, not retroactively. No ESR/loop stability, reverse current, switching conversion, safe operating area or manufacturer protection guarantees are inferred.");
        }
    }
}
