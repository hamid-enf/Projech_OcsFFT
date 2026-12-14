using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class GeneralIcHistoryPlot : FrameworkElement
    {
        public static IReadOnlyList<string> Quantities { get; }=Array.AsReadOnly(new[] {
            "Actual selected pin voltage","Actual selected pin current","Selected pin displacement current","Junction temperature","Actual supply","Interval driven word","Next committed driven word","Next committed shift word","Next committed latch word","Gray input count","Physical heat rate","Pin capacitor increment","Pin capacitor BE defect","Thermal increment","Combined closure"
        });
        private GeneralIcHistory _history;
        private string _quantity;
        private string _pin;
        private Point? _cursor;
        public GeneralIcHistoryPlot()
        {
            MinHeight=270;
            ClipToBounds=true;
            MouseMove+=(s,e)=> {_cursor=e.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(s,e)=> {_cursor=null;InvalidateVisual();};
        }
        public void Set(GeneralIcHistory history,string pin,string quantity)
        {
            if(history==null||!Quantities.Contains(quantity)||!history.Intervals[0].PinVoltages.ContainsKey(pin)) throw new ArgumentException("Actual accepted IC history, existing actual pin and supported scalar required.");
            _history=history;
            _pin=pin;
            _quantity=quantity;
            _cursor=null;
            InvalidateVisual();
        }
        public void Clear()
        {
            _history=null;
            _cursor=null;
            InvalidateVisual();
        }
        private (double value,string unit) Value(GeneralIcInterval p)
        {
            return _quantity switch {
                "Actual selected pin voltage"=>(p.PinVoltages[_pin],"V relative to VSS"),
                "Actual selected pin current"=>(p.ActualPinCurrents[_pin],"A into device"),
                "Selected pin displacement current"=>(p.DisplacementCurrents[_pin],"A"),
                "Junction temperature"=>(p.Kelvin,"K"),
                "Actual supply"=>(p.Supply,"V"),
                "Interval driven word"=>(p.DrivenWord,"integer"),
                "Next committed driven word"=>(p.CommittedWord,"integer"),
                "Next committed shift word"=>(p.CommittedShift,"integer"),
                "Next committed latch word"=>(p.CommittedLatch,"integer"),
                "Gray input count"=>(p.GrayInputs,"count"),
                "Physical heat rate"=>(p.HeatWatts,"W"),
                "Pin capacitor increment"=>(p.PinCapacitorIncrement,"J"),
                "Pin capacitor BE defect"=>(p.PinCapacitorDefect,"J"),
                "Thermal increment"=>(p.ThermalIncrement,"J"),
                "Combined closure"=>(p.CombinedClosure,"J"),
                _=>throw new ArgumentException("Unknown actual general IC plotted quantity.")
            };
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(19,27,39)),null,new Rect(RenderSize));
            if(_history==null)
            {
                Text(drawing,"Select actual accepted IC history. No initial current or work is fabricated.",15,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<220||ActualHeight<180) return;
            var intervals=_history.Intervals;
            var values=intervals.Select(p=>Value(p).value).ToArray();
            double low=values.Min(),high=values.Max();
            double padding=high==low?Math.Max(1e-18,Math.Abs(low)*.05):(high-low)*.06;
            low-=padding;
            high+=padding;
            double start=intervals.First().Start,end=intervals.Last().End;
            var area=new Rect(95,48,ActualWidth-125,ActualHeight-120);
            double X(double seconds) => area.Left+area.Width*(seconds-start)/(end-start);
            double Y(double value) => area.Bottom-area.Height*(value-low)/(high-low);
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(47,61,78)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double fraction=tick/4.0,x=area.Left+fraction*area.Width,y=area.Bottom-fraction*area.Height;
                drawing.DrawLine(grid,new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawLine(grid,new Point(area.Left,y),new Point(area.Right,y));
                Text(drawing,N(start+fraction*(end-start)),x-16,area.Bottom+8,Brushes.LightGray);
                Text(drawing,N(low+fraction*(high-low)),4,y-7,Brushes.LightGray);
            }
            var path=new StreamGeometry();
            using(var geometry=path.Open())
            {
                for(int index=0;index<intervals.Count;index++)
                {
                    var first=new Point(X(intervals[index].Start),Y(values[index]));
                    if(index==0) geometry.BeginFigure(first,false,false);
                    else geometry.LineTo(first,true,false);
                    geometry.LineTo(new Point(X(intervals[index].End),Y(values[index])),true,false);
                }
            }
            path.Freeze();
            drawing.DrawGeometry(null,new Pen(Brushes.Turquoise,1.5),path);
            Text(drawing,_history.Component+" / "+_pin+" / "+_quantity+" ["+Value(intervals[0]).unit+"]",15,14,Brushes.White);
            Text(drawing,"Accepted values held over represented intervals; committed words describe NEXT interval. Time [s]",15,ActualHeight-26,Brushes.LightGray);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double seconds=start+(_cursor.Value.X-area.Left)/area.Width*(end-start);
                var interval=intervals.FirstOrDefault(p=>seconds>p.Start&&seconds<=p.End)??intervals[0];
                double x=X(interval.End),value=Value(interval).value;
                drawing.DrawLine(new Pen(Brushes.Orange,1),new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawEllipse(Brushes.Orange,null,new Point(x,Y(value)),3,3);
                Text(drawing,"("+N(interval.Start)+", "+N(interval.End)+"] s: "+N(value)+" "+Value(interval).unit,105,area.Top+8,Brushes.Orange);
            }
        }
        private static string N(double value) => value.ToString("G5",CultureInfo.InvariantCulture);
        private void Text(DrawingContext drawing,string value,double x,double y,Brush brush)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text,new Point(Math.Max(0,x),Math.Max(0,y)));
        }
    }
}
