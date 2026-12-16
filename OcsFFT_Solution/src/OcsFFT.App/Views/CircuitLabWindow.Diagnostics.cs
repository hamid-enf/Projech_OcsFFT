using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Enf.OcsFFT.App.Lab;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private LabDiagnosticLog _labDiagnostics;
        private DispatcherTimer _labDiagnosticTimer;
        private long _labDiagnosticVersion=-1;
        private void InitializeLabDiagnostics()
        {
            _labDiagnostics=new LabDiagnosticLog();
            LabLog(LabLogLevel.Info,"session.open","build="+Enf.OcsFFT.Core.BuildInfo.Id+" app="+typeof(CircuitLabWindow).Assembly.GetName().Version+
                " runtime="+Environment.Version+" os="+Environment.OSVersion+" cpu="+Environment.ProcessorCount+
                " vector="+System.Numerics.Vector.IsHardwareAccelerated+" doubleWidth="+System.Numerics.Vector<double>.Count);
            AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(OnLabDiagnosticAction),true);
            ResultBox.TextChanged+=OnLabDiagnosticReport;
            Dispatcher.UnhandledException+=OnLabDiagnosticUnhandled;
            _labDiagnosticTimer=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromSeconds(1)};
            _labDiagnosticTimer.Tick+=OnLabDiagnosticRefresh; _labDiagnosticTimer.Start();
            Closed+=OnLabDiagnosticClosed;
            RefreshLabDiagnostics();
        }
        private void LabLog(LabLogLevel level,string area,string message)
        { _labDiagnostics?.Write(level,area,message); }
        private void LabLogOperation([CallerMemberName] string member="")
        { LabLog(LabLogLevel.Info,"operation.begin",member+" epoch="+_runtimeEpoch+" selected="+_lastPicked); }
        private void LabLogException(Exception exception,[CallerMemberName] string member="",[CallerLineNumber] int line=0)
        {
            _labDiagnostics?.Write(exception is OperationCanceledException?LabLogLevel.Info:LabLogLevel.Error,
                member+":"+line.ToString(CultureInfo.InvariantCulture),"operation exception; epoch="+_runtimeEpoch,exception);
        }
        private void OnLabDiagnosticAction(object sender,RoutedEventArgs e)
        {
            var button=e.OriginalSource as ButtonBase;
            if(button==null||string.IsNullOrEmpty(button.Name)
                ||button.Name.StartsWith("LabDiagnostic",StringComparison.Ordinal)) return;
            string label=button.Content as string;
            LabLog(LabLogLevel.Info,"ui.action","control="+button.Name+" label="+label+" tag="+(button.Tag as string)+
                " epoch="+_runtimeEpoch+" selected="+_lastPicked);
        }
        private void OnLabDiagnosticReport(object sender,TextChangedEventArgs e)
        {
            // Report summary only: never serialize the project, netlist or
            // waveform. Exceptions retain their full bounded stack separately.
            string text=ResultBox.Text??"";
            LabLog(LabLogLevel.Info,"output.report","characters="+text.Length+" summary="+text.Substring(0,Math.Min(768,text.Length)));
        }
        private void OnLabDiagnosticUnhandled(object sender,DispatcherUnhandledExceptionEventArgs e)
        {
            // Observe only. Do NOT mark handled or change crash/refusal policy.
            LabLogException(e.Exception,"dispatcher.unhandled");
        }
        private void OnLabDiagnosticRefresh(object sender,EventArgs e) { if(LabDiagnosticsHost.IsVisible) RefreshLabDiagnostics(); }
        private void RefreshLabDiagnostics()
        {
            if(_labDiagnostics==null||LabDiagnosticOutput==null) return;
            if(_labDiagnosticVersion==_labDiagnostics.Version) return;
            _labDiagnosticVersion=_labDiagnostics.Version;
            var minimum=(LabLogLevel)Math.Max(0,Math.Min(3,LabDiagnosticLevel.SelectedIndex));
            LabDiagnosticOutput.Text=_labDiagnostics.Snapshot(minimum);
            LabDiagnosticOutput.ScrollToEnd();
        }
        private void OnLabDiagnosticLevelChanged(object sender,SelectionChangedEventArgs e)
        { _labDiagnosticVersion=-1; RefreshLabDiagnostics(); }
        private void OnLabDiagnosticExport(object sender,RoutedEventArgs e)
        {
            if(_labDiagnostics==null) return;
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export lab diagnostic log (all levels, recent entries)",
                Filter="Diagnostic log (*.log)|*.log",DefaultExt=".log",AddExtension=true,FileName="circuit-lab-diagnostics.log"};
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_labDiagnostics.Snapshot(LabLogLevel.Debug),new System.Text.UTF8Encoding(false));
                LabLog(LabLogLevel.Info,"diagnostics.export","Recent diagnostic snapshot exported");
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException||ex is ArgumentException)
            { LabLogException(ex); MessageBox.Show(this,"Cannot export diagnostics: "+ex.Message,"Circuit Laboratory",MessageBoxButton.OK,MessageBoxImage.Warning); }
            RefreshLabDiagnostics();
        }
        private void OnLabDiagnosticClosed(object sender,EventArgs e)
        {
            _labDiagnosticTimer?.Stop();
            if(_labDiagnosticTimer!=null) _labDiagnosticTimer.Tick-=OnLabDiagnosticRefresh;
            Dispatcher.UnhandledException-=OnLabDiagnosticUnhandled;
            ResultBox.TextChanged-=OnLabDiagnosticReport;
            RemoveHandler(ButtonBase.ClickEvent,new RoutedEventHandler(OnLabDiagnosticAction));
            LabLog(LabLogLevel.Info,"session.close","Window closed");
            _labDiagnostics?.Dispose();
        }
    }
}
