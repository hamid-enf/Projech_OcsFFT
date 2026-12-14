using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectPhysicalTracePlot : FrameworkElement
    {
        private ProjectPhysicalTrace _trace;
        private double _left;
        private double _right;
        private Point? _cursor;
        public ProjectPhysicalTracePlot()
        {
            MinHeight=180;
            Focusable=true;
            ClipToBounds=true;
            MouseMove+=(s,e)=> { _cursor=e.GetPosition(this); InvalidateVisual(); };
            MouseLeave+=(s,e)=> { _cursor=null; InvalidateVisual(); };
            MouseWheel+=Zoom;
            MouseDown+=(s,e)=> {
                Focus();
                if(e.ClickCount==2) Reset();
            };
            SizeChanged+=(s,e)=>InvalidateVisual();
        }
        public void SetTrace(ProjectPhysicalTrace trace)
        {
            _trace=trace??throw new ArgumentNullException(nameof(trace));
            Reset();
        }
        public void Clear()
        {
            _trace=null;
            _cursor=null;
            InvalidateVisual();
        }
        private void Reset()
        {
            if(_trace!=null)
            {
                _left=_trace.Samples[0].time;
                _right=_trace.Samples.Last().time;
            }
            InvalidateVisual();
        }
        private void Zoom(object sender,MouseWheelEventArgs e)
        {
            if(_trace==null) return;
            double fullStart=_trace.Samples[0].time,fullEnd=_trace.Samples.Last().time;
            double fraction=Math.Clamp((e.GetPosition(this).X-75)/Math.Max(1,ActualWidth-100),0,1);
            double center=_left+fraction*(_right-_left);
            double span=(_right-_left)*(e.Delta>0?.7:1/.7);
            span=Math.Clamp(span,(fullEnd-fullStart)*1e-8,fullEnd-fullStart);
            _left=Math.Clamp(center-fraction*span,fullStart,fullEnd-span);
            _right=_left+span;
            InvalidateVisual();
            e.Handled=true;
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,26,38)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_trace==null)
            {
                Label(dc,"Choose an actual main-net, pin or retained-state probe.",16,20,Brushes.LightGray);
                return;
            }
            double width=Math.Max(1,ActualWidth-100),height=Math.Max(1,ActualHeight-110);
            double top=48,left=75;
            var data=_trace.Samples;
            double min=double.PositiveInfinity,max=double.NegativeInfinity;
            for(int i=1;i<data.Count;i++)
            {
                if(data[i].time<_left||data[i-1].time>_right) continue;
                double a=Value(i,Math.Max(_left,data[i-1].time));
                double b=Value(i,Math.Min(_right,data[i].time));
                min=Math.Min(min,Math.Min(a,b));
                max=Math.Max(max,Math.Max(a,b));
            }
            if(!double.IsFinite(min)||!double.IsFinite(max)) return;
            double padding=Math.Max((max-min)*.08,Math.Max(Math.Abs(min),1)*1e-9);
            min-=padding;
            max+=padding;
            Point Map(double t,double v) => new Point(left+(t-_left)/(_right-_left)*width,top+(max-v)/(max-min)*height);
            var gridPen=new Pen(new SolidColorBrush(Color.FromRgb(51,67,86)),1);
            for(int i=0;i<=5;i++)
            {
                double x=left+width*i/5;
                double y=top+height*i/5;
                dc.DrawLine(gridPen,new Point(x,top),new Point(x,top+height));
                dc.DrawLine(gridPen,new Point(left,y),new Point(left+width,y));
                Label(dc,(_left+(_right-_left)*i/5).ToString("G4",CultureInfo.InvariantCulture),x-18,top+height+7,Brushes.LightGray);
                Label(dc,(max-(max-min)*i/5).ToString("G4",CultureInfo.InvariantCulture),4,y-7,Brushes.LightGray);
            }
            Label(dc,_trace.Name+" ["+_trace.Unit+"]",12,8,Brushes.White);
            Label(dc,_trace.Representation+" · wheel: zoom · double-click: reset",12,27,Brushes.LightSteelBlue);
            var geometry=new StreamGeometry();
            using(var path=geometry.Open())
            {
                bool begun=false;
                for(int i=1;i<data.Count;i++)
                {
                    var a=data[i-1];
                    var b=data[i];
                    if(b.time<_left||a.time>_right) continue;
                    double begin=Math.Max(_left,a.time),end=Math.Min(_right,b.time);
                    var pa=Map(begin,Value(i,begin));
                    var pb=Map(end,Value(i,end));
                    if(!begun) { path.BeginFigure(pa,false,false); begun=true; }
                    else path.LineTo(pa,true,false);
                    path.LineTo(pb,true,false);
                }
            }
            geometry.Freeze();
            dc.PushClip(new RectangleGeometry(new Rect(left,top,width,height)));
            dc.DrawGeometry(null,new Pen(Brushes.DeepSkyBlue,1.5),geometry);
            dc.Pop();
            if(_cursor.HasValue&&_cursor.Value.X>=left&&_cursor.Value.X<=left+width)
            {
                double seconds=_left+(_cursor.Value.X-left)/width*(_right-_left);
                int lo=1,hi=data.Count-1;
                while(lo<hi)
                {
                    int mid=lo+(hi-lo)/2;
                    if(data[mid].time<seconds) lo=mid+1;
                    else hi=mid;
                }
                double value=Value(lo,seconds);
                var point=Map(seconds,value);
                dc.DrawLine(new Pen(Brushes.Goldenrod,1),new Point(point.X,top),new Point(point.X,top+height));
                dc.DrawEllipse(Brushes.Gold,null,point,3,3);
                Label(dc,"represented t="+seconds.ToString("G6",CultureInfo.InvariantCulture)+" s, value="+value.ToString("G6",CultureInfo.InvariantCulture)+" "+_trace.Unit,12,ActualHeight-30,Brushes.Gold);
            }
        }
        private double Value(int interval,double seconds)
        {
            var a=_trace.Samples[interval-1];
            var b=_trace.Samples[interval];
            if(_trace.Representation==PhysicalTraceRepresentation.AcceptedIntervalHold) return b.value;
            return a.value+(b.value-a.value)*(seconds-a.time)/(b.time-a.time);
        }
        private void Label(DrawingContext dc,string text,double x,double y,Brush brush)
        {
            double pixels=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,brush,pixels);
            dc.DrawText(formatted,new Point(x,y));
        }
    }
}
