using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class InstrumentationSweepPlot : FrameworkElement
    {
        public static IReadOnlyList<string> Quantities { get; }=Array.AsReadOnly(new[] {"Differential magnitude","Unwrapped phase","Common-mode rejection","Local group delay"});
        private InstrumentationFrequencySweep _sweep;
        private string _quantity="Differential magnitude";
        private Point? _cursor;
        public InstrumentationSweepPlot()
        {
            MinHeight=260;
            ClipToBounds=true;
            MouseMove+=(s,e)=> {_cursor=e.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(s,e)=> {_cursor=null;InvalidateVisual();};
        }
        public void Clear()
        {
            _sweep=null;
            _cursor=null;
            InvalidateVisual();
        }
        public void Set(InstrumentationFrequencySweep sweep,string quantity)
        {
            if(sweep==null||!Quantities.Contains(quantity)) throw new ArgumentException("Explicit local sweep and existing plotted local quantity required.");
            _sweep=sweep;
            _quantity=quantity;
            _cursor=null;
            InvalidateVisual();
        }
        private (double? value,string unit) Value(InstrumentationFrequencyPoint point)
        {
            return _quantity switch {
                "Differential magnitude"=>(point.DifferentialDb,"dB"),
                "Unwrapped phase"=>(point.UnwrappedPhaseDegrees,"deg"),
                "Common-mode rejection"=>(point.CommonRejectionDb,"dB"),
                "Local group delay"=>(point.LocalGroupDelaySeconds,"s"),
                _=>throw new ArgumentException("Unknown explicit local characterization quantity.")
            };
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(20,27,39)),null,new Rect(RenderSize));
            if(_sweep==null)
            {
                Label(drawing,"Evaluate a matching LOCAL sweep. No main transient is replaced by this plot.",16,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<200||ActualHeight<180) return;
            var finite=_sweep.Points.Where(p=>Value(p).value.HasValue).ToArray();
            if(finite.Length==0)
            {
                Label(drawing,"No finite represented local values; a zero common transfer is not plotted as infinite certified rejection.",16,20,Brushes.LightGray);
                return;
            }
            double minimum=finite.Min(p=>Value(p).value.Value),maximum=finite.Max(p=>Value(p).value.Value);
            double pad=maximum==minimum?Math.Max(1e-18,Math.Abs(minimum)*.05):(maximum-minimum)*.06;
            minimum-=pad;
            maximum+=pad;
            double first=Math.Log10(_sweep.Points.First().Hertz),last=Math.Log10(_sweep.Points.Last().Hertz);
            var area=new Rect(88,50,ActualWidth-116,ActualHeight-122);
            double X(double hertz) => area.Left+(Math.Log10(hertz)-first)/(last-first)*area.Width;
            double Y(double value) => area.Bottom-(value-minimum)/(maximum-minimum)*area.Height;
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(48,61,79)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double fraction=tick/4.0;
                double y=area.Bottom-fraction*area.Height;
                drawing.DrawLine(grid,new Point(area.Left,y),new Point(area.Right,y));
                Label(drawing,N(minimum+fraction*(maximum-minimum)),4,y-7,Brushes.LightGray);
                double x=area.Left+fraction*area.Width;
                drawing.DrawLine(grid,new Point(x,area.Top),new Point(x,area.Bottom));
                Label(drawing,N(Math.Pow(10,first+fraction*(last-first))),x-16,area.Bottom+8,Brushes.LightGray);
            }
            var path=new StreamGeometry();
            using(var context=path.Open())
            {
                bool connected=false;
                foreach(var row in _sweep.Points)
                {
                    double? value=Value(row).value;
                    if(!value.HasValue)
                    {
                        connected=false;
                        continue;
                    }
                    var point=new Point(X(row.Hertz),Y(value.Value));
                    if(!connected)
                    {
                        context.BeginFigure(point,false,false);
                        connected=true;
                    }
                    else context.LineTo(point,true,false);
                }
            }
            path.Freeze();
            drawing.DrawGeometry(null,new Pen(Brushes.LightSkyBlue,1.6),path);
            foreach(var point in finite)
                drawing.DrawEllipse(Brushes.LightSkyBlue,null,new Point(X(point.Hertz),Y(Value(point).value.Value)),1.7,1.7);
            Label(drawing,"LOCAL / "+_sweep.OperatingPoint.Component.Id+" / "+_quantity+" ["+Value(finite[0]).unit+"]",16,13,Brushes.White);
            Label(drawing,"Fixed-rail frozen endpoint; logarithmic frequency [Hz]; joined samples are not a transient.",16,ActualHeight-27,Brushes.LightGray);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double logFrequency=first+(_cursor.Value.X-area.Left)/area.Width*(last-first);
                var nearest=finite.OrderBy(p=>Math.Abs(Math.Log10(p.Hertz)-logFrequency)).First();
                double value=Value(nearest).value.Value;
                double x=X(nearest.Hertz),y=Y(value);
                drawing.DrawLine(new Pen(Brushes.Orange,1),new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawEllipse(Brushes.Orange,null,new Point(x,y),3,3);
                Label(drawing,"Actual sample "+N(nearest.Hertz)+" Hz: "+N(value)+" "+Value(nearest).unit,100,area.Top+8,Brushes.Orange);
            }
        }
        private static string N(double value) => value.ToString("G5",CultureInfo.InvariantCulture);
        private void Label(DrawingContext drawing,string text,double x,double y,Brush brush)
        {
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(formatted,new Point(Math.Max(0,x),Math.Max(0,y)));
        }
    }
}
