using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class InstrumentationHistoryPlot : FrameworkElement
    {
        private InstrumentationIntervalHistory _history;
        private string _quantity="Output relative REF";
        private Point? _cursor;
        public static IReadOnlyList<string> Quantities { get; }=Array.AsReadOnly(new[] {
            "Output relative REF","Input differential","Input common","Actual gain-port differential","Actual front differential",
            "Positive feedback current","Negative feedback current","Positive command rate","Negative command rate","Difference command rate",
            "Terminal work","Stage work","Resistor heat","Physical terminal C energy","BE defect","Work closure","Front KCL residual","External KCL residual"
        });
        public InstrumentationHistoryPlot()
        {
            MinHeight=260;
            ClipToBounds=true;
            MouseMove+=(s,e)=> {_cursor=e.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(s,e)=> {_cursor=null;InvalidateVisual();};
        }
        public void Clear()
        {
            _history=null;
            _cursor=null;
            InvalidateVisual();
        }
        public void Set(InstrumentationIntervalHistory history,string quantity)
        {
            if(history==null||!Quantities.Contains(quantity)) throw new ArgumentException("Actual instrumentation interval history and explicit quantity required.");
            _history=history;
            _quantity=quantity;
            _cursor=null;
            InvalidateVisual();
        }
        private (double value,string unit) Value(InstrumentationInterval p)
        {
            return _quantity switch {
                "Output relative REF"=>(p.OutputRelativeReference,"V"),
                "Input differential"=>(p.InputDifferential,"V"),
                "Input common"=>(p.InputCommon,"V"),
                "Actual gain-port differential"=>(p.GainPortDifferential,"V"),
                "Actual front differential"=>(p.FrontDifferential,"V"),
                "Positive feedback current"=>(p.PositiveFeedbackCurrent,"A"),
                "Negative feedback current"=>(p.NegativeFeedbackCurrent,"A"),
                "Positive command rate"=>(p.PositiveCommandRate,"V/s"),
                "Negative command rate"=>(p.NegativeCommandRate,"V/s"),
                "Difference command rate"=>(p.DifferenceCommandRate,"V/s"),
                "Terminal work"=>(p.TerminalWork,"J"),
                "Stage work"=>(p.StageWork,"J"),
                "Resistor heat"=>(p.PassiveResistorHeat,"J"),
                "Physical terminal C energy"=>(p.StoredAfter,"J"),
                "BE defect"=>(p.BackwardEulerDefect,"J"),
                "Work closure"=>(p.WorkClosure,"J"),
                "Front KCL residual"=>(Math.Max(Math.Abs(p.FrontPositiveResidual),Math.Abs(p.FrontNegativeResidual)),"A"),
                "External KCL residual"=>(p.TerminalKclResidual,"A"),
                _=>throw new ArgumentException("Unknown actual instrumentation plot quantity.")
            };
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(20,27,39)),null,new Rect(RenderSize));
            if(_history==null)
            {
                Label(drawing,"Choose an actual instrumentation run; initial currents are not fabricated.",16,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<180||ActualHeight<170) return;
            var rows=_history.Intervals;
            var values=rows.Select(r=>Value(r).value).ToArray();
            double minimum=values.Min(),maximum=values.Max();
            if(minimum==maximum)
            {
                double pad=Math.Max(1e-18,Math.Abs(minimum)*.05);
                minimum-=pad;
                maximum+=pad;
            }
            else
            {
                double pad=(maximum-minimum)*.06;
                minimum-=pad;
                maximum+=pad;
            }
            double first=rows.First().Start,last=rows.Last().End;
            var area=new Rect(90,42,ActualWidth-114,ActualHeight-112);
            double X(double time) => area.Left+(time-first)/(last-first)*area.Width;
            double Y(double value) => area.Bottom-(value-minimum)/(maximum-minimum)*area.Height;
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(48,61,79)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double fraction=tick/4.0;
                double y=area.Bottom-fraction*area.Height;
                drawing.DrawLine(grid,new Point(area.Left,y),new Point(area.Right,y));
                Label(drawing,N(minimum+fraction*(maximum-minimum)),3,y-7,Brushes.LightGray);
                double x=area.Left+fraction*area.Width;
                drawing.DrawLine(grid,new Point(x,area.Top),new Point(x,area.Bottom));
                Label(drawing,N(first+fraction*(last-first)),x-14,area.Bottom+6,Brushes.LightGray);
            }
            if(minimum<0&&maximum>0) drawing.DrawLine(new Pen(Brushes.SlateGray,1),new Point(area.Left,Y(0)),new Point(area.Right,Y(0)));
            var path=new StreamGeometry();
            using(var context=path.Open())
            {
                bool started=false;
                for(int index=0;index<rows.Count;index++)
                {
                    var row=rows[index];
                    double value=values[index];
                    if(!started)
                    {
                        context.BeginFigure(new Point(X(row.Start),Y(value)),false,false);
                        started=true;
                    }
                    else context.LineTo(new Point(X(row.Start),Y(value)),true,false);
                    context.LineTo(new Point(X(row.End),Y(value)),true,false);
                }
            }
            path.Freeze();
            drawing.DrawGeometry(null,new Pen(Brushes.Turquoise,1.6),path);
            Label(drawing,_history.Component+" / "+_quantity+" ["+Value(rows[0]).unit+"]",16,14,Brushes.White);
            Label(drawing,"Actual accepted intervals; right-endpoint held. No interpolated crossings. Time [s]",16,ActualHeight-27,Brushes.LightGray);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double seconds=first+(_cursor.Value.X-area.Left)/area.Width*(last-first);
                var row=rows.FirstOrDefault(r=>seconds>r.Start&&seconds<=r.End)??rows[0];
                double value=Value(row).value;
                double x=X(row.End),y=Y(value);
                drawing.DrawLine(new Pen(Brushes.Orange,1),new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawEllipse(Brushes.Orange,null,new Point(x,y),3,3);
                Label(drawing,"("+N(row.Start)+", "+N(row.End)+"] s: "+N(value)+" "+Value(row).unit,100,area.Top+8,Brushes.Orange);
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
