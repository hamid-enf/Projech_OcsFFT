using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DielectricHistoryPlot : FrameworkElement
    {
        public static IReadOnlyList<string> Quantities { get; }=Array.AsReadOnly(new[] {
            "Terminal voltage","Independent polarization","Dielectric temperature","Fast charge","Polarization charge","Stored field energy",
            "Total added current","Fast displacement current","Relaxation current","Retained conductive leakage","Relaxation heat","Retained leakage heat",
            "Signed ambient work","Thermal storage increment","Method defect","Combined work closure","Polarization residual","Thermal residual"
        });
        private DielectricHistory _history;
        private string _quantity="Terminal voltage";
        private Point? _cursor;
        public DielectricHistoryPlot()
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
        public void Set(DielectricHistory history,string quantity)
        {
            if(history==null||!Quantities.Contains(quantity)) throw new ArgumentException("Actual dielectric history and explicit existing scalar quantity required.");
            _history=history;
            _quantity=quantity;
            _cursor=null;
            InvalidateVisual();
        }
        private (double? value,string unit,bool interval) Value(DielectricEndpoint p)
        {
            return _quantity switch {
                "Terminal voltage"=>(p.Volts,"V",false),
                "Independent polarization"=>(p.Polarization,"V",false),
                "Dielectric temperature"=>(p.Temperature,"K",false),
                "Fast charge"=>(p.FastCharge,"C",false),
                "Polarization charge"=>(p.PolarizationCharge,"C",false),
                "Stored field energy"=>(p.StoredFieldEnergy,"J",false),
                "Total added current"=>(p.Interval?.TotalAmps,"A",true),
                "Fast displacement current"=>(p.Interval?.FastAmps,"A",true),
                "Relaxation current"=>(p.Interval?.RelaxationAmps,"A",true),
                "Retained conductive leakage"=>(p.Interval?.RetainedLeakageAmps,"A",true),
                "Relaxation heat"=>(p.Interval?.RelaxationHeat,"J",true),
                "Retained leakage heat"=>(_history.LeakageRetained?p.Interval?.LeakageHeat:null,"J",true),
                "Signed ambient work"=>(p.Interval?.AmbientWork,"J",true),
                "Thermal storage increment"=>(p.Interval?.ThermalIncrement,"J",true),
                "Method defect"=>(p.Interval?.MethodDefect,"J",true),
                "Combined work closure"=>(p.Interval?.CombinedClosure,"J",true),
                "Polarization residual"=>(p.Interval?.PolarizationResidual,"A",true),
                "Thermal residual"=>(p.Interval?.ThermalResidual,"W",true),
                _=>throw new ArgumentException("Unknown actual dielectric plot quantity.")
            };
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(20,27,39)),null,new Rect(RenderSize));
            if(_history==null)
            {
                Label(drawing,"Select an actual accepted dielectric history; initial currents are unavailable.",16,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<210||ActualHeight<180) return;
            var rows=_history.Points.Select(p=>(point:p,scalar:Value(p))).Where(p=>p.scalar.value.HasValue).ToArray();
            if(rows.Length==0)
            {
                Label(drawing,"This quantity is Unknown / not retained, not a verified zero leakage.",16,20,Brushes.LightGray);
                return;
            }
            double minimum=rows.Min(p=>p.scalar.value.Value),maximum=rows.Max(p=>p.scalar.value.Value);
            double pad=minimum==maximum?Math.Max(1e-18,Math.Abs(minimum)*.05):(maximum-minimum)*.06;
            minimum-=pad;
            maximum+=pad;
            double first=_history.Points.First().Seconds,last=_history.Points.Last().Seconds;
            var area=new Rect(88,43,ActualWidth-114,ActualHeight-116);
            double X(double time) => area.Left+(time-first)/(last-first)*area.Width;
            double Y(double value) => area.Bottom-(value-minimum)/(maximum-minimum)*area.Height;
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(47,61,78)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double fraction=tick/4.0;
                double y=area.Bottom-fraction*area.Height,x=area.Left+fraction*area.Width;
                drawing.DrawLine(grid,new Point(area.Left,y),new Point(area.Right,y));
                drawing.DrawLine(grid,new Point(x,area.Top),new Point(x,area.Bottom));
                Label(drawing,N(minimum+fraction*(maximum-minimum)),4,y-7,Brushes.LightGray);
                Label(drawing,N(first+fraction*(last-first)),x-16,area.Bottom+7,Brushes.LightGray);
            }
            var path=new StreamGeometry();
            using(var context=path.Open())
            {
                bool started=false;
                foreach(var row in rows)
                {
                    double value=row.scalar.value.Value;
                    if(row.scalar.interval)
                    {
                        var start=new Point(X(row.point.Interval.Start),Y(value));
                        if(!started) context.BeginFigure(start,false,false);
                        else context.LineTo(start,true,false);
                    }
                    else if(!started) context.BeginFigure(new Point(X(row.point.Seconds),Y(value)),false,false);
                    context.LineTo(new Point(X(row.point.Seconds),Y(value)),true,false);
                    started=true;
                }
            }
            path.Freeze();
            drawing.DrawGeometry(null,new Pen(Brushes.Turquoise,1.6),path);
            Label(drawing,_history.Component+" / "+_history.Path+" / "+_quantity+" ["+rows[0].scalar.unit+"]",16,13,Brushes.White);
            Label(drawing,rows[0].scalar.interval?"Actual right-endpoint-held intervals. Initial currents absent. Time [s]":"Actual accepted state endpoints joined for readability; no hidden samples. Time [s]",16,ActualHeight-27,Brushes.LightGray);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double time=first+(_cursor.Value.X-area.Left)/area.Width*(last-first);
                var nearest=rows.OrderBy(r=>Math.Abs(r.point.Seconds-time)).First();
                double x=X(nearest.point.Seconds),y=Y(nearest.scalar.value.Value);
                drawing.DrawLine(new Pen(Brushes.Orange,1),new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawEllipse(Brushes.Orange,null,new Point(x,y),3,3);
                Label(drawing,"Accepted "+N(nearest.point.Seconds)+" s: "+N(nearest.scalar.value.Value)+" "+nearest.scalar.unit,100,area.Top+8,Brushes.Orange);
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
