using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class JunctionNoiseSpectrum
    {
        public static JunctionNoiseReport Run(CircuitGraph graph, IList<LabElement> primitives, ValueMap values,
            IList<DiodeElement> diodes, JunctionNoiseRequest request, double ambient,
            CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            var network = new JunctionNoiseNetwork(graph, primitives, values, diodes, request, ambient, cancellation);
            var points = new List<JunctionNoisePoint>();
            var chargedIntegral = JunctionNoiseAlgebra.Empty();
            var memorylessIntegral = JunctionNoiseAlgebra.Empty();
            var frequencies = request.Band.Frequencies();
            foreach (double frequency in frequencies)
            {
                cancellation.ThrowIfCancellationRequested();
                var transfers = new List<JunctionNoiseTransfer>();
                foreach (var source in network.Sources)
                    transfers.Add(network.Transfer(source, frequency, request, cancellation));
                var charged = JunctionNoiseAlgebra.Total(transfers, network.Sources, frequency, request, true);
                var memoryless = JunctionNoiseAlgebra.Total(transfers, network.Sources, frequency, request, false);
                if (points.Count > 0)
                {
                    var previous = points[points.Count - 1];
                    double width = frequency - previous.FrequencyHz;
                    chargedIntegral = JunctionNoiseAlgebra.Trapezoid(chargedIntegral, previous.Charged, charged, width);
                    memorylessIntegral = JunctionNoiseAlgebra.Trapezoid(memorylessIntegral, previous.Memoryless, memoryless, width);
                }
                points.Add(new JunctionNoisePoint
                {
                    FrequencyHz = frequency,
                    Transfers = transfers.AsReadOnly(),
                    Charged = charged,
                    Memoryless = memoryless,
                    CumulativeCharged = chargedIntegral,
                    CumulativeMemoryless = memorylessIntegral
                });
            }
            var contributions = new List<JunctionNoiseContribution>();
            for (int i = 0; i < network.Sources.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                contributions.Add(new JunctionNoiseContribution
                {
                    SourceIndex = i,
                    Charged = JunctionNoiseAlgebra.Integrate(points, network.Sources, request, true, 1, i),
                    Memoryless = JunctionNoiseAlgebra.Integrate(points, network.Sources, request, false, 1, i)
                });
            }
            var report = new JunctionNoiseReport
            {
                Request = request,
                AmbientCelsius = ambient,
                BiasResidual = network.BiasResidual,
                PlannedDenseWork = network.Work,
                Biases = network.Biases,
                Sources = network.Sources,
                Points = points.AsReadOnly(),
                Contributions = contributions.AsReadOnly(),
                Charged = chargedIntegral,
                Memoryless = memorylessIntegral,
                CoarseCharged = JunctionNoiseAlgebra.Integrate(points, network.Sources, request, true, 2),
                CoarseMemoryless = JunctionNoiseAlgebra.Integrate(points, network.Sources, request, false, 2)
            };
            report.Validate(cancellation);
            return report;
        }
    }
}
