// =====================================================================
// ENF OcsFFT — App / Lab / WorkbenchAppearanceCatalog.cs
// ---------------------------------------------------------------------
// Presentation-only catalogue for the virtual electronics workbench.
// Surface materials and viewport backdrops are intentionally independent
// from the circuit document and the electrical solver.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Lab
{
    public sealed class WorkbenchSurfaceAppearance
    {
        public Color DeskTop { get; private set; }
        public Color DeskEdge { get; private set; }
        public Color Mat { get; private set; }
        public Color MatTrim { get; private set; }
        public Color MatGrid { get; private set; }
        public Color Feet { get; private set; }
        public double DeskSpecularPower { get; private set; }
        public double EdgeSpecularPower { get; private set; }

        public WorkbenchSurfaceAppearance(Color deskTop, Color deskEdge,
            Color mat, Color matTrim, Color matGrid, Color feet,
            double deskSpecularPower, double edgeSpecularPower)
        {
            DeskTop = deskTop;
            DeskEdge = deskEdge;
            Mat = mat;
            MatTrim = matTrim;
            MatGrid = matGrid;
            Feet = feet;
            DeskSpecularPower = Math.Max(2.0, Math.Min(96.0, deskSpecularPower));
            EdgeSpecularPower = Math.Max(2.0, Math.Min(96.0, edgeSpecularPower));
        }
    }

    public sealed class WorkbenchSurfacePreset
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public Color DeskTop { get; private set; }
        public Color DeskEdge { get; private set; }
        public Color Mat { get; private set; }
        public Color MatTrim { get; private set; }
        public Color MatGrid { get; private set; }
        public Color Feet { get; private set; }
        public double DeskSpecularPower { get; private set; }
        public double EdgeSpecularPower { get; private set; }
        private Brush _previewBrush;

        public Brush PreviewBrush
        {
            get
            {
                if (_previewBrush == null)
                {
                    var drawing=new DrawingGroup();
                    using(var dc=drawing.Open())
                    {
                        dc.DrawRectangle(new SolidColorBrush(DeskTop),null,new Rect(0,0,64,36));
                        dc.DrawRoundedRectangle(new SolidColorBrush(Mat),new Pen(new SolidColorBrush(MatTrim),.7),new Rect(4,5,56,27),2,2);
                        var grid=new Pen(new SolidColorBrush(MatGrid),.25);
                        for(int i=1;i<7;i++) dc.DrawLine(grid,new Point(4+i*8,5),new Point(4+i*8,32));
                        for(int i=1;i<4;i++) dc.DrawLine(grid,new Point(4,5+i*7),new Point(60,5+i*7));
                        dc.DrawRectangle(new SolidColorBrush(DeskEdge),null,new Rect(0,33,64,3));
                    }
                    var brush=new DrawingBrush(drawing); brush.Freeze(); _previewBrush=brush;
                }
                return _previewBrush;
            }
        }

        public WorkbenchSurfacePreset(string id, string name, Color deskTop,
            Color deskEdge, Color mat, Color matTrim, Color matGrid, Color feet,
            double deskSpecularPower, double edgeSpecularPower)
        {
            Id = id;
            Name = name;
            DeskTop = deskTop;
            DeskEdge = deskEdge;
            Mat = mat;
            MatTrim = matTrim;
            MatGrid = matGrid;
            Feet = feet;
            DeskSpecularPower = deskSpecularPower;
            EdgeSpecularPower = edgeSpecularPower;
        }

        public WorkbenchSurfaceAppearance CreateAppearance()
        {
            return new WorkbenchSurfaceAppearance(DeskTop, DeskEdge, Mat,
                MatTrim, MatGrid, Feet, DeskSpecularPower, EdgeSpecularPower);
        }

        public WorkbenchSurfaceAppearance CreateAppearance(Color? deskTop,
            Color? deskEdge, Color? mat, Color? matTrim)
        {
            return new WorkbenchSurfaceAppearance(
                deskTop ?? DeskTop, deskEdge ?? DeskEdge, mat ?? Mat,
                matTrim ?? MatTrim, MatGrid, Feet,
                DeskSpecularPower, EdgeSpecularPower);
        }
    }

    public sealed class WorkbenchBackgroundPreset
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public Color Top { get; private set; }
        public Color Bottom { get; private set; }
        public Color Grid { get; private set; }
        public double GridOpacity { get; private set; }
        public double GridSpacing { get; private set; }
        private Brush _previewBrush;

        public Brush PreviewBrush
        {
            get
            {
                if (_previewBrush == null)
                {
                    var drawing=new DrawingGroup();
                    using(var dc=drawing.Open())
                    {
                        dc.DrawRectangle(CreateGradientBrush(null,null),null,new Rect(0,0,64,36));
                        var pen=new Pen(new SolidColorBrush(Color.FromArgb(85,Grid.R,Grid.G,Grid.B)),.5);
                        dc.DrawLine(pen,new Point(0,20),new Point(64,20));
                        for(int i=-2;i<=2;i++) dc.DrawLine(pen,new Point(32+i*5,20),new Point(32+i*20,36));
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(35,Grid.R,Grid.G,Grid.B)),null,new Rect(5,4,14,12));
                    }
                    var brush=new DrawingBrush(drawing); brush.Freeze(); _previewBrush=brush;
                }
                return _previewBrush;
            }
        }

        public WorkbenchBackgroundPreset(string id, string name, Color top,
            Color bottom, Color grid, double gridOpacity, double gridSpacing)
        {
            Id = id;
            Name = name;
            Top = top;
            Bottom = bottom;
            Grid = grid;
            GridOpacity = Math.Max(0.0, Math.Min(1.0, gridOpacity));
            GridSpacing = Math.Max(16.0, Math.Min(96.0, gridSpacing));
        }

        public Brush CreateGradientBrush(Color? topOverride, Color? bottomOverride)
        {
            Color top = topOverride ?? Top;
            Color bottom = bottomOverride ?? Bottom;
            var brush = new LinearGradientBrush(
                top, bottom, new Point(0.12, 0.0), new Point(0.92, 1.0))
            {
                MappingMode = BrushMappingMode.RelativeToBoundingBox,
                SpreadMethod = GradientSpreadMethod.Pad
            };
            brush.Freeze();
            return brush;
        }

        public Brush CreateGridBrush()
        {
            var lines = new GeometryGroup();
            double extent = GridSpacing;
            lines.Children.Add(new LineGeometry(new Point(0.0, 0.0),
                new Point(extent, 0.0)));
            lines.Children.Add(new LineGeometry(new Point(0.0, 0.0),
                new Point(0.0, extent)));

            var pen = new Pen(new SolidColorBrush(Grid), 0.8);
            pen.Freeze();
            var drawing = new GeometryDrawing(null, pen, lines);
            drawing.Freeze();

            var brush = new DrawingBrush(drawing)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0.0, 0.0, extent, extent),
                ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0.0, 0.0, extent, extent),
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                Opacity = GridOpacity
            };
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>
    /// Twenty curated bench finishes and ten viewport environments. The palette
    /// favours low-glare, moderate-saturation ESD work surfaces; the background
    /// palette is deliberately quieter so component silhouettes and wire colours
    /// retain visual priority.
    /// </summary>
    public static class WorkbenchAppearanceCatalog
    {
        public static readonly IReadOnlyList<WorkbenchSurfacePreset> Surfaces =
            Array.AsReadOnly(new[]
            {
                new WorkbenchSurfacePreset("carbon-esd", "01 · Carbon ESD",
                    C(48, 56, 63), C(25, 32, 38), C(38, 48, 53), C(70, 91, 94), C(53, 67, 70), C(18, 22, 26), 12, 24),
                new WorkbenchSurfacePreset("midnight-blue", "02 · Midnight Blue",
                    C(38, 52, 72), C(21, 31, 47), C(35, 48, 63), C(66, 91, 118), C(49, 68, 87), C(17, 24, 34), 14, 28),
                new WorkbenchSurfacePreset("slate-industrial", "03 · Industrial Slate",
                    C(86, 94, 99), C(45, 53, 58), C(61, 70, 74), C(111, 125, 129), C(83, 94, 97), C(32, 38, 42), 10, 22),
                new WorkbenchSurfacePreset("ocean-teal", "04 · Ocean Teal",
                    C(43, 76, 80), C(22, 43, 48), C(35, 61, 64), C(67, 109, 108), C(51, 84, 83), C(16, 29, 32), 13, 26),
                new WorkbenchSurfacePreset("walnut", "05 · Dark Walnut",
                    C(91, 64, 49), C(48, 34, 29), C(55, 47, 42), C(123, 87, 65), C(82, 61, 49), C(30, 24, 21), 17, 32),
                new WorkbenchSurfacePreset("maple", "06 · Natural Maple",
                    C(177, 143, 101), C(103, 76, 52), C(90, 83, 70), C(169, 135, 96), C(125, 106, 82), C(52, 40, 30), 18, 34),
                new WorkbenchSurfacePreset("arctic-alloy", "07 · Arctic Alloy",
                    C(139, 151, 158), C(74, 88, 98), C(105, 119, 124), C(186, 197, 197), C(145, 159, 159), C(50, 59, 65), 24, 40),
                new WorkbenchSurfacePreset("forest-esd", "08 · Forest ESD",
                    C(50, 72, 60), C(25, 42, 34), C(39, 57, 48), C(77, 108, 80), C(58, 81, 61), C(17, 27, 21), 11, 24),
                new WorkbenchSurfacePreset("olive-field", "09 · Olive Field",
                    C(91, 96, 63), C(47, 54, 35), C(65, 72, 49), C(128, 132, 85), C(96, 103, 67), C(31, 35, 22), 12, 26),
                new WorkbenchSurfacePreset("sandstone", "10 · Sandstone",
                    C(160, 143, 116), C(93, 79, 62), C(112, 103, 85), C(192, 172, 137), C(146, 129, 101), C(50, 43, 34), 14, 28),
                new WorkbenchSurfacePreset("copper-workshop", "11 · Copper Workshop",
                    C(105, 68, 53), C(54, 35, 30), C(65, 53, 48), C(154, 97, 69), C(108, 71, 54), C(34, 24, 20), 22, 40),
                new WorkbenchSurfacePreset("burgundy-lab", "12 · Burgundy Lab",
                    C(79, 48, 60), C(42, 26, 36), C(54, 41, 48), C(123, 77, 91), C(87, 58, 71), C(26, 17, 22), 13, 28),
                new WorkbenchSurfacePreset("cobalt-bench", "13 · Cobalt Bench",
                    C(44, 64, 105), C(23, 36, 68), C(36, 51, 78), C(77, 105, 157), C(55, 78, 118), C(16, 24, 45), 15, 30),
                new WorkbenchSurfacePreset("violet-instrument", "14 · Violet Instrument",
                    C(73, 62, 91), C(37, 32, 54), C(51, 47, 66), C(112, 95, 137), C(80, 68, 103), C(23, 20, 34), 14, 28),
                new WorkbenchSurfacePreset("pearl-ceramic", "15 · Pearl Ceramic",
                    C(190, 191, 183), C(112, 117, 116), C(133, 139, 135), C(218, 219, 208), C(173, 177, 168), C(62, 66, 64), 20, 36),
                new WorkbenchSurfacePreset("warm-concrete", "16 · Warm Concrete",
                    C(127, 119, 108), C(66, 62, 56), C(83, 83, 77), C(159, 146, 127), C(121, 113, 99), C(41, 39, 35), 10, 22),
                new WorkbenchSurfacePreset("graphite-orange", "17 · Graphite / Amber",
                    C(56, 59, 62), C(27, 31, 35), C(42, 47, 49), C(163, 111, 54), C(109, 78, 43), C(17, 20, 22), 18, 34),
                new WorkbenchSurfacePreset("titanium-red", "18 · Titanium / Signal Red",
                    C(112, 119, 124), C(53, 61, 67), C(76, 82, 86), C(165, 70, 65), C(117, 63, 61), C(32, 37, 41), 22, 38),
                new WorkbenchSurfacePreset("precision-green", "19 · Metrology Green",
                    C(65, 82, 74), C(31, 46, 40), C(48, 63, 55), C(108, 140, 114), C(77, 104, 85), C(19, 30, 25), 14, 28),
                new WorkbenchSurfacePreset("studio-cream", "20 · Studio Cream",
                    C(174, 160, 139), C(92, 82, 70), C(113, 112, 101), C(204, 187, 160), C(158, 143, 119), C(48, 43, 37), 18, 32)
            });

        public static readonly IReadOnlyList<WorkbenchBackgroundPreset> Backgrounds =
            Array.AsReadOnly(new[]
            {
                new WorkbenchBackgroundPreset("midnight-studio", "01 · Midnight Studio",
                    C(19, 27, 38), C(34, 44, 57), C(127, 153, 177), 0.22, 44),
                new WorkbenchBackgroundPreset("deep-navy", "02 · Deep Navy",
                    C(11, 28, 52), C(23, 52, 81), C(91, 145, 190), 0.20, 48),
                new WorkbenchBackgroundPreset("graphite-gradient", "03 · Graphite Gradient",
                    C(28, 33, 39), C(57, 64, 71), C(151, 163, 173), 0.18, 42),
                new WorkbenchBackgroundPreset("blueprint", "04 · Blueprint",
                    C(12, 44, 73), C(18, 70, 102), C(111, 176, 205), 0.28, 36),
                new WorkbenchBackgroundPreset("twilight-violet", "05 · Twilight Violet",
                    C(36, 29, 55), C(63, 45, 81), C(160, 132, 185), 0.20, 46),
                new WorkbenchBackgroundPreset("forest-night", "06 · Forest Night",
                    C(17, 39, 34), C(34, 64, 52), C(113, 164, 129), 0.19, 44),
                new WorkbenchBackgroundPreset("warm-studio", "07 · Warm Studio",
                    C(52, 39, 31), C(82, 61, 45), C(178, 143, 111), 0.17, 52),
                new WorkbenchBackgroundPreset("arctic-mist", "08 · Arctic Mist",
                    C(117, 133, 144), C(73, 91, 104), C(224, 235, 239), 0.24, 48),
                new WorkbenchBackgroundPreset("soft-pearl", "09 · Soft Pearl",
                    C(224, 230, 232), C(177, 190, 197), C(74, 91, 101), 0.16, 52),
                new WorkbenchBackgroundPreset("aurora-dusk", "10 · Aurora Dusk",
                    C(21, 47, 63), C(57, 48, 78), C(101, 190, 174), 0.22, 40)
            });

        public static WorkbenchSurfacePreset FindSurface(string id)
        {
            for (int i = 0; i < Surfaces.Count; i++)
                if (string.Equals(Surfaces[i].Id, id, StringComparison.Ordinal))
                    return Surfaces[i];
            return Surfaces[0];
        }

        public static WorkbenchBackgroundPreset FindBackground(string id)
        {
            for (int i = 0; i < Backgrounds.Count; i++)
                if (string.Equals(Backgrounds[i].Id, id, StringComparison.Ordinal))
                    return Backgrounds[i];
            return Backgrounds[0];
        }

        private static Color C(byte r, byte g, byte b)
        {
            return Color.FromRgb(r, g, b);
        }
    }
}
