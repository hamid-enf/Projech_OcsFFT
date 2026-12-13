using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class GeneratorBoundaryReport
    {
        public static string PendingText(IReadOnlyList<GeneratorFiniteBoundary> boundaries,int maximumRows=8)
        {
            if(boundaries==null) throw new ArgumentNullException(nameof(boundaries));
            RequireBudget(maximumRows);
            var text=new StringBuilder("AUTONOMOUS FINITE SOURCE BOUNDARIES · paused timeline snapshot\n");
            for(int i=0;i<Math.Min(boundaries.Count,maximumRows);i++)
            {
                var boundary=boundaries[i];
                text.Append("GEN CH").Append(boundary.Channel).Append(" · ").Append(boundary.Kind)
                    .Append(" · absolute ").Append(N(boundary.PhysicalSeconds)).Append(" s · source age ")
                    .Append(N(boundary.SourceAgeSeconds)).Append(" s\n");
            }
            if(boundaries.Count==0) text.Append("No strictly future finite burst/sweep boundary in the current enabled source timeline.\n");
            if(boundaries.Count>maximumRows) text.Append(boundaries.Count-maximumRows).Append(" further source boundaries omitted.\n");
            text.Append("These are source-law times, not predicted receiver edges or complete generator/PSU edit replay. Periodic waveform corners and noise knots are not listed.");
            return text.ToString();
        }

        public static string AcceptedText(IReadOnlyList<GeneratorBoundaryReceipt> receipts,int maximumRows=8)
        {
            if(receipts==null) throw new ArgumentNullException(nameof(receipts));
            RequireBudget(maximumRows);
            var text=new StringBuilder("ACCEPTED FINITE SOURCE BOUNDARIES · ").Append(receipts.Count).Append(" receipt(s)\n");
            int first=Math.Max(0,receipts.Count-maximumRows);
            if(first>0) text.Append(first).Append(" older receipts omitted from this view.\n");
            for(int i=first;i<receipts.Count;i++)
            {
                var receipt=receipts[i];
                text.Append("GEN CH").Append(receipt.Channel).Append(" · ").Append(receipt.Kind)
                    .Append(" · left-side accepted t=").Append(N(receipt.BoundarySeconds)).Append(" s\n")
                    .Append("  ").Append(receipt.State).Append(" · first later source-law sample ")
                    .Append(receipt.FirstLaterAcceptedSampleSeconds.HasValue?N(receipt.FirstLaterAcceptedSampleSeconds.Value)+" s":"not acknowledged")
                    .Append(" · open-circuit left/right ").Append(N(receipt.OpenCircuitLeftVolts)).Append(" / ")
                    .Append(N(receipt.OpenCircuitRightVolts)).Append(" V\n");
            }
            text.Append("Open-circuit source laws are not loaded terminal or receiver measurements. Boundary and first later accepted sample are distinct; no storage reset, switch-loss estimate or inferred causality.");
            return text.ToString();
        }

        public static string AcceptedCsv(IReadOnlyList<GeneratorBoundaryReceipt> receipts)
        {
            if(receipts==null||receipts.Count>TransientSession.MaximumGeneratorBoundaryReceipts)
                throw new ArgumentException("A bounded accepted source-boundary snapshot is required.");
            var csv=new StringBuilder("id,timeline_revision,channel,kind,source_epoch_absolute_s,source_age_s,boundary_absolute_s,first_later_accepted_absolute_s,state,left_side_open_circuit_V,right_side_open_circuit_V,boundary_uses_left_law,waveform,mode,frequency_Hz,amplitude_Vpp,offset_V,phase_degrees,load_display,burst_cycles,sweep_end_Hz,sweep_duration_s,source_noise_RMS_V,source_noise_knot_Hz\n");
            foreach(var receipt in receipts)
            {
                if(receipt==null) throw new ArgumentException("Null source-boundary receipt cannot be exported.");
                var boundary=receipt.Boundary;
                var settings=boundary.Settings;
                csv.Append(Cell(receipt.Id)).Append(',').Append(receipt.TimelineRevision.ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(receipt.Channel.ToString(CultureInfo.InvariantCulture)).Append(',').Append(receipt.Kind)
                    .Append(',').Append(N(boundary.EpochSeconds)).Append(',').Append(N(boundary.SourceAgeSeconds))
                    .Append(',').Append(N(receipt.BoundarySeconds)).Append(',')
                    .Append(receipt.FirstLaterAcceptedSampleSeconds.HasValue?N(receipt.FirstLaterAcceptedSampleSeconds.Value):"")
                    .Append(',').Append(receipt.State).Append(',').Append(N(receipt.OpenCircuitLeftVolts)).Append(',')
                    .Append(N(receipt.OpenCircuitRightVolts)).Append(",true,").Append(settings.Waveform).Append(',').Append(settings.Mode);
                foreach(double value in new[]{settings.FrequencyHz,settings.AmplitudeVpp,settings.OffsetVolts,settings.PhaseDegrees})
                    csv.Append(',').Append(N(value));
                csv.Append(',').Append(settings.LoadDisplay).Append(',').Append(settings.BurstCycles.ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(N(settings.SweepEndHz)).Append(',').Append(N(settings.SweepSeconds))
                    .Append(',').Append(N(settings.NoiseRmsVolts)).Append(',').Append(N(settings.NoiseKnotRateHz)).Append('\n');
            }
            return csv.ToString();
        }

        public static object ReceiptMetadata(IReadOnlyList<GeneratorBoundaryReceipt> receipts)
        {
            if(receipts==null||receipts.Count>TransientSession.MaximumGeneratorBoundaryReceipts)
                throw new ArgumentException("A bounded source boundary snapshot is required.");
            int waiting=0,later=0,superseded=0;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var receipt in receipts)
            {
                if(receipt==null||!ids.Add(receipt.Id)) throw new ArgumentException("Source boundary receipts must be unique and nonnull.");
                switch(receipt.State)
                {
                    case GeneratorBoundaryReceiptState.ReachedAwaitingLaterSample: waiting++; break;
                    case GeneratorBoundaryReceiptState.LaterSampleAccepted: later++; break;
                    case GeneratorBoundaryReceiptState.SourceChangedBeforeLaterSample: superseded++; break;
                    default: throw new ArgumentException("Unknown source-boundary acknowledgement state.");
                }
            }
            return new
            {
                receiptCount=receipts.Count,
                boundaryReachedWithoutLaterSampleCount=waiting,
                laterSampleAcceptedCount=later,
                changedBeforeLaterSampleCount=superseded,
                boundaryConvention="Accepted source boundary samples use the exact left-side source waveform law, without epsilon time shifting. The first strictly later right-law sample is acknowledged separately. Reaching record end at a boundary does not imply a right-law sample exists.",
                voltageMeaning="Open-circuit source-law values, not loaded terminal or receiver voltages; CSV records the finite law's scalar settings but is not a full arbitrary-table/noise-seed/source-edit replay.",
                scope="Finite burst ends and one-shot sweep-to-hold transitions only. Periodic edges, noise knots, diode turn-on, regulator CV/CC transitions and arbitrary delegate drive discontinuities are not predicted. No causal receiver connectivity, switch loss, impulse response or calibrated fidelity is implied."
            };
        }

        private static void RequireBudget(int rows)
        { if(rows<1||rows>256) throw new ArgumentException("Source boundary view budget must be 1..256 rows."); }
        private static string N(double value) { return value.ToString("R",CultureInfo.InvariantCulture); }
        private static string Cell(string value)
        {
            value=value??"";
            string trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0) value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
    }
}
