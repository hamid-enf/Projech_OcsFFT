// =====================================================================
// ENF OcsFFT — Charting / Views / FreehandEditEventArgs.cs
// ---------------------------------------------------------------------
// Shared freehand waveform draw-edit payload used by NativeScopeChart
// and ArbWaveEditorWindow.
// =====================================================================

using System;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>One pointer hop of a draw stroke, in data coordinates.</summary>
    public sealed class FreehandEditEventArgs : EventArgs
    {
        /// <summary>The X (time) value under the pointer, in seconds.</summary>
        public double TimeSec;
        /// <summary>The Y (value) under the pointer.</summary>
        public double Value;
        /// <summary>True on the FIRST hop of a stroke (mouse-down).</summary>
        public bool IsStrokeStart;
    }
}
