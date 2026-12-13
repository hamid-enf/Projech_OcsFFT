using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>A numeric companion to one selected graphic. Original signed
    /// endpoint quantities remain separate from normalized visual geometry.</summary>
    public sealed class BenchElectricalVisualSelection
    {
        public BenchElectricalVisualFrame Frame { get; }
        public BenchElectricalVisualItem Item { get; }
        public double? TerminalAbsorbedWatts { get; }
        public bool IsVoltageZero { get { return Item.VoltageVolts.HasValue&&Item.VoltageVolts.Value==0; } }
        public bool IsCurrentZero { get { return Item.CurrentAmps.HasValue&&Item.CurrentAmps.Value==0; } }
        private BenchElectricalVisualSelection(BenchElectricalVisualFrame frame,BenchElectricalVisualItem item)
        {
            Frame=frame;
            Item=item;
            if(item.VoltageVolts.HasValue&&item.CurrentAmps.HasValue)
            {
                double product=item.VoltageVolts.Value*item.CurrentAmps.Value;
                if(double.IsFinite(product)) TerminalAbsorbedWatts=product;
            }
        }
        public static BenchElectricalVisualSelection Find(BenchElectricalVisualFrame frame,BenchVisualTargetKind kind,string id)
        {
            if(frame==null||string.IsNullOrEmpty(id)) return null;
            foreach(var item in frame.Items)
                if(item.TargetKind==kind&&string.Equals(item.Id,id,StringComparison.Ordinal))
                    return new BenchElectricalVisualSelection(frame,item);
            return null;
        }
        public string CompactText()
        {
            return Item.TargetKind+" "+Item.Id+" · "+Item.Orientation+" · "+Frame.ClockLabel
                +" · V(A−B)="+Value(Item.VoltageVolts,"V")+" · I(A→B)="+Value(Item.CurrentAmps,"A")
                +(IsCurrentZero?" (exact zero at this endpoint)":!Item.CurrentAmps.HasValue?" (no arrow; not zero)":"")
                +" · terminal P="+Value(TerminalAbsorbedWatts,"W")
                +(Frame.LastAcceptedBeforeFault?" · last accepted BEFORE fault":"");
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(CompactText());
            text.AppendLine();
            text.AppendLine("ORIENTATION AND QUANTITY");
            text.Append("Positive direction: ").AppendLine(Item.Orientation);
            text.AppendLine(Item.Qualification);
            text.Append("Voltage polarity: ").AppendLine(Item.VoltagePolarity>0?"positive":Item.VoltagePolarity<0?"negative":IsVoltageZero?"exact zero":"unavailable");
            text.Append("Conventional current: ").AppendLine(Item.CurrentDirection>0?"forward":Item.CurrentDirection<0?"reverse":IsCurrentZero?"exact zero":"undetermined");
            text.AppendLine("Terminal absorbed power is the signed endpoint product V*I for the stated terminal pair. Negative means net delivery at that pair. It is not a heat rate for an entire reactive model, integrated energy or a conservation/accuracy certificate.");
            text.AppendLine();
            text.AppendLine("VISUAL SCALE, NOT ADDITIONAL ELECTRICAL DATA");
            text.Append("Normalized voltage geometry: ").AppendLine(N(Item.VoltageLevel));
            text.Append("Normalized current geometry: ").AppendLine(N(Item.CurrentLevel));
            if(Frame.IsStaticOperatingPoint) text.AppendLine("Static DC: no physical timestamp or moving phase is claimed.");
            else
            {
                text.Append("Symbolic phase: ").AppendLine(N(Frame.Phase));
                text.Append("Symbolic physical period: ").Append(N(Frame.SymbolicPeriodSeconds)).AppendLine(" s");
            }
            text.Append("Magnitude references: ").Append(N(Frame.VoltageReferenceVolts)).Append(" V, ").Append(N(Frame.CurrentReferenceAmps)).AppendLine(" A");
            text.AppendLine("The renderer may use a fixed marker size offset for legibility. No marker size/height/speed is a calibrated field/current-density/particle-velocity measurement. Exact zero and undetermined current both have no moving arrow but are distinguished numerically above.");
            text.AppendLine();
            text.AppendLine("COMBINED OWNER CHECK");
            text.AppendLine("Select this part/wire, Pause, and compare its accepted timestamp and quantities against an accepted branch-balance export from the same trajectory. Repeated graphics inspection must not advance the physical clock. A later source edit, reset or different trajectory requires a new pair of exports.");
            text.AppendLine("For expanded passive equivalents, terminal current includes compiler-owned parallel paths at A; individual internal capacitor/inductor current can differ. A separate primitive balance is needed to inspect each internal branch.");
            text.AppendLine("For instrument leads and jumpers, voltage is the explicitly documented conductor/lead drop, not the voltage of an endpoint relative to earth. Do not infer node voltage or output setpoint from the tiny drop bar.");
            return text.ToString();
        }
        private static string Value(double? value,string unit)
        {
            return value.HasValue?N(value.Value)+" "+unit:"unavailable";
        }
        private static string N(double value)
        {
            return value.ToString("G9",CultureInfo.InvariantCulture);
        }
    }
}
