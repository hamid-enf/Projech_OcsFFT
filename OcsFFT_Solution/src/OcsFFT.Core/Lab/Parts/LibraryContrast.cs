using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Offline sRGB contrast arithmetic for explicitly supplied solid colors.</summary>
    public readonly struct LibraryColor
    {
        public byte A { get; }
        public byte R { get; }
        public byte G { get; }
        public byte B { get; }
        public string Hex => "#" + A.ToString("X2", CultureInfo.InvariantCulture)
            + R.ToString("X2", CultureInfo.InvariantCulture) + G.ToString("X2", CultureInfo.InvariantCulture)
            + B.ToString("X2", CultureInfo.InvariantCulture);

        public LibraryColor(byte a, byte r, byte g, byte b)
        {
            A = a;
            R = r;
            G = g;
            B = b;
        }

        public static LibraryColor Opaque(byte r, byte g, byte b)
        {
            return new LibraryColor(255, r, g, b);
        }

        public LibraryColor Over(LibraryColor opaqueBackground)
        {
            if (opaqueBackground.A != 255)
                throw new ArgumentException("Compositing requires an explicit opaque backdrop.", nameof(opaqueBackground));
            double alpha = A / 255.0;
            return Opaque(Blend(R, opaqueBackground.R, alpha), Blend(G, opaqueBackground.G, alpha), Blend(B, opaqueBackground.B, alpha));
        }

        private static byte Blend(byte foreground, byte background, double alpha)
        {
            return (byte)Math.Round(foreground * alpha + background * (1 - alpha), MidpointRounding.AwayFromZero);
        }

        public double Luminance
        {
            get
            {
                if (A != 255) throw new InvalidOperationException("Composite translucent colors over their actual opaque backdrop before measuring luminance.");
                return 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);
            }
        }

        private static double Linear(byte channel)
        {
            double srgb = channel / 255.0;
            return srgb <= 0.04045 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
        }
    }

    public sealed class LibraryContrastResult
    {
        public string Context { get; }
        public string ForegroundKey { get; }
        public string BackgroundKey { get; }
        public LibraryColor Foreground { get; }
        public LibraryColor Background { get; }
        public LibraryColor CompositedForeground { get; }
        public LibraryColor CompositedBackground { get; }
        public double Ratio { get; }
        public string RatioText => Ratio.ToString("F2", CultureInfo.InvariantCulture) + ":1";
        public bool MeetsNormalText => Ratio >= 4.5;
        public bool MeetsLargeText => Ratio >= 3.0;
        public bool MeetsEnhancedNormalText => Ratio >= 7.0;
        public string Status => MeetsNormalText ? "Meets 4.5:1 text threshold" : "Below 4.5:1 text threshold";
        public string Boundary => "Solid brush arithmetic only; not a rendered UI or accessibility certification.";

        public LibraryContrastResult(string context, string foregroundKey, string backgroundKey,
            LibraryColor foreground, LibraryColor background, LibraryColor opaqueBackdrop)
        {
            Context = context;
            ForegroundKey = foregroundKey;
            BackgroundKey = backgroundKey;
            Foreground = foreground;
            Background = background;
            CompositedBackground = background.Over(opaqueBackdrop);
            CompositedForeground = foreground.Over(CompositedBackground);
            double first = CompositedForeground.Luminance;
            double second = CompositedBackground.Luminance;
            Ratio = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
        }
    }

    public static class LibraryContrastReport
    {
        public static string Describe(IEnumerable<LibraryContrastResult> rows, IEnumerable<string> unsupported)
        {
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            if (unsupported == null) throw new ArgumentNullException(nameof(unsupported));
            var text = new StringBuilder();
            text.AppendLine("LIBRARY THEME RESOURCE CONTRAST SNAPSHOT");
            text.AppendLine("Ratios use sRGB relative luminance after alpha composition over the explicit window backdrop.");
            text.AppendLine("Normal text threshold: 4.5:1. Large-text threshold: 3:1. Enhanced normal-text threshold: 7:1.");
            text.AppendLine("No rendered pixels, font weights, anti-aliasing, custom local brushes or focus traversal were measured.");
            text.AppendLine("The report is arithmetic review data, not WCAG conformance certification.");
            foreach (var row in rows)
            {
                text.AppendLine();
                text.AppendLine(row.Context);
                text.Append("Foreground ").Append(row.ForegroundKey).Append(" = ").AppendLine(row.Foreground.Hex);
                text.Append("Background ").Append(row.BackgroundKey).Append(" = ").AppendLine(row.Background.Hex);
                text.Append("Composited foreground = ").AppendLine(row.CompositedForeground.Hex);
                text.Append("Composited background = ").AppendLine(row.CompositedBackground.Hex);
                text.Append("Ratio = ").Append(row.RatioText).Append("; ").AppendLine(row.Status);
                text.Append("Large text threshold: ").AppendLine(row.MeetsLargeText ? "met" : "not met");
                text.Append("Enhanced normal text threshold: ").AppendLine(row.MeetsEnhancedNormalText ? "met" : "not met");
            }
            text.AppendLine();
            text.AppendLine("UNMEASURED OR UNSUPPORTED RESOURCE PAIRS");
            foreach (string finding in unsupported) text.AppendLine(finding);
            return text.ToString();
        }
    }
}
