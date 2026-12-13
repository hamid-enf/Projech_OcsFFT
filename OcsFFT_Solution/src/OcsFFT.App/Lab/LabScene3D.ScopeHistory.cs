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
            double span=history.EndSeconds-history.StartSeconds;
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
                foreach(var bucket in history.Buckets)
                {
                    var summary=bucket.Channels[number];
                    double x=28+580*(bucket.StartSeconds-history.StartSeconds)/span;
                    double width=580*(bucket.EndSeconds-bucket.StartSeconds)/span;
                    double top=Y(summary.MaximumVolts);
                    double bottom=Y(summary.MinimumVolts);
                    double height=Math.Max(.6,bottom-top);
                    // Bands depict unknown within-bucket sample order honestly.
                    // No sine is synthesized from compressed min/max values.
                    drawing.DrawRectangle(fill,pen,new Rect(x,top,Math.Max(.5,width),height));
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
