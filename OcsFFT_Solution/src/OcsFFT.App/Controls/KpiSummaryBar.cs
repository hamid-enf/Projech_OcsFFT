// =====================================================================
// ENF OcsFFT — App / Controls / KpiSummaryBar.cs
// ---------------------------------------------------------------------
// 4-card KPI status summary bar (PASS / MARGINAL / VIOLATION badges)
// replacing buried technical-log numbers at the top of lab windows.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public enum KpiStatusKind
    {
        Neutral = 0,
        Pass = 1,
        Warning = 2,
        Violation = 3
    }

    public sealed class KpiSummaryBar : UniformGridWithColumns4
    {
    }

    public class UniformGridWithColumns4 : Grid
    {
        private readonly TextBlock[] _titles = new TextBlock[4];
        private readonly TextBlock[] _values = new TextBlock[4];
        private readonly Border[] _cards = new Border[4];

        public UniformGridWithColumns4()
        {
            Margin = new Thickness(0, 0, 0, 6);
            for (int i = 0; i < 4; i++)
            {
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var sp = new StackPanel();
                _titles[i] = new TextBlock { FontSize = 10, Opacity = 0.78, Text = "METRIC " + (i + 1) };
                _titles[i].SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextDim");
                _values[i] = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas"), Text = "—" };
                _values[i].SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
                sp.Children.Add(_titles[i]);
                sp.Children.Add(_values[i]);

                _cards[i] = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8, 5, 8, 5),
                    Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 3 ? 0 : 4, 0),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(64, 76, 96)),
                    Background = new SolidColorBrush(Color.FromArgb(40, 45, 55, 72)),
                    Child = sp
                };
                Grid.SetColumn(_cards[i], i);
                Children.Add(_cards[i]);
            }
        }

        public void SetCard(int index, string title, string value, KpiStatusKind status)
        {
            if (index < 0 || index >= 4) return;
            _titles[index].Text = title ?? "";
            _values[index].Text = value ?? "—";
            Color border = Color.FromRgb(74, 88, 110);
            Color fg = Color.FromRgb(226, 232, 240);
            if (status == KpiStatusKind.Pass) { border = Color.FromRgb(64, 200, 128); fg = Color.FromRgb(110, 235, 165); }
            else if (status == KpiStatusKind.Warning) { border = Color.FromRgb(240, 180, 60); fg = Color.FromRgb(255, 208, 102); }
            else if (status == KpiStatusKind.Violation) { border = Color.FromRgb(224, 92, 92); fg = Color.FromRgb(255, 130, 130); }
            _cards[index].BorderBrush = new SolidColorBrush(border);
            _values[index].Foreground = new SolidColorBrush(fg);
        }
    }
}
