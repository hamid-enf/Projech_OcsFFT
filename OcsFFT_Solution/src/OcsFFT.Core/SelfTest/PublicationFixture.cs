using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationFixture
    {
        internal sealed class Workspace
        {
            internal LabProject Current;
            internal readonly List<string> Calls=new List<string>();
            internal Action<LabProject,int> OnPublish;
            internal Func<int,LabProject> OnRead;
            internal int Publications;
            internal int Reads;
            internal Workspace(LabProject project=null)
            {
                Current=ProjectPhysicalEdits.Copy(project??Project(Primitive()));
            }
            internal LabProject Read()
            {
                Reads++;
                Calls.Add("read"+Reads);
                return OnRead==null?ProjectPhysicalEdits.Copy(Current):OnRead(Reads);
            }
            internal void Publish(LabProject candidate)
            {
                Publications++;
                Calls.Add("publish"+Publications);
                if(OnPublish!=null) OnPublish(candidate,Publications);
                else Current=ProjectPhysicalEdits.Copy(candidate);
            }
            internal ProjectPublicationPlan Plan(string label="move")
            {
                return new ProjectPublicationPlan(label,Current,Moved(Current));
            }
        }
        internal static LabProject NativeSource()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            return MixedBodyFixture.AddNative(new LabProject(),Owner,new Placement(.2,.1,.03,0),template);
        }
        internal static NativeProjectInsertion NativePrepared(LabProject source)
        {
            return NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.005,.003,0));
        }
        internal static ProjectPublicationReceipt Seat(ProjectPublicationJournal journal,Workspace workspace)
        {
            return journal.Apply("Seat native package",workspace.Read(),p=>NativePrepared(p).Candidate(),
                workspace.Read,workspace.Publish);
        }
        internal static LabProject Moved(LabProject source,double offset=.01)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            var pose=PhysicalRetainedMotion.Pose(next,Owner);
            pose.X+=offset;
            next.Placements.Set(Owner,pose);
            return next;
        }
        internal static void Equal(LabProject actual,LabProject expected,string detail)
        {
            Check(ProjectPublicationPlan.Encode(actual)==ProjectPublicationPlan.Encode(expected),detail);
        }
        internal static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal,Workspace workspace,
            string label="move",double offset=.01)
        {
            return journal.Apply(label,workspace.Read(),p=>Moved(p,offset),workspace.Read,workspace.Publish);
        }
        internal static void Is(ProjectPublicationReceipt receipt,ProjectPublicationOutcome outcome,string detail)
        {
            Check(receipt.Outcome==outcome,detail+" outcome");
            Check(receipt.Accepted==(outcome==ProjectPublicationOutcome.Applied||outcome==ProjectPublicationOutcome.NoChange),detail+" accepted flag");
        }
        internal static void Invalid(Action action,string detail)
        {
            SelfTestHost.CheckThrows<InvalidOperationException>(action,detail);
        }
    }
}
