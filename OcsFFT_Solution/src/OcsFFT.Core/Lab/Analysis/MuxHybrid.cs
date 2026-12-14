using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class MuxHybrid
    {
        public static string Key(string id,string key) => id+".mux."+key;
        public static int Selection(AssemblyMemory memory,string id) => (int)memory.Get(Key(id,"selection"),-1);
        public static void Initialize(string id,Dictionary<string,double> memory)
        {
            memory[Key(id,"selection")]=-1;
            foreach(string key in new[] {"powered","EN","S0","S1","gray-count","changes","last-commit"}) memory[Key(id,key)]=0;
        }
        public static void Commit(AnalogMultiplexerModel m,string id,double seconds,Func<string,double> relative,Dictionary<string,double> memory)
        {
            m.RequirePins(relative);
            double Read(string key) => memory.TryGetValue(Key(id,key),out double value)?value:0;
            void Set(string key,double value) => memory[Key(id,key)]=value;
            if(!double.IsFinite(seconds)||seconds<Read("last-commit")) throw new ArgumentException("Monotone actual accepted mux time required.");
            double supply=relative("VDD");
            bool powered=Read("powered")!=0?supply>m.V("powerOff"):supply>=m.V("powerOn");
            foreach(string pin in new[] {"EN","S0","S1"})
            {
                bool bit=m.Logic(relative(pin),supply,Read(pin)!=0,out bool gray);
                Set(pin,bit?1:0);
                if(gray) Set("gray-count",Read("gray-count")+1);
            }
            int selection=powered&&Read("EN")!=0?(Read("S0")!=0?1:0)+(Read("S1")!=0?2:0):-1;
            if(selection!=Read("selection")) Set("changes",Read("changes")+1);
            Set("selection",selection);
            Set("powered",powered?1:0);
            Set("last-commit",seconds);
        }
    }
}
