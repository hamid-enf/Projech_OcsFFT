using System;
using System.Linq;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchBounceProducerBoundaryTests
    {
        public static void Run()
        {
            var empty=new SwitchBouncePattern(Array.Empty<double>());
            Check(empty.NormalizedToggleTimes.Count==0,"explicit no-bounce pattern supported");
            var single=new SwitchBouncePattern(new[] {.5});
            Check(single.NormalizedToggleTimes.Single()==.5,"single explicit bounce retained");
            var maximum=new SwitchBouncePattern(Enumerable.Range(1,32).Select(i=>i/33.0));
            Check(maximum.NormalizedToggleTimes.Count==32,"maximum bounce inventory accepted");
            Check(maximum.NormalizedToggleTimes.First()>0,"maximum bounce first edge interior");
            Check(maximum.NormalizedToggleTimes.Last()<1,"maximum bounce last edge interior");
            var excess=new PackageBoundaryFixture.Producer<double>(i=>(i+1)/100.0,100);
            Reject(()=>new SwitchBouncePattern(excess),"33rd bounce refused before full materialization");
            Check(excess.Reads==33,"bounce source stops at first excess");
            Check(excess.Disposed,"oversized bounce producer disposed");
            Check(excess.Enumerations==1,"oversized bounce producer not retried");
            var infinite=new PackageBoundaryFixture.Producer<double>(i=>.5);
            Reject(()=>new SwitchBouncePattern(infinite),"infinite bounce producer bounded");
            Check(infinite.Reads==33,"infinite bounce source bounded by retained edge budget");
            Check(infinite.Disposed,"infinite bounce source disposed");
            var exact=new PackageBoundaryFixture.Producer<double>(i=>(i+1)/3.0,2);
            var pattern=new SwitchBouncePattern(exact);
            Check(pattern.NormalizedToggleTimes.Count==2,"one-pass bounce source accepted");
            Check(exact.Reads==2,"one-pass bounce exact reads");
            Check(exact.Enumerations==1,"one-pass bounce source not reopened");
            Check(exact.Disposed,"successful bounce source disposed");
            var failed=new PackageBoundaryFixture.Producer<double>(i=>(i+1)/3.0,2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>new SwitchBouncePattern(failed),"bounce source exception refuses partial schedule");
            Check(failed.Reads==2,"bounce source stops at failure");
            Check(failed.Disposed,"failed bounce source disposed");
            Reject(()=>new SwitchBouncePattern(null),"null bounce producer refused");
            Reject(()=>new SwitchBouncePattern(new[] {0.0}),"bounce cannot occur at initial normalized endpoint");
            Reject(()=>new SwitchBouncePattern(new[] {1.0}),"bounce cannot occur at final normalized endpoint");
            Reject(()=>new SwitchBouncePattern(new[] {-.1}),"negative bounce fraction refused");
            Reject(()=>new SwitchBouncePattern(new[] {1.1}),"bounce fraction beyond interval refused");
            Reject(()=>new SwitchBouncePattern(new[] {double.NaN}),"NaN bounce fraction refused");
            Reject(()=>new SwitchBouncePattern(new[] {double.PositiveInfinity}),"infinite bounce fraction refused");
            Reject(()=>new SwitchBouncePattern(new[] {double.NegativeInfinity}),"negative infinite bounce fraction refused");
            Reject(()=>new SwitchBouncePattern(new[] {.2,.2}),"duplicate bounce fractions refused");
            Reject(()=>new SwitchBouncePattern(new[] {.4,.2}),"unordered bounce fractions refused rather than silently sorted");
            var source=new[] {.2,.6};
            var retained=new SwitchBouncePattern(source);
            source[0]=.9;
            Check(retained.NormalizedToggleTimes.First()==.2,"caller array cannot move retained bounce");
            Check(retained.NormalizedToggleTimes.Last()==.6,"caller array cannot reorder retained tail");
            var list=new List<double> {.1,.8};
            var copied=new SwitchBouncePattern(list);
            list.Clear();
            Check(copied.NormalizedToggleTimes.Count==2,"caller list clear cannot erase bounce");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<double>)copied.NormalizedToggleTimes).Clear(),"bounce inventory externally read-only");
            Check(copied.NormalizedToggleTimes.First()==.1,"failed mutation preserves actual bounce fraction");
            var model=Model();
            var plan=Plan(model,bounce:retained);
            Check(ReferenceEquals(plan.Bounce,retained),"immutable bounce definition retained by plan");
            Check(plan.Edges.Any(e=>e.IsBounce),"explicit bounce actually contributes authored schedule edges");
            Check(plan.Edges.All(e=>double.IsFinite(e.Seconds)),"authored schedule retains finite event times");
            Check(plan.Edges.All(e=>e.Seconds>=plan.Commands.First().Seconds),"bounce schedule cannot precede first command");
            Check(plan.EndSeconds>=plan.Edges.Last().Seconds,"complete plan includes last bounce edge");
            var noBounce=Plan(model,bounce:empty);
            Check(noBounce.Edges.All(e=>!e.IsBounce),"empty pattern does not invent deterministic bounce toggles");
            Check(noBounce.Edges.Count<plan.Edges.Count,"retained bounce changes actual schedule rather than display only");
            Check(noBounce.Commands.Count==plan.Commands.Count,"bounce selection cannot invent source commands");
            var recovered=new SwitchBouncePattern(new[] {.3,.7});
            Check(recovered.NormalizedToggleTimes.SequenceEqual(new[] {.3,.7}),"valid bounce remains constructible after refusals");
            Check(empty.NormalizedToggleTimes.Count==0,"later schedule construction cannot mutate earlier empty pattern");
        }
    }
}
