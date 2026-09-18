// =====================================================================
// ENF OcsFFT — Charting / Views / IZoomableChart.cs
// ---------------------------------------------------------------------------
// Stage 7.0: the zoom operations shared by the chart facades — the target
// type of the ZoomToolbar. Implementations zoom around the viewport
// centre (ZoomMath) and never throw.
// =====================================================================

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>Zoom operations exposed by the chart facades for the toolbar.</summary>
    public interface IZoomableChart
    {
        /// <summary>Zoom one step in around the viewport centre.</summary>
        void ZoomIn();

        /// <summary>Zoom one step out around the viewport centre.</summary>
        void ZoomOut();

        /// <summary>Fit the whole data range again.</summary>
        void ZoomExtents();
    }
}
