using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PlacementSearchFixture
    {
        internal static Dictionary<ComponentInstanceId, Placement> Poses(LabProject source)
        {
            var result = new Dictionary<ComponentInstanceId, Placement>();
            foreach(var owner in source.Placements.Ids)
                if(source.Placements.TryGet(owner, out var pose)) result.Add(owner, pose);
            return result;
        }
        internal static PlacementSearchReport Search(LabProject source = null,
            Func<Placement, string> review = null, PlacementSearchOptions options = null,
            Func<bool> cancelled = null, BoardId? board = null)
        {
            source ??= Native();
            return BreadboardPlacementSearch.Find(source.Graph, Poses(source), source.Breadboards,
                source.BreadboardSeats, Owner, board ?? BreadboardWorkspace.MainBoardId,
                source.Values, source.DcSupply, source.Generator, source.Scope, review, options, cancelled);
        }
        internal static void SamePlan(BreadboardInsertionPlan a, BreadboardInsertionPlan b, string detail)
        {
            Check(a.Component == b.Component && a.Board == b.Board, detail + " owner and board");
            Check(a.Placement.Equals(b.Placement), detail + " exact pose");
            Check(a.First.Equals(b.First) && a.Second.Equals(b.Second), detail + " exact terminal holes");
            Check(a.ShuntsComponent == b.ShuntsComponent, detail + " shunt classification");
            Check(a.Contacts.Count == b.Contacts.Count, detail + " complete terminal inventory");
        }
        internal static void Fits(LabProject source, PlacementSearchReport report, string detail)
        {
            Check(report.Found, detail + " search found compatible exact contacts");
            var plan = report.Plan();
            var result = BreadboardInsertion.Plan(source.Graph, Poses(source), source.Breadboards,
                source.BreadboardSeats, Owner, plan.Placement, out var verified,
                source.DcSupply, source.Generator, source.Scope, source.Values);
            Check(result.Ok, detail + " accepted search plan passes the original full planner");
            SamePlan(plan, verified, detail + " original planner readback");
            Check(!verified.ShuntsComponent, detail + " does not silently short terminals");
            Check(plan.Board == BreadboardWorkspace.MainBoardId, detail + " selected board retained");
        }
    }
}
