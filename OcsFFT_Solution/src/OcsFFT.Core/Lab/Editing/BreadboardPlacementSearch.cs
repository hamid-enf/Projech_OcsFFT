using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum PlacementSearchOutcome
    {
        Found,
        NoCompatiblePlacement,
        MissingBoard,
        UnsupportedPackage,
        AttemptBudgetExhausted,
        ReviewBudgetExhausted,
        Cancelled
    }

    public sealed class PlacementSearchOptions
    {
        public const int DefaultAttemptBudget = 8192;
        public const int DefaultReviewBudget = 4096;
        public int MaximumAttempts { get; }
        public int MaximumReviews { get; }
        public int MaximumTraceEntries { get; }
        public PlacementSearchOptions(int maximumAttempts = DefaultAttemptBudget,
            int maximumReviews = DefaultReviewBudget, int maximumTraceEntries = 16)
        {
            if(maximumAttempts < 1 || maximumAttempts > 100000)
                throw new ArgumentException("Explicit placement attempt budget must be 1..100000.");
            if(maximumReviews < 1 || maximumReviews > maximumAttempts)
                throw new ArgumentException("Review budget must be positive and no larger than the attempt budget.");
            if(maximumTraceEntries < 0 || maximumTraceEntries > 64)
                throw new ArgumentException("Placement refusal trace must be bounded to 0..64 entries.");
            MaximumAttempts = maximumAttempts;
            MaximumReviews = maximumReviews;
            MaximumTraceEntries = maximumTraceEntries;
        }
    }

    public sealed class PlacementSearchReport
    {
        private readonly BreadboardInsertionPlan _plan;
        public PlacementSearchOutcome Outcome { get; }
        public int Attempts { get; }
        public int CompatiblePoses { get; }
        public int BodyReviews { get; }
        public int BodyRefusals { get; }
        public int ShuntRefusals { get; }
        public bool Found => Outcome == PlacementSearchOutcome.Found;
        public bool Exhaustive => Outcome == PlacementSearchOutcome.NoCompatiblePlacement;
        public IReadOnlyList<string> Refusals { get; }
        public string LastBodyRefusal { get; }
        internal PlacementSearchReport(PlacementSearchOutcome outcome, BreadboardInsertionPlan plan,
            int attempts, int compatible, int reviews, int bodyRefusals, int shunts,
            List<string> trace, string lastBodyRefusal)
        {
            Outcome = outcome;
            _plan = Copy(plan);
            Attempts = attempts;
            CompatiblePoses = compatible;
            BodyReviews = reviews;
            BodyRefusals = bodyRefusals;
            ShuntRefusals = shunts;
            Refusals = new ReadOnlyCollection<string>(trace.ToArray());
            LastBodyRefusal = lastBodyRefusal;
        }
        private static BreadboardInsertionPlan Copy(BreadboardInsertionPlan plan)
        {
            if(plan == null) return null;
            return new BreadboardInsertionPlan
            {
                Component = plan.Component,
                Board = plan.Board,
                Placement = plan.Placement,
                First = plan.First,
                Second = plan.Second,
                ShuntsComponent = plan.ShuntsComponent,
                LeadContacts = plan.LeadContacts == null ? null : (BreadboardContactLocation[])plan.LeadContacts.Clone()
            };
        }
        public BreadboardInsertionPlan Plan()
        {
            if(!Found) throw new InvalidOperationException("A refused or incomplete search has no accepted placement.");
            return Copy(_plan);
        }
        public string Describe()
        {
            return "Placement search: " + Outcome + "; attempts " + Attempts
                + "; compatible poses " + CompatiblePoses + "; body reviews " + BodyReviews
                + "; body refusals " + BodyRefusals + "; shunts refused " + ShuntRefusals
                + (LastBodyRefusal == null ? "" : ". Last body refusal: " + LastBodyRefusal)
                + (Exhaustive ? ". All enumerated selected-board candidates were reviewed."
                    : ". This result is not a proof that the board has no possible placement.");
        }
    }

    /// <summary>
    /// Deterministic bounded discovery; a rejected candidate is not the end
    /// of the search. Planning does not publish placements, nets or contacts.
    /// </summary>
    public static class BreadboardPlacementSearch
    {
        public static PlacementSearchReport Find(CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> placements, BreadboardWorkspace workspace,
            BreadboardSeatMap seats, ComponentInstanceId owner, BoardId boardId,
            ValueMap values = null, DcPowerSupply supply = null, SignalGenerator generator = null,
            BenchOscilloscope scope = null, Func<Placement, string> review = null,
            PlacementSearchOptions options = null, Func<bool> cancelled = null)
        {
            if(graph == null) throw new ArgumentNullException(nameof(graph));
            if(placements == null) throw new ArgumentNullException(nameof(placements));
            if(workspace == null) throw new ArgumentNullException(nameof(workspace));
            if(seats == null) throw new ArgumentNullException(nameof(seats));
            options ??= new PlacementSearchOptions();
            int attempts = 0;
            int compatible = 0;
            int reviews = 0;
            int refused = 0;
            int shunts = 0;
            string lastBody = null;
            var trace = new List<string>();
            var component = graph.Component(owner);
            var template = component == null ? null : PartLibrary.Resolve(component, values);
            if(!workspace.TryGet(boardId, out var board)) return End(PlacementSearchOutcome.MissingBoard);
            if(template?.Footprint == null) return End(PlacementSearchOutcome.UnsupportedPackage);
            var visited = new HashSet<Placement>();
            foreach(var hole in board.Definition.EnumerateHolePoints(0))
                for(int quarter = 0; quarter < 4; quarter++)
                {
                    if(cancelled?.Invoke() == true) return End(PlacementSearchOutcome.Cancelled);
                    if(attempts >= options.MaximumAttempts) return End(PlacementSearchOutcome.AttemptBudgetExhausted);
                    double angle = quarter * Math.PI * .5;
                    double half = template.Footprint.PinPitchM * .5;
                    double x = hole.X + half * Math.Cos(angle);
                    double y = hole.Y + half * Math.Sin(angle);
                    board.LocalToWorld(x, y, .003, out var wx, out var wy, out var wz);
                    var proposed = new Placement(wx, wy, wz, angle + board.Placement.RotationRadians);
                    attempts++;
                    if(BreadboardInsertion.PlacementOccupied(board, proposed, template.Footprint, graph, placements, owner, values)
                        || (component.Pins.Count == 2 && !BreadboardInsertion.ContactsAvailable(board,
                            template.Footprint, proposed, seats, workspace, owner, supply, generator, scope, values)))
                    {
                        Trace("Candidate footprint, actual contacts or board boundary refused.");
                        continue;
                    }
                    var result = BreadboardInsertion.Plan(graph, placements, workspace, seats, owner,
                        proposed, out var plan, supply, generator, scope, values);
                    if(!result.Ok)
                    {
                        Trace(result.Detail);
                        continue;
                    }
                    if(plan.Board != boardId)
                    {
                        Trace("Candidate resolved on another board; selected board is required.");
                        continue;
                    }
                    if(plan.ShuntsComponent)
                    {
                        shunts++;
                        Trace("Candidate would shunt both terminals on continuous copper.");
                        continue;
                    }
                    if(!visited.Add(plan.Placement)) continue;
                    compatible++;
                    if(review != null)
                    {
                        if(reviews >= options.MaximumReviews) return End(PlacementSearchOutcome.ReviewBudgetExhausted);
                        if(cancelled?.Invoke() == true) return End(PlacementSearchOutcome.Cancelled);
                        reviews++;
                        // Refusal is explicit text. Exceptions propagate so a
                        // programming fault is not mislabeled as a body clash.
                        string reason = review(plan.Placement);
                        if(reason != null)
                        {
                            refused++;
                            lastBody = Bound(reason);
                            Trace("Body: " + lastBody);
                            continue;
                        }
                    }
                    return End(PlacementSearchOutcome.Found, plan);
                }
            return End(PlacementSearchOutcome.NoCompatiblePlacement);

            string Bound(string text)
            {
                return text.Length <= 512 ? text : text.Substring(0, 512);
            }
            void Trace(string text)
            {
                if(trace.Count < options.MaximumTraceEntries) trace.Add(Bound(text ?? "Unspecified planning refusal."));
            }
            PlacementSearchReport End(PlacementSearchOutcome outcome, BreadboardInsertionPlan plan = null)
            {
                return new PlacementSearchReport(outcome, plan, attempts, compatible, reviews, refused, shunts, trace, lastBody);
            }
        }
    }
}
