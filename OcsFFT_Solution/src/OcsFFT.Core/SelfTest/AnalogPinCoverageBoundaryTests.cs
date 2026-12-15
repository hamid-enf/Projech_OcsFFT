using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class AnalogPinCoverageBoundaryTests
    {
        public static void Run()
        {
            ExactCoverage();
            ReorderedCoverage();
            DuplicateFirst();
            DuplicateLast();
            MissingFirst();
            MissingLast();
            ExtraPin();
            UnknownPin();
            CaseMismatch();
            NullInventory();
            NullItem();
            BlankItem();
            EmptyInventory();
            ThreePinDuplicates();
            MaximumCoverage();
            TooManyExpected();
            InfiniteExpected();
            OnePassExpected();
            ThrowingExpected();
            CallerExpectedIsolation();
            FailedCoverageReadOnly();
            RepeatedCoverage();
        }
        private static void ExactCoverage()
        {
            var package=Inline();
            package.RequirePins(new[] {"P","N"});
            Check(package.Pins.Count==2,"exact pin coverage accepted");
            Check(package.Pins[0].Id=="P","first declared pin retained");
            Check(package.Pins[1].Id=="N","second declared pin retained");
            Check(package.Id=="fixture.package","coverage cannot rename package");
        }
        private static void ReorderedCoverage()
        {
            var package=Inline();
            package.RequirePins(new[] {"N","P"});
            Check(package.Pins[0].Id=="P","set coverage does not reorder physical pins");
            Check(package.Pins[1].Id=="N","set coverage retains physical tail");
            Check(package.Length==.02,"coverage does not reshape package");
        }
        private static void DuplicateFirst()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"P","P"}),"repeated P cannot hide missing N");
            Check(package.Pins.Count==2,"duplicate coverage does not delete pin");
            Check(package.Pins.Any(p=>p.Id=="N"),"missing expected N remains actual physical terminal");
        }
        private static void DuplicateLast()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"N","N"}),"repeated N cannot hide missing P");
            Check(package.Pins.Any(p=>p.Id=="P"),"duplicate expected tail cannot erase actual P");
            Check(package.Pins[1].Id=="N","duplicate refusal preserves order");
        }
        private static void MissingFirst()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"N"}),"missing expected P refused");
            Check(package.Pins.Count==2,"partial coverage cannot shrink package inventory");
            Check(package.Pins[0].Id=="P","partial coverage cannot remove head");
        }
        private static void MissingLast()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"P"}),"missing expected N refused");
            Check(package.Pins.Count==2,"tail missing cannot shrink package inventory");
            Check(package.Pins[1].Id=="N","partial coverage cannot remove tail");
        }
        private static void ExtraPin()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"P","N","X"}),"extra expected terminal refused");
            Check(!package.Pins.Any(p=>p.Id=="X"),"extra coverage cannot create physical lead");
            Check(package.Pins.Count==2,"extra coverage cannot append a pin");
        }
        private static void UnknownPin()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"P","X"}),"unknown expected terminal refused");
            Check(package.Pins[1].Id=="N","unknown expected terminal cannot rename retained N");
            Check(package.BodyMaterial.Length>0,"unknown coverage cannot erase body attribution");
        }
        private static void CaseMismatch()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"p","N"}),"pin coverage is ordinal case-sensitive");
            Reject(()=>package.RequirePins(new[] {"P","n"}),"tail case mismatch refused");
            Check(package.Pins[0].Id=="P","case refusal cannot normalize actual terminal name");
        }
        private static void NullInventory()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(null),"null expected inventory has controlled refusal");
            Check(package.Pins.Count==2,"null expected inventory cannot clear pins");
        }
        private static void NullItem()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new string[] {"P",null}),"null expected terminal refused");
            Check(package.Pins[1].Id=="N","null expected terminal cannot alias N");
        }
        private static void BlankItem()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(new[] {"P",""}),"empty expected terminal refused");
            Reject(()=>package.RequirePins(new[] {"P"," "}),"blank expected terminal refused");
            Reject(()=>package.RequirePins(new[] {"P","N "}),"padded terminal is not exact coverage");
        }
        private static void EmptyInventory()
        {
            var package=Inline();
            Reject(()=>package.RequirePins(Array.Empty<string>()),"empty expected inventory refused");
            Check(package.Pins.Count==2,"empty expected inventory cannot redefine package as pinless");
        }
        private static void ThreePinDuplicates()
        {
            var package=Inline(new[] {"A","B","C"});
            Reject(()=>package.RequirePins(new[] {"A","A","C"}),"interior missing terminal cannot hide behind duplicate");
            Reject(()=>package.RequirePins(new[] {"A","B","B"}),"missing last terminal cannot hide behind duplicate");
            Reject(()=>package.RequirePins(new[] {"C","C","C"}),"same-count all-duplicate coverage refused");
            package.RequirePins(new[] {"C","B","A"});
            Check(package.Pins.Count==3,"valid three-pin permutation accepted");
            Check(package.Pins[1].Id=="B","valid permutation does not mutate interior physical terminal");
        }
        private static void MaximumCoverage()
        {
            var names=Enumerable.Range(0,32).Select(i=>"pin."+i).ToArray();
            var package=Inline(names);
            package.RequirePins(names.Reverse());
            Check(package.Pins.Count==32,"maximum 32-pin coverage accepted");
            Check(package.Pins[0].Id=="pin.0","maximum inventory retains first terminal");
            Check(package.Pins[31].Id=="pin.31","maximum inventory retains last terminal");
        }
        private static void TooManyExpected()
        {
            var package=Inline();
            var expected=new Producer<string>(i=>"pin."+i,33);
            Reject(()=>package.RequirePins(expected),"33rd expected terminal rejected before full collection validation");
            Check(expected.Reads==33,"expected inventory stops at first excess");
            Check(expected.Disposed,"over-budget expected inventory disposed");
            Check(expected.Enumerations==1,"over-budget expected inventory consumed once");
        }
        private static void InfiniteExpected()
        {
            var package=Inline();
            var expected=new Producer<string>(i=>"pin."+i);
            Reject(()=>package.RequirePins(expected),"unbounded expected terminal producer refused");
            Check(expected.Reads==33,"unbounded coverage stops at 33");
            Check(expected.Disposed,"unbounded coverage producer disposed");
            Check(package.Pins.Count==2,"unbounded coverage cannot adopt partial inventory");
        }
        private static void OnePassExpected()
        {
            var package=Inline();
            var expected=new Producer<string>(i=>i==0?"P":"N",2);
            package.RequirePins(expected);
            Check(expected.Reads==2,"valid coverage consumes exactly expected items");
            Check(expected.Enumerations==1,"coverage does not re-enumerate one-pass producer");
            Check(expected.Disposed,"successful expected producer disposed");
        }
        private static void ThrowingExpected()
        {
            var package=Inline();
            var expected=new Producer<string>(i=>i==0?"P":"N",2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>package.RequirePins(expected),"coverage producer exception propagates");
            Check(expected.Reads==2,"throwing producer stops at failure");
            Check(expected.Disposed,"throwing expected producer disposed");
            Check(package.Pins[1].Id=="N","throwing coverage cannot partly change pins");
        }
        private static void CallerExpectedIsolation()
        {
            var expected=new[] {"P","N"};
            var package=Inline();
            package.RequirePins(expected);
            expected[0]="X";
            Check(package.Pins[0].Id=="P","caller mutation after coverage cannot alter actual pin id");
            Check(package.Pins[1].Id=="N","caller mutation after coverage cannot alter tail id");
        }
        private static void FailedCoverageReadOnly()
        {
            var package=Inline();
            var first=package.Pins[0];
            var last=package.Pins[1];
            Reject(()=>package.RequirePins(new[] {"P","P"}),"duplicate check is read-only");
            Check(ReferenceEquals(first,package.Pins[0]),"failed coverage retains first immutable pin object");
            Check(ReferenceEquals(last,package.Pins[1]),"failed coverage retains last immutable pin object");
            Check(package.Evidence.Reference==Evidence.Reference,"failed coverage retains evidence");
        }
        private static void RepeatedCoverage()
        {
            var package=Inline();
            package.RequirePins(new[] {"P","N"});
            package.RequirePins(new[] {"N","P"});
            Reject(()=>package.RequirePins(new[] {"P","P"}),"invalid request between valid coverage checks refused");
            package.RequirePins(new[] {"P","N"});
            Check(package.Pins.Count==2,"valid coverage remains usable after refusal");
            Check(package.Width==.01,"coverage sequence cannot mutate body width");
        }
    }
}
