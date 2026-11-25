using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Capture;

// Emits synthetic inputs and the production mapper's outputs. The separate
// Python verifier computes its own expected set/window mapping.
internal static class MappingOracle
{
    internal static int Emit()
    {
        var random = new Random(26029);
        Console.WriteLine("D26-MAP-V1");
        for (int caseNo = 0; caseNo < 2000; caseNo++)
        {
            int count = random.Next(0, 101);
            int start = random.Next(0, count + 1);
            int length = random.Next(0, count - start + 1);
            int gapCount = random.Next(0, 20);
            var indices = new int[gapCount];
            for (int i = 0; i < indices.Length; i++) indices[i] = random.Next(0, count + 1);
            Array.Sort(indices);
            var gaps = new CaptureGap[gapCount];
            long total = 0;
            var input = new StringBuilder();
            for (int i = 0; i < gaps.Length; i++)
            {
                long missing = random.Next(1, 101);
                gaps[i] = new CaptureGap(indices[i], missing);
                total += missing;
                if (i > 0) input.Append(',');
                input.Append(indices[i].ToString(CultureInfo.InvariantCulture)).Append(':')
                     .Append(missing.ToString(CultureInfo.InvariantCulture));
            }
            var capture = new CaptureData { Samples = null, Gaps = gaps, GapsTotalMissing = total };
            int[] mapped = CaptureGapBoundaries.ForWindow(capture, count, start, length);
            var actual = new StringBuilder();
            for (int i = 0; i < mapped.Length; i++)
            {
                if (i > 0) actual.Append(',');
                actual.Append(mapped[i].ToString(CultureInfo.InvariantCulture));
            }
            Console.WriteLine("{0}|{1}|{2}|{3}|{4}|{5}", caseNo, count, start, length, input, actual);
        }
        return 0;
    }
}
