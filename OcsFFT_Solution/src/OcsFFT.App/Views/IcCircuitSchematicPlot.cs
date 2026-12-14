using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class IcCircuitSchematicPlot : FrameworkElement
    {
        private IcCircuitGraph _graph;
        public void Set(IcCircuitGraph graph)
        {
            _graph=graph??throw new ArgumentNullException(nameof(graph));
            Height=Math.Max(220,100+Math.Ceiling(graph.Elements.Count/2.0)*92);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(Brushes.WhiteSmoke,null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_graph==null||ActualWidth<300) return;
            Text(dc,_graph.Component+" / "+_graph.Function+" / used interval word "+_graph.IntervalWord,15,12,14,Brushes.DarkSlateGray);
            Text(dc,"Matching pin labels are the same node; tiles are actual declared branches, not transistor layout.",15,35,11,Brushes.SlateGray);
            int columns=ActualWidth>=700?2:1;
            double width=ActualWidth/columns;
            var pen=new Pen(Brushes.SlateGray,1.5);
            for(int index=0;index<_graph.Elements.Count;index++)
            {
                var element=_graph.Elements[index];
                double x=12+(index%columns)*width,y=70+(index/columns)*92;
                var bounds=new Rect(x,y,width-24,82);
                dc.DrawRoundedRectangle(Brushes.White,new Pen(Brushes.LightGray,1),bounds,4,4);
                Text(dc,element.Id+" / "+element.Kind,x+8,y+4,11,Brushes.DarkCyan);
                double center=x+(width-24)*.5,axis=y+39;
                Text(dc,element.From,x+8,y+25,11,Brushes.Black);
                Text(dc,element.To,x+width-85,y+25,11,Brushes.Black);
                dc.DrawLine(pen,new Point(x+68,axis),new Point(center-25,axis));
                dc.DrawLine(pen,new Point(center+25,axis),new Point(x+width-93,axis));
                if(element.Kind==IcCircuitElementKind.Capacitor)
                {
                    dc.DrawLine(pen,new Point(center-25,axis),new Point(center-4,axis));
                    dc.DrawLine(pen,new Point(center+4,axis),new Point(center+25,axis));
                    dc.DrawLine(pen,new Point(center-4,axis-10),new Point(center-4,axis+10));
                    dc.DrawLine(pen,new Point(center+4,axis-10),new Point(center+4,axis+10));
                }
                else if(element.Kind==IcCircuitElementKind.Resistor) dc.DrawRectangle(Brushes.Beige,pen,new Rect(center-25,axis-7,50,14));
                else
                {
                    dc.DrawEllipse(Brushes.Lavender,pen,new Point(center,axis),18,18);
                    dc.DrawLine(pen,new Point(center-25,axis),new Point(center-18,axis));
                    dc.DrawLine(pen,new Point(center+18,axis),new Point(center+25,axis));
                    dc.DrawLine(pen,new Point(center-8,axis),new Point(center+8,axis));
                    dc.DrawLine(pen,new Point(center+8,axis),new Point(center+3,axis-4));
                    dc.DrawLine(pen,new Point(center+8,axis),new Point(center+3,axis+4));
                }
                string number(double value) => value.ToString("G4",CultureInfo.InvariantCulture);
                string unit=element.Kind==IcCircuitElementKind.Resistor?"ohm":element.Kind==IcCircuitElementKind.Capacitor?"F":"A";
                Text(dc,number(element.Coefficient)+" "+unit+" | "+number(element.Volts)+" V | "+number(element.Amps)+" A",x+8,y+62,10,Brushes.DarkSlateGray);
            }
        }
        private void Text(DrawingContext dc,string text,double x,double y,double size,Brush brush)
        {
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(formatted,new Point(x,y));
        }
    }
}
