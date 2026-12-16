using System;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathSerializationTests
    {
        public static void Run()
        {
            EveryMode();
            ExtremeSupportedControls();
            NamedPinOrder();
            AppearanceRoundtrip();
            EmptyControlRoundtrip();
            SavedStatePreserved();
            ReopenedAuthorizes();
            SequentialReopen();
        }
        private static void EveryMode()
        {
            var source=Source();
            foreach(WireRoutingMode mode in Enum.GetValues(typeof(WireRoutingMode)))
            {
                var next=Draft(source,WirePathEdit.Mode(mode)).Candidate();
                var reopened=LabProject.FromJson(next.ToJson());
                Check(reopened.Ok,"each routing mode candidate strictly reopens");
                Check(Route(reopened.Project).Mode==mode,"strict reopen retains explicit rendering policy");
                Check(Route(reopened.Project).ControlPoints.Count==2,"strict reopen retains authored control count for every mode");
                Point(Route(reopened.Project).ControlPoints[1],Route(source).ControlPoints[1],"strict reopen does not bake mode-specific points");
                Identity(Route(source),Route(reopened.Project));
            }
        }
        private static void ExtremeSupportedControls()
        {
            var source=Controls();
            var draft=WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Append(P(-.5,.5,-.5)),WirePathEdit.Append(P(.5,-.5,.5))});
            var reopened=LabProject.FromJson(draft.Candidate().ToJson());
            Check(reopened.Ok,"all supported signed coordinate extremes strictly reopen");
            Point(Route(reopened.Project).ControlPoints[0],P(-.5,.5,-.5),"negative boundary coordinate retained exactly");
            Point(Route(reopened.Project).ControlPoints[1],P(.5,-.5,.5),"positive boundary coordinate retained exactly");
            Same(reopened.Project,draft.Candidate(),"boundary document canonical roundtrip is stable");
        }
        private static void NamedPinOrder()
        {
            var source=Source();
            var first=Route(source);
            source.WireRoutes.Set(new WireRoute(Id,first.EndPin,first.StartPin,first.ControlPoints,first.Mode,first.ColorArgb,first.RadiusMetres));
            var next=Draft(source,WirePathEdit.ReverseControls()).Candidate();
            var reopened=LabProject.FromJson(next.ToJson());
            Check(reopened.Ok,"reverse-oriented named route strictly reopens after control reversal");
            Check(Route(reopened.Project).StartPin==first.EndPin,"serialization retains explicitly reversed start identity, not normalized lexical pin order");
            Check(Route(reopened.Project).EndPin==first.StartPin,"serialization retains explicitly reversed end identity");
            Identity(Route(source),Route(reopened.Project));
        }
        private static void AppearanceRoundtrip()
        {
            var source=Source();
            foreach(uint color in new[] {0x01000000u,0x7FABCDEFu,0xFFFFFFFFu})
            {
                var next=Draft(source,WirePathEdit.Appearance(color,.0012345)).Candidate();
                var reopened=LabProject.FromJson(next.ToJson());
                Check(reopened.Ok,"nonzero-alpha appearance strictly reopens");
                Check(Route(reopened.Project).ColorArgb==color,"all ARGB bits retained across strict reopening");
                Near(Route(reopened.Project).RadiusMetres,.0012345,"fractional millimetre radius retained in serialized metres");
                Sections(source,reopened.Project);
            }
        }
        private static void EmptyControlRoundtrip()
        {
            var source=Source();
            var cleared=Draft(source,WirePathEdit.Clear()).Candidate();
            var reopened=LabProject.FromJson(cleared.ToJson());
            Check(reopened.Ok,"empty authored controls strictly reopen");
            Check(reopened.Project.WireRoutes.Count==1,"empty authored path remains an explicit saved route");
            Check(Route(reopened.Project).ControlPoints.Count==0,"strict reopen never invents midpoint for empty controls");
            Identity(Route(source),Route(reopened.Project));
            Check(!Draft(reopened.Project,WirePathEdit.Clear()).ChangesDocument,"clear remains canonical no-op after reopening");
        }
        private static void SavedStatePreserved()
        {
            var source=Source();
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("saved.capacitor.voltage"),.75);
            source.State.ModelVersions["capacitor.ceramic"]=1;
            var next=Draft(source,WirePathEdit.Append(P())).Candidate();
            Sections(source,next);
            using(var a=JsonDocument.Parse(source.ToJson()))
            using(var b=JsonDocument.Parse(next.ToJson()))
                Check(a.RootElement.GetProperty("state").GetRawText()==b.RootElement.GetProperty("state").GetRawText(),"route geometry edit preserves canonical saved state snapshot");
            Check(LabProject.FromJson(next.ToJson()).Ok,"route edit with saved state strictly reopens without solver stepping");
        }
        private static void ReopenedAuthorizes()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Append(P()));
            var reopened=LabProject.FromJson(source.ToJson());
            Check(reopened.Ok,"original source strict reopening available");
            var plan=draft.Authorize(reopened.Project);
            Check(plan.MatchesBefore(source),"canonical strict reopening satisfies exact authoring precondition");
            Check(plan.MatchesAfter(draft.Candidate()),"reopened authorization retains exact frozen route candidate");
        }
        private static void SequentialReopen()
        {
            var source=Source();
            var next=Draft(source,WirePathEdit.Append(P(.03))).Candidate();
            for(int i=0;i<8;i++)
            {
                var reopened=LabProject.FromJson(next.ToJson());
                Check(reopened.Ok,"successive route roundtrip remains strict");
                Same(reopened.Project,next,"successive route roundtrip retains exact canonical document");
                next=reopened.Project;
            }
            Check(Route(next).ControlPoints.Count==3,"successive roundtrip does not duplicate or decimate controls");
        }
    }
}
