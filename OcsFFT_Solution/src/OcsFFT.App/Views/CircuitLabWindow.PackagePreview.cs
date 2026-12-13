using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        internal static void DrawPassivePackagePreview(Canvas canvas,PartTemplate part)
        {
            canvas.Children.Clear();
            if(part?.Footprint==null) return;
            canvas.ClipToBounds=true;
            var footprint=part.Footprint;
            double availableWidth=canvas.ActualWidth>0?canvas.ActualWidth:500;
            double availableHeight=canvas.ActualHeight>0?canvas.ActualHeight:145;
            double drawingWidth=Math.Max(100,availableWidth*.55);
            double drawingHeight=Math.Max(50,availableHeight-48);
            double extent=Math.Max(footprint.BodyLengthM,footprint.PinPitchM);
            double scale=Math.Min(drawingWidth/extent,drawingHeight/footprint.BodyHeightM);
            double centre=drawingWidth*.5+12;
            double width=footprint.BodyLengthM*scale,height=footprint.BodyHeightM*scale,pitch=footprint.PinPitchM*scale;
            double leadBottom=Math.Min(availableHeight-22,12+height+18);
            bool can=footprint.Style==FootprintStyle.RadialCan,disc=footprint.Style==FootprintStyle.RadialDisc;
            bool radial=footprint.Style!=FootprintStyle.Axial&&footprint.Style!=FootprintStyle.AxialBox; double left=centre-width/2,top=12;
            if(radial)
            {
                foreach(int sign in new[]{-1,1}) canvas.Children.Add(new Line {X1=centre+sign*pitch/2,X2=centre+sign*pitch/2,
                    Y1=top+height*.6,Y2=leadBottom,Stroke=Brushes.Silver,StrokeThickness=Math.Max(1,footprint.LeadDiameterM*scale)});
            }
            else canvas.Children.Add(new Line {X1=centre-pitch/2,X2=centre+pitch/2,Y1=top+height/2,Y2=top+height/2,Stroke=Brushes.Silver,StrokeThickness=3});
            bool rounded=disc||footprint.Style==FootprintStyle.RadialBead||footprint.Style==FootprintStyle.Toroid;
            Shape body=rounded?(Shape)new Ellipse():new Rectangle {RadiusX=can?3:7,RadiusY=can?3:7};
            body.Width=width; body.Height=height;
            body.Fill=can?Brushes.DarkSlateGray:disc?Brushes.Peru:part.Kind==Enf.OcsFFT.Core.Lab.Solver.ElementKind.Inductor?Brushes.DarkOliveGreen:Brushes.Tan;
            body.Stroke=Brushes.LightGray; body.StrokeThickness=1;
            Canvas.SetLeft(body,left); Canvas.SetTop(body,top); canvas.Children.Add(body);
            if(footprint.Style==FootprintStyle.Toroid)
            {
                var hole=new Ellipse {Width=width*.3,Height=height*.3,Fill=canvas.Background,Stroke=Brushes.DarkSlateGray};
                Canvas.SetLeft(hole,left+width*.35); Canvas.SetTop(hole,top+height*.35); canvas.Children.Add(hole);
            }
            if(can)
            {
                var stripe=new Rectangle {Width=width*.25,Height=Math.Max(1,height-6),Fill=Brushes.LightGray};
                Canvas.SetLeft(stripe,left+width*.68); Canvas.SetTop(stripe,top+3); canvas.Children.Add(stripe);
                var minus=new TextBlock {Text="−\n−\n−",Foreground=Brushes.Black,FontWeight=FontWeights.Bold,FontSize=Math.Min(15,Math.Max(7,height/4))};
                Canvas.SetLeft(minus,left+width*.69); Canvas.SetTop(minus,top+4); canvas.Children.Add(minus);
            }
            if(part.Kind==Enf.OcsFFT.Core.Lab.Solver.ElementKind.Inductor&&footprint.Style==FootprintStyle.Axial)
                for(int i=0;i<12;i++)
                {
                    var winding=new Line {X1=left+width*(.1+.8*i/11),X2=left+width*(.1+.8*i/11)+2,Y1=top+2,Y2=top+height-2,
                        Stroke=Brushes.DarkOrange,StrokeThickness=2}; canvas.Children.Add(winding);
                }
            var profile=DiscreteLibraryProfiles.Find(part.Definition.Value);
            var labels=new TextBlock {Text=(can||profile?.Polarized==true)?"pin 1 (+)        pin 2 (−)":radial?"1                 2 · non-polarized":"1                     2",Foreground=Brushes.Gainsboro,FontSize=11};
            Canvas.SetLeft(labels,Math.Max(2,centre-60)); Canvas.SetTop(labels,leadBottom+2); canvas.Children.Add(labels);
            var caption=new TextBlock {Text=part.TechnologyName+"\nNominal silhouette · fit-to-panel, not 1:1\nBody "+(footprint.BodyLengthM*1000).ToString("G5",System.Globalization.CultureInfo.InvariantCulture)+" × "+(footprint.BodyWidthM*1000).ToString("G5",System.Globalization.CultureInfo.InvariantCulture)+" × "+(footprint.BodyHeightM*1000).ToString("G5",System.Globalization.CultureInfo.InvariantCulture)+" mm",Foreground=Brushes.LightSteelBlue,TextWrapping=TextWrapping.Wrap,Width=Math.Max(80,availableWidth-drawingWidth-24),FontSize=11};
            Canvas.SetLeft(caption,drawingWidth+20); Canvas.SetTop(caption,20); canvas.Children.Add(caption);
        }
    }
}
