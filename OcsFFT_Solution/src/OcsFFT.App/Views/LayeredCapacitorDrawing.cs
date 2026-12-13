using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class LayeredCapacitorDrawing : FrameworkElement
    {
        private LayeredCapacitorGeometry _geometry;
        public LayeredCapacitorGeometry Geometry
        {
            get { return _geometry; }
            set { _geometry=value; InvalidateVisual(); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17,25,36)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_geometry==null) { Text(dc,"Review construction to display the retained layer inventory.",20,20,Brushes.White); return; }
            var model=_geometry.Model;
            double width=Math.Max(50,ActualWidth-110),height=Math.Max(40,ActualHeight*.43);
            double scale=Math.Min(width/(2*_geometry.HalfLength),height/model.StackThickness);
            double left=55,top=75;
            double trueWidth=2*_geometry.HalfLength*scale;
            double trueHeight=model.StackThickness*scale;
            Text(dc,model.IsDisc?"Disc diametral section · one gap, two full-perimeter collectors":"Parallel-gap section · opposite-edge alternating electrode collectors",20,14,Brushes.White);
            Text(dc,"True SI section aspect ratio; thin lines may have a visible screen minimum.",20,42,Brushes.LightGray);
            var dielectric=new SolidColorBrush(Color.FromRgb(183,138,66));
            foreach(var layer in _geometry.Layers)
            {
                double y=top+(layer.Low+model.StackThickness*.5)*scale;
                double h=layer.Thickness*scale;
                Brush brush=layer.IsElectrode?(layer.FirstTerminal?Brushes.Silver:Brushes.Coral):dielectric;
                if(layer.IsElectrode)
                {
                    dc.DrawLine(new Pen(brush,Math.Max(.7,h)),new Point(left,y+h*.5),new Point(left+trueWidth,y+h*.5));
                    double x=layer.FirstTerminal?left-12:left+trueWidth+12;
                    dc.DrawLine(new Pen(brush,.8),new Point(layer.FirstTerminal?left:left+trueWidth,y+h*.5),new Point(x,y+h*.5));
                }
                else dc.DrawRectangle(brush,null,new Rect(left,y,trueWidth,Math.Max(.1,h)));
            }
            dc.DrawLine(new Pen(Brushes.Silver,2),new Point(left-12,top),new Point(left-12,top+trueHeight));
            dc.DrawLine(new Pen(Brushes.Coral,2),new Point(left+trueWidth+12,top),new Point(left+trueWidth+12,top+trueHeight));
            double lower=Math.Max(top+trueHeight+30,ActualHeight*.57);
            Text(dc,model.Gaps+" parallel gaps; "+(model.Gaps+1)+" electrodes; active area per gap "+N(model.ActiveArea)+" m²",20,lower,Brushes.White);
            Text(dc,"Stack "+N(model.StackThickness*1000)+" mm; C0 "+N(model.CapacitanceFarads)+" F; ESR "+N(model.ResistanceOhms)+" ohm",20,lower+30,Brushes.LightGray);
            Text(dc,"An internal voltage appears across EACH gap; total voltage is not divided by the layer count.",20,lower+64,Brushes.LightGray);
            Text(dc,model.IsDisc?"Face electrode rings are ideal full-perimeter collectors. Radial sheet current spreads toward each ring; point-lead spreading is not extracted.":"Outer electrodes carry I/N; interior electrodes collect two neighboring gaps and carry 2I/N. These weights enter sheet I²R, not the stored area.",20,lower+106,Brushes.LightGray);
            Text(dc,"The section is schematic: screen collector offsets are enlarged for readability. Scene dimensions and solver area use the retained SI inventory.",20,lower+166,Brushes.LightGray);
        }
        private void Text(DrawingContext dc,string text,double x,double y,Brush brush)
        {
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),13,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            formatted.MaxTextWidth=Math.Max(20,ActualWidth-x-20);
            dc.DrawText(formatted,new Point(x,y));
        }
        private static string N(double value) => value.ToString("G6",CultureInfo.InvariantCulture);
    }
}
