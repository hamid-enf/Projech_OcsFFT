using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// Resolves actual inherited resources at an explicit WPF element. Unsupported
    /// gradients, transforms and translucent backdrops are reported, not guessed.
    /// </summary>
    internal sealed class LibraryThemeSnapshot
    {
        public IReadOnlyList<LibraryContrastResult> Rows { get; }
        public IReadOnlyList<string> Findings { get; }
        public IReadOnlyList<LibraryBrushRow> Brushes { get; }

        private LibraryThemeSnapshot(List<LibraryContrastResult> rows, List<string> findings, List<LibraryBrushRow> brushes)
        {
            Rows = rows.AsReadOnly();
            Findings = findings.AsReadOnly();
            Brushes = brushes.AsReadOnly();
        }

        public static LibraryThemeSnapshot Capture(FrameworkElement element)
        {
            if (element == null) throw new ArgumentNullException(nameof(element));
            element.Dispatcher.VerifyAccess();
            var rows = new List<LibraryContrastResult>();
            var findings = new List<string>();
            var brushes = new List<LibraryBrushRow>();
            var colors = new Dictionary<string, LibraryColor>(StringComparer.Ordinal);
            foreach (string key in ResourceKeys)
            {
                object resource = element.TryFindResource(key);
                var solid = resource as SolidColorBrush;
                if (solid != null
                    && (solid.Transform == null || solid.Transform.Value.IsIdentity)
                    && (solid.RelativeTransform == null || solid.RelativeTransform.Value.IsIdentity))
                {
                    Color color = solid.Color;
                    byte alpha = (byte)Math.Round(color.A * solid.Opacity, MidpointRounding.AwayFromZero);
                    var resolved = new LibraryColor(alpha, color.R, color.G, color.B);
                    colors.Add(key, resolved);
                    brushes.Add(new LibraryBrushRow(key, resolved.Hex, "Solid sRGB brush", "Resolved at this review window; local control overrides are not inspected."));
                }
                else
                {
                    string reason = resource == null ? "Missing resource" : "Not an untransformed solid-color brush";
                    findings.Add(key + ": " + reason);
                    brushes.Add(new LibraryBrushRow(key, "not measured", reason, "No fallback color was invented."));
                }
            }
            if (!colors.TryGetValue("Brush.Window", out var backdrop) || backdrop.A != 255)
            {
                findings.Add("Window backdrop is missing or translucent; no ratios were computed against an assumed desktop color.");
                return new LibraryThemeSnapshot(rows, findings, brushes);
            }
            foreach (var pair in Pairs)
            {
                if (!colors.TryGetValue(pair.Foreground, out var foreground) || !colors.TryGetValue(pair.Background, out var background))
                {
                    findings.Add(pair.Context + ": one or both brush resources are unmeasured.");
                    continue;
                }
                rows.Add(new LibraryContrastResult(pair.Context, pair.Foreground, pair.Background, foreground, background, backdrop));
            }
            return new LibraryThemeSnapshot(rows, findings, brushes);
        }

        public string Describe()
        {
            return LibraryContrastReport.Describe(Rows, Findings);
        }

        private static readonly string[] ResourceKeys =
        {
            "Brush.Window",
            "Brush.Surface",
            "Brush.SurfaceAlt",
            "Brush.SurfaceHover",
            "Brush.Text",
            "Brush.TextDim",
            "Brush.TextFaint",
            "Brush.Accent",
            "Brush.AccentText",
            "Brush.AccentSoft",
            "Brush.Border",
            "Brush.BorderStrong"
        };

        private static readonly Pair[] Pairs =
        {
            new Pair("Window body text", "Brush.Text", "Brush.Window"),
            new Pair("Grid ordinary cell", "Brush.Text", "Brush.Surface"),
            new Pair("Grid alternate row / header", "Brush.Text", "Brush.SurfaceAlt"),
            new Pair("Grid hover row", "Brush.Text", "Brush.SurfaceHover"),
            new Pair("Selected cell, focused or inactive", "Brush.Text", "Brush.AccentSoft"),
            new Pair("Dim hints on window", "Brush.TextDim", "Brush.Window"),
            new Pair("Dim hints on ordinary surface", "Brush.TextDim", "Brush.Surface"),
            new Pair("Dim hints on alternate surface", "Brush.TextDim", "Brush.SurfaceAlt"),
            new Pair("Dim hints on selected surface", "Brush.TextDim", "Brush.AccentSoft"),
            new Pair("Faint text on ordinary surface", "Brush.TextFaint", "Brush.Surface"),
            new Pair("Accent button label", "Brush.AccentText", "Brush.Accent"),
            new Pair("Accent text on ordinary surface", "Brush.Accent", "Brush.Surface"),
            new Pair("Accent text on alternate surface", "Brush.Accent", "Brush.SurfaceAlt")
        };

        private sealed class Pair
        {
            public string Context { get; }
            public string Foreground { get; }
            public string Background { get; }

            public Pair(string context, string foreground, string background)
            {
                Context = context;
                Foreground = foreground;
                Background = background;
            }
        }
    }

    internal sealed class LibraryBrushRow
    {
        public string Key { get; }
        public string Color { get; }
        public string Kind { get; }
        public string Boundary { get; }

        public LibraryBrushRow(string key, string color, string kind, string boundary)
        {
            Key = key;
            Color = color;
            Kind = kind;
            Boundary = boundary;
        }
    }
}
