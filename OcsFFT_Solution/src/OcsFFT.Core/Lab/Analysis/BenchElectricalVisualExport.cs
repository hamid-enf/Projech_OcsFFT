using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>One pinned presentation frame, not an exported waveform,
    /// physical charge trajectory, field solution or numerical acceptance gate.</summary>
    public static class BenchElectricalVisualExport
    {
        public static IReadOnlyDictionary<string,string> Create(BenchElectricalVisualFrame frame)
        {
            if(frame==null) throw new ArgumentException("No accepted electrical visual frame is pinned.");
            var audit=new BenchElectricalVisualAudit(frame);
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal)
            {
                ["electrical-graphics.txt"]=frame.ToText(),
                ["electrical-graphics.csv"]=Csv(frame),
                ["electrical-graphics.json"]=Metadata(frame),
                ["README.txt"]=Readme(),
                ["display-inventory-audit.txt"]=audit.ToText(),
                ["display-inventory-counts.csv"]=audit.Csv()
            };
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }
        private static string Metadata(BenchElectricalVisualFrame frame)
        {
            var items=new List<object>();
            foreach(var item in frame.Items)
            {
                items.Add(new
                {
                    id=item.Id,
                    target=item.TargetKind.ToString(),
                    orientation=item.Orientation,
                    voltageVolts=item.VoltageVolts,
                    currentAmps=item.CurrentAmps,
                    currentDetermined=item.CurrentAmps.HasValue,
                    voltageAvailable=item.VoltageVolts.HasValue,
                    item.VoltagePolarity,
                    item.CurrentDirection,
                    item.VoltageLevel,
                    item.CurrentLevel,
                    item.Qualification
                });
            }
            return JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory accepted electrical graphics",
                version=1,
                simulated=true,
                presentationOnly=true,
                physicalSeconds=frame.AcceptedPhysicalSeconds,
                sourceKind=frame.IsStaticOperatingPoint?"DC operating point":"accepted transient endpoint",
                symbolicPeriodSeconds=frame.IsStaticOperatingPoint?(double?)null:frame.SymbolicPeriodSeconds,
                phase=frame.IsStaticOperatingPoint?(double?)null:frame.Phase,
                frame.VoltageReferenceVolts,
                frame.CurrentReferenceAmps,
                frame.LastAcceptedBeforeFault,
                frame.MissingItems,
                frame.OmittedByLimit,
                frame.UndeterminedCurrentItems,
                frame.KnownZeroCurrentItems,
                frame.ForwardCurrentItems,
                frame.ReverseCurrentItems,
                frame.UnavailableVoltageItems,
                frame.KnownZeroVoltageItems,
                frame.PositiveVoltageItems,
                frame.NegativeVoltageItems,
                maximumItems=BenchElectricalVisualFrame.MaximumItems,
                magnitudeMapping="abs(value) / (reference + abs(value)); bounded geometry only",
                phaseMapping="(accepted physical seconds modulo symbolic period) / symbolic period",
                unavailable="null in JSON, blank in CSV; no fabricated zero",
                interpolation=false,
                extrapolation=false,
                wallClockMotion=false,
                electronVelocity=false,
                propagationVelocity=false,
                calibratedBrightness=false,
                fieldSolution=false,
                waveformReconstruction=false,
                inventory=items
            },new JsonSerializerOptions {WriteIndented=true});
        }
        private static string Csv(BenchElectricalVisualFrame frame)
        {
            var text=new StringBuilder("source_kind,target,id,orientation,accepted_s,V_A_minus_B_V,I_A_to_B_A,voltage_available,current_determined,voltage_polarity,current_direction,visual_voltage_level,visual_current_level,symbolic_phase,qualification\n");
            foreach(var item in frame.Items)
            {
                text.Append(frame.IsStaticOperatingPoint?"dc_operating_point,":"transient_endpoint,").Append(Cell(item.TargetKind.ToString())).Append(',').Append(Cell(item.Id)).Append(',').Append(Cell(item.Orientation));
                text.Append(',').Append(frame.AcceptedPhysicalSeconds.HasValue?N(frame.AcceptedPhysicalSeconds.Value):"");
                text.Append(',').Append(item.VoltageVolts.HasValue?N(item.VoltageVolts.Value):"");
                text.Append(',').Append(item.CurrentAmps.HasValue?N(item.CurrentAmps.Value):"");
                text.Append(',').Append(item.VoltageVolts.HasValue?"true":"false");
                text.Append(',').Append(item.CurrentAmps.HasValue?"true":"false");
                text.Append(',').Append(item.VoltagePolarity.ToString(CultureInfo.InvariantCulture));
                text.Append(',').Append(item.CurrentDirection.ToString(CultureInfo.InvariantCulture));
                text.Append(',').Append(N(item.VoltageLevel)).Append(',').Append(N(item.CurrentLevel));
                text.Append(',').Append(frame.IsStaticOperatingPoint?"":N(frame.Phase)).Append(',').Append(Cell(item.Qualification)).Append('\n');
            }
            return text.ToString();
        }
        private static string Cell(string value)
        {
            return "\""+(value??"").Replace("\"","\"\"")+"\"";
        }
        private static string N(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
        private static string Readme()
        {
            return "ACCEPTED ELECTRICAL GRAPHICS — presentation snapshot, not a pass certificate\n\n"
                +"This archive pins one original accepted transient endpoint or explicitly static DC operating point with signed electrical values and explicit visual mappings. The solver inventory supplies the data; the renderer does not infer electrical connectivity from coordinates, colour or animation.\n\n"
                +"Static DC graphics have blank/null physical timestamps and phase. They never imply a time-zero transient, charging record or thermal equilibrium; directions remain stationary.\n\n"
                +"Yellow arrows represent conventional current. Positive means first declared component pin to second, jumper start to end, or instrument terminal toward its board endpoint. These are symbolic direction markers, NOT electron motion, charge-density tracking, wave propagation, frequency or field animation.\n\n"
                +"Warm/red bars mean positive signed terminal voltage; cyan bars mean negative. Height is compressed by an explicit reference, not a calibrated optical measurement. A component bar is terminal A−B, NOT a voltage-to-earth claim. A jumper bar excludes its endpoint contacts; an instrument-lead bar is the finite lead-resistance drop, not the signal voltage on its tip.\n\n"
                +"Unknown current is nullable and has no arrow. Initial unenergized capacitor current may be undetermined. A nonideal component input current sums compiler-owned physical branches at the input terminal and excludes the zero-current readout branch.\n\n"
                +"Phase derives only from accepted physical time. Pauses and completion freeze it; reset/topology changes remove old overlays. There is no wall-clock animation timer, interpolation, extrapolation or reconstruction between publications. Timebase remapping and sparse publications can produce visual aliasing/strobing; use separate raw scope exports for waveform/period claims.\n\n"
                +"Coverage is bounded at 256 items. Missing/omitted counts are explicit. Ideal logical wires and individual copper strips do not acquire guessed currents. Fault snapshots, when retained, are explicitly the last accepted state, never the failed trial.\n\n"
                +"CSV is literal quoted text with blank unavailable values. JSON carries mapping/qualification metadata. Import string columns as text if using spreadsheet software. This is not a raw waveform, accepted-state restart file, result accuracy certificate, RF calibration or proof that graphics have been owner-tested.\n";
        }
    }
}
