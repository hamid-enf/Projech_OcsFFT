using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class DiscreteSourceShelfWindow
    {
        private void ViewNativeTopology()
        {
            var definition=Current?.Definition;
            var network=definition?.Network;
            if(network==null) { _status.Text="Select an identity with literal native topology first."; return; }
            var window=new Window {Owner=this,Title="Literal native connectivity · NOT package geometry",Width=1100,Height=860,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            var root=new DockPanel {Margin=new Thickness(12)};
            var header=new TextBlock {Text=definition.Manufacturer+" · "+definition.PartNumber+" · "+network.NativeModel+"\nConnectivity layout only: blue/orange nodes are external ports. Other nodes remain private solver nodes, never physical leads. Parallel branches retain distinct names and paths; coordinates have no mechanical meaning.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)};
            DockPanel.SetDock(header,Dock.Top); root.Children.Add(header);
            var legend=new TextBlock {Text="R = gold · C = cyan · L = violet. Hover a branch for its exact endpoints, SI value and native identity. The source body's declared dimensions and seating remain unchanged.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
            DockPanel.SetDock(legend,Dock.Bottom); root.Children.Add(legend);
            const double width=1000,height=700,cx=500,cy=350;
            var canvas=new Canvas {Width=width,Height=height,Background=new SolidColorBrush(Color.FromRgb(18,27,38))};
            var positions=new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase);
            positions.Add(network.PortA,new Point(80,cy)); positions.Add(network.PortB,new Point(width-80,cy));
            int internalCount=network.Nodes.Count-2,index=0;
            foreach(string node in network.Nodes)
            {
                if(positions.ContainsKey(node)) continue;
                double angle=-Math.PI/2+2*Math.PI*index/Math.Max(1,internalCount);
                positions.Add(node,new Point(cx+300*Math.Cos(angle),cy+260*Math.Sin(angle))); index++;
            }
            var pairCounts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in network.Branches)
            {
                string key=PairKey(row.A,row.B);
                pairCounts.TryGetValue(key,out int count); pairCounts[key]=count+1;
            }
            var pairOrdinals=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in network.Branches)
            {
                Point a=positions[row.A],b=positions[row.B];
                string key=PairKey(row.A,row.B);
                pairOrdinals.TryGetValue(key,out int ordinal); pairOrdinals[key]=ordinal+1;
                double dx=b.X-a.X,dy=b.Y-a.Y,length=Math.Sqrt(dx*dx+dy*dy);
                double offset=(ordinal-(pairCounts[key]-1)*.5)*34;
                if(string.Compare(row.A,row.B,StringComparison.OrdinalIgnoreCase)>0) offset=-offset;
                var control=new Point((a.X+b.X)*.5-dy/length*offset,(a.Y+b.Y)*.5+dx/length*offset);
                var figure=new PathFigure {StartPoint=a,IsClosed=false};
                figure.Segments.Add(new QuadraticBezierSegment(control,b,true));
                var geometry=new PathGeometry(); geometry.Figures.Add(figure);
                Brush color=row.Kind==ElementKind.Resistor?Brushes.Goldenrod:row.Kind==ElementKind.Capacitor?Brushes.DeepSkyBlue:Brushes.MediumPurple;
                string detail=row.Name+" · "+row.Kind+" · "+row.A+" → "+row.B+" · "+row.Value.ToString("G17",CultureInfo.InvariantCulture)+" "+row.Unit;
                var path=new Path {Data=geometry,Stroke=color,StrokeThickness=2,ToolTip=detail};
                canvas.Children.Add(path);
                var labelPoint=new Point(.25*a.X+.5*control.X+.25*b.X,.25*a.Y+.5*control.Y+.25*b.Y);
                var label=new Border {Background=new SolidColorBrush(Color.FromArgb(235,18,27,38)),Padding=new Thickness(3),ToolTip=detail,
                    Child=new TextBlock {Text=row.Name,Foreground=color,FontSize=11}};
                Canvas.SetLeft(label,labelPoint.X); Canvas.SetTop(label,labelPoint.Y); canvas.Children.Add(label);
            }
            foreach(var item in positions)
            {
                bool port=item.Key.Equals(network.PortA,StringComparison.OrdinalIgnoreCase)||item.Key.Equals(network.PortB,StringComparison.OrdinalIgnoreCase);
                Brush fill=item.Key.Equals(network.PortA,StringComparison.OrdinalIgnoreCase)?Brushes.DodgerBlue:
                    item.Key.Equals(network.PortB,StringComparison.OrdinalIgnoreCase)?Brushes.DarkOrange:Brushes.SlateGray;
                var dot=new Ellipse {Width=port?18:12,Height=port?18:12,Fill=fill,Stroke=Brushes.White,StrokeThickness=1,ToolTip=port?"Declared external port "+item.Key:"Private solver node "+item.Key};
                Canvas.SetLeft(dot,item.Value.X-dot.Width*.5); Canvas.SetTop(dot,item.Value.Y-dot.Height*.5); canvas.Children.Add(dot);
                var label=new TextBlock {Text=item.Key+(port?" [port]":""),Foreground=Brushes.White,Background=canvas.Background,FontWeight=port?FontWeights.Bold:FontWeights.Normal,FontSize=12};
                Canvas.SetLeft(label,item.Value.X+12); Canvas.SetTop(label,item.Value.Y-22); canvas.Children.Add(label);
            }
            root.Children.Add(new ScrollViewer {Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            window.Content=root; window.ShowDialog();
        }
        private static string PairKey(string a,string b)
        {
            return string.Compare(a,b,StringComparison.OrdinalIgnoreCase)<0?a+"/"+b:b+"/"+a;
        }
    }
}
