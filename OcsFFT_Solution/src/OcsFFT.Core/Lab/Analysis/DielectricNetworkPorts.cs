using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricLocalTermination
    {
        public string Pin { get; }
        public double? Ohms { get; }
        public Complex SourceVolts { get; }
        public DielectricLocalTermination(string pin,double? resistance,Complex source)
        {
            if(string.IsNullOrWhiteSpace(pin)) throw new ArgumentException("Existing explicit dielectric package port required.");
            if(resistance.HasValue&&(!double.IsFinite(resistance.Value)||resistance.Value<1e-3||resistance.Value>1e18)) throw new ArgumentException("Finite positive local source/load resistance or explicit open required.");
            InstrumentationComplexSystem.Finite(source);
            if(!resistance.HasValue&&source!=Complex.Zero) throw new ArgumentException("An explicitly open port cannot also contain a connected Thevenin excitation.");
            Pin=pin;
            Ohms=resistance;
            SourceVolts=source;
        }
    }
    public sealed class DielectricNetworkPorts
    {
        public string Component { get; }
        public double Hertz { get; }
        public double ActualSeconds { get; }
        public bool Electrothermal { get; }
        public IReadOnlyList<string> Pins { get; }
        public IReadOnlyDictionary<string,DielectricLocalResponse> Paths { get; }
        private readonly Complex[,] _matrix;
        private readonly Dictionary<string,int> _indices;
        private readonly Dictionary<string,(string plus,string minus)> _ends;
        public DielectricNetworkPorts(PhysicalAssemblyRun run,string componentId,int index,double hertz,bool electrothermal)
        {
            var part=run?.Document.Components.Single(c=>c.Id==componentId)??throw new ArgumentNullException(nameof(run));
            var network=part.Coupled?.Dielectrics??throw new ArgumentException("Existing actual independently retained dielectric terminal network required.");
            var pins=part.PinIds.ToArray();
            Pins=Array.AsReadOnly(pins);
            _indices=pins.Select((pin,i)=>(pin,i)).ToDictionary(p=>p.pin,p=>p.i,StringComparer.Ordinal);
            _matrix=new Complex[pins.Length,pins.Length];
            var responses=new Dictionary<string,DielectricLocalResponse>(StringComparer.Ordinal);
            _ends=new Dictionary<string,(string plus,string minus)>(StringComparer.Ordinal);
            foreach(var path in network.Paths)
            {
                var response=new DielectricLocalResponse(run,componentId,path.Id,index,hertz,electrothermal);
                responses.Add(path.Id,response);
                _ends.Add(path.Id,(path.PositivePin,path.NegativePin));
                int a=_indices[path.PositivePin],b=_indices[path.NegativePin];
                _matrix[a,a]+=response.Admittance;
                _matrix[b,b]+=response.Admittance;
                _matrix[a,b]-=response.Admittance;
                _matrix[b,a]-=response.Admittance;
            }
            Paths=new System.Collections.ObjectModel.ReadOnlyDictionary<string,DielectricLocalResponse>(responses);
            Component=componentId;
            Hertz=hertz;
            ActualSeconds=run.Samples[index].Seconds;
            Electrothermal=electrothermal;
        }
        public Complex Admittance(string receiving,string excited)
        {
            if(!_indices.TryGetValue(receiving,out int row)||!_indices.TryGetValue(excited,out int column)) throw new ArgumentException("Existing actual package ports required.");
            return _matrix[row,column];
        }
        public DielectricLoadedNetwork Load(IEnumerable<DielectricLocalTermination> terminations)
        {
            var terms=terminations?.ToArray()??throw new ArgumentNullException(nameof(terminations));
            if(terms.Length!=Pins.Count||terms.Any(t=>t==null)||terms.Select(t=>t.Pin).Distinct(StringComparer.Ordinal).Count()!=Pins.Count||terms.Any(t=>!_indices.ContainsKey(t.Pin)))
                throw new ArgumentException("Exactly one explicit open or finite source/load termination is required for EVERY package terminal.");
            int count=Pins.Count;
            var matrix=(Complex[,])_matrix.Clone();
            var rhs=new Complex[count];
            foreach(var term in terms)
                if(term.Ohms.HasValue)
                {
                    int row=_indices[term.Pin];
                    double conductance=1/term.Ohms.Value;
                    matrix[row,row]+=conductance;
                    rhs[row]+=conductance*term.SourceVolts;
                }
            var solution=InstrumentationComplexSystem.Solve(matrix,rhs);
            var volts=Pins.ToDictionary(p=>p,p=>solution[_indices[p]],StringComparer.Ordinal);
            var currents=Pins.ToDictionary(p=>p,p=>Complex.Zero,StringComparer.Ordinal);
            var pathCurrents=new Dictionary<string,Complex>(StringComparer.Ordinal);
            var pathTemperature=new Dictionary<string,Complex>(StringComparer.Ordinal);
            foreach(var path in Paths)
            {
                var ends=_ends[path.Key];
                Complex voltage=volts[ends.plus]-volts[ends.minus];
                Complex current=path.Value.Admittance*voltage;
                currents[ends.plus]+=current;
                currents[ends.minus]-=current;
                pathCurrents.Add(path.Key,current);
                pathTemperature.Add(path.Key,path.Value.KelvinPerVolt*voltage);
            }
            double maxResidual=0,sourcePower=0,resistorHeat=0,absorbed=0;
            foreach(var term in terms)
            {
                Complex delivered=term.Ohms.HasValue?(term.SourceVolts-volts[term.Pin])/term.Ohms.Value:Complex.Zero;
                maxResidual=Math.Max(maxResidual,(currents[term.Pin]-delivered).Magnitude);
                if(term.Ohms.HasValue)
                {
                    sourcePower+=.5*(term.SourceVolts*Complex.Conjugate(delivered)).Real;
                    resistorHeat+=.5*delivered.Magnitude*delivered.Magnitude*term.Ohms.Value;
                }
                absorbed+=.5*(volts[term.Pin]*Complex.Conjugate(currents[term.Pin])).Real;
            }
            return new DielectricLoadedNetwork(this,terms,volts,currents,pathCurrents,pathTemperature,maxResidual,sourcePower,resistorHeat,absorbed);
        }
        public string Csv()
        {
            var text=new StringBuilder("component,actual_endpoint_s,local_hz,electrothermal,receiving_pin,excited_pin,real_s,imaginary_s,magnitude_s,phase_degrees,scope\n");
            foreach(string row in Pins)
                foreach(string column in Pins)
                {
                    Complex y=Admittance(row,column);
                    var fields=new[] {
                        InstrumentationComplexSystem.Quote(Component),InstrumentationComplexSystem.Number(ActualSeconds),InstrumentationComplexSystem.Number(Hertz),Electrothermal?"true":"false",
                        InstrumentationComplexSystem.Quote(row),InstrumentationComplexSystem.Quote(column),InstrumentationComplexSystem.Number(y.Real),InstrumentationComplexSystem.Number(y.Imaginary),
                        InstrumentationComplexSystem.Number(y.Magnitude),InstrumentationComplexSystem.Number(y.Phase*180/Math.PI),"LOCAL_ADDED_DIELECTRIC_NETWORK_ONLY"
                    };
                    text.AppendLine(string.Join(",",fields));
                }
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder("LOCAL added dielectric-network terminal admittance / "+Component+"\n");
            text.AppendLine("Frequency "+InstrumentationComplexSystem.Number(Hertz)+" Hz; actual source endpoint "+InstrumentationComplexSystem.Number(ActualSeconds)+" s; electrothermal = "+Electrothermal);
            foreach(string row in Pins)
                foreach(string column in Pins) text.AppendLine("Y["+row+", "+column+"] = "+InstrumentationComplexSystem.Format(Admittance(row,column))+" S");
            text.AppendLine("This is ONLY the explicitly added dielectric graph. Original coil, switch, semiconductor, optical transfer and fuse conduction are NOT included in this local matrix. It must not be described as the full device's input impedance or CMTI. All physical ports remain available; no terminal is implicitly grounded and no isolation leak is fitted.");
            text.AppendLine("A floating all-open network is singular by design. Supply actual local Thevenin terminations to set a reference; the solver will not add an unrequested grounding resistor. MAIN topology, real accepted currents and original device dynamics remain unchanged by local controls.");
            return text.ToString();
        }
    }
    public sealed class DielectricLoadedNetwork
    {
        public DielectricNetworkPorts Network { get; }
        public IReadOnlyList<DielectricLocalTermination> Terminations { get; }
        public IReadOnlyDictionary<string,Complex> Volts { get; }
        public IReadOnlyDictionary<string,Complex> IntoNetworkAmps { get; }
        public IReadOnlyDictionary<string,Complex> PathAmps { get; }
        public IReadOnlyDictionary<string,Complex> PathKelvin { get; }
        public double MaximumKclResidual { get; }
        public double SourceDeliveredPower { get; }
        public double TerminationHeat { get; }
        public double AddedNetworkPower { get; }
        public double Closure => SourceDeliveredPower-TerminationHeat-AddedNetworkPower;
        internal DielectricLoadedNetwork(DielectricNetworkPorts network,DielectricLocalTermination[] terms,Dictionary<string,Complex> volts,Dictionary<string,Complex> amps,Dictionary<string,Complex> pathAmps,Dictionary<string,Complex> pathKelvin,double residual,double sourcePower,double heat,double absorbed)
        {
            Network=network;
            Terminations=Array.AsReadOnly(terms);
            Volts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(volts);
            IntoNetworkAmps=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(amps);
            PathAmps=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(pathAmps);
            PathKelvin=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(pathKelvin);
            MaximumKclResidual=residual;
            SourceDeliveredPower=sourcePower;
            TerminationHeat=heat;
            AddedNetworkPower=absorbed;
            if(Math.Abs(Closure)>1e-15+1e-9*(Math.Abs(sourcePower)+heat+Math.Abs(absorbed))) throw new InvalidOperationException("Local added dielectric network/source/termination power does not close.");
        }
        public string Csv()
        {
            var text=new StringBuilder("component,actual_endpoint_s,local_hz,pin,termination_ohms,source_real_v,source_imag_v,local_real_v,local_imag_v,into_added_network_real_a,into_added_network_imag_a,scope\n");
            foreach(var term in Terminations)
            {
                Complex volts=Volts[term.Pin],amps=IntoNetworkAmps[term.Pin];
                var fields=new[] {
                    InstrumentationComplexSystem.Quote(Network.Component),InstrumentationComplexSystem.Number(Network.ActualSeconds),InstrumentationComplexSystem.Number(Network.Hertz),InstrumentationComplexSystem.Quote(term.Pin),
                    term.Ohms.HasValue?InstrumentationComplexSystem.Number(term.Ohms.Value):"open",InstrumentationComplexSystem.Number(term.SourceVolts.Real),InstrumentationComplexSystem.Number(term.SourceVolts.Imaginary),
                    InstrumentationComplexSystem.Number(volts.Real),InstrumentationComplexSystem.Number(volts.Imaginary),InstrumentationComplexSystem.Number(amps.Real),InstrumentationComplexSystem.Number(amps.Imaginary),"LOCAL_ADDED_DIELECTRIC_NETWORK_ONLY"
                };
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder(Network.Describe());
            text.AppendLine("\nExplicitly terminated LOCAL response; peak infinitesimal phasors:");
            foreach(var term in Terminations)
            {
                text.AppendLine(term.Pin+": "+(term.Ohms.HasValue?InstrumentationComplexSystem.Number(term.Ohms.Value)+" ohm":"explicit open")+"; source "+InstrumentationComplexSystem.Format(term.SourceVolts)+" V");
                text.AppendLine("  actual local V = "+InstrumentationComplexSystem.Format(Volts[term.Pin])+" V; into ADDED network = "+InstrumentationComplexSystem.Format(IntoNetworkAmps[term.Pin])+" A");
            }
            foreach(var path in PathAmps) text.AppendLine(path.Key+": added path I = "+InstrumentationComplexSystem.Format(path.Value)+" A; local T = "+InstrumentationComplexSystem.Format(PathKelvin[path.Key])+" K");
            text.AppendLine("Maximum local KCL residual = "+InstrumentationComplexSystem.Number(MaximumKclResidual)+" A");
            text.AppendLine("Average local source / termination heat / added-network real power = "+InstrumentationComplexSystem.Number(SourceDeliveredPower)+" / "+InstrumentationComplexSystem.Number(TerminationHeat)+" / "+InstrumentationComplexSystem.Number(AddedNetworkPower)+" W");
            text.AppendLine("Local source/port power closure = "+InstrumentationComplexSystem.Number(Closure)+" W. A negative incremental added-network power can draw from the actual bias through retained thermal feedback; it is not negative instantaneous resistor heat.");
            return text.ToString();
        }
    }
}
