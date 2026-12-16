using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathControlEditTests
    {
        public static void Run()
        {
            Append();
            Insert();
            Replace();
            Remove();
            Clear();
            Reverse();
            Translate();
            IndexFailures();
        }
        private static void Append()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Append(P(.03)));
            var next=draft.Candidate();
            Check(Route(next).ControlPoints.Count==3,"append adds exactly one authored control");
            Point(Route(next).ControlPoints[0],Route(source).ControlPoints[0],"append retains first control");
            Point(Route(next).ControlPoints[1],Route(source).ControlPoints[1],"append retains second control");
            Point(Route(next).ControlPoints[2],P(.03),"append retains exact requested world position");
            Identity(Route(source),Route(next));
            Sections(source,next);
            Check(draft.ControlsBefore==2&&draft.ControlsAfter==3,"append review records before/after counts");
        }
        private static void Insert()
        {
            var source=Source();
            var next=Draft(source,WirePathEdit.Insert(1,P(.03))).Candidate();
            Point(Route(next).ControlPoints[0],Route(source).ControlPoints[0],"insert retains leading control");
            Point(Route(next).ControlPoints[1],P(.03),"insert uses requested index");
            Point(Route(next).ControlPoints[2],Route(source).ControlPoints[1],"insert shifts trailing control");
            var start=Draft(source,WirePathEdit.Insert(0,P(-.03))).Candidate();
            Point(Route(start).ControlPoints[0],P(-.03),"index zero inserts before first control, not before start pin");
            var end=Draft(source,WirePathEdit.Insert(2,P(.04))).Candidate();
            Point(Route(end).ControlPoints[2],P(.04),"count index is legal insertion before end pin");
            Identity(Route(source),Route(start));
        }
        private static void Replace()
        {
            var source=Source();
            var next=Draft(source,WirePathEdit.Replace(1,P(.04,.06,.02))).Candidate();
            Check(Route(next).ControlPoints.Count==2,"replace retains control inventory length");
            Point(Route(next).ControlPoints[0],Route(source).ControlPoints[0],"replace retains other control");
            Point(Route(next).ControlPoints[1],P(.04,.06,.02),"replace changes all three requested coordinates");
            Identity(Route(source),Route(next));
            Sections(source,next);
        }
        private static void Remove()
        {
            var source=Source();
            var next=Draft(source,WirePathEdit.Remove(0)).Candidate();
            Check(Route(next).ControlPoints.Count==1,"remove deletes exactly one control");
            Point(Route(next).ControlPoints[0],Route(source).ControlPoints[1],"remove closes array without moving trailing control");
            var last=Draft(next,WirePathEdit.Remove(0)).Candidate();
            Check(Route(last).ControlPoints.Count==0,"removing final control leaves route between original pins");
            Identity(Route(source),Route(last));
        }
        private static void Clear()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Clear());
            Check(draft.ControlsBefore==2&&draft.ControlsAfter==0,"clear review records whole control inventory removal");
            Check(Route(draft.Candidate()).ControlPoints.Count==0,"clear retains route with no interior points");
            Identity(Route(source),Route(draft.Candidate()));
            Sections(source,draft.Candidate());
            Check(!Draft(draft.Candidate(),WirePathEdit.Clear()).ChangesDocument,"clearing an already straight control list is no-op");
        }
        private static void Reverse()
        {
            var source=Source();
            var next=Draft(source,WirePathEdit.ReverseControls()).Candidate();
            Point(Route(next).ControlPoints[0],Route(source).ControlPoints[1],"reverse first is previous last control");
            Point(Route(next).ControlPoints[1],Route(source).ControlPoints[0],"reverse last is previous first control");
            Identity(Route(source),Route(next));
            Same(Draft(next,WirePathEdit.ReverseControls()).Candidate(),source,"reversing controls twice restores exact document");
        }
        private static void Translate()
        {
            var source=Source();
            var next=Draft(source,WirePathEdit.Translate(.03,-.02,.04)).Candidate();
            for(int i=0;i<2;i++)
            {
                var old=Route(source).ControlPoints[i];
                Point(Route(next).ControlPoints[i],P(old.X+.03,old.Y-.02,old.Z+.04),"translate applies exact delta to every control");
            }
            Identity(Route(source),Route(next));
            Sections(source,next);
        }
        private static void IndexFailures()
        {
            var source=Source();
            Bad(()=>Draft(source,WirePathEdit.Insert(-1,P())),"negative insertion refused");
            Bad(()=>Draft(source,WirePathEdit.Insert(3,P())),"insertion beyond count refused");
            Bad(()=>Draft(source,WirePathEdit.Replace(2,P())),"replace count cannot target end terminal");
            Bad(()=>Draft(source,WirePathEdit.Remove(-1)),"negative deletion refused");
            Bad(()=>Draft(source,WirePathEdit.Remove(2)),"delete count cannot delete end terminal");
            Check(Route(source).ControlPoints.Count==2,"invalid index requests leave source controls intact");
        }
    }
}
