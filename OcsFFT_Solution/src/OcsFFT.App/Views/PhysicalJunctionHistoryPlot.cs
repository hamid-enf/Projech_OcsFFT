using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalJunctionHistoryPlot : FrameworkElement
    {
        private PhysicalJunctionDynamicHistory _history;
        private string _quantity="Total current";
        private Point? _cursor;
        public static IReadOnlyList<string> Quantities { get; }=Array.AsReadOnly(new[] {
            "Total current","Conduction current","Charge current","Charge / population","Stored electrical energy","Dissipation","Optical export","Intrinsic field","Charge rate","State residual","Work residual"
        });
        public PhysicalJunctionHistoryPlot()
        {
            MinHeight=240;
            ClipToBounds=true;
            Focusable=true;
            MouseMove+=(s,e)=> {_cursor=e.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(s,e)=> {_cursor=null;InvalidateVisual();};
        }
        public void Clear()
        {
            _history=null;
            _cursor=null;
            InvalidateVisual();
        }
        public void Set(PhysicalJunctionDynamicHistory history,string quantity)
        {
            if(history==null||!Quantities.Contains(quantity)) throw new ArgumentException("Actual accepted junction history and explicit scalar quantity required.");
            _history=history;
            _quantity=quantity;
            InvalidateVisual();
        }
        private (double? value,string unit,bool interval) Value(PhysicalJunctionDynamicState p)
        {
            return _quantity switch {
                "Total current"=>(p.TotalAmps,"A",true),
                "Conduction current"=>(p.ConductionAmps,"A",true),
                "Charge current"=>(p.ChargeAmps,"A",true),
                "Charge / population"=>(p.Charge,"C",false),
                "Stored electrical energy"=>(p.StoredJoules,"J",false),
                "Dissipation"=>(p.DissipationWatts,"W",true),
                "Optical export"=>(p.OpticalExportWatts,"W",true),
                "Intrinsic field"=>(p.FieldVoltsPerMetre,"V/m",false),
                "Charge rate"=>(p.ChargeRate,"A",true),
                "State residual"=>(p.StateResidual,"A",true),
                "Work residual"=>(p.WorkResidual,"J",true),
                _=>throw new ArgumentException("Unknown accepted junction plot scalar.")
            };
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(20,27,39)),null,new Rect(RenderSize));
            if(_history==null)
            {
                Label(drawing,"Select an actual accepted junction history; no initial current is invented.",18,24,Brushes.LightGray);
                return;
            }
            double width=Math.Max(1,ActualWidth-108),height=Math.Max(1,ActualHeight-120);
            var area=new Rect(82,44,width,height);
            var points=_history.Points.Select(p=>(point:p,scalar:Value(p))).Where(p=>p.scalar.value.HasValue).ToArray();
            if(points.Length==0)
            {
                Label(drawing,"The selected law does not define this quantity. Missing is not zero.",18,24,Brushes.Gold);
                return;
            }
            double first=points.First().point.Seconds,last=points.Last().point.Seconds;
            double minimum=points.Min(p=>p.scalar.value.Value),maximum=points.Max(p=>p.scalar.value.Value);
            if(maximum==minimum)
            {
                double pad=Math.Max(1e-18,Math.Abs(maximum)*.05);
                minimum-=pad;
                maximum+=pad;
            }
            else
            {
                double pad=(maximum-minimum)*.06;
                minimum-=pad;
                maximum+=pad;
            }
            double span=Math.Max(last-first,1e-15);
            Point Map(double time,double value) => new Point(area.Left+(time-first)/span*area.Width,area.Bottom-(value-minimum)/(maximum-minimum)*area.Height);
            var gridPen=new Pen(new SolidColorBrush(Color.FromRgb(50,62,80)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double f=tick/4.0;
                double y=area.Bottom-f*area.Height;
                drawing.DrawLine(gridPen,new Point(area.Left,y),new Point(area.Right,y));
                Label(drawing,N(minimum+f*(maximum-minimum)),2,y-7,Brushes.Gray);
                double x=area.Left+f*area.Width;
                drawing.DrawLine(gridPen,new Point(x,area.Top),new Point(x,area.Bottom));
                Label(drawing,N(first+f*span),x-15,area.Bottom+7,Brushes.Gray);
            }
            bool held=points[0].scalar.interval;
            var geometry=new StreamGeometry();
            using(var path=geometry.Open())
            {
                var previous=Map(first,points[0].scalar.value.Value);
                path.BeginFigure(previous,false,false);
                for(int index=1;index<points.Length;index++)
                {
                    var next=Map(points[index].point.Seconds,points[index].scalar.value.Value);
                    if(held) path.LineTo(new Point(previous.X,next.Y),true,false);
                    path.LineTo(next,true,false);
                    previous=next;
                }
            }
            geometry.Freeze();
            drawing.PushClip(new RectangleGeometry(area));
            drawing.DrawGeometry(null,new Pen(Brushes.DeepSkyBlue,1.7),geometry);
            drawing.Pop();
            Label(drawing,_quantity+" ["+points[0].scalar.unit+"] — "+(_history.Complete?"complete finite record":"ACCEPTED PREFIX ONLY"),18,12,Brushes.WhiteSmoke);
            Label(drawing,held?"Accepted interval-held receipts; first interval start not plotted as a fabricated initial sample.":"Accepted endpoint values joined for inspection, not continuous-time physical event localization.",18,area.Bottom+30,Brushes.LightGray);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double time=first+(_cursor.Value.X-area.Left)/area.Width*span;
                var nearest=points.OrderBy(p=>Math.Abs(p.point.Seconds-time)).First();
                var marker=Map(nearest.point.Seconds,nearest.scalar.value.Value);
                drawing.DrawLine(new Pen(Brushes.Gold,1),new Point(marker.X,area.Top),new Point(marker.X,area.Bottom));
                drawing.DrawEllipse(Brushes.Gold,null,marker,3,3);
                Label(drawing,"Actual endpoint t="+N(nearest.point.Seconds)+" s; "+N(nearest.scalar.value.Value)+" "+nearest.scalar.unit,18,area.Bottom+49,Brushes.Gold);
            }
        }
        private void Label(DrawingContext drawing,string text,double x,double y,Brush brush)
        {
            drawing.DrawText(new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));
        }
        private static string N(double value) => value.ToString("G5",CultureInfo.InvariantCulture);
    }
}
