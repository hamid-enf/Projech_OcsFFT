using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperBatchTextBoundaryTests
    {
        public static void Run()
        {
            ExportSelection();
            ExportInvalidSelection();
            ExportOrder();
            NewlineDialects();
            HeaderBoundaries();
            BlockBoundaries();
            IdentityMismatch();
            UnknownOutsideRows();
            InnerGrammarStillApplies();
            BasisEncoding();
            ConstructorValidation();
            CallerInventoryIsolation();
            DraftBudget();
            ProducerDisposal();
            BuildIsNotAdoption();
            BuildSwapsContacts();
            BuildConflict();
            PrepareRoundtrip();
            NoOpPreparation();
            TextBudgets();
            CultureRoundtrip();
        }
        private static JumperBatchDraft Draft(JumperLifecycleFixture f)
        {
            f.Peer();
            return JumperBatchText.FromWorkspace(f.Workspace,new[] {Id,"fixture.peer"});
        }
        private static string Text(JumperLifecycleFixture f)
        {
            return JumperBatchText.Format(Draft(f)).Replace("\r\n","\n");
        }
        private static void ExportSelection()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var draft=JumperBatchText.FromWorkspace(f.Workspace,new[] {Id});
            Check(draft.Jumpers.Count==1,"batch export contains exactly selected wires");
            Check(draft.Jumpers[0].Id==Id,"batch export retains selected stable identity");
            Check(draft.Jumpers[0].Start.Equals(f.Hole(0)),"batch export retains physical start");
            Check(draft.Jumpers[0].Bends.SequenceEqual(f.Current().Bends),"batch export retains ordered controls");
            Check(draft.Jumpers[0].ExactPolyline,"batch export retains authored polyline intent");
            Check(f.Workspace.Jumpers.Count==2,"selection export never deletes unselected peer");
        }
        private static void ExportInvalidSelection()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>JumperBatchText.FromWorkspace(null,new[] {Id}),"null export workspace refused");
            RejectArgument(()=>JumperBatchText.FromWorkspace(f.Workspace,null),"null export selection refused");
            RejectArgument(()=>JumperBatchText.FromWorkspace(f.Workspace,Array.Empty<string>()),"empty export refused");
            RejectArgument(()=>JumperBatchText.FromWorkspace(f.Workspace,new[] {Id,Id}),"duplicate export selection refused");
            RejectArgument(()=>JumperBatchText.FromWorkspace(f.Workspace,new[] {"missing"}),"missing export wire refused");
            RejectArgument(()=>JumperBatchText.FromWorkspace(f.Workspace,new string[] {null}),"null selected id refused");
            Check(f.Workspace.Jumpers.Count==1,"malformed exports cannot alter source inventory");
        }
        private static void ExportOrder()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var draft=JumperBatchText.FromWorkspace(f.Workspace,new[] {"fixture.peer",Id});
            Check(draft.Jumpers[0].Id=="fixture.peer","export order follows explicit selection");
            Check(draft.Jumpers[1].Id==Id,"export does not silently sort selection into inventory order");
            var reopened=JumperBatchText.Parse(JumperBatchText.Format(draft));
            Check(reopened.Jumpers.Select(w=>w.Id).SequenceEqual(draft.Jumpers.Select(w=>w.Id)),"batch parse retains block order");
        }
        private static void NewlineDialects()
        {
            var f=new JumperLifecycleFixture();
            string text=Text(f);
            foreach(string newline in new[] {"\n","\r","\r\n"})
            {
                var parsed=JumperBatchText.Parse(text.Replace("\n",newline));
                Check(parsed.Jumpers.Count==2,"all batch newline dialects retain block count");
                Check(parsed.Jumpers[0].Id==Id,"CR cannot join block header with inner identity");
                Check(parsed.Jumpers[1].Id=="fixture.peer","CR cannot merge finish and next begin");
                Check(parsed.Jumpers[1].Bends.Count==2,"CR comments cannot swallow peer geometry");
                var built=parsed.Build(f.Context);
                Same(built[0],f.Current(),"CR import retains first complete electrical record");
                Same(built[1],f.Current("fixture.peer"),"CR import retains second electrical record");
            }
        }
        private static void HeaderBoundaries()
        {
            var f=new JumperLifecycleFixture();
            string text=Text(f);
            string header=text.Split('\n').Single(l=>l.StartsWith("batchbasis|"));
            RejectArgument(()=>JumperBatchText.Parse(text.Replace(header,"")),"batch basis mandatory");
            RejectArgument(()=>JumperBatchText.Parse(header+"\n"+text),"batch basis unique");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace(header,"batchbasis|")),"empty batch basis refused");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace(header,"batchbasis|a|b")),"batch basis cannot split into extra fields");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace(header,"batchbasis|"+new string('x',513))),"batch basis bounded");
            var moved=JumperBatchText.Parse(text.Replace(header+"\n","")+header+"\n");
            Check(moved.Jumpers.Count==2,"basis outside blocks need not precede blocks");
        }
        private static void BlockBoundaries()
        {
            var f=new JumperLifecycleFixture();
            string text=Text(f);
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("finish|"+Id,"")),"unterminated block cannot consume next block");
            RejectArgument(()=>JumperBatchText.Parse(text+"begin|trailing\n"),"trailing unclosed block refused");
            RejectArgument(()=>JumperBatchText.Parse("finish|orphan\n"+text),"orphan finish refused");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("begin|"+Id,"begin|"+Id+"\nbegin|nested")),"nested blocks refused");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("begin|"+Id,"begin|")),"empty begin id refused");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("finish|"+Id,"finish|")),"empty finish id refused");
            Check(f.Workspace.Jumpers.Count==2,"block syntax failures do not mutate live inventory");
        }
        private static void IdentityMismatch()
        {
            var f=new JumperLifecycleFixture();
            string text=Text(f);
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("finish|"+Id,"finish|other")),"finish must close matching stable identity");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("id|"+Id,"id|other")),"inner identity must match enclosing block");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("fixture.peer",Id)),"duplicate block identity refused");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("begin|"+Id,"begin|bad/id")),"begin identity uses stable alphabet");
            Check(f.Current().Id==Id,"syntax identity cannot rename real wire");
        }
        private static void UnknownOutsideRows()
        {
            var f=new JumperLifecycleFixture();
            string text=Text(f);
            foreach(string row in new[] {"id|orphan","bend|0|0|0","beginning|wire","finish","batchbasis","resistance|0"})
                RejectArgument(()=>JumperBatchText.Parse(text+row+"\n"),"unknown outside-block row refused");
            var parsed=JumperBatchText.Parse("# outside comment\r"+text+"# trailing comment\r");
            Check(parsed.Jumpers.Count==2,"outside comments safely ignored without joining rows");
        }
        private static void InnerGrammarStillApplies()
        {
            var f=new JumperLifecycleFixture();
            string text=Text(f);
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("path|polyline","path|spline")),"batch cannot bypass path mode grammar");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("frame|start-local","frame|camera")),"batch cannot import screen coordinate frame");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("bend|","bend|NaN|")),"batch cannot bypass inner coordinate grammar");
            RejectArgument(()=>JumperBatchText.Parse(text.Replace("finish|"+Id,"basis|duplicate\nfinish|"+Id)),"batch preserves singleton uniqueness inside block");
            Check(f.Current().Bends.Count==2,"inner parse refusal does not partially import geometry");
        }
        private static void BasisEncoding()
        {
            var f=new JumperLifecycleFixture();
            var wire=JumperGeometryText.FromWire(f.Current());
            foreach(string basis in new[] {"a|b","a\rb","a\nb"})
            {
                var draft=new JumperBatchDraft(basis,new[] {wire});
                RejectArgument(()=>JumperBatchText.Format(draft),"batch format refuses lossy basis encoding");
            }
            RejectArgument(()=>JumperBatchText.Format(null),"null batch cannot be formatted");
            var trimmed=new JumperBatchDraft("  explicit basis  ",new[] {wire});
            Check(trimmed.Basis=="explicit basis","batch constructor normalizes exterior basis whitespace");
        }
        private static void ConstructorValidation()
        {
            var f=new JumperLifecycleFixture();
            var wire=JumperGeometryText.FromWire(f.Current());
            RejectArgument(()=>new JumperBatchDraft(null,new[] {wire}),"null basis refused");
            RejectArgument(()=>new JumperBatchDraft(" ",new[] {wire}),"blank basis refused");
            RejectArgument(()=>new JumperBatchDraft("basis",null),"null block inventory refused");
            RejectArgument(()=>new JumperBatchDraft("basis",Array.Empty<JumperGeometryDraft>()),"empty block inventory refused");
            RejectArgument(()=>new JumperBatchDraft("basis",new[] {wire,null}),"null later block refused");
            RejectArgument(()=>new JumperBatchDraft("basis",new[] {wire,wire}),"duplicate later block refused");
            Check(f.Current()!=null,"malformed draft construction has no adoption side effect");
        }
        private static void CallerInventoryIsolation()
        {
            var f=new JumperLifecycleFixture();
            var wire=JumperGeometryText.FromWire(f.Current());
            var list=new List<JumperGeometryDraft> {wire};
            var draft=new JumperBatchDraft("basis",list);
            list.Clear();
            Check(draft.Jumpers.Count==1,"caller clearing block list cannot clear saved draft");
            Check(draft.Jumpers[0].Id==Id,"copied block inventory retains immutable child identity");
            Check(draft.Build(f.Context).Count==1,"saved draft remains buildable after caller list cleared");
        }
        private static JumperGeometryDraft WithId(JumperLifecycleFixture f,int i)
        {
            return new JumperGeometryDraft("wire."+i,f.Hole(0),f.Hole(1),false,Array.Empty<WireRoutePoint>(),"budget",true);
        }
        private static void DraftBudget()
        {
            var f=new JumperLifecycleFixture();
            var max=new JumperBatchDraft("basis",Enumerable.Range(0,64).Select(i=>WithId(f,i)));
            Check(max.Jumpers.Count==64,"batch permits supported maximum block count");
            Check(JumperBatchText.Parse(JumperBatchText.Format(max)).Jumpers.Count==64,"maximum block inventory text roundtrips");
            RejectArgument(()=>new JumperBatchDraft("basis",Enumerable.Range(0,65).Select(i=>WithId(f,i))),"65th block refused");
            Check(f.Workspace.Jumpers.Count==1,"syntactic batch budget fixtures cannot synthesize physical wires");
        }
        private sealed class Blocks : IEnumerable<JumperGeometryDraft>
        {
            internal int Count;
            internal bool Disposed;
            private readonly JumperLifecycleFixture _fixture;
            internal Blocks(JumperLifecycleFixture fixture) {_fixture=fixture;}
            public IEnumerator<JumperGeometryDraft> GetEnumerator()
            {
                try
                {
                    for(int i=0;;i++)
                    {
                        Count++;
                        if(Count>65) throw new InvalidOperationException("producer consumed beyond refusal boundary");
                        yield return WithId(_fixture,i);
                    }
                }
                finally {Disposed=true;}
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        private static void ProducerDisposal()
        {
            var blocks=new Blocks(new JumperLifecycleFixture());
            RejectArgument(()=>new JumperBatchDraft("basis",blocks),"infinite block producer bounded");
            Check(blocks.Count==65,"batch stops consumption at first unsupported block");
            Check(blocks.Disposed,"batch disposes producer on budget refusal");
        }
        private static void BuildIsNotAdoption()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var a=JumperGeometryText.FromWire(f.Moved());
            var b=JumperGeometryText.FromWire(f.Moved("fixture.peer"));
            var draft=new JumperBatchDraft("explicit geometry",new[] {a,b});
            var built=draft.Build(f.Context);
            Check(built.Count==2,"batch builds all candidates");
            Check(built[0].Bends[0].X==-.02,"built batch contains requested first geometry");
            Check(f.Current().Bends[0].X==-.01,"build cannot partially adopt first geometry");
            Check(f.Current("fixture.peer").Bends[0].X==-.01,"build cannot partially adopt second geometry");
            built[0].Resistance.ValidWithin(0,1);
            Check(f.Current().Resistance.Validity==null,"built candidate coefficient independently owned");
        }
        private static void BuildSwapsContacts()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var a=JumperGeometryText.FromWire(f.Wire(Id,2,3));
            var b=JumperGeometryText.FromWire(f.Wire("fixture.peer",0,1));
            var draft=new JumperBatchDraft("swap final contacts",new[] {a,b});
            var built=draft.Build(f.Context);
            Check(built[0].Start.Equals(f.Hole(2)),"batch build uses final-state not sequential occupancy");
            Check(built[1].Start.Equals(f.Hole(0)),"swapped second candidate accepted atomically");
            Check(f.Current().Start.Equals(f.Hole(0)),"building swap never changes live start");
            Check(draft.Prepare(f.Context).ContactChanges==2,"prepared swap reports both electrical contact changes");
        }
        private static void BuildConflict()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var a=JumperGeometryText.FromWire(f.Wire(Id,4,5));
            var b=JumperGeometryText.FromWire(f.Wire("fixture.peer",4,6));
            var draft=new JumperBatchDraft("conflicting contacts",new[] {a,b});
            RejectState(()=>draft.Build(f.Context),"batch text cannot assign same final aperture twice");
            Check(f.Current().Start.Equals(f.Hole(0)),"later build conflict leaves first source unchanged");
            Check(f.Current("fixture.peer").Start.Equals(f.Hole(2)),"later build conflict leaves peer source unchanged");
            RejectArgument(()=>draft.Build(null),"null batch build context refused");
        }
        private static void PrepareRoundtrip()
        {
            var f=new JumperLifecycleFixture();
            var draft=new JumperBatchDraft("geometry import",new[] {JumperGeometryText.FromWire(f.Moved())});
            string text=JumperBatchText.Format(draft);
            var parsed=JumperBatchText.Parse(text);
            Check(JumperBatchText.Format(parsed)==text,"batch serialization deterministic");
            var change=parsed.Prepare(f.Context);
            Check(!change.Applied&&!change.ChangesElectricalModel,"prepared geometry import remains pending and nonelectrical");
            change.Apply(f.Context,false);
            Same(f.Current(),change.After[0],"explicit prepared batch adopts imported geometry");
            change.Undo(f.Context,false);
            Same(f.Current(),change.Before[0],"imported batch retains complete rollback record");
        }
        private static void NoOpPreparation()
        {
            var f=new JumperLifecycleFixture();
            var draft=JumperBatchText.FromWorkspace(f.Workspace,new[] {Id});
            Check(draft.Build(f.Context).Count==1,"no-op draft can still be inspected");
            RejectArgument(()=>draft.Prepare(f.Context),"no-op import cannot consume history capacity");
            Check(f.Current().Bends[0].X==-.01,"no-op preparation leaves physical geometry unchanged");
        }
        private static void TextBudgets()
        {
            RejectArgument(()=>JumperBatchText.Parse(null),"null batch text refused");
            RejectArgument(()=>JumperBatchText.Parse(""),"empty batch text refused");
            RejectArgument(()=>JumperBatchText.Parse(new string(' ',524289)),"batch character budget enforced before parsing");
            RejectArgument(()=>JumperBatchText.Parse(new string('\n',8192)),"batch line budget enforced even for blank rows");
            RejectArgument(()=>JumperBatchText.Parse("batchbasis|only header\n"),"header-only batch refused");
        }
        private static void CultureRoundtrip()
        {
            var f=new JumperLifecycleFixture();
            var draft=Draft(f);
            string expected=JumperBatchText.Format(draft);
            var previous=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(JumperBatchText.Format(draft)==expected,"batch text independent of current culture");
                var parsed=JumperBatchText.Parse(expected);
                Check(parsed.Jumpers[0].Bends[0].X==-.01,"batch decimal point invariant under Swedish culture");
                Check(parsed.Basis==draft.Basis,"culture cannot rewrite batch edit basis");
            }
            finally {CultureInfo.CurrentCulture=previous;}
        }
    }
}
