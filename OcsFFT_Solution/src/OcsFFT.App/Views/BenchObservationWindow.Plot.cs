using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class BenchObservationWindow
    {
        private void DrawPlot()
        {
            _plot.Children.Clear();
            if(_evaluation==null) return;
            var plot=new BenchObservationPlot(_evaluation);
            double width=_plot.ActualWidth;
            if(!double.IsFinite(width)||width<520) width=700;
            double left=50;
            double right=width-25;
            const double top=40;
            const double height=190;
            AddPlotLabel(6,5,plot.AxisLabel,Brushes.LightSteelBlue);
            AddPlotLine(left,top+height/2,right,top+height/2,Brushes.SlateGray,1,false);
            double lowerY=top+height*plot.LowerLimitFraction;
            double upperY=top+height*plot.UpperLimitFraction;
            AddPlotLine(left,lowerY,right,lowerY,Brushes.Gold,1,true);
            AddPlotLine(left,upperY,right,upperY,Brushes.Gold,1,true);
            AddPlotLabel(left,lowerY-17,"lower "+Number(_evaluation.Rule.LowerLimit),Brushes.Gold);
            AddPlotLabel(left,upperY-17,"upper "+Number(_evaluation.Rule.UpperLimit),Brushes.Gold);
            foreach(var point in plot.Points)
            {
                double x=left+(right-left)*point.XFraction;
                if(point.YFraction.HasValue)
                {
                    double y=top+height*point.YFraction.Value;
                    double size=point.IsViolation?9:7;
                    var dot=new Ellipse
                    {
                        Width=size,
                        Height=size,
                        Fill=point.IsViolation?Brushes.LightCoral:Brushes.Cyan,
                        ToolTip=point.Describe(),
                        Cursor=System.Windows.Input.Cursors.Hand
                    };
                    Canvas.SetLeft(dot,x-size/2);
                    Canvas.SetTop(dot,y-size/2);
                    dot.MouseLeftButtonDown+=(s,e)=>
                    {
                        SelectPlotPoint(point.Observation);
                        e.Handled=true;
                    };
                    _plot.Children.Add(dot);
                }
                else
                {
                    var cross=new TextBlock
                    {
                        Text="×",
                        FontSize=17,
                        Foreground=Brushes.LightGray,
                        ToolTip=point.Describe(),
                        Cursor=System.Windows.Input.Cursors.Hand
                    };
                    Canvas.SetLeft(cross,x-5);
                    Canvas.SetTop(cross,top+height-6);
                    cross.MouseLeftButtonDown+=(s,e)=>
                    {
                        SelectPlotPoint(point.Observation);
                        e.Handled=true;
                    };
                    _plot.Children.Add(cross);
                }
            }
            AddPlotLabel(left,250,"t="+Number(_evaluation.Rule.StartSeconds)+" s",Brushes.LightSteelBlue);
            AddPlotLabel(Math.Max(left,right-230),250,"end="+Number(_evaluation.Rule.EndSeconds)+" s",Brushes.LightSteelBlue);
        }

        private void SelectPlotPoint(BenchObservationPoint point)
        {
            _points.SelectedItem=point;
            _points.ScrollIntoView(point);
            _status.Text="Pinned original #"+point.Publication+" · accepted t="+Number(point.AcceptedSeconds)+" s · "+point.State
                +". Use Inspect selected original publication for a guarded live-history cursor; clicking never advances physics.";
        }

        private void AddPlotLabel(double x,double y,string text,Brush brush)
        {
            var label=new TextBlock
            {
                Text=text,
                Foreground=brush,
                FontSize=10,
                IsHitTestVisible=false
            };
            Canvas.SetLeft(label,x);
            Canvas.SetTop(label,y);
            _plot.Children.Add(label);
        }

        private void AddPlotLine(double x1,double y1,double x2,double y2,Brush brush,double thickness,bool dashed)
        {
            var line=new Line
            {
                X1=x1,
                Y1=y1,
                X2=x2,
                Y2=y2,
                Stroke=brush,
                StrokeThickness=thickness,
                IsHitTestVisible=false
            };
            if(dashed) line.StrokeDashArray=new DoubleCollection {4,4};
            _plot.Children.Add(line);
        }
    }
}
