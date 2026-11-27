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
            SelfTestHost.Section("Logic preset rates and export mask (R575)");

            int[] presets = LogicLaws.PresetRatesHz;
            SelfTestHost.Check(presets != null && presets.Length >= 4,
                "R575: the preset rate table exists and is not a single value",
                "five presets");

            bool allPositive = true;
            int maxRate = presets[0], minRate = presets[0];
            for (int i = 0; i < presets.Length; i++)
            {
                if (presets[i] > maxRate) maxRate = presets[i];
                if (presets[i] < minRate) minRate = presets[i];
                if (presets[i] <= 0) allPositive = false;
            }
            SelfTestHost.Check(allPositive && minRate > 0 && maxRate >= 1000000
                    && presets[presets.Length - 1] == minRate,
                "R575: every preset is a positive rate, the table reaches a megahertz and ends slowest",
                "max " + maxRate + " min " + minRate + " last " + presets[presets.Length - 1]);

            SelfTestHost.Check(LogicLaws.PresetRateAt(0) == presets[0]
                    && LogicLaws.PresetRateAt(presets.Length - 1) == presets[presets.Length - 1],
                "R575: the accessor returns the ends it advertises",
                "index 0 and the last index agree with the table");

            int exactOk = 0;
            for (int i = 0; i < presets.Length; i++)
                if (LogicLaws.ExactPresetIndex(presets[i]) == i) exactOk++;
            SelfTestHost.Check(exactOk == presets.Length,
                "R575: every preset maps back to its own index",
                exactOk + " of " + presets.Length);

            SelfTestHost.Check(LogicLaws.ExactPresetIndex(presets[0] + 1.0) == -1,
                "R575: a rate one hertz off a preset is not an exact match", "returns -1");

            int nearestOk = 0;
            for (int i = 0; i < presets.Length; i++)
                if (LogicLaws.NearestPresetIndex(presets[i] * 1.0001) == i) nearestOk++;
            SelfTestHost.Check(nearestOk == presets.Length,
                "R575: a rate a hair above a preset still snaps to it",
                nearestOk + " of " + presets.Length);

            int below = LogicLaws.NearestPresetIndex(presets[presets.Length - 1] / 100.0);
            SelfTestHost.Check(below >= 0 && presets[below] == minRate,
                "R575: a rate below the slowest preset snaps to the slowest rate",
                "index " + below + " -> " + (below >= 0 ? presets[below].ToString() : "none"));

            int above = LogicLaws.NearestPresetIndex(presets[0] * 100.0);
            SelfTestHost.Check(above >= 0 && presets[above] == maxRate,
                "R575: a rate far above the fastest preset snaps to the fastest rate",
                "index " + above + " -> " + (above >= 0 ? presets[above].ToString() : "none"));

            SelfTestHost.Check(LogicLaws.ExportWordMask(new[] { true, false, true }, 3) == 5u,
                "R575: lanes zero and two export as the mask five", "0b101");

            SelfTestHost.Check(LogicLaws.ExportWordMask(new[] { false, false, false }, 3) == 0u,
                "R575: an empty lane set exports nothing", "0x0");

            SelfTestHost.Check(LogicLaws.ExportWordMask(new[] { true, true, true }, 3) == 7u,
                "R575: three set lanes export as seven", "0b111");

            SelfTestHost.Check(LogicLaws.ExportWordMask(new[] { true, true, true }, 0) == 0u,
                "R575: a lane count of zero masks everything out", "0x0");

            int accessorOk = 0;
            for (int i = 0; i < presets.Length; i++)
                if (LogicLaws.PresetRateAt(i) == presets[i]) accessorOk++;
            SelfTestHost.Check(accessorOk == presets.Length,
                "R578: the accessor agrees with the table on every cell",
                accessorOk + " of " + presets.Length + " cells");

            bool distinct = true;
            for (int i = 0; i < presets.Length; i++)
                for (int j = i + 1; j < presets.Length; j++)
                    if (presets[i] == presets[j]) distinct = false;
            SelfTestHost.Check(distinct,
                "R578: no preset rate appears twice", presets.Length + " distinct entries");

            bool[] sixteen = new bool[16];
            for (int i = 0; i < sixteen.Length; i++) sixteen[i] = true;
            SelfTestHost.Check(LogicLaws.ExportWordMask(sixteen, 16) == 0xffffu,
                "R578: sixteen set lanes export as the full word", "0xFFFF");

            SelfTestHost.Check(LogicLaws.ExportWordMask(new bool[0], 0) == 0u,
                "R578: an empty lane array exports nothing", "0x0");
        }
    }
}
