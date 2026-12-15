using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PackageMaterializationBoundaryTests
    {
        public static void Run()
        {
            Empty();
            Exact();
            BelowBudget();
            OverBudget();
            Infinite();
            NullSource();
            NullElement();
            CallerArrayIsolation();
            CallerListIsolation();
            NoCollectionCountTrust();
            NoCopyToTrust();
            EnumeratorFailure();
            DisposeFailure();
            GetEnumeratorFailure();
            CurrentFailure();
            CovariantInventory();
            EmptyBudget();
            ReadOnlyPins();
            ReadOnlyAnalogPins();
            ReadOnlySettings();
            FailedMutationThenCoverage();
            FailedMutationThenCopy();
            ProducerOrder();
        }
        private static T[] Take<T>(IEnumerable<T> source,int maximum) => InstrumentedInputs.Bounded(source,maximum,"authored.inventory");
        private static void Empty()
        {
            var source=new Producer<int>(i=>i,0);
            var result=Take(source,32);
            Check(result.Length==0,"bounded materialization may represent empty before domain-specific minimum check");
            Check(source.Reads==0,"empty source has no item reads");
            Check(source.Enumerations==1,"empty source enumerated once");
            Check(source.Disposed,"empty enumerator disposed");
        }
        private static void Exact()
        {
            var source=new Producer<int>(i=>i,32);
            var result=Take(source,32);
            Check(result.Length==32,"exact budget materialized completely");
            Check(result[0]==0&&result[31]==31,"exact materialization retains producer order");
            Check(source.Reads==32,"exact source consumes no invented sentinel item");
            Check(source.Disposed,"exact source disposed");
        }
        private static void BelowBudget()
        {
            var source=new Producer<string>(i=>"p"+i,2);
            var result=Take(source,32);
            Check(result.SequenceEqual(new[] {"p0","p1"}),"below-budget values preserved exactly");
            Check(source.Enumerations==1,"below-budget source not reopened for size check");
            Check(source.Disposed,"below-budget producer disposed");
        }
        private static void OverBudget()
        {
            var source=new Producer<int>(i=>i,100);
            Reject(()=>Take(source,32),"oversized producer refuses complete result");
            Check(source.Reads==33,"oversized producer stopped immediately after first excess item");
            Check(source.Enumerations==1,"oversized producer not retried");
            Check(source.Disposed,"oversized producer disposed");
        }
        private static void Infinite()
        {
            var source=new Producer<int>(i=>i);
            Reject(()=>Take(source,2),"infinite source refused by finite materialization budget");
            Check(source.Reads==3,"infinite source consumes at most budget plus one");
            Check(source.Disposed,"infinite producer disposed after refusal");
        }
        private static void NullSource()
        {
            Reject(()=>Take<string>(null,32),"null source refused as argument failure");
            try {Take<string>(null,32);}
            catch(ArgumentNullException ex)
            {
                Check(ex.ParamName=="authored.inventory","null materialization identifies owning boundary");
                return;
            }
            Check(false,"null source must produce explicit ArgumentNullException");
        }
        private static void NullElement()
        {
            var result=Take(new string[] {"P",null},32);
            Check(result.Length==2,"generic materializer does not silently drop nulls before domain validation");
            Check(result[0]=="P"&&result[1]==null,"generic materializer retains exact source including null sentinel");
            Reject(()=>Inline(result),"analog domain still refuses null pin names after bounded copy");
        }
        private static void CallerArrayIsolation()
        {
            var source=new[] {"P","N"};
            var first=Take(source,32);
            source[0]="X";
            Check(first[0]=="P","bounded array is independently owned");
            first[1]="Y";
            Check(source[1]=="N","mutating bounded array cannot rewrite caller array");
            Check(!ReferenceEquals(source,first),"bounded materialization never returns caller array directly");
        }
        private static void CallerListIsolation()
        {
            var source=new List<string> {"P","N"};
            var result=Take(source,32);
            source.Clear();
            Check(result.SequenceEqual(new[] {"P","N"}),"caller list clear cannot erase bounded snapshot");
            result[0]="X";
            Check(source.Count==0,"bounded snapshot mutation cannot append to caller list");
        }
        private sealed class UntrustedCollection : ICollection<int>
        {
            internal int Reads;
            public int Count => throw new InvalidOperationException("Authored collection Count must not be trusted");
            public bool IsReadOnly => true;
            public void Add(int item) => throw new NotSupportedException();
            public void Clear() => throw new NotSupportedException();
            public bool Contains(int item) => false;
            public bool Remove(int item) => throw new NotSupportedException();
            public void CopyTo(int[] array,int index) => throw new InvalidOperationException("Authored collection CopyTo must not bypass budget");
            public IEnumerator<int> GetEnumerator()
            {
                for(int i=0;i<3;i++)
                {
                    Reads++;
                    yield return i;
                }
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        private static void NoCollectionCountTrust()
        {
            var source=new UntrustedCollection();
            var result=Take(source,32);
            Check(result.Length==3,"materialization uses actual enumeration rather than untrusted Count");
            Check(source.Reads==3,"untrusted collection read exactly through enumerable interface");
        }
        private static void NoCopyToTrust()
        {
            var source=new UntrustedCollection();
            Reject(()=>Take(source,2),"collection cannot bypass item budget through CopyTo fast path");
            Check(source.Reads==3,"overbudget collection bounded by actual reads");
        }
        private static void EnumeratorFailure()
        {
            var source=new Producer<int>(i=>i,5) {ThrowAt=2};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Take(source,32),"MoveNext failure is not converted into partial inventory");
            Check(source.Reads==3,"failing producer stops at exact failure");
            Check(source.Disposed,"failing producer disposed");
        }
        private sealed class FaultingEnumerable : IEnumerable<int>,IEnumerator<int>
        {
            internal bool FailOpen;
            internal bool FailCurrent;
            internal bool FailDispose;
            internal bool Closed;
            private bool _started;
            public IEnumerator<int> GetEnumerator()
            {
                if(FailOpen) throw new InvalidOperationException("Authored open failure");
                return this;
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            public bool MoveNext()
            {
                if(_started) return false;
                _started=true;
                return true;
            }
            public int Current => FailCurrent?throw new InvalidOperationException("Authored current failure"):7;
            object IEnumerator.Current => Current;
            public void Reset() => throw new NotSupportedException();
            public void Dispose()
            {
                Closed=true;
                if(FailDispose) throw new InvalidOperationException("Authored dispose failure");
            }
        }
        private static void DisposeFailure()
        {
            var source=new FaultingEnumerable {FailDispose=true};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Take(source,32),"dispose failure does not return apparently complete snapshot");
            Check(source.Closed,"dispose invoked even when producer disposal throws");
        }
        private static void GetEnumeratorFailure()
        {
            var source=new FaultingEnumerable {FailOpen=true};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Take(source,32),"producer open failure propagates");
            Check(!source.Closed,"failed open does not pretend owned enumerator existed");
        }
        private static void CurrentFailure()
        {
            var source=new FaultingEnumerable {FailCurrent=true};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Take(source,32),"producer Current failure refuses snapshot");
            Check(source.Closed,"Current failure still disposes enumerator");
        }
        private static void CovariantInventory()
        {
            IEnumerable<object> source=new[] {"P","N"};
            var result=Take(source,32);
            Check(result.Length==2,"covariant producer accepted without unsafe array assumptions");
            Check((string)result[0]=="P","covariant first value retained");
            result[0]=new object();
            Check(result[0] is not string,"materialized array actually has requested generic element type");
        }
        private static void EmptyBudget()
        {
            Check(Take(Array.Empty<int>(),0).Length==0,"empty inventory supported at zero generic budget");
            Reject(()=>Take(new[] {1},0),"zero generic budget refuses first item");
        }
        private static void ReadOnlyPins()
        {
            var source=Package();
            var pins=(IList<InstrumentedPin>)source.Pins;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins[0]=null,"instrumented package pins expose read-only snapshot");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins.Clear(),"instrumented package pin list cannot be cleared externally");
            Check(source.Pins.Count==2,"failed mutation preserves instrumented inventory");
        }
        private static void ReadOnlyAnalogPins()
        {
            var source=Inline();
            var pins=(IList<AssemblyAnalogPin>)source.Pins;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins[0]=null,"analog package pins expose read-only snapshot");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins.RemoveAt(0),"analog package pin cannot be externally removed");
            Check(source.Pins[0].Id=="P","failed removal preserves exact analog identity");
        }
        private static void ReadOnlySettings()
        {
            var source=Settings(new[] {Initial("node",2)});
            var map=(IDictionary<string,double>)source.InitialVolts;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>map["node"]=3,"initial state dictionary exposes read-only values");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>map.Add("other",1),"initial state cannot be externally appended");
            Check(source.Initial(new NetId("node"))==2,"failed dictionary mutation preserves source initial");
        }
        private static void FailedMutationThenCoverage()
        {
            var source=Inline();
            var pins=(IList<AssemblyAnalogPin>)source.Pins;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins.Clear(),"failed analog mutation leaves coverage available");
            source.RequirePins(new[] {"N","P"});
            Check(source.Pins.Count==2,"valid coverage still works after refused external mutation");
        }
        private static void FailedMutationThenCopy()
        {
            var source=Package();
            var pins=(IList<InstrumentedPin>)source.Pins;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins.Clear(),"failed instrumented mutation leaves copy available");
            var next=Copy(source,source.Pins);
            Check(next.Pins.Count==2,"valid copy still works after refused external mutation");
        }
        private static void ProducerOrder()
        {
            var source=new Producer<string>(i=>i==0?"N":"P",2);
            var names=Take(source,32);
            var package=Inline(names);
            Check(package.Pins[0].Id=="N","generic bounded materializer does not sort names");
            Check(package.Pins[1].Id=="P","physical package uses explicit source order");
            Check(source.Enumerations==1,"downstream package reuses materialized inventory not original producer");
        }
    }
}
