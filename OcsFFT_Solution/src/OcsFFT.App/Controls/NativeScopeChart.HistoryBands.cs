using System;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Controls
{
    public sealed partial class NativeScopeChart
    {
        /// <summary>Publish retained interval ranges without giving the trace
        /// rasterizer a polyline to connect. Source models are immutable and
        /// their physical clock remains separate from this view's X origin.</summary>
        public void SetHistoryBands(int line,ScopeHistoryBands bands,double anchorSeconds)
        {
            CheckLine(line);
            if(bands==null||!double.IsFinite(anchorSeconds)) throw new ArgumentException("History bands need a finite physical anchor.");
            double left=bands.StartSeconds-anchorSeconds;
            double right=bands.EndSeconds-anchorSeconds;
            if(!double.IsFinite(left)||!double.IsFinite(right)||right<=left||!double.IsFinite(right-left))
                throw new ArgumentException("History band relative-time range is not representable.");
            // Validate completely before retiring any existing trace state.
            ClearLine(line);
            _streaming=false;
            var state=_renderLines[line];
            state.Kind=LineKind.HistoryBands;
            state.History=bands;
            state.HistoryAnchor=anchorSeconds;
            _staticHasBounds[line]=true;
            _staticMinX[line]=left;
            _staticMaxX[line]=right;
            _staticMinY[line]=bands.MinimumVolts;
            _staticMaxY[line]=bands.MaximumVolts;
            if((_autoRangeX||_autoRangeY)&&!(AutoStickyZoom&&_userZoomed)) FitDataBounds(_autoRangeX,_autoRangeY);
            InvalidateTraces();
        }

        private void DrawHistoryBands(DrawingContext drawing,Rect plot,double xMin,double xMax)
        {
            if(!double.IsFinite(xMin)||!double.IsFinite(xMax)||xMax<=xMin
                ||!double.IsFinite(_yMin)||!double.IsFinite(_yMax)||_yMax<=_yMin) return;
            drawing.PushClip(new RectangleGeometry(plot));
            for(int line=0;line<LineCount;line++)
            {
                var state=_renderLines[line];
                if(!state.Visible||state.Kind!=LineKind.HistoryBands||state.History==null) continue;
                double left=state.HistoryAnchor+xMin;
                double right=state.HistoryAnchor+xMax;
                if(!double.IsFinite(left)||!double.IsFinite(right)||right<=left) continue;
                int bgra=GetLineBgra(line);
                if(state.HistoryFill==null||state.HistoryColour!=bgra)
                {
                    byte red=(byte)((bgra>>16)&255);
                    byte green=(byte)((bgra>>8)&255);
                    byte blue=(byte)(bgra&255);
                    var fill=new SolidColorBrush(Color.FromArgb(45,red,green,blue));
                    fill.Freeze();
                    var edge=new SolidColorBrush(Color.FromArgb(180,red,green,blue));
                    edge.Freeze();
                    var pen=new Pen(edge,.75);
                    pen.Freeze();
                    state.HistoryFill=fill;
                    state.HistoryPen=pen;
                    state.HistoryColour=bgra;
                }
                foreach(var band in state.History.Bands)
                {
                    ScopeHistoryBandProjection projected;
                    if(!band.TryProject(left,right,_yMin,_yMax,out projected)) continue;
                    double x0=plot.Left+plot.Width*projected.LeftFraction;
                    double x1=plot.Left+plot.Width*projected.RightFraction;
                    double top=plot.Bottom-plot.Height*projected.UpperFraction;
                    double bottom=plot.Bottom-plot.Height*projected.LowerFraction;
                    // A constant bucket has zero voltage range. Draw its
                    // horizontal range marker, not a fictitious finite height.
                    if(top==bottom)
                        drawing.DrawLine(state.HistoryPen,new Point(x0,top),new Point(x1,bottom));
                    else
                        drawing.DrawRectangle(state.HistoryFill,state.HistoryPen,new Rect(x0,top,Math.Max(0,x1-x0),bottom-top));
                }
            }
            drawing.Pop();
        }
    }
}
