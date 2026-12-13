using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Reports distinguish authored boundaries, pending commands and
    /// first accepted new-law samples. A scheduled command is not evidence that
    /// a solve occurred, nor that the new law was accepted.</summary>
    public static class TransientScheduleReport
    {
        public static string PendingText(IReadOnlyList<TransientScheduleEntry> entries,int maximumRows=64)
        {
            if(entries==null) throw new ArgumentNullException(nameof(entries));
            if(maximumRows<1||maximumRows>TransientSession.MaximumPendingChanges)
                throw new ArgumentOutOfRangeException(nameof(maximumRows));
            var text=new StringBuilder();
            text.Append(entries.Count).Append(" pending finite-law event(s). Physical seconds; no UI-time scaling.\n");
            int rows=Math.Min(entries.Count,maximumRows);
            for(int i=0;i<rows;i++)
            {
                var entry=entries[i];
                text.Append(Clean(entry.Id)).Append(" · t=").Append(N(entry.TimeSeconds)).Append(" s · ")
                    .Append(Clean(entry.Owner.Value)).Append(" = ").Append(N(entry.Value)).Append(' ').Append(entry.Unit)
                    .Append(" · ").Append(Clean(entry.TerminalA.Value)).Append(" → ").Append(Clean(entry.TerminalB.Value)).Append('\n');
            }
            if(rows<entries.Count) text.Append(entries.Count-rows).Append(" more row(s); export the pending schedule for the full plan.\n");
            text.Append("Boundary sample uses the previous law. The replacement applies only to intervals after the boundary; C/L state is retained.");
            return text.ToString();
        }

        public static string AppliedText(IReadOnlyList<TransientEventReceipt> receipts,int maximumRows=12)
        {
            if(receipts==null) throw new ArgumentNullException(nameof(receipts));
            if(maximumRows<1||maximumRows>TransientSession.MaximumReservedChangeIds)
                throw new ArgumentOutOfRangeException(nameof(maximumRows));
            var text=new StringBuilder();
            text.Append(receipts.Count).Append(" accepted new-law receipt(s).\n");
            int first=Math.Max(0,receipts.Count-maximumRows);
            if(first>0) text.Append("Showing newest ").Append(maximumRows).Append(". Export includes all retained receipts.\n");
            for(int i=first;i<receipts.Count;i++)
            {
                var receipt=receipts[i];
                text.Append(Clean(receipt.Id)).Append(" · boundary ").Append(N(receipt.BoundarySeconds))
                    .Append(" s · first new-law sample ").Append(N(receipt.FirstAcceptedSampleSeconds)).Append(" s");
                if(receipt.AppliedLaw!=null)
                    text.Append(" · ").Append(Clean(receipt.Owner.Value)).Append(" = ")
                        .Append(N(receipt.AppliedLaw.Value)).Append(' ').Append(receipt.AppliedLaw.Unit);
                text.Append('\n');
            }
            return text.ToString();
        }

        public static string AppliedCsv(IReadOnlyList<TransientEventReceipt> receipts)
        {
            if(receipts==null) throw new ArgumentNullException(nameof(receipts));
            var csv=new StringBuilder("id,owner,kind,boundary_absolute_s,first_accepted_new_law_absolute_s,value,unit,terminal_A,terminal_B,source_series_ohms,description\n");
            foreach(var receipt in receipts)
            {
                var law=receipt.AppliedLaw;
                csv.Append(Cell(receipt.Id)).Append(',').Append(Cell(receipt.Owner.Value)).Append(',').Append(receipt.Kind)
                    .Append(',').Append(N(receipt.BoundarySeconds)).Append(',').Append(N(receipt.FirstAcceptedSampleSeconds)).Append(',');
                if(law!=null) csv.Append(N(law.Value));
                csv.Append(',').Append(Cell(law?.Unit??"")).Append(',').Append(Cell(law==null?"":law.TerminalA.Value))
                    .Append(',').Append(Cell(law==null?"":law.TerminalB.Value)).Append(',');
                if(law!=null&&law.SeriesResistanceOhms.HasValue) csv.Append(N(law.SeriesResistanceOhms.Value));
                csv.Append(',').Append(Cell(receipt.Description)).Append('\n');
            }
            return csv.ToString();
        }

        public static string EntryLabel(TransientScheduleEntry entry)
        {
            if(entry==null) return "";
            return N(entry.TimeSeconds)+" s · "+Clean(entry.Owner.Value)+" → "+N(entry.Value)+" "+entry.Unit+" · "+Clean(entry.Id);
        }

        private static string N(double value)
        { return value.ToString("G17",CultureInfo.InvariantCulture); }

        private static string Clean(string text)
        {
            if(string.IsNullOrEmpty(text)) return "";
            var result=new StringBuilder(text.Length);
            foreach(char character in text) result.Append(char.IsControl(character)?' ':character);
            return result.ToString();
        }

        private static string Cell(string text)
        {
            text=text??"";
            // CSV may be opened in a spreadsheet. Force authored text to a
            // literal cell instead of allowing formula-like owner/description
            // fields to run when an exported report is opened interactively.
            string trimmed=text.TrimStart();
            if(trimmed.Length>0&&("=+-@".IndexOf(trimmed[0])>=0||text[0]=='\t'||text[0]=='\r')) text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }
    }
}
