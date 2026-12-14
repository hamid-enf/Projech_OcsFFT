using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalJunctionPlot : FrameworkElement
    {
        private PhysicalJunctionCharacterization _curve;
        private bool _conductance;
        public void Set(PhysicalJunctionCharacterization curve,bool conductance)
        {
            _curve=curve??throw new ArgumentNullException(nameof(curve));
            _conductance=conductance;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(19,29,42)),null,new Rect(0,0,ActualWidth,ActualHeight));
            if(_curve==null) return;
            double Y(PhysicalJunctionPoint point) => _conductance?point.Conductance:point.Current;
            double low=_curve.Points.Min(Y),high=_curve.Points.Max(Y);
            double pad=high==low?Math.Max(Math.Abs(low)*.05,1e-15):(high-low)*.05;
            low-=pad;
            high+=pad;
            var rect=new Rect(88,45,Math.Max(1,ActualWidth-120),Math.Max(1,ActualHeight-100));
            Point P(PhysicalJunctionPoint point) => new Point(rect.Left+(point.TerminalVoltage-_curve.MinimumVoltage)/(_curve.MaximumVoltage-_curve.MinimumVoltage)*rect.Width,rect.Bottom-(Y(point)-low)/(high-low)*rect.Height);
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(52,65,82)),1);
            for(int i=0;i<=4;i++)
            {
                double fraction=i/4.0;
                double x=rect.Left+fraction*rect.Width,y=rect.Bottom-fraction*rect.Height;
                dc.DrawLine(grid,new Point(x,rect.Top),new Point(x,rect.Bottom));
                dc.DrawLine(grid,new Point(rect.Left,y),new Point(rect.Right,y));
                Text(dc,N(_curve.MinimumVoltage+fraction*(_curve.MaximumVoltage-_curve.MinimumVoltage)),new Point(x-18,rect.Bottom+8));
                Text(dc,N(low+fraction*(high-low)),new Point(3,y-8));
            }
            for(int index=1;index<_curve.Points.Count;index++)
            {
                var a=_curve.Points[index-1];
                var b=_curve.Points[index];
                var color=a.NumericalContinuation||b.NumericalContinuation?Brushes.Goldenrod:Brushes.Turquoise;
                dc.DrawLine(new Pen(color,2),P(a),P(b));
            }
            Text(dc,_curve.Origin+" | "+(_conductance?"dI/dV / S":"into-anode current / A"),new Point(rect.Left,12));
            Text(dc,"terminal voltage / V; yellow segments use mathematical continuation",new Point(rect.Left,rect.Bottom+30));
        }
        private void Text(DrawingContext dc,string value,Point point)
        {
            dc.DrawText(new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),11,Brushes.LightGray,VisualTreeHelper.GetDpi(this).PixelsPerDip),point);
        }
        private static string N(double value) => value.ToString("G4",CultureInfo.InvariantCulture);
    }
}
