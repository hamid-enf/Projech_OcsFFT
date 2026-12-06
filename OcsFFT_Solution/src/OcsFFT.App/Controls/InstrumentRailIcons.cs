// Crisp, theme-aware instrument pictograms for the console's navigation rail.
// Geometries are deliberately vector-only: no font glyphs, emoji, DPI blur or
// image files per instrument. The busy/open LED is a separate live overlay.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Controls
{
    internal static class InstrumentRailIcons
    {
        internal static FrameworkElement Create(string id, Ellipse led)
        {
            var tile = new Grid { Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center };
            var plate = new Border
            {
                Width = 30, Height = 30,
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            plate.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
            plate.SetResourceReference(Border.BorderBrushProperty, "Brush.BorderStrong");
            tile.Children.Add(plate);

            var glyph = new Path
            {
                Data = Geometry.Parse(GeometryFor(id)),
                Width = 20, Height = 20,
                Stretch = Stretch.Uniform,
                Fill = Brushes.Transparent,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 0, 0),
                IsHitTestVisible = false
            };
            glyph.SetResourceReference(Shape.StrokeProperty, AccentFor(id));
            tile.Children.Add(glyph);

            // The existing state LED retains its UpdateRail ownership and
            // meaning; the icon is identity, NOT an extra busy indicator.
            led.Width = led.Height = 7;
            led.HorizontalAlignment = HorizontalAlignment.Right;
            led.VerticalAlignment = VerticalAlignment.Bottom;
            led.Margin = new Thickness(0, 0, 1, 1);
            led.StrokeThickness = 1;
            led.SetResourceReference(Shape.FillProperty, "Brush.Accent");
            led.SetResourceReference(Shape.StrokeProperty, "Brush.Surface");
            tile.Children.Add(led);
            return tile;
        }

        private static string AccentFor(string id)
        {
            switch (id)
            {
                case WorkbenchInstruments.Console:
                case WorkbenchInstruments.Dashboard:
                case WorkbenchInstruments.Can:
                case WorkbenchInstruments.Oscilloscope:
                case WorkbenchInstruments.SignalLab: return "Brush.Rx";
                case WorkbenchInstruments.ArbEditor:
                case WorkbenchInstruments.DigitalScope:
                case WorkbenchInstruments.Modulation:
                case WorkbenchInstruments.PolyPhase:
                case WorkbenchInstruments.NativeChartLab: return "Brush.Accent";
                case WorkbenchInstruments.MixedSignal:
                case WorkbenchInstruments.FftAnalyzer:
                case WorkbenchInstruments.Spectrogram:
                case WorkbenchInstruments.DspDigitalLab:
                case WorkbenchInstruments.Scalogram:
                case WorkbenchInstruments.Correlation: return "Brush.Wire";
                case WorkbenchInstruments.MeasurementSuite:
                case WorkbenchInstruments.PartsVault:
                case WorkbenchInstruments.LogicAnalyzer:
                case WorkbenchInstruments.LabPlayer: return "Brush.Success";
                case WorkbenchInstruments.EyeJitter:
                case WorkbenchInstruments.TestSequences:
                case WorkbenchInstruments.Motor:
                case WorkbenchInstruments.RoboticsLab: return "Brush.Warning";
                case WorkbenchInstruments.FraBode:
                case WorkbenchInstruments.DspAnalogLab:
                case WorkbenchInstruments.RfLab:
                case WorkbenchInstruments.RfVna:
                case WorkbenchInstruments.Impedance:
                case WorkbenchInstruments.PowerProfiler:
                case WorkbenchInstruments.AcPower:
                case WorkbenchInstruments.Aetherion: return "Brush.Tx";
                default: return "Brush.Accent";
            }
        }

        // Native 24x24 coordinates. A distinct, recognizable line drawing for
        // each visible catalog entry; do not overload the provenance badge.
        private static string GeometryFor(string id)
        {
            switch (id)
            {
                case WorkbenchInstruments.Console:
                    return "M 3,4 L 21,4 21,20 3,20 Z M 6,9 L 10,12 6,15 M 12,16 L 18,16";
                case WorkbenchInstruments.Dashboard:
                    return "M 3,19 L 21,19 M 5,15 L 5,11 8,11 8,15 M 11,15 L 11,6 14,6 14,15 M 17,15 L 17,9 20,9 20,15";
                case WorkbenchInstruments.SignalLab:
                    return "M 2,12 L 6,12 8,5 11,18 14,8 17,12 22,12";
                case WorkbenchInstruments.ArbEditor:
                    return "M 3,19 L 21,19 M 4,14 L 8,8 12,14 16,7 20,11 M 18,3 L 21,3 21,6";
                case WorkbenchInstruments.Oscilloscope:
                    return "M 2,4 L 22,4 22,19 2,19 Z M 4,12 L 7,12 9,7 12,17 15,10 18,12 20,12";
                case WorkbenchInstruments.DigitalScope:
                    return "M 2,16 L 5,16 5,7 9,7 9,16 13,16 13,7 17,7 17,16 22,16";
                case WorkbenchInstruments.MixedSignal:
                    return "M 2,9 L 6,9 8,5 11,13 14,9 22,9 M 2,18 L 6,18 6,14 10,14 10,18 15,18 15,14 19,14 19,18 22,18";
                case WorkbenchInstruments.MeasurementSuite:
                    return "M 3,20 L 3,4 21,4 21,20 Z M 6,15 L 9,11 12,14 17,7 M 15,7 L 18,7 18,10";
                case WorkbenchInstruments.FftAnalyzer:
                    return "M 2,20 L 22,20 M 4,19 L 4,13 M 7,19 L 7,9 M 10,19 L 10,4 M 13,19 L 13,11 M 16,19 L 16,7 M 19,19 L 19,15";
                case WorkbenchInstruments.Spectrogram:
                    return "M 3,4 L 21,4 21,20 3,20 Z M 7,5 L 7,19 M 11,5 L 11,19 M 15,5 L 15,19 M 19,5 L 19,19 M 4,10 L 20,10 M 4,15 L 20,15";
                case WorkbenchInstruments.EyeJitter:
                    return "M 2,12 C 7,4 17,4 22,12 C 17,20 7,20 2,12 M 6,12 C 9,8 15,8 18,12 C 15,16 9,16 6,12";
                case WorkbenchInstruments.FraBode:
                    return "M 3,19 L 21,19 M 4,16 L 8,14 12,10 16,7 21,6 M 5,12 L 8,9 12,12 16,15 20,15";
                case WorkbenchInstruments.DspAnalogLab:
                    return "M 4,4 L 12,12 4,20 Z M 12,12 L 21,12 M 7,9 L 9,9 M 7,15 L 9,15 M 2,9 L 4,9 M 2,15 L 4,15";
                case WorkbenchInstruments.DspDigitalLab:
                case WorkbenchInstruments.DspLab:
                    return "M 2,16 L 5,16 5,7 9,7 9,16 13,16 13,7 17,7 17,16 22,16";
                case WorkbenchInstruments.RfLab:
                    return "M 12,20 L 12,7 M 7,20 L 17,20 M 10,7 L 12,4 14,7 M 7,8 C 3,11 3,15 7,18 M 17,8 C 21,11 21,15 17,18 M 5,5 C 0,9 0,17 5,20 M 19,5 C 24,9 24,17 19,20";
                case WorkbenchInstruments.RfVna:
                    return "M 3,5 L 9,5 9,19 3,19 Z M 15,5 L 21,5 21,19 15,19 Z M 9,12 L 15,12 M 11,9 L 14,12 11,15 M 5,9 L 7,11 5,13";
                case WorkbenchInstruments.PartsVault:
                    return "M 3,7 L 21,7 21,20 3,20 Z M 7,7 L 7,20 M 13,7 L 13,20 M 3,12 L 21,12 M 7,4 L 17,4 M 15,15 L 18,15";
                case WorkbenchInstruments.Correlation:
                    return "M 2,18 L 6,10 9,14 13,5 17,12 22,7 M 2,21 L 22,21 M 5,5 L 5,7 M 16,17 L 16,19";
                case WorkbenchInstruments.Modulation:
                    return "M 3,3 L 3,21 21,21 M 7,17 L 9,14 M 12,9 L 14,7 M 17,15 L 19,12 M 7,7 L 9,9 M 15,17 L 18,18";
                case WorkbenchInstruments.Impedance:
                    return "M 2,12 L 5,12 7,8 10,16 13,8 16,16 18,12 22,12 M 4,19 L 20,19";
                case WorkbenchInstruments.Scalogram:
                    return "M 2,19 C 5,19 5,5 8,5 C 11,5 11,19 14,19 C 17,19 17,9 20,9 L 22,9 M 2,22 L 22,22";
                case WorkbenchInstruments.LogicAnalyzer:
                    return "M 3,3 L 3,20 M 8,3 L 8,20 M 13,3 L 13,20 M 18,3 L 18,20 M 2,17 L 5,17 M 7,8 L 10,8 M 12,13 L 15,13 M 17,6 L 21,6";
                case WorkbenchInstruments.TestSequences:
                    return "M 5,3 L 19,3 19,21 5,21 Z M 8,8 L 10,10 14,6 M 8,15 L 10,17 15,12";
                case WorkbenchInstruments.Aetherion:
                    return "M 2,13 C 5,13 5,7 8,7 C 11,7 11,17 14,17 C 17,17 17,11 22,11 M 12,2 L 9,8 13,8 11,14 16,7 12,7 Z";
                case WorkbenchInstruments.PowerProfiler:
                    return "M 12,2 L 6,13 11,13 9,22 19,10 14,10 17,2 Z";
                case WorkbenchInstruments.AcPower:
                    return "M 2,12 C 5,4 8,4 11,12 C 14,20 17,20 22,12 M 12,3 L 12,7 M 12,17 L 12,21";
                case WorkbenchInstruments.PolyPhase:
                    return "M 2,12 C 5,5 8,5 11,12 M 2,16 C 5,9 8,9 11,16 M 11,12 C 14,5 17,5 22,12 M 11,16 C 14,9 17,9 22,16 M 3,20 L 21,20";
                case WorkbenchInstruments.Motor:
                    return "M 4,6 L 20,6 20,18 4,18 Z M 8,6 L 8,18 M 16,6 L 16,18 M 10,12 L 12,9 14,12 12,15 Z";
                case WorkbenchInstruments.Can:
                    return "M 3,7 L 8,7 11,12 8,17 3,17 Z M 21,7 L 16,7 13,12 16,17 21,17 Z M 10,12 L 14,12";
                case WorkbenchInstruments.LabPlayer:
                    return "M 3,4 L 21,4 21,20 3,20 Z M 9,8 L 17,12 9,16 Z";
                case WorkbenchInstruments.RoboticsLab:
                    return "M 4,21 L 20,21 M 7,21 L 7,17 11,15 13,11 17,10 M 17,10 L 17,6 20,6 20,11 17,11 M 11,15 L 9,9 6,9 M 9,9 L 11,5 14,6";
                case WorkbenchInstruments.NativeChartLab:
                    return "M 3,20 L 3,4 21,4 21,20 Z M 5,16 L 8,12 11,14 15,8 19,10 M 15,5 L 19,5";
                default:
                    return "M 3,4 L 21,4 21,20 3,20 Z M 6,12 L 18,12";
            }
        }
    }
}
