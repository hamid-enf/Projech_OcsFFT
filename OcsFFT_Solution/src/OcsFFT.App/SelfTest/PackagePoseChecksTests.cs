using System;
using System.Threading;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App
{
    internal static class PackagePoseChecksTests
    {
        internal static void Run()
        {
            OutsideScope();
            CountAndIdentity();
            NestedIsolation();
            OutOfOrderDisposal();
            BoundedDiagnostics();
            ThreadIsolation();
            InvalidIdentity();
        }
        private static void OutsideScope()
        {
            PackagePoseChecks.Record(false,"no ambient pose");
            Check(PackagePoseChecks.Current("absent",0)==null,"unscoped assertion cannot attach itself to later evidence");
        }
        private static void CountAndIdentity()
        {
            using(var scope=PackagePoseChecks.Begin("one",3))
            {
                PackagePoseChecks.Record(true,"first");
                PackagePoseChecks.Record(false,"second");
                Check(scope.Checked==2&&scope.Failed==1,"failed nonthrowing host check is retained on its pose");
                Check(scope.Failures.Count==1&&scope.Failures[0]=="second","original failure diagnostic retained");
                Check(ReferenceEquals(PackagePoseChecks.Current("one",3),scope),"matching image obtains exactly its own checks");
                Closed(()=>PackagePoseChecks.Current("other",3),"another component cannot borrow checks");
                Closed(()=>PackagePoseChecks.Current("one",4),"another heading cannot borrow checks");
            }
            Check(PackagePoseChecks.Current("one",3)==null,"closed pose is no longer ambient");
        }
        private static void NestedIsolation()
        {
            using(var outer=PackagePoseChecks.Begin("outer",0))
            {
                PackagePoseChecks.Record(true,"before child");
                using(var inner=PackagePoseChecks.Begin("inner",1))
                {
                    PackagePoseChecks.Record(false,"child failure");
                    Check(inner.Checked==1&&inner.Failed==1,"inner check assigned to inner pose");
                }
                PackagePoseChecks.Record(true,"after child");
                Check(outer.Checked==2&&outer.Failed==0,"child failure cannot contaminate unrelated parent image");
            }
        }
        private static void OutOfOrderDisposal()
        {
            var outer=PackagePoseChecks.Begin("outer",0);
            var inner=PackagePoseChecks.Begin("inner",1);
            try
            {
                Closed(outer.Dispose,"out-of-order pose disposal is explicit failure");
                Check(ReferenceEquals(PackagePoseChecks.Current("inner",1),inner),"failed close keeps current identity intact");
            }
            finally { inner.Dispose();outer.Dispose();outer.Dispose(); }
        }
        private static void BoundedDiagnostics()
        {
            using(var scope=PackagePoseChecks.Begin("bounded",0))
            {
                for(int index=0;index<100;index++) PackagePoseChecks.Record(false,"failure "+index);
                Check(scope.Checked==100&&scope.Failed==100,"failure count is never truncated to diagnostic budget");
                Check(scope.Failures.Count==64,"stored diagnostics are explicitly bounded");
            }
        }
        private static void ThreadIsolation()
        {
            Exception failure=null;
            using(var parent=PackagePoseChecks.Begin("parent",0))
            {
                // Suppress inheritance to emulate an independent acceptance
                // worker rather than an asynchronous continuation of this pose.
                using(ExecutionContext.SuppressFlow())
                {
                    var thread=new Thread(()=> {
                        try
                        {
                            if(PackagePoseChecks.Current("parent",0)!=null)
                                throw new InvalidOperationException("Independent worker inherited unrelated image scope.");
                            using(var child=PackagePoseChecks.Begin("child",1))
                            {
                                PackagePoseChecks.Record(false,"child only");
                                if(child.Failed!=1) throw new InvalidOperationException("Worker lost local failure.");
                            }
                        }
                        catch(Exception error) { failure=error; }
                    });
                    thread.Start();thread.Join();
                }
                Check(failure==null,"independent worker retains isolated checks: "+failure?.Message);
                Check(parent.Checked==0&&parent.Failed==0,"worker checks do not mutate parent pose");
            }
        }
        private static void InvalidIdentity()
        {
            foreach(int step in new[]{-1,8})
            {
                bool rejected=false;
                try { using var scope=PackagePoseChecks.Begin("pose",step); }
                catch(ArgumentOutOfRangeException) { rejected=true; }
                Check(rejected,"scope requires one actual eight-heading index");
            }
            bool empty=false;
            try { using var scope=PackagePoseChecks.Begin(" ",0); }
            catch(ArgumentException) { empty=true; }
            Check(empty,"scope requires explicit component identity");
        }
        private static void Closed(Action action,string detail)
        {
            bool rejected=false;
            try { action(); } catch(InvalidOperationException) { rejected=true; }
            Check(rejected,detail);
        }
        private static void Check(bool condition,string detail)
            =>SelfTestHost.Check(condition,"per-pose assertion evidence: "+detail);
    }
}
