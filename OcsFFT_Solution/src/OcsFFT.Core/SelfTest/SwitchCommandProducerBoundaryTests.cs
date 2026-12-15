using System;
using System.Linq;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchCommandProducerBoundaryTests
    {
        public static void Run()
        {
            Empty();
            Maximum();
            Excess();
            Infinite();
            OnePass();
            Throwing();
            Null();
            NullItem();
            DuplicateId();
            DuplicateTime();
            ReverseTime();
            Overlap();
            BoundarySettling();
            SourceArray();
            SourceList();
            ReadOnlyCommands();
            ReadOnlyEvents();
            ModelRequired();
            BounceRequired();
            Preflight();
            NonchangingCommands();
            ChangedCommands();
            ReceiptIdentity();
            Recovery();
        }
        private static void Empty()
        {
            var p=Plan(commands:Array.Empty<SwitchActuationCommand>());
            Check(p.Commands.Count==0,"empty explicit plan has no commands");
            Check(p.Edges.Count==0,"empty plan invents no contact edge");
            Check(p.Motions.Count==0,"empty plan invents no actuator motion");
            Check(p.EndSeconds==0,"empty plan has explicit zero horizon");
        }
        private static void Maximum()
        {
            var commands=Enumerable.Range(0,256).Select(i=>Command(i,i%2));
            var p=Plan(commands:commands);
            Check(p.Commands.Count==256,"existing command maximum accepted");
            Check(p.Receipts.Count==256,"maximum plan accounts for every command");
            Check(p.Commands.Last().Id=="command.255","maximum last command retained");
            Check(p.EndSeconds>=p.Commands.Last().Seconds,"maximum horizon contains final command");
        }
        private static void Excess()
        {
            var p=new PackageBoundaryFixture.Producer<SwitchActuationCommand>(i=>Command(i),1000);
            Reject(()=>Plan(commands:p),"257th command refused before complete materialization");
            Check(p.Reads==257,"command source stops at first excess");
            Check(p.Disposed,"oversized command source disposed");
        }
        private static void Infinite()
        {
            var p=new PackageBoundaryFixture.Producer<SwitchActuationCommand>(i=>Command(i));
            Reject(()=>Plan(commands:p),"infinite command source bounded");
            Check(p.Reads==257,"infinite command source stops at existing budget plus one");
            Check(p.Disposed,"infinite command source disposed");
        }
        private static void OnePass()
        {
            var p=new PackageBoundaryFixture.Producer<SwitchActuationCommand>(i=>Command(i,i%2),2);
            var plan=Plan(commands:p);
            Check(plan.Commands.Count==2,"one-pass command inventory accepted");
            Check(p.Reads==2,"one-pass command exact reads");
            Check(p.Enumerations==1,"command source not reopened");
            Check(p.Disposed,"successful command source disposed");
        }
        private static void Throwing()
        {
            var p=new PackageBoundaryFixture.Producer<SwitchActuationCommand>(i=>Command(i),2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Plan(commands:p),"command producer failure refuses partial plan");
            Check(p.Reads==2,"command source stops at authored failure");
            Check(p.Disposed,"failed command source disposed");
        }
        private static void Null()
        {
            Reject(()=>new SwitchActuationPlan(Model(),new SwitchBouncePattern(Array.Empty<double>()),null),"null command producer refused");
            Check(Plan().Commands.Count==2,"null refusal cannot poison valid plan");
        }
        private static void NullItem()
        {
            Reject(()=>Plan(commands:new[] {Command(0),null}),"null command row refused");
            Reject(()=>Plan(commands:new[] {null,Command(1)}),"null command head refused");
        }
        private static void DuplicateId()
        {
            var a=new SwitchActuationCommand("same",.02,SwitchCommandKind.Select,1);
            var b=new SwitchActuationCommand("same",.04,SwitchCommandKind.Select,0);
            Reject(()=>Plan(commands:new[] {a,b}),"same command identity cannot name distinct physical events");
        }
        private static void DuplicateTime()
        {
            var a=new SwitchActuationCommand("a",.02,SwitchCommandKind.Select,1);
            var b=new SwitchActuationCommand("b",.02,SwitchCommandKind.Select,0);
            Reject(()=>Plan(commands:new[] {a,b}),"simultaneous command ordering must not be guessed");
        }
        private static void ReverseTime()
        {
            Reject(()=>Plan(commands:new[] {Command(1),Command(0)}),"unordered commands refused rather than silently sorted");
            Check(Plan().Commands.First().Seconds<Plan().Commands.Last().Seconds,"valid source order remains chronological");
        }
        private static void Overlap()
        {
            var a=new SwitchActuationCommand("a",.02,SwitchCommandKind.Select,1);
            var b=new SwitchActuationCommand("b",.02001,SwitchCommandKind.Select,0);
            Reject(()=>Plan(commands:new[] {a,b}),"interrupting motion requires unsupported explicit mechanics and is refused");
        }
        private static void BoundarySettling()
        {
            var m=Model();
            var first=Plan(m,new[] {Command(0,1)});
            var atBoundary=new SwitchActuationCommand("boundary",first.EndSeconds,SwitchCommandKind.Select,0);
            var next=Plan(m,new[] {Command(0,1),atBoundary});
            Check(next.Commands.Count==2,"next command exactly at settled horizon accepted");
            Check(next.EndSeconds>first.EndSeconds,"returning motion extends final horizon");
        }
        private static void SourceArray()
        {
            var source=new[] {Command(0,1),Command(1,0)};
            var p=Plan(commands:source);
            source[0]=null;
            Check(p.Commands[0]!=null,"caller array cannot erase retained command");
            Check(p.Commands[0].Position==1,"caller array cannot rewrite target position");
        }
        private static void SourceList()
        {
            var source=new List<SwitchActuationCommand> {Command(0,1),Command(1,0)};
            var p=Plan(commands:source);
            source.Clear();
            Check(p.Commands.Count==2,"caller list clear cannot erase retained commands");
            Check(p.Receipts.Count==2,"caller list clear cannot erase command accounting");
        }
        private static void ReadOnlyCommands()
        {
            var p=Plan();
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<SwitchActuationCommand>)p.Commands).Clear(),"commands expose read-only inventory");
            Check(p.Commands.Count==2,"failed mutation leaves command inventory");
        }
        private static void ReadOnlyEvents()
        {
            var p=Plan();
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<SwitchContactEdge>)p.Edges).Clear(),"contact edges expose read-only inventory");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<SwitchMotionInterval>)p.Motions).Clear(),"motion intervals expose read-only inventory");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<SwitchActuationReceipt>)p.Receipts).Clear(),"receipts expose read-only inventory");
            Check(p.Edges.Count>0,"failed event mutations retain real schedule");
        }
        private static void ModelRequired()
        {
            Reject(()=>new SwitchActuationPlan(null,new SwitchBouncePattern(Array.Empty<double>()),Array.Empty<SwitchActuationCommand>()),"plan requires actual retained electrical definition");
        }
        private static void BounceRequired()
        {
            Reject(()=>new SwitchActuationPlan(Model(),null,Array.Empty<SwitchActuationCommand>()),"plan requires explicit bounce definition even for no bounce");
        }
        private static void Preflight()
        {
            var p=new PackageBoundaryFixture.Producer<SwitchActuationCommand>(i=>Command(i));
            Reject(()=>new SwitchActuationPlan(null,new SwitchBouncePattern(Array.Empty<double>()),p),"null model rejected before command source opened");
            Check(p.Reads==0,"invalid model consumes no external command");
            Check(p.Enumerations==0,"invalid model cannot open producer");
        }
        private static void NonchangingCommands()
        {
            var p=Plan(commands:new[] {Command(0,0),Command(1,0)});
            Check(p.Receipts.All(r=>!r.ChangesPosition),"same-position commands remain explicitly accounted no-ops");
            Check(p.Motions.Count==0,"no-op commands do not invent motion");
            Check(p.Edges.Count==0,"no-op commands do not invent contact transitions");
        }
        private static void ChangedCommands()
        {
            var p=Plan();
            Check(p.Receipts.All(r=>r.ChangesPosition),"actual target changes recorded");
            Check(p.Motions.Count==2,"one pole two target changes yield two motions");
            Check(p.PositionAt(0,p.EndSeconds)==0,"final return reaches declared rest");
        }
        private static void ReceiptIdentity()
        {
            var p=Plan();
            Check(p.Receipts.Select(r=>r.Id).SequenceEqual(p.Commands.Select(c=>c.Id)),"receipt identity corresponds exactly to retained commands");
            Check(p.Receipts.Select(r=>r.Seconds).SequenceEqual(p.Commands.Select(c=>c.Seconds)),"receipt times remain source-command times");
            Check(p.Receipts.All(r=>!string.IsNullOrWhiteSpace(r.Interpretation)),"every command receives explicit interpretation");
        }
        private static void Recovery()
        {
            Reject(()=>Plan(commands:new[] {Command(0),Command(0)}),"invalid intermediate plan refused");
            var p=Plan();
            Check(p.Commands.Count==2,"valid plan remains available after refusal");
            Check(p.Model.PoleCount==1,"failed plan cannot mutate source topology");
        }
    }
}
