using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class TransformerTraceView : FrameworkElement
    {
        private TransformerFixtureRun _run;
        private double _cursor;
        public double CursorSeconds
        {
            get { return _cursor; }
            set { _cursor=value; InvalidateVisual(); }
        }
        public void SetRun(TransformerFixtureRun run)
        {
            _run=run;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(15,23,34)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_run==null)
            {
                Text(drawing,"Run the actual compiled transformer fixture to display accepted winding currents and core B.",15,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<220||ActualHeight<280) return;
            var currents=new List<List<double>>();
            for(int winding=0;winding<_run.Fixture.Value.Magnetic.WindingCount;winding++)
            {
                int selected=winding;
                currents.Add(_run.Samples.Select(s=>s.Windings[selected].CurrentAmps).ToList());
            }
            double height=(ActualHeight-160)*.5;
            Plot(drawing,40,height+40,currents,new[] {"W1 dot-to-end [A]","W2 dot-to-end [A]","W3 dot-to-end [A]"});
            Plot(drawing,height+120,height*2+120,new List<List<double>> {_run.Samples.Select(s=>s.CoreFluxDensityTesla).ToList()},new[] {"Core flux density [T]"});
        }
        private void Plot(DrawingContext drawing,double top,double bottom,List<List<double>> series,string[] labels)
        {
            double left=80,right=ActualWidth-20;
            double minimum=Math.Min(0,series.Min(s=>s.Min())),maximum=Math.Max(0,series.Max(s=>s.Max()));
            if(maximum-minimum<1e-12) { minimum-=.5; maximum+=.5; }
            double padding=(maximum-minimum)*.08;
            minimum-=padding;
            maximum+=padding;
            Func<double,double> x=t=>left+t/_run.Fixture.Settings.DurationSeconds*(right-left);
            Func<double,double> y=v=>bottom-(v-minimum)/(maximum-minimum)*(bottom-top);
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(40,52,67)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double time=_run.Fixture.Settings.DurationSeconds*tick/4,value=minimum+(maximum-minimum)*tick/4;
                double px=x(time),py=y(value);
                drawing.DrawLine(grid,new Point(left,py),new Point(right,py));
                drawing.DrawLine(grid,new Point(px,top),new Point(px,bottom));
                Text(drawing,value.ToString("G4",CultureInfo.InvariantCulture),3,py-7,Brushes.LightGray);
                Text(drawing,time.ToString("G4",CultureInfo.InvariantCulture),px-15,bottom+7,Brushes.LightGray);
            }
            Brush[] colors={Brushes.Cyan,Brushes.Orange,Brushes.LightGreen};
            for(int line=0;line<series.Count;line++)
            {
                var path=new StreamGeometry();
                using(var context=path.Open())
                {
                    int stride=Math.Max(1,series[line].Count/3000);
                    for(int sample=0;sample<series[line].Count;sample+=stride)
                    {
                        var point=new Point(x(_run.Samples[sample].Seconds),y(series[line][sample]));
                        if(sample==0) context.BeginFigure(point,false,false); else context.LineTo(point,true,false);
                    }
                    int last=series[line].Count-1;
                    context.LineTo(new Point(x(_run.Samples[last].Seconds),y(series[line][last])),true,false);
                }
                drawing.DrawGeometry(null,new Pen(colors[line],1.4),path);
                Text(drawing,labels[line],left+line*155,top-22,colors[line]);
            }
            if(_cursor>=0&&_cursor<=_run.Fixture.Settings.DurationSeconds)
                drawing.DrawLine(new Pen(Brushes.Yellow,1),new Point(x(_cursor),top),new Point(x(_cursor),bottom));
            Text(drawing,"Accepted physical time [s]; no interpolated state or render-clock physics",left,bottom+24,Brushes.LightGray);
        }
        private void Text(DrawingContext drawing,string value,double x,double y,Brush brush)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.MaxTextWidth=Math.Max(20,ActualWidth-x-5);
            drawing.DrawText(text,new Point(x,y));
        }
    }
}
