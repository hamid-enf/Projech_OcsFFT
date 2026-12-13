using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private IReadOnlyDictionary<string,string> CaptureElectricalPresentationBundle()
        {
            // All strings are pinned before the outer owner-bundle picker.
            // Opening the picker can pump publications, but cannot alter these
            // detached observations or silently replace their frame identity.
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
            var frame=_lastElectricalVisualFrame;
            files.Add("local-trajectory-identity.txt",_electricalVisualEpoch
                +"\nWindow-local reset identity, not a global acquisition/capture ID. Historical pins may belong to another explicitly labelled epoch.");
            files.Add("presentation-context.txt",ElectricalVisualContextText());
            files.Add("graphics-publications.csv",_electricalVisualLedger.Csv());
            files.Add("graphics-publications.txt",_electricalVisualLedger.OwnerChecks());
            AddSelectedElectricalHistoryExport(files);
            AddElectricalCheckpointExport(files,frame);
            if(frame==null)
            {
                files.Add("accepted-frame-unavailable.txt","No current accepted electrical display frame is retained. This may be global OFF, reset/edit, no publication or a refused mapping. Existing bounded history/pins, when supplied, are historical observations and are not re-rendered or zero-filled. See presentation-context.txt for the last refusal and current flags.");
                return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
            }
            foreach(var entry in BenchElectricalVisualExport.Create(frame))
                files.Add("current-frame/"+entry.Key,entry.Value);
            if(frame.IsStaticOperatingPoint&&_dcElectricalVisualSnapshot!=null)
                files.Add("current-frame/original-dc-point-diagnostics.txt",_dcElectricalVisualSnapshot.OriginalPointDiagnostics);
            var selected=SelectedElectricalVisual();
            if(selected!=null&&ReferenceEquals(selected.Frame,frame))
                files.Add("current-frame/selected-electrical-target.txt",selected.ToText());
            try
            {
                files.Add("current-frame/rendered-geometry.csv",_scene.ElectricalGeometryCsv(frame));
                files.Add("current-frame/rendered-presentation.txt",_scene.ElectricalPresentationDiagnostics(frame));
                files.Add("current-frame/rendered-presentation.csv",_scene.ElectricalPresentationDiagnosticsCsv(frame));
            }
            catch(ArgumentException ex)
            {
                files.Add("current-frame/rendered-geometry-unavailable.txt",ex.Message
                    +"\nNo coordinates from a different frame or a new layout are substituted. Electrical values remain the pinned original accepted observations.");
            }
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }
    }
}
