using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardAttachedContactTests
    {
        public static void Run()
        {
            AllInstrumentTerminals();
            MovedWorldPositions();
            ScopeCommonPreserved();
            SavedSettingsPreserved();
            NewTipMakesGestureStale();
            NoOpDoesNotReconnect();
            RetainedHeadersPreserved();
        }
        private static LabProject Attached()
        {
            var source=Empty();
            for(int n=1;n<=4;n++)
            {
                int first=30+(n-1)*6;
                source.DcSupply.Channel(n).Attach(true,WorkbenchCommandFixture.Hole(source,first,0));
                source.DcSupply.Channel(n).Attach(false,WorkbenchCommandFixture.Hole(source,first+1,0));
                source.Generator.Channel(n).Attach(true,WorkbenchCommandFixture.Hole(source,first+2,0));
                source.Generator.Channel(n).Attach(false,WorkbenchCommandFixture.Hole(source,first+3,0));
                source.Scope.Channel(n).Attach(true,WorkbenchCommandFixture.Hole(source,first+4,0));
                source.Scope.Channel(n).Attach(false,WorkbenchCommandFixture.Hole(source,first+5,0));
            }
            return ProjectPhysicalEdits.Copy(source);
        }
        private static void AllInstrumentTerminals()
        {
            var source=Attached();
            var draft=Draft(source);
            var next=draft.Candidate();
            Check(draft.Inventory.InstrumentContacts.Count==24,"board inventory includes all 24 attached instrument terminals");
            for(int n=1;n<=4;n++)
            {
                Check(Nullable.Equals(next.DcSupply.Channel(n).Positive,source.DcSupply.Channel(n).Positive),"board motion preserves supply positive aperture");
                Check(Nullable.Equals(next.DcSupply.Channel(n).Negative,source.DcSupply.Channel(n).Negative),"board motion preserves supply negative aperture");
                Check(Nullable.Equals(next.Generator.Channel(n).Positive,source.Generator.Channel(n).Positive),"board motion preserves generator positive aperture");
                Check(Nullable.Equals(next.Generator.Channel(n).Negative,source.Generator.Channel(n).Negative),"board motion preserves generator return aperture");
                Check(Nullable.Equals(next.Scope.Channel(n).Tip,source.Scope.Channel(n).Tip),"board motion preserves scope tip aperture");
                Check(Nullable.Equals(next.Scope.Channel(n).Ground,source.Scope.Channel(n).Ground),"board motion preserves scope return aperture");
            }
            Contacts(source,next);
        }
        private static void MovedWorldPositions()
        {
            var source=Attached();
            var next=Draft(source,.10,.08,Math.PI/2).Candidate();
            var tip=source.Scope.Channel(1).Tip.Value;
            var oldWorld=JumperAuthoredPath.Hole(source.Breadboards,tip);
            var newWorld=JumperAuthoredPath.Hole(next.Breadboards,tip);
            Near(newWorld.X,.10-oldWorld.Y,"instrument tip world X follows actual board aperture");
            Near(newWorld.Y,.08+oldWorld.X,"instrument tip world Y follows actual board aperture");
            Near(newWorld.Z,oldWorld.Z,"instrument tip support elevation remains fixed");
            Check(Nullable.Equals(next.Scope.Channel(1).Tip,tip),"moving world position never changes saved contact identity");
        }
        private static void ScopeCommonPreserved()
        {
            var source=Attached();
            var next=Draft(source).Candidate();
            Check(next.Scope.InputTopology==source.Scope.InputTopology,"board motion retains scope hardware input topology");
            Check(next.Scope.HasRequiredReturns,"shared return remains attached after board motion");
            Check(next.Scope.HasTips,"all attached scope receivers remain present");
            SameSection(source,next,"scope");
            SameSection(source,next,"probeLoading");
        }
        private static void SavedSettingsPreserved()
        {
            var source=Attached();
            var next=Draft(source).Candidate();
            SameSection(source,next,"dcSupply");
            SameSection(source,next,"generator");
            SameSection(source,next,"instrumentLayout");
            SameSection(source,next,"values");
            SameSection(source,next,"ambientCelsius");
            Check(next.InstrumentLayout.Y("$scope")==source.InstrumentLayout.Y("$scope"),"board movement does not drag external scope body");
            Check(next.InstrumentLayout.Y("$supply")==source.InstrumentLayout.Y("$supply"),"board movement does not drag supply body");
        }
        private static void NewTipMakesGestureStale()
        {
            var source=Attached();
            var drag=Drag(source);
            Move(drag);
            var changed=WorkbenchCommandFixture.Hole(source,60,0);
            source.Scope.Channel(1).Attach(true,changed);
            Check(!drag.Matches(source),"tip retarget invalidates frozen board gesture");
            Bad(()=>drag.Prepare(source),"board release cannot revert newer tip location");
            Check(Nullable.Equals(source.Scope.Channel(1).Tip,changed),"stale board release preserves newer scope attachment");
            Near(Board(source).Placement.X,0,"stale board release does not install old preview");
        }
        private static void NoOpDoesNotReconnect()
        {
            var source=Attached();
            var draft=Draft(source,0,0);
            Check(!draft.ChangesDocument,"attached instruments do not force no-op board edit");
            Same(draft.Candidate(),source,"no-op with attached tips retains exact whole document");
            Check(draft.Inventory.InstrumentContacts.Count==24,"no-op review still discloses external contacts");
        }
        private static void RetainedHeadersPreserved()
        {
            var source=Retained();
            var next=Draft(source,.08,-.04,.63).Candidate();
            foreach(var seat in source.BreadboardSeats.Seats)
            {
                Check(next.BreadboardSeats.TryGet(seat.Pin,out var location)&&location.Equals(seat.Location),"board turn keeps exact named retained header aperture");
            }
            SameSection(source,next,"physicalNetwork");
            Check(source.PhysicalParts.Require(Owner).Carrier!=null&&next.PhysicalParts.Require(Owner).Carrier!=null,"board movement retains separate carrier variant");
            Contacts(source,next);
        }
    }
}
