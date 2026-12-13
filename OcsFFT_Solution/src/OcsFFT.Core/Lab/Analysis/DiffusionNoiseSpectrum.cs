using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiffusionNoiseContribution
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Model { get; internal set; }
        public double Variance { get; internal set; }
        public double RmsVolts=>Math.Sqrt(Variance);
    }
    public sealed partial class DiffusionNoiseReport
    {
        public IReadOnlyList<ResistorNoisePoint> Points { get; internal set; }
        public IReadOnlyList<DiffusionNoiseContribution> Contributions { get; internal set; }
        public IReadOnlyList<DiodeDiffusionNoise> Diodes { get; internal set; }
        public IReadOnlyList<NoiseSourceSpectrum> SourceSpectra { get; internal set; }
        public double Variance { get; internal set; }
        public double RmsVolts=>Math.Sqrt(Variance);
        public double QuadratureDifference { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public double ReceiverPoleHz { get; internal set; }
        public NetId Measured { get; internal set; }
        public NetId Reference { get; internal set; }
    }
    public static class DiffusionNoiseSpectrum
    {
        private static double Nonnegative(double value)
        {
            if(!double.IsFinite(value)||value<0)
                throw new ArgumentException("Diffusion-noise accumulation exceeds finite nonnegative support.");
            return value;
        }
        public static DiffusionNoiseReport Integrate(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,IList<DiodeElement> diodes,
            double start,double stop,int points,double ambient,NetId measured,NetId reference,double receiverPole=0,CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||primitives==null||values==null||diodes==null||diodes.Count==0||diodes.Count>64)
                throw new ArgumentException("Combined diffusion/Johnson noise requires a circuit and 1..64 explicitly modelled diodes.");
            if(!double.IsFinite(start)||!double.IsFinite(stop)||start<=0||stop<=start||points<3||points>4097||points%2==0||
                !double.IsFinite(receiverPole)||receiverPole<0)
                throw new ArgumentException("Noise requires finite positive band, odd 3..4097 samples and nonnegative receiver pole.");
            cancellation.ThrowIfCancellationRequested();
            var physical=PassiveNetwork.Compile(graph,new List<LabElement>(primitives),values,ambient);
            int branches=0,resistors=0;
            foreach(var element in physical.Elements)
            {
                if(element.Kind==ElementKind.VoltageSource||element.Kind==ElementKind.Inductor) branches++;
                if(element.Kind==ElementKind.Resistor||element.Kind==ElementKind.VoltageSource&&element.SeriesResistance!=null) resistors++;
            }
            double order=Math.Max(1,physical.Graph.Nets.Count+branches);
            double work=(100.0+points*(1.0+resistors+diodes.Count))*order*order*order;
            if(!double.IsFinite(work)||work>2e8)
                throw new ArgumentException("Combined diode/resistor noise whole-band dense/bias work budget exceeded.");
            var linear=BiasedAcCircuit.Create(physical.Graph,physical.Elements,new List<DiodeElement>(diodes),physical.StorageBindings);
            var elements=new List<LabElement>(linear.Elements);
            var resistorPlan=ResistorNoisePlan.FromBiased(physical.Graph,physical.Elements,elements,ambient);
            var readbacks = new Dictionary<ComponentInstanceId, DiodeBiasReadback>(linear.Diodes.Count);
            foreach (var bias in linear.Diodes)
                readbacks[bias.Component] = bias;
            var models=new List<DiodeDiffusionNoise>(diodes.Count);
            foreach(var diode in diodes)
            {
                DiodeBiasReadback readback;
                if(!readbacks.TryGetValue(diode.Owner, out readback))
                    throw new ArgumentException("Diode has no solved bias readback: "+diode.Owner);
                models.Add(DiodeDiffusionNoise.AtBias(diode,readback));
            }
            var owners=new HashSet<ComponentInstanceId>();
            foreach(var element in elements) owners.Add(element.Owner);
            var probe=new ComponentInstanceId("audit.diffusion.noise"); int suffix=0;
            while(owners.Contains(probe)) probe=new ComponentInstanceId("audit.diffusion.noise."+(++suffix));
            var drive=new Dictionary<ComponentInstanceId,AcExcitation>{{probe,new AcExcitation(1,0)}};
            // Assembly is synchronous and does not retain/mutate the element
            // list. Reuse one local transfer template; only its final source
            // slot changes. Never alter the caller's circuit or diode models.
            var injected = new List<LabElement>(elements.Count + 1);
            injected.AddRange(elements);
            var injections = new LabElement[diodes.Count];
            for (int j = 0; j < diodes.Count; j++)
                injections[j] = new LabElement(probe,ElementKind.CurrentSource,diodes[j].Anode,diodes[j].Cathode,null,
                    ParameterSpec.Exact("noise normalization","A",0,new Provenance(SourceKind.UserDefined,
                        "1 A transfer basis only, not a physical large-signal excitation")));
            injected.Add(injections[0]);
            double logStart = Math.Log(start), logSpan = Math.Log(stop) - logStart;
            var sampled=new List<ResistorNoisePoint>(points);
            var ledger=new NoiseSpectrumLedger();
            List<CircuitNoiseRow> previous=null;
            double[] integrals=null;
            List<CircuitNoiseRow> identities=null;
            double total=0,coarse=0,coarseFrequency=0,coarseDensity=0;
            for(int i=0;i<points;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double frequency=i==0?start:i==points-1?stop:Math.Exp(logStart+logSpan*i/(points-1));
                if(!double.IsFinite(frequency)||i>0&&frequency<=sampled[i-1].FrequencyHz)
                    throw new ArgumentException("Noise frequency grid is not numerically distinct.");
                var rows=new List<CircuitNoiseRow>(resistorPlan.AtFrequency(frequency,measured,reference,cancellation));
                AcRepeatedRightHandSides factors = null;
                for(int j=0;j<diodes.Count;j++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var diode=diodes[j]; var model=models[j];
                    injected[elements.Count] = injections[j];
                    AssemblyFailure failure; string detail;
                    var response=AcAnalysis.AtFrequencyRepeated(injected,physical.Graph,frequency,measured,reference,out failure,out detail,drive,ref factors);
                    if(!response.HasValue) throw new ArgumentException("Diode noise transfer refused: "+detail);
                    double gain=Nonnegative(response.Value.Magnitude*response.Value.Magnitude);
                    rows.Add(new CircuitNoiseRow {Primitive=diode.Owner,Model="n=1 bidirectional junction diffusion shot noise",OutputPowerDensity=Nonnegative(model.TerminalShotDensity*gain)});
                    rows.Add(new CircuitNoiseRow {Primitive=diode.Owner,Model="diode internal Rs Johnson noise at model T",OutputPowerDensity=Nonnegative(model.SeriesResistorTerminalDensity*gain)});
                }
                double ratio=receiverPole==0?0:frequency<=receiverPole?frequency/receiverPole:receiverPole/frequency;
                double weight=receiverPole==0?1:frequency<=receiverPole?1/(1+ratio*ratio):ratio*ratio/(1+ratio*ratio);
                if(integrals==null) {integrals=new double[rows.Count]; identities=rows;}
                if(rows.Count!=integrals.Length) throw new ArgumentException("Noise source identities changed across frequency.");
                double density=0;
                for(int j=0;j<rows.Count;j++)
                {
                    rows[j].OutputPowerDensity=Nonnegative(rows[j].OutputPowerDensity*weight);
                    density=Nonnegative(density+rows[j].OutputPowerDensity);
                    if(i>0)
                    {
                        double width=(frequency-sampled[i-1].FrequencyHz)/2;
                        integrals[j]=Nonnegative(integrals[j]+width*previous[j].OutputPowerDensity+width*rows[j].OutputPowerDensity);
                    }
                }
                ledger.Append(frequency,rows);
                total=0;
                foreach(double integral in integrals) total=Nonnegative(total+integral);
                if(i%2==0)
                {
                    if(i>0) {double width=(frequency-coarseFrequency)/2; coarse=Nonnegative(coarse+width*coarseDensity+width*density);}
                    coarseFrequency=frequency; coarseDensity=density;
                }
                sampled.Add(new ResistorNoisePoint {FrequencyHz=frequency,OutputPowerDensity=density,CumulativeVariance=total});
                previous=rows;
            }
            var contributions=new List<DiffusionNoiseContribution>();
            for(int i=0;i<integrals.Length;i++) contributions.Add(new DiffusionNoiseContribution {Primitive=identities[i].Primitive,Model=identities[i].Model,Variance=integrals[i]});
            contributions.Sort((a,b)=>b.Variance.CompareTo(a.Variance));
            cancellation.ThrowIfCancellationRequested();
            return new DiffusionNoiseReport {Points=sampled.AsReadOnly(),SourceSpectra=ledger.Seal(total),Contributions=contributions.AsReadOnly(),Diodes=models.AsReadOnly(),Variance=total,
                QuadratureDifference=Math.Abs(total-coarse),AmbientCelsius=ambient,ReceiverPoleHz=receiverPole,Measured=measured,Reference=reference};
        }
    }
}
