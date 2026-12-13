using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ScopeExponentialCapture _scopeExponentialCapture;

        private ScopeFrame RequireExponentialFrame()
        {
            var frame=_scope.LastFrame;
            if(frame==null||!frame.Ok||frame.IsStatic||frame.IsHistorySummary||!frame.TriggerAbsoluteSeconds.HasValue)
                throw new ArgumentException("Hold/acquire a raw transient receiver record first. Static readings and compressed history cannot support this fit.");
            return frame;
        }

        private void OnUseExponentialRawSpan(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var frame=RequireExponentialFrame();
                ScopeExponentialStartBox.Text=frame.TimeSpan[0].ToString("R",CultureInfo.InvariantCulture);
                ScopeExponentialEndBox.Text=frame.TimeSpan[frame.TimeSpan.Length-1].ToString("R",CultureInfo.InvariantCulture);
                ScopeExponentialReadout.Text="Window fields now show the latest raw span. No final receiver target was inferred and no fit has been run. Enter the explicit final level and error floor, then Fit and pin. A prior pinned report, if any, is unchanged until a new fit succeeds or is refused.";
            }
            catch(ArgumentException ex) { ScopeExponentialReadout.Text="Raw fit window unavailable: "+ex.Message; }
        }

        private void OnUseExponentialAfterEvent(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var frame=RequireExponentialFrame();
                double later;
                var source=ScopeCapturedEventCombo.SelectedItem as ScopeCapturedGeneratorBoundary;
                if(source!=null)
                {
                    var current=new ScopeCapturedGeneratorBoundaries(frame).RequireRawStepReference(source.Id);
                    later=current.FirstLaterRelativeSeconds.Value;
                }
                else
                {
                    var selected=ScopeCapturedEventCombo.SelectedItem as ScopeCapturedEvent;
                    if(selected==null) throw new ArgumentException("List current captured receipts and select an acknowledged ordinary/source law boundary first.");
                    var current=new ScopeCapturedEventTimeline(frame).RequireRawStepReference(selected.Id);
                    later=current.FirstNewLawRelativeSeconds.Value;
                }
                double end=frame.TimeSpan[frame.TimeSpan.Length-1];
                if(later>=end) throw new ArgumentException("The acknowledged later-law sample leaves no later raw fitting span in this capture.");
                ScopeExponentialStartBox.Text=later.ToString("R",CultureInfo.InvariantCulture);
                ScopeExponentialEndBox.Text=end.ToString("R",CultureInfo.InvariantCulture);
                ScopeExponentialReadout.Text="Window begins at the selected law's first acknowledged later sample. This excludes its left-boundary source-law sample, but does NOT prove constant excitation, connectivity, settling or a single-pole circuit. Final target/floor remain your explicit entries; press Fit and pin to inspect the actual selected samples.";
            }
            catch(ArgumentException ex) { ScopeExponentialReadout.Text="Post-event window unavailable: "+ex.Message; }
        }

        private void OnFitScopeExponential(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var frame=RequireExponentialFrame();
                var request=new ScopeExponentialRequest(ScopeChannelNumber,RuntimeNumber(ScopeExponentialStartBox.Text),
                    RuntimeNumber(ScopeExponentialEndBox.Text),RuntimeNumber(ScopeExponentialTargetBox.Text),RuntimeNumber(ScopeExponentialFloorBox.Text));
                double perturbation=RuntimeNumber(ScopeExponentialTargetPerturbationBox.Text);
                var capture=new ScopeExponentialCapture(frame,request,perturbation,ReadPassiveRelaxationReference());
                _scopeExponentialCapture=capture;
                ScopeExponentialReadout.Text=ScopeExponentialExport.Describe(capture)
                    +"\nPINNED: export holds this immutable capture, request, refusal/fit and diagnostics. Later acquisition or editor changes do not retarget it. Fit again to replace it.";
            }
            catch(ArgumentException ex)
            {
                _scopeExponentialCapture=null;
                ScopeExponentialReadout.Text="Conditional decay request refused: "+ex.Message;
            }
        }

        private void OnExportScopeExponential(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var capture=_scopeExponentialCapture;
                if(capture==null) throw new ArgumentException("Fit and pin an explicit raw receiver window first. Refused model fits with valid requests can also be exported as evidence.");
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export pinned conditional receiver decay evidence",
                    Filter="Conditional receiver decay (*.zip)|*.zip",
                    DefaultExt=".zip",AddExtension=true,FileName="conditional-receiver-decay.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                LabTextArchive.Write(dialog.FileName,ScopeExponentialExport.Create(capture));
                ScopeExponentialReadout.Text=ScopeExponentialExport.Describe(capture)
                    +"\nExported pinned original samples, fit/refusal, residuals, explicit sensitivity and finite stored law context. No target estimate, component identification or extrapolated curve was added.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is IOException||ex is UnauthorizedAccessException)
            { ScopeExponentialReadout.Text="Conditional decay export failed: "+ex.Message; }
        }

        private ScopePassiveRelaxationRequest ReadPassiveRelaxationReference()
        {
            int mode=ScopeExponentialPassiveMode.SelectedIndex;
            if(mode<=0) return null;
            double sourceResistance=RuntimeNumber(ScopeExponentialReferenceRsBox.Text);
            double storage=RuntimeNumber(ScopeExponentialReferenceStorageBox.Text);
            string loadText=ScopeExponentialReferenceLoadBox.Text.Trim();
            double? load=loadText.Length==0?(double?)null:RuntimeNumber(loadText);
            var kind=mode==1?ScopePassiveRelaxationKind.CapacitorWithResistiveTheveninDrive:ScopePassiveRelaxationKind.SeriesInductorLoop;
            return new ScopePassiveRelaxationRequest(kind,sourceResistance,load,storage);
        }

        private void ClearScopeExponentialCapture()
        {
            _scopeExponentialCapture=null;
            if(ScopeExponentialReadout!=null)
                ScopeExponentialReadout.Text="No pinned conditional decay fit. Select a raw receiver window and explicitly provide its final target and error floor; compressed history is not fitted.";
        }
    }
}
