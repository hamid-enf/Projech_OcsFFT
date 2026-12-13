using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private BenchObservationEvaluation _pinnedTransientObservation;
        private BenchStaticObservation _pinnedStaticObservation;
        private string _pinnedStaticObservationEpoch;

        private void PinTransientObservation(BenchObservationEvaluation check)
        {
            if(check==null) throw new ArgumentNullException(nameof(check));
            _pinnedTransientObservation=check;
            LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Info,"observation.pin.transient",
                "Explicit immutable original-publication check pinned for owner bundle; no clock or circuit modification.");
        }

        private void PinStaticObservation(BenchStaticObservation check,string epoch)
        {
            if(check==null) throw new ArgumentNullException(nameof(check));
            _pinnedStaticObservation=check;
            _pinnedStaticObservationEpoch=epoch;
            LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Info,"observation.pin.static",
                "Explicit immutable static-point check pinned for owner bundle; no new operating point solved.");
        }

        private void OnClearPinnedObservationChecks(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            _pinnedTransientObservation=null;
            _pinnedStaticObservation=null;
            _pinnedStaticObservationEpoch=null;
            ShowBenchInspectionText("Owner-bundle observation pins cleared",
                "Only the two optional historical check pins were cleared. The circuit, solver, original accepted values, display history/cursors, standalone exports and reference library remain unchanged. No file was deleted.");
        }

        private IReadOnlyDictionary<string,string> PinnedObservationEvidence()
        {
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
            var status=new StringBuilder();
            status.AppendLine("OPTIONAL EXPLICIT HISTORICAL OBSERVATION PINS");
            status.AppendLine("Bounded to one transient check and one static check. New explicit pin replaces the prior check of the same kind. Closing a checker or editing its fields never silently rewrites an existing pin. Pins are session-only and are not saved in the circuit project.");
            status.AppendLine("The current project/transport and a pinned check can belong to different configurations. Local trajectory-label equality is NOT a document/source/probe fingerprint. These historical observations are not a current whole-lab pass, raw scope acquisition or complete solver trajectory.");
            if(_pinnedTransientObservation==null)
            {
                status.AppendLine("Transient pin: absent; no missing check result or zero waveform inferred.");
            }
            else
            {
                status.AppendLine("Transient pin: explicit immutable bounded original-publication check.");
                status.Append("Pinned local trajectory: ").AppendLine(_pinnedTransientObservation.TrajectoryLabel);
                status.Append("Local trajectory label matches current: ").AppendLine((_pinnedTransientObservation.TrajectoryLabel==_electricalVisualEpoch).ToString());
                foreach(var file in _pinnedTransientObservation.Export())
                    files.Add("observation-checks/transient/"+file.Key,file.Value);
            }
            if(_pinnedStaticObservation==null)
            {
                status.AppendLine("Static pin: absent; no static zero, repeated sample or inferred success.");
            }
            else
            {
                status.AppendLine("Static pin: one explicit immutable DC point, no physical timestamp.");
                status.Append("Pinned local trajectory label only: ").AppendLine(_pinnedStaticObservationEpoch??"unavailable");
                status.Append("Local trajectory label matches current: ").AppendLine((_pinnedStaticObservationEpoch==_electricalVisualEpoch).ToString());
                foreach(var file in _pinnedStaticObservation.Export())
                    files.Add("observation-checks/static/"+file.Key,file.Value);
            }
            files.Add("observation-checks/STATUS.txt",status.ToString());
            long characters=0;
            foreach(var file in files)
            {
                characters+=file.Value.Length;
                if(characters>8*1024*1024)
                    throw new ArgumentException("Explicit observation pins exceed the 8 Mi-character owner-bundle budget; use standalone check exporters or clear optional pins.");
            }
            return new ReadOnlyDictionary<string,string>(files);
        }
    }
}
