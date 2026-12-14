using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilCumulativeRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double Input { get; }
        public double Storage { get; }
        public double Defect { get; }
        public double Export { get; }
        public double Acoustic { get; }
        public double Heat { get; }
        public double Closure => Input-Storage-Defect-Export;
        internal MovingCoilCumulativeRow(int endpoint,double seconds,double input,double storage,double defect,double export,double acoustic,double heat)
        {
            Endpoint=endpoint;
            Seconds=seconds;
            Input=input;
            Storage=storage;
            Defect=defect;
            Export=export;
            Acoustic=acoustic;
            Heat=heat;
        }
    }
    public sealed class MovingCoilCumulativeReview
    {
        public IReadOnlyList<MovingCoilCumulativeRow> Rows { get; }
        public double MaximumClosure => Rows.Max(p=>Math.Abs(p.Closure));
        public MovingCoilCumulativeReview(PhysicalAssemblyRun run,string component)
        {
            var history=new MovingCoilHistory(run,component);
            var rows=new List<MovingCoilCumulativeRow> {new MovingCoilCumulativeRow(0,run.Samples[0].Seconds,0,0,0,0,0,0)};
            double input=0,storage=0,defect=0,export=0,acoustic=0,heat=0;
            int endpoint=0;
            foreach(var interval in history.Intervals)
            {
                endpoint++;
                input+=interval.TerminalWork;
                storage+=interval.StoredIncrement;
                defect+=interval.MethodDefect;
                export+=interval.ExportWork;
                acoustic+=interval.Reconstructed.AcousticWork;
                heat+=interval.Step*interval.Reconstructed.Heat;
                rows.Add(new MovingCoilCumulativeRow(endpoint,interval.End,input,storage,defect,export,acoustic,heat));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Rows.Last();
            return "Actual running moving-coil energy inventory\nFinal input / storage / numerical defect / export "+N(p.Input)+" / "+N(p.Storage)+" / "+N(p.Defect)+" / "+N(p.Export)+" J\nAcoustic subset of export "+N(p.Acoustic)+" J; irreversible internal heat (already in thermal balance) "+N(p.Heat)+" J\nFinal closure "+N(p.Closure)+" J; maximum absolute running closure "+N(MaximumClosure)+" J\nOrigin row is a zero work accumulator, not zero initial stored energy. Signed work can decrease during regeneration. Heat and acoustic subsets must not be subtracted twice. Running sums disclose cancellation that final residual alone can conceal; no convergence or efficiency acceptance is inferred.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,input_J,storage_increment_J,numerical_defect_J,ambient_acoustic_export_J,acoustic_subset_J,internal_heat_J,closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),N(p.Input),N(p.Storage),N(p.Defect),N(p.Export),N(p.Acoustic),N(p.Heat),N(p.Closure)));
            return text.ToString();
        }
    }
}
