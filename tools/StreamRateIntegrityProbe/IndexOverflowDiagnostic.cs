using System;
using Enf.OcsFFT.Core.Devices;

// Deliberately adversarial metadata, not a board capture. This diagnostic
// FAILS until the stream can avoid wrapped/negative index or gap accounting.
// It does not specify whether the eventual recovery retains or rejects data;
// that contract must explicitly preserve or report samples and uncertainty.
internal static class IndexOverflowDiagnostic
{
    public static int Main()
    {
        var device = new FakeDevice();
        var tap = new DeviceStreamSource(device, "CH1", 48000, 32);
        device.Push(long.MaxValue - 1, 48000, 1, 2, 3);
        device.Push(1, 48000, 4);
        Console.WriteLine("Synthetic frame: first=long.MaxValue-1, count=3; next first=1");
        Console.WriteLine("gapCount=" + tap.GapCount + " gapSamples=" + tap.GapSamples + " buffered=" + tap.BufferedCount);
        bool invalid = tap.GapSamples < 0;
        var values = new double[1]; long index;
        for (int i = 0; i < 4; i++)
        {
            int count = tap.GenerateIntoSegments(values, 1, out index);
            if (count == 0) break;
            Console.WriteLine("sample=" + values[0] + " returned index=" + index);
            if (index < 0) invalid = true;
        }
        tap.Dispose();
        if (invalid)
        {
            Console.WriteLine("FAIL: signed sample index or gap accounting wrapped; malformed metadata requires an explicit recovery contract");
            return 1;
        }
        Console.WriteLine("PASS: no negative index or negative gap observed in this adversarial fixture; broader recovery not established");
        return 0;
    }
}
