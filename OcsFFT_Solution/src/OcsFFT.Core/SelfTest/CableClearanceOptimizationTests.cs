using System;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core
{
    internal static class CableClearanceOptimizationTests
    {
        private static BenchCablePoint P(double x, double y, double z = .02) { return new BenchCablePoint(x, y, z); }
        internal static void Run()
        {
            var routes = new[]
            {
                new[] { P(-.04,0), P(0,0), P(.04,0) },
                new[] { P(-.04,.02), P(0,.02), P(.04,.02) },
                new[] { P(-.04,.04), P(0,.04), P(.04,.04) },
                new[] { P(0,-.04), P(0,0), P(0,.04) },
                new[] { P(-.04,0,.04), P(.04,0,.04) },
                new[] { P(0,0), P(.04,0), P(.04,.04), P(0,.04), P(0,0) },
                new[] { P(-.02,-.02), P(-.02,-.02), P(.02,.02), P(-.02,.02), P(.02,-.02) },
                new[] { P(.02,-.04), P(.02,-.02), P(.02,0), P(.02,.02), P(.02,.04) }
            };
            var bodies = new[] { new BenchCableObstacle { Left = -.005, Right = .005,
                Bottom = .025, Top = .035, Height = .025 } };
            foreach (int budget in new[] { 1, 2, 3, 7, 15, 31, 63, 64, 65, 127, 128, 129,
                255, 256, 257, 511, 512, 513, 2048, 10000, 250000 })
                for (int offset = 0; offset < 3; offset++)
                {
                    var actual = new CableClearanceAudit(bodies, budget);
                    var expected = new LegacyCableClearanceAudit(bodies, budget);
                    bool same = true;
                    for (int i = 0; i < routes.Length; i++)
                    {
                        int index = (i + offset) % routes.Length;
                        double radius = index % 2 == 0 ? .0005 : .001;
                        double clearance = index % 3 == 0 ? .004 : .001;
                        actual.Add("route" + i, routes[index], radius, clearance);
                        expected.Add("route" + i, routes[index], radius, clearance);
                        same &= actual.Complete == expected.Complete && actual.ComparisonCount == expected.ComparisonCount &&
                            actual.Findings.Count == expected.Findings.Count && actual.ToText() == expected.ToText();
                        for (int f = 0; same && f < actual.Findings.Count; f++)
                        {
                            var a = actual.Findings[f]; var b = expected.Findings[f];
                            same &= a.Route == b.Route && a.Other == b.Other && a.Kind == b.Kind &&
                                a.SurfaceGapMetres == b.SurfaceGapMetres && a.Location.X == b.Location.X &&
                                a.Location.Y == b.Location.Y && a.Location.Z == b.Location.Z;
                        }
                    }
                    SelfTestHost.Check(same,
                        "cached clearance grids: findings/order/witnesses and exact logical budget cutoffs match original across repeated grids and route permutations");
                }
        }
    }
}
