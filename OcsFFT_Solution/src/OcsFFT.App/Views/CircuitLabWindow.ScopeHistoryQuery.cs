using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        // A query is tied to the immutable captured frame used when Inspect
        // was pressed. Live acquisition must not silently retarget an export.
        private ScopeHistoryIntervalQuery _scopeHistoryQuery;
        private ScopeFrame _scopeHistoryQueryFrame;

        private void OnUseHistoryQueryCoverage(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var frame=RequireHistoryQueryFrame();
                ScopeHistoryQueryStartBox.Text=frame.HistoryWindow.StartSeconds.ToString("R",CultureInfo.InvariantCulture);
                ScopeHistoryQueryEndBox.Text=frame.HistoryWindow.EndSeconds.ToString("R",CultureInfo.InvariantCulture);
                InspectHistoryQuery(frame);
            }
            catch(ArgumentException ex) { ScopeHistoryQueryReadout.Text="History query unavailable: "+ex.Message; }
        }

        private void OnInspectHistoryQuery(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try { InspectHistoryQuery(RequireHistoryQueryFrame()); }
            catch(ArgumentException ex) { ScopeHistoryQueryReadout.Text="History query refused: "+ex.Message; }
        }

        private ScopeFrame RequireHistoryQueryFrame()
        {
            var frame=_scope.LastFrame;
            if(frame==null||!frame.Ok||!frame.IsHistorySummary)
                throw new ArgumentException("Acquire a retained-history Roll frame first. Raw traces have their own raw measurements; this tool never substitutes history for them.");
            return frame;
        }

        private void InspectHistoryQuery(ScopeFrame frame)
        {
            double start=RuntimeNumber(ScopeHistoryQueryStartBox.Text);
            double end=RuntimeNumber(ScopeHistoryQueryEndBox.Text);
            var query=new ScopeHistoryIntervalQuery(frame.HistoryWindow,start,end);
            _scopeHistoryQuery=query;
            _scopeHistoryQueryFrame=frame;
            ShowHistoryQuery(query);
        }

        private void ShowHistoryQuery(ScopeHistoryIntervalQuery query)
        {
            var text=new StringBuilder("SIMULATED · PINNED HISTORY QUERY\nRequested absolute ");
            text.Append(Hq(query.RequestedStartSeconds)).Append(" … ").Append(Hq(query.RequestedEndSeconds)).Append(" s\n");
            if(!query.HasData)
            {
                text.Append("No retained intervals overlap this request. There are no voltage bounds or moments to infer.\n");
            }
            else
            {
                text.Append("Actual whole-bucket coverage ").Append(Hq(query.RetainedStartSeconds)).Append(" … ")
                    .Append(Hq(query.RetainedEndSeconds)).Append(" s · requested time covered ")
                    .Append((100*query.RequestedCoverageFraction).ToString("G5",CultureInfo.InvariantCulture)).Append("%\n");
                text.Append("Extra leading/trailing time ").Append(Hq(query.LeadingExtraSeconds)).Append(" / ")
                    .Append(Hq(query.TrailingExtraSeconds)).Append(" s · ")
                    .Append(query.ExactlyMatchesRequest?"exact bucket coverage":"NOT exact requested-interval moments").Append('\n');
                text.Append(query.BucketCount).Append(" buckets · ").Append(query.CoarsenedBucketCount)
                    .Append(" coarsened · ").Append(query.AcceptedIntervalCount).Append(" accepted intervals · largest bucket ")
                    .Append(Hq(query.MaximumBucketDurationSeconds)).Append(" s\n");
                if(query.RequestedStartUnavailable||query.RequestedEndUnavailable)
                    text.Append("Missing requested ").Append(query.RequestedStartUnavailable?"start ":"")
                        .Append(query.RequestedEndUnavailable?"end":"").Append("; bounds below apply ONLY to retained overlap.\n");
                foreach(var entry in query.CompleteBucketStatistics)
                {
                    var summary=entry.Value;
                    text.Append("CH").Append(entry.Key).Append(" whole-bucket mean ").Append(Hq(summary.MeanVolts))
                        .Append(" V · RMS ").Append(Hq(summary.RmsVolts)).Append(" V · AC RMS ")
                        .Append(Hq(summary.AcRmsVolts)).Append(" V\n");
                    var bounds=query.RequestedVoltageBounds[entry.Key];
                    text.Append("  Requested-overlap minimum lies in [").Append(Hq(bounds.MinimumLowerBoundVolts)).Append(", ")
                        .Append(Hq(bounds.MinimumUpperBoundVolts)).Append("] V")
                        .Append(bounds.MinimumIsExactlyWitnessed?" · exact retained minimum witness":" · not an exact minimum").Append('\n');
                    text.Append("  Requested-overlap maximum lies in [").Append(Hq(bounds.MaximumLowerBoundVolts)).Append(", ")
                        .Append(Hq(bounds.MaximumUpperBoundVolts)).Append("] V")
                        .Append(bounds.MaximumIsExactlyWitnessed?" · exact retained maximum witness":" · not an exact maximum").Append('\n');
                    text.Append("  ").Append(bounds.UniqueRetainedWitnessCount).Append(" distinct retained witnesses inside request; ")
                        .Append(bounds.PartialBoundaryBucketCount).Append(" partial boundary buckets.\n");
                }
            }
            text.Append(query.Interpretation).Append("\nThis query is pinned to the inspected captured frame. Live scrolling does not change it. Export uses that pinned result only while the typed absolute endpoints remain unchanged.");
            ScopeHistoryQueryReadout.Text=text.ToString();
        }

        private void OnExportHistoryQuery(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var query=_scopeHistoryQuery;
                if(query==null||_scopeHistoryQueryFrame==null) throw new ArgumentException("Inspect a history interval before exporting.");
                if(RuntimeNumber(ScopeHistoryQueryStartBox.Text)!=query.RequestedStartSeconds
                    ||RuntimeNumber(ScopeHistoryQueryEndBox.Text)!=query.RequestedEndSeconds)
                    throw new ArgumentException("The typed endpoints changed after inspection. Inspect again; the previous result will not be silently exported under new times.");
                var files=ScopeHistoryBandExport.CapturedQueryFiles(_scopeHistoryQueryFrame,query);
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export pinned whole-bucket history query, not raw waveform",
                    Filter="History interval query (*.zip)|*.zip",
                    DefaultExt=".zip",AddExtension=true,FileName="history-interval-query.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                LabTextArchive.Write(dialog.FileName,files);
                ScopeHistoryQueryReadout.Text="Exported the pinned query with whole-bucket moments, retained witness bounds, explicit extra/missing coverage and bucket intersections. No raw samples, exact partial-bucket moments, edges or frequencies were fabricated.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            { LabLogException(ex); ScopeHistoryQueryReadout.Text="History query export refused: "+ex.Message; }
        }

        private void ClearHistoryQuery()
        {
            _scopeHistoryQuery=null;
            _scopeHistoryQueryFrame=null;
            if(ScopeHistoryQueryReadout!=null) ScopeHistoryQueryReadout.Text="No pinned history query. Acquire a retained-history Roll frame, then inspect absolute physical endpoints. Reset/recompile clears this result.";
        }

        private static string Hq(double? value)
        { return value.HasValue&&double.IsFinite(value.Value)?value.Value.ToString("G8",CultureInfo.InvariantCulture):"unavailable"; }
    }
}
