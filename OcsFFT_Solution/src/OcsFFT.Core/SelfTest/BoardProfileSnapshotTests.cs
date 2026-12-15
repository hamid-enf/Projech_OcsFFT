using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardProfileSnapshotTests
    {
        public static void Run()
        {
            GenericProfile();
            OptionalReactiveInputs();
            ScalarValidity();
            FrequencyValidity();
            BoardCloneIsolation();
            WorkspaceCloneIsolation();
            GuardAcceptsUnchanged();
            GuardRejectsProfileReplacement();
            GuardRejectsContactMutation();
            GuardRejectsCopperMutation();
            GuardRejectsReactiveMutation();
            GuardRejectsFrameMutation();
            GuardRejectsSceneRevision();
            GuardSnapshotIsolation();
        }
        private static BreadboardElectricalProfile Profile()
        {
            return new BreadboardElectricalProfile(
                ParameterSpec.Exact("contact","ohm",.05,Evidence),
                ParameterSpec.Exact("copper","ohm/pitch",.001,Evidence),10,
                ParameterSpec.Exact("L","H/pitch",1e-9,Evidence),
                ParameterSpec.Exact("C","F",1e-12,Evidence));
        }
        private static void GenericProfile()
        {
            var a=BreadboardElectricalProfile.CreateGenericEstimate();
            var b=a.Clone();
            Check(!ReferenceEquals(a,b),"profile clone is independent");
            Check(JumperEditValue.Same(a.ContactResistance,b.ContactResistance),"contact estimate retained");
            Check(JumperEditValue.Same(a.CopperResistancePerPitch,b.CopperResistancePerPitch),"copper estimate retained");
            Check(a.RailSecondSegmentStartsAtColumn==b.RailSecondSegmentStartsAtColumn,"rail segmentation retained");
            Check(b.CopperInductancePerPitch==null,"no hidden strip inductance");
            Check(b.AdjacentContactCapacitance==null,"no hidden coupling capacitance");
            Check(b.ContactResistance.Provenance.Source==SourceKind.Estimated,"clone does not promote evidence tier");
        }
        private static void OptionalReactiveInputs()
        {
            var a=Profile();
            var b=a.Clone();
            Check(JumperEditValue.Same(a.CopperInductancePerPitch,b.CopperInductancePerPitch),"explicit strip inductance retained");
            Check(JumperEditValue.Same(a.AdjacentContactCapacitance,b.AdjacentContactCapacitance),"explicit coupling retained");
            Check(!ReferenceEquals(a.CopperInductancePerPitch,b.CopperInductancePerPitch),"strip parameter isolated");
            Check(!ReferenceEquals(a.AdjacentContactCapacitance,b.AdjacentContactCapacitance),"coupling parameter isolated");
            Check(b.RailSecondSegmentStartsAtColumn==10,"explicit rail split preserved");
        }
        private static void ScalarValidity()
        {
            var a=Profile();
            a.ContactResistance.ValidWithin(0,.1);
            a.CopperResistancePerPitch.ValidWithin(0,.01);
            var b=a.Clone();
            Check(RangeSame(a.ContactResistance.Validity,b.ContactResistance.Validity),"contact support copied");
            Check(RangeSame(a.CopperResistancePerPitch.Validity,b.CopperResistancePerPitch.Validity),"copper support copied");
            b.ContactResistance.Validity=null;
            Check(a.ContactResistance.Validity!=null,"copied contact support not aliased");
            a.CopperResistancePerPitch.Validity=null;
            Check(b.CopperResistancePerPitch.Validity!=null,"copied copper support not aliased");
        }
        private static void FrequencyValidity()
        {
            var a=Profile();
            a.AdjacentContactCapacitance.ValidWithinFrequency(1,1000);
            var b=a.Clone();
            Check(RangeSame(a.AdjacentContactCapacitance.FrequencyValidity,b.AdjacentContactCapacitance.FrequencyValidity),"frequency limits preserved");
            b.AdjacentContactCapacitance.ValidWithinFrequency(10,100);
            Check(a.AdjacentContactCapacitance.FrequencyValidity.Min==1,"copied frequency lower limit isolated");
            Check(a.AdjacentContactCapacitance.FrequencyValidity.Max==1000,"copied frequency upper limit isolated");
        }
        private static void BoardCloneIsolation()
        {
            var f=new JumperLifecycleFixture();
            f.Board.SetElectricalProfile(Profile());
            var clone=f.Board.Clone();
            clone.ElectricalProfile.ContactResistance.ValidWithin(0,1);
            Check(f.Board.ElectricalProfile.ContactResistance.Validity==null,"board clone does not alias profile scalar");
            Check(!ReferenceEquals(clone.ElectricalProfile,f.Board.ElectricalProfile),"board clone owns profile snapshot");
            Check(ReferenceEquals(clone.Definition,f.Board.Definition),"immutable board definition remains shared");
            Check(clone.Id==f.Board.Id&&clone.Name==f.Board.Name,"board identity preserved");
        }
        private static void WorkspaceCloneIsolation()
        {
            var f=new JumperLifecycleFixture();
            f.Board.SetElectricalProfile(Profile());
            var copy=f.Workspace.Clone();
            copy.Boards[0].ElectricalProfile.CopperInductancePerPitch.ValidWithin(0,1);
            Check(f.Board.ElectricalProfile.CopperInductancePerPitch.Validity==null,"workspace clone isolates reactive profile");
            f.Board.ElectricalProfile.AdjacentContactCapacitance.ValidWithin(0,1);
            Check(copy.Boards[0].ElectricalProfile.AdjacentContactCapacitance.Validity==null,"live profile cannot mutate snapshot");
            Check(copy.Boards[0].ElectricalProfile.RailSecondSegmentStartsAtColumn==10,"clone segmentation remains exact");
        }
        private static void GuardAcceptsUnchanged()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,4);
            guard.Validate(f.Context,4);
            Check(f.Workspace.Jumpers.Count==1,"unchanged scene accepted without mutation");
            guard.Validate(new JumperEditContext(f.Workspace,f.Seats),4);
            Check(f.Seats.Count==0,"same live workspace context remains valid");
        }
        private static void GuardRejectsProfileReplacement()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Board.SetElectricalProfile(f.Board.ElectricalProfile.Clone());
            RejectState(()=>guard.Validate(f.Context,0),"profile object replacement invalidates captured scene even if equal");
            Check(f.Current()!=null,"profile refusal cannot delete wire");
        }
        private static void GuardRejectsContactMutation()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Board.ElectricalProfile.ContactResistance.ValidWithin(0,1);
            RejectState(()=>guard.Validate(f.Context,0),"in-place contact validity mutation detected");
            Check(f.Board.ElectricalProfile.ContactResistance.Validity.Max==1,"guard does not undo independent metadata edit");
        }
        private static void GuardRejectsCopperMutation()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Board.ElectricalProfile.CopperResistancePerPitch.ValidWithinFrequency(1,100);
            RejectState(()=>guard.Validate(f.Context,0),"in-place copper frequency mutation detected");
            Check(f.Current().Id==Id,"guard refusal retains wire identity");
        }
        private static void GuardRejectsReactiveMutation()
        {
            foreach(bool inductance in new[] {true,false})
            {
                var f=new JumperLifecycleFixture();
                f.Board.SetElectricalProfile(Profile());
                var guard=new JumperClearanceGuard(f.Context,0);
                var p=inductance?f.Board.ElectricalProfile.CopperInductancePerPitch:f.Board.ElectricalProfile.AdjacentContactCapacitance;
                p.ValidWithin(0,1);
                RejectState(()=>guard.Validate(f.Context,0),"in-place reactive validity mutation detected");
                Check(p.Validity!=null,"guard never silently rewrites changed profile");
            }
        }
        private static void GuardRejectsFrameMutation()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Board.SetPlacement(new Placement(.01,0,0,.2));
            RejectState(()=>guard.Validate(f.Context,0),"supporting board movement invalidates capture");
            Check(f.Board.Placement.RotationRadians==.2,"guard preserves independent frame edit");
        }
        private static void GuardRejectsSceneRevision()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,3);
            RejectState(()=>guard.Validate(f.Context,4),"different scene revision refused");
            RejectState(()=>guard.Validate(new JumperEditContext(f.Workspace.Clone(),f.Seats),3),"different workspace instance refused");
            RejectArgument(()=>new JumperClearanceGuard(f.Context,-1),"negative scene revision refused");
        }
        private static void GuardSnapshotIsolation()
        {
            var f=new JumperLifecycleFixture();
            f.Board.SetElectricalProfile(Profile());
            var copy=JumperClearanceGuard.Snapshot(f.Workspace);
            copy.Boards[0].ElectricalProfile.ContactResistance.ValidWithin(0,1);
            copy.Jumpers[0].Resistance.ValidWithin(0,1);
            Check(f.Board.ElectricalProfile.ContactResistance.Validity==null,"clearance snapshot profile isolated");
            Check(f.Current().Resistance.Validity==null,"clearance snapshot wire isolated");
            Same(copy.Jumpers[0].Clone(),copy.Jumpers[0],"snapshot still retains complete independent wire");
        }
    }
}
