using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Source-review comparison, never a substitute-part matcher or
    /// electrical interchangeability assertion.</summary>
    public sealed class PartReferenceComparison
    {
        public PartNumberReference Before { get; }
        public PartNumberReference After { get; }
        public bool SameExactIdentity { get; }
        public bool SamePackageName { get; }
        public bool SameSourceBytes { get; }
        public int AddedPads { get; }
        public int RemovedPads { get; }
        public int ChangedPadGeometry { get; }
        public int ChangedPadFunctions { get; }
        public IReadOnlyList<string> Differences { get; }
        public string Summary { get; }
        public PartReferenceComparison(PartNumberReference before,PartNumberReference after)
        {
            Before=before??throw new ArgumentNullException(nameof(before));
            After=after??throw new ArgumentNullException(nameof(after));
            SameExactIdentity=before.Manufacturer==after.Manufacturer&&before.PartNumber==after.PartNumber;
            SamePackageName=before.Package==after.Package;
            SameSourceBytes=before.Source.Sha256==after.Source.Sha256;
            var differences=new List<string>();
            var padNumbers=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var pad in before.Pads) padNumbers.Add(pad.Number);
            foreach(var pad in after.Pads) padNumbers.Add(pad.Number);
            int added=0,removed=0,geometry=0,functions=0;
            foreach(string number in padNumbers)
            {
                var a=before.Pad(number);
                var b=after.Pad(number);
                if(a==null)
                {
                    added++;
                    differences.Add("Added source pad "+number+" in second reference.");
                    continue;
                }
                if(b==null)
                {
                    removed++;
                    differences.Add("Removed source pad "+number+" in second reference.");
                    continue;
                }
                if(a.Xmm!=b.Xmm||a.Ymm!=b.Ymm||a.WidthMm!=b.WidthMm||a.HeightMm!=b.HeightMm)
                {
                    geometry++;
                    differences.Add("Pad "+number+" has changed CAD center or land extents. Compare exact pad-map CSVs; no mechanical tolerance is applied.");
                }
                var ac=before.ConnectionAt(number);
                var bc=after.ConnectionAt(number);
                if(ac.Gate!=bc.Gate||ac.Signal!=bc.Signal)
                {
                    functions++;
                    differences.Add("Pad "+number+" source connection: "+ac.Gate+"."+ac.Signal+" → "+bc.Gate+"."+bc.Signal+". Gate names are source-local, not a verified functional equivalence mapping.");
                }
            }
            AddedPads=added;
            RemovedPads=removed;
            ChangedPadGeometry=geometry;
            ChangedPadFunctions=functions;
            Differences=differences.AsReadOnly();
            Summary="Reference comparison: "+(SameExactIdentity?"same exact manufacturer/order-code text":"DIFFERENT manufacturer or complete ordering code")
                +"; pads added "+added+", removed "+removed+", geometry changed "+geometry+", source-function labels changed "+functions
                +". No interchangeability or electrical equivalence is inferred.";
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary);
            text.Append("A: ").AppendLine(Before.ToString());
            text.Append("B: ").AppendLine(After.ToString());
            text.Append("Same exact ordering identity: ").AppendLine(SameExactIdentity.ToString());
            text.Append("Same package name string: ").AppendLine(SamePackageName.ToString());
            text.Append("Same retrieved source bytes digest: ").AppendLine(SameSourceBytes.ToString());
            foreach(string difference in Differences) text.AppendLine(difference);
            text.AppendLine("Equal source hashes can simply mean two different devices came from one CAD library file. Equal package labels, pin counts or zero numeric differences do not prove the parts interchangeable, manufacturer-verified or supported by the solver. Ordering-code suffixes are never stripped or matched by family.");
            text.AppendLine("This comparison covers extracted numbered pad geometry and source gate/signal labels only. It does not compare complete manufacturer schematics, internal transistor structures, electrical tables, thermal limits, 3D body envelopes, symbol artwork or all omitted native-CAD constructs. Both entries remain reference-only.");
            text.Append("A source: ").AppendLine(Before.Source.Url);
            text.Append("B source: ").AppendLine(After.Source.Url);
            return text.ToString();
        }
        public string Json()
        {
            return JsonSerializer.Serialize(new
            {
                format="Part-number source-reference comparison",version=1,
                beforeIdentity=Before.IdentityKey,afterIdentity=After.IdentityKey,
                beforePackage=Before.Package,afterPackage=After.Package,
                beforeSourceSha256=Before.Source.Sha256,afterSourceSha256=After.Source.Sha256,
                SameExactIdentity,SamePackageName,SameSourceBytes,AddedPads,RemovedPads,ChangedPadGeometry,ChangedPadFunctions,
                interchangeable=false,electricalEquivalence=false,manufacturerVerification=false,
                scope="Extracted pad coordinates/extents and gate/signal labels only; not full symbol artwork or omitted native CAD.",Summary,Differences
            },new JsonSerializerOptions {WriteIndented=true});
        }
    }
}
