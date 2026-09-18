// =====================================================================
// ENF OcsFFT — Charting / Views / IZoomableChart.cs
// ---------------------------------------------------------------------------
// R65: what a zoom toolbar can drive. R66: full navigation — pan, jumps,
// and (for charts with a free vertical axis) vertical pan.
// =====================================================================

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>A chart facade a ZoomToolbar can drive.</summary>
    public interface IZoomableChart
    {
        /// <summary>Zoom one step in around the viewport centre.</summary>
        void ZoomIn();

        /// <summary>Zoom one step out around the viewport centre.</summary>
        void ZoomOut();

        /// <summary>Fit all data again (and resume live following).</summary>
        void ZoomExtents();

        /// <summary>Pan horizontally by a fraction of the window width (+ = right).</summary>
        void PanX(double fractionOfWidth);

        /// <summary>Jump the window to the start of the captured data.</summary>
        void JumpStart();

        /// <summary>Jump the window to the end of the captured data.</summary>
        void JumpEnd();
    }

    /// <summary>Charts whose vertical axis can be panned by the toolbar.</summary>
    public interface IVerticalPanChart
    {
        /// <summary>Pan vertically by a fraction of the window height (+ = up).</summary>
        void PanY(double fractionOfHeight);
    }
}
