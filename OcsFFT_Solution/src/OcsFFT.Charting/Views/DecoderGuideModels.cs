// =====================================================================
// ENF OcsFFT — Charting / Views / DecoderGuideModels.cs
// ---------------------------------------------------------------------
// Shared inline decoder overlay data models consumed by native LA/Digital
// chart controls and band-density policies.
// =====================================================================

using System;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>
    /// One inline decoder overlay (stage 6.2): a translucent band with a
    /// centered label in the gap ABOVE the lane's trace. Pure data — the
    /// App layer maps Core decoder annotations to these.
    /// </summary>
    public sealed class LaneBand
    {
        public readonly double StartSeconds;
        public readonly double EndSeconds;
        public readonly int Lane;
        public readonly string Label;
        public readonly Color Color;
        /// <summary>R80: error bands stay RED through zoom-LOD merging.</summary>
        public readonly bool IsError;
        /// <summary>Visual subtrack; simultaneous decoders get separate adaptive rows.</summary>
        public readonly int Track;
        public readonly string Source;
        /// <summary>True for a decoder-produced single bit-cell annotation.</summary>
        public readonly bool IsBitCell;
        /// <summary>Decoder row supplied an error at this exact instant; not
        /// a fabricated frame span. Unassigned lanes use Lane = -1.</summary>
        public readonly bool IsEventMarker;
        /// <summary>Only a decoder row with an observed CS transaction can
        /// supply this command-style banner; never inferred from word gaps.</summary>
        public readonly bool IsFrameBanner;
        /// <summary>Owner in the decoder stack; -1 uses the chart-wide defaults.</summary>
        public readonly int DecoderInstance;

        public LaneBand(int lane, double startSeconds, double endSeconds, string label, Color color,
            bool isError = false, int track = 0, string source = null, bool isBitCell = false,
            int decoderInstance = -1, bool isEventMarker = false,
            bool isFrameBanner = false)
        {
            Lane = lane;
            StartSeconds = startSeconds;
            EndSeconds = endSeconds;
            Label = label ?? "";
            Color = color;
            IsError = isError;
            Track = Math.Max(0, track);
            Source = source ?? string.Empty;
            IsBitCell = isBitCell;
            IsEventMarker = isEventMarker;
            IsFrameBanner = isFrameBanner;
            DecoderInstance = decoderInstance;
        }
    }

    /// <summary>Independent chart controls for one decoder instance.</summary>
    public sealed class DecoderGuideOptions
    {
        public bool WordSpans;
        public bool BitGrid;
        public bool BitValues;

        public DecoderGuideOptions(bool wordSpans, bool bitGrid, bool bitValues)
        {
            WordSpans = wordSpans;
            BitGrid = bitGrid;
            BitValues = bitValues;
        }
    }
}
