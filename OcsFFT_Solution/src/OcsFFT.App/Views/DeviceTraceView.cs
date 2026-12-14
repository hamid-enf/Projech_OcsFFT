using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DeviceTraceView : FrameworkElement
    {
        private DeviceRun _run;
        private double _cursor;
        public double CursorSeconds
        {
            get { return _cursor; }
            set { _cursor=value; InvalidateVisual(); }
        }
        public void SetRun(DeviceRun run)
        {
            _run=run;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext context)
        {
            base.OnRender(context);
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(15,23,34)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_run==null)
            {
                Text(context,"Complete a connected experiment to view accepted physical samples.",20,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<220||ActualHeight<260) return;
            double left=80,right=ActualWidth-25;
            double gap=75,height=(ActualHeight-150)/2;
            var volts=_run.Samples.Select(s=>s.Devices[0].Volts[0]-s.Devices[0].Volts[2]).ToList();
            var control=_run.Samples.Select(s=>s.Devices[0].Volts[1]-s.Devices[0].Volts[2]).ToList();
            var current=_run.Samples.Select(s=>s.Devices[0].TotalAmps[0]).ToList();
            var conduction=_run.Samples.Select(s=>s.Devices[0].ConductionAmps[0]).ToList();
            Plot(context,left,right,35,35+height,new[] {volts,control},new[] {Brushes.Cyan,Brushes.Orange},new[] {"Vout-return [V]","Vcontrol-return [V]"});
            Plot(context,left,right,35+height+gap,35+2*height+gap,new[] {current,conduction},new[] {Brushes.LightGreen,Brushes.Violet},new[] {"Iout total [A]","Iout conduction [A]"});
        }
        private void Plot(DrawingContext context,double left,double right,double top,double bottom,IReadOnlyList<List<double>> series,Brush[] colors,string[] legends)
        {
            double minimum=Math.Min(0,series.Min(s=>s.Min()));
            double maximum=Math.Max(0,series.Max(s=>s.Max()));
            if(maximum-minimum<1e-12) { minimum-=.5; maximum+=.5; }
            double padding=(maximum-minimum)*.08;
            minimum-=padding;
            maximum+=padding;
            double duration=_run.Options.DurationSeconds;
            Func<double,double> x=t=>left+t/duration*(right-left);
            Func<double,double> y=v=>bottom-(v-minimum)/(maximum-minimum)*(bottom-top);
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(39,51,66)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double t=duration*tick/4,value=minimum+(maximum-minimum)*tick/4;
                double px=x(t),py=y(value);
                context.DrawLine(grid,new Point(left,py),new Point(right,py));
                context.DrawLine(grid,new Point(px,top),new Point(px,bottom));
                Text(context,value.ToString("G4",CultureInfo.InvariantCulture),4,py-7,Brushes.LightGray);
                Text(context,t.ToString("G4",CultureInfo.InvariantCulture),px-15,bottom+7,Brushes.LightGray);
            }
            for(int line=0;line<series.Count;line++)
            {
                var geometry=new StreamGeometry();
                using(var drawing=geometry.Open())
                {
                    int stride=Math.Max(1,series[line].Count/4000);
                    for(int index=0;index<series[line].Count;index+=stride)
                    {
                        var point=new Point(x(_run.Samples[index].Seconds),y(series[line][index]));
                        if(index==0) drawing.BeginFigure(point,false,false); else drawing.LineTo(point,true,false);
                    }
                    int last=series[line].Count-1;
                    drawing.LineTo(new Point(x(_run.Samples[last].Seconds),y(series[line][last])),true,false);
                }
                context.DrawGeometry(null,new Pen(colors[line],1.4),geometry);
                Text(context,legends[line],left+line*190,top-22,colors[line]);
            }
            if(_cursor>=0&&_cursor<=duration)
                context.DrawLine(new Pen(Brushes.Yellow,1),new Point(x(_cursor),top),new Point(x(_cursor),bottom));
            Text(context,"Accepted t [s]; display may decimate vertices, full history remains in CSV",left,bottom+25,Brushes.LightGray);
        }
        private void Text(DrawingContext context,string value,double x,double y,Brush brush)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.MaxTextWidth=Math.Max(20,ActualWidth-x-5);
            context.DrawText(text,new Point(x,y));
        }
    }
}
