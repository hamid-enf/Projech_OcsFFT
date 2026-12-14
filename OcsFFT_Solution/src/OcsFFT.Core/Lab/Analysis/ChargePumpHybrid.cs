using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ChargePumpHybrid
    {
        public static string Key(string component,string name) => component+".charge-pump."+name;
        public static bool Enabled(AssemblyMemory memory,string component) => memory.Get(Key(component,"enabled"))!=0;
        public static bool Shutdown(AssemblyMemory memory,string component) => memory.Get(Key(component,"shutdown"))!=0;
        public static double Origin(AssemblyMemory memory,string component) => memory.Get(Key(component,"origin"));
        public static ChargePumpPhase Phase(ChargePumpModel model,string component,AssemblyMemory memory,double seconds)
        {
            if(Shutdown(memory,component)) return ChargePumpPhase.ThermalShutdown;
            if(!Enabled(memory,component)) return ChargePumpPhase.Disabled;
            return model.Phase(seconds,Origin(memory,component));
        }
        public static double? NextEvent(ChargePumpModel model,string component,AssemblyMemory memory,double seconds,double resolution)
        {
            if(!Enabled(memory,component)||Shutdown(memory,component)) return null;
            double origin=Origin(memory,component);
            if(origin>seconds+resolution) return origin;
            double cycle=Math.Max(0,Math.Floor((seconds-origin)/model.Period));
            double? result=null;
            foreach(double offset in new[] {0,model.ChargeEnd,model.TransferStart,model.TransferEnd,model.Period})
                foreach(double number in new[] {cycle,cycle+1})
                {
                    double edge=origin+number*model.Period+offset;
                    if(edge>seconds+resolution&&(!result.HasValue||edge<result.Value)) result=edge;
                }
            return result;
        }
        public static void Commit(ChargePumpModel model,string component,double seconds,double supply,double enable,double kelvin,Dictionary<string,double> memory)
        {
            if(model==null||memory==null) throw new ArgumentNullException();
            if(string.IsNullOrWhiteSpace(component)) throw new ArgumentException("Actual pump component identity required.");
            if(!double.IsFinite(seconds)||seconds<0) throw new ArgumentException("Finite nonnegative accepted pump commit time required.");
            if(!double.IsFinite(supply)||supply<0||supply>model.V("maximumSupply")) throw new ArgumentException("Actual accepted pump supply outside retained positive domain.");
            if(!double.IsFinite(enable)||Math.Abs(enable)>model.V("terminalMagnitude")) throw new ArgumentException("Actual accepted EN voltage outside retained domain.");
            model.RequireKelvin(kelvin);
            double Read(string name) => memory.TryGetValue(Key(component,name),out double value)?value:0;
            if(seconds<Read("last-commit")) throw new ArgumentException("Pump hybrid commit cannot move backward in retained time.");
            void Set(string name,double value) => memory[Key(component,name)]=value;
            bool wasEnabled=Read("enabled")!=0,wasShutdown=Read("shutdown")!=0;
            bool shutdown=wasShutdown?kelvin>model.V("restartKelvin"):kelvin>=model.V("shutdownKelvin");
            bool supplyReady=Read("supply-ready")!=0?supply>model.V("uvloFall"):supply>=model.V("uvloRise");
            bool enableReady=Read("enable-ready")!=0?enable>model.V("enableFall")*supply:enable>=model.V("enableRise")*supply;
            bool enabled=supplyReady&&enableReady&&!shutdown;
            if(enabled&&!wasEnabled)
            {
                Set("origin",seconds+model.V("startupSeconds"));
                Set("start-count",Read("start-count")+1);
            }
            if(!enabled&&wasEnabled) Set("stop-count",Read("stop-count")+1);
            if(shutdown&&!wasShutdown) Set("thermal-count",Read("thermal-count")+1);
            if(!supplyReady&&Read("supply-ready")!=0) Set("brownout-count",Read("brownout-count")+1);
            Set("enabled",enabled?1:0);
            Set("shutdown",shutdown?1:0);
            Set("supply-ready",supplyReady?1:0);
            Set("enable-ready",enableReady?1:0);
            Set("last-commit",seconds);
        }
    }
}
