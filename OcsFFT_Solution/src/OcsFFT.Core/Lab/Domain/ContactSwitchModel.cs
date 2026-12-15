using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum ContactSwitchAction { Momentary, Maintained, PushLatch, EmergencyLatch, IndependentBank, MagneticHysteresis }
    public enum ContactTransfer { BreakBeforeMake, MakeBeforeBreak }
    public sealed class SwitchContactRoute
    {
        public string Id { get; }
        public int Pole { get; }
        public int Throw { get; }
        public string CommonPin { get; }
        public string ThrowPin { get; }
        public IReadOnlyList<int> ClosedPositions { get; }
        public SwitchContactRoute(string id,int pole,int contactThrow,string commonPin,string throwPin,IEnumerable<int> closedPositions)
        {
            SwitchModelRules.Id(id);
            SwitchModelRules.Id(commonPin);
            SwitchModelRules.Id(throwPin);
            if(pole<0||pole>7||contactThrow<0||contactThrow>15||commonPin==throwPin)
                throw new ArgumentException("Contact route needs distinct terminal IDs and bounded pole/throw indices.");
            var positions=InstrumentedInputs.Bounded(closedPositions,16,nameof(closedPositions)).ToList();
            if(positions.Count==0||positions.Count>16||positions.Any(p=>p<0||p>15)||positions.Distinct().Count()!=positions.Count)
                throw new ArgumentException("Contact route needs explicit unique closed positions.");
            Id=id;
            Pole=pole;
            Throw=contactThrow;
            CommonPin=commonPin;
            ThrowPin=throwPin;
            ClosedPositions=positions.OrderBy(p=>p).ToList().AsReadOnly();
        }
        public bool ClosedAt(int position) => ClosedPositions.Contains(position);
    }
    public sealed class ContactSwitchModel
    {
        public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[] {
            "closedResistance","openResistance","operateDelay","releaseDelay","transferSeconds","bounceSeconds",
            "travelMetres","motionSeconds","operatingForce","minimumCelsius","maximumCelsius","resistanceAlpha",
            "fieldOperateTesla","fieldReleaseTesla"});
        private readonly SortedDictionary<string,ParameterSpec> _parameters=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public string Id { get; }
        public ContactSwitchAction Action { get; }
        public ContactTransfer Transfer { get; }
        public int PoleCount { get; }
        public int PositionCount { get; }
        public int RestPosition { get; }
        public IReadOnlyList<SwitchContactRoute> Routes { get; }
        public ParameterSpec this[string key] => _parameters[key].Clone();
        public IEnumerable<ParameterSpec> Parameters => _parameters.Values.Select(p=>p.Clone());
        public IReadOnlyList<string> TerminalIds { get; }
        public ContactSwitchModel(string id,ContactSwitchAction action,ContactTransfer transfer,int poles,int positions,int rest,
            IEnumerable<SwitchContactRoute> routes,IDictionary<string,ParameterSpec> parameters)
        {
            SwitchModelRules.Id(id);
            SwitchModelRules.Enum(action);
            SwitchModelRules.Enum(transfer);
            if(poles<1||poles>8||positions<2||positions>16||rest<0||rest>=positions)
                throw new ArgumentException("Switch topology requires 1 .. 8 poles, 2 .. 16 positions and an explicit legal rest position.");
            if(parameters==null||parameters.Count!=Keys.Count)
                throw new ArgumentException("All explicit attributed contact and actuator inputs are required.");
            Id=id;
            Action=action;
            Transfer=transfer;
            PoleCount=poles;
            PositionCount=positions;
            RestPosition=rest;
            foreach(string key in Keys)
            {
                if(!parameters.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)||!double.IsFinite(p.Typ)
                    ||p.Min!=p.Typ||p.Max!=p.Typ||p.Validity!=null&&!p.Validity.Contains(p.Typ)
                    ||p.FrequencyValidity!=null||string.IsNullOrWhiteSpace(p.Provenance?.Reference))
                    throw new ArgumentException("Finite exact attributed switch input in SI required: "+key);
                _parameters.Add(key,p.Clone());
            }
            Bound("closedResistance",1e-6,1e6);
            Bound("openResistance",1,1e15);
            if(this["openResistance"].Typ<this["closedResistance"].Typ*1000)
                throw new ArgumentException("Finite open resistance must be at least 1000 times the closed resistance.");
            foreach(string key in new[] {"operateDelay","releaseDelay","transferSeconds","bounceSeconds","motionSeconds"}) Bound(key,0,60);
            Bound("travelMetres",0,.2);
            Bound("operatingForce",0,1e4);
            Bound("minimumCelsius",-200,25);
            Bound("maximumCelsius",25,1000);
            Bound("resistanceAlpha",-.02,.02);
            Bound("fieldOperateTesla",0,10);
            Bound("fieldReleaseTesla",0,10);
            if(this["minimumCelsius"].Typ>=this["maximumCelsius"].Typ)
                throw new ArgumentException("Nonzero contact reference-temperature interval required.");
            foreach(double temperature in new[] {this["minimumCelsius"].Typ,this["maximumCelsius"].Typ})
                if(1+this["resistanceAlpha"].Typ*(temperature-25)<=0)
                    throw new ArgumentException("Contact temperature law must retain positive resistance throughout its declared interval.");
            if(action==ContactSwitchAction.MagneticHysteresis&&this["fieldOperateTesla"].Typ<=this["fieldReleaseTesla"].Typ)
                throw new ArgumentException("Magnetic actuation needs a positive hysteresis interval: operate field > release field.");
            var routeList=InstrumentedInputs.Bounded(routes,128,nameof(routes)).ToList();
            if(routeList.Count<1||routeList.Count>128||routeList.Any(r=>r==null)||routeList.Select(r=>r.Id).Distinct().Count()!=routeList.Count)
                throw new ArgumentException("Bounded unique nonnull contact route inventory required.");
            foreach(var route in routeList)
                if(route.Pole>=poles||route.ClosedPositions.Any(p=>p>=positions))
                    throw new ArgumentException("Contact route refers outside retained pole or position inventory.");
            for(int pole=0;pole<poles;pole++)
            {
                var group=routeList.Where(r=>r.Pole==pole).ToList();
                if(group.Count==0||group.Select(r=>r.CommonPin).Distinct().Count()!=1||group.Select(r=>r.Throw).Distinct().Count()!=group.Count)
                    throw new ArgumentException("Each pole needs one common pin and distinct explicit throws.");
            }
            var commons=routeList.Select(r=>r.CommonPin).Distinct().ToList();
            var throws=routeList.Select(r=>r.ThrowPin).ToList();
            if(commons.Count!=poles||throws.Distinct().Count()!=throws.Count||throws.Any(t=>commons.Contains(t)))
                throw new ArgumentException("Independent poles cannot silently share common/throw terminals; wire them explicitly in the circuit.");
            Routes=routeList.AsReadOnly();
            TerminalIds=commons.Concat(throws).ToList().AsReadOnly();
        }
        private void Bound(string key,double min,double max)
        {
            if(this[key].Typ<min||this[key].Typ>max) throw new ArgumentException("Switch setting outside supported numeric interval: "+key);
        }
        public static string Unit(string key)
        {
            switch(key)
            {
                case "closedResistance": case "openResistance": return "ohm";
                case "travelMetres": return "m";
                case "operatingForce": return "N";
                case "minimumCelsius": case "maximumCelsius": return "degC";
                case "resistanceAlpha": return "1/K";
                case "fieldOperateTesla": case "fieldReleaseTesla": return "T";
                case "operateDelay": case "releaseDelay": case "transferSeconds": case "bounceSeconds": case "motionSeconds": return "s";
                default: throw new ArgumentException("Unknown switch setting: "+key);
            }
        }
        public double Resistance(bool closed,double ambient)
        {
            if(!double.IsFinite(ambient)||ambient<this["minimumCelsius"].Typ||ambient>this["maximumCelsius"].Typ)
                throw new ArgumentException("Imposed contact ambient exceeds retained material interval.");
            double value=closed?this["closedResistance"].Typ*(1+this["resistanceAlpha"].Typ*(ambient-25)):this["openResistance"].Typ;
            if(!double.IsFinite(value)||value<=0) throw new InvalidOperationException("Switch resistance arithmetic is not finite and positive.");
            return value;
        }
        public ContactSwitchModel With(string key,double value,Provenance provenance)
        {
            if(!_parameters.ContainsKey(key)) throw new ArgumentException("Unknown switch parameter.");
            var copy=new Dictionary<string,ParameterSpec>(_parameters,StringComparer.Ordinal);
            copy[key]=WoundInductorModel.Replacement(copy[key],value,provenance);
            return new ContactSwitchModel(Id,Action,Transfer,PoleCount,PositionCount,RestPosition,Routes,copy);
        }
        public string Describe()
        {
            var text=new StringBuilder("EXPLICIT FINITE-CONTACT SWITCH MODEL\n");
            text.Append(Id).Append("; action ").Append(Action).Append("; transfer ").Append(Transfer).AppendLine();
            text.Append("Poles ").Append(PoleCount).Append("; positions ").Append(PositionCount).Append("; rest ").Append(RestPosition).AppendLine();
            foreach(var route in Routes)
                text.Append(route.Id).Append(": ").Append(route.CommonPin).Append(" -> ").Append(route.ThrowPin).Append(" closed at ").AppendLine(string.Join(",",route.ClosedPositions));
            foreach(var input in Parameters)
                text.Append(input.Name).Append(" = ").Append(input.Typ.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').Append(input.Unit).Append("; ").AppendLine(input.Provenance.Source.ToString());
            text.AppendLine("Open contacts retain an explicit finite resistance; neither galvanic isolation nor an ideal open/short is inferred. Closed resistance follows an imposed bounded ambient alpha law, not a solved contact temperature.");
            text.AppendLine("Bounce is a deterministic explicitly retained normalized edge sequence, not measured random statistics. Actuator travel and smooth motion are kinematic; operating force does not invent a mass/spring system or mechanical work balance.");
            text.AppendLine("No arc, dielectric breakdown, welding, erosion, wear law, mechanical/electrical life rating, heating, IP protection or manufacturer calibration. An inductive interruption may produce high voltage through the finite open resistance; it is not a simulated arc or safe-operation result.");
            return text.ToString();
        }
    }
    internal static class SwitchModelRules
    {
        internal static void Id(string value)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Length>120||value.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c=='.'||c=='-'||c=='_')))
                throw new ArgumentException("Bounded explicit ASCII switch identity required.");
        }
        internal static void Enum<T>(T value) where T:struct,Enum
        {
            if(!System.Enum.IsDefined(typeof(T),value)) throw new ArgumentException("Unknown switch enumeration value.");
        }
        internal static void Finite(double value,string name,double minimum,double maximum)
        {
            if(!double.IsFinite(value)||value<minimum||value>maximum) throw new ArgumentException("Finite bounded switch input required: "+name);
        }
    }
}
