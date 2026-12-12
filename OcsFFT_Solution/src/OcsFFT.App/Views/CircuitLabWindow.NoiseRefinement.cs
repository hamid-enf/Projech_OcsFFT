using System;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private NoiseRefinementSettings ReadNoiseRefinementSettings(int initialPoints, int bands)
        {
            int levels;
            if (!int.TryParse(NoiseRefinementLevelsBox.Text, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out levels))
                throw new ArgumentException("Use 3..5 maximum refinement levels.");
            double relative = RuntimeNumber(NoiseRefinementRelativeBox.Text);
            double absolute = RuntimeNumber(NoiseRefinementAbsoluteBox.Text);
            return new NoiseRefinementSettings(initialPoints, levels, bands, relative, absolute);
        }
        private static string[] RefinedNoiseOutput(NoiseRefinementReport report, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            string refinementText = report.ToText(cancellation);
            string refinementCsv = report.ToCsv(cancellation);
            cancellation.ThrowIfCancellationRequested();
            string spectrumText = report.FinestSpectrum.ToText();
            string spectrumCsv = report.FinestSpectrum.ToCsv();
            cancellation.ThrowIfCancellationRequested();
            string bandsText = report.FinestBands.ToText();
            string bandsCsv = report.FinestBands.ToCsv();
            cancellation.ThrowIfCancellationRequested();
            return new[]
            {
                refinementText + "\nFINEST COMPLETED GRID\n" + spectrumText + "\n" + bandsText,
                refinementCsv + "\n# FINEST COMPLETED GRID\n" + spectrumCsv + "\n" + bandsCsv
            };
        }
    }
}
