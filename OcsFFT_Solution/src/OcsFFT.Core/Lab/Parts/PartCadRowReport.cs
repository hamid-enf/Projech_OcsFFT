using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Source-grid inspection only. Does not snap noisy coordinates
    /// to a standard pitch or decide whether the physical package is correct.</summary>
    public static class PartCadRowReport
    {
        public static string Create(PartNumberReference part)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            var columns=new SortedDictionary<double,List<PartCadPad>>();
            foreach(var pad in part.Pads)
            {
                if(!columns.TryGetValue(pad.Xmm,out var column))
                {
                    column=new List<PartCadPad>();
                    columns.Add(pad.Xmm,column);
                }
                column.Add(pad);
            }
            var text=new StringBuilder();
            text.AppendLine("EXACT-X SOURCE PAD COLUMNS — not a physical pitch/tolerance certificate");
            foreach(var pair in columns)
            {
                pair.Value.Sort((a,b)=>a.Ymm.CompareTo(b.Ymm));
                text.Append("Source X=").Append(N(pair.Key)).Append(" mm; ").Append(pair.Value.Count).AppendLine(" land centers:");
                PartCadPad prior=null;
                foreach(var pad in pair.Value)
                {
                    text.Append("  pad ").Append(pad.Number).Append(" Y=").Append(N(pad.Ymm)).Append(" mm");
                    if(prior!=null) text.Append("; ΔY from previous source center=").Append(N(pad.Ymm-prior.Ymm)).Append(" mm");
                    text.AppendLine();
                    prior=pad;
                }
            }
            var ordered=new List<KeyValuePair<double,List<PartCadPad>>>(columns);
            if(ordered.Count==2&&ordered[0].Value.Count==ordered[1].Value.Count)
            {
                var left=ordered[0].Value;
                var right=ordered[1].Value;
                text.AppendLine("Two equally populated exact-X columns: sorted-Y pair offsets below are descriptive source-coordinate differences, not verified pin-pair functions.");
                for(int i=0;i<left.Count;i++)
                {
                    text.Append("  source pads ").Append(left[i].Number).Append(" / ").Append(right[i].Number)
                        .Append(": right-minus-left Y=").Append(N(right[i].Ymm-left[i].Ymm)).AppendLine(" mm");
                }
                text.AppendLine("A nonzero row offset is preserved. It may be an intended CAD choice or a source error; this report does not correct it or certify the manufacturer's mechanical drawing.");
            }
            else text.AppendLine("No two equally populated exact-X columns: no paired-row pitch or symmetry is inferred.");
            text.AppendLine("Grouping uses exact extracted X values; small differences create separate columns rather than being hidden by a grid tolerance. Displayed differences use floating-point arithmetic, so their final digits are not metrology precision or a manufacturing limit.");
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G12",CultureInfo.InvariantCulture); }
    }
}
