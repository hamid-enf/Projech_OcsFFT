using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
static class Program
{
    static int passed, failed;
    static void Check(bool value,string name) { Console.WriteLine((value?"[PASS] ":"[FAIL] ")+name);if(value)passed++;else failed++; }
    static ushort Sample(int i) { return (ushort)((i<65535?1:i<65536?2:i<131073?3:i<199999?4:5) | ((i&1)!=0?0x1000:0)); }
    static bool Throws(Action a) { try { a();return false; } catch(ArgumentException) { return true; } }
    static int Main(string[] args)
    {
        var words=new ushort[200000];for(int i=0;i<words.Length;i++)words[i]=Sample(i);
        bool refused=Throws(delegate { LogicBlock.CompactMasked(words,0xff); });
        Check(refused,"legacy whole-block compaction refuses unrepresentable late transitions");
        var lateOnly=new ushort[131100];for(int i=131073;i<lateOnly.Length;i++)lateOnly[i]=1;
        Check(Throws(delegate {LogicBlock.CompactMasked(lateOnly,0xffff);}),
            "transition at 131073 cannot silently become plausible offset 1");
        var forged=new List<KeyValuePair<ushort,ushort>> {new KeyValuePair<ushort,ushort>(0,0),new KeyValuePair<ushort,ushort>(1,1)};
        var plausible=LogicBlock.Parse(LogicBlock.BuildBlock(0,LogicBlock.FlagRunLength,0,(uint)lateOnly.Length,1000000,forged)).Expand();
        Check(plausible[1]==1 && lateOnly[1]==0,
            "a structurally legal offset alone cannot prove semantic continuity");
        var quiet=new ushort[140000];for(int i=0;i<quiet.Length;i++)quiet[i]=(ushort)(7|((i&1)!=0?0x1000:0));
        bool quietOk=false;
        try { var qp=LogicBlock.CompactMasked(quiet,0xff); quietOk=qp.Count==1 && qp[0].Key==0 && qp[0].Value==7; }
        catch(ArgumentException) { quietOk=false; }
        Check(quietOk,"long masked quiet block remains supported");
        MethodInfo prefix=typeof(LogicBlock).GetMethod("CompactMaskedPrefix", BindingFlags.Public|BindingFlags.Static);
        bool api=prefix!=null,oracle=api,roundtrip=api,validate=api;int at=0,blocks=0;
        if(api)
        {
            while(at<words.Length && blocks<16)
            {
                object[] call={words,at,words.Length-at,(ushort)0xff,3,0};
                var pairs=(List<KeyValuePair<ushort,ushort>>)prefix.Invoke(null,call);int covered=(int)call[5];
                if(covered<=0 || covered>words.Length-at || pairs.Count==0 || pairs.Count>3) {oracle=false;break;}
                int p=0;for(int i=0;i<covered;i++) {while(p+1<pairs.Count && pairs[p+1].Key<=i)p++;if(pairs[p].Value!=(words[at+i]&0xff)) {oracle=false;break;} }
                for(int i=0;i<pairs.Count;i++) if((i==0&&pairs[i].Key!=0)||(i>0&&pairs[i].Key<=pairs[i-1].Key)||pairs[i].Key>=covered)oracle=false;
                try {
                    byte[] wire=LogicBlock.BuildBlock(blocks,LogicBlock.FlagRunLength,(uint)at,(uint)covered,1000000,pairs);
                    ushort[] expanded=LogicBlock.Parse(wire).Expand();
                    for(int i=0;i<covered;i++) if(expanded[i]!=(words[at+i]&0xff)) {roundtrip=false;break;}
                } catch(ArgumentException) { roundtrip=false;oracle=false;break; }
                at+=covered;blocks++;
            }
            oracle &= at==words.Length && blocks>=2;
            try { prefix.Invoke(null,new object[]{words,0,words.Length,(ushort)0xff,0,0});validate=false; }
            catch(TargetInvocationException ex) { validate &= ex.InnerException is ArgumentOutOfRangeException; }
        }
        Check(api && oracle,"prefix compaction preserves every masked word across pair and 16-bit boundaries");
        Check(api && roundtrip && at==words.Length,"host prefix blocks frame and parse without changing samples");
        Check(api && validate,"prefix API rejects zero pair capacity rather than silently failing to advance");
        bool bounds=api, empty=api;
        if(api) {
            object[] noSamples={words,words.Length,0,(ushort)0,1,-1};
            var result=(List<KeyValuePair<ushort,ushort>>)prefix.Invoke(null,noSamples);
            empty=result.Count==0 && (int)noSamples[5]==0;
            foreach(object[] bad in new[]{ new object[]{words,-1,1,(ushort)0,1,0},
                new object[]{words,words.Length,1,(ushort)0,1,0},new object[]{words,1,int.MaxValue,(ushort)0,1,0} }) {
                try {prefix.Invoke(null,bad);bounds=false;} catch(TargetInvocationException ex){bounds &= ex.InnerException is ArgumentOutOfRangeException;}
            }
        }
        Check(api && empty && bounds,"prefix validates slice bounds and supports an empty final slice");
        bool randomOk=api;
        if(api) {
            var rng=new Random(0x1357);var data=new ushort[200000];
            for(int trial=0;trial<160 && randomOk;trial++) {
                int length=rng.Next(65536,data.Length+1), next=rng.Next(1,90001),cap=rng.Next(1,5);
                ushort value=(ushort)rng.Next(16);
                for(int i=0;i<length;i++) {
                    if(i==next) {value=(ushort)(value^1);next+=rng.Next(1,90001);}
                    data[i]=(ushort)(value|((i&1)!=0?0x1000:0));
                }
                int pos=0,loops=0;
                while(pos<length && loops++<100 && randomOk) {
                    object[] call={data,pos,length-pos,(ushort)15,cap,0};
                    var pairs=(List<KeyValuePair<ushort,ushort>>)prefix.Invoke(null,call);int covered=(int)call[5];
                    if(covered<=0 || covered>length-pos || pairs.Count<1 || pairs.Count>cap || pairs[0].Key!=0){randomOk=false;break;}
                    for(int i=1;i<pairs.Count;i++)if(pairs[i].Key<=pairs[i-1].Key || pairs[i].Key>=covered)randomOk=false;
                    int p=0;for(int i=0;i<covered && randomOk;i++) {
                        while(p+1<pairs.Count && pairs[p+1].Key<=i)p++;
                        if(pairs[p].Value!=(data[pos+i]&15))randomOk=false;
                    }
                    pos+=covered;
                }
                if(pos!=length)randomOk=false;
            }
        }
        Check(randomOk,"160 seeded host long-run streams match an independent sample oracle");
        bool fw=true;int total=0,records=0;
        try {
            using(var br=new BinaryReader(File.OpenRead(args[0])))
            while(br.BaseStream.Position<br.BaseStream.Length)
            {
                int len=br.ReadInt32(); if(len<17 || len>64) {fw=false;break;}
                byte[] raw=br.ReadBytes(len);if(raw.Length!=len) {fw=false;break;}
                LogicBlock b=LogicBlock.Parse(raw);ushort[] x=b.Expand();
                if(b.Header.First!=(uint)total || x.Length>words.Length-total) {fw=false;break;}
                for(int i=0;i<x.Length;i++)if(x[i]!=(Sample(total+i)&0xff)){fw=false;break;}
                total+=x.Length;records++;
            }
        } catch(Exception ex) { Console.WriteLine("C-wire parse: "+ex.GetType().Name+" "+ex.Message);fw=false; }
        Check(fw && total==words.Length && records>=2,"C firmware blocks parse in actual PC code with no missing or shifted transition");
        Console.WriteLine("HOST LONG-RUN COMPACT: "+passed+" passed / "+failed+" failed (synthetic, no hardware)");return failed==0?0:1;
    }
}
