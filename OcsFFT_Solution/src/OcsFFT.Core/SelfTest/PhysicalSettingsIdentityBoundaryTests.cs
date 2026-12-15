using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalSettingsIdentityBoundaryTests
    {
        public static void Run()
        {
            Defaults();
            ValidId();
            DottedId();
            ReservedAlphabet();
            CaseDistinct();
            InvalidWhitespace();
            InvalidSeparator();
            InvalidControl();
            NullIdentity();
            EmptyIdentity();
            DuplicateIdentity();
            LookupPresent();
            LookupMissing();
            LookupEmpty();
            CallerArrayIsolation();
            CallerDictionaryIsolation();
            SortedInventory();
            MaximumCount();
            TooMany();
            InfiniteInitial();
            OnePassInitial();
            ThrowingInitial();
            SignedValues();
            ZeroValue();
            LowerValue();
            UpperValue();
            NonfiniteValue();
            IdentityPrecedesLookup();
        }
        private static void Defaults()
        {
            var value=Settings();
            Check(value.Step==.00001,"default physical step retained");
            Check(value.Duration==.001,"default physical duration retained");
            Check(value.InitialVolts.Count==0,"default initial inventory empty");
            Check(!value.UseNominalInfrastructure,"default infrastructure selection not promoted");
            Check(value.Initial(new NetId("missing"))==0,"unrecorded valid net defaults to explicit existing zero convention");
        }
        private static void ValidId()
        {
            var value=Settings(new[] {Initial("node",2)});
            Check(value.InitialVolts.Count==1,"one explicit initial identity retained");
            Check(value.InitialVolts["node"]==2,"explicit potential retained");
            Check(value.Initial(new NetId("node"))==2,"typed lookup resolves initial value");
            Check(value.Step==.00001,"initial metadata cannot alter timing");
        }
        private static void DottedId()
        {
            var value=Settings(new[] {Initial("owner.child.net",2)});
            Check(value.InitialVolts.ContainsKey("owner.child.net"),"dotted stable net identity accepted");
            Check(value.Initial(new NetId("owner.child.net"))==2,"dotted typed lookup remains exact");
            Check(value.Initial(new NetId("owner"))==0,"prefix cannot alias dotted net identity");
        }
        private static void ReservedAlphabet()
        {
            var value=Settings(new[] {Initial("$node_1-return.part",3)});
            Check(value.InitialVolts.Count==1,"complete existing stable alphabet accepted");
            Check(value.Initial(new NetId("$node_1-return.part"))==3,"dollar/underscore/hyphen/dot preserved");
            Check(value.InitialVolts.Keys.Single()=="$node_1-return.part","identity not normalized during storage");
        }
        private static void CaseDistinct()
        {
            var value=Settings(new[] {Initial("Net",1),Initial("net",2)});
            Check(value.InitialVolts.Count==2,"initial identities remain ordinal case-sensitive");
            Check(value.Initial(new NetId("Net"))==1,"uppercase initial value retained separately");
            Check(value.Initial(new NetId("net"))==2,"lowercase initial value retained separately");
            Check(value.Initial(new NetId("NET"))==0,"different case does not resolve to existing initial state");
        }
        private static void InvalidWhitespace()
        {
            Reject(()=>Settings(new[] {Initial("bad id",1)}),"space cannot enter initial identity before persistence");
            Reject(()=>Settings(new[] {Initial(" node",1)}),"leading identity whitespace refused");
            Reject(()=>Settings(new[] {Initial("node ",1)}),"trailing identity whitespace refused");
            Check(Settings().InitialVolts.Count==0,"invalid identity cannot leak into later settings");
        }
        private static void InvalidSeparator()
        {
            Reject(()=>Settings(new[] {Initial("bad/id",1)}),"slash initial identity refused at constructor boundary");
            Reject(()=>Settings(new[] {Initial("bad|id",1)}),"field separator initial identity refused");
            Reject(()=>Settings(new[] {Initial("bad:id",1)}),"colon initial identity refused");
            Reject(()=>Settings(new[] {Initial("bad\"id",1)}),"quote initial identity refused");
        }
        private static void InvalidControl()
        {
            Reject(()=>Settings(new[] {Initial("bad\nid",1)}),"newline cannot enter initial identity");
            Reject(()=>Settings(new[] {Initial("bad\rid",1)}),"carriage return cannot enter initial identity");
            Reject(()=>Settings(new[] {Initial("bad\tid",1)}),"tab cannot enter initial identity");
            Reject(()=>Settings(new[] {Initial("bad\0id",1)}),"NUL cannot enter initial identity");
        }
        private static void NullIdentity()
        {
            Reject(()=>Settings(new[] {Initial(null,1)}),"null initial identity refused");
            Reject(()=>Settings(new[] {Initial("valid",1),Initial(null,2)}),"later null initial identity refuses whole construction");
            Check(Settings().InitialVolts.Count==0,"null identity refusal has no shared inventory side effect");
        }
        private static void EmptyIdentity()
        {
            Reject(()=>Settings(new[] {Initial("",1)}),"empty initial identity refused");
            Reject(()=>Settings(new[] {Initial(" ",1)}),"blank initial identity refused");
            Reject(()=>Settings(new[] {Initial(new string('x',301),1)}),"initial identity length support enforced");
            Check(Settings(new[] {Initial(new string('x',300),1)}).InitialVolts.Count==1,"maximum supported identity length accepted");
        }
        private static void DuplicateIdentity()
        {
            Reject(()=>Settings(new[] {Initial("same",1),Initial("same",2)}),"duplicate initial identity cannot last-write-win");
            Reject(()=>Settings(new[] {Initial("same",1),Initial("same",1)}),"equal duplicate initial values still refused");
            Check(Settings(new[] {Initial("same",1)}).InitialVolts["same"]==1,"valid initial remains usable after duplicate refusal");
        }
        private static void LookupPresent()
        {
            var value=Settings(new[] {Initial("node",-3)});
            Check(value.Initial(new NetId("node"))== -3,"present lookup retains signed potential");
            Check(value.InitialVolts["node"]== -3,"typed lookup cannot rewrite stored value");
            Check(value.InitialVolts.Count==1,"typed lookup cannot append record");
        }
        private static void LookupMissing()
        {
            var value=Settings(new[] {Initial("present",2)});
            Check(value.Initial(new NetId("missing"))==0,"missing valid net uses zero initial convention");
            Check(!value.InitialVolts.ContainsKey("missing"),"missing lookup does not insert implicit state into inventory");
            Check(value.InitialVolts.Count==1,"missing lookup does not grow explicit inventory");
        }
        private static void LookupEmpty()
        {
            var empty=Settings();
            var populated=Settings(new[] {Initial("node",1)});
            Reject(()=>empty.Initial(default(NetId)),"empty identity lookup refused even for empty settings");
            Reject(()=>populated.Initial(default(NetId)),"empty identity lookup refused for populated settings");
            Check(populated.InitialVolts["node"]==1,"invalid lookup cannot alter stored value");
        }
        private static void CallerArrayIsolation()
        {
            var initial=new[] {Initial("node",1)};
            var value=Settings(initial);
            initial[0]=Initial("other",2);
            Check(value.InitialVolts["node"]==1,"caller array replacement cannot change stored initial");
            Check(!value.InitialVolts.ContainsKey("other"),"caller array cannot append alternate identity");
            Check(value.InitialVolts.Count==1,"caller array mutation cannot change inventory count");
        }
        private static void CallerDictionaryIsolation()
        {
            var initial=new Dictionary<string,double> {{"node",1}};
            var value=Settings(initial);
            initial["node"]=2;
            initial.Clear();
            Check(value.InitialVolts["node"]==1,"caller dictionary mutation cannot rewrite copied state");
            Check(value.InitialVolts.Count==1,"caller dictionary clear cannot erase copied state");
        }
        private static void SortedInventory()
        {
            var value=Settings(new[] {Initial("z",1),Initial("A",2),Initial("a",3)});
            Check(value.InitialVolts.Keys.SequenceEqual(new[] {"A","a","z"}),"explicit initials sorted ordinally for persistence");
            Check(value.InitialVolts["A"]==2,"sorting cannot exchange upper-case value");
            Check(value.InitialVolts["a"]==3,"sorting cannot exchange lower-case value");
            Check(value.InitialVolts["z"]==1,"sorting cannot exchange last value");
        }
        private static void MaximumCount()
        {
            var value=Settings(Enumerable.Range(0,64).Select(i=>Initial("net."+i,i)));
            Check(value.InitialVolts.Count==64,"maximum explicit nodal budget accepted");
            Check(value.Initial(new NetId("net.0"))==0,"first maximum-budget value retained");
            Check(value.Initial(new NetId("net.63"))==63,"last maximum-budget value retained");
        }
        private static void TooMany()
        {
            var initial=new Producer<KeyValuePair<string,double>>(i=>Initial("net."+i,i),65);
            Reject(()=>Settings(initial),"65th initial condition refused");
            Check(initial.Reads==65,"initial producer stops at first excess item");
            Check(initial.Disposed,"over-budget initial producer disposed");
            Check(initial.Enumerations==1,"over-budget initial producer consumed once");
        }
        private static void InfiniteInitial()
        {
            var initial=new Producer<KeyValuePair<string,double>>(i=>Initial("net."+i,i));
            Reject(()=>Settings(initial),"unbounded initial producer cannot exhaust memory");
            Check(initial.Reads==65,"unbounded initial producer bounded by shared node budget");
            Check(initial.Disposed,"unbounded initial producer disposed after refusal");
        }
        private static void OnePassInitial()
        {
            var initial=new Producer<KeyValuePair<string,double>>(i=>Initial("net."+i,i),2);
            var value=Settings(initial);
            Check(value.InitialVolts.Count==2,"one-pass initial inventory accepted");
            Check(initial.Reads==2,"one-pass initial inventory read exactly");
            Check(initial.Enumerations==1,"initial inventory not re-enumerated");
            Check(initial.Disposed,"successful initial producer disposed");
        }
        private static void ThrowingInitial()
        {
            var initial=new Producer<KeyValuePair<string,double>>(i=>Initial("net."+i,i),2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Settings(initial),"initial producer failure propagates");
            Check(initial.Reads==2,"throwing initial producer stops at failure");
            Check(initial.Disposed,"throwing initial producer disposed");
        }
        private static void SignedValues()
        {
            var value=Settings(new[] {Initial("positive",3),Initial("negative",-3)});
            Check(value.Initial(new NetId("positive"))==3,"positive initial potential retained");
            Check(value.Initial(new NetId("negative"))== -3,"negative initial potential retained");
            Check(value.InitialVolts.Count==2,"signed values do not merge nodes");
        }
        private static void ZeroValue()
        {
            var value=Settings(new[] {Initial("zero",0)});
            Check(value.InitialVolts.ContainsKey("zero"),"explicit zero remains recorded not omitted");
            Check(value.Initial(new NetId("zero"))==0,"explicit zero lookup returns zero");
            Check(value.InitialVolts.Count==1,"explicit zero distinct from empty inventory");
        }
        private static void LowerValue()
        {
            Check(Settings(new[] {Initial("node",-1000)}).Initial(new NetId("node"))== -1000,"minimum supported initial potential accepted");
            Reject(()=>Settings(new[] {Initial("node",-1000.001)}),"potential below supported initial range refused");
        }
        private static void UpperValue()
        {
            Check(Settings(new[] {Initial("node",1000)}).Initial(new NetId("node"))==1000,"maximum supported initial potential accepted");
            Reject(()=>Settings(new[] {Initial("node",1000.001)}),"potential above supported initial range refused");
        }
        private static void NonfiniteValue()
        {
            Reject(()=>Settings(new[] {Initial("node",double.NaN)}),"NaN initial potential refused");
            Reject(()=>Settings(new[] {Initial("node",double.PositiveInfinity)}),"infinite initial potential refused");
            Reject(()=>Settings(new[] {Initial("node",double.NegativeInfinity)}),"negative infinite initial potential refused");
        }
        private static void IdentityPrecedesLookup()
        {
            var value=Settings(new[] {Initial("valid",1)});
            Reject(()=>value.WithInitial(default(NetId),2),"empty typed identity cannot be introduced by functional update");
            Check(value.InitialVolts.Count==1,"invalid identity update cannot append state");
            Check(value.Initial(new NetId("valid"))==1,"invalid update cannot rewrite existing state");
            Check(value.Initial(new NetId("missing"))==0,"valid missing lookup convention remains unchanged");
        }
    }
}
