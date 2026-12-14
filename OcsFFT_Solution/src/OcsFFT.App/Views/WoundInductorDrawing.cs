using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class WoundInductorDrawing : FrameworkElement
    {
        private WoundInductorGeometry _geometry;
        public WoundInductorGeometry Geometry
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
                Text(dc,"Review physical settings to draw the actual turn inventory.",24,28,Brushes.White);
                return;
            }
            var f=_geometry.Footprint;
            double scale=Math.Min(ActualWidth*.65/(f.BodyLengthM+f.BodyWidthM*.6),ActualHeight*.48/(f.BodyHeightM+f.BodyWidthM*.35));
            var origin=new Point(ActualWidth*.5,ActualHeight*.41);
            Func<WindingPoint,Point> project=p=>new Point(origin.X+(p.X-.6*p.Y)*scale,origin.Y+(.35*p.Y-p.Z)*scale);
            var model=_geometry.Model;
            var corePen=new Pen(Brushes.SlateGray,2);
            if(model.IsToroid)
            {
                foreach(double z in new[] {-model["coreHeight"].Typ*.5,model["coreHeight"].Typ*.5})
                    foreach(string radiusKey in new[] {"coreInnerRadius","coreOuterRadius"})
                    {
                        var ring=new List<WindingPoint>();
                        for(int i=0;i<=96;i++)
                        {
                            double angle=2*Math.PI*i/96;
                            double radius=model[radiusKey].Typ;
                            ring.Add(new WindingPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),z));
                        }
                        DrawPath(dc,project,ring,corePen);
                    }
            }
            else if(model.Law==WoundInductorKind.EffectiveRod&&!model.IsVertical)
            {
                double radius=model["coreOuterRadius"].Typ;
                foreach(double x in new[] {-f.BodyLengthM*.5,f.BodyLengthM*.5})
                {
                    var end=new List<WindingPoint>();
                    for(int i=0;i<=64;i++)
                    {
                        double angle=2*Math.PI*i/64;
                        end.Add(new WindingPoint(x,radius*Math.Cos(angle),radius*Math.Sin(angle)));
                    }
                    DrawPath(dc,project,end,corePen);
                }
                foreach(double z in new[] {-radius,radius})
                    dc.DrawLine(corePen,project(new WindingPoint(-f.BodyLengthM*.5,0,z)),project(new WindingPoint(f.BodyLengthM*.5,0,z)));
            }
            if(model.IsVertical)
            {
                double radius=model["coreOuterRadius"].Typ;
                foreach(double z in new[] {-model["windingLength"].Typ*.5-2*model["insulatedDiameter"].Typ,model["windingLength"].Typ*.5+2*model["insulatedDiameter"].Typ})
                {
                    var end=new List<WindingPoint>();
                    for(int i=0;i<=64;i++)
                    {
                        double angle=2*Math.PI*i/64;
                        end.Add(new WindingPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),z));
                    }
                    DrawPath(dc,project,end,corePen);
                }
                foreach(int sign in new[] {-1,1})
                    dc.DrawLine(corePen,project(new WindingPoint(sign*radius,0,-f.BodyHeightM*.5)),project(new WindingPoint(sign*radius,0,f.BodyHeightM*.5)));
            }
            double wireWidth=Math.Max(.65,model["insulatedDiameter"].Typ*scale);
            DrawPath(dc,project,_geometry.Winding,new Pen(new SolidColorBrush(Color.FromRgb(221,148,79)),wireWidth));
            var leadPen=new Pen(Brushes.PaleGoldenrod,Math.Max(1,wireWidth));
            DrawPath(dc,project,_geometry.FirstTermination,leadPen);
            DrawPath(dc,project,_geometry.SecondTermination,leadPen);
            var first=project(_geometry.FirstTermination[_geometry.FirstTermination.Count-1]);
            var second=project(_geometry.SecondTermination[_geometry.SecondTermination.Count-1]);
            dc.DrawEllipse(Brushes.Gold,null,first,3,3);
            dc.DrawEllipse(Brushes.Gold,null,second,3,3);
            Text(dc,"Package-relative isometric preview · not a solved field",24,20,Brushes.White);
            double y=ActualHeight*.72;
            Text(dc,model.Turns+" complete turns; single layer; actual bare/enamel dimensions retained",24,y,Brushes.White);
            Text(dc,"Derived low-current L: "+N(model.InductanceHenries())+" H",24,y+27,Brushes.LightGray);
            Text(dc,"Reference DCR: "+N(model.ResistanceOhms())+" ohm at 25 C",24,y+54,Brushes.LightGray);
            Text(dc,"Internal conductor reserve: "+N(_geometry.InternalReserveLength)+" m",24,y+81,Brushes.LightGray);
            Text(dc,"Wire display has a minimum screen width for legibility; no physical rescaling.",24,y+119,Brushes.LightGray);
            Text(dc,"External breadboard lead/contact resistance is not extracted.",24,y+145,Brushes.LightGray);
        }
        private static void DrawPath(DrawingContext dc,Func<WindingPoint,Point> project,IReadOnlyList<WindingPoint> path,Pen pen)
        {
            if(path.Count<2) return;
            var shape=new StreamGeometry();
            using(var context=shape.Open())
            {
                context.BeginFigure(project(path[0]),false,false);
                for(int i=1;i<path.Count;i++) context.LineTo(project(path[i]),true,false);
            }
            shape.Freeze();
            dc.DrawGeometry(null,pen,shape);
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
