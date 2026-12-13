using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class MechanicalTuningEditorWindow
    {
        private void DrawGeometry(MechanicalTuningGeometry geometry)
        {
            _drawing.Children.Clear();
            if(geometry.Model.Law==MechanicalTuningKind.AnnularSectorCapacitor)
            {
                double scale=100/geometry.Model["outerRadius"].Typ;
                foreach(var plate in geometry.Plates)
                {
                    // Show one electrode of each potential in axial projection;
                    // the separate stack inventory below retains every plate.
                    if(plate.Index>1) break;
                    var polygon=new Polygon {Fill=plate.Rotor?Brushes.DeepSkyBlue:Brushes.Goldenrod,Opacity=.55,Stroke=plate.Rotor?Brushes.LightSkyBlue:Brushes.Khaki,StrokeThickness=1};
                    var boundary=geometry.PlateBoundary(plate,48);
                    foreach(var point in boundary)
                        polygon.Points.Add(new Point(140+point.X*scale,150-(geometry.HorizontalShaft?point.Z:point.Y)*scale));
                    _drawing.Children.Add(polygon);
                }
                Label(15,12,"Axial projection · stator gold / rotor blue");
                Label(15,268,"Angle "+(geometry.Model.RotorAngleRadians*180/Math.PI).ToString("F2")+"° · overlap "+((1-geometry.Model.Position)*100).ToString("F1")+"%");
                double stackScale=140/geometry.StackLengthMetres;
                foreach(var plate in geometry.Plates)
                {
                    var stripe=new Rectangle {Width=90,Height=Math.Max(.6,plate.ThicknessMetres*stackScale),Fill=plate.Rotor?Brushes.DeepSkyBlue:Brushes.Goldenrod};
                    Canvas.SetLeft(stripe,345); Canvas.SetTop(stripe,90+(plate.AxialCentreMetres+geometry.StackLengthMetres*.5)*stackScale); _drawing.Children.Add(stripe);
                }
                Label(320,45,geometry.Plates.Count+" electrodes");
                Label(320,65,(geometry.Plates.Count-1)+" active gaps");
                Label(305,240,"Gap "+(geometry.Model["plateGap"].Typ*1e6).ToString("G5")+" μm");
            }
            else
            {
                double scale=210/geometry.Footprint.BodyHeightM,origin=210;
                var bore=new Rectangle {Width=100,Height=geometry.Footprint.BodyHeightM*.5*scale,Stroke=Brushes.SlateGray,StrokeThickness=2};
                Canvas.SetLeft(bore,190); Canvas.SetTop(bore,origin-geometry.Footprint.BodyHeightM*.1*scale); _drawing.Children.Add(bore);
                var core=new Rectangle {Width=geometry.CoreRadiusMetres*2*scale,Height=(geometry.CoreTopMetres-geometry.CoreBottomMetres)*scale,Fill=Brushes.Gray,Stroke=Brushes.Silver,StrokeThickness=1};
                Canvas.SetLeft(core,240-core.Width/2); Canvas.SetTop(core,origin-geometry.CoreTopMetres*scale); _drawing.Children.Add(core);
                var shaft=new Rectangle {Width=14,Height=(geometry.ShaftTopMetres-geometry.CoreTopMetres)*scale,Fill=Brushes.LightSlateGray};
                Canvas.SetLeft(shaft,233); Canvas.SetTop(shaft,origin-geometry.ShaftTopMetres*scale); _drawing.Children.Add(shaft);
                var winding=new Polyline {Stroke=Brushes.Orange,StrokeThickness=Math.Max(.6,geometry.WireRadiusMetres*2*scale)};
                foreach(var point in geometry.WindingCentreline) winding.Points.Add(new Point(240+point.X*scale,origin-point.Z*scale));
                _drawing.Children.Add(winding);
                Label(15,12,"Core insertion · actual configured turn inventory");
                Label(15,38,geometry.PhysicalTurns+" turns; wire "+(geometry.WireRadiusMetres*2e6).ToString("G5")+" μm");
                Label(15,65,"Inserted "+(geometry.Model.InsertionMetres*1000).ToString("G5")+" mm");
                Label(15,90,"Effective flux path is a model input, not this outline.");
            }
        }
        private void Label(double x,double y,string text)
        {
            var label=new TextBlock {Text=text,Foreground=Brushes.White,FontSize=12,MaxWidth=460,TextWrapping=TextWrapping.Wrap};
            Canvas.SetLeft(label,x); Canvas.SetTop(label,y); _drawing.Children.Add(label);
        }
    }
}
