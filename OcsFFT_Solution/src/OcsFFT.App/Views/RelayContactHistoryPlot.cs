using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class RelayContactHistoryPlot : FrameworkElement
    {
        public static IReadOnlyList<string> Quantities { get; }=Array.AsReadOnly(new[] {
            "Armature position","Interval velocity","Coil current","NO current","NC current","NO normal force","NC normal force","NO compression","NC compression",
            "Coil temperature","NO temperature","NC temperature","NO pressure conductance","NC pressure conductance","Field/applied force difference","Thermal increment","Physical stop heat","Method defect","Core energy closure"
        });
        private RelayContactHistory _history;
        private string _quantity="Armature position";
        private Point? _cursor;
        public RelayContactHistoryPlot()
        {
            MinHeight=250;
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
        public void Set(RelayContactHistory history,string quantity)
        {
            if(history==null||!Quantities.Contains(quantity)) throw new ArgumentException("Actual compliant-relay history and existing plotted quantity required.");
            _history=history;
            _quantity=quantity;
            _cursor=null;
            InvalidateVisual();
        }
        private (double value,string unit) Value(RelayContactInterval p)
        {
            return _quantity switch {
                "Armature position"=>(p.Position,"m"),
                "Interval velocity"=>(p.IntervalVelocity,"m/s"),
                "Coil current"=>(p.CoilAmps,"A"),
                "NO current"=>(p.NoAmps,"A"),
                "NC current"=>(p.NcAmps,"A"),
                "NO normal force"=>(p.No.NormalForce,"N"),
                "NC normal force"=>(p.Nc.NormalForce,"N"),
                "NO compression"=>(p.No.Compression,"m"),
                "NC compression"=>(p.Nc.Compression,"m"),
                "Coil temperature"=>(p.CoilKelvin,"K"),
                "NO temperature"=>(p.NoKelvin,"K"),
                "NC temperature"=>(p.NcKelvin,"K"),
                "NO pressure conductance"=>(p.No.Conductance,"S"),
                "NC pressure conductance"=>(p.Nc.Conductance,"S"),
                "Field/applied force difference"=>(p.ActualMagneticForce-p.AppliedSplitForce,"N"),
                "Thermal increment"=>(p.ThermalIncrement,"J"),
                "Physical stop heat"=>(p.HardStopWork,"J"),
                "Method defect"=>(p.TotalMethodDefect,"J"),
                "Core energy closure"=>(p.Closure,"J"),
                _=>throw new ArgumentException("Unknown actual compliant-relay scalar.")
            };
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(20,27,39)),null,new Rect(RenderSize));
            if(_history==null)
            {
                Label(drawing,"Select an actual accepted relay history; initial currents/work are not invented.",16,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<200||ActualHeight<180) return;
            var rows=_history.Intervals;
            var values=rows.Select(r=>Value(r).value).ToArray();
            double minimum=values.Min(),maximum=values.Max();
            double padding=minimum==maximum?Math.Max(1e-18,Math.Abs(minimum)*.05):(maximum-minimum)*.06;
            minimum-=padding;
            maximum+=padding;
            double first=rows.First().Start,last=rows.Last().End;
            var area=new Rect(90,44,ActualWidth-116,ActualHeight-115);
            double X(double time) => area.Left+(time-first)/(last-first)*area.Width;
            double Y(double value) => area.Bottom-(value-minimum)/(maximum-minimum)*area.Height;
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(47,61,78)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double f=tick/4.0,y=area.Bottom-f*area.Height,x=area.Left+f*area.Width;
                drawing.DrawLine(grid,new Point(area.Left,y),new Point(area.Right,y));
                drawing.DrawLine(grid,new Point(x,area.Top),new Point(x,area.Bottom));
                Label(drawing,N(minimum+f*(maximum-minimum)),4,y-7,Brushes.LightGray);
                Label(drawing,N(first+f*(last-first)),x-15,area.Bottom+7,Brushes.LightGray);
            }
            var path=new StreamGeometry();
            using(var context=path.Open())
            {
                bool started=false;
                for(int index=0;index<rows.Count;index++)
                {
                    var start=new Point(X(rows[index].Start),Y(values[index]));
                    if(!started) context.BeginFigure(start,false,false);
                    else context.LineTo(start,true,false);
                    context.LineTo(new Point(X(rows[index].End),Y(values[index])),true,false);
                    started=true;
                }
            }
            path.Freeze();
            drawing.DrawGeometry(null,new Pen(Brushes.Turquoise,1.6),path);
            Label(drawing,_history.Component+" / "+_quantity+" ["+Value(rows[0]).unit+"]",16,13,Brushes.White);
            Label(drawing,"Actual accepted intervals held at right endpoint; no hidden contact crossings. Time [s]",16,ActualHeight-26,Brushes.LightGray);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double seconds=first+(_cursor.Value.X-area.Left)/area.Width*(last-first);
                var row=rows.FirstOrDefault(r=>seconds>r.Start&&seconds<=r.End)??rows[0];
                double x=X(row.End),value=Value(row).value;
                drawing.DrawLine(new Pen(Brushes.Orange,1),new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawEllipse(Brushes.Orange,null,new Point(x,Y(value)),3,3);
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
