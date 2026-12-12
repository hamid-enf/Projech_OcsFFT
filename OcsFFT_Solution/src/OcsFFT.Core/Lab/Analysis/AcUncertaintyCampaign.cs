using System;
using System.Collections.Generic;
using System.Threading;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcUncertaintyRun
    {
        public int Index { get; internal set; }
        public IReadOnlyDictionary<string,double> Assignments { get; internal set; }
        public AcPoint? Response { get; internal set; }
        public string Failure { get; internal set; }
    }
    public sealed class AcUncertaintyStatistics
    {
        public int Successful { get; internal set; }
        public int Refused { get; internal set; }
        public double? MeanReal { get; internal set; }
        public double? MeanImaginary { get; internal set; }
        public double? MeanMagnitude { get; internal set; }
        public double? SampleStandardDeviationMagnitude { get; internal set; }
        public double? MinimumMagnitude { get; internal set; }
        public double? MaximumMagnitude { get; internal set; }
        public double? MagnitudeP05 { get; internal set; }
        public double? MagnitudeMedian { get; internal set; }
        public double? MagnitudeP95 { get; internal set; }
        internal static AcUncertaintyStatistics From(IReadOnlyList<AcUncertaintyRun> rows)
        {
            var magnitudes=new List<double>();
            double real=0,imag=0,mean=0,m2=0;
            foreach(var row in rows)
            {
                if(!row.Response.HasValue)
                    continue;
                var p=row.Response.Value;
                int count=magnitudes.Count+1;
                double delta=p.Magnitude-mean;
                mean+=delta/count;
                m2+=delta*(p.Magnitude-mean);
                real+=(p.Real-real)/count;
                imag+=(p.Imaginary-imag)/count;
                if(!double.IsFinite(mean)||!double.IsFinite(m2)||!double.IsFinite(real)||!double.IsFinite(imag))
                    throw new InvalidOperationException("Uncertainty statistical accumulation exceeds finite numeric support.");
                magnitudes.Add(p.Magnitude);
            }
            magnitudes.Sort();
            var result=new AcUncertaintyStatistics {Successful=magnitudes.Count,Refused=rows.Count-magnitudes.Count};
            if(magnitudes.Count==0)
                return result;
            result.MeanReal=real;
            result.MeanImaginary=imag;
            result.MeanMagnitude=mean;
            result.MinimumMagnitude=magnitudes[0];
            result.MaximumMagnitude=magnitudes[magnitudes.Count-1];
            result.MagnitudeP05=Quantile(magnitudes,.05);
            result.MagnitudeMedian=Quantile(magnitudes,.5);
            result.MagnitudeP95=Quantile(magnitudes,.95);
            if(magnitudes.Count>1)
                result.SampleStandardDeviationMagnitude=Math.Sqrt(Math.Max(0,m2/(magnitudes.Count-1)));
            return result;
        }
        private static double Quantile(List<double> sorted,double fraction)
        {
            double location=(sorted.Count-1)*fraction;
            int lower=(int)Math.Floor(location),upper=(int)Math.Ceiling(location);
            double t=location-lower;
            return (1-t)*sorted[lower]+t*sorted[upper];
        }
    }
    public static class AcUncertaintyCampaign
    {
        internal static string DescribeDrive(IReadOnlyDictionary<ComponentInstanceId,AcExcitation> drive)
        {
            if(drive==null)
                return "Legacy 1 V on every voltage source; zero-valued current/readout sources have zero AC. Nonzero current sources require an explicit drive map.";
            var ids=new List<ComponentInstanceId>(drive.Keys);
            ids.Sort((a,b)=>string.CompareOrdinal(a.Value,b.Value));
            var text=new StringBuilder("Explicit independent peak phasors (V for voltage source, A for current source); all unlisted sources zero: ");
            foreach(var id in ids)
                text.Append(id).Append('=').Append(drive[id].Real.ToString("G17",CultureInfo.InvariantCulture)).Append("+j(")
                    .Append(drive[id].Imaginary.ToString("G17",CultureInfo.InvariantCulture)).Append("); ");
            return text.ToString();
        }
        internal static AcPoint Solve(CircuitGraph graph,AcUncertaintyCircuit circuit,double frequency,double ambient,NetId measured,NetId reference,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitation)
        {
            var network=PassiveNetwork.Compile(graph,circuit.Elements,circuit.Values,ambient);
            var linear=BiasedAcCircuit.Create(network.Graph,network.Elements,circuit.Diodes,network.StorageBindings);
            AssemblyFailure failure;
            string detail;
            var response=AcAnalysis.AtFrequency(new List<LabElement>(linear.Elements),network.Graph,frequency,measured,reference,out failure,out detail,excitation);
            if(!response.HasValue)
                throw new ArgumentException(detail);
            if(!double.IsFinite(response.Value.Real)||!double.IsFinite(response.Value.Imaginary)||!double.IsFinite(response.Value.Magnitude))
                throw new ArgumentException("Nonfinite uncertainty response refused.");
            return response.Value;
        }
        public static AcUncertaintyReport Run(CircuitGraph graph,AcUncertaintyCatalog catalog,AcUncertaintyDesign design,double frequency,double ambient,
            NetId measured,NetId reference,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitation=null,CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||catalog==null||design==null)
                throw new ArgumentNullException();
            if(!ReferenceEquals(catalog,design.Catalog))
                throw new ArgumentException("Sampling design belongs to another parameter catalog.");
            if(!double.IsFinite(frequency)||frequency<=0||!double.IsFinite(ambient)||ambient<=-273.15)
                throw new ArgumentException("Uncertainty campaign requires finite positive frequency and absolute temperature.");
            cancellation.ThrowIfCancellationRequested();
            var drive=excitation==null?null:new ReadOnlyDictionary<ComponentInstanceId,AcExcitation>(new Dictionary<ComponentInstanceId,AcExcitation>(excitation));
            var snapshot=new CircuitGraph();
            foreach(var net in graph.Nets)
                snapshot.AddNet(net.Id,net.IsGround);
            var baselineCircuit=catalog.Instantiate(catalog.TypicalAssignments());
            var baselineNetwork=PassiveNetwork.Compile(snapshot,baselineCircuit.Elements,baselineCircuit.Values,ambient);
            int branches=0;
            foreach(var e in baselineNetwork.Elements)
            {
                if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor)
                    branches++;
            }
            double order=Math.Max(1,baselineNetwork.Graph.Nets.Count+branches);
            // Parameter-dependent topology may activate currently zero parasitics.
            double topologyAllowance=4*catalog.Parameters.Count;
            double guardedOrder=order+topologyAllowance;
            double work=(1.0+design.Samples)*guardedOrder*guardedOrder*guardedOrder*(baselineCircuit.Diodes.Count>0?100:2);
            if(!double.IsFinite(work)||work>2e8)
                throw new ArgumentException("Joint AC uncertainty campaign exceeds conservative dense/topology work budget; reduce samples or varying parameters.");
            var assignments=design.Generate();
            if(assignments.Count!=design.Samples)
                throw new ArgumentException("Sampling design produced inconsistent sample count.");
            var report=new AcUncertaintyReport
            {
                Baseline=Solve(snapshot,baselineCircuit,frequency,ambient,measured,reference,drive),
                ExcitationDescription=DescribeDrive(drive),
                AmbientCelsius=ambient,
                Design=design,
                Parameters=catalog.Parameters,
                HeldFixed=catalog.HeldFixed,
                Measured=measured,
                Reference=reference
            };
            var rows=new List<AcUncertaintyRun>();
            for(int i=0;i<assignments.Count;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var row=new AcUncertaintyRun {Index=i+1,Assignments=assignments[i]};
                try
                {
                    var variant=catalog.Instantiate(assignments[i]);
                    row.Response=Solve(snapshot,variant,frequency,ambient,measured,reference,drive);
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                {
                    row.Failure=ex.Message;
                }
                rows.Add(row);
            }
            cancellation.ThrowIfCancellationRequested();
            report.Runs=rows.AsReadOnly();
            report.Statistics=AcUncertaintyStatistics.From(report.Runs);
            return report;
        }
    }
}
