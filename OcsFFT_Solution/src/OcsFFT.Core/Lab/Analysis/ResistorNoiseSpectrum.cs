using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ResistorNoisePoint
    {
        public double FrequencyHz { get; internal set; }
        public double OutputPowerDensity { get; internal set; }
        public double CumulativeVariance { get; internal set; }
        public double VoltsPerRootHz => Math.Sqrt(OutputPowerDensity);
    }
    public sealed class IntegratedResistorNoise
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Model { get; internal set; }
        public double OutputVariance { get; internal set; }
        public double RmsVolts => Math.Sqrt(OutputVariance);
    }
    public sealed class ResistorNoiseSpectrum
    {
        public IReadOnlyList<ResistorNoisePoint> Points { get; internal set; }
        public IReadOnlyList<IntegratedResistorNoise> Contributions { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public double OutputVariance { get; internal set; }
        public double RmsVolts => Math.Sqrt(OutputVariance);
        /// <summary>Absolute fine/coarse quadrature difference (V^2), not a rigorous error bound.</summary>
        public double QuadratureDifference { get; internal set; }
        public double ReceiverBandwidthHz { get; internal set; }
        public ElectrothermalDcResult ThermalEquilibrium { get; internal set; }
        public string ToCsv()
        {
            var b=new StringBuilder("# One-sided uncorrelated classical resistor Johnson noise; local AC bias; NOT total physical noise\n");
            b.Append("# ambient_C=").Append(F(AmbientCelsius)).Append(",receiver_first_order_Hz=").Append(F(ReceiverBandwidthHz)).AppendLine();
            b.Append("# band_rms_V=").Append(F(RmsVolts)).Append(",quadrature_difference_V2=").Append(F(QuadratureDifference)).AppendLine();
            if(ThermalEquilibrium!=null)
            {
                b.Append("# resistor_thermal_equilibrium=").Append(Q(ThermalEquilibrium.Stability)).AppendLine();
                foreach(var t in ThermalEquilibrium.Resistors) b.Append("# thermal,").Append(Q(t.Component.Value)).Append(',').Append(F(t.Celsius)).Append(" C,").Append(F(t.PowerWatts)).Append(" W,").Append(F(t.ResistanceOhms)).AppendLine(" ohm");
            }
            b.AppendLine("frequency_Hz,output_PSD_V2_per_Hz,output_ASD_V_per_sqrt_Hz,cumulative_variance_V2");
            foreach(var p in Points) b.Append(F(p.FrequencyHz)).Append(',').Append(F(p.OutputPowerDensity)).Append(',').Append(F(p.VoltsPerRootHz)).Append(',').Append(F(p.CumulativeVariance)).AppendLine();
            b.AppendLine("# integrated primitive contributions (uncorrelated variances add, RMS values do not)");
            b.AppendLine("primitive,model,band_variance_V2,band_rms_V");
            foreach(var row in Contributions) b.Append(Q(row.Primitive.Value)).Append(',').Append(Q(row.Model)).Append(',').Append(F(row.OutputVariance)).Append(',').Append(F(row.RmsVolts)).AppendLine();
            b.AppendLine("# Finite requested band only; no DC-to-infinity extrapolation. Fine/coarse difference is not physical/model error or guaranteed quadrature accuracy.");
            b.AppendLine("# Unbound resistors stay at ambient; optional bound-resistor DC equilibrium is frozen during AC/noise. No thermal fluctuation coupling, shot/flicker/excess/correlated/quantum noise, diode charge dynamics or calibrated receiver. Receiver weighting is one ideal first-order pole, not scope acquisition.");
            return b.ToString();
        }
        private static string F(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value)
        {
            // Quoting alone does not suppress spreadsheet formulas in loaded IDs.
            string trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0) value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
    }
    /// <summary>Reusable DC-biased transfer network. The physical resistor list
    /// is distinct from derivative resistors introduced by diode linearization.</summary>
    public sealed partial class ResistorNoisePlan
    {
        private sealed class Transfer
        {
            public ComponentInstanceId Owner;
            public string Model;
            public LabElement Injection;
            public Dictionary<ComponentInstanceId,AcExcitation> Drives;
            public double InputDensity;
        }
        private readonly CircuitGraph _graph=new CircuitGraph();
        private readonly List<Transfer> _transfers=new List<Transfer>();
        private readonly List<LabElement> _linear;
        private readonly double _ambient;
        private readonly double _order;
        public ElectrothermalDcResult ThermalEquilibrium { get; private set; }
        private ResistorNoisePlan(CircuitGraph graph,IList<LabElement> physical,IList<LabElement> linear,double ambient,IReadOnlyDictionary<ComponentInstanceId,double> temperatures=null)
        {
            if(!double.IsFinite(ambient)||ambient<=-273.15) throw new ArgumentException("Johnson noise requires positive finite absolute temperature.");
            foreach(var n in graph.Nets) _graph.AddNet(n.Id,n.IsGround);
            _linear=new List<LabElement>(linear); _ambient=ambient;
            var owners=new HashSet<ComponentInstanceId>(); int branches=0;
            foreach(var e in linear) { owners.Add(e.Owner); if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor) branches++; }
            _order=Math.Max(1,graph.Nets.Count+branches);
            var test=new ComponentInstanceId("audit.noise"); int suffix=0;
            while(owners.Contains(test)) test=new ComponentInstanceId("audit.noise."+(++suffix).ToString(CultureInfo.InvariantCulture));
            const double k=1.380649e-23; double kt4=4*k*(ambient+273.15);
            foreach(var e in physical)
            {
                if(e.Kind==ElementKind.Resistor&&e.Primary.Typ>0)
                {
                    var injected=new LabElement(test,ElementKind.CurrentSource,e.NetA,e.NetB,null,
                        ParameterSpec.Exact("In","A",0,new Provenance(SourceKind.UserDefined,"Unit Norton source for thermal-noise transfer only")));
                    _transfers.Add(new Transfer {Owner=e.Owner,Model="4kT/R Norton",Injection=injected,
                        Drives=new Dictionary<ComponentInstanceId,AcExcitation>{{test,new AcExcitation(1,0)}},InputDensity=4*k*((temperatures!=null&&temperatures.TryGetValue(e.Owner,out double celsius)?celsius:ambient)+273.15)/e.Primary.Typ});
                }
                else if(e.Kind==ElementKind.VoltageSource&&e.SeriesResistance!=null)
                    _transfers.Add(new Transfer {Owner=e.Owner,Model="4kTR series source resistance",
                        Drives=new Dictionary<ComponentInstanceId,AcExcitation>{{e.Owner,new AcExcitation(1,0)}},InputDensity=kt4*e.SeriesResistance.Typ});
            }
        }
        public static ResistorNoisePlan Create(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,double ambient,
            IList<DiodeElement> diodes=null,bool equilibrate=false,CancellationToken cancellation=default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            var network=PassiveNetwork.Compile(graph,primitives,values,ambient);
            int branches=0; foreach(var e in network.Elements) if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor) branches++;
            double order=Math.Max(1,network.Graph.Nets.Count+branches);
            if(order*order*order*(diodes!=null&&diodes.Count>0?100:2)>2e8) throw new ArgumentException("Noise bias solve exceeds dense work budget.");
            ElectrothermalDcResult equilibrium=equilibrate?ElectrothermalDcAnalysis.Solve(network,diodes,cancellation):null;
            var physical=equilibrium==null?network.Elements:new List<LabElement>(equilibrium.Elements);
            var linear=BiasedAcCircuit.Create(network.Graph,physical,diodes,network.StorageBindings);
            cancellation.ThrowIfCancellationRequested();
            return new ResistorNoisePlan(network.Graph,physical,new List<LabElement>(linear.Elements),ambient,equilibrium?.PrimitiveTemperaturesCelsius) {ThermalEquilibrium=equilibrium};
        }
        internal static ResistorNoisePlan FromBiased(CircuitGraph graph,IList<LabElement> physical,IList<LabElement> linear,double ambient)
        { return new ResistorNoisePlan(graph,physical,linear,ambient); }
        private IList<LabElement> TransferElements(Transfer transfer, ref List<LabElement> injected)
        {
            if (transfer.Injection == null) return _linear;
            if (injected == null)
            {
                injected = new List<LabElement>(_linear.Count + 1);
                injected.AddRange(_linear);
                injected.Add(transfer.Injection);
            }
            else injected[_linear.Count] = transfer.Injection;
            return injected;
        }
        private static AcPoint Response(IList<LabElement> elements,CircuitGraph graph,double frequency,NetId measured,NetId reference,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> drive, ref AcRepeatedRightHandSides factors)
        {
            AssemblyFailure failure; string detail;
            var point=AcAnalysis.AtFrequencyRepeated(elements,graph,frequency,measured,reference,out failure,out detail,drive,ref factors);
            if(!point.HasValue) throw new ArgumentException("Noise transfer refused: "+detail);
            return point.Value;
        }
        public IReadOnlyList<CircuitNoiseRow> AtFrequency(double frequency,NetId measured,NetId reference,CancellationToken cancellation=default(CancellationToken))
        {
            if(!double.IsFinite(frequency)||frequency<=0) throw new ArgumentException("Noise frequency must be finite and positive.");
            cancellation.ThrowIfCancellationRequested();
            if((1.0+_transfers.Count)*_order*_order*_order>2e8) throw new ArgumentException("Noise transfer work budget exceeded.");
            // Even with zero physical resistors, validate the network and measurement:
            // an empty list must not turn an invalid/singular circuit into a noiseless success.
            AcRepeatedRightHandSides factors = null;
            Response(_linear,_graph,frequency,measured,reference,new Dictionary<ComponentInstanceId,AcExcitation>(),ref factors);
            var rows=new List<CircuitNoiseRow>(_transfers.Count);
            List<LabElement> injected = null;
            foreach(var transfer in _transfers)
            {
                cancellation.ThrowIfCancellationRequested();
                var elements=TransferElements(transfer,ref injected);
                var point=Response(elements,_graph,frequency,measured,reference,transfer.Drives,ref factors);
                double psd=transfer.InputDensity*point.Magnitude*point.Magnitude;
                if(!double.IsFinite(psd)||psd<0) throw new ArgumentException("Nonfinite Johnson-noise density: "+transfer.Owner);
                rows.Add(new CircuitNoiseRow {Primitive=transfer.Owner,Model=transfer.Model,OutputPowerDensity=psd});
            }
            cancellation.ThrowIfCancellationRequested(); return rows.AsReadOnly();
        }
        /// <summary>Odd logarithmic sample count gives a nested coarse grid.
        /// Trapezoidal integration is over LINEAR frequency, never log(f).</summary>
        public ResistorNoiseSpectrum Integrate(double start,double stop,int points,NetId measured,NetId reference,
            double receiverBandwidth=0,CancellationToken cancellation=default(CancellationToken))
        {
            if(!double.IsFinite(start)||!double.IsFinite(stop)||start<=0||stop<=start||points<3||points>4097||points%2==0)
                throw new ArgumentException("Noise integration requires finite 0 < start < stop and an odd 3..4097 point count.");
            if(!double.IsFinite(receiverBandwidth)||receiverBandwidth<0) throw new ArgumentException("Receiver pole must be finite/nonnegative; zero disables weighting.");
            if((double)points*(1+_transfers.Count)*_order*_order*_order>2e8) throw new ArgumentException("Noise spectrum exceeds whole-band dense work budget.");
            var sampled=new List<ResistorNoisePoint>(); var variance=new double[_transfers.Count]; var previous=new double[_transfers.Count];
            double logStart=Math.Log(start),logStop=Math.Log(stop),total=0,coarse=0,coarsePsd=0,coarseFrequency=0;
            for(int i=0;i<points;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double f=i==0?start:i==points-1?stop:Math.Exp(logStart+(logStop-logStart)*i/(points-1));
                var rows=AtFrequency(f,measured,reference,cancellation);
                double ratio=receiverBandwidth==0?0:f<=receiverBandwidth?f/receiverBandwidth:receiverBandwidth/f;
                double weight=receiverBandwidth==0?1:f<=receiverBandwidth?1/(1+ratio*ratio):ratio*ratio/(1+ratio*ratio),sum=0;
                for(int j=0;j<rows.Count;j++)
                {
                    double density=rows[j].OutputPowerDensity*weight;
                    if(i>0) variance[j]+=(f-sampled[i-1].FrequencyHz)*(previous[j]+density)/2;
                    previous[j]=density; sum+=density;
                }
                if(i>0) total+=(f-sampled[i-1].FrequencyHz)*(sampled[i-1].OutputPowerDensity+sum)/2;
                if(i%2==0)
                {
                    if(i>0) coarse+=(f-coarseFrequency)*(coarsePsd+sum)/2;
                    coarsePsd=sum; coarseFrequency=f;
                }
                if(!double.IsFinite(total)||!double.IsFinite(coarse)||!double.IsFinite(sum)) throw new ArgumentException("Noise integral exceeds finite numeric support.");
                sampled.Add(new ResistorNoisePoint {FrequencyHz=f,OutputPowerDensity=sum,CumulativeVariance=total});
            }
            var contributions=new List<IntegratedResistorNoise>();
            for(int j=0;j<variance.Length;j++)
            {
                if(!double.IsFinite(variance[j])||variance[j]<0) throw new ArgumentException("Nonfinite per-resistor noise integral.");
                contributions.Add(new IntegratedResistorNoise {Primitive=_transfers[j].Owner,Model=_transfers[j].Model,OutputVariance=variance[j]});
            }
            contributions.Sort((a,b)=> { int cmp=b.OutputVariance.CompareTo(a.OutputVariance); return cmp!=0?cmp:string.CompareOrdinal(a.Primitive.Value,b.Primitive.Value); });
            cancellation.ThrowIfCancellationRequested();
            return new ResistorNoiseSpectrum {Points=sampled.AsReadOnly(),Contributions=contributions.AsReadOnly(),OutputVariance=total,
                QuadratureDifference=Math.Abs(total-coarse),AmbientCelsius=_ambient,ReceiverBandwidthHz=receiverBandwidth,ThermalEquilibrium=ThermalEquilibrium};
        }
    }
}
