using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalConstitutivePlot : FrameworkElement
    {
        private PhysicalConstitutiveSweep _curve;
        private string _ordinate="storage";
        private double? _cursor;
        public Action<string> CursorReadout { get; set; }
        public PhysicalConstitutivePlot()
        {
            MinHeight=220;
            ClipToBounds=true;
            MouseMove+=MoveCursor;
            MouseLeave+=(s,e)=> { _cursor=null; InvalidateVisual(); };
        }
        public void Set(PhysicalConstitutiveSweep curve,string ordinate)
        {
            if(curve==null) throw new ArgumentNullException(nameof(curve));
            if(ordinate!="storage"&&ordinate!="differential"&&ordinate!="energy"&&ordinate!="headroom") throw new ArgumentException("Actual named curve ordinate required.");
            _curve=curve;
            _ordinate=ordinate;
            _cursor=null;
            InvalidateVisual();
        }
        private double Value(PhysicalConstitutivePoint point)
        {
            return _ordinate switch {
                "storage"=>point.Storage,
                "differential"=>point.Differential,
                "energy"=>point.Energy,
                "headroom"=>point.Headroom,
                _=>throw new InvalidOperationException("Unknown retained ordinate.")
            };
        }
        private Rect Plot => new Rect(82,42,Math.Max(1,ActualWidth-110),Math.Max(1,ActualHeight-104));
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,27,39)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_curve==null)
            {
                Text(dc,"Choose an actual retained nonlinear or thermal branch.",new Point(16,20),Brushes.LightGray);
                return;
            }
            var rect=Plot;
            double x0=_curve.Points[0].State,x1=_curve.Points.Last().State;
            double y0=_curve.Points.Min(Value),y1=_curve.Points.Max(Value);
            if(y0==y1)
            {
                double pad=Math.Max(Math.Abs(y0)*.05,1e-15);
                y0-=pad;
                y1+=pad;
            }
            Point P(double x,double y) => new Point(rect.Left+(x-x0)/(x1-x0)*rect.Width,rect.Bottom-(y-y0)/(y1-y0)*rect.Height);
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(49,65,85)),1);
            for(int i=0;i<=4;i++)
            {
                double fraction=i/4.0;
                double x=rect.Left+fraction*rect.Width,y=rect.Bottom-fraction*rect.Height;
                dc.DrawLine(grid,new Point(x,rect.Top),new Point(x,rect.Bottom));
                dc.DrawLine(grid,new Point(rect.Left,y),new Point(rect.Right,y));
                Text(dc,N(x0+fraction*(x1-x0)),new Point(x-20,rect.Bottom+8),Brushes.LightGray);
                Text(dc,N(y0+fraction*(y1-y0)),new Point(3,y-8),Brushes.LightGray);
            }
            var path=new StreamGeometry();
            using(var context=path.Open())
            {
                context.BeginFigure(P(_curve.Points[0].State,Value(_curve.Points[0])),false,false);
                foreach(var point in _curve.Points.Skip(1)) context.LineTo(P(point.State,Value(point)),true,false);
            }
            path.Freeze();
            dc.DrawGeometry(null,new Pen(Brushes.Turquoise,2),path);
            Text(dc,_curve.Title,new Point(rect.Left,10),Brushes.White);
            Text(dc,"state / "+_curve.StateUnit,new Point(rect.Left,rect.Bottom+30),Brushes.LightGray);
            Text(dc,_ordinate+" / "+Unit(),new Point(rect.Right-170,10),Brushes.Turquoise);
            if(_cursor.HasValue)
            {
                double state=x0+_cursor.Value*(x1-x0);
                double value=_curve.Interpolate(state,_ordinate);
                var point=P(state,value);
                dc.DrawLine(new Pen(Brushes.Goldenrod,1),new Point(point.X,rect.Top),new Point(point.X,rect.Bottom));
                dc.DrawEllipse(Brushes.Goldenrod,null,point,4,4);
            }
        }
        private string Unit() => _ordinate=="storage"?_curve.StorageUnit:_ordinate=="differential"?_curve.DifferentialUnit:_ordinate=="energy"?"J":_curve.StateUnit;
        private void MoveCursor(object sender,MouseEventArgs args)
        {
            if(_curve==null) return;
            double fraction=(args.GetPosition(this).X-Plot.Left)/Plot.Width;
            if(fraction<0||fraction>1) return;
            _cursor=fraction;
            double state=_curve.Points[0].State+fraction*(_curve.Points.Last().State-_curve.Points[0].State);
            CursorReadout?.Invoke("Displayed-curve interpolation only: "+N(state)+" "+_curve.StateUnit+" → "+N(_curve.Interpolate(state,_ordinate))+" "+Unit()+". The solve uses the analytic law.");
            InvalidateVisual();
        }
        private void Text(DrawingContext dc,string text,Point point,Brush brush)
        {
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),11,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(formatted,point);
        }
        private static string N(double value) => value.ToString("G5",CultureInfo.InvariantCulture);
    }
}
