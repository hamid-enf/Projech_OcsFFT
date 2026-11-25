// =====================================================================
// ENF OcsFFT — App / Services / SerialTapHub.cs
// ---------------------------------------------------------------------------
// Stage 4.8: the bridge between the serial console's RX stream and the
// instruments. MainWindow feeds every RX chunk here; the Oscilloscope's
// "Serial tap" channel waveforms drain the matching tap. Static on
// purpose: both windows live in one process and neither owns the other
// (the console keeps running while the scope plots — the tap is a tap,
// never a detour).
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>
    /// Shared live taps over the console RX stream: one text-line parser,
    /// one hex-line parser (both fed from the same bytes; each keeps its
    /// own bounded newest-first buffer).
    /// </summary>
    public static class SerialTapHub
    {
        /// <summary>One decimal number per line ("3.25", "-7", "1e-3").</summary>
        public static readonly SerialLineTap Text = new SerialLineTap(SerialTapMode.TextLine, 65536);

        /// <summary>One unsigned hex value per line ("0x1A", "FF").</summary>
        public static readonly SerialLineTap Hex = new SerialLineTap(SerialTapMode.HexLine, 65536);

        /// <summary>R164 (C2): the frame dashboard — name=value frames
        /// ("temp=23.5,hum=55\n") become named live channels for the
        /// dashboard window. 7 channels = the chart's 7 lines (the cap is
        /// honest, never silent); 4096 samples of history per channel.</summary>
        public static readonly FrameDashboard Dashboard = new FrameDashboard(4096, 7);

        /// <summary>
        /// Feed RX chunks from the console (both parsers; TX and local
        /// text chunks are ignored — a tap must never see our own output).
        /// </summary>
        public static void FeedRx(IList<TerminalChunk> chunks)
        {
            if (chunks == null) return;
            for (int i = 0; i < chunks.Count; i++)
            {
                TerminalChunk chunk = chunks[i];
                if (chunk == null || chunk.Direction != Direction.Rx || chunk.Data == null)
                {
                    continue;
                }
                Text.Feed(chunk.Data);
                Hex.Feed(chunk.Data);
                Dashboard.Feed(chunk.Data);
            }
        }

        /// <summary>Clear both taps (called when the console clears).</summary>
        public static void ClearAll()
        {
            Text.Clear();
            Hex.Clear();
            Dashboard.Clear();
        }
    }
}
