using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperTextBoundaryTests
    {
        public static void Run()
        {
            Newlines();
            Comments();
            SplitNumbers();
            DuplicateSingletons();
            MissingSingletons();
            UnknownRows();
            CoordinateGrammar();
            ContactGrammar();
            ModeGrammar();
            DraftRoundtrip();
            LegacyCompatibility();
            BuildRetainsElectricalRecords();
            BuildWorldCoordinates();
            BuildOccupiedContact();
            BuildMissingSource();
            TextBudgets();
            FieldEscapingRefusal();
            CultureIndependence();
        }
        private static JumperGeometryDraft Draft(JumperLifecycleFixture f)
        {
            return JumperGeometryText.FromWire(f.Current());
        }
        private static void Newlines()
        {
            var f=new JumperLifecycleFixture();
            var draft=Draft(f);
            foreach(string newline in new[] {"\n","\r\n","\r"})
            {
                var parsed=JumperGeometryText.Parse(DraftText(draft,newline));
                Check(parsed.Id==Id,"all newline dialects retain stable id");
                Check(parsed.Start.Equals(draft.Start),"all newline dialects retain start");
                Check(parsed.End.Equals(draft.End),"all newline dialects retain end");
                Check(parsed.Bends.SequenceEqual(draft.Bends),"all newline dialects retain coordinate inventory");
                Check(parsed.ExactPolyline==draft.ExactPolyline,"all newline dialects retain authored intent");
            }
        }
        private static void Comments()
        {
            var f=new JumperLifecycleFixture();
            string text="# leading comment\r"+DraftText(Draft(f),"\r")+"# tail\r";
            var parsed=JumperGeometryText.Parse(text);
            Check(parsed.Id==Id,"CR comment cannot swallow following document");
            Check(parsed.Bends.Count==2,"CR comments do not erase controls");
            var built=parsed.Build(f.Context);
            Same(built,f.Current(),"commented document retains complete wire when built");
        }
        private static void SplitNumbers()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            RejectArgument(()=>JumperGeometryText.Parse(text+"bend|1\r2|0|0\n"),"CR cannot concatenate X fragments into twelve");
            RejectArgument(()=>JumperGeometryText.Parse(text+"bend|0|1e\r2|0\n"),"CR cannot concatenate exponent fragments");
            RejectArgument(()=>JumperGeometryText.Parse(text.Replace("id|"+Id,"id|fixture.\rjumper")),"CR cannot concatenate stable identity fragments");
            Check(f.Current().Bends.Count==2,"rejected parsing cannot mutate live controls");
        }
        private static void DuplicateSingletons()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            foreach(string line in text.Split('\n').Where(l=>l.Length>0&&!l.StartsWith("#")&&!l.StartsWith("bend|")))
                RejectArgument(()=>JumperGeometryText.Parse(text+line+"\n"),"duplicate metadata singleton refused rather than last-write-wins");
            var repeated=JumperGeometryText.Parse(text+"bend|0|0|0\nbend|0|0|0\n");
            Check(repeated.Bends.Count==4,"repeated bend rows remain explicit ordered geometry");
        }
        private static void MissingSingletons()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            foreach(string key in new[] {"id","start","end","frame","basis"})
            {
                string missing=string.Join("\n",text.Split('\n').Where(l=>!l.StartsWith(key+"|",StringComparison.Ordinal)));
                RejectArgument(()=>JumperGeometryText.Parse(missing),"required metadata cannot be inferred: "+key);
            }
            Check(f.Current()!=null,"missing metadata refusal creates no live replacement");
        }
        private static void UnknownRows()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            foreach(string row in new[] {"unknown|x","voltage|5","resistance|0","ID|wire","bend|1|2","bend|1|2|3|4"})
                RejectArgument(()=>JumperGeometryText.Parse(text+row+"\n"),"unknown or malformed row refused");
            Check(f.Current().Resistance.Typ==.02,"geometry format cannot import electrical resistance defaults");
        }
        private static void CoordinateGrammar()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            foreach(string scalar in new[] {"NaN","Infinity","-Infinity","1e999","1,2","1mm","10.001","-10.001"})
                RejectArgument(()=>JumperGeometryText.Parse(text+"bend|"+scalar+"|0|0\n"),"unsupported coordinate grammar or envelope refused");
            var parsed=JumperGeometryText.Parse(text+"bend|1e-3|-2e-3|+3e-3\n");
            Check(parsed.Bends.Last().X==.001,"finite scientific coordinates accepted");
            Check(parsed.Bends.Last().Y==-.002,"signed scientific coordinates retained");
        }
        private static void ContactGrammar()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            var row=text.Split('\n').Single(l=>l.StartsWith("start|"));
            var fields=row.Split('|');
            foreach(string position in new[] {"-1","0.5","NaN","2147483648"})
            {
                var copy=(string[])fields.Clone();
                copy[3]=position;
                RejectArgument(()=>JumperGeometryText.Parse(text.Replace(row,string.Join("|",copy))),"hole position must be explicit nonnegative integer");
            }
            foreach(string kind in new[] {"Terminal","unknown","0"})
            {
                var copy=(string[])fields.Clone();
                copy[4]=kind;
                RejectArgument(()=>JumperGeometryText.Parse(text.Replace(row,string.Join("|",copy))),"hole kind is exact terminal/rail token");
            }
        }
        private static void ModeGrammar()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            RejectArgument(()=>JumperGeometryText.Parse(text.Replace("frame|start-local","frame|screen")),"unknown coordinate frame refused");
            RejectArgument(()=>JumperGeometryText.Parse(text.Replace("path|polyline","path|smooth")),"unknown path mode refused");
            var world=JumperGeometryText.Parse(text.Replace("frame|start-local","frame|world"));
            Check(world.WorldCoordinates,"world frame explicitly retained");
            var legacy=JumperGeometryText.Parse(text.Replace("path|polyline","path|legacy"));
            Check(!legacy.ExactPolyline,"legacy routing intent explicitly retained");
        }
        private static void DraftRoundtrip()
        {
            var f=new JumperLifecycleFixture();
            var draft=Draft(f);
            string text=JumperGeometryText.Format(draft);
            var reopened=JumperGeometryText.Parse(text);
            Check(JumperGeometryText.Format(reopened)==text,"format/parse is deterministic");
            Check(reopened.Basis==draft.Basis,"explicit edit basis retained");
            Same(reopened.Build(f.Context),f.Current(),"roundtrip retains real contacts and electrical records");
            RejectArgument(()=>JumperGeometryText.Format(null),"null draft cannot be formatted");
        }
        private static void LegacyCompatibility()
        {
            var f=new JumperLifecycleFixture();
            string text=DraftText(Draft(f));
            string withoutPath=string.Join("\n",text.Split('\n').Where(l=>!l.StartsWith("path|")));
            var legacy=JumperGeometryText.Parse(withoutPath);
            Check(!legacy.ExactPolyline,"historical missing path row remains legacy");
            Check(legacy.Bends.Count==2,"historical missing mode does not erase anchors");
            Check(legacy.Build(f.Context).HasAuthoredPath,"legacy anchors still form authored path");
        }
        private static void BuildRetainsElectricalRecords()
        {
            var f=new JumperLifecycleFixture();
            var draft=Draft(f);
            var changed=new JumperGeometryDraft(Id,draft.Start,draft.End,false,new[] {new WireRoutePoint(.01,0,.05)},"authored",true);
            var built=changed.Build(f.Context);
            Check(JumperEditValue.Same(built.Resistance,f.Current().Resistance),"draft build retains original contact coefficient");
            Check(JumperEditValue.Same(built.Conductor,f.Current().Conductor),"draft build retains original conductor law");
            Check(built.ColorHex==f.Current().ColorHex&&built.Role==f.Current().Role,"geometry text retains appearance and role");
            Check(built.Bends.Count==1&&built.Bends[0].Z==.05,"draft build adopts only explicit new controls");
            Check(f.Current().Bends.Count==2,"draft build does not auto-adopt candidate");
        }
        private static void BuildWorldCoordinates()
        {
            var f=new JumperLifecycleFixture();
            f.Board.SetPlacement(new Placement(.1,.2,.03,Math.PI*.5));
            var point=new WireRoutePoint(.11,.21,.05);
            var draft=new JumperGeometryDraft(Id,f.Hole(0),f.Hole(1),true,new[] {point},"world frame",true);
            var built=draft.Build(f.Context);
            var local=built.Bends[0];
            f.Board.LocalToWorld(local.X,local.Y,local.Z,out double x,out double y,out double z);
            Near(x,point.X,"world draft X transformed through actual board frame");
            Near(y,point.Y,"world draft Y transformed through actual board frame");
            Near(z,point.Z,"world draft Z transformed through actual board frame");
        }
        private static void BuildOccupiedContact()
        {
            var f=new JumperLifecycleFixture();
            var draft=new JumperGeometryDraft(Id,f.Hole(0),f.Hole(4),false,f.Current().Bends,"retarget",true);
            f.Seats.Seat(PinId.Of(new ComponentInstanceId("part"),"P"),f.Hole(4));
            RejectState(()=>draft.Build(f.Context),"draft cannot adopt component-occupied contact");
            Check(f.Current().End.Equals(f.Hole(1)),"draft refusal preserves original end");
            Check(draft.Build(f.Context,false).End.Equals(f.Hole(4)),"explicit batch preparation may defer final-state occupancy check");
        }
        private static void BuildMissingSource()
        {
            var f=new JumperLifecycleFixture();
            var draft=Draft(f);
            f.Workspace.RemoveJumper(Id);
            RejectArgument(()=>draft.Build(f.Context),"deleted wire cannot be recreated by geometry import");
            Check(f.Workspace.Jumpers.Count==0,"deleted-source refusal cannot synthesize electrical law");
            RejectArgument(()=>draft.Build(null),"missing live context refused");
        }
        private static void TextBudgets()
        {
            RejectArgument(()=>JumperGeometryText.Parse(null),"null geometry text refused");
            RejectArgument(()=>JumperGeometryText.Parse(new string(' ',131073)),"over-budget text refused");
            RejectArgument(()=>JumperGeometryText.Parse(new string('\n',281)),"over-budget physical line count refused");
            var f=new JumperLifecycleFixture();
            var draft=Draft(f);
            var tooMany=Enumerable.Range(0,257).Select(i=>new WireRoutePoint(0,0,0));
            RejectArgument(()=>new JumperGeometryDraft(Id,draft.Start,draft.End,false,tooMany,"basis"),"over-budget draft controls refused");
        }
        private static void FieldEscapingRefusal()
        {
            var f=new JumperLifecycleFixture();
            foreach(string basis in new[] {"contains|separator","contains\rreturn","contains\nnewline"})
            {
                var draft=new JumperGeometryDraft(Id,f.Hole(0),f.Hole(1),false,f.Current().Bends,basis);
                RejectArgument(()=>JumperGeometryText.Format(draft),"format cannot silently lose field content");
            }
        }
        private static void CultureIndependence()
        {
            var f=new JumperLifecycleFixture();
            string expected=JumperGeometryText.Format(Draft(f));
            var old=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(JumperGeometryText.Format(Draft(f))==expected,"geometry format independent of current culture");
                Check(JumperGeometryText.Parse(expected).Bends[0].X==-.01,"invariant decimal point retained under Swedish culture");
            }
            finally {CultureInfo.CurrentCulture=old;}
        }
    }
}
