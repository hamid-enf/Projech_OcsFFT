using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class BrushMotorHistoryPlot : FrameworkElement
    {
        private BrushMotorTrace _trace;
        private Point? _cursor;
        private Rect _area;
        public event Action<int> EndpointSelected;
        public BrushMotorHistoryPlot()
        {
            MinHeight=300;
            ClipToBounds=true;
            MouseMove+=(s,e)=> {_cursor=e.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(s,e)=> {_cursor=null;InvalidateVisual();};
            MouseLeftButtonDown+=(s,e)=>
            {
                if(_trace==null||!_area.Contains(e.GetPosition(this))) return;
                var point=Nearest(e.GetPosition(this).X);
                EndpointSelected?.Invoke(point.SampleIndex);
            };
        }
        public void Set(BrushMotorTrace trace)
        {
            _trace=trace??throw new ArgumentNullException(nameof(trace));
            InvalidateVisual();
        }
        private BrushMotorTracePoint Nearest(double x)
        {
            double first=_trace.Points[0].Seconds,last=_trace.Points[_trace.Points.Count-1].Seconds;
            double time=first+Math.Clamp((x-_area.Left)/_area.Width,0,1)*(last-first);
            return _trace.Nearest(time);
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,26,39)),null,new Rect(RenderSize));
            if(_trace==null||ActualWidth<320||ActualHeight<240)
            {
                Text(dc,"Choose an actual motor trace first.",20,20,Brushes.LightGray);
                return;
            }
            var trace=_trace;
            _area=new Rect(80,65,ActualWidth-115,ActualHeight-140);
            double first=trace.Points[0].Seconds,last=trace.Points[trace.Points.Count-1].Seconds;
            double span=Math.Max(1e-15,last-first),range=trace.Maximum-trace.Minimum;
            double padding=Math.Max(1e-9,range*.08),low=trace.Minimum-padding,high=trace.Maximum+padding;
            double X(double time) => _area.Left+(time-first)/span*_area.Width;
            double Y(double value) => _area.Bottom-(value-low)/(high-low)*_area.Height;
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(45,60,80)),1);
            for(int i=0;i<=5;i++)
            {
                double f=i/5.0,x=_area.Left+f*_area.Width,y=_area.Bottom-f*_area.Height;
                dc.DrawLine(grid,new Point(x,_area.Top),new Point(x,_area.Bottom));
                dc.DrawLine(grid,new Point(_area.Left,y),new Point(_area.Right,y));
                Text(dc,(first+f*span).ToString("G5",CultureInfo.InvariantCulture),x-20,_area.Bottom+8,Brushes.LightGray,10);
                Text(dc,(low+f*(high-low)).ToString("G5",CultureInfo.InvariantCulture),3,y-7,Brushes.LightGray,10);
            }
            Text(dc,trace.Component+" / "+trace.Quantity+" ["+trace.Unit+"]",16,12,Brushes.LightGreen,15);
            Text(dc,"Click selects a retained endpoint, not an interpolated mechanical pose.",16,37,Brushes.LightGray,11);
            var pen=new Pen(new SolidColorBrush(Color.FromRgb(102,220,175)),1.25);
            int bins=Math.Max(1,(int)_area.Width);
            var minimum=new double[bins];
            var maximum=new double[bins];
            for(int i=0;i<bins;i++) {minimum[i]=double.PositiveInfinity;maximum[i]=double.NegativeInfinity;}
            for(int i=0;i<trace.Points.Count;i++)
            {
                var p=trace.Points[i];
                int left=i==0?0:Math.Clamp((int)(X(trace.Points[i-1].Seconds)-_area.Left),0,bins-1);
                int right=Math.Clamp((int)(X(p.Seconds)-_area.Left),0,bins-1);
                for(int bin=left;bin<=right;bin++)
                {
                    minimum[bin]=Math.Min(minimum[bin],p.Value);
                    maximum[bin]=Math.Max(maximum[bin],p.Value);
                }
            }
            Point? prior=null;
            for(int i=0;i<bins;i++)
            {
                if(double.IsPositiveInfinity(minimum[i])) continue;
                double x=_area.Left+i;
                var point=new Point(x,Y((minimum[i]+maximum[i])*.5));
                if(prior.HasValue) dc.DrawLine(pen,prior.Value,point);
                dc.DrawLine(pen,new Point(x,Y(minimum[i])),new Point(x,Y(maximum[i])));
                prior=point;
            }
            Text(dc,"seconds / min-max screen envelopes of accepted right-held intervals",80,ActualHeight-28,Brushes.LightGray,10);
            if(_cursor.HasValue&&_area.Contains(_cursor.Value))
            {
                var p=Nearest(_cursor.Value.X);
                double x=X(p.Seconds),y=Y(p.Value);
                dc.DrawLine(new Pen(Brushes.Goldenrod,1),new Point(x,_area.Top),new Point(x,_area.Bottom));
                dc.DrawEllipse(Brushes.Goldenrod,null,new Point(x,y),4,4);
                Text(dc,"#"+p.SampleIndex+" | "+p.Seconds.ToString("G7",CultureInfo.InvariantCulture)+" s | "+p.Value.ToString("G8",CultureInfo.InvariantCulture)+" "+trace.Unit+" | receipt "+p.HasInterval,80,_area.Bottom+30,Brushes.Gold,11);
            }
        }
        private void Text(DrawingContext dc,string text,double x,double y,Brush color,double size=12)
        {
            dc.DrawText(new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));
        }
    }
}
