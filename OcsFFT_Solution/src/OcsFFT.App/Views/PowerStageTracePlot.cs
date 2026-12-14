using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PowerStageTracePlot : FrameworkElement
    {
        public static IReadOnlyList<string> Quantities { get; }=Array.AsReadOnly(new[] {
            "Output voltage","Load current","Load power","Selected source EMF power","Selected source terminal export","Phase A voltage","Phase B voltage","Maximum junction temperature","Maximum IC pin current","External capacitor energy","Magnetic energy","Actual node KCL residual","Actual whole terminal-power residual"
        });
        private PowerStageReview _review;
        private string _quantity;
        private Point? _cursor;
        public PowerStageTracePlot()
        {
            MinHeight=280;
            ClipToBounds=true;
            MouseMove+=(sender,args)=> {_cursor=args.GetPosition(this);InvalidateVisual();};
            MouseLeave+=(sender,args)=> {_cursor=null;InvalidateVisual();};
        }
        public void Set(PowerStageReview review,string quantity)
        {
            if(review==null||!Quantities.Contains(quantity)) throw new ArgumentException("Actual stage review and explicit plotted quantity required.");
            _review=review;
            _quantity=quantity;
            _cursor=null;
            InvalidateVisual();
        }
        private (double value,string unit) Value(PowerStagePoint point)
        {
            return _quantity switch {
                "Output voltage"=>(point.OutputVolts,"V"),
                "Load current"=>(point.LoadAmps,"A from output+ to output-"),
                "Load power"=>(point.LoadWatts,"W"),
                "Selected source EMF power"=>(point.SourceEmfWatts,"W exported"),
                "Selected source terminal export"=>(point.SourceTerminalWatts,"W exported"),
                "Phase A voltage"=>(point.PhaseAVolts,"V relative to 0"),
                "Phase B voltage"=>(point.PhaseBVolts,"V relative to 0"),
                "Maximum junction temperature"=>(point.MaximumJunctionKelvin,"K"),
                "Maximum IC pin current"=>(point.MaximumPowerPinAmps,"A magnitude"),
                "External capacitor energy"=>(point.ExternalCapacitorEnergy,"J"),
                "Magnetic energy"=>(point.ExternalInductorEnergy,"J"),
                "Actual node KCL residual"=>(point.MaximumNodeResidualAmps,"A"),
                "Actual whole terminal-power residual"=>(point.WholeTerminalResidualWatts,"W"),
                _=>throw new ArgumentException("Unknown actual stage trace.")
            };
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,26,38)),null,new Rect(RenderSize));
            if(_review==null)
            {
                Text(drawing,"Choose actual ports and accepted interval window; no synthetic trace is generated.",16,20,Brushes.LightGray);
                return;
            }
            if(ActualWidth<300||ActualHeight<220) return;
            var points=_review.Points;
            var values=points.Select(p=>Value(p).value).ToArray();
            double low=values.Min(),high=values.Max();
            double padding=high>low?(high-low)*.07:Math.Max(1e-18,Math.Abs(low)*.05);
            low-=padding;
            high+=padding;
            var area=new Rect(105,58,ActualWidth-135,ActualHeight-130);
            double start=points[0].Start,end=points[points.Count-1].End;
            double X(double time) => area.Left+area.Width*(time-start)/(end-start);
            double Y(double value) => area.Bottom-area.Height*(value-low)/(high-low);
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(48,61,81)),1);
            for(int tick=0;tick<=4;tick++)
            {
                double fraction=tick/4.0;
                double x=area.Left+fraction*area.Width,y=area.Bottom-fraction*area.Height;
                drawing.DrawLine(grid,new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawLine(grid,new Point(area.Left,y),new Point(area.Right,y));
                Text(drawing,(start+fraction*(end-start)).ToString("G5",CultureInfo.InvariantCulture),x-25,area.Bottom+9,Brushes.LightSlateGray);
                Text(drawing,(low+fraction*(high-low)).ToString("G5",CultureInfo.InvariantCulture),8,y-7,Brushes.LightSlateGray);
            }
            var geometry=new StreamGeometry();
            using(var context=geometry.Open())
            {
                context.BeginFigure(new Point(X(points[0].Start),Y(values[0])),false,false);
                for(int index=0;index<points.Count;index++)
                {
                    context.LineTo(new Point(X(points[index].Start),Y(values[index])),true,false);
                    context.LineTo(new Point(X(points[index].End),Y(values[index])),true,false);
                }
            }
            geometry.Freeze();
            drawing.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromRgb(81,204,159)),1.6),geometry);
            Text(drawing,_quantity+" ["+Value(points[0]).unit+"]",16,12,Brushes.White,14);
            Text(drawing,"Actual right-endpoint evidence held over each represented interval; no exact crossing is invented.",16,34,Brushes.LightSlateGray);
            Text(drawing,"Time [s]",area.Left+area.Width*.45,area.Bottom+31,Brushes.LightGray);
            if(_cursor.HasValue&&area.Contains(_cursor.Value))
            {
                double time=start+(end-start)*(_cursor.Value.X-area.Left)/area.Width;
                int lowIndex=0,highIndex=points.Count-1;
                while(lowIndex<highIndex)
                {
                    int middle=lowIndex+(highIndex-lowIndex)/2;
                    if(points[middle].End<time) lowIndex=middle+1;
                    else highIndex=middle;
                }
                var selected=points[lowIndex];
                double value=values[lowIndex];
                double x=X(selected.End),y=Y(value);
                drawing.DrawLine(new Pen(Brushes.Orange,1),new Point(x,area.Top),new Point(x,area.Bottom));
                drawing.DrawEllipse(Brushes.Orange,null,new Point(x,y),3,3);
                Text(drawing,"("+selected.Start.ToString("G8",CultureInfo.InvariantCulture)+", "+selected.End.ToString("G8",CultureInfo.InvariantCulture)+"] s → "+value.ToString("G10",CultureInfo.InvariantCulture)+" "+Value(selected).unit,16,ActualHeight-22,Brushes.Orange);
            }
        }
        private void Text(DrawingContext drawing,string value,double x,double y,Brush brush,double size=12)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text,new Point(x,y));
        }
    }
}
