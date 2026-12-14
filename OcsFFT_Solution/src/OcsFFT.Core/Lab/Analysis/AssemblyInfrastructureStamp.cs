using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyInfrastructureStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add)
        {
            var model=part.Infrastructure;
            if(model==null) return;
            foreach(var node in model.Nodes.Where(n=>n.Pin==null))
                add("voltage-"+node.Id,"V",node.Initial,-1000,1000,1,1e-9);
            foreach(var branch in model.Branches.Where(b=>b.Kind==InfrastructureBranchKind.Inductance))
                add("current-"+branch.Id,"A",0,-1000,1000,.1,1e-7);
            foreach(var branch in model.Branches.Where(b=>b.ThermalLaw!=null))
            {
                var law=branch.ThermalLaw;
                add("temperature-"+branch.Id,"K",law.InitialKelvin,law.InitialKelvin,law.CeilingKelvin,300,1e-7);
            }
        }
        public static void Apply(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var model=part.Infrastructure;
            var nodes=model.Nodes.ToDictionary(n=>n.Id,StringComparer.Ordinal);
            var kcl=model.Nodes.Where(n=>n.Pin==null).ToDictionary(n=>n.Id,n=>0.0,StringComparer.Ordinal);
            double Voltage(string id,bool previous=false)
            {
                var n=nodes[id];
                return n.Pin!=null?(previous?layout.Pin(interval.Previous,part,n.Pin):x.Pin(part,n.Pin)):
                    previous?layout.State(interval.Previous,part,"voltage-"+id):x.State(part,"voltage-"+id);
            }
            void Current(string id,double value)
            {
                var node=nodes[id];
                if(node.Pin!=null) x.Current(part,node.Pin,value);
                else kcl[id]+=value;
            }
            foreach(var branch in model.Branches)
            {
                double volts=Voltage(branch.Positive)-Voltage(branch.Negative);
                double previous=Voltage(branch.Positive,true)-Voltage(branch.Negative,true);
                double current;
                switch(branch.Kind)
                {
                    case InfrastructureBranchKind.Resistance:
                        double resistance=branch.Value;
                        if(branch.ThermalLaw!=null)
                        {
                            var law=branch.ThermalLaw;
                            double kelvin=x.State(part,"temperature-"+branch.Id);
                            double oldKelvin=layout.State(interval.Previous,part,"temperature-"+branch.Id);
                            if(x.Strict) law.Validate(kelvin);
                            resistance=law.Resistance(kelvin);
                            double heat=volts*volts/resistance;
                            x.Equation(part,"temperature-"+branch.Id,law.Residual(oldKelvin,kelvin,heat,interval.Step));
                            x.Observe(part,branch.Id+".temperature","K",kelvin);
                            x.Observe(part,branch.Id+".thermal-stored","J",law.Stored(kelvin));
                            x.Observe(part,branch.Id+".thermal-ambient","W",law.AmbientWatts(kelvin));
                            x.Observe(part,branch.Id+".thermal-balance","W",law.Residual(oldKelvin,kelvin,heat,interval.Step));
                        }
                        current=volts/resistance;
                        x.Observe(part,branch.Id+".resistance","ohm",resistance);
                        x.Observe(part,branch.Id+".joule","W",volts*current);
                        break;
                    case InfrastructureBranchKind.Capacitance:
                        if(branch.StorageLaw!=null)
                        {
                            var law=branch.StorageLaw;
                            if(x.Strict) law.Validate(volts);
                            current=(law.Storage(branch.Value,volts)-law.Storage(branch.Value,previous))/interval.Step;
                            x.Observe(part,branch.Id+".charge","C",law.Storage(branch.Value,volts));
                            x.Observe(part,branch.Id+".differential","F",law.Differential(branch.Value,volts));
                            x.Observe(part,branch.Id+".stored","J",law.Energy(branch.Value,volts,x.Strict));
                            x.Observe(part,branch.Id+".method-defect","J",law.StepDefect(branch.Value,previous,volts,x.Strict));
                        }
                        else
                        {
                            current=branch.Value*(volts-previous)/interval.Step;
                            x.Observe(part,branch.Id+".stored","J",.5*branch.Value*volts*volts);
                            x.Observe(part,branch.Id+".method-defect","J",.5*branch.Value*Math.Pow(volts-previous,2));
                        }
                        break;
                    case InfrastructureBranchKind.Inductance:
                        current=x.State(part,"current-"+branch.Id);
                        double old=layout.State(interval.Previous,part,"current-"+branch.Id);
                        if(branch.StorageLaw!=null)
                        {
                            var law=branch.StorageLaw;
                            if(x.Strict) law.Validate(current);
                            x.Equation(part,"current-"+branch.Id,volts-(law.Storage(branch.Value,current)-law.Storage(branch.Value,old))/interval.Step);
                            x.Observe(part,branch.Id+".flux-linkage","Wb",law.Storage(branch.Value,current));
                            x.Observe(part,branch.Id+".differential","H",law.Differential(branch.Value,current));
                            x.Observe(part,branch.Id+".stored","J",law.Energy(branch.Value,current,x.Strict));
                            x.Observe(part,branch.Id+".method-defect","J",law.StepDefect(branch.Value,old,current,x.Strict));
                        }
                        else
                        {
                            x.Equation(part,"current-"+branch.Id,volts-branch.Value*(current-old)/interval.Step);
                            x.Observe(part,branch.Id+".stored","J",.5*branch.Value*current*current);
                            x.Observe(part,branch.Id+".method-defect","J",.5*branch.Value*Math.Pow(current-old,2));
                        }
                        break;
                    case InfrastructureBranchKind.Junction:
                        var junction=branch.JunctionLaw;
                        current=junction.Current(volts,out double conductance,x.Strict);
                        double junctionVolts=volts-current*junction.SeriesResistance.Selected;
                        x.Observe(part,branch.Id+".junction-voltage","V",junctionVolts);
                        x.Observe(part,branch.Id+".conductance","S",conductance);
                        x.Observe(part,branch.Id+".series-joule","W",current*current*junction.SeriesResistance.Selected);
                        x.Observe(part,branch.Id+".junction-power","W",junctionVolts*current);
                        x.Observe(part,branch.Id+".joule","W",volts*current);
                        x.Observe(part,branch.Id+".numerical-continuation","1",junction.UsesContinuation(volts,current)?1:0);
                        break;
                    case InfrastructureBranchKind.Generator:
                        var generator=branch.Generator;
                        double emf=generator.SourceVolts(interval.Midpoint);
                        current=generator.Enabled?(volts-emf)/generator.OutputResistance:volts/1e6;
                        x.Observe(part,branch.Id+".emf","V",emf);
                        x.Observe(part,branch.Id+".joule","W",generator.Enabled?current*current*generator.OutputResistance:volts*current);
                        x.Observe(part,branch.Id+".source-work-rate","W",generator.Enabled?-emf*current:0);
                        break;
                    case InfrastructureBranchKind.Supply:
                        var supply=branch.Supply;
                        double setpoint=supply.Setpoint(interval.Midpoint);
                        double trip=interval.Memory.Get(part.Id+"."+branch.Id+".trip",(int)supply.InitialTrip);
                        bool enabled=supply.Enabled&&trip==0&&setpoint<=supply.OverVoltage;
                        double unconstrained=(setpoint-volts)/supply.Resistance;
                        double delivered=enabled?Math.Clamp(unconstrained,0,supply.CurrentLimit):0;
                        current=-delivered+volts/1e12;
                        if(x.Strict&&volts< -1e-7) throw new InvalidOperationException("Reverse-polarity drive at retained single-quadrant supply is unsupported: "+branch.Origin);
                        double mode=!enabled?0:unconstrained<=0?3:unconstrained>=supply.CurrentLimit?2:1;
                        x.Observe(part,branch.Id+".mode","1",mode);
                        x.Observe(part,branch.Id+".delivered","A",delivered);
                        x.Observe(part,branch.Id+".setpoint","V",setpoint);
                        x.Observe(part,branch.Id+".trip-before","1",trip);
                        x.Observe(part,branch.Id+".joule","W",volts*volts/1e12+delivered*delivered*supply.Resistance);
                        x.Observe(part,branch.Id+".source-work-rate","W",setpoint*delivered);
                        x.Observe(part,branch.Id+".regulator-export","W",(setpoint-volts)*delivered-delivered*delivered*supply.Resistance);
                        break;
                    default: throw new ArgumentException("Unknown infrastructure branch law.");
                }
                Current(branch.Positive,current);
                Current(branch.Negative,-current);
                x.Observe(part,branch.Id+".voltage","V",volts);
                x.Observe(part,branch.Id+".current","A",current);
                x.Observe(part,branch.Id+".terminal-power","W",volts*current);
            }
            foreach(var node in model.Nodes)
            {
                x.Observe(part,node.Id+".voltage","V",Voltage(node.Id));
                if(node.Pin==null) x.Equation(part,"voltage-"+node.Id,kcl[node.Id]);
            }
            x.Observe(part,"internal-kcl-sum","A",kcl.Values.Sum());
            x.Observe(part,"internal-kcl-maximum","A",kcl.Count==0?0:kcl.Values.Max(v=>Math.Abs(v)));
        }
        public static void Commit(AssemblyComponent part,AssemblyInterval interval,AssemblyEvaluation evaluation,IDictionary<string,double> next)
        {
            if(part.Infrastructure==null) return;
            foreach(var branch in part.Infrastructure.Branches.Where(b=>b.Supply!=null))
            {
                string key=part.Id+"."+branch.Id+".trip";
                var supply=branch.Supply;
                double old=interval.Memory.Get(key,(int)supply.InitialTrip);
                double trip=old;
                double value=Read(evaluation,part,branch.Id+".voltage");
                double delivered=Read(evaluation,part,branch.Id+".delivered");
                if(supply.Enabled&&old==0)
                {
                    if(value>supply.OverVoltage+1e-7||supply.Setpoint(interval.Midpoint)>supply.OverVoltage) trip=(int)DcSupplyTrip.OverVoltage;
                    else if(supply.TripOnOverCurrent&&delivered>=supply.CurrentLimit-1e-9) trip=(int)DcSupplyTrip.OverCurrent;
                }
                next[key]=trip;
            }
        }
        private static double Read(AssemblyEvaluation evaluation,AssemblyComponent part,string key)
        {
            return evaluation.Observations[part.Id+"."+key].Value;
        }
    }
}
