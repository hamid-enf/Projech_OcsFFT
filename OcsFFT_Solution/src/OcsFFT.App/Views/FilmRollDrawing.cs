using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class FilmRollDrawing : FrameworkElement
    {
        private FilmRollGeometry _geometry;
        public FilmRollGeometry Geometry
        {
            get { return _geometry; }
            set { _geometry=value; InvalidateVisual(); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,26,37)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_geometry==null)
            {
                Text(dc,"Review the physical roll to inspect all foil turns and interfaces.",24,28,Brushes.White);
                return;
            }
            var model=_geometry.Model;
            double radius=Math.Min(ActualWidth*.34,ActualHeight*.28);
            var centre=new Point(ActualWidth*.5,ActualHeight*.34);
            double scale=radius/model.OuterRadius;
            var foilA=Brushes.Silver;
            var foilB=new SolidColorBrush(Color.FromRgb(235,158,87));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(91,71,46)),null,centre,radius,radius);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(34,40,48)),new Pen(Brushes.SlateGray,1),centre,
                model["mandrelRadius"].Typ*scale,model["mandrelRadius"].Typ*scale);
            Spiral(dc,_geometry.FirstFoil,centre,scale,foilA);
            Spiral(dc,_geometry.SecondFoil,centre,scale,foilB);
            Text(dc,"End-face cross section · "+model.Turns+" complete turns per foil",24,18,Brushes.White);
            Text(dc,"A: silver     B: copper tint     film: amber     mandrel: dark",24,45,Brushes.LightGray);
            double y=ActualHeight*.68;
            Text(dc,"One enlarged repeat · film and metal widths retain their relative ratio",24,y,Brushes.White);
            double x=32,total=Math.Max(100,ActualWidth-64);
            double t=model["foilThickness"].Typ,d=model["filmThickness"].Typ;
            double[] widths={t,d,t,d};
            Brush[] brushes={foilA,new SolidColorBrush(Color.FromRgb(194,147,67)),foilB,new SolidColorBrush(Color.FromRgb(194,147,67))};
            string[] labels={"A foil","film","B foil","film"};
            for(int i=0;i<widths.Length;i++)
            {
                double width=total*widths[i]/model.Pitch;
                dc.DrawRectangle(brushes[i],new Pen(Brushes.Black,.5),new Rect(x,y+34,width,40));
                if(width>35) Text(dc,labels[i],x+3,y+44,Brushes.Black);
                x+=width;
            }
            Text(dc,"Outside diameter "+N(2*model.OuterRadius*1000)+" mm; active width "+N(_geometry.Width*1000)+" mm",24,y+91,Brushes.White);
            Text(dc,"C "+N(model.CapacitanceFarads())+" F; ESR "+N(model.ResistanceOhms())+" ohm",24,y+118,Brushes.LightGray);
            Text(dc,"Foil lines have a minimum screen width for visibility; electrical thickness is not inflated.",24,y+150,Brushes.LightGray);
        }
        private static void Spiral(DrawingContext dc,IReadOnlyList<FilmRollSection> sections,Point centre,double scale,Brush brush)
        {
            var geometry=new StreamGeometry();
            using(var context=geometry.Open())
            {
                for(int i=0;i<sections.Count;i++)
                {
                    var s=sections[i];
                    double radius=.5*(s.InnerRadius+s.OuterRadius)*scale;
                    var p=new Point(centre.X+radius*Math.Cos(s.Angle),centre.Y-radius*Math.Sin(s.Angle));
                    if(i==0) context.BeginFigure(p,false,false); else context.LineTo(p,true,false);
                }
            }
            geometry.Freeze();
            double width=(sections[0].OuterRadius-sections[0].InnerRadius)*scale;
            dc.DrawGeometry(null,new Pen(brush,Math.Max(.6,width)),geometry);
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
