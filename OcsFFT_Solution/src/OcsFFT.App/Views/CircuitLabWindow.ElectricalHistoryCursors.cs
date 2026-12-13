using System;
using System.Collections.Generic;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private long? _electricalFirstCursorPublication;
        private string _electricalCursorTarget;
        private string _electricalCursorEpoch;
        private BenchElectricalPublicationCursor _electricalCursorComparison;
        private static string ElectricalHistoryTargetKey(BenchElectricalTargetHistory history)
        {
            return history.Kind+":"+history.Id;
        }
        private void SelectElectricalHistoryCursor(long publication)
        {
            LabLogOperation();
            var history=SelectedElectricalHistory();
            if(history==null||_lastElectricalVisualFrame?.IsStaticOperatingPoint==true)
            {
                ElectricalHistoryCursorText.Text="No selected transient history; no chart-coordinate value or DC timestamp is fabricated.";
                return;
            }
            string key=ElectricalHistoryTargetKey(history);
            if(!_electricalFirstCursorPublication.HasValue||_electricalCursorTarget!=key||_electricalCursorEpoch!=_electricalVisualEpoch)
            {
                _electricalFirstCursorPublication=publication;
                _electricalCursorTarget=key;
                _electricalCursorEpoch=_electricalVisualEpoch;
                _electricalCursorComparison=null;
                ElectricalHistoryCursorText.Text="First original publication cursor: #"+publication+" for "+key
                    +". Click a second original dot/cross. No solver action or circuit selection occurs.";
                return;
            }
            try
            {
                var comparison=new BenchElectricalPublicationCursor(history,_electricalFirstCursorPublication.Value,publication);
                _electricalCursorComparison=comparison;
                ElectricalHistoryCursorText.Text=comparison.Summary;
                ShowBenchInspectionText("Two explicit original publication cursors · endpoint secants only",comparison.ToText());
            }
            catch(ArgumentException ex)
            {
                _electricalFirstCursorPublication=publication;
                _electricalCursorComparison=null;
                ElectricalHistoryCursorText.Text="Cursor pair unavailable: "+ex.Message+" First cursor moved to clicked retained publication #"+publication+"; choose another retained point.";
            }
        }
        private void OnCursorObservedElectricalExtremum(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var history=SelectedElectricalHistory();
            if(history==null||_lastElectricalVisualFrame?.IsStaticOperatingPoint==true)
            {
                ElectricalHistoryCursorText.Text="Choose a transient target with retained original dots first; no static timestamp or continuous peak is invented.";
                return;
            }
            string action=(sender as System.Windows.Controls.Button)?.Tag as string;
            if(action!="v:min"&&action!="v:max"&&action!="i:min"&&action!="i:max")
            {
                ElectricalHistoryCursorText.Text="Unknown retained-extremum cursor action; no point was selected.";
                return;
            }
            bool voltage=action.StartsWith("v:",StringComparison.Ordinal);
            var range=new BenchElectricalObservedRange(history,voltage);
            if(range.OrientationChanged)
            {
                ElectricalHistoryCursorText.Text="Mixed terminal orientation in retained observations. Choose explicit dots and inspect orientation rather than treating the combined signed extremum as one physical quantity.";
                return;
            }
            var sample=action.EndsWith(":min",StringComparison.Ordinal)?range.MinimumSample:range.MaximumSample;
            if(sample==null)
            {
                ElectricalHistoryCursorText.Text="No known retained "+(voltage?"voltage":"current")+" observation. Unknown/absent data does not supply a zero extremum.";
                return;
            }
            SelectElectricalHistoryCursor(sample.Publication);
        }
        private void OnClearElectricalHistoryCursors(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            ClearElectricalHistoryCursors();
        }
        private void ClearElectricalHistoryCursors()
        {
            _electricalFirstCursorPublication=null;
            _electricalCursorComparison=null;
            _electricalCursorTarget=null;
            _electricalCursorEpoch=null;
            if(ElectricalHistoryCursorText!=null)
                ElectricalHistoryCursorText.Text="Click two original dots/crosses for explicit publication cursors; no interpolation. Resetting these cursors does not reset the solver or history.";
        }
        private void AddElectricalCursorExport(IDictionary<string,string> files,BenchElectricalTargetHistory history)
        {
            if(_electricalCursorComparison==null||_electricalCursorEpoch!=_electricalVisualEpoch
                ||_electricalCursorTarget!=ElectricalHistoryTargetKey(history)) return;
            files.Add("explicit-publication-cursors.txt",_electricalCursorComparison.ToText());
            files.Add("explicit-publication-cursors.json",_electricalCursorComparison.Json());
            files.Add("explicit-publication-cursors-provenance.txt",
                "Explicit previously clicked original publication pair in local trajectory "+_electricalCursorEpoch
                +". The pinned pair may predate the currently retained history after eviction; its two exact publication IDs/timestamps remain in the cursor report. It is not automatically moved to the newest point, interpolated or used as solver initial state.");
        }
    }
}
