using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class OxideCapacitorDrawing : FrameworkElement
    {
        private OxideCapacitorGeometry _geometry;
        public OxideCapacitorGeometry Geometry
        {
            get { return _geometry; }
            set { _geometry=value; InvalidateVisual(); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17,25,36)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_geometry==null) { Text(dc,"Review effective oxide construction before inspecting its retained inventory.",20,20,Brushes.White); return; }
            var model=_geometry.Model;
            Text(dc,model.IsPellet?"Porous tantalum pellet · effective homogenized surface":"Oxide-coated wound aluminium anode · two independent foil paths",20,16,Brushes.White);
            var centre=new Point(ActualWidth*.5,ActualHeight*.31);
            double size=Math.Min(ActualWidth*.3,ActualHeight*.2);
            if(model.IsPellet)
            {
                var rect=new Rect(centre.X-size,centre.Y-size*.65,2*size,size*1.3);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(124,129,139)),new Pen(Brushes.Silver,1),rect);
                for(int row=0;row<5;row++)
                    for(int col=0;col<9;col++)
                    {
                        var p=new Point(rect.X+(col+.5)*rect.Width/9,rect.Y+(row+.5)*rect.Height/5);
                        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(49,87,105)),new Pen(Brushes.Goldenrod,1),p,size*.035,size*.035);
                    }
                Text(dc,"Pore markers are illustrative: their count/radius does NOT determine the electrical surface density.",20,ActualHeight*.57,Brushes.LightGray);
            }
            else
            {
                double scale=size/model.OutsideRadius;
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(96,113,111)),null,centre,size,size);
                Spiral(dc,_geometry.AnodeSpiral,centre,scale,Brushes.Silver);
                Spiral(dc,_geometry.ReturnSpiral,centre,scale,Brushes.Coral);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(28,35,43)),null,centre,model["mandrelRadius"].Typ*scale,model["mandrelRadius"].Typ*scale);
                Text(dc,"Silver: oxide-coated anode; coral: return collector; background: conducting separator. Lines have a screen visibility minimum only.",20,ActualHeight*.57,Brushes.LightGray);
            }
            double y=ActualHeight*.69;
            Text(dc,"Effective area "+N(model.ActiveArea)+" m²; oxide thickness "+N(model["oxideThickness"].Typ)+" m",20,y,Brushes.White);
            Text(dc,"C "+N(model.CapacitanceFarads)+" F; ESR "+N(model.ResistanceOhms)+" ohm; internal leakage R "+N(model.LeakageOhms)+" ohm",20,y+36,Brushes.LightGray);
            Text(dc,"Surface enhancement/density and effective transport parameters remain explicit inputs, not geometry extracted from this illustration.",20,y+80,Brushes.LightGray);
            Text(dc,"Polarity: terminal 1 positive. Reverse mathematical rows do not establish reverse operation, formation, breakdown or safe voltage.",20,y+130,Brushes.LightGray);
        }
        private static void Spiral(DrawingContext dc,System.Collections.Generic.IReadOnlyList<WindingPoint> points,Point centre,double scale,Brush brush)
        {
            var stream=new StreamGeometry();
            using(var path=stream.Open())
                for(int i=0;i<points.Count;i++)
                {
                    var p=new Point(centre.X+points[i].X*scale,centre.Y-points[i].Y*scale);
                    if(i==0) path.BeginFigure(p,false,false); else path.LineTo(p,true,false);
                }
            stream.Freeze();
            dc.DrawGeometry(null,new Pen(brush,.8),stream);
        }
        private void Text(DrawingContext dc,string text,double x,double y,Brush brush)
        {
            var f=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),13,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            f.MaxTextWidth=Math.Max(20,ActualWidth-x-20);
            dc.DrawText(f,new Point(x,y));
        }
        private static string N(double value) => value.ToString("G6",CultureInfo.InvariantCulture);
    }
}
