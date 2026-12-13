using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class PartReferenceInspection
    {
        public PartNumberReference Part { get; }
        public IReadOnlyList<string> ReleaseBlockers { get; }
        public IReadOnlyList<string> GeometryFindings { get; }
        public double? MinimumPadCenterDistanceMm { get; }
        public int OverlappingPadPairs { get; }
        public PartReferenceInspection(PartNumberReference part)
        {
            Part=part??throw new ArgumentNullException(nameof(part));
            var blockers=new List<string>();
            blockers.Add("Exact manufacturer ordering identity has not been independently verified against a readable primary document. Source CAD naming is an identity claim, not manufacturer certification.");
            blockers.Add("No primary manufacturer electrical tables/conditions have been extracted and reviewed. No rail, current, bandwidth, recovery or tolerance number is supplied to a solver.");
            blockers.Add("Physical body/lead envelope, dimensional tolerances and 3D height remain unverified. PCB lands and silkscreen are not physical package dimensions.");
            blockers.Add("No implemented, source-qualified multi-terminal electrical model is bound to this reference. The current placeable library's two-terminal solver contract is not bypassed.");
            blockers.Add("No numerical/Windows rendering/owner acceptance result is recorded. A correct CAD drawing does not establish circuit operation.");
            ReleaseBlockers=blockers.AsReadOnly();
            var findings=new List<string>();
            double minimum=double.PositiveInfinity;
            int overlaps=0;
            for(int i=0;i<part.Pads.Count;i++)
                for(int j=i+1;j<part.Pads.Count;j++)
                {
                    var a=part.Pads[i];
                    var b=part.Pads[j];
                    double dx=a.Xmm-b.Xmm,dy=a.Ymm-b.Ymm;
                    minimum=Math.Min(minimum,Math.Sqrt(dx*dx+dy*dy));
                    if(Math.Abs(dx)<(a.WidthMm+b.WidthMm)/2&&Math.Abs(dy)<(a.HeightMm+b.HeightMm)/2)
                    {
                        overlaps++;
                        findings.Add("Source PCB land rectangles overlap: pad "+a.Number+" / "+b.Number+". Preserve source data and review; do not silently resize or merge.");
                    }
                }
            if(double.IsFinite(minimum)) MinimumPadCenterDistanceMm=minimum;
            OverlappingPadPairs=overlaps;
            if(part.Source.Kind==PartEvidenceKind.SecondaryCadLibrary)
                findings.Add("Graphic is a reconstruction of secondary CAD coordinates in millimetres, not a manufacturer mechanical drawing or calibrated photograph.");
            findings.Add("Layer 1 rectangles are PCB copper land extents. Layer 21 lines/circles are top-placement artwork; layer 51 lines are documentation artwork. None supplies verified body height.");
            findings.Add("Symbol pin endpoint locations and gate-to-pad mapping are retained. Pin lead-length styles, arbitrary text, polygons and internal transistor circuitry are not inferred or rendered.");
            GeometryFindings=findings.AsReadOnly();
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Part.ToString());
            text.AppendLine("REFERENCE REVIEW — NOT AVAILABLE FOR CIRCUIT PLACEMENT/SIMULATION");
            text.Append("Identity basis: ").AppendLine(Part.IdentityBasis);
            text.Append("Source locator: ").AppendLine(Part.SourceLocator);
            text.Append("Source publisher/type: ").Append(Part.Source.Publisher).Append(" / ").AppendLine(Part.Source.Kind.ToString());
            text.Append("Pinned source: ").AppendLine(Part.Source.Url);
            text.Append("Revision: ").AppendLine(Part.Source.Revision);
            text.Append("Source bytes SHA-256: ").AppendLine(Part.Source.Sha256);
            text.AppendLine("This digest identifies the retrieved CAD bytes; it is not a signature or independent validation of those bytes. The full source is not fetched when this card is opened.");
            text.Append("Retrieved UTC date: ").AppendLine(Part.Source.RetrievedUtc);
            text.Append("Attribution: ").Append(Part.Source.Publisher).Append("; ").Append(Part.Source.License).Append("; ").AppendLine(Part.Source.LicenseUrl);
            text.AppendLine("Adaptation: selected CAD coordinates, pad map and symbol endpoints extracted to a bounded manifest; variable text, polygons and unspecified styles omitted. Original attribution/licensing remains attached to the CAD-derived data and drawings.");
            text.AppendLine();
            text.AppendLine("EXACT SOURCE PAD/PIN MAP — no package suffix substitution");
            foreach(var pad in Part.Pads)
            {
                var connection=Part.ConnectionAt(pad.Number);
                text.Append("Pad ").Append(pad.Number).Append(" → ").Append(connection.Gate).Append('.').Append(connection.Signal)
                    .Append("; center (").Append(N(pad.Xmm)).Append(", ").Append(N(pad.Ymm)).Append(") mm; PCB land ")
                    .Append(N(pad.WidthMm)).Append(" × ").Append(N(pad.HeightMm)).AppendLine(" mm");
            }
            text.Append("Smallest source pad-center separation: ").Append(MinimumPadCenterDistanceMm.HasValue?N(MinimumPadCenterDistanceMm.Value):"unavailable").AppendLine(" mm; not a physical lead pitch specification.");
            text.AppendLine();
            foreach(string finding in GeometryFindings) text.Append("Geometry context: ").AppendLine(finding);
            text.AppendLine(Part.Notes);
            text.AppendLine();
            text.AppendLine(PartCadRowReport.Create(Part));
            text.AppendLine();
            foreach(string blocker in ReleaseBlockers) text.Append("PLACEMENT BLOCKED: ").AppendLine(blocker);
            text.AppendLine("Next evidence needed: readable manufacturer revision/pages, complete ordering suffix, pinout cross-check, electrical operating conditions/model coverage, physical mechanical min/nom/max dimensions, a supported model binding and separate owner validation. Do not rename a generic model to this part number or infer performance from a footprint.");
            return text.ToString();
        }
        private static string N(double value)
        {
            return value.ToString("G12",CultureInfo.InvariantCulture);
        }
    }
}
