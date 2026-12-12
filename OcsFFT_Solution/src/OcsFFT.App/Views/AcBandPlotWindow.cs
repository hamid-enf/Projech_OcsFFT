using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class AcBandPlotWindow : Window
    {
        private readonly AcBandUncertaintyReport _report;
        private readonly ComboBox _sample=new ComboBox {MinWidth=150,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=150,Margin=new Thickness(4)};
        private readonly CheckBox _envelope=new CheckBox {Content="Pointwise min/max (not a simultaneous band)",IsChecked=true,Margin=new Thickness(6)};
        private readonly TextBox _floor=new TextBox {Text="1e-12",Width=90,Margin=new Thickness(4)};
        private readonly Canvas _plot=new Canvas {Background=new SolidColorBrush(Color.FromRgb(19,26,39)),ClipToBounds=true,MinHeight=220};
        private readonly TextBlock _readback=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)};
        private readonly TextBox _details=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private AcTraceDiagnostics _diagnostics;
        private AcBandRun _run;
        private double _xmin,_xmax,_ymin,_ymax,_width,_height;
        private const double PlotLeft=85,PlotTop=24,PlotRight=30,PlotBottom=58;
        private Line _cursor;
        public AcBandPlotWindow(Window owner,AcBandUncertaintyReport report)
        {
            if(report==null)
                throw new ArgumentNullException(nameof(report));
            Owner=owner;
            _report=report;
            Title="AC band curves — sampled diagnostics, not continuous-band certification";
            Width=1120;
            Height=800;
            MinWidth=760;
            MinHeight=580;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new Grid();
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(190)});
            var toolbar=new WrapPanel {Margin=new Thickness(6)};
            toolbar.Children.Add(new TextBlock {Text="Curve",VerticalAlignment=VerticalAlignment.Center});
            _sample.Items.Add("0 · typical baseline");
            foreach(var run in report.Runs)
                _sample.Items.Add(run.Index+" · "+(run.Complete?"complete":"PARTIAL")+" · "+run.MaskStatus);
            _sample.SelectedIndex=0;
            toolbar.Children.Add(_sample);
            _quantity.Items.Add("Magnitude (V)");
            _quantity.Items.Add("Unwrapped phase (rad)");
            _quantity.Items.Add("Secant group delay (s)");
            _quantity.SelectedIndex=0;
            toolbar.Children.Add(_quantity);
            toolbar.Children.Add(_envelope);
            toolbar.Children.Add(new TextBlock {Text="Phase floor V",VerticalAlignment=VerticalAlignment.Center});
            toolbar.Children.Add(_floor);
            var refresh=new Button {Content="Apply floor",Margin=new Thickness(4)};
            refresh.Click+=(s,e)=>UpdateTrace();
            toolbar.Children.Add(refresh);
            var export=new Button {Content="Export selected diagnostics CSV",Margin=new Thickness(4)};
            export.Click+=Export;
            toolbar.Children.Add(export);
            root.Children.Add(toolbar);
            Grid.SetRow(_plot,1);
            root.Children.Add(_plot);
            Grid.SetRow(_readback,2);
            root.Children.Add(_readback);
            Grid.SetRow(_details,3);
            root.Children.Add(_details);
            Content=root;
            _sample.SelectionChanged+=(s,e)=>UpdateTrace();
            _quantity.SelectionChanged+=(s,e)=>Draw();
            _envelope.Checked+=(s,e)=>Draw();
            _envelope.Unchecked+=(s,e)=>Draw();
            _plot.SizeChanged+=(s,e)=>Draw();
            _plot.MouseMove+=Hover;
            _plot.MouseLeave+=(s,e)=> {if(_cursor!=null) _cursor.Visibility=Visibility.Hidden;};
            Loaded+=(s,e)=>UpdateTrace();
        }
        private static string F(double value)=>value.ToString("G7",CultureInfo.InvariantCulture);
        private void UpdateTrace()
        {
            double floor;
            if(!double.TryParse(_floor.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out floor)||!double.IsFinite(floor)||floor<0)
            {
                _details.Text="Phase floor requires a finite nonnegative voltage. Display still refers to previous accepted trace and floor.";
                return;
            }
            _run=_sample.SelectedIndex<=0?_report.Baseline:_report.Runs[_sample.SelectedIndex-1];
            try
            {
                _diagnostics=AcTraceDiagnostics.Analyze(_run,floor);
                _details.Text=_diagnostics.ToText();
                _readback.Text="Hover for actual nearest sampled data (no response interpolation). Cyan: selected curve; amber: mask; shaded min/max: successful samples only. Broken lines indicate refused or phase-floor gaps.";
                Draw();
            }
            catch(ArgumentException ex)
            {
                _diagnostics=null;
                _details.Text="Trace diagnostics refused: "+ex.Message;
                _plot.Children.Clear();
            }
        }
        private double? Value(AcTracePoint point)
        {
            return _quantity.SelectedIndex==1?point.UnwrappedPhaseRadians:_quantity.SelectedIndex==2?point.GroupDelaySeconds:point.MagnitudeVolts;
        }
        private double X(double f)=>PlotLeft+(Math.Log(f)-_xmin)/(_xmax-_xmin)*_width;
        private double Y(double value)
        {
            double t=(value-_ymin)/(_ymax-_ymin);
            return PlotTop+(1-t)*_height;
        }
        private void Label(string text,double x,double y,Brush color)
        {
            var label=new TextBlock {Text=text,Foreground=color,FontSize=11,IsHitTestVisible=false};
            Canvas.SetLeft(label,x);
            Canvas.SetTop(label,y);
            _plot.Children.Add(label);
        }
        private void Line(double x1,double y1,double x2,double y2,Brush brush,double thickness=1)
        {
            _plot.Children.Add(new Line {X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=thickness,IsHitTestVisible=false});
        }
        private void AddPolyline(List<Point> points,Brush brush,double thickness)
        {
            if(points.Count<2)
                return;
            _plot.Children.Add(new Polyline {Points=new PointCollection(points),Stroke=brush,StrokeThickness=thickness,IsHitTestVisible=false});
        }
        private void Draw()
        {
            _plot.Children.Clear();
            _cursor=null;
            if(_diagnostics==null||_plot.ActualWidth<200||_plot.ActualHeight<120)
                return;
            _width=_plot.ActualWidth-PlotLeft-PlotRight;
            _height=_plot.ActualHeight-PlotTop-PlotBottom;
            _xmin=Math.Log(_report.Frequencies[0]);
            _xmax=Math.Log(_report.Frequencies[_report.Frequencies.Count-1]);
            var values=new List<double>();
            foreach(var point in _diagnostics.Points)
                if(Value(point).HasValue)
                    values.Add(Value(point).Value);
            bool magnitude=_quantity.SelectedIndex==0;
            if(magnitude&&_envelope.IsChecked==true)
                foreach(var envelope in _report.Envelopes)
                {
                    if(envelope.Statistics.MinimumMagnitude.HasValue)
                        values.Add(envelope.Statistics.MinimumMagnitude.Value);
                    if(envelope.Statistics.MaximumMagnitude.HasValue)
                        values.Add(envelope.Statistics.MaximumMagnitude.Value);
                }
            if(magnitude&&_report.Mask!=null)
                foreach(double frequency in _report.Frequencies)
                {
                    var limit=_report.Mask.At(frequency);
                    values.Add(limit.MinimumVolts);
                    values.Add(limit.MaximumVolts);
                }
            if(values.Count==0)
            {
                Label("No defined points for this quantity; see refusals/phase floor.",PlotLeft,PlotTop,Brushes.White);
                return;
            }
            values.Sort();
            _ymin=values[0];
            _ymax=values[values.Count-1];
            if(magnitude)
                _ymin=0;
            double span=_ymax-_ymin;
            if(!double.IsFinite(span))
            {
                Label("Plot range exceeds finite scale support; inspect CSV.",PlotLeft,PlotTop,Brushes.White);
                return;
            }
            if(span==0)
            {
                double pad=Math.Max(Math.Abs(_ymin)*.05,1e-12);
                if(!magnitude)
                    _ymin-=pad;
                _ymax+=pad;
            }
            else
            {
                _ymax+=span*.05;
                if(!magnitude)
                    _ymin-=span*.05;
            }
            if(!double.IsFinite(_ymax-_ymin)||_ymax<=_ymin)
            {
                Label("Plot padding exceeds numeric scale support.",PlotLeft,PlotTop,Brushes.White);
                return;
            }
            for(int i=0;i<=5;i++)
            {
                double t=i/5.0;
                double f=Math.Exp((1-t)*_xmin+t*_xmax);
                double y=(1-t)*_ymin+t*_ymax;
                Line(X(f),PlotTop,X(f),PlotTop+_height,Brushes.DimGray);
                Line(PlotLeft,Y(y),PlotLeft+_width,Y(y),Brushes.DimGray);
                Label(F(f),X(f)-18,PlotTop+_height+6,Brushes.LightGray);
                Label(F(y),3,Y(y)-7,Brushes.LightGray);
            }
            Label("Frequency (Hz, logarithmic) — connectors are visual guides, not solved intermediate points",PlotLeft,PlotTop+_height+30,Brushes.LightGray);
            Label(_quantity.SelectedItem.ToString(),PlotLeft,2,Brushes.White);
            if(magnitude&&_envelope.IsChecked==true)
                DrawEnvelope();
            if(magnitude&&_report.Mask!=null)
            {
                var lower=new List<Point>();
                var upper=new List<Point>();
                foreach(double f in _report.Frequencies)
                {
                    var limit=_report.Mask.At(f);
                    lower.Add(new Point(X(f),Y(limit.MinimumVolts)));
                    upper.Add(new Point(X(f),Y(limit.MaximumVolts)));
                }
                AddPolyline(lower,Brushes.Orange,1.5);
                AddPolyline(upper,Brushes.Orange,1.5);
            }
            var segment=new List<Point>();
            int previousSegment=-1;
            foreach(var point in _diagnostics.Points)
            {
                double? value=Value(point);
                if(!value.HasValue||(!magnitude&&point.Segment!=previousSegment))
                {
                    AddPolyline(segment,Brushes.Cyan,2);
                    segment.Clear();
                }
                if(value.HasValue)
                {
                    var p=new Point(X(point.FrequencyHz),Y(value.Value));
                    segment.Add(p);
                    var dot=new Ellipse {Width=4,Height=4,Fill=Brushes.Cyan,IsHitTestVisible=false};
                    Canvas.SetLeft(dot,p.X-2);
                    Canvas.SetTop(dot,p.Y-2);
                    _plot.Children.Add(dot);
                }
                previousSegment=point.Segment;
            }
            AddPolyline(segment,Brushes.Cyan,2);
            _cursor=new Line {Y1=PlotTop,Y2=PlotTop+_height,Stroke=Brushes.White,StrokeDashArray=new DoubleCollection {3,3},Visibility=Visibility.Hidden,IsHitTestVisible=false};
            _plot.Children.Add(_cursor);
        }
        private void DrawEnvelope()
        {
            var lower=new List<Point>();
            var upper=new List<Point>();
            void Flush()
            {
                if(lower.Count>1)
                {
                    var polygon=new List<Point>(lower);
                    for(int i=upper.Count-1;i>=0;i--)
                        polygon.Add(upper[i]);
                    _plot.Children.Add(new Polygon {Points=new PointCollection(polygon),Fill=new SolidColorBrush(Color.FromArgb(65,70,170,255)),IsHitTestVisible=false});
                }
                lower.Clear();
                upper.Clear();
            }
            foreach(var envelope in _report.Envelopes)
            {
                var s=envelope.Statistics;
                if(!s.MinimumMagnitude.HasValue||!s.MaximumMagnitude.HasValue)
                {
                    Flush();
                    continue;
                }
                lower.Add(new Point(X(envelope.FrequencyHz),Y(s.MinimumMagnitude.Value)));
                upper.Add(new Point(X(envelope.FrequencyHz),Y(s.MaximumMagnitude.Value)));
            }
            Flush();
        }
        private void Hover(object sender,MouseEventArgs e)
        {
            if(_diagnostics==null||_cursor==null)
                return;
            double x=e.GetPosition(_plot).X;
            double logF=_xmin+Math.Max(0,Math.Min(1,(x-PlotLeft)/_width))*(_xmax-_xmin);
            int nearest=0;
            double distance=double.PositiveInfinity;
            for(int i=0;i<_diagnostics.Points.Count;i++)
            {
                double d=Math.Abs(Math.Log(_diagnostics.Points[i].FrequencyHz)-logF);
                if(d<distance)
                {
                    distance=d;
                    nearest=i;
                }
            }
            var point=_diagnostics.Points[nearest];
            var cell=_run.Cells[nearest];
            _cursor.X1=_cursor.X2=X(point.FrequencyHz);
            _cursor.Visibility=Visibility.Visible;
            var text=new StringBuilder("ACTUAL SAMPLE ").Append(_run.Index).Append(" @ ").Append(F(point.FrequencyHz)).Append(" Hz · ");
            if(cell.Response.HasValue)
                text.Append("V = ").Append(F(cell.Response.Value.Real)).Append(" + j(").Append(F(cell.Response.Value.Imaginary)).Append(") · |V| = ").Append(F(cell.Response.Value.Magnitude));
            else
                text.Append("REFUSED: ").Append(cell.Failure);
            text.Append(" · phase rad: ").Append(point.UnwrappedPhaseRadians.HasValue?F(point.UnwrappedPhaseRadians.Value):"undefined")
                .Append(" · delay s: ").Append(point.GroupDelaySeconds.HasValue?F(point.GroupDelaySeconds.Value):"undefined").Append(" · ").Append(point.Qualification);
            _readback.Text=text.ToString();
        }
        private void Export(object sender,RoutedEventArgs e)
        {
            if(_diagnostics==null)
                return;
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export selected sampled trace diagnostics",Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="ac-trace-"+_run.Index+".csv"};
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_report.ToCsv()+"\n"+_diagnostics.ToCsv(),Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                _details.Text="Trace export failed: "+ex.Message;
            }
        }
    }
}
