using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ElectrochemicalCellTracePlot : FrameworkElement
    {
        private ElectrochemicalCellTrace _trace;
        public void Set(ElectrochemicalCellTrace trace)
        {
            _trace=trace??throw new ArgumentNullException(nameof(trace));
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(22,31,45)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_trace==null||ActualWidth<150||ActualHeight<140) return;
            double left=88,top=42,right=ActualWidth-25,bottom=ActualHeight-55;
            double start=_trace.Points[0].Seconds,end=_trace.Points[_trace.Points.Count-1].Seconds;
            double min=_trace.Minimum,max=_trace.Maximum;
            if(max==min) {double spread=Math.Max(Math.Abs(min)*.1,1e-6);min-=spread;max+=spread;}
            double pad=(max-min)*.08;
            min-=pad;
            max+=pad;
            double X(double t) => left+(t-start)/Math.Max(1e-30,end-start)*(right-left);
            double Y(double value) => bottom-(value-min)/(max-min)*(bottom-top);
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(59,74,92)),1);
            for(int i=0;i<=5;i++)
            {
                double fraction=i/5.0,x=left+fraction*(right-left),y=bottom-fraction*(bottom-top);
                dc.DrawLine(grid,new Point(x,top),new Point(x,bottom));
                dc.DrawLine(grid,new Point(left,y),new Point(right,y));
                Text(dc,(start+fraction*(end-start)).ToString("G4",CultureInfo.InvariantCulture),x-20,bottom+8,11);
                Text(dc,(min+fraction*(max-min)).ToString("G4",CultureInfo.InvariantCulture),4,y-7,11);
            }
            dc.PushClip(new RectangleGeometry(new Rect(left,top,right-left,bottom-top)));
            var geometry=new StreamGeometry();
            using(var context=geometry.Open())
            {
                bool begun=false;
                foreach(var point in _trace.Points)
                {
                    var pixel=new Point(X(point.Seconds),Y(point.Value));
                    if(!begun) {context.BeginFigure(pixel,false,false);begun=true;}
                    else context.LineTo(pixel,true,false);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromRgb(91,220,191)),1.6),geometry);
            dc.Pop();
            Text(dc,_trace.Component+" / "+_trace.Quantity+" ["+_trace.Unit+"]",left,12,14);
            Text(dc,"Actual accepted seconds; straight segments are display only",left,bottom+31,11);
        }
        private void Text(DrawingContext dc,string value,double x,double y,double size)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,Brushes.Gainsboro,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text,new Point(x,y));
        }
    }
}
