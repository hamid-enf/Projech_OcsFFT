using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperContextBoundaryTests
    {
        public static void Run()
        {
            ContextArguments();
            ResolveLocalHole();
            ResolveTranslatedHole();
            ResolveRotatedHole();
            ResolveMissingBoard();
            ResolveMissingStrip();
            ResolveWrongKind();
            ResolveMissingPosition();
            OwnOccupancyExemption();
            PeerOccupancy();
            SeatOccupancy();
            ExternalOccupancy();
            CandidateIdentity();
            CandidateSeatConflict();
            CandidatePeerConflict();
            BatchArguments();
            BatchIdentity();
            BatchFinalState();
            BatchUnselectedPeer();
            BatchPartConflict();
            BatchExternalConflict();
            CandidateReadOnly();
            ResolveReadOnly();
            ReadOnlyBatchProvider();
        }
        private static void ContextArguments()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>new JumperEditContext(null,f.Seats),"context requires explicit workspace");
            RejectArgument(()=>new JumperEditContext(f.Workspace,null),"context requires explicit seat map");
            var context=new JumperEditContext(f.Workspace,f.Seats);
            Check(ReferenceEquals(context.Workspace,f.Workspace),"context retains live workspace authority");
            Check(ReferenceEquals(context.Seats,f.Seats),"context retains live seating authority");
            Check(f.Seats.Count==0,"context construction cannot invent occupied terminals");
        }
        private static void ResolveLocalHole()
        {
            var f=new JumperLifecycleFixture();
            var hole=f.Hole(4,1);
            double x,y;
            Check(f.Board.Definition.TryGetHolePosition(hole,out x,out y),"fixture aperture resolves in retained definition");
            var point=f.Context.Resolve(hole);
            Near(point.X,x,"identity-frame hole resolves actual definition X");
            Near(point.Y,y,"identity-frame hole resolves actual definition Y");
            Near(point.Z,0,"untranslated board aperture lies at board plane");
            Check(f.Current().Start.Equals(f.Hole(0)),"hole lookup does not retarget any wire");
        }
        private static void ResolveTranslatedHole()
        {
            var f=new JumperLifecycleFixture();
            var hole=f.Hole(4,1);
            double x,y;
            f.Board.Definition.TryGetHolePosition(hole,out x,out y);
            f.Board.SetPlacement(new Placement(.13,-.07,.023,0));
            var point=f.Context.Resolve(hole);
            Near(point.X,x+.13,"hole resolve includes board X translation");
            Near(point.Y,y-.07,"hole resolve includes board Y translation");
            Near(point.Z,.023,"hole resolve includes board elevation");
            Check(f.Current().Bends[0].X==-.01,"resolving moved frame does not mutate local controls");
        }
        private static void ResolveRotatedHole()
        {
            var f=new JumperLifecycleFixture();
            var hole=f.Hole(5,2);
            double x,y;
            f.Board.Definition.TryGetHolePosition(hole,out x,out y);
            f.Board.SetPlacement(new Placement(.1,.2,.03,Math.PI*.5));
            var point=f.Context.Resolve(hole);
            Near(point.X,.1-y,"world hole X uses board rotation before translation");
            Near(point.Y,.2+x,"world hole Y uses board rotation before translation");
            Near(point.Z,.03,"planar rotation retains board elevation");
        }
        private static void ResolveMissingBoard()
        {
            var f=new JumperLifecycleFixture();
            var hole=f.Hole(0);
            var missing=new BreadboardContactLocation(new BoardId("missing"),hole.StripId,hole.Position,hole.Kind);
            RejectArgument(()=>f.Context.Resolve(missing),"resolve cannot fallback to main board for unknown identity");
            RejectArgument(()=>f.Context.ValidateHole(missing),"hole validation refuses unknown board");
            Check(f.Workspace.Count==1,"missing hole lookup cannot create board");
        }
        private static void ResolveMissingStrip()
        {
            var f=new JumperLifecycleFixture();
            var missing=new BreadboardContactLocation(f.Board.Id,new NetId("missing"),0,BreadboardContactKind.TerminalStrip);
            RejectArgument(()=>f.Context.Resolve(missing),"resolve cannot fallback to first strip");
            RejectArgument(()=>f.Context.ValidateHole(missing),"hole validation refuses absent strip");
            Check(f.Workspace.Jumpers.Count==1,"missing strip lookup cannot alter inventory");
        }
        private static void ResolveWrongKind()
        {
            var f=new JumperLifecycleFixture();
            var hole=f.Hole(0);
            var wrong=new BreadboardContactLocation(hole.BoardId,hole.StripId,hole.Position,
                hole.Kind==BreadboardContactKind.TerminalStrip?BreadboardContactKind.PowerRail:BreadboardContactKind.TerminalStrip);
            RejectArgument(()=>f.Context.ValidateHole(wrong),"same label with wrong aperture kind is not a valid hole");
            RejectArgument(()=>f.Context.Resolve(wrong),"wrong hole kind cannot resolve by label alone");
            Check(f.Current().Start.Equals(hole),"kind refusal cannot rewrite source contact");
        }
        private static void ResolveMissingPosition()
        {
            var f=new JumperLifecycleFixture();
            var hole=f.Hole(0);
            var missing=new BreadboardContactLocation(hole.BoardId,hole.StripId,999,hole.Kind);
            RejectArgument(()=>f.Context.ValidateHole(missing),"position outside retained aperture inventory refused");
            RejectArgument(()=>f.Context.Resolve(missing),"out-of-range position cannot extrapolate pitch");
            Check(!f.Workspace.IsJumperHoleOccupied(missing),"nonexistent aperture is not accidentally reported occupied");
        }
        private static void OwnOccupancyExemption()
        {
            var f=new JumperLifecycleFixture();
            Check(f.Context.IsOccupied(f.Hole(0)),"unqualified lookup includes source start");
            Check(f.Context.IsOccupied(f.Hole(1)),"unqualified lookup includes source end");
            Check(!f.Context.IsOccupied(f.Hole(0),Id),"replacement exempts only matching source start");
            Check(!f.Context.IsOccupied(f.Hole(1),Id),"replacement exempts matching source end");
            Check(f.Context.IsOccupied(f.Hole(0),"other"),"wrong replacement identity cannot exempt source");
        }
        private static void PeerOccupancy()
        {
            var f=new JumperLifecycleFixture();
            var peer=f.Peer();
            Check(f.Context.IsOccupied(peer.Start,Id),"source exemption does not exempt peer start");
            Check(f.Context.IsOccupied(peer.End,Id),"source exemption does not exempt peer end");
            Check(!f.Context.IsOccupied(peer.Start,peer.Id),"peer replacement exempts its own start");
            Check(!f.Context.IsOccupied(f.Hole(4),Id),"unused valid aperture remains available");
        }
        private static void SeatOccupancy()
        {
            var f=new JumperLifecycleFixture();
            var pin=PinId.Of(new ComponentInstanceId("part"),"P");
            f.Seats.Seat(pin,f.Hole(0));
            Check(f.Context.IsOccupied(f.Hole(0),Id),"source exemption never exempts separately seated part");
            Check(!f.Context.IsOccupied(f.Hole(1),Id),"part in start does not mark end occupied");
            f.Seats.Unseat(pin);
            Check(!f.Context.IsOccupied(f.Hole(0),Id),"unseating restores source-exempt availability");
        }
        private static void ExternalOccupancy()
        {
            var f=new JumperLifecycleFixture();
            var context=new JumperEditContext(f.Workspace,f.Seats,hole=>hole.Equals(f.Hole(4)));
            Check(context.IsOccupied(f.Hole(4),Id),"external instrument terminal occupancy included");
            Check(!context.IsOccupied(f.Hole(5),Id),"external provider does not reserve neighboring aperture");
            Check(context.IsOccupied(f.Hole(0)),"external provider false cannot hide jumper occupancy");
            Check(!context.IsOccupied(f.Hole(0),Id),"external provider false permits own-hole replacement");
        }
        private static void CandidateIdentity()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>f.Context.ValidateCandidate(null,Id),"candidate cannot be null");
            RejectArgument(()=>f.Context.ValidateCandidate(f.Moved(),"different"),"candidate cannot rename replacement identity");
            f.Context.ValidateCandidate(f.Moved(),Id);
            Check(f.Current().Bends[0].X==-.01,"candidate validation is not adoption");
            Check(f.Workspace.Jumpers.Count==1,"candidate validation cannot append duplicate source");
        }
        private static void CandidateSeatConflict()
        {
            var f=new JumperLifecycleFixture();
            f.Seats.Seat(PinId.Of(new ComponentInstanceId("part"),"P"),f.Hole(4));
            var candidate=f.Wire(Id,0,4);
            RejectState(()=>f.Context.ValidateCandidate(candidate,Id),"candidate end cannot overlap component terminal");
            Check(f.Current().End.Equals(f.Hole(1)),"seat-conflicted candidate leaves source end intact");
            Check(f.Seats.Count==1,"seat-conflicted candidate cannot unseat blocking part");
        }
        private static void CandidatePeerConflict()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            RejectState(()=>f.Context.ValidateCandidate(f.Wire(Id,0,2),Id),"candidate end cannot overlap peer jumper start");
            RejectState(()=>f.Context.ValidateCandidate(f.Wire(Id,3,1),Id),"candidate start cannot overlap peer jumper end");
            Check(f.Workspace.Jumpers.Count==2,"peer conflict cannot delete blocking peer");
            Check(f.Current().End.Equals(f.Hole(1)),"peer conflict cannot partially retarget source");
        }
        private static void BatchArguments()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>f.Context.ValidateBatchCandidates(null),"null context batch refused");
            RejectArgument(()=>f.Context.ValidateBatchCandidates(Array.Empty<BreadboardJumper>()),"empty context batch refused");
            RejectArgument(()=>f.Context.ValidateBatchCandidates(Enumerable.Repeat(f.Moved(),65).ToArray()),"oversized context batch refused");
            Check(f.Current().Bends.Count==2,"malformed batch validation has no geometry side effects");
        }
        private static void BatchIdentity()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>f.Context.ValidateBatchCandidates(new[] {f.Moved(),null}),"null later candidate refused");
            RejectArgument(()=>f.Context.ValidateBatchCandidates(new[] {f.Moved(),f.Moved()}),"duplicate replacement identity refused");
            RejectArgument(()=>f.Context.ValidateBatchCandidates(new[] {f.Wire("missing",4,5)}),"new identity cannot masquerade as replacement");
            Check(f.Workspace.Jumpers.Count==1,"invalid batch identity cannot append candidate");
        }
        private static void BatchFinalState()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var replacements=new[] {f.Wire(Id,2,3),f.Wire("fixture.peer",0,1)};
            f.Context.ValidateBatchCandidates(replacements);
            Check(f.Current().Start.Equals(f.Hole(0)),"validation permits contact swap without adopting it");
            Check(f.Current("fixture.peer").Start.Equals(f.Hole(2)),"validation leaves peer's old contacts intact");
            RejectState(()=>f.Context.ValidateBatchCandidates(new[] {f.Wire(Id,4,5),f.Wire("fixture.peer",5,6)}),"final-state shared aperture refused across candidates");
        }
        private static void BatchUnselectedPeer()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            RejectState(()=>f.Context.ValidateBatchCandidates(new[] {f.Wire(Id,2,4)}),"unselected peer start remains occupied in batch");
            RejectState(()=>f.Context.ValidateBatchCandidates(new[] {f.Wire(Id,4,3)}),"unselected peer end remains occupied in batch");
            f.Context.ValidateBatchCandidates(new[] {f.Wire(Id,4,5)});
            Check(f.Current("fixture.peer").End.Equals(f.Hole(3)),"valid subset batch leaves peer exact");
        }
        private static void BatchPartConflict()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            f.Seats.Seat(PinId.Of(new ComponentInstanceId("part"),"P"),f.Hole(5));
            RejectState(()=>f.Context.ValidateBatchCandidates(new[] {f.Moved(),f.Wire("fixture.peer",4,5)}),"part conflict in later candidate refuses entire batch");
            Check(f.Current().Bends[0].X==-.01,"later part conflict cannot adopt earlier geometry");
            Check(f.Current("fixture.peer").Start.Equals(f.Hole(2)),"later part conflict leaves peer contacts exact");
        }
        private static void BatchExternalConflict()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var context=new JumperEditContext(f.Workspace,f.Seats,hole=>hole.Equals(f.Hole(5)));
            RejectState(()=>context.ValidateBatchCandidates(new[] {f.Moved(),f.Wire("fixture.peer",4,5)}),"external terminal conflict in later candidate refuses batch");
            Check(f.Workspace.Jumpers.Count==2,"external conflict creates no partial inventory mutation");
            Check(f.Current().Bends[0].X==-.01,"external conflict cannot partially adopt first candidate");
        }
        private static void CandidateReadOnly()
        {
            var f=new JumperLifecycleFixture();
            var before=f.Current().Clone();
            var candidate=f.Moved();
            f.Context.ValidateCandidate(candidate,Id);
            Same(f.Current(),before,"valid candidate inspection leaves live wire exact");
            candidate.Conductor.Length.ValidWithin(.01,1);
            Check(f.Current().Conductor.Length.Validity==null,"validated candidate does not share source coefficient metadata");
        }
        private static void ResolveReadOnly()
        {
            var f=new JumperLifecycleFixture();
            var before=f.Current().Clone();
            for(int i=0;i<8;i++)
            {
                var point=f.Context.Resolve(f.Hole(i));
                Check(double.IsFinite(point.X)&&double.IsFinite(point.Y)&&double.IsFinite(point.Z),"resolved retained apertures remain finite");
            }
            Same(f.Current(),before,"resolving neighboring apertures cannot change source wire");
            Check(f.Seats.Count==0,"resolving does not create seats");
        }
        private static void ReadOnlyBatchProvider()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            int calls=0;
            var context=new JumperEditContext(f.Workspace,f.Seats,hole=>{calls++;return false;});
            context.ValidateBatchCandidates(new[] {f.Moved(),f.Moved("fixture.peer")});
            Check(calls==4,"batch queries external provider once per target aperture");
            Check(f.Current().Bends[0].X==-.01,"read-only batch provider cannot imply adoption");
            Check(f.Seats.Count==0,"callback-free final pass cannot create seats");
        }
    }
}
