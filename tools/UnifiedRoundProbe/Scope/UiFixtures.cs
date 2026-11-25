// Small, explicitly synthetic captures for the later interactive Windows UI
// check. They are written only inside a new GUID-named subdirectory.
using System;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

internal static class UiFixtures
{
    private static CaptureData Capture(double[] samples)
    {
        return new CaptureData { Samples = samples, SampleRateHz = 10,
            CreatedUtc = DateTime.UtcNow, SourceType = "synthetic-unified-ui-fixture" };
    }

    internal static int Emit(string baseDirectory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(baseDirectory)) throw new ArgumentException("Fixture destination is empty.");
            string directory = Path.Combine(Path.GetFullPath(baseDirectory), "synthetic-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Fixture directory already exists.");
            Directory.CreateDirectory(directory);

            var scope = new double[128];
            for (int k = 0; k < scope.Length; k++) scope[k] = Math.Sin(k * Math.PI / 16.0);
            CaptureData gap = Capture((double[])scope.Clone());
            gap.Gaps = new[] { new CaptureGap(64, 3) }; gap.GapsTotalMissing = 3;
            string gapFile = Path.Combine(directory, "scope-gap.enfcap");
            CaptureFile.Save(gapFile, gap);
            CaptureFile.Save(Path.Combine(directory, "scope-clean.enfcap"), Capture(scope));

            var v = new double[20]; var i = new double[20];
            for (int k = 0; k < 20; k++)
            {
                v[k] = k < 3 ? 1 : k < 15 ? 9 : 1;
                i[k] = k < 5 ? 3 : k < 13 ? 0 : 3;
            }
            string voltageFile = Path.Combine(directory, "power-voltage.enfcap");
            string currentFile = Path.Combine(directory, "power-current.enfcap");
            CaptureFile.Save(voltageFile, Capture(v));
            CaptureFile.Save(currentFile, Capture(i));

            CaptureData loadedGap = CaptureFile.Load(gapFile);
            if (loadedGap.Gaps.Length != 1 || loadedGap.Gaps[0].Index != 64 || loadedGap.Gaps[0].Missing != 3)
                throw new InvalidDataException("Synthetic scope gap did not round-trip.");
            SwitchingDetectedPair result = SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(
                CaptureFile.Load(voltageFile), CaptureFile.Load(currentFile), "", true,
                new SwitchingSampleWindow(10, 17), new SwitchingSampleWindow(0, 7),
                5, 1.5, 0, 100, CancellationToken.None);
            if (result.On.Window.FirstIndex != 12 || result.On.Window.LastIndex != 16
                || result.Off.Window.FirstIndex != 2 || result.Off.Window.LastIndex != 6
                || Math.Abs(result.Energy.OnWindow.SignedEnergyJoules - 5.85) > 1e-9
                || Math.Abs(result.Energy.OffWindow.SignedEnergyJoules - 5.55) > 1e-9)
                throw new InvalidDataException("Synthetic Power fixture did not round-trip as expected.");
            Console.WriteLine("UI FIXTURES: " + directory);
            Console.WriteLine("Four synthetic files only. They are not physical captures or calibration data.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("UI FIXTURES ERROR: " + ex);
            return 1;
        }
    }
}
