using System;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Exact geometric comparison of two source CAD lands. This is
    /// not a manufacturer lead-pitch or tolerance measurement.</summary>
    public sealed class PartPadMeasurement
    {
        public PartNumberReference Part { get; }
        public PartCadPad First { get; }
        public PartCadPad Second { get; }
        public double DeltaXmm { get; }
        public double DeltaYmm { get; }
        public double CenterDistanceMm { get; }
        public bool SamePad { get; }
        public bool SameXCoordinate { get; }
        public bool SameYCoordinate { get; }
        public bool LandRectanglesOverlap { get; }
        public double HorizontalRectangleGapMm { get; }
        public double VerticalRectangleGapMm { get; }
        public double RectangleSeparationMm { get; }
        public string Summary { get; }
        public PartPadMeasurement(PartNumberReference part,string firstPad,string secondPad)
        {
            Part=part??throw new ArgumentNullException(nameof(part));
            First=part.Pad(firstPad)??throw new ArgumentException("First measurement pad is absent from this exact source package.");
            Second=part.Pad(secondPad)??throw new ArgumentException("Second measurement pad is absent from this exact source package.");
            SamePad=First.Number==Second.Number;
            DeltaXmm=Second.Xmm-First.Xmm;
            DeltaYmm=Second.Ymm-First.Ymm;
            SameXCoordinate=DeltaXmm==0;
            SameYCoordinate=DeltaYmm==0;
            CenterDistanceMm=Math.Sqrt(DeltaXmm*DeltaXmm+DeltaYmm*DeltaYmm);
            HorizontalRectangleGapMm=Math.Max(0,Math.Abs(DeltaXmm)-(First.WidthMm+Second.WidthMm)/2);
            VerticalRectangleGapMm=Math.Max(0,Math.Abs(DeltaYmm)-(First.HeightMm+Second.HeightMm)/2);
            RectangleSeparationMm=Math.Sqrt(HorizontalRectangleGapMm*HorizontalRectangleGapMm+VerticalRectangleGapMm*VerticalRectangleGapMm);
            LandRectanglesOverlap=!SamePad&&Math.Abs(DeltaXmm)<(First.WidthMm+Second.WidthMm)/2
                &&Math.Abs(DeltaYmm)<(First.HeightMm+Second.HeightMm)/2;
            Summary="Source pad "+First.Number+" → "+Second.Number+": Δx="+N(DeltaXmm)+" mm, Δy="+N(DeltaYmm)
                +" mm; center distance "+N(CenterDistanceMm)+" mm; PCB rectangle separation "+N(RectangleSeparationMm)
                +" mm. Source CAD only, not physical lead pitch or creepage certification.";
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Part.ToString());
            text.AppendLine(Summary);
            AppendPad(text,"A",First);
            AppendPad(text,"B",Second);
            text.Append("Exactly same source X: ").AppendLine(SameXCoordinate.ToString());
            text.Append("Exactly same source Y: ").AppendLine(SameYCoordinate.ToString());
            text.Append("Distinct overlapping land rectangles: ").AppendLine(LandRectanglesOverlap.ToString());
            if(SamePad) text.AppendLine("Both cursors identify one pad. Zero distance is not a short circuit or an electrical connection result.");
            text.AppendLine("Coordinates and land extents are the exact numeric CAD extraction in millimetres. No snap-to-grid, symmetry correction, rounding-to-standard-pitch or package suffix replacement is applied. A small source row offset remains visible rather than being silently corrected.");
            text.AppendLine("Rectangle separation is the shortest Euclidean gap between these axis-aligned source land rectangles, not solder-mask clearance, physical lead spacing, board creepage, voltage rating or manufacturing tolerance. Arbitrary rotated lands are not supported by this reference format. Same X/Y uses exact stored-number equality, not a metrology tolerance test.");
            text.AppendLine("Drawing scale, minimum visible stroke width, highlighted colours and pixel spacing do not alter this numeric report. Neither reading nor exporting it mutates the circuit, adds connectivity or runs a solver.");
            text.Append("Source locator: ").AppendLine(Part.SourceLocator);
            text.Append("Source revision: ").AppendLine(Part.Source.Revision);
            text.Append("Source SHA-256: ").AppendLine(Part.Source.Sha256);
            return text.ToString();
        }
        private void AppendPad(StringBuilder text,string label,PartCadPad pad)
        {
            var connection=Part.ConnectionAt(pad.Number);
            text.Append(label).Append(" pad ").Append(pad.Number).Append(" = ").Append(connection.Gate).Append('.').Append(connection.Signal)
                .Append("; center (").Append(N(pad.Xmm)).Append(", ").Append(N(pad.Ymm)).Append(") mm; land ")
                .Append(N(pad.WidthMm)).Append(" × ").Append(N(pad.HeightMm)).AppendLine(" mm");
        }
        public string Json()
        {
            return JsonSerializer.Serialize(new
            {
                format="Exact-source CAD pad-pair comparison",version=1,Part.Manufacturer,Part.PartNumber,Part.Package,
                firstPad=First.Number,secondPad=Second.Number,firstXmm=First.Xmm,firstYmm=First.Ymm,
                secondXmm=Second.Xmm,secondYmm=Second.Ymm,DeltaXmm,DeltaYmm,CenterDistanceMm,
                SamePad,SameXCoordinate,SameYCoordinate,LandRectanglesOverlap,HorizontalRectangleGapMm,
                VerticalRectangleGapMm,RectangleSeparationMm,sourceRevision=Part.Source.Revision,sourceSha256=Part.Source.Sha256,
                physicalLeadPitch=false,manufacturerMechanicalVerification=false,metrologyTolerance=false,electricalConnectivity=false,Summary
            },new JsonSerializerOptions {WriteIndented=true});
        }
        private static string N(double value) { return value.ToString("G12",CultureInfo.InvariantCulture); }
    }
}
