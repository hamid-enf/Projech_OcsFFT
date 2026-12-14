using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyLinearPassStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> initialPin)
        {
            var m=part.Analog?.LinearPass;
            if(m==null) return;
            double input=m.Sign*(initialPin("IN")-initialPin("RETURN"));
            double output=m.Sign*(initialPin("OUT")-initialPin("RETURN"));
            double adjust=m.Adjustable?m.Sign*(initialPin("ADJ")-initialPin("RETURN")):0;
            m.RequireTerminals(input,output,adjust);
            m.RequireKelvin(part.Environment.Before);
            add(LinearPassIcModel.CommandState,"A",m.V("initialCommand"),0,m.V("currentLimit"),.1,1e-9);
            add(LinearPassIcModel.StartupState,"1",m.V("initialStartup"),0,1,1,1e-9);
            add(LinearPassIcModel.TemperatureState,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.LinearPass;
            double s=m.Sign;
            double input=s*e.Voltage(part,"IN","RETURN"),output=s*e.Voltage(part,"OUT","RETURN");
            double adjust=m.Adjustable?s*e.Voltage(part,"ADJ","RETURN"):0;
            double command=e.State(part,LinearPassIcModel.CommandState),startup=e.State(part,LinearPassIcModel.StartupState),kelvin=e.State(part,LinearPassIcModel.TemperatureState);
            double Old(string key) => layout.State(t.Previous,part,key);
            bool off=t.Memory.Get(part.Id+".linear-pass-shutdown")!=0;
            bool enabled=t.Memory.Get(part.Id+".linear-pass-enabled")!=0;
            double referenceTarget=enabled&&!off?1:0;
            double desired=enabled&&!off?m.CommandTarget(output,adjust,startup,kelvin):0;
            double rate=Math.Clamp((desired-command)/m.V("responseTau"),-m.V("slewAmpsPerSecond"),m.V("slewAmpsPerSecond"));
            double pass=m.Pass(input,output,command,off||!enabled);
            double idle=input>0?m.V("idleAmps"):0;
            double adjustCurrent=m.Adjustable?Math.Min(pass,m.V("adjustAmps")):0;
            double leak=output/m.V("outputLeakOhms");
            e.Pair(part,"IN","OUT",s*pass);
            e.Pair(part,"IN","RETURN",s*idle);
            e.Pair(part,"OUT","RETURN",s*leak);
            if(m.Adjustable) e.Pair(part,"OUT","ADJ",s*adjustCurrent);
            double heat=(input-output)*pass+input*idle+output*leak+(output-adjust)*adjustCurrent;
            double ambient=part.Environment.At(t.Midpoint);
            m.RequireKelvin(ambient);
            e.Equation(part,LinearPassIcModel.CommandState,command-Old(LinearPassIcModel.CommandState)-t.Step*rate);
            e.Equation(part,LinearPassIcModel.StartupState,startup-Old(LinearPassIcModel.StartupState)-t.Step*(referenceTarget-startup)/m.V("startupTau"));
            double thermal=m.V("heatCapacity")*(kelvin-Old(LinearPassIcModel.TemperatureState));
            double ambientWork=t.Step*(kelvin-ambient)/m.V("thermalResistance");
            e.Equation(part,LinearPassIcModel.TemperatureState,thermal+ambientWork-t.Step*heat);
            if(e.Strict)
            {
                m.RequireTerminals(input,output,adjust);
                m.RequireKelvin(kelvin);
                if(heat< -1e-10) throw new InvalidOperationException("Negative linear regulator dissipative heat indicates unsupported reverse power flow.");
            }
            void O(string key,string unit,double value) => e.Observe(part,"linear-pass."+key,unit,value);
            O("input","V",s*input);
            O("output","V",s*output);
            O("feedback","V",s*adjust);
            O("pass-current","A",s*pass);
            O("adjust-current","A",s*adjustCurrent);
            O("net-output-current","A",s*(pass-leak-adjustCurrent));
            O("idle-current","A",s*idle);
            O("startup","1",startup);
            O("command","A",command);
            O("reference","V",s*startup*m.Reference(kelvin));
            O("limit","A",m.Limit(output));
            O("heat","W",heat);
            O("temperature","K",kelvin);
            O("ambient","K",ambient);
            O("thermal-increment","J",thermal);
            O("ambient-work","J",ambientWork);
            O("thermal-closure","J",t.Step*heat-thermal-ambientWork);
            O("interval-shutdown","1",off?1:0);
            O("interval-enabled","1",enabled?1:0);
            O("dropout-limited","1",input-output-m.V("dropout")<command*m.V("passOhms")?1:0);
        }
    }
}
