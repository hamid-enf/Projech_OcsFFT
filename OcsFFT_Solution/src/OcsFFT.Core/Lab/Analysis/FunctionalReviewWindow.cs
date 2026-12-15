using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    // Shared input checks only: this is not a convergence or completeness certificate.
    internal static class FunctionalReviewWindow
    {
        internal static void Endpoints(PhysicalAssemblyRun run,int first,int last)
        {
            if(run==null)
                throw new ArgumentNullException(nameof(run));
            if(first<0||last<=first||last>=run.Samples.Count)
                throw new ArgumentException("Actual retained nonempty endpoint window required.");
            for(int index=first;index<=last;index++)
            {
                var sample=run.Samples[index];
                if(sample==null||!double.IsFinite(sample.Seconds)||sample.Seconds<0)
                    throw new ArgumentException("Finite nonnegative retained endpoint times required.");
                if(index>first&&sample.Seconds<=run.Samples[index-1].Seconds)
                    throw new ArgumentException("Strictly increasing retained endpoint times required.");
                if(sample.Seconds>run.Document.Duration)
                    throw new ArgumentException("Review endpoint exceeds retained experiment duration.");
            }
        }
        internal static void Nodes(PhysicalAssemblyRun run,string positive,string negative,int first,int last)
        {
            Endpoints(run,first,last);
            RequireNode(run.Document,positive);
            RequireNode(run.Document,negative);
            for(int index=first;index<=last;index++)
            {
                var values=run.Samples[index].NodeVolts;
                if(!values.TryGetValue(positive,out double p)||!values.TryGetValue(negative,out double n))
                    throw new ArgumentException("Selected endpoint lacks an explicitly requested node potential.");
                if(!double.IsFinite(p)||!double.IsFinite(n)||!double.IsFinite(p-n))
                    throw new ArgumentException("Finite retained differential node values required.");
            }
        }
        internal static void Signal(PhysicalAssemblyRun run,string positive,string negative,double start,double end)
        {
            if(run==null||run.Samples.Count<2)
                throw new ArgumentException("Actual retained trajectory with an interval required.");
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end<=start)
                throw new ArgumentException("Finite nonempty signal window required.");
            if(start<run.Samples[0].Seconds||end>run.Samples[run.Samples.Count-1].Seconds)
                throw new ArgumentException("Entire signal window must lie inside the retained trajectory.");
            Nodes(run,positive,negative,0,run.Samples.Count-1);
        }
        private static void RequireNode(PhysicalAssemblyDocument document,string node)
        {
            if(string.IsNullOrWhiteSpace(node))
                throw new ArgumentException("Explicit differential node identity required.");
            foreach(var candidate in document.Nodes)
                if(string.Equals(candidate.Id,node,StringComparison.Ordinal)) return;
            throw new ArgumentException("Differential node is not present in the retained experiment: "+node);
        }
    }
}
