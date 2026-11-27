// R572 (SL-13, and the numeric half of SL-05): the live budget is arithmetic,
// so it can be pinned without a DispatcherTimer. Time is never faked here: the
// only quantities are points per tick and the capacity they imply.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LiveBudgetAndRateCeilingTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Live budget and rate ceiling (R572/SL-13)");

            SelfTestHost.Check(StreamDrain.MinPointsPerTick == 1000 && StreamDrain.MaxPointsPerTick == 200000
                    && StreamDrain.SlicePointsPerPull == 4096 && StreamDrain.CatchUpTicks == 3.0,
                "R572: the budget constants are the declared ones",
                "min 1000, max 200000, slice 4096, catch up 3 ticks");

            SelfTestHost.Check(StreamDrain.SlicePointsPerPull <= StreamDrain.MaxPointsPerTick,
                "R572: one pull can never exceed what a whole tick may carry",
                "4096 inside 200000");

            double tiny = StreamDrain.PointsPerTick(0.5, 15.625);
            SelfTestHost.Check(tiny == StreamDrain.MinPointsPerTick,
                "R572: a rate too small for one tick still carries the minimum batch",
                "0.5 S/s -> " + tiny.ToString("F0") + " points");

            double huge = StreamDrain.PointsPerTick(50000000.0, 15.625);
            SelfTestHost.Check(huge == StreamDrain.MaxPointsPerTick,
                "R572: an impossible rate is clamped at the ceiling instead of asked for",
                "50 MS/s -> " + huge.ToString("F0") + " points");

            double mid = StreamDrain.PointsPerTick(100000.0, 15.625);
            double bare = 100000.0 * 0.015625;
            SelfTestHost.Check(Math.Abs(mid / bare - StreamDrain.CatchUpTicks) < 0.01,
                "R572: the batch carries exactly the catch-up factor over rate times tick",
                "100 kS/s at 15.625 ms -> " + mid.ToString("F1") + " = " + (mid / bare).ToString("F3") + " x " + bare.ToString("F1"));

            double[] rates = { 1000.0, 10000.0, 48000.0, 100000.0, 500000.0, 1000000.0 };
            bool monotonic = true;
            double previous = -1.0;
            foreach (double r in rates)
            {
                double points = StreamDrain.PointsPerTick(r, 15.625);
                if (points < previous) monotonic = false;
                previous = points;
            }
            SelfTestHost.Check(monotonic,
                "R572: the batch never shrinks when the rate grows",
                "six rates from 1 kS/s to 1 MS/s climb monotonically");

            bool covers = true;
            foreach (double r in new[] { 2000.0, 20000.0, 200000.0 })
            {
                double points = StreamDrain.PointsPerTick(r, 15.625);
                double capacity = StreamDrain.DrainCapacityHz((int)points, 15.625);
                if (capacity < r * 0.999) covers = false;
            }
            SelfTestHost.Check(covers,
                "R572: the capacity implied by the batch covers the rate that asked for it",
                "three rates, capacity never below demand");

            bool debtHeadroom = true;
            foreach (double r in new[] { 5000.0, 50000.0, 500000.0 })
            {
                double debt = StreamDrain.DebtPointsPerTick(r, 15.625);
                double normal = StreamDrain.PointsPerTick(r, 15.625);
                if (debt < normal) debtHeadroom = false;
            }
            SelfTestHost.Check(debtHeadroom,
                "R572: the catch-up batch is never smaller than the steady one",
                "three rates, debt batch at least the normal batch");

            double ceiling = StreamDrain.DrainCapacityHz(StreamDrain.MaxPointsPerTick, 15.625);
            SelfTestHost.Check(ceiling > 12000000.0 && ceiling < 13000000.0,
                "R572: the numeric rate ceiling of one tick is about twelve point eight megasamples",
                "ceiling " + ceiling.ToString("F0") + " S/s at 15.625 ms");

            bool zeroRefused = false;
            try { StreamDrain.PointsPerTick(0.0, 15.625); }
            catch (ArgumentOutOfRangeException) { zeroRefused = true; }
            SelfTestHost.Check(zeroRefused,
                "R572: a zero rate is refused rather than answered with a minimum batch",
                "0 S/s -> ArgumentOutOfRangeException");
        }
    }
}
