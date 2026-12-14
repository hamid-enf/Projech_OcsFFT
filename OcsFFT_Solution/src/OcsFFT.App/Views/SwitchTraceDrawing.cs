using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class SwitchTraceDrawing : FrameworkElement
    {
        private SwitchCircuitRun _run;
        private double _cursor;
        public double CursorSeconds
        {
            get { return _cursor; }
            set { _cursor=value; InvalidateVisual(); }
        }
        public void SetRun(SwitchCircuitRun run)
        {
            _run=run;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(16,24,35)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_run==null)
            {
                Text(drawing,"Run an explicit connected switch circuit to see accepted storage/contact traces.",20,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<180||ActualHeight<180) return;
            double left=75,right=ActualWidth-25,top=50,bottom=ActualHeight-55;
            double duration=_run.Accepted.Time.Last();
            var values=_run.Samples.Select(s=>s.StorageVolts).ToList();
            double low=Math.Min(0,values.Min()),high=Math.Max(0,values.Max());
            if(high-low<1e-9) { low-=.5; high+=.5; }
            double padding=(high-low)*.08;
            low-=padding;
            high+=padding;
            Func<double,double> x=t=>left+t/duration*(right-left);
            Func<double,double> y=v=>bottom-(v-low)/(high-low)*(bottom-top);
            var axis=new Pen(Brushes.SlateGray,1);
            for(int i=0;i<=5;i++)
            {
                double t=duration*i/5,v=low+(high-low)*i/5;
                double px=x(t),py=y(v);
                drawing.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(38,51,68)),1),new Point(left,py),new Point(right,py));
                drawing.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(38,51,68)),1),new Point(px,top),new Point(px,bottom));
                Text(drawing,t.ToString("G4",CultureInfo.InvariantCulture),px-15,bottom+8,Brushes.LightGray);
                Text(drawing,v.ToString("G4",CultureInfo.InvariantCulture),5,py-8,Brushes.LightGray);
            }
            drawing.DrawLine(axis,new Point(left,top),new Point(left,bottom));
            drawing.DrawLine(axis,new Point(left,bottom),new Point(right,bottom));
            Brush[] colors={Brushes.Cyan,Brushes.Orange,Brushes.LightGreen,Brushes.Violet,Brushes.Gold,Brushes.Salmon,Brushes.White,Brushes.LightBlue};
            int color=0;
            foreach(var binding in _run.Compilation.Contacts)
            {
                var samples=_run.Samples.Where(s=>s.RouteId==binding.RouteId).ToList();
                var path=new StreamGeometry();
                using(var context=path.Open())
                {
                    int stride=Math.Max(1,samples.Count/3000);
                    for(int i=0;i<samples.Count;i+=stride)
                    {
                        var point=new Point(x(samples[i].Seconds),y(samples[i].StorageVolts));
                        if(i==0) context.BeginFigure(point,false,false); else context.LineTo(point,true,false);
                    }
                    var last=samples.Last();
                    context.LineTo(new Point(x(last.Seconds),y(last.StorageVolts)),true,false);
                }
                var brush=colors[color%colors.Length];
                drawing.DrawGeometry(null,new Pen(brush,1.5),path);
                Text(drawing,binding.RouteId,left+color*110,18,brush);
                color++;
                if(color>=8) break;
            }
            foreach(var edge in _run.Compilation.Plan.Edges)
            {
                double px=x(edge.Seconds);
                drawing.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(60,210,210,210)),.5),new Point(px,top),new Point(px,bottom));
            }
            if(_cursor>=0&&_cursor<=duration)
            {
                double cursor=x(_cursor);
                drawing.DrawLine(new Pen(Brushes.Yellow,1),new Point(cursor,top),new Point(cursor,bottom));
            }
            Text(drawing,"Storage voltage [V] · time [s] · first eight routes; full-resolution values remain in CSV",left,ActualHeight-25,Brushes.LightGray);
        }
        private void Text(DrawingContext drawing,string value,double x,double y,Brush brush)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.MaxTextWidth=Math.Max(20,ActualWidth-x-10);
            drawing.DrawText(text,new Point(x,y));
        }
    }
}
