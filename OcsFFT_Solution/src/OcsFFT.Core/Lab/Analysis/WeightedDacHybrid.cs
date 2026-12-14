using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class WeightedDacHybrid
    {
        public static string Key(string id,string key) => id+".weighted-dac."+key;
        public static int Word(AssemblyMemory memory,string id) => (int)memory.Get(Key(id,"word"),-1);
        public static void Initialize(string id,Dictionary<string,double> memory)
        {
            memory[Key(id,"word")]=-1;
            foreach(string key in new[] {"powered","EN","D0","D1","D2","D3","gray-count","changes","last-commit"}) memory[Key(id,key)]=0;
        }
        public static void Commit(WeightedDacModel m,string id,double seconds,Func<string,double> relative,Dictionary<string,double> memory)
        {
            m.RequirePins(relative);
            double Read(string key) => memory.TryGetValue(Key(id,key),out double value)?value:0;
            void Set(string key,double value) => memory[Key(id,key)]=value;
            if(!double.IsFinite(seconds)||seconds<Read("last-commit")) throw new ArgumentException("Monotone actual accepted weighted DAC time required.");
            double supply=relative("VDD");
            bool powered=Read("powered")!=0?supply>m.V("powerOff"):supply>=m.V("powerOn");
            foreach(string pin in new[] {"EN","D0","D1","D2","D3"})
            {
                bool bit=m.Logic(relative(pin),supply,Read(pin)!=0,out bool gray);
                Set(pin,bit?1:0);
                if(gray) Set("gray-count",Read("gray-count")+1);
            }
            int selection=powered?0:-1;
            if(powered)
            {
                if(Read("EN")!=0) selection|=16;
                for(int bit=0;bit<4;bit++) if(Read("D"+bit)!=0) selection|=1<<bit;
            }
            if(selection!=Read("word")) Set("changes",Read("changes")+1);
            Set("word",selection);
            Set("powered",powered?1:0);
            Set("last-commit",seconds);
        }
    }
}
