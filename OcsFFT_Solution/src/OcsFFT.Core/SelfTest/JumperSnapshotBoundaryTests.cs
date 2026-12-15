using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperSnapshotBoundaryTests
    {
        public static void Run()
        {
            ClonePreservesInventory();
            CloneIsolatesResistance();
            CloneIsolatesConductor();
            ClonePreservesValidity();
            ClonePreservesFrequency();
            ClonePreservesProvenance();
            ClonePreservesGeometry();
            CloneWithoutConductor();
            WorkspaceCloneIsolatesJumperValues();
            WorkspaceCloneIsolatesInventory();
            WorkspaceClonePreservesMounts();
            WorkspaceClonePreservesFrames();
            EditingCopyUsesSameContract();
            HistoryCopiesDoNotLeak();
            ConductorDerivedResistanceIsStableAcrossCopy();
        }
        private static void ClonePreservesInventory()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var clone=source.Clone();
            Same(clone,source,"domain clone retains complete wire value");
            Check(!ReferenceEquals(clone,source),"domain clone returns independent wire instance");
            Check(clone.Id==source.Id,"stable jumper identity retained");
            Check(clone.Start.Equals(source.Start),"start physical contact retained");
            Check(clone.End.Equals(source.End),"end physical contact retained");
            Check(clone.Role==source.Role,"role remains presentation metadata");
            Check(clone.ColorHex==source.ColorHex,"normalized color retained");
            Check(clone.ExactPolyline==source.ExactPolyline,"explicit path mode retained");
        }
        private static void CloneIsolatesResistance()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var clone=source.Clone();
            Check(!ReferenceEquals(clone.Resistance,source.Resistance),"resistance ParameterSpec is not aliased");
            clone.Resistance.ValidWithin(0,1);
            Check(source.Resistance.Validity==null,"clone validity edit cannot change source resistance");
            source.Resistance.ValidWithin(0,.5);
            Check(clone.Resistance.Validity.Max==1,"source validity edit cannot change clone resistance");
            Check(clone.Resistance.Typ==source.Resistance.Typ,"copying metadata never changes numerical resistance");
        }
        private static void CloneIsolatesConductor()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var clone=source.Clone();
            Check(!ReferenceEquals(clone.Conductor,source.Conductor),"bulk conductor model is independent");
            var original=source.Conductor.Parameters.ToArray();
            var copied=clone.Conductor.Parameters.ToArray();
            Check(original.Length==5&&copied.Length==5,"all five original conductor inputs retained");
            for(int i=0;i<original.Length;i++)
            {
                Check(!ReferenceEquals(original[i],copied[i]),"each conductor coefficient is copied independently");
                Check(JumperEditValue.Same(original[i],copied[i]),"each conductor coefficient retains complete source record");
                copied[i].Validity=new ValidityRange("test","1",-1,1);
                Check(original[i].Validity==null,"copied conductor validity cannot mutate source");
            }
            Check(source.Conductor.Material==clone.Conductor.Material,"bulk material attribution retained");
        }
        private static void ClonePreservesValidity()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            source.Resistance.Validity=new ValidityRange("contact resistance","ohm",0,.5);
            source.Conductor.Length.Validity=new ValidityRange("cut length","m",.01,1);
            var clone=source.Clone();
            Check(RangeSame(clone.Resistance.Validity,source.Resistance.Validity),"resistance validity dimensions and endpoints retained");
            Check(RangeSame(clone.Conductor.Length.Validity,source.Conductor.Length.Validity),"conductor validity dimensions and endpoints retained");
            Check(!ReferenceEquals(clone.Resistance.Validity,source.Resistance.Validity),"resistance range is independently copied");
            Check(!ReferenceEquals(clone.Conductor.Length.Validity,source.Conductor.Length.Validity),"length range is independently copied");
            clone.Resistance.Validity=null;
            Check(source.Resistance.Validity!=null,"clearing clone range cannot clear original range");
        }
        private static void ClonePreservesFrequency()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            source.Resistance.ValidWithinFrequency(1,1000);
            source.Conductor.Inductance.ValidWithinFrequency(1,10000);
            var clone=source.Clone();
            Check(RangeSame(clone.Resistance.FrequencyValidity,source.Resistance.FrequencyValidity),"contact frequency support retained");
            Check(RangeSame(clone.Conductor.Inductance.FrequencyValidity,source.Conductor.Inductance.FrequencyValidity),"inductance frequency support retained");
            clone.Resistance.ValidWithinFrequency(1,100);
            Check(source.Resistance.FrequencyValidity.Max==1000,"clone frequency replacement cannot rewrite original support");
            Check(clone.Resistance.FrequencyValidity.Max==100,"copied parameter remains independently editable");
        }
        private static void ClonePreservesProvenance()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var clone=source.Clone();
            Check(JumperEditValue.Same(clone.Resistance,source.Resistance),"full contact provenance retained");
            Check(clone.Conductor.Resistivity25.Provenance.Source==SourceKind.Estimated,"estimated bulk coefficient is not promoted by copying");
            Check(clone.Conductor.Resistivity25.Provenance.UncertaintyPct==100,"bulk uncertainty retained");
            Check(clone.Conductor.Length.Provenance.Source==SourceKind.UserDefined,"explicit cut geometry remains user-defined");
            Check(clone.Conductor.Length.Provenance.Reference==source.Conductor.Length.Provenance.Reference,"geometry source description retained");
        }
        private static void ClonePreservesGeometry()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var clone=source.Clone();
            Check(clone.Bends.SequenceEqual(source.Bends),"all start-local intermediate controls retained in order");
            var moved=JumperBendOperations.Translate(clone,new WireRoutePoint(.001,0,0));
            Check(source.Bends[0].X==-.01,"editing copied controls cannot move source geometry");
            Check(clone.Bends[0].X==-.01,"functional edit cannot mutate clone geometry");
            Near(moved.Bends[0].X,-.009,"functional edit moves only returned controls");
            Check(moved.Start.Equals(source.Start)&&moved.End.Equals(source.End),"moving controls alone cannot move physical contacts");
        }
        private static void CloneWithoutConductor()
        {
            var f=new JumperLifecycleFixture(conductor:false,exact:false);
            var source=f.Current();
            var clone=source.Clone();
            Check(clone.Conductor==null,"absent conductor model is not fabricated during copy");
            Check(!clone.ExactPolyline,"legacy path mode is not promoted during copy");
            Same(clone,source,"legacy resistance-only wire roundtrips through clone");
            Check(!ReferenceEquals(clone.Resistance,source.Resistance),"resistance-only wire still has isolated mutable parameter");
        }
        private static void WorkspaceCloneIsolatesJumperValues()
        {
            var f=new JumperLifecycleFixture();
            var clone=f.Workspace.Clone();
            var copied=JumperEditValue.Find(clone,Id);
            copied.Resistance.ValidWithin(0,1);
            copied.Conductor.Diameter.ValidWithin(1e-6,.001);
            Check(f.Current().Resistance.Validity==null,"workspace clone no longer aliases jumper contact parameter");
            Check(f.Current().Conductor.Diameter.Validity==null,"workspace clone no longer aliases bulk geometry parameter");
            Check(clone.Jumpers.Count==f.Workspace.Jumpers.Count,"independent snapshot retains jumper inventory");
            Check(copied.Id==Id,"independent snapshot retains stable identity");
        }
        private static void WorkspaceCloneIsolatesInventory()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var clone=f.Workspace.Clone();
            clone.RemoveJumper(Id);
            Check(f.Workspace.Jumpers.Count==2,"removing wire from cloned inventory cannot remove live wire");
            Check(clone.Jumpers.Count==1,"clone removal changes only clone inventory");
            f.Workspace.RemoveJumper("fixture.peer");
            Check(clone.Jumpers.Count==1,"live inventory removal cannot remove clone peer");
            Check(clone.Jumpers[0].Id=="fixture.peer","clone peer identity remains exact");
        }
        private static void WorkspaceClonePreservesMounts()
        {
            var f=new JumperLifecycleFixture();
            var owner=new ComponentInstanceId("mounted.owner");
            f.Workspace.Mount(owner,f.Board.Id);
            var clone=f.Workspace.Clone();
            Check(clone.Mounts.ContainsKey(owner)&&clone.Mounts[owner]==f.Board.Id,"workspace clone retains explicit mount mapping");
            clone.Unmount(owner);
            Check(f.Workspace.Mounts.ContainsKey(owner),"unmounting clone cannot change live mapping");
            Check(!clone.Mounts.ContainsKey(owner),"clone mount map is independently editable");
        }
        private static void WorkspaceClonePreservesFrames()
        {
            var f=new JumperLifecycleFixture();
            f.Board.SetPlacement(new Placement(.12,-.08,.02,.37));
            var clone=f.Workspace.Clone();
            Check(clone.Boards[0].Placement.Equals(f.Board.Placement),"cloned frame retains exact finite pose");
            Check(!ReferenceEquals(clone.Boards[0],f.Board),"board instance is independently copied");
            clone.Boards[0].SetPlacement(new Placement(0,0,0,0));
            Check(f.Board.Placement.X==.12,"cloned board movement cannot move original frame");
            Same(clone.Jumpers[0],f.Current(),"frame cloning never retimes or rebases start-local wire geometry");
        }
        private static void EditingCopyUsesSameContract()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var clone=JumperEditValue.Copy(source);
            Same(clone,source,"editing copy retains domain clone value contract");
            Check(!ReferenceEquals(clone.Conductor.Length,source.Conductor.Length),"editing copy retains independent conductor inputs");
            Check(JumperEditValue.Copy((BreadboardJumper)null)==null,"optional absent wire copy remains absent");
        }
        private static void HistoryCopiesDoNotLeak()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            var exposed=change.Before;
            exposed.Resistance.ValidWithin(0,1);
            exposed.Conductor.Length.ValidWithin(.01,1);
            Check(change.Before.Resistance.Validity==null,"public before receipt cannot mutate private contact snapshot");
            Check(change.Before.Conductor.Length.Validity==null,"public before receipt cannot mutate private conductor snapshot");
            change.Apply(f.Context,false);
            var after=change.After;
            after.Conductor.Inductance.ValidWithin(0,1);
            Check(f.Current().Conductor.Inductance.Validity==null,"public after receipt cannot mutate committed wire");
            change.Undo(f.Context,false);
            Same(f.Current(),change.Before,"history still restores intact snapshot after exposed-copy mutations");
        }
        private static void ConductorDerivedResistanceIsStableAcrossCopy()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current();
            var copy=original.Clone();
            foreach(double ambient in new[] {-50.0,25.0,150.0})
            {
                var a=original.Conductor.ResistanceAt(ambient,original.Resistance);
                var b=copy.Conductor.ResistanceAt(ambient,copy.Resistance);
                Check(JumperEditValue.Same(a,b),"cloning retains existing bulk-law result and provenance at supported ambient");
                Check(a.Min<=a.Typ&&a.Typ<=a.Max,"copied retained uncertainty ordering remains valid");
            }
        }
    }
}
