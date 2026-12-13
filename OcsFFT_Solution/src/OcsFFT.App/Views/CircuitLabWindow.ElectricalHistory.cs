using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ellipse=System.Windows.Shapes.Ellipse;
using Line=System.Windows.Shapes.Line;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private BenchElectricalVisualHistory _electricalHistory=new BenchElectricalVisualHistory();
        private BenchElectricalTargetHistory SelectedElectricalHistory()
        {
            if(_selectedBenchInstrument!=null)
                return string.IsNullOrEmpty(_electricalSelectedLead)?null:_electricalHistory.Target(BenchVisualTargetKind.InstrumentLead,_electricalSelectedLead);
            if(!string.IsNullOrEmpty(_selectedJumperId))
                return _electricalHistory.Target(BenchVisualTargetKind.Jumper,_selectedJumperId);
            if(!_lastPicked.IsEmpty)
                return _electricalHistory.Target(BenchVisualTargetKind.Component,_lastPicked.Value);
            return null;
        }
        private void ObserveElectricalHistory(BenchElectricalVisualFrame frame)
        {
            string refusal;
            if(!_electricalHistory.Observe(frame,out refusal))
                LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Warning,"graphics.history.refused",refusal);
        }
        private void ResetElectricalHistory(string reason,bool discard)
        {
            if(discard)
            {
                _electricalHistory=new BenchElectricalVisualHistory();
                ClearElectricalHistoryCursors();
            }
            else _electricalHistory.Interrupt(reason);
        }
        private void RefreshElectricalHistoryReadout()
        {
            if(ElectricalHistorySummary==null) return;
            var history=SelectedElectricalHistory();
            if(_lastElectricalVisualFrame?.IsStaticOperatingPoint==true)
            {
                ElectricalHistorySummary.Text="Accepted DC point: static signed bars/directions only. No timed history, phase or charging waveform is fabricated.";
                ElectricalMotionCadenceText.Text="DC has no publication interval or travelling animation cadence. Use the selected target's original numeric values.";
                ElectricalHistoryCanvas.Children.Clear();
                ElectricalObservedRangeText.Text="Static DC point: no timed retained-range summary applies.";
                return;
            }
            ElectricalHistorySummary.Text=history==null
                ?"Select a component, jumper or explicit attached instrument lead. "+_electricalHistory.Summary()
                :history.Summary();
            if(history==null)
            {
                ElectricalObservedRangeText.Text="No selected publication range; missing data is not zero.";
                ElectricalMotionCadenceText.Text="No selected target; no cadence or signal is guessed.";
                ElectricalHistoryCanvas.Children.Clear();
                return;
            }
            ElectricalObservedRangeText.Text=new BenchElectricalObservedRange(history,true).Summary()+"\n"
                +new BenchElectricalObservedRange(history,false).Summary();
            var cadence=new BenchElectricalMotionCadence(history);
            ElectricalMotionCadenceText.Text=ElectricalHistoryMotionPolicyText()+"\n"+cadence.Summary;
            if(ElectricalHistoryExpander.IsExpanded) DrawElectricalHistory(history);
            else ElectricalHistoryCanvas.Children.Clear();
        }
        private string ElectricalHistoryMotionPolicyText()
        {
            if(!_electricalPreferencesReady) return "Graphics policy not initialized; cadence below describes only symbolic mapping.";
            var settings=CurrentWorkbenchAppearanceSettings;
            if(!settings.ElectricalVisualsEnabled) return "GLOBAL OFF: retained dots are historical; no live arrow motion is being drawn.";
            if(_lastElectricalVisualFrame?.IsStaticOperatingPoint==true) return "STATIC DC: no travelling phase or timed publication history.";
            if(!settings.ElectricalCurrentVisible) return "CURRENT ARROWS HIDDEN: cadence describes the symbolic mapping only, not visible travel.";
            if(!settings.ElectricalMotionEnabled) return "MOTION PREFERENCE OFF: arrows intentionally stay stationary; cadence is hypothetical mapping only.";
            if(!SystemParameters.ClientAreaAnimation) return "WINDOWS REDUCED MOTION: stationary directions are intentional; cadence is hypothetical mapping only.";
            if(_studioClosed||!IsVisible||WindowState==WindowState.Minimized) return "SCENE HIDDEN: no visible travelling arrows; accepted publication history is separate.";
            return "Accepted-time symbolic motion eligible; no wall-clock interpolation. Cadence below diagnoses mapping ambiguity, not electrical bandwidth.";
        }
        private void OnElectricalHistoryExpanded(object sender,RoutedEventArgs e)
        {
            RefreshElectricalHistoryReadout();
        }
        private void OnElectricalHistoryChartSizeChanged(object sender,SizeChangedEventArgs e)
        {
            if(ElectricalHistoryExpander?.IsExpanded==true) RefreshElectricalHistoryReadout();
        }
        private void DrawElectricalHistory(BenchElectricalTargetHistory history)
        {
            var plot=new BenchElectricalHistoryPlot(history);
            var canvas=ElectricalHistoryCanvas;
            canvas.Children.Clear();
            double width=canvas.ActualWidth;
            if(!double.IsFinite(width)||width<180) width=820;
            double left=45,right=width-20;
            AddElectricalHistoryLabel(canvas,6,2,plot.VoltageAxisLabel,Brushes.Coral);
            AddElectricalHistoryLabel(canvas,6,100,plot.CurrentAxisLabel,Brushes.Khaki);
            AddElectricalHistoryLine(canvas,left,60,right,60,Brushes.SlateGray,1);
            AddElectricalHistoryLine(canvas,left,158,right,158,Brushes.SlateGray,1);
            foreach(var dot in plot.Dots)
            {
                double x=left+(right-left)*dot.XFraction;
                if(dot.StartsSegment)
                {
                    AddElectricalHistoryLine(canvas,x,24,x,91,Brushes.DarkSlateGray,1);
                    AddElectricalHistoryLine(canvas,x,122,x,189,Brushes.DarkSlateGray,1);
                }
                DrawElectricalHistoryDot(canvas,dot,x,60,dot.VoltageSignedFraction,Brushes.Coral);
                DrawElectricalHistoryDot(canvas,dot,x,158,dot.CurrentSignedFraction,Brushes.Khaki);
            }
            AddElectricalHistoryLabel(canvas,left,196,"t="+HistoryNumber(plot.FirstSeconds)+" s",Brushes.LightSteelBlue);
            AddElectricalHistoryLabel(canvas,Math.Max(left,width-245),196,"t="+HistoryNumber(plot.LastSeconds)+" s",Brushes.LightSteelBlue);
        }
        private void DrawElectricalHistoryDot(Canvas canvas,BenchElectricalHistoryDot dot,double x,double center,double? fraction,Brush brush)
        {
            if(fraction.HasValue)
            {
                var ellipse=new Ellipse {Width=5,Height=5,Fill=brush,ToolTip=dot.Describe(),IsHitTestVisible=true};
                ellipse.MouseLeftButtonDown+=(sender,e)=> { SelectElectricalHistoryCursor(dot.Sample.Publication); e.Handled=true; };
                Canvas.SetLeft(ellipse,x-2.5);
                Canvas.SetTop(ellipse,center-28*fraction.Value-2.5);
                canvas.Children.Add(ellipse);
            }
            else
            {
                var text=new TextBlock {Text="×",Foreground=Brushes.Silver,FontSize=12,ToolTip=dot.Describe()};
                text.MouseLeftButtonDown+=(sender,e)=> { SelectElectricalHistoryCursor(dot.Sample.Publication); e.Handled=true; };
                Canvas.SetLeft(text,x-4);
                Canvas.SetTop(text,center+27);
                canvas.Children.Add(text);
            }
        }
        private static void AddElectricalHistoryLine(Canvas canvas,double x1,double y1,double x2,double y2,Brush brush,double thickness)
        {
            canvas.Children.Add(new Line {X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=thickness,IsHitTestVisible=false});
        }
        private static void AddElectricalHistoryLabel(Canvas canvas,double x,double y,string value,Brush brush)
        {
            var label=new TextBlock {Text=value,Foreground=brush,FontSize=11,IsHitTestVisible=false};
            Canvas.SetLeft(label,x);
            Canvas.SetTop(label,y);
            canvas.Children.Add(label);
        }
        private static string HistoryNumber(double? value)
        {
            return value?.ToString("G7",CultureInfo.InvariantCulture)??"unavailable";
        }
        private void OnInspectElectricalHistory(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var history=SelectedElectricalHistory();
            string text=ElectricalHistoryMotionPolicyText()+"\n\n"+_electricalHistory.Describe();
            if(_lastElectricalVisualFrame?.IsStaticOperatingPoint==true)
                text+="\nCurrent source is static DC; no transient chart/cadence applies.\n";
            else if(history!=null)
            {
                text+="\n"+history.ToText();
                text+="\n"+new BenchElectricalMotionCadence(history).ToText();
                text+="\n"+new BenchElectricalObservedRange(history,true).ToText();
                text+="\n"+new BenchElectricalObservedRange(history,false).ToText();
            }
            else text+="\nSelect an explicit mapped target to inspect its original publication rows.\n";
            ShowBenchInspectionText("Selected V/I publication history · not an oscillogram",text);
        }
        private void OnExportElectricalHistory(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            string temporary=null;
            try
            {
                if(_lastElectricalVisualFrame?.IsStaticOperatingPoint==true)
                    throw new ArgumentException("Static DC has no timed publication history. Export its original static electrical frame instead.");
                var history=SelectedElectricalHistory();
                if(history==null||history.Samples.Count==0)
                    throw new ArgumentException("Select a target with retained original transient publications; no empty waveform is fabricated.");
                // Everything, including SVG, is detached before the modal file
                // picker pumps messages and permits later UI publications.
                var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
                foreach(var entry in BenchElectricalHistoryExport.Create(history)) files.Add(entry.Key,entry.Value);
                AddElectricalCursorExport(files,history);
                files.Add("display-history-context.txt",_electricalHistory.Describe());
                files.Add("motion-policy-at-export.txt",ElectricalHistoryMotionPolicyText());
                files.Add("local-trajectory-identity.txt",_electricalVisualEpoch+"\nLocal window/reset identity only; not a global capture ID or physical time.");
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export selected original V/I publications · dots, not a waveform",
                    Filter="Selected V/I publications (*.zip)|*.zip",DefaultExt=".zip",AddExtension=true,
                    FileName="selected-electrical-publications.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".electrical-history-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                    foreach(var entry in files)
                        using(var writer=new StreamWriter(archive.CreateEntry(entry.Key).Open(),new UTF8Encoding(false)))
                            writer.Write(entry.Value);
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                ElectricalHistorySummary.Text="Exported pinned selected publications, original nullable values, cadence and dot-only SVG. This is not raw scope waveform data.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ElectricalHistorySummary.Text="Publication history export refused: "+ex.Message;
            }
            finally
            {
                if(temporary!=null)
                {
                    try { File.Delete(temporary); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                }
            }
        }
        private void AddSelectedElectricalHistoryExport(IDictionary<string,string> files)
        {
            files.Add("publication-history-context.txt",_electricalHistory.Describe());
            files.Add("publication-history-motion-policy.txt",ElectricalHistoryMotionPolicyText());
            if(_lastElectricalVisualFrame?.IsStaticOperatingPoint==true) return;
            var history=SelectedElectricalHistory();
            if(history==null||history.Samples.Count==0) return;
            foreach(var entry in BenchElectricalHistoryExport.Create(history))
                files.Add("selected-publication-history/"+entry.Key,entry.Value);
            AddElectricalCursorExport(files,history);
        }
    }
}
