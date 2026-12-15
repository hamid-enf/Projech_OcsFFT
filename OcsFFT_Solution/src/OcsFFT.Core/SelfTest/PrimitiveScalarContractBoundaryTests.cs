using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PrimitiveScalarContractBoundaryTests
    {
        public static void Run()
        {
            ResistorLower();
            ResistorUpper();
            CapacitorLower();
            CapacitorUpper();
            InductorLower();
            InductorUpper();
            DriverLower();
            DriverUpper();
            PrimitiveUnits();
            PrimitiveExactness();
            PrimitiveFrequency();
            PrimitiveSupport();
            PrimitiveEvidence();
            ZeroPrimitive();
            SignedPrimitive();
            NullPrimitiveValue();
            DuplicateTerminal();
            MissingTerminal();
            UnknownTerminal();
            NullTerminalInventory();
            ExtraTerminal();
            ReorderedTerminals();
            AliasedNodesAllowed();
            CallerTerminalIsolation();
            SupportSnapshot();
            ScalarSourceSnapshot();
            PrimitiveReadOnlyFields();
            PrimitiveNoOpRoundtrip();
            PrimitiveChangedRoundtrip();
            SupportedNoOpRoundtrip();
            NoOpIsolation();
            SourceEnvelope();
            LossIdentity();
            LossIndependentOfPrimary();
            PrimaryIndependentOfLoss();
            BodyNotInferred();
            TextOrderIndependent();
        }
        private static ParameterSpec Value(AssemblyPrimitive kind,double value)
        {
            string unit=kind==AssemblyPrimitive.Resistor?"ohm":kind==AssemblyPrimitive.Capacitor?"F":kind==AssemblyPrimitive.Inductor?"H":"V";
            return ParameterSpec.Exact("coefficient",unit,value,Source);
        }
        private static AssemblyComponent At(AssemblyPrimitive kind,double value) => Primitive(kind,Value(kind,value));
        private static void ResistorLower()
        {
            var source=At(AssemblyPrimitive.Resistor,1e-6);
            Check(source.Value.Typ==1e-6,"resistor minimum supported nominal retained");
            Check(source.Value.Unit=="ohm","resistor minimum retains dimension");
            Reject(()=>At(AssemblyPrimitive.Resistor,1e-7),"resistor below constitutive minimum refused");
            Check(Reopen(source).Value.Typ==1e-6,"resistor minimum survives strict persistence");
        }
        private static void ResistorUpper()
        {
            var source=At(AssemblyPrimitive.Resistor,1e12);
            Check(source.Value.Typ==1e12,"resistor maximum supported nominal retained");
            Reject(()=>At(AssemblyPrimitive.Resistor,1e12+1),"resistor above constitutive maximum refused");
            Check(Reopen(source).Value.Typ==1e12,"resistor maximum survives strict persistence");
        }
        private static void CapacitorLower()
        {
            var source=At(AssemblyPrimitive.Capacitor,1e-15);
            Check(source.Value.Typ==1e-15,"capacitor minimum supported nominal retained");
            Check(source.Value.Unit=="F","capacitor minimum retains farad dimension");
            Reject(()=>At(AssemblyPrimitive.Capacitor,1e-16),"capacitor below constitutive minimum refused");
            Check(Reopen(source).Value.Typ==1e-15,"capacitor minimum survives strict persistence");
        }
        private static void CapacitorUpper()
        {
            var source=At(AssemblyPrimitive.Capacitor,1);
            Check(source.Value.Typ==1,"capacitor maximum supported nominal retained");
            Reject(()=>At(AssemblyPrimitive.Capacitor,1.001),"capacitor above constitutive maximum refused");
            Check(Reopen(source).Value.Typ==1,"capacitor maximum survives strict persistence");
        }
        private static void InductorLower()
        {
            var source=At(AssemblyPrimitive.Inductor,1e-12);
            Check(source.Value.Typ==1e-12,"inductor minimum supported nominal retained");
            Check(source.Value.Unit=="H","inductor minimum retains henry dimension");
            Reject(()=>At(AssemblyPrimitive.Inductor,1e-13),"inductor below constitutive minimum refused");
            Check(Reopen(source).Value.Typ==1e-12,"inductor minimum survives strict persistence");
        }
        private static void InductorUpper()
        {
            var source=At(AssemblyPrimitive.Inductor,100);
            Check(source.Value.Typ==100,"inductor maximum supported nominal retained");
            Reject(()=>At(AssemblyPrimitive.Inductor,100.001),"inductor above constitutive maximum refused");
            Check(Reopen(source).Value.Typ==100,"inductor maximum survives strict persistence");
        }
        private static void DriverLower()
        {
            // Fixture drive is explicitly one volt. A driver cannot lower its
            // declared support below that retained waveform's amplitude.
            Reject(()=>At(AssemblyPrimitive.VoltageDriver,1e-6),"driver declared support below retained drive refused");
            var source=At(AssemblyPrimitive.VoltageDriver,1);
            Check(source.Value.Typ==1,"driver support boundary equal to retained amplitude accepted");
            Check(source.Drive.Before==1,"driver support declaration does not clamp waveform");
            Check(source.Value.Unit=="V","driver support retains volt dimension");
        }
        private static void DriverUpper()
        {
            var source=At(AssemblyPrimitive.VoltageDriver,1000);
            Check(source.Value.Typ==1000,"driver maximum declared support retained");
            Reject(()=>At(AssemblyPrimitive.VoltageDriver,1000.001),"driver declared support beyond model maximum refused");
            Check(Reopen(source).Value.Typ==1000,"driver maximum support survives strict persistence");
            Check(source.Drive.During==1,"declared support is not the current drive amplitude");
        }
        private static void PrimitiveUnits()
        {
            Reject(()=>Primitive(AssemblyPrimitive.Resistor,ParameterSpec.Exact("R","V",10,Source)),"resistor refuses voltage dimension");
            Reject(()=>Primitive(AssemblyPrimitive.Capacitor,ParameterSpec.Exact("C","H",1e-6,Source)),"capacitor refuses inductance dimension");
            Reject(()=>Primitive(AssemblyPrimitive.Inductor,ParameterSpec.Exact("L","F",.001,Source)),"inductor refuses capacitance dimension");
            Reject(()=>Primitive(AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("V","A",10,Source)),"driver refuses current dimension");
        }
        private static void PrimitiveExactness()
        {
            Reject(()=>Primitive(parameter:new ParameterSpec("R","ohm",9,10,11,Source)),"primitive construction still requires exact input law");
            Check(Primitive().Value.IsExact,"ordinary retained primitive remains exact");
            Check(Primitive().Value.Provenance.UncertaintyPct==12,"exact primitive may retain evidence uncertainty without fabricated corners");
        }
        private static void PrimitiveFrequency()
        {
            var parameter=P().ValidWithinFrequency(1,1000);
            Reject(()=>Primitive(parameter:parameter),"scalar primitive cannot acquire frequency-dependent coefficient through metadata repair");
            Check(parameter.FrequencyValidity.Max==1000,"primitive refusal does not erase caller frequency claim");
            Check(parameter.Typ==10,"primitive refusal cannot rewrite caller nominal");
        }
        private static void PrimitiveSupport()
        {
            Reject(()=>Primitive(parameter:P().ValidWithin(11,100)),"primitive nominal below original support refused");
            Reject(()=>Primitive(parameter:P().ValidWithin(0,9)),"primitive nominal above original support refused");
            Check(Primitive(parameter:P().ValidWithin(10,10)).Value.Validity.Min==10,"primitive singleton support at nominal accepted");
            Check(Primitive(parameter:P().ValidWithin(null,100)).Value.Validity.Max==100,"primitive one-sided support accepted without relabeling");
        }
        private static void PrimitiveEvidence()
        {
            var parameter=ParameterSpec.Exact("R","ohm",10,new Provenance(SourceKind.UserDefined," "));
            Reject(()=>Primitive(parameter:parameter),"primitive without attributed scalar evidence refused");
            Check(Primitive().Value.Provenance.Reference==Source.Reference,"valid primitive retains scalar reference");
            Check(Primitive().BodyEvidence.Reference==Source.Reference,"valid primitive retains independent body reference");
        }
        private static void ZeroPrimitive()
        {
            foreach(var kind in Enum.GetValues<AssemblyPrimitive>())
                Reject(()=>At(kind,0),"existing positive primitive contract not relaxed to zero");
            Check(P(0).IsExact,"generic parameter can still represent explicit zero outside positive primitive law");
        }
        private static void SignedPrimitive()
        {
            foreach(var kind in Enum.GetValues<AssemblyPrimitive>())
                Reject(()=>At(kind,-1),"existing positive primitive contract not relaxed to negative values");
            Check(P(-1).Typ== -1,"generic parameter retains signed representability independent of primitive law");
        }
        private static void NullPrimitiveValue()
        {
            var source=Primitive();
            Reject(()=>new AssemblyComponent(source.Id,source.Primitive,null,source.SeriesOhms,source.Length,source.Width,source.Height,
                null,null,source.Drive,source.Environment,source.Pose,source.Terminals),"direct primitive construction cannot invent missing primary value");
            Check(source.Value.Typ==10,"null primary refusal leaves independent source intact");
        }
        private static void DuplicateTerminal()
        {
            var terminals=new[] {new KeyValuePair<string,string>("P","positive"),new KeyValuePair<string,string>("P","negative")};
            Reject(()=>Primitive(terminals:terminals),"duplicate physical terminal key refused");
            Check(terminals[0].Key=="P","terminal refusal does not rewrite caller key");
        }
        private static void MissingTerminal()
        {
            Reject(()=>Primitive(terminals:new Dictionary<string,string> {{"P","positive"}}),"missing negative terminal refused");
            Reject(()=>Primitive(terminals:Array.Empty<KeyValuePair<string,string>>()),"empty terminal inventory refused");
            Check(Primitive().Terminals.Count==2,"failed inventory cannot alter later independent terminal count");
        }
        private static void UnknownTerminal()
        {
            var terminals=new Dictionary<string,string> {{"P","positive"},{"X","negative"}};
            Reject(()=>Primitive(terminals:terminals),"unknown terminal cannot substitute declared negative pin");
            Check(terminals.ContainsKey("X"),"refusal cannot repair caller terminal labels silently");
        }
        private static void NullTerminalInventory()
        {
            var source=Primitive();
            Reject(()=>new AssemblyComponent(source.Id,source.Primitive,source.Value,source.SeriesOhms,source.Length,source.Width,source.Height,
                null,null,source.Drive,source.Environment,source.Pose,null),"direct constructor refuses null terminal authority");
            Check(source.Terminals["N"]=="negative","null-terminal refusal cannot alter independent mapping");
        }
        private static void ExtraTerminal()
        {
            var terminals=new Dictionary<string,string> {{"P","positive"},{"N","negative"},{"X","other"}};
            Reject(()=>Primitive(terminals:terminals),"extra terminal refused rather than silently omitted");
            Check(terminals.Count==3,"extra terminal refusal does not edit caller inventory");
        }
        private static void ReorderedTerminals()
        {
            var source=Primitive(terminals:new Dictionary<string,string> {{"N","negative"},{"P","positive"}});
            Check(source.Terminals.Count==2,"terminal insertion order not part of required pin coverage");
            Check(source.Terminals["P"]=="positive","reordered terminal inventory retains positive node");
            Check(source.Terminals["N"]=="negative","reordered terminal inventory retains negative node");
            Check(Reopen(source).Terminals["P"]=="positive","reordered mapping survives strict persistence");
        }
        private static void AliasedNodesAllowed()
        {
            var source=Primitive(terminals:new Dictionary<string,string> {{"P","same"},{"N","same"}});
            Check(source.Terminals["P"]==source.Terminals["N"],"explicit node alias remains representable without inventing graph changes");
            Check(source.PinIds.Count==2,"same-node alias does not merge physical pin identities");
            Check(Reopen(source).Terminals.Count==2,"node alias retains both terminal records on roundtrip");
        }
        private static void CallerTerminalIsolation()
        {
            var terminals=new Dictionary<string,string> {{"P","positive"},{"N","negative"}};
            var source=Primitive(terminals:terminals);
            terminals["P"]="other";
            terminals.Clear();
            Check(source.Terminals.Count==2,"caller terminal clear cannot erase retained mappings");
            Check(source.Terminals["P"]=="positive","caller terminal replacement cannot retarget positive node");
            Check(source.Terminals["N"]=="negative","caller terminal mutation cannot retarget negative node");
        }
        private static void SupportSnapshot()
        {
            var parameter=P().ValidWithin(null,100);
            var source=Primitive(parameter:parameter);
            parameter.Validity=null;
            Check(source.Value.Validity.Max==100,"primitive support snapshot survives caller clear");
            Check(!ReferenceEquals(source.Value,parameter),"primitive owns independent coefficient");
            source.Value.Validity=null;
            Check(parameter.Validity==null,"independent support clear cannot recreate caller metadata");
        }
        private static void ScalarSourceSnapshot()
        {
            var parameter=P();
            var source=Primitive(parameter:parameter);
            parameter.ValidWithinFrequency(1,1000);
            Check(source.Value.FrequencyValidity==null,"later caller frequency annotation cannot invalidate already captured primitive");
            Check(source.Value.Typ==10,"captured primitive nominal independent of caller annotation");
            Check(Reopen(source).Value.FrequencyValidity==null,"snapshot independence survives persistence");
        }
        private static void PrimitiveReadOnlyFields()
        {
            var source=Primitive();
            var fields=RetainedParameterEditor.Fields(source);
            Check(fields.Single().Value==10,"field query retains primary nominal");
            Check(source.Value.Typ==10,"field query cannot adopt a changed value");
            Check(source.Terminals["P"]=="positive","field query cannot retarget component");
            Check(source.Pose.Degrees==15,"field query cannot rotate component");
        }
        private static void PrimitiveNoOpRoundtrip()
        {
            foreach(var kind in Enum.GetValues<AssemblyPrimitive>())
            {
                var source=Primitive(kind);
                var next=RetainedParameterEditor.Apply(source,Array.Empty<RetainedParameterChange>(),"");
                Check(Text(next)==Text(source),"empty primitive edit retains exact portable record across all existing primitive kinds");
                Check(next.Primitive==kind,"empty primitive edit retains constitutive kind");
                Check(next.Value.Provenance.Reference==source.Value.Provenance.Reference,"empty primitive edit retains evidence");
            }
        }
        private static void PrimitiveChangedRoundtrip()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"changed primary");
            var copy=Reopen(next);
            Check(copy.Value.Typ==20,"changed primary survives portable roundtrip");
            Check(copy.Value.Provenance.Reference=="changed primary","changed primary evidence survives portable roundtrip");
            Check(copy.Terminals["P"]=="positive","changed primary roundtrip retains node authority");
            Check(copy.BodyEvidence.Reference==Source.Reference,"changed primary roundtrip retains independent body evidence");
        }
        private static void SupportedNoOpRoundtrip()
        {
            var source=Primitive(parameter:P().ValidWithin(null,null));
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,10)},"unchanged");
            var copy=Reopen(next);
            Check(copy.Value.Validity!=null,"unchanged supported primary survives second persistence boundary");
            Check(!copy.Value.Validity.Min.HasValue,"second persistence retains explicit open lower");
            Check(!copy.Value.Validity.Max.HasValue,"second persistence retains explicit open upper");
            Check(copy.Value.Provenance.Reference==Source.Reference,"unchanged supported primary keeps original evidence");
        }
        private static void NoOpIsolation()
        {
            var source=Primitive(parameter:P().ValidWithin(0,100));
            var next=RetainedParameterEditor.Apply(source,Array.Empty<RetainedParameterChange>(),"");
            next.Value.Validity=null;
            Check(source.Value.Validity.Max==100,"empty retained edit does not share mutable support metadata");
            Check(source.Value.Typ==10,"empty retained copy edit cannot alter original nominal");
            Check(source.Value.Provenance.Reference==Source.Reference,"empty retained copy edit cannot alter original attribution");
        }
        private static void SourceEnvelope()
        {
            var source=Primitive(AssemblyPrimitive.VoltageDriver);
            Check(source.Value.Typ>=Math.Abs(source.Drive.Before),"declared driver support covers initial amplitude");
            Check(source.Value.Typ>=Math.Abs(source.Drive.During),"declared driver support covers driven amplitude");
            Check(source.Value.Validity==null,"support envelope not confused with optional parameter validity annotation");
            Check(Reopen(source).Drive.Before==source.Drive.Before,"driver support metadata changes cannot alter waveform");
        }
        private static void LossIdentity()
        {
            var source=Primitive(AssemblyPrimitive.Inductor);
            var loss=RetainedParameterEditor.Fields(source).Single(f=>f.Key=="seriesOhms");
            Check(loss.Unit=="ohm","explicit loss retains ohm dimension");
            Check(loss.Value==.1,"explicit loss retains original value");
            Check(loss.Group=="Passive","explicit loss remains grouped with original primitive");
            Check(loss.Minimum==1e-6&&loss.Maximum==1e9,"explicit loss retains original supported bounds");
        }
        private static void LossIndependentOfPrimary()
        {
            var source=Primitive(AssemblyPrimitive.Inductor);
            var loss=RetainedParameterEditor.Fields(source).Single(f=>f.Key=="seriesOhms");
            var next=RetainedParameterEditor.Apply(source,new[] {new RetainedParameterChange(loss.Path,.2)},"loss only");
            Check(next.SeriesOhms==.2,"loss-only transaction changes explicit loss");
            Check(next.Value.Typ==.001,"loss-only transaction cannot change inductance");
            Check(next.Value.Provenance.Reference==Source.Reference,"loss-only transaction retains primary attribution");
            Check(next.BodyEvidence.Reference=="loss only","legacy loss honestly attributes shared body evidence slot");
        }
        private static void PrimaryIndependentOfLoss()
        {
            var source=Primitive(AssemblyPrimitive.Inductor);
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,.002)},"primary only");
            Check(next.Value.Typ==.002,"primary-only transaction changes inductance");
            Check(next.SeriesOhms==.1,"primary-only transaction cannot infer changed winding resistance");
            Check(next.BodyEvidence.Reference==Source.Reference,"primary-only transaction retains body attribution");
            Check(next.Value.Provenance.Reference=="primary only","primary-only transaction retains entered scalar attribution");
        }
        private static void BodyNotInferred()
        {
            var source=Primitive(AssemblyPrimitive.Capacitor);
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,2e-6)},"primary only");
            Check(next.Length==source.Length,"capacitance change cannot infer body length");
            Check(next.Width==source.Width,"capacitance change cannot infer body width");
            Check(next.Height==source.Height,"capacitance change cannot infer body height");
            Check(next.BodyMaterial==source.BodyMaterial,"capacitance change cannot infer body material");
            Check(next.LeadMaterial==source.LeadMaterial,"capacitance change cannot infer lead material");
        }
        private static void TextOrderIndependent()
        {
            var source=Primitive();
            var record=Object(Text(source));
            var value=record["value"].AsObject();
            var pairs=value.ToArray();
            value.Clear();
            foreach(var pair in pairs.Reverse())
                value.Add(pair.Key,pair.Value);
            var copy=PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString());
            Same(copy.Value,source.Value,"JSON property order cannot alter retained scalar");
            Check(copy.Terminals["N"]=="negative","property order cannot alter explicit node mapping");
        }
    }
}
