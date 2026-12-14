using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PowerStageNodePanel : FrameworkElement
    {
        private PhysicalAssemblyRun _run;
        private int _index;
        private string _hovered;
        private readonly Dictionary<string,Rect> _hit=new Dictionary<string,Rect>(StringComparer.Ordinal);
        private static readonly Brush BackgroundBrush=new SolidColorBrush(Color.FromRgb(18,26,37));
        public PowerStageNodePanel()
        {
            MinHeight=320;
            ClipToBounds=true;
            MouseMove+=(sender,args)=>
            {
                var point=args.GetPosition(this);
                string id=_hit.FirstOrDefault(p=>p.Value.Contains(point)).Key;
                if(id!=_hovered) {_hovered=id;InvalidateVisual();}
            };
            MouseLeave+=(sender,args)=> {_hovered=null;InvalidateVisual();};
        }
        public void Set(PhysicalAssemblyRun run,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual accepted graph endpoint required.");
            _run=run;
            _index=index;
            _hovered=null;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            _hit.Clear();
            drawing.DrawRectangle(BackgroundBrush,null,new Rect(RenderSize));
            if(_run==null||ActualWidth<350||ActualHeight<260) return;
            var document=_run.Document;
            var sample=_run.Samples[_index];
            var parts=document.Components;
            double minX=parts.Min(p=>p.Pose.X-p.Span*.5),maxX=parts.Max(p=>p.Pose.X+p.Span*.5);
            double minY=parts.Min(p=>p.Pose.Y-p.Span*.5),maxY=parts.Max(p=>p.Pose.Y+p.Span*.5);
            var area=new Rect(65,85,ActualWidth-130,ActualHeight-180);
            double scale=Math.Min(area.Width/Math.Max(1e-6,maxX-minX),area.Height/Math.Max(1e-6,maxY-minY));
            Point Place(double x,double y) => new Point(area.Left+(x-minX)*scale,area.Bottom-(y-minY)*scale);
            var nets=new Dictionary<string,List<(AssemblyComponent part,string pin,Point point)>>(StringComparer.Ordinal);
            foreach(var part in parts)
                foreach(string pin in part.PinIds)
                {
                    var local=part.LocalEnd(pin);
                    var world=part.Pose.Apply(local.X,local.Y,local.Z);
                    string node=part.Node(pin);
                    if(!nets.TryGetValue(node,out var pins)) nets.Add(node,pins=new List<(AssemblyComponent,string,Point)>());
                    pins.Add((part,pin,Place(world.X,world.Y)));
                }
            double maximum=sample.NodeVolts.Values.Select(Math.Abs).DefaultIfEmpty(1).Max();
            maximum=Math.Max(maximum,1e-9);
            foreach(var net in nets)
            {
                double volts=sample.NodeVolts[net.Key];
                double normalized=Math.Clamp(volts/maximum,-1,1);
                var color=normalized>=0?Color.FromRgb((byte)(100+140*normalized),140,(byte)(160-70*normalized))
                    :Color.FromRgb(90,(byte)(140+30*normalized),(byte)(160-85*normalized));
                var brush=new SolidColorBrush(color);
                var pen=new Pen(brush,net.Key=="0"?1:1.6);
                var junction=new Point(net.Value.Average(p=>p.point.X),net.Value.Average(p=>p.point.Y));
                foreach(var pin in net.Value)
                {
                    drawing.DrawLine(pen,pin.point,junction);
                    drawing.DrawEllipse(brush,null,pin.point,2.5,2.5);
                }
                drawing.DrawEllipse(brush,null,junction,3,3);
                Text(drawing,net.Key+"  "+volts.ToString("G5",CultureInfo.InvariantCulture)+" V",junction.X+4,junction.Y+3,brush,10);
            }
            foreach(var part in parts)
            {
                var center=Place(part.Pose.X,part.Pose.Y);
                double width=Math.Clamp(part.Length*scale,38,90),height=Math.Clamp(part.Width*scale,22,45);
                var rectangle=new Rect(center.X-width*.5,center.Y-height*.5,width,height);
                double heat=0;
                if(sample.HasIntervalReceipt)
                {
                    if(part.Primitive==AssemblyPrimitive.Resistor||part.Primitive==AssemblyPrimitive.Inductor||part.Primitive==AssemblyPrimitive.VoltageDriver)
                        heat=sample.Observation(part.Id,"joule");
                    if(part.Analog?.GeneralIc!=null) heat=sample.Observation(part.Id,"general-ic.heat");
                    if(part.Analog?.Transformer!=null) heat=sample.Observation(part.Id,"copper-power")+sample.Observation(part.Id,"core-shunt-power");
                }
                double hot=Math.Clamp(Math.Log10(1+Math.Max(0,heat)),0,2)/2;
                var body=new SolidColorBrush(Color.FromRgb((byte)(41+140*hot),(byte)(61+20*hot),85));
                drawing.DrawRoundedRectangle(body,new Pen(part.Id==_hovered?Brushes.White:Brushes.SlateGray,1),rectangle,3,3);
                Text(drawing,part.Id,rectangle.Left+3,rectangle.Top+3,Brushes.White,10);
                _hit[part.Id]=rectangle;
            }
            Text(drawing,"Actual node incidence / retained XY placement / "+sample.Seconds.ToString("G9",CultureInfo.InvariantCulture)+" s",14,12,Brushes.White,14);
            Text(drawing,"Net color = signed actual voltage, scale ±"+maximum.ToString("G6",CultureInfo.InvariantCulture)+" V. Body tint = actual dissipative power, NOT temperature.",14,37,Brushes.LightSlateGray);
            Text(drawing,"Only labelled nodes and pin endpoint dots join electrically. Crossed fanout lines do not imply extra junctions; this is not routed PCB geometry.",14,57,Brushes.LightSlateGray);
            if(_hovered!=null)
            {
                var part=parts.Single(p=>p.Id==_hovered);
                string pins=string.Join("; ",part.PinIds.Select(pin=>pin+"→"+part.Node(pin)));
                Text(drawing,part.Id+" | "+pins,14,ActualHeight-58,Brushes.White,11);
                if(sample.HasIntervalReceipt)
                {
                    double power=part.PinIds.Sum(pin=>sample.NodeVolts[part.Node(pin)]*sample.TerminalCurrents[part.Id+":"+pin]);
                    Text(drawing,"Actual signed all-pin terminal power = "+power.ToString("G10",CultureInfo.InvariantCulture)+" W (not automatically heat).",14,ActualHeight-36,Brushes.Orange);
                }
                else Text(drawing,"Initialization has explicit potentials but no fabricated current/power receipt.",14,ActualHeight-36,Brushes.LightGray);
            }
        }
        private void Text(DrawingContext drawing,string value,double x,double y,Brush brush,double size=12)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text,new Point(x,y));
        }
    }
}
