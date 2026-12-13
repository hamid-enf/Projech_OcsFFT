using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Controls
{
    /// <summary>Pinned accepted temperatures only. Per-pixel selection keeps
    /// real extrema witnesses; it draws no reconstructed line or heat band.</summary>
    public sealed class NativeThermalEndpointPlot : FrameworkElement
    {
        private TransientThermalHistoryQuery _query;
        private TransientThermalHistoryMassSummary _mass;
        private readonly Pen _axis=new Pen(Brushes.SlateGray,1);
        private readonly Pen _grid=new Pen(Brushes.DarkSlateGray,.5);
        private readonly Typeface _typeface=new Typeface("Consolas");
        private string _message="Inspect and pin thermal history to display original accepted temperature endpoints.";
        private sealed class PixelWitness
        {
            internal TransientThermalState Minimum;
            internal TransientThermalState Maximum;
            internal TransientThermalState First;
            internal TransientThermalState Last;
            internal void Add(TransientThermalState state)
            {
                if(First==null) First=state;
                Last=state;
                if(Minimum==null||state.TemperatureCelsius<Minimum.TemperatureCelsius) Minimum=state;
                if(Maximum==null||state.TemperatureCelsius>Maximum.TemperatureCelsius) Maximum=state;
            }
        }
        public NativeThermalEndpointPlot()
        {
            MinHeight=220;
            ClipToBounds=true;
            _axis.Freeze();
            _grid.Freeze();
        }
        public void Clear()
        {
            _query=null;
            _mass=null;
            _message="No pinned thermal endpoint query for this trajectory.";
            ToolTip=_message;
            InvalidateVisual();
        }
        public void SetQuery(TransientThermalHistoryQuery query,string owner)
        {
            _query=query;
            _mass=null;
            if(query!=null) foreach(var mass in query.Masses) if(mass.Owner.Value==owner) { _mass=mass; break; }
            _message=_mass==null?"No selected original mass endpoints in this pinned query."
                :"Original accepted temperature endpoints for "+owner+"; no connecting interpolation. Pixel reduction retains first/last/min/max real witnesses only. Missing time remains empty; point density is not a physical sample-rate or accuracy claim.";
            ToolTip=_message;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double width=ActualWidth,height=ActualHeight;
            if(!double.IsFinite(width)||!double.IsFinite(height)||width<180||height<140) return;
            dc.DrawRectangle(Brushes.Black,null,new Rect(0,0,width,height));
            if(_query==null||_mass==null)
            { Text(dc,_message,10,10,Brushes.LightSlateGray,width-20); return; }
            var plot=new Rect(76,30,width-96,height-96);
            double start=_query.RequestedStartSeconds,end=_query.RequestedEndSeconds;
            double minimum=_mass.MinimumAcceptedCelsius,maximum=_mass.MaximumAcceptedCelsius;
            double observedSpan=maximum-minimum;
            double padding=observedSpan>0?observedSpan*.05:1;
            double lower=minimum-padding,upper=maximum+padding;
            Text(dc,"Accepted °C · "+_mass.Owner+" · original endpoints / real pixel witnesses",8,6,Brushes.LightSteelBlue,width-16);
            DrawAxes(dc,plot,start,end,lower,upper);
            int columns=Math.Max(1,Math.Min(4096,(int)Math.Ceiling(plot.Width)));
            var buckets=new PixelWitness[columns];
            int selected=0;
            foreach(var record in _query.Snapshot.Records)
            {
                if(record.PhysicalSeconds<start||record.PhysicalSeconds>end) continue;
                TransientThermalState state=null;
                foreach(var candidate in record.States) if(candidate.Owner==_mass.Owner) { state=candidate; break; }
                if(state==null) continue;
                double fraction=(state.PhysicalSeconds-start)/(end-start);
                int column=Math.Clamp((int)(fraction*columns),0,columns-1);
                if(buckets[column]==null) buckets[column]=new PixelWitness();
                buckets[column].Add(state);
                selected++;
            }
            int drawn=0;
            dc.PushClip(new RectangleGeometry(plot));
            foreach(var bucket in buckets)
            {
                if(bucket==null) continue;
                // All positions use their original time and temperature; the
                // bucket column never substitutes a synthetic sample time.
                var unique=new HashSet<TransientThermalState>();
                foreach(var state in new[]{bucket.First,bucket.Last,bucket.Minimum,bucket.Maximum})
                    if(state!=null&&unique.Add(state))
                    {
                        double x=plot.Left+(state.PhysicalSeconds-start)/(end-start)*plot.Width;
                        double y=plot.Bottom-(state.TemperatureCelsius-lower)/(upper-lower)*plot.Height;
                        dc.DrawEllipse(Brushes.Orange,null,new Point(x,y),1.8,1.8);
                        drawn++;
                    }
            }
            dc.Pop();
            Text(dc,"Absolute physical s · "+selected+" selected / "+drawn+" real witnesses drawn; NO interpolated line",plot.Left,height-45,Brushes.LightSlateGray,plot.Width);
            Text(dc,"Actual accepted min/max "+Number(minimum)+" / "+Number(maximum)+" °C; display padding is not uncertainty",plot.Left,height-25,Brushes.LightSlateGray,plot.Width);
        }
        private void DrawAxes(DrawingContext dc,Rect plot,double start,double end,double lower,double upper)
        {
            dc.DrawRectangle(null,_axis,plot);
            for(int tick=0;tick<=4;tick++)
            {
                double f=tick/4.0;
                double x=plot.Left+plot.Width*f,y=plot.Bottom-plot.Height*f;
                dc.DrawLine(_grid,new Point(x,plot.Top),new Point(x,plot.Bottom));
                dc.DrawLine(_grid,new Point(plot.Left,y),new Point(plot.Right,y));
                Text(dc,Number(start+(end-start)*f),x-18,plot.Bottom+3,Brushes.LightSlateGray,95);
                Text(dc,Number(lower+(upper-lower)*f),2,y-7,Brushes.LightSlateGray,70);
            }
        }
        private void Text(DrawingContext dc,string value,double x,double y,Brush brush,double maximumWidth)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,_typeface,10,brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.MaxTextWidth=Math.Max(1,maximumWidth);
            text.MaxLineCount=1;
            text.Trimming=TextTrimming.CharacterEllipsis;
            dc.DrawText(text,new Point(x,y));
        }
        private static string Number(double value) { return value.ToString("G5",CultureInfo.InvariantCulture); }
    }
}
