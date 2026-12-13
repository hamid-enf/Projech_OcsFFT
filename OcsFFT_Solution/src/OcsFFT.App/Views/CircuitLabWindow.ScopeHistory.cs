using System;
using System.Globalization;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;
using Enf.OcsFFT.Core.Lab.Domain;
using AxisTickStyle=Enf.OcsFFT.Charting.Views.AxisTickStyle;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void RenderScopeHistory(ScopeFrame frame)
        {
            var history=frame.HistoryWindow;
            if(history==null||!history.HasData) return;
            double anchor=frame.TriggerAbsoluteSeconds??history.EndSeconds;
            double left=history.StartSeconds-anchor;
            double right=history.EndSeconds-anchor;
            ScopeMiniChart.SetAxisStyle("retained history before newest sample (s)","receiver voltage (V) · independent bucket ranges",AxisTickStyle.Time,AxisTickStyle.Plain);
            ScopeMiniChart.SetXRange(left,right);
            int axisChannel=0;
            foreach(var entry in history.Statistics)
                if(_scope.Channel(entry.Key).Settings.Enabled)
                {
                    if(axisChannel==0) axisChannel=entry.Key;
                    if(entry.Key==ScopeChannelNumber) { axisChannel=entry.Key; break; }
                }
            if(axisChannel==0)
            {
                ScopeEmptyHint.Text="All retained-history channels are hidden; connected receivers continue acquiring.";
                ScopeEmptyHint.Visibility=Visibility.Visible;
                ScopeCursorReadout.Text="No visible history channel.";
                return;
            }
            var settings=_scope.Channel(axisChannel).Settings;
            double low=-4*settings.VoltsPerDivision-settings.PositionVolts;
            double high=4*settings.VoltsPerDivision-settings.PositionVolts;
            if(ScopeFollowDisplayCheck.IsChecked==true)
            {
                low=0;
                high=0;
                foreach(var entry in history.Statistics)
                {
                    if(!_scope.Channel(entry.Key).Settings.Enabled) continue;
                    low=Math.Min(low,entry.Value.MinimumVolts);
                    high=Math.Max(high,entry.Value.MaximumVolts);
                }
                var fitted=ScopeVoltageDisplayRange.Fit(low,high);
                low=fitted.LowerVolts;
                high=fitted.UpperVolts;
            }
            ScopeMiniChart.SetYRange(low,high);
            var text=new StringBuilder();
            foreach(var entry in history.Statistics)
            {
                if(!_scope.Channel(entry.Key).Settings.Enabled) continue;
                var bands=new ScopeHistoryBands(history,entry.Key);
                var colour=ScopeColour(entry.Key);
                ScopeMiniChart.SetLineStroke(entry.Key-1,colour.R,colour.G,colour.B,2,null);
                ScopeMiniChart.SetHistoryBands(entry.Key-1,bands,anchor);
                ScopeMiniChart.SetLineVisible(entry.Key-1,true);
                var statistics=entry.Value;
                if(text.Length>0) text.AppendLine();
                text.Append("CH").Append(entry.Key).Append(" · HISTORY RANGE BANDS · mean ").Append(G(statistics.MeanVolts))
                    .Append(" V · RMS ").Append(G(statistics.RmsVolts))
                    .Append(" V · AC RMS ").Append(G(statistics.AcRmsVolts))
                    .Append(" V · min ").Append(G(statistics.MinimumVolts))
                    .Append(" V · max ").Append(G(statistics.MaximumVolts))
                    .Append(" V · ").Append(statistics.IntervalCount).Append(" accepted intervals");
                var occupancy=new ScopeHistoryRangeOccupancy(history,entry.Key,low,high);
                if(occupancy.HasClippedSamples)
                {
                    text.Append(" · DISPLAY CLIPPED · clipped trajectory time ")
                        .Append(G(occupancy.MinimumClippedSeconds)).Append("…")
                        .Append(G(occupancy.MaximumClippedSeconds)).Append(" s");
                    if(occupancy.HasUnknownDwellTime) text.Append(" (bounds; compressed dwell time unknown)");
                }
            }
            text.AppendLine();
            text.Append("Statistics cover complete retained buckets from ")
                .Append(history.StartSeconds.ToString("G7",CultureInfo.InvariantCulture)).Append(" to ")
                .Append(history.EndSeconds.ToString("G7",CultureInfo.InvariantCulture)).Append(" physical s. ");
            text.Append("Independent rectangles show complete-bucket min/max ranges; their corners are NOT waveform samples and no line connects them. ");
            if(history.StartsBeforeRequestedWindow||history.EndsAfterRequestedWindow)
                text.Append("Boundary buckets extend outside the requested time/div window; displayed bounds are actual retained coverage. ");
            if(history.MissingRequestedStart) text.Append("Earlier requested history is unavailable. ");
            var resolution=history.Resolution;
            text.AppendLine();
            text.Append("Retention: ").Append(resolution.BucketCount).Append(" buckets, ")
                .Append(resolution.CoarsenedBucketCount).Append(" coarsened; largest bucket ")
                .Append(G(resolution.MaximumBucketDurationSeconds)).Append(" s / ")
                .Append(resolution.LargestBucketIntervalCount).Append(" intervals. Accepted integration steps ")
                .Append(G(resolution.MinimumAcceptedStepSeconds)).Append("…")
                .Append(G(resolution.MaximumAcceptedStepSeconds)).Append(" s; not a uniform sample rate.");
            if(!resolution.CoversRequestedWindow)
                text.Append(" Requested time coverage ").Append((100*resolution.RequestedCoverageFraction).ToString("F1",CultureInfo.InvariantCulture)).Append("%.");
            ScopeMeasurements.Text=text.ToString();
            ScopeCursorReadout.Text="Compressed history: cursor voltage, edge timing and frequency are unavailable. Zoom in until the recent raw record covers the window. Export saves bucket summaries, not waveform samples.";
        }
    }
}
