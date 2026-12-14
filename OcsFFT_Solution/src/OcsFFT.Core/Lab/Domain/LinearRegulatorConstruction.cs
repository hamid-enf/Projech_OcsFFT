using System;
using System.Collections.Generic;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class LinearRegulatorConstruction
    {
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("referenceVolts","V",.1,100,3.3,"Internal assumed regulated output target"),
            Rule("dropoutVolts","V",0,10,.2,"Minimum pass-stage drop before available headroom vanishes"),
            Rule("passOhms","ohm",.001,1000,.5,"Finite active pass-path incremental resistance"),
            Rule("currentLimit","A",1e-6,100,.2,"Constant positive output current limit, not foldback"),
            Rule("idleAmps","A",0,.1,.0001,"Input to ground idle current while input is applied"),
            Rule("offOhms","ohm",1e5,1e14,1e9,"Output to ground leakage, present in all modes"),
            Rule("heatCapacity","J/K",1e-6,100,.02,"Effective junction thermal capacitance"),
            Rule("thermalResistance","K/W",.01,1e5,150,"Junction to fixed ambient thermal resistance"),
            Rule("shutdownKelvin","K",301,700,423.15,"Endpoint thermal shutdown threshold"),
            Rule("restartKelvin","K",250,600,393.15,"Endpoint thermal restart threshold"),
            Rule("minimumKelvin","K",150,300,230,"Minimum supported junction temperature"),
            Rule("maximumKelvin","K",400,1000,500,"Maximum supported temperature before explicit refusal"),
            Rule("maximumInputV","V",.2,1000,20,"Positive input-voltage support, no reverse-input model"),
            Rule("maximumOutputV","V",.2,1000,20,"Output-voltage support, no reverse current or discharge sink")
        });
        public LinearRegulatorConstruction(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            if(Inputs["restartKelvin"]>=Inputs["shutdownKelvin"]||Inputs["shutdownKelvin"]>=Inputs["maximumKelvin"]||Inputs["restartKelvin"]<=Inputs["minimumKelvin"]) throw new ArgumentException("Thermal hysteresis must lie strictly inside junction-temperature support.");
            if(Inputs["referenceVolts"]>Inputs["maximumOutputV"]||Inputs["referenceVolts"]+Inputs["dropoutVolts"]>Inputs["maximumInputV"]) throw new ArgumentException("Regulation target lies outside supported terminal envelope.");
        }
        public double AvailableTarget(double input)
        {
            Range(input,0,Inputs["maximumInputV"],"Regulator input");
            return Math.Min(Inputs["referenceVolts"],Math.Max(0,input-Inputs["dropoutVolts"]));
        }
        public double PassCurrent(double input,double output,bool shutdown)
        {
            Range(input,0,Inputs["maximumInputV"],"Regulator input");
            Range(output,0,Inputs["maximumOutputV"],"Regulator output");
            if(shutdown) return 0;
            return Math.Clamp((AvailableTarget(input)-output)/Inputs["passOhms"],0,Inputs["currentLimit"]);
        }
        public double PassHeat(double input,double output,double passAmps)
        {
            Range(passAmps,0,Inputs["currentLimit"],"Regulator pass current");
            Range(input,0,Inputs["maximumInputV"],"Regulator input");
            Range(output,0,Inputs["maximumOutputV"],"Regulator output");
            double heat=(input-output)*passAmps+input*Inputs["idleAmps"]+output*output/Inputs["offOhms"];
            if(heat< -1e-12) throw new InvalidOperationException("Unsupported reverse-powered regulator configuration.");
            return Math.Max(0,heat);
        }
        public bool NextShutdown(bool previous,double kelvin)
        {
            Range(kelvin,Inputs["minimumKelvin"],Inputs["maximumKelvin"],"Regulator junction temperature");
            return previous?kelvin>Inputs["restartKelvin"]:kelvin>=Inputs["shutdownKelvin"];
        }
        public string Mode(double input,double output,bool shutdown)
        {
            if(shutdown) return "thermal-shutdown";
            double pass=PassCurrent(input,output,false);
            if(pass>=Inputs["currentLimit"]*(1-1e-10)) return "current-limit";
            if(input-Inputs["dropoutVolts"]<Inputs["referenceVolts"]) return "dropout";
            return pass==0?"no-source-current":"regulating";
        }
    }
}
