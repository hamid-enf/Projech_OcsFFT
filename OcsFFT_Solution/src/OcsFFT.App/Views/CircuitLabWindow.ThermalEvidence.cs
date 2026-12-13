using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private TransientThermalHistoryQuery _runtimeThermalQuery;

        private TransientResult AcceptedThermalSnapshot()
        {
            var run=_runtimeLastPublished;
            if(!_runtimeBusy&&_runtimeSession!=null) run=_runtimeSession.Snapshot();
            if(run==null) throw new ArgumentException("Publish an accepted transient snapshot first.");
            return run;
        }

        private void ShowRuntimeThermalEvidence(TransientResult run)
        {
            if(RuntimeThermalEvidenceText==null) return;
            if(run==null) { RuntimeThermalEvidenceText.Text="No accepted thermal snapshot."; return; }
            try { RuntimeThermalEvidenceText.Text=TransientThermalExport.Describe(run,4); }
            catch(ArgumentException ex) { RuntimeThermalEvidenceText.Text="Accepted thermal evidence unavailable: "+ex.Message; }
        }

        private void OnExportRuntimeThermalEvidence(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var run=AcceptedThermalSnapshot();
                var files=TransientThermalExport.Create(run);
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export accepted split thermal states, interval and ledger",
                    Filter="Accepted thermal evidence (*.zip)|*.zip",
                    DefaultExt=".zip",AddExtension=true,FileName="accepted-thermal-evidence.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                LabTextArchive.Write(dialog.FileName,files);
                RuntimeThermalEvidenceText.Text=TransientThermalExport.Describe(run,4)+"\nExported this accepted snapshot, not pending/failed candidate temperatures.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            { RuntimeThermalEvidenceText.Text="Thermal evidence export refused: "+ex.Message; }
        }

        private void OnUseRuntimeThermalHistorySpan(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var history=AcceptedThermalSnapshot().ThermalHistory;
                if(history==null||history.EndSeconds<=history.StartSeconds) throw new ArgumentException("At least two retained accepted thermal endpoints are required.");
                RuntimeThermalQueryStartBox.Text=history.StartSeconds.ToString("R",CultureInfo.InvariantCulture);
                RuntimeThermalQueryEndBox.Text=history.EndSeconds.ToString("R",CultureInfo.InvariantCulture);
                InspectRuntimeThermalQuery(history);
            }
            catch(ArgumentException ex) { ClearRuntimeThermalQuery(); RuntimeThermalQueryText.Text="Thermal query unavailable: "+ex.Message; }
        }

        private void OnInspectRuntimeThermalQuery(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var history=AcceptedThermalSnapshot().ThermalHistory;
                if(history==null) throw new ArgumentException("This accepted run has no thermal endpoint history.");
                InspectRuntimeThermalQuery(history);
            }
            catch(ArgumentException ex) { ClearRuntimeThermalQuery(); RuntimeThermalQueryText.Text="Thermal query refused: "+ex.Message; }
        }

        private void InspectRuntimeThermalQuery(TransientThermalHistorySnapshot history)
        {
            var query=new TransientThermalHistoryQuery(history,RuntimeNumber(RuntimeThermalQueryStartBox.Text),RuntimeNumber(RuntimeThermalQueryEndBox.Text));
            _runtimeThermalQuery=query;
            var owners=new List<string>();
            foreach(var mass in query.Masses) owners.Add(mass.Owner.Value);
            RuntimeThermalPlotMassCombo.ItemsSource=owners;
            RuntimeThermalPlotMassCombo.SelectedIndex=owners.Count>0?0:-1;
            UpdateRuntimeThermalPlot();
            RuntimeThermalQueryText.Text=TransientThermalHistoryExport.Describe(query)
                +"\nPINNED: acquisition and editor changes do not retarget this history query. Inspect again for newer retained data.";
        }

        private void OnExportRuntimeThermalQuery(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var query=_runtimeThermalQuery;
                if(query==null) throw new ArgumentException("Inspect and pin retained thermal history first.");
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export pinned original thermal endpoints and complete-interval heat",
                    Filter="Thermal history query (*.zip)|*.zip",
                    DefaultExt=".zip",AddExtension=true,FileName="thermal-history-query.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                LabTextArchive.Write(dialog.FileName,TransientThermalHistoryExport.Create(query));
                RuntimeThermalQueryText.Text=TransientThermalHistoryExport.Describe(query)+"\nExported pinned original endpoints and complete included intervals; no boundary heat proration or interpolated temperature was added.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is IOException||ex is UnauthorizedAccessException)
            { RuntimeThermalQueryText.Text="Thermal history export refused: "+ex.Message; }
        }

        private void OnRuntimeThermalPlotMassChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
        {
            UpdateRuntimeThermalPlot();
        }

        private void UpdateRuntimeThermalPlot()
        {
            if(RuntimeThermalPlot==null||RuntimeThermalPlotMassCombo==null) return;
            RuntimeThermalPlot.SetQuery(_runtimeThermalQuery,RuntimeThermalPlotMassCombo.SelectedItem as string);
        }

        private void ClearRuntimeThermalQuery()
        {
            _runtimeThermalQuery=null;
            if(RuntimeThermalPlotMassCombo!=null) RuntimeThermalPlotMassCombo.ItemsSource=null;
            if(RuntimeThermalPlot!=null) RuntimeThermalPlot.Clear();
            if(RuntimeThermalQueryText!=null) RuntimeThermalQueryText.Text="No pinned original thermal history query for this trajectory.";
        }
    }
}
