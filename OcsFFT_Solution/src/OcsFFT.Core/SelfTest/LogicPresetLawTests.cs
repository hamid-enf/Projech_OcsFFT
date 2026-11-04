// R575 (stream 3): the logic preset rates and the export word mask. Pure
// arithmetic — no device, no board, no pin.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LogicPresetLawTests
    {
        public static void Run()
        {
            SelfTest.Section("Logic preset rates and export mask (R575)");

            int[] presets = LogicLaws.PresetRatesHz;
            SelfTest.Check(presets != null && presets.Length >= 4,
                "R575: the preset rate table exists and is not a single value",
                "five presets");

            bool ascending = true;
            for (int i = 1; i < presets.Length; i++) if (presets[i] <= presets[i - 1]) ascending = false;
            SelfTest.Check(ascending && presets[0] > 0,
                "R575: the presets climb strictly and start above zero",
                "low " + presets[0] + " high " + presets[presets.Length - 1]);

            SelfTest.Check(LogicLaws.PresetRateAt(0) == presets[0]
                    && LogicLaws.PresetRateAt(presets.Length - 1) == presets[presets.Length - 1],
                "R575: the accessor returns the ends it advertises",
                "index 0 and the last index agree with the table");

            int exactOk = 0;
            for (int i = 0; i < presets.Length; i++)
                if (LogicLaws.ExactPresetIndex(presets[i]) == i) exactOk++;
            SelfTest.Check(exactOk == presets.Length,
                "R575: every preset maps back to its own index",
                exactOk + " of " + presets.Length);

            SelfTest.Check(LogicLaws.ExactPresetIndex(presets[0] + 1.0) == -1,
                "R575: a rate one hertz off a preset is not an exact match", "returns -1");

            int nearestOk = 0;
            for (int i = 0; i < presets.Length; i++)
                if (LogicLaws.NearestPresetIndex(presets[i] * 1.0001) == i) nearestOk++;
            SelfTest.Check(nearestOk == presets.Length,
                "R575: a rate a hair above a preset still snaps to it",
                nearestOk + " of " + presets.Length);

            SelfTest.Check(LogicLaws.NearestPresetIndex(0.001) == 0,
                "R575: a rate below the table snaps to the slowest preset", "index 0");

            SelfTest.Check(LogicLaws.NearestPresetIndex(presets[presets.Length - 1] * 100.0) == presets.Length - 1,
                "R575: a rate far above the table snaps to the fastest preset", "last index");

            SelfTest.Check(LogicLaws.ExportWordMask(new[] { true, false, true }, 3) == 5u,
                "R575: lanes zero and two export as the mask five", "0b101");

            SelfTest.Check(LogicLaws.ExportWordMask(new[] { false, false, false }, 3) == 0u,
                "R575: an empty lane set exports nothing", "0x0");

            SelfTest.Check(LogicLaws.ExportWordMask(new[] { true, true, true }, 3) == 7u,
                "R575: three set lanes export as seven", "0b111");

            SelfTest.Check(LogicLaws.ExportWordMask(new[] { true, true, true }, 0) == 0u,
                "R575: a lane count of zero masks everything out", "0x0");
        }
    }
}
