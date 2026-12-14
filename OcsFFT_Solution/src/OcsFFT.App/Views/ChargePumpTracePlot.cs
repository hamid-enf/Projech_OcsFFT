using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ChargePumpTracePlot : FrameworkElement
    {
        private ChargePumpTrace _trace;
        private Point? _cursor;
        private Rect _area;
        public event Action<int> EndpointSelected;
        public ChargePumpTracePlot()
        {
            MinHeight=300;
            ClipToBounds=true;
            MouseMove+=(s,e)=> {_cursor=e.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(s,e)=> {_cursor=null;InvalidateVisual();};
            MouseLeftButtonDown+=(s,e)=>
            {
                if(_trace==null||!_area.Contains(e.GetPosition(this))) return;
                EndpointSelected?.Invoke(Nearest(e.GetPosition(this).X).Index);
            };
        }
        public void Set(ChargePumpTrace trace)
        {
            _trace=trace??throw new ArgumentNullException(nameof(trace));
            InvalidateVisual();
        }
        private PumpTracePoint Nearest(double x)
        {
            double first=_trace.Points[0].Seconds,last=_trace.Points[_trace.Points.Count-1].Seconds;
            return _trace.Nearest(first+Math.Clamp((x-_area.Left)/_area.Width,0,1)*(last-first));
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17,25,38)),null,new Rect(RenderSize));
            if(_trace==null||ActualWidth<340||ActualHeight<260)
            {
                Text(dc,"Choose an actual retained pump quantity first.",18,18,Brushes.LightGray);
                return;
            }
            _area=new Rect(85,65,ActualWidth-120,ActualHeight-150);
            double first=_trace.Points[0].Seconds,last=_trace.Points[_trace.Points.Count-1].Seconds;
            double span=Math.Max(1e-15,last-first),range=_trace.Maximum-_trace.Minimum;
            double padding=Math.Max(1e-9,range*.08),low=_trace.Minimum-padding,high=_trace.Maximum+padding;
            double X(double seconds) => _area.Left+(seconds-first)/span*_area.Width;
            double Y(double value) => _area.Bottom-(value-low)/(high-low)*_area.Height;
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(43,58,78)),1);
            for(int index=0;index<=5;index++)
            {
                double fraction=index/5.0,x=_area.Left+fraction*_area.Width,y=_area.Bottom-fraction*_area.Height;
                dc.DrawLine(grid,new Point(x,_area.Top),new Point(x,_area.Bottom));
                dc.DrawLine(grid,new Point(_area.Left,y),new Point(_area.Right,y));
                Text(dc,(first+fraction*span).ToString("G5",CultureInfo.InvariantCulture),x-20,_area.Bottom+7,Brushes.LightGray,10);
                Text(dc,(low+fraction*(high-low)).ToString("G5",CultureInfo.InvariantCulture),3,y-8,Brushes.LightGray,10);
            }
            Text(dc,_trace.Component+" / "+_trace.Quantity+" ["+_trace.Unit+"]",15,12,Brushes.LightGreen,15);
            Text(dc,"Accepted endpoints only; click selects actual retained construction phase/state.",15,37,Brushes.LightGray,11);
            int bins=Math.Max(1,(int)_area.Width);
            var minimum=new double[bins];
            var maximum=new double[bins];
            for(int index=0;index<bins;index++)
            {
                minimum[index]=double.PositiveInfinity;
                maximum[index]=double.NegativeInfinity;
            }
            for(int index=0;index<_trace.Points.Count;index++)
            {
                var point=_trace.Points[index];
                int left=index==0?0:Math.Clamp((int)(X(_trace.Points[index-1].Seconds)-_area.Left),0,bins-1);
                int right=Math.Clamp((int)(X(point.Seconds)-_area.Left),0,bins-1);
                for(int bin=left;bin<=right;bin++)
                {
                    minimum[bin]=Math.Min(minimum[bin],point.Value);
                    maximum[bin]=Math.Max(maximum[bin],point.Value);
                }
            }
            var pen=new Pen(new SolidColorBrush(Color.FromRgb(104,221,176)),1.25);
            Point? prior=null;
            for(int index=0;index<bins;index++)
            {
                if(double.IsPositiveInfinity(minimum[index])) continue;
                double x=_area.Left+index;
                var point=new Point(x,Y((minimum[index]+maximum[index])*.5));
                if(prior.HasValue) dc.DrawLine(pen,prior.Value,point);
                dc.DrawLine(pen,new Point(x,Y(minimum[index])),new Point(x,Y(maximum[index])));
                prior=point;
            }
            Text(dc,"seconds; min/max screen envelope of represented right-held intervals",85,ActualHeight-25,Brushes.LightGray,10);
            if(_cursor.HasValue&&_area.Contains(_cursor.Value))
            {
                var point=Nearest(_cursor.Value.X);
                double x=X(point.Seconds),y=Y(point.Value);
                dc.DrawLine(new Pen(Brushes.Goldenrod,1),new Point(x,_area.Top),new Point(x,_area.Bottom));
                dc.DrawEllipse(Brushes.Goldenrod,null,new Point(x,y),4,4);
                Text(dc,"#"+point.Index+" | "+point.Seconds.ToString("G7",CultureInfo.InvariantCulture)+" s | "+point.Value.ToString("G8",CultureInfo.InvariantCulture)+" "+_trace.Unit+" | receipt "+point.HasReceipt,85,_area.Bottom+31,Brushes.Gold,11);
            }
        }
        private void Text(DrawingContext dc,string text,double x,double y,Brush color,double size=12)
        {
            dc.DrawText(new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));
        }
    }
}
