using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class DifferentialLinkHybrid
    {
        public static string Key(string component,string key) => component+".differential-link."+key;
        public static bool Bit(AssemblyMemory memory,string component,string key) => memory.Get(Key(component,key))!=0;
        public static void Initialize(DifferentialLinkModel model,string component,Dictionary<string,double> memory)
        {
            foreach(string key in new[] {"powered","shutdown","driver-enabled","receiver-enabled","D","DE","REN","pending","gray-count","decisions","transitions","trips","due","last-commit"}) memory[Key(component,key)]=0;
            memory[Key(component,"receiver")]=model.V("initialReceiver");
            memory[Key(component,"candidate")]=model.V("initialReceiver");
        }
        public static double Target(AssemblyMemory memory,string component)
            => Bit(memory,component,"driver-enabled")?(Bit(memory,component,"D")?1:-1):0;
        public static double? NextEvent(AssemblyMemory memory,string component,double seconds)
        {
            if(!Bit(memory,component,"pending")) return null;
            double due=memory.Get(Key(component,"due"));
            return due>seconds?due:null;
        }
        public static void Commit(DifferentialLinkModel model,string component,double seconds,Func<string,double> relative,double kelvin,Dictionary<string,double> memory)
        {
            if(model==null||relative==null||memory==null) throw new ArgumentNullException();
            if(!double.IsFinite(seconds)||seconds<0) throw new ArgumentException("Actual nonnegative accepted link time required.");
            model.RequirePins(relative);
            model.RequireKelvin(kelvin);
            double Read(string key) => memory.TryGetValue(Key(component,key),out double value)?value:0;
            void Set(string key,double value) => memory[Key(component,key)]=value;
            bool B(string key) => Read(key)!=0;
            if(seconds<Read("last-commit")) throw new ArgumentException("Actual link hybrid time must not move backward.");
            double supply=relative("VDD");
            bool wasShutdown=B("shutdown");
            bool shutdown=wasShutdown?kelvin>model.V("restartKelvin"):kelvin>=model.V("shutdownKelvin");
            bool powered=B("powered")?supply>model.V("powerOff"):supply>=model.V("powerOn");
            foreach(string pin in new[] {"D","DE","REN"})
            {
                bool state=model.Logic(relative(pin),supply,B(pin),out bool gray);
                Set(pin,state?1:0);
                if(gray) Set("gray-count",Read("gray-count")+1);
            }
            bool live=powered&&!shutdown;
            Set("powered",powered?1:0);
            Set("shutdown",shutdown?1:0);
            Set("driver-enabled",live&&B("DE")?1:0);
            Set("receiver-enabled",live&&!B("REN")?1:0);
            if(shutdown&&!wasShutdown) Set("trips",Read("trips")+1);
            if(!live)
            {
                Set("receiver",model.V("initialReceiver"));
                Set("candidate",model.V("initialReceiver"));
                Set("pending",0);
                Set("last-commit",seconds);
                return;
            }
            double common=(relative("A")+relative("B"))*.5;
            if(!B("REN")&&(common<model.V("commonModeLow")||common>model.V("commonModeHigh")))
                throw new InvalidOperationException("Actual enabled differential receiver common mode is outside retained support; no arbitrary output, clamp or standard compliance is invented.");
            bool desired=model.ReceiverDecision(relative("A")-relative("B"),B("candidate"));
            Set("decisions",Read("decisions")+1);
            if(desired!=B("candidate"))
            {
                Set("candidate",desired?1:0);
                Set("pending",desired!=B("receiver")?1:0);
                Set("due",seconds+model.V(desired?"receiverRise":"receiverFall"));
            }
            if(B("pending")&&Read("due")<=seconds)
            {
                Set("receiver",Read("candidate"));
                Set("pending",0);
                Set("transitions",Read("transitions")+1);
            }
            Set("last-commit",seconds);
        }
    }
}
