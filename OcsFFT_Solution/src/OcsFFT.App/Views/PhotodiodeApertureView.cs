using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhotodiodeApertureView : FrameworkElement
    {
        private PhotodiodeIlluminationModel _model;
        public PartFootprint Footprint { get; set; }
        public PhotodiodeIlluminationModel Model
        {
            get { return _model; }
            set { _model=value; InvalidateVisual(); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17,24,35)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_model==null||Footprint==null)
            {
                Label(dc,"Review settings to see the physical aperture.",24,28,Brushes.White);
                return;
            }
            double scale=Math.Min(ActualWidth*.7/Footprint.BodyLengthM,ActualHeight*.38/Footprint.BodyWidthM);
            double cx=ActualWidth*.5;
            double cy=ActualHeight*.36;
            double width=Footprint.BodyLengthM*scale;
            double height=Footprint.BodyWidthM*scale;
            var outline=new Pen(Brushes.SlateGray,2);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(42,51,65)),outline,new Rect(cx-width/2,cy-height/2,width,height),8,8);
            double radius=_model.ApertureRadiusMetres*scale;
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(104,61,68)),new Pen(Brushes.LightGray,1.5),new Point(cx,cy),radius,radius);
            double angle=_model.AzimuthAngle.Typ;
            double projection=Math.Sin(_model.IncidenceAngle.Typ);
            double dx=Math.Cos(angle)*projection;
            double dy=Math.Sin(angle)*projection;
            var beamPen=new Pen(_model.TotalPhotocurrent()>0?Brushes.Gold:Brushes.DimGray,2);
            for(int i=-1;i<=1;i++)
            {
                double ox=-Math.Sin(angle)*radius*.5*i;
                double oy=Math.Cos(angle)*radius*.5*i;
                var end=new Point(cx+ox,cy+oy);
                var start=new Point(end.X+dx*width*.7,end.Y+dy*width*.7);
                if(Math.Abs(dx)+Math.Abs(dy)<1e-9)
                {
                    dc.DrawEllipse(null,beamPen,end,4,4);
                    dc.DrawEllipse(beamPen.Brush,null,end,1,1);
                }
                else Arrow(dc,beamPen,start,end);
            }
            double textY=cy+height*.5+32;
            Label(dc,"Top view · dimensions follow the declared package",24,20,Brushes.White);
            Label(dc,"Active diameter: "+(2*_model.ApertureRadiusMetres*1000).ToString("G5",CultureInfo.InvariantCulture)+" mm",24,textY,Brushes.White);
            Label(dc,"Beam angle: "+(_model.IncidenceAngle.Typ*180/Math.PI).ToString("G5",CultureInfo.InvariantCulture)+" deg from front normal",24,textY+28,Brushes.LightGray);
            Label(dc,"Front projection: "+_model.FrontProjection.ToString("G5",CultureInfo.InvariantCulture),24,textY+56,Brushes.LightGray);
            Label(dc,"Collected current: "+_model.TotalPhotocurrent().ToString("G6",CultureInfo.InvariantCulture)+" A",24,textY+84,Brushes.Gold);
            Label(dc,"Direction marks are explanatory, not photon trajectories.",24,textY+124,Brushes.LightGray);
            Label(dc,"Dark markings do not imply accepted simulation current.",24,textY+150,Brushes.LightGray);
            if(_model.IncidenceAngle.Typ>=Math.PI/2)
                Label(dc,"Back-face illumination: front collection is explicitly zero.",24,textY+184,Brushes.Orange);
        }
        private static void Arrow(DrawingContext dc,Pen pen,Point start,Point end)
        {
            dc.DrawLine(pen,start,end);
            Vector direction=start-end;
            if(direction.Length<1) return;
            direction.Normalize();
            var normal=new Vector(-direction.Y,direction.X);
            dc.DrawLine(pen,end,end+direction*9+normal*4);
            dc.DrawLine(pen,end,end+direction*9-normal*4);
        }
        private void Label(DrawingContext dc,string text,double x,double y,Brush brush)
        {
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),13,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            formatted.MaxTextWidth=Math.Max(20,ActualWidth-x-20);
            dc.DrawText(formatted,new Point(x,y));
        }
    }
}
