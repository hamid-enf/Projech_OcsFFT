using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcBandCell
    {
        public double FrequencyHz { get; internal set; }
        public AcPoint? Response { get; internal set; }
        public string Failure { get; internal set; }
        public double? SignedMaskMarginVolts { get; internal set; }
    }
    public sealed class AcBandRun
    {
        public int Index { get; internal set; }
        public IReadOnlyDictionary<string,double> Assignments { get; internal set; }
        public IReadOnlyList<AcBandCell> Cells { get; internal set; }
        public int RefusedPoints { get; internal set; }
        public int ViolatingPoints { get; internal set; }
        public bool Complete => RefusedPoints==0;
        public string MaskStatus { get; internal set; }
        public AcPoint? ObservedPeak { get; internal set; }
        public double? MinimumMaskMarginVolts { get; internal set; }
    }
    public sealed class AcBandEnvelope
    {
        public double FrequencyHz { get; internal set; }
        public AcUncertaintyStatistics Statistics { get; internal set; }
        public int ViolatingSamples { get; internal set; }
        public int? MinimumSample { get; internal set; }
        public int? MaximumSample { get; internal set; }
    }
    public sealed partial class AcBandUncertaintyReport
    {
        public AcUncertaintyDesign Design { get; internal set; }
        public IReadOnlyList<AcUncertaintyParameter> Parameters { get; internal set; }
        public IReadOnlyList<string> HeldFixed { get; internal set; }
        public IReadOnlyList<double> Frequencies { get; internal set; }
        public IReadOnlyList<AcBandRun> Runs { get; internal set; }
        public IReadOnlyList<AcBandEnvelope> Envelopes { get; internal set; }
        public AcBandRun Baseline { get; internal set; }
        public AcBandMask Mask { get; internal set; }
        public string ExcitationDescription { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public NetId Measured { get; internal set; }
        public NetId Reference { get; internal set; }
    }
    public static class AcBandUncertainty
    {
        private sealed class Plan
        {
            public CircuitGraph Graph;
            public List<LabElement> Elements;
        }
        private static Plan Prepare(CircuitGraph graph,AcUncertaintyCatalog catalog,IReadOnlyDictionary<string,double> assignments,double ambient)
        {
            var circuit=catalog.Instantiate(assignments);
            var physical=PassiveNetwork.Compile(graph,circuit.Elements,circuit.Values,ambient);
            var local=BiasedAcCircuit.Create(physical.Graph,physical.Elements,circuit.Diodes,physical.StorageBindings);
            return new Plan {Graph=physical.Graph,Elements=new List<LabElement>(local.Elements)};
        }
        private static AcBandRun Sweep(int index,CircuitGraph graph,AcUncertaintyCatalog catalog,IReadOnlyDictionary<string,double> assignments,
            IReadOnlyList<double> frequencies,double ambient,NetId measured,NetId reference,AcBandMask mask,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> drive,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Plan plan=null;
            string prepareFailure=null;
            try
            {
                plan=Prepare(graph,catalog,assignments,ambient);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                prepareFailure="Compile/bias refused for entire sample: "+ex.Message;
            }
            var run=new AcBandRun {Index=index,Assignments=assignments};
            var cells=new List<AcBandCell>();
            foreach(double frequency in frequencies)
            {
                token.ThrowIfCancellationRequested();
                var cell=new AcBandCell {FrequencyHz=frequency,Failure=prepareFailure};
                if(plan!=null)
                {
                    try
                    {
                        AssemblyFailure failure;
                        string detail;
                        var value=AcAnalysis.AtFrequency(plan.Elements,plan.Graph,frequency,measured,reference,out failure,out detail,drive);
                        if(!value.HasValue)
                            throw new ArgumentException(detail);
                        if(!double.IsFinite(value.Value.Real)||!double.IsFinite(value.Value.Imaginary)||!double.IsFinite(value.Value.Magnitude))
                            throw new ArgumentException("Nonfinite AC band response refused.");
                        cell.Response=value;
                        if(mask!=null)
                        {
                            var limit=mask.At(frequency);
                            double margin=Math.Min(value.Value.Magnitude-limit.MinimumVolts,limit.MaximumVolts-value.Value.Magnitude);
                            cell.SignedMaskMarginVolts=margin;
                            if(margin<0)
                                run.ViolatingPoints++;
                            if(!run.MinimumMaskMarginVolts.HasValue||margin<run.MinimumMaskMarginVolts.Value)
                                run.MinimumMaskMarginVolts=margin;
                        }
                        if(!run.ObservedPeak.HasValue||value.Value.Magnitude>run.ObservedPeak.Value.Magnitude)
                            run.ObservedPeak=value;
                    }
                    catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                    {
                        cell.Response=null;
                        cell.Failure=ex.Message;
                    }
                }
                if(!cell.Response.HasValue)
                    run.RefusedPoints++;
                cells.Add(cell);
            }
            run.Cells=cells.AsReadOnly();
            run.MaskStatus=mask==null?"not requested":run.ViolatingPoints>0?"observed violation":run.Complete?"within mask at sampled points only":"indeterminate (refused points)";
            return run;
        }
        private static IReadOnlyList<AcBandEnvelope> Summarize(IReadOnlyList<AcBandRun> runs,IReadOnlyList<double> frequencies)
        {
            var result=new List<AcBandEnvelope>();
            for(int i=0;i<frequencies.Count;i++)
            {
                var rows=new List<AcUncertaintyRun>();
                var envelope=new AcBandEnvelope {FrequencyHz=frequencies[i]};
                double min=double.PositiveInfinity,max=double.NegativeInfinity;
                foreach(var run in runs)
                {
                    var cell=run.Cells[i];
                    rows.Add(new AcUncertaintyRun {Index=run.Index,Response=cell.Response,Failure=cell.Failure});
                    if(!cell.Response.HasValue)
                        continue;
                    double magnitude=cell.Response.Value.Magnitude;
                    if(magnitude<min)
                    {
                        min=magnitude;
                        envelope.MinimumSample=run.Index;
                    }
                    if(magnitude>max)
                    {
                        max=magnitude;
                        envelope.MaximumSample=run.Index;
                    }
                    if(cell.SignedMaskMarginVolts.HasValue&&cell.SignedMaskMarginVolts.Value<0)
                        envelope.ViolatingSamples++;
                }
                envelope.Statistics=AcUncertaintyStatistics.From(rows);
                result.Add(envelope);
            }
            return result.AsReadOnly();
        }
        public static AcBandUncertaintyReport Run(CircuitGraph graph,AcUncertaintyCatalog catalog,AcUncertaintyDesign design,
            double start,double stop,int points,double ambient,NetId measured,NetId reference,AcBandMask mask=null,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitation=null,CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||catalog==null||design==null||!ReferenceEquals(catalog,design.Catalog))
                throw new ArgumentException("Band campaign needs a matching nonnull graph/catalog/design.");
            if(!double.IsFinite(ambient)||ambient<=-273.15)
                throw new ArgumentException("Band campaign needs positive finite absolute temperature.");
            cancellation.ThrowIfCancellationRequested();
            var frequencies=AcBandMask.Grid(start,stop,points,mask);
            if((long)(design.Samples+1)*frequencies.Count>65536)
                throw new ArgumentException("Band campaign exceeds 65536 stored responses; reduce samples or frequencies.");
            var snapshot=new CircuitGraph();
            foreach(var net in graph.Nets)
                snapshot.AddNet(net.Id,net.IsGround);
            var typical=catalog.TypicalAssignments();
            var circuit=catalog.Instantiate(typical);
            var physical=PassiveNetwork.Compile(snapshot,circuit.Elements,circuit.Values,ambient);
            int branches=0;
            foreach(var element in physical.Elements)
                if(element.Kind==ElementKind.VoltageSource||element.Kind==ElementKind.Inductor)
                    branches++;
            double order=Math.Max(1,physical.Graph.Nets.Count+branches+4*catalog.Parameters.Count);
            double work=(1.0+design.Samples)*(frequencies.Count+(circuit.Diodes.Count>0?100:2))*order*order*order;
            if(!double.IsFinite(work)||work>2e8)
                throw new ArgumentException("Band campaign exceeds conservative dense/topology work budget; reduce samples, frequencies or varying parameters.");
            var drive=excitation==null?null:new ReadOnlyDictionary<ComponentInstanceId,AcExcitation>(new Dictionary<ComponentInstanceId,AcExcitation>(excitation));
            var baseline=Sweep(0,snapshot,catalog,typical,frequencies,ambient,measured,reference,mask,drive,cancellation);
            if(!baseline.Complete)
            {
                foreach(var cell in baseline.Cells)
                    if(cell.Failure!=null)
                        throw new ArgumentException("Typical band baseline refused: "+cell.Failure);
            }
            var assignments=design.Generate();
            var runs=new List<AcBandRun>();
            for(int i=0;i<assignments.Count;i++)
                runs.Add(Sweep(i+1,snapshot,catalog,assignments[i],frequencies,ambient,measured,reference,mask,drive,cancellation));
            cancellation.ThrowIfCancellationRequested();
            var envelopes=Summarize(runs,frequencies);
            cancellation.ThrowIfCancellationRequested();
            return new AcBandUncertaintyReport
            {
                Design=design,Parameters=catalog.Parameters,HeldFixed=catalog.HeldFixed,Frequencies=frequencies,Runs=runs.AsReadOnly(),
                Envelopes=envelopes,Baseline=baseline,Mask=mask,ExcitationDescription=AcUncertaintyCampaign.DescribeDrive(drive),
                AmbientCelsius=ambient,Measured=measured,Reference=reference
            };
        }
    }
}
