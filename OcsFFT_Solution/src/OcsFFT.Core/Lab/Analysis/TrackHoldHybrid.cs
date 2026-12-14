using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class TrackHoldHybrid
    {
        public static string Key(string id,string key) => id+".track-hold."+key;
        public static int Command(AssemblyMemory memory,string id) => (int)memory.Get(Key(id,"command"),-1);
        public static void Initialize(string id,Dictionary<string,double> memory)
        {
            memory[Key(id,"command")]=-1;
            foreach(string key in new[] {"powered","TRACK","gray-count","changes","last-commit"}) memory[Key(id,key)]=0;
        }
        public static void Commit(TrackHoldModel m,string id,double seconds,Func<string,double> relative,Dictionary<string,double> memory)
        {
            m.RequirePins(relative);
            double Read(string key) => memory.TryGetValue(Key(id,key),out double value)?value:0;
            void Set(string key,double value) => memory[Key(id,key)]=value;
            if(!double.IsFinite(seconds)||seconds<Read("last-commit")) throw new ArgumentException("Monotone actual accepted track/hold time required.");
            bool powered=Read("powered")!=0?relative("VDD")>m.V("powerOff"):relative("VDD")>=m.V("powerOn");
            bool track=m.Logic(relative("TRACK"),relative("VDD"),Read("TRACK")!=0,out bool gray);
            int command=powered?(track?1:0):-1;
            if(gray) Set("gray-count",Read("gray-count")+1);
            if(command!=Read("command")) Set("changes",Read("changes")+1);
            Set("command",command);
            Set("TRACK",track?1:0);
            Set("powered",powered?1:0);
            Set("last-commit",seconds);
        }
    }
}
