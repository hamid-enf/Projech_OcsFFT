using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class FunctionalSignalPlot : FrameworkElement
    {
        private FunctionalSignalReview _input;
        private FunctionalSignalReview _output;
        private Point? _cursor;
        private static readonly Brush BackgroundBrush=new SolidColorBrush(Color.FromRgb(17,25,37));
        private static readonly Brush InputBrush=new SolidColorBrush(Color.FromRgb(98,183,250));
        private static readonly Brush OutputBrush=new SolidColorBrush(Color.FromRgb(99,224,168));
        private static readonly Brush TextBrush=new SolidColorBrush(Color.FromRgb(210,220,233));
        public FunctionalSignalPlot()
        {
            MinHeight=320;
            ClipToBounds=true;
            MouseMove+=(s,e)=> {_cursor=e.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(s,e)=> {_cursor=null;InvalidateVisual();};
        }
        public void Set(FunctionalSignalReview input,FunctionalSignalReview output)
        {
            if(input==null||output==null||input.Start!=output.Start||input.End!=output.End)
                throw new ArgumentException("Same retained signal window required for a shared time axis.");
            _input=input;
            _output=output;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(BackgroundBrush,null,new Rect(RenderSize));
            if(_input==null||ActualWidth<350||ActualHeight<260)
            {
                Text(dc,"Select an actual signal pair and measure first.",20,20,TextBrush);
                return;
            }
            var area=new Rect(78,75,ActualWidth-110,ActualHeight-155);
            double start=_input.Start,end=_input.End;
            double minimum=Math.Min(_input.Minimum,_output.Minimum),maximum=Math.Max(_input.Maximum,_output.Maximum);
            double padding=Math.Max(.01,(maximum-minimum)*.08);
            minimum-=padding;
            maximum+=padding;
            double X(double seconds) => area.Left+(seconds-start)/(end-start)*area.Width;
            double Y(double volts) => area.Bottom-(volts-minimum)/(maximum-minimum)*area.Height;
            for(int index=0;index<=5;index++)
            {
                double fraction=index/5.0;
                double x=area.Left+fraction*area.Width,y=area.Bottom-fraction*area.Height;
                var pen=new Pen(new SolidColorBrush(Color.FromRgb(43,57,76)),1);
                dc.DrawLine(pen,new Point(x,area.Top),new Point(x,area.Bottom));
                dc.DrawLine(pen,new Point(area.Left,y),new Point(area.Right,y));
                Text(dc,(start+fraction*(end-start)).ToString("G5",CultureInfo.InvariantCulture),x-20,area.Bottom+8,TextBrush,10);
                Text(dc,(minimum+fraction*(maximum-minimum)).ToString("G5",CultureInfo.InvariantCulture),5,y-8,TextBrush,10);
            }
            Text(dc,"Actual differential voltage / common time axis",15,12,TextBrush,15);
            Text(dc,_input.PositiveNode+" - "+_input.NegativeNode,15,38,InputBrush);
            Text(dc,_output.PositiveNode+" - "+_output.NegativeNode,ActualWidth*.50,38,OutputBrush);
            Text(dc,"seconds; right-held accepted intervals, no interpolated physics",78,ActualHeight-35,TextBrush,11);
            Trace(dc,_input,InputBrush,area,X,Y);
            Trace(dc,_output,OutputBrush,area,X,Y);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double seconds=start+(_cursor.Value.X-area.Left)/area.Width*(end-start);
                double first=Value(_input,seconds),second=Value(_output,seconds);
                double x=X(seconds);
                dc.DrawLine(new Pen(Brushes.Goldenrod,1),new Point(x,area.Top),new Point(x,area.Bottom));
                dc.DrawEllipse(InputBrush,null,new Point(x,Y(first)),3.5,3.5);
                dc.DrawEllipse(OutputBrush,null,new Point(x,Y(second)),3.5,3.5);
                string label=seconds.ToString("G6",CultureInfo.InvariantCulture)+" s | input "+first.ToString("G6",CultureInfo.InvariantCulture)+" V | output "+second.ToString("G6",CultureInfo.InvariantCulture)+" V";
                Text(dc,label,80,area.Bottom+30,TextBrush,11);
            }
        }
        private static double Value(FunctionalSignalReview review,double seconds)
        {
            int low=1,high=review.Points.Count-1;
            while(low<high)
            {
                int middle=low+(high-low)/2;
                if(review.Points[middle].Seconds<seconds) low=middle+1;
                else high=middle;
            }
            return review.Points[low].Volts;
        }
        private static void Trace(DrawingContext dc,FunctionalSignalReview review,Brush color,Rect area,Func<double,double> x,Func<double,double> y)
        {
            // Min/max envelopes per screen column retain narrow pulse excursions without drawing unbounded paths.
            int bins=Math.Max(1,(int)area.Width);
            var minimum=Enumerable.Repeat(double.PositiveInfinity,bins).ToArray();
            var maximum=Enumerable.Repeat(double.NegativeInfinity,bins).ToArray();
            var first=Enumerable.Repeat(double.NaN,bins).ToArray();
            var last=Enumerable.Repeat(double.NaN,bins).ToArray();
            for(int index=1;index<review.Points.Count;index++)
            {
                var prior=review.Points[index-1];
                var now=review.Points[index];
                int left=Math.Clamp((int)(x(prior.Seconds)-area.Left),0,bins-1);
                int right=Math.Clamp((int)(x(now.Seconds)-area.Left),0,bins-1);
                for(int bin=left;bin<=right;bin++)
                {
                    double value=now.Volts;
                    minimum[bin]=Math.Min(minimum[bin],value);
                    maximum[bin]=Math.Max(maximum[bin],value);
                    if(double.IsNaN(first[bin])) first[bin]=value;
                    last[bin]=value;
                }
            }
            var pen=new Pen(color,1.3);
            Point? previous=null;
            for(int bin=0;bin<bins;bin++)
            {
                if(double.IsNaN(first[bin])) continue;
                double px=area.Left+bin;
                var from=new Point(px,y(first[bin]));
                if(previous.HasValue) dc.DrawLine(pen,previous.Value,from);
                dc.DrawLine(pen,new Point(px,y(minimum[bin])),new Point(px,y(maximum[bin])));
                previous=new Point(px,y(last[bin]));
            }
        }
        private void Text(DrawingContext dc,string text,double x,double y,Brush brush,double size=12)
        {
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(formatted,new Point(x,y));
        }
    }
}
