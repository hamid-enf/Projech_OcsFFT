using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeBoundaryContextRow
    {
        public string ReceiptId { get; }
        public bool IsSelectedReceipt { get; }
        public string LawKind { get; }
        public string OwnerOrChannel { get; }
        public double BoundaryAbsoluteSeconds { get; }
        public double? BoundaryRelativeSeconds { get; }
        public double? LaterSampleAbsoluteSeconds { get; }
        public double? LaterSampleRelativeSeconds { get; }
        public bool BoundaryInsideRequestedWindow { get; }
        public bool LaterSampleInsideRequestedWindow { get; }
        public bool BoundaryInsideRetainedRawSpan { get; }
        public string State { get; }
        internal ScopeBoundaryContextRow(string id,bool selected,string kind,string owner,double boundary,double? later,string state,
            double anchor,double requestedLeft,double requestedRight,double retainedLeft,double retainedRight)
        {
            ReceiptId=id;
            IsSelectedReceipt=selected;
            LawKind=kind;
            OwnerOrChannel=owner;
            BoundaryAbsoluteSeconds=boundary;
            LaterSampleAbsoluteSeconds=later;
            State=state;
            double relative=boundary-anchor;
            if(double.IsFinite(relative))
            {
                BoundaryRelativeSeconds=relative;
                BoundaryInsideRequestedWindow=relative>=requestedLeft&&relative<=requestedRight;
                BoundaryInsideRetainedRawSpan=relative>=retainedLeft&&relative<=retainedRight;
            }
            if(later.HasValue)
            {
                double laterRelative=later.Value-anchor;
                if(double.IsFinite(laterRelative))
                {
                    LaterSampleRelativeSeconds=laterRelative;
                    LaterSampleInsideRequestedWindow=laterRelative>=requestedLeft&&laterRelative<=requestedRight;
                }
            }
        }
    }

    /// <summary>Potential competing accepted law receipts near the selected
    /// raw record. Absence of a listed competitor is not an isolation proof:
    /// nonlinear transitions, periodic edges and arbitrary operator edits are
    /// outside this finite receipt inventory.</summary>
    public sealed class ScopeBoundaryNeighborhoodContext
    {
        public IReadOnlyList<ScopeBoundaryContextRow> Rows { get; }
        public int StoredOrdinaryReceiptCount { get; }
        public int StoredGeneratorReceiptCount { get; }
        public int OtherBoundaryCountInsideRequest { get; }
        public int OtherLaterAcknowledgementCountInsideRequest { get; }
        public int CoincidentOtherBoundaryCount { get; }
        public bool SelectedReceiptFound { get; }
        public bool CompetingStoredReceiptsPresent { get { return OtherBoundaryCountInsideRequest>0||OtherLaterAcknowledgementCountInsideRequest>0; } }
        public string Interpretation { get; }="Context lists stored accepted ordinary/source receipts whose boundary or later acknowledgement intersects the requested interval, plus the selected receipt. Simultaneous source channels are distinct laws at one physical time. These rows do not establish electrical connectivity, a causal contribution, an isolated excitation or a complete edit replay. Absence of other rows does not rule out periodic waveform edges, nonlinear/protection transitions or unrecorded edits.";

        public ScopeBoundaryNeighborhoodContext(ScopeBoundaryNeighborhood report)
        {
            if(report==null) throw new ArgumentNullException(nameof(report));
            var frame=report.CapturedFrame;
            double anchor=frame.TriggerAbsoluteSeconds.Value;
            double left=report.RequestedLeftRelativeSeconds;
            double right=report.RequestedRightRelativeSeconds;
            var time=frame.TimeSpan;
            var rows=new List<ScopeBoundaryContextRow>();
            StoredOrdinaryReceiptCount=frame.ScheduledEvents.Count;
            StoredGeneratorReceiptCount=frame.GeneratorBoundaries.Count;
            foreach(var receipt in frame.ScheduledEvents)
            {
                bool selected=report.Request.Kind==ScopeBoundaryReferenceKind.OrdinaryLaw&&receipt.Id==report.Request.EventId;
                var row=new ScopeBoundaryContextRow(receipt.Id,selected,receipt.AppliedLaw?.Kind.ToString()??"OrdinaryLaw",receipt.Owner.ToString(),
                    receipt.BoundarySeconds,receipt.FirstAcceptedSampleSeconds,"First later new-law sample accepted",anchor,left,right,time[0],time[time.Length-1]);
                if(selected||row.BoundaryInsideRequestedWindow||row.LaterSampleInsideRequestedWindow) rows.Add(row);
            }
            foreach(var receipt in frame.GeneratorBoundaries)
            {
                bool selected=report.Request.Kind==ScopeBoundaryReferenceKind.FiniteGenerator&&receipt.Id==report.Request.EventId;
                var row=new ScopeBoundaryContextRow(receipt.Id,selected,receipt.Kind.ToString(),"GEN CH"+receipt.Channel,
                    receipt.BoundarySeconds,receipt.FirstLaterAcceptedSampleSeconds,receipt.State.ToString(),anchor,left,right,time[0],time[time.Length-1]);
                if(selected||row.BoundaryInsideRequestedWindow||row.LaterSampleInsideRequestedWindow) rows.Add(row);
            }
            rows.Sort((a,b)=>
            {
                int order=a.BoundaryAbsoluteSeconds.CompareTo(b.BoundaryAbsoluteSeconds);
                return order!=0?order:string.CompareOrdinal(a.ReceiptId,b.ReceiptId);
            });
            foreach(var row in rows)
            {
                if(row.IsSelectedReceipt) { SelectedReceiptFound=true; continue; }
                if(row.BoundaryInsideRequestedWindow) OtherBoundaryCountInsideRequest++;
                if(row.LaterSampleInsideRequestedWindow) OtherLaterAcknowledgementCountInsideRequest++;
                if(row.BoundaryAbsoluteSeconds==report.BoundaryAbsoluteSeconds) CoincidentOtherBoundaryCount++;
            }
            Rows=rows.AsReadOnly();
        }

        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("STORED LAW CONTEXT · not causal isolation");
            text.AppendLine("Other stored boundaries in requested interval: "+OtherBoundaryCountInsideRequest
                +"; other later-law acknowledgements: "+OtherLaterAcknowledgementCountInsideRequest
                +"; other coincident boundaries: "+CoincidentOtherBoundaryCount);
            text.AppendLine("Selected receipt found: "+SelectedReceiptFound+"; stored ordinary receipts="+StoredOrdinaryReceiptCount
                +"; stored finite-source receipts="+StoredGeneratorReceiptCount);
            foreach(var row in Rows)
            {
                text.Append(row.IsSelectedReceipt?"SELECTED ":"OTHER ").Append(row.OwnerOrChannel).Append(" · ")
                    .Append(row.LawKind).Append(" · boundary ").Append(Number(row.BoundaryRelativeSeconds)).Append(" rel s")
                    .Append(" · later acknowledgement ").Append(Number(row.LaterSampleRelativeSeconds)).Append(" rel s")
                    .Append(" · ").AppendLine(row.State);
            }
            text.AppendLine(Interpretation);
            return text.ToString();
        }

        public string ToCsv()
        {
            var csv=new StringBuilder("receipt_id,selected,law_kind,owner_or_channel,boundary_absolute_s,boundary_relative_s,later_absolute_s,later_relative_s,boundary_in_requested_window,later_in_requested_window,boundary_in_retained_raw_span,state\n");
            foreach(var row in Rows)
            {
                csv.Append(Quote(row.ReceiptId)).Append(',').Append(Boolean(row.IsSelectedReceipt)).Append(',')
                    .Append(Quote(row.LawKind)).Append(',').Append(Quote(row.OwnerOrChannel)).Append(',')
                    .Append(Number(row.BoundaryAbsoluteSeconds)).Append(',').Append(Number(row.BoundaryRelativeSeconds)).Append(',')
                    .Append(Number(row.LaterSampleAbsoluteSeconds)).Append(',').Append(Number(row.LaterSampleRelativeSeconds)).Append(',')
                    .Append(Boolean(row.BoundaryInsideRequestedWindow)).Append(',').Append(Boolean(row.LaterSampleInsideRequestedWindow)).Append(',')
                    .Append(Boolean(row.BoundaryInsideRetainedRawSpan)).Append(',').AppendLine(Quote(row.State));
            }
            return csv.ToString();
        }
        private static string Boolean(bool value) { return value?"true":"false"; }
        private static string Number(double? value) { return value.HasValue?value.Value.ToString("R",CultureInfo.InvariantCulture):""; }
        private static string Quote(string value) { return "\""+(value??"").Replace("\"","\"\"")+"\""; }
    }
}
