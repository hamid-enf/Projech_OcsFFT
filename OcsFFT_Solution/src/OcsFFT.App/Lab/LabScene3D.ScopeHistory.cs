using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Solver;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private void DrawScopeHistoryTexture(DrawingContext drawing,ScopeFrame frame)
        {
            var history=frame.HistoryWindow;
            if(history==null||!history.HasData) return;
            drawing.PushClip(new RectangleGeometry(new Rect(28,36,580,272)));
            foreach(var entry in history.Statistics)
            {
                int number=entry.Key;
                var channel=Scope.Channel(number);
                if(!channel.Settings.Enabled) continue;
                var colour=SupplyColours[number-1];
                var pen=new Pen(new SolidColorBrush(colour),1.2);
                var fill=new SolidColorBrush(Color.FromArgb(55,colour.R,colour.G,colour.B));
                var display=ScopeVoltageDisplayRange.FromSettings(channel.Settings);
                double Y(double value) { return 172-34*display.NormalizedDivision(value); }
                var bands=new ScopeHistoryBands(history,number);
                foreach(var band in bands.Bands)
                {
                    ScopeHistoryBandProjection projected;
                    if(!band.TryProject(history.StartSeconds,history.EndSeconds,display.LowerVolts,display.UpperVolts,out projected)) continue;
                    double x=28+580*projected.LeftFraction;
                    double width=580*(projected.RightFraction-projected.LeftFraction);
                    double top=308-272*projected.UpperFraction;
                    double bottom=308-272*projected.LowerFraction;
                    if(top==bottom) drawing.DrawLine(pen,new Point(x,top),new Point(x+width,bottom));
                    else drawing.DrawRectangle(fill,pen,new Rect(x,top,Math.Max(0,width),bottom-top));
                }
                double zero=Y(0);
                if(zero>=38&&zero<=305)
                {
                    var reference=new Pen(new SolidColorBrush(colour),.7) {DashStyle=DashStyles.Dash};
                    drawing.DrawLine(reference,new Point(28,zero),new Point(608,zero));
                }
                double mean=Y(entry.Value.MeanVolts);
                if(mean>=38&&mean<=300)
                    ScopeScreenText(drawing,"CH"+number+" mean "+entry.Value.MeanVolts.ToString("G4",CultureInfo.InvariantCulture)+" V",
                        13,new SolidColorBrush(colour),new Point(365,Math.Clamp(mean-18,38,285)));
            }
            drawing.Pop();
            ScopeScreenText(drawing,"PEAK HISTORY · no raw edge/frequency reconstruction",12,Brushes.LightSteelBlue,new Point(35,291));
        }
    }
}
