using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacLoadPoint
    {
        public double LoadOhms { get; }
        public double SourceOhms { get; }
        public int Code { get; }
        public double Reference { get; }
        public double Output { get; }
        public double IdealizedVolts { get; }
        public double LoadingError => Output-IdealizedVolts;
        public double ReferenceSag { get; }
        public double ReferenceCurrent { get; }
        public double SourcePower { get; }
        public double SourceHeat { get; }
        public double LoadHeat { get; }
        public double LadderHeat { get; }
        public double Closure { get; }
        internal WeightedDacLoadPoint(WeightedDacCodePoint point,double emf,double source,double load)
        {
            LoadOhms=load;
            SourceOhms=source;
            Code=point.Code;
            Reference=point.Reference;
            Output=point.Output;
            IdealizedVolts=emf*Code/15;
            ReferenceSag=emf-Reference;
            ReferenceCurrent=point.ReferenceCurrent;
            SourcePower=point.SourcePower;
            SourceHeat=point.SourceHeat;
            LoadHeat=point.LoadHeat;
            LadderHeat=point.LadderHeat;
            Closure=point.Closure;
        }
    }
    public sealed class WeightedDacLoadSweep
    {
        public IReadOnlyList<WeightedDacLoadPoint> Points { get; }
        public double Emf { get; }
        public double Kelvin { get; }
        public double LargestAbsoluteLoadingError { get; }
        public double LargestAbsoluteClosure { get; }
        public WeightedDacLoadSweep(WeightedDacModel model,double emf,double kelvin,IEnumerable<double> sourceOhms,IEnumerable<double> loadOhms)
        {
            if(model==null||sourceOhms==null||loadOhms==null) throw new ArgumentNullException();
            var sources=sourceOhms.ToArray();
            var loads=loadOhms.ToArray();
            if(sources.Length==0||loads.Length==0||sources.Length>32||loads.Length>32) throw new ArgumentException("Explicit nonempty bounded source/load grids required.");
            foreach(double resistance in sources.Concat(loads))
                if(!double.IsFinite(resistance)||resistance<=0||resistance>1e15) throw new ArgumentException("Finite positive resistance up to 1e15 ohm required.");
            model.RequireKelvin(kelvin);
            Emf=emf;
            Kelvin=kelvin;
            var rows=new List<WeightedDacLoadPoint>();
            foreach(double source in sources)
            {
                foreach(double load in loads)
                {
                    var curve=new WeightedDacCodeCurve(model,emf,source,load,kelvin);
                    foreach(var point in curve.Points) rows.Add(new WeightedDacLoadPoint(point,emf,source,load));
                }
            }
            Points=rows.AsReadOnly();
            LargestAbsoluteLoadingError=rows.Max(p=>Math.Abs(p.LoadingError));
            LargestAbsoluteClosure=rows.Max(p=>Math.Abs(p.Closure));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate passive two-node source/load sensitivity grid\n");
            text.AppendLine("Explicit reference EMF "+N(Emf)+" V, fixed die "+N(Kelvin)+" K; code/source/load cases "+Points.Count);
            foreach(var group in Points.GroupBy(p=>(p.SourceOhms,p.LoadOhms)))
            {
                var maximum=group.OrderByDescending(p=>Math.Abs(p.LoadingError)).First();
                text.AppendLine("Source "+N(group.Key.SourceOhms)+" ohm; load "+N(group.Key.LoadOhms)+" ohm | worst idealized nominal-reference error at code "+maximum.Code+": "+N(maximum.LoadingError)+" V");
                text.AppendLine("  Largest reference sag "+N(group.Max(p=>p.ReferenceSag))+" V | largest reference current "+N(group.Max(p=>p.ReferenceCurrent))+" A | largest source delivered power "+N(group.Max(p=>p.SourcePower))+" W");
                text.AppendLine("  Maximum absolute passive power closure "+N(group.Max(p=>Math.Abs(p.Closure)))+" W");
            }
            text.AppendLine("This is a separate algebraic sensitivity exercise, not an actual receipt, transient replay, calibration fit or parameter change. All gates are assumed binary and enable asserted, die held fixed. The finite actual gate divider generally differs. Error is referenced to nominal source EMF times code/15; it combines source sag, loading and leakage, not INL/DNL. The nominal ideal transfer has no dummy termination. Both source and load remain finite. Source heat, load heat and internal ladder/leak heat are separate. No thermal feedback is iterated and no speed/accuracy specification is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("source_ohm,load_ohm,code,reference_V,output_V,ideal_nominal_V,loading_error_V,reference_sag_V,reference_A,source_delivered_W,source_heat_W,load_heat_W,ladder_heat_W,closure_W\n");
            foreach(var point in Points)
            {
                text.AppendLine(string.Join(",",N(point.SourceOhms),N(point.LoadOhms),point.Code,N(point.Reference),N(point.Output),N(point.IdealizedVolts),N(point.LoadingError),N(point.ReferenceSag),N(point.ReferenceCurrent),N(point.SourcePower),N(point.SourceHeat),N(point.LoadHeat),N(point.LadderHeat),N(point.Closure)));
            }
            return text.ToString();
        }
    }
}
