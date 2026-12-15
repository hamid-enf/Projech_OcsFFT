using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalSettingsEditTests
    {
        private static readonly NetId Signal=CircuitReviewFixture.Signal;
        private static readonly NetId Return=CircuitReviewFixture.Return;
        public static void Run()
        {
            DefaultSettings();
            TimingIsImmutable();
            TimingRefusals();
            InitialConditionsAreCopied();
            InitialConditionIdentityRefusals();
            InitialConditionValueRefusals();
            GroundInitialCondition();
            MissingNetInitialCondition();
            WithInitialPreservesPolicy();
            PrunePreservesSurvivingValues();
            SetSettingsIsTransactional();
            InvalidSetSettingsIsTransactional();
            DatumChangeIsExplicit();
            DatumChangeClearsOnlyNewReferenceInitial();
            RemovePrunesDeletedNetInitials();
            MergePreservesDestinationInitial();
            MergeConflictingInitialsRequireConsent();
            SplitCopiesOriginalInitial();
            InitialInventoryBoundary();
        }
        private static KeyValuePair<string,double> Initial(NetId net,double value)
        {
            return new KeyValuePair<string,double>(net.Value,value);
        }
        private static LabProject Project()
        {
            var p=CircuitReviewFixture.Create();
            p.Graph.Connect(PinId.Of(CircuitReviewFixture.Second,"N"),Return);
            return p;
        }
        private static void DefaultSettings()
        {
            var settings=new ProjectPhysicalSettings();
            SelfTestHost.Check(settings.Step==.00001&&settings.Duration==.001,"physical settings: established default run timing preserved");
            SelfTestHost.Check(!settings.UseNominalInfrastructure,"physical settings: nominal infrastructure is never enabled implicitly");
            SelfTestHost.Check(settings.InitialVolts.Count==0,"physical settings: no hidden nonzero initial conditions");
            SelfTestHost.Check(settings.Initial(Signal)==0,"physical settings: unspecified actual net starts at zero");
            settings.Validate(Project().Graph);
            SelfTestHost.Check(settings.InitialVolts.Count==0,"physical settings: validation does not materialize default initial entries");
        }
        private static void TimingIsImmutable()
        {
            var original=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,2)},useNominalInfrastructure:true);
            var next=original.WithTiming(.00002,.002);
            SelfTestHost.Check(next.Step==.00002&&next.Duration==.002,"physical timing: explicit replacement timing retained");
            SelfTestHost.Check(next.Initial(Signal)==2,"physical timing: changing timing preserves explicit initial voltage");
            SelfTestHost.Check(next.UseNominalInfrastructure,"physical timing: changing timing preserves explicit infrastructure policy");
            SelfTestHost.Check(original.Step==.00001&&original.Duration==.001,"physical timing: original timing remains unchanged");
            SelfTestHost.Check(!ReferenceEquals(original,next),"physical timing: immutable timing update returns independent settings");
        }
        private static void TimingRefusals()
        {
            foreach(double invalid in new[] {0,-.001,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(invalid,.001),"physical timing: invalid maximum step refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(.00001,invalid),"physical timing: invalid duration refused");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(1e-12,.001),"physical timing: unsupported or excessive subresolution grid refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(.00001,11),"physical timing: duration beyond supported clock refused");
            var original=new ProjectPhysicalSettings();
            SelfTestHost.CheckThrows<ArgumentException>(()=>original.WithTiming(double.NaN,.001),"physical timing: immutable update uses same preflight as constructor");
            SelfTestHost.Check(original.Step==.00001,"physical timing: failed timing update preserves original");
        }
        private static void InitialConditionsAreCopied()
        {
            var entries=new List<KeyValuePair<string,double>> {Initial(Signal,2),Initial(Return,-1)};
            var settings=new ProjectPhysicalSettings(initial:entries);
            entries[0]=Initial(Signal,9);
            entries.Clear();
            SelfTestHost.Check(settings.InitialVolts.Count==2,"physical initials: caller collection clear cannot erase retained records");
            SelfTestHost.Check(settings.Initial(Signal)==2&&settings.Initial(Return)==-1,"physical initials: caller replacement cannot alter retained values");
            SelfTestHost.Check(settings.InitialVolts.Keys.SequenceEqual(settings.InitialVolts.Keys.OrderBy(k=>k,StringComparer.Ordinal)),"physical initials: stable ordinal key inventory");
            settings.Validate(Project().Graph);
            SelfTestHost.Check(settings.Initial(Signal)==2,"physical initials: validation is read-only");
        }
        private static void InitialConditionIdentityRefusals()
        {
            foreach(string key in new[] {null,""," ",new string('x',301)})
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(initial:new[] {new KeyValuePair<string,double>(key,0)}),"physical initial identity: missing or over-budget identity refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(initial:new[] {Initial(Signal,1),Initial(Signal,2)}),"physical initial identity: duplicate explicit initial records refused");
            var settings=new ProjectPhysicalSettings();
            SelfTestHost.CheckThrows<ArgumentException>(()=>settings.WithInitial(default(NetId),0),"physical initial identity: empty typed identity refused on update");
            SelfTestHost.Check(settings.InitialVolts.Count==0,"physical initial identity: rejected update creates no record");
        }
        private static void InitialConditionValueRefusals()
        {
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,1000.001,-1000.001})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(initial:new[] {Initial(Signal,value)}),"physical initial voltage: nonfinite or unsupported value refused");
                var original=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,1)});
                SelfTestHost.CheckThrows<ArgumentException>(()=>original.WithInitial(Signal,value),"physical initial voltage: immutable update enforces same support");
                SelfTestHost.Check(original.Initial(Signal)==1,"physical initial voltage: rejected update retains previous value");
            }
            var boundaries=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,1000),Initial(Return,-1000)});
            SelfTestHost.Check(boundaries.Initial(Signal)==1000&&boundaries.Initial(Return)==-1000,"physical initial voltage: exact supported endpoints retained");
        }
        private static void GroundInitialCondition()
        {
            var p=Project();
            p.Graph.Net(Return).IsGround=true;
            var valid=new ProjectPhysicalSettings(initial:new[] {Initial(Return,0)});
            valid.Validate(p.Graph);
            SelfTestHost.Check(valid.Initial(Return)==0,"physical initial datum: explicit zero reference is valid");
            var invalid=valid.WithInitial(Return,.1);
            SelfTestHost.CheckThrows<ArgumentException>(()=>invalid.Validate(p.Graph),"physical initial datum: nonzero reference potential refused");
            SelfTestHost.Check(p.Graph.Net(Return).IsGround,"physical initial datum: refusal cannot alter ground flag");
        }
        private static void MissingNetInitialCondition()
        {
            var p=Project();
            var missing=new NetId("missing.net");
            var settings=new ProjectPhysicalSettings(initial:new[] {Initial(missing,1)});
            SelfTestHost.CheckThrows<ArgumentException>(()=>settings.Validate(p.Graph),"physical initial graph: record cannot name nonexistent net");
            SelfTestHost.Check(p.Graph.Net(missing)==null,"physical initial graph: validation does not create missing net");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>settings.Validate(null),"physical initial graph: null graph refused");
        }
        private static void WithInitialPreservesPolicy()
        {
            var original=new ProjectPhysicalSettings(.00002,.002,new[] {Initial(Signal,1)},true);
            var updated=original.WithInitial(Return,2);
            SelfTestHost.Check(updated.Step==original.Step&&updated.Duration==original.Duration,"physical initial update: timing preserved");
            SelfTestHost.Check(updated.UseNominalInfrastructure,"physical initial update: explicit nominal policy preserved");
            SelfTestHost.Check(updated.Initial(Signal)==1&&updated.Initial(Return)==2,"physical initial update: unrelated values retained while adding target");
            SelfTestHost.Check(original.Initial(Return)==0&&original.InitialVolts.Count==1,"physical initial update: original remains unchanged");
            var overwritten=updated.WithInitial(Signal,3);
            SelfTestHost.Check(overwritten.InitialVolts.Count==2&&overwritten.Initial(Signal)==3,"physical initial update: explicit overwrite does not duplicate key");
            SelfTestHost.Check(updated.Initial(Signal)==1,"physical initial update: overwrite leaves earlier settings intact");
        }
        private static void PrunePreservesSurvivingValues()
        {
            var p=Project();
            var absent=new NetId("absent");
            var settings=new ProjectPhysicalSettings(.00002,.002,new[] {Initial(Signal,2),Initial(absent,3)},true);
            var pruned=settings.Prune(p.Graph);
            SelfTestHost.Check(pruned.InitialVolts.Count==1&&pruned.Initial(Signal)==2,"physical initial prune: only missing-net records removed");
            SelfTestHost.Check(pruned.Step==settings.Step&&pruned.Duration==settings.Duration&&pruned.UseNominalInfrastructure,"physical initial prune: timing and policy preserved");
            SelfTestHost.Check(settings.InitialVolts.Count==2,"physical initial prune: original settings retain original inventory");
            pruned.Validate(p.Graph);
            SelfTestHost.Check(pruned.Initial(absent)==0,"physical initial prune: missing entry returns established default");
        }
        private static void SetSettingsIsTransactional()
        {
            var source=Project();
            string saved=source.ToJson();
            var settings=new ProjectPhysicalSettings(.00002,.002,new[] {Initial(Signal,2)},true);
            var after=ProjectPhysicalEdits.SetSettings(source,settings);
            SelfTestHost.Check(after.PhysicalSettings.Step==.00002&&after.PhysicalSettings.Initial(Signal)==2,"physical settings edit: returned project adopts explicit settings");
            SelfTestHost.Check(after.PhysicalSettings.UseNominalInfrastructure,"physical settings edit: explicit nominal policy adopted");
            SelfTestHost.Check(source.ToJson()==saved,"physical settings edit: source document remains exact");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(CircuitReviewFixture.First,"P"))==Signal,"physical settings edit: setting voltage does not rewire graph");
            SelfTestHost.Check(LabProject.FromJson(after.ToJson()).Ok,"physical settings edit: adopted settings survive strict reopen");
        }
        private static void InvalidSetSettingsIsTransactional()
        {
            var source=Project();
            string saved=source.ToJson();
            var settings=new ProjectPhysicalSettings(initial:new[] {Initial(new NetId("missing"),2)});
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.SetSettings(source,settings),"physical settings refusal: missing-net initial blocks whole adoption");
            SelfTestHost.Check(source.ToJson()==saved,"physical settings refusal: invalid settings cannot leak into source");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalEdits.SetSettings(source,null),"physical settings refusal: null settings refused");
            SelfTestHost.Check(source.ToJson()==saved,"physical settings refusal: null settings refusal also preserves source");
        }
        private static void DatumChangeIsExplicit()
        {
            var source=Project();
            source.Graph.Net(Return).IsGround=true;
            string saved=source.ToJson();
            var after=ProjectPhysicalEdits.SetDatum(source,Signal);
            SelfTestHost.Check(after.Graph.Net(Signal).IsGround&&!after.Graph.Net(Return).IsGround,"physical datum: requested net becomes sole explicit reference");
            SelfTestHost.Check(after.Graph.Nets.Count(n=>n.IsGround)==1,"physical datum: no hidden second reference remains");
            SelfTestHost.Check(source.ToJson()==saved,"physical datum: original reference remains intact in source");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.SetDatum(source,new NetId("missing")),"physical datum: missing reference identity refused");
            SelfTestHost.Check(source.ToJson()==saved,"physical datum: rejected change cannot alter existing reference");
        }
        private static void DatumChangeClearsOnlyNewReferenceInitial()
        {
            var source=Project();
            source.PhysicalSettings=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,2),Initial(Return,3)},useNominalInfrastructure:true);
            var after=ProjectPhysicalEdits.SetDatum(source,Signal);
            SelfTestHost.Check(after.PhysicalSettings.Initial(Signal)==0,"physical datum initial: newly selected reference is set to exactly zero");
            SelfTestHost.Check(after.PhysicalSettings.Initial(Return)==3,"physical datum initial: unrelated nonreference initial remains unchanged");
            SelfTestHost.Check(after.PhysicalSettings.UseNominalInfrastructure,"physical datum initial: policy is not reset by reference change");
            SelfTestHost.Check(source.PhysicalSettings.Initial(Signal)==2,"physical datum initial: source settings remain unchanged");
        }
        private static void RemovePrunesDeletedNetInitials()
        {
            var source=CircuitReviewFixture.Create();
            source.PhysicalSettings=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,2),Initial(Return,3)});
            var after=ProjectPhysicalEdits.Remove(source,CircuitReviewFixture.First);
            SelfTestHost.Check(after.Graph.Net(Return)==null,"physical removal initial: empty nonground net removed with last terminal owner");
            SelfTestHost.Check(!after.PhysicalSettings.InitialVolts.ContainsKey(Return.Value),"physical removal initial: removed-net initial record pruned");
            SelfTestHost.Check(after.PhysicalSettings.Initial(Signal)==2,"physical removal initial: surviving net initial retained");
            SelfTestHost.Check(source.PhysicalSettings.Initial(Return)==3,"physical removal initial: source initial record remains intact");
        }
        private static void MergePreservesDestinationInitial()
        {
            var source=Project();
            source.PhysicalSettings=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,2),Initial(Return,2)},useNominalInfrastructure:true);
            var after=ProjectPhysicalHarness.Merge(source,Signal,Return);
            SelfTestHost.Check(after.Graph.Net(Return)==null,"physical merge initial: absorbed net removed");
            SelfTestHost.Check(after.PhysicalSettings.Initial(Signal)==2,"physical merge initial: destination initial retained");
            SelfTestHost.Check(!after.PhysicalSettings.InitialVolts.ContainsKey(Return.Value),"physical merge initial: absorbed initial record pruned");
            SelfTestHost.Check(after.PhysicalSettings.UseNominalInfrastructure,"physical merge initial: explicit policy retained");
        }
        private static void MergeConflictingInitialsRequireConsent()
        {
            var source=Project();
            source.PhysicalSettings=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,2),Initial(Return,3)});
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Merge(source,Signal,Return),"physical merge conflict: unequal initial potentials require explicit discard consent");
            SelfTestHost.Check(source.ToJson()==saved,"physical merge conflict: refusal preserves both nets and initial records");
            var after=ProjectPhysicalHarness.Merge(source,Signal,Return,true);
            SelfTestHost.Check(after.PhysicalSettings.Initial(Signal)==2,"physical merge consent: destination initial wins only after explicit consent");
            SelfTestHost.Check(!after.PhysicalSettings.InitialVolts.ContainsKey(Return.Value),"physical merge consent: absorbed initial removed after explicit discard");
        }
        private static void SplitCopiesOriginalInitial()
        {
            var source=Project();
            source.PhysicalSettings=new ProjectPhysicalSettings(initial:new[] {Initial(Signal,2)},useNominalInfrastructure:true);
            var created=new NetId("split.created");
            var moved=PinId.Of(CircuitReviewFixture.Second,"P");
            var after=ProjectPhysicalHarness.Split(source,Signal,created,new[] {moved});
            SelfTestHost.Check(after.PhysicalSettings.Initial(created)==2&&after.PhysicalSettings.Initial(Signal)==2,"physical split initial: both explicit nodes retain original initial potential");
            SelfTestHost.Check(after.Graph.NetOf(moved)==created,"physical split initial: only requested terminal moves");
            SelfTestHost.Check(!after.Graph.Net(created).IsGround,"physical split initial: new node is never an implicit reference");
            SelfTestHost.Check(after.PhysicalSettings.UseNominalInfrastructure,"physical split initial: policy retained");
            SelfTestHost.Check(source.Graph.Net(created)==null,"physical split initial: source receives no created net");
        }
        private static void InitialInventoryBoundary()
        {
            var entries=Enumerable.Range(0,64).Select(i=>new KeyValuePair<string,double>("n"+i,0)).ToArray();
            var settings=new ProjectPhysicalSettings(initial:entries);
            SelfTestHost.Check(settings.InitialVolts.Count==64,"physical initial budget: exact nodal budget accepted");
            var overwritten=settings.WithInitial(new NetId("n0"),1);
            SelfTestHost.Check(overwritten.InitialVolts.Count==64&&overwritten.Initial(new NetId("n0"))==1,"physical initial budget: replacing existing key does not consume another slot");
            SelfTestHost.CheckThrows<ArgumentException>(()=>settings.WithInitial(new NetId("n64"),0),"physical initial budget: adding 65th key refused");
            SelfTestHost.Check(settings.InitialVolts.Count==64&&settings.Initial(new NetId("n0"))==0,"physical initial budget: failed extension leaves original untouched");
        }
    }
}
