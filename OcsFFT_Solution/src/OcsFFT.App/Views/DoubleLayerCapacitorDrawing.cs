using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DoubleLayerCapacitorDrawing : FrameworkElement
    {
        private DoubleLayerCapacitorGeometry _geometry;
        public DoubleLayerCapacitorGeometry Geometry
        {
            get { return _geometry; }
            set { _geometry=value; InvalidateVisual(); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17,26,38)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_geometry==null) { Text(dc,"Review retained double-layer construction before displaying cell inventory.",20,20,Brushes.White); return; }
            var model=_geometry.Model;
            Text(dc,model.CellCount==2?"Two matched cells in series · no exposed midpoint":"One double-layer cell · two opposing carbon/electrolyte interfaces",20,16,Brushes.White);
            double radius=Math.Min(ActualHeight*.18,ActualWidth/(model.CellCount==2?6:3));
            double y=ActualHeight*.28;
            for(int cell=0;cell<model.CellCount;cell++)
            {
                double x=ActualWidth*(model.CellCount==1?.5:cell==0?.28:.72);
                var centre=new Point(x,y);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(45,80,82)),new Pen(Brushes.SlateGray,1),centre,radius,radius);
                Spiral(dc,_geometry.PositiveSpiral,centre,radius/model.OutsideRadius,Brushes.Silver);
                Spiral(dc,_geometry.NegativeSpiral,centre,radius/model.OutsideRadius,Brushes.Coral);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(24,31,42)),null,centre,model["mandrelRadius"].Typ*radius/model.OutsideRadius,model["mandrelRadius"].Typ*radius/model.OutsideRadius);
                Text(dc,"Cell "+(cell+1)+": "+N(model.CellCapacitanceFarads)+" F",x-radius,y+radius+16,Brushes.LightGray);
            }
            if(model.CellCount==2)
            {
                dc.DrawLine(new Pen(Brushes.Goldenrod,2),new Point(ActualWidth*.28+radius,y),new Point(ActualWidth*.72-radius,y));
                Text(dc,"Internal series link; identical-cell assumption only",20,ActualHeight*.52,Brushes.Goldenrod);
            }
            double lower=ActualHeight*.61;
            Text(dc,"Per-cell interface capacitances: "+N(model.PositiveInterfaceFarads)+" F and "+N(model.NegativeInterfaceFarads)+" F IN SERIES",20,lower,Brushes.White);
            Text(dc,"Aggregate C "+N(model.CapacitanceFarads)+" F; ESR "+N(model.ResistanceOhms)+" ohm; internal leakage R "+N(model.LeakageOhms)+" ohm",20,lower+42,Brushes.LightGray);
            Text(dc,"Collectors are silver/coral; carbon coating and separator geometry use retained SI thicknesses. Display line width is enlarged for readability only.",20,lower+88,Brushes.LightGray);
            Text(dc,"Accessible microscopic carbon area is a supplied enhancement input, not a count of drawn turns/texture. No pore spectrum or electrochemical safety window is inferred.",20,lower+145,Brushes.LightGray);
        }
        private static void Spiral(DrawingContext dc,System.Collections.Generic.IReadOnlyList<WindingPoint> points,Point centre,double scale,Brush brush)
        {
            var path=new StreamGeometry();
            using(var stream=path.Open())
                for(int i=0;i<points.Count;i++)
                {
                    var p=new Point(centre.X+points[i].X*scale,centre.Y-points[i].Y*scale);
                    if(i==0) stream.BeginFigure(p,false,false); else stream.LineTo(p,true,false);
                }
            path.Freeze();
            dc.DrawGeometry(null,new Pen(brush,.8),path);
        }
        private void Text(DrawingContext dc,string text,double x,double y,Brush brush)
        {
            var f=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),13,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            f.MaxTextWidth=Math.Max(20,ActualWidth-x-20); dc.DrawText(f,new Point(x,y));
        }
        private static string N(double value) => value.ToString("G6",CultureInfo.InvariantCulture);
    }
}
