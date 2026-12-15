using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class IcCircuitPhysicalTests
    {
        // Authored and registered only; NotRun in this source-only round.
        public static void PackageAndCoverage()
        {
            var functions=Enum.GetValues<GeneralIcFunction>().Where(CircuitLabScope.Includes).ToArray();
            var atlas=new IcPhysicalFamilyAtlas(functions);
            Check(atlas.Entries.Select(entry=>entry.Function).SequenceEqual(functions),
                "every active-scope registered function explicitly described; digital exclusion never skips analog packages");
            foreach(var entry in atlas.Entries)
            {
                var mesh=new IcPackageMesh(entry.Package,12);
                var review=new IcMeshTopologyReview(mesh);
                Check(review.ClosedOrientedShells,"all separately closed mesh regions locally oriented");
                Check(review.Regions.All(r=>r.EulerCharacteristic==2),"box and cylindrical shells sphere-like");
                Check(mesh.SignedVolume>0,"outward orientation positive volume");
                Check(mesh.Obj().Contains("g body"),"retained body exported");
                Check(IcPackageDrawing.Svg(entry.Package).Contains("<svg"),"orthographic drawing available");
                var graph=GeneralIcRecipes.Wired(entry.Function);
                var part=graph.Components.Single(p=>p.Analog?.GeneralIc?.Function==entry.Function);
                var fields=new IcCircuitInitialFields(graph,part.Id);
                Check(fields.Fields.All(p=>p.Joules>=0),"quadratic initialization field nonnegative");
                Check(new IcCircuitLeadGeometry(entry.Package).Pairs.Count==entry.Pins.Count*(entry.Pins.Count-1)/2,"all finite lead-axis pairs reviewed");
            }
        }
        private static void Check(bool condition,string meaning)
        {
            if(!condition) throw new InvalidOperationException(meaning);
        }
    }
}
