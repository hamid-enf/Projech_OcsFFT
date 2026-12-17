using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Peak complex V/A for an independent source, distinct from its DC value.
    /// An explicit map suppresses unlisted sources; null retains legacy unit-voltage drives.</summary>
    public readonly struct AcExcitation
    {
        public double Real { get; }
        public double Imaginary { get; }
        public AcExcitation(double real,double imaginary) { Real=real; Imaginary=imaginary; Validate(); }
        public void Validate()
        { if(!double.IsFinite(Real)||!double.IsFinite(Imaginary)) throw new ArgumentException("AC excitation must be finite."); }
        public static AcExcitation Polar(double magnitude,double degrees)
        {
            if(!double.IsFinite(magnitude)||magnitude<0||!double.IsFinite(degrees)) throw new ArgumentException("AC magnitude must be finite/nonnegative and phase finite.");
            double angle=(degrees%360)*Math.PI/180;
            return new AcExcitation(magnitude*Math.Cos(angle),magnitude*Math.Sin(angle));
        }
    }
    public sealed class DiodeBiasReadback
    {
        public ComponentInstanceId Component { get; }
        public double Voltage { get; }
        public double Current { get; }
        public double Conductance { get; }
        internal DiodeBiasReadback(DiodeElement diode,double voltage,double current,double conductance)
        { Component=diode.Owner; Voltage=voltage; Current=current; Conductance=conductance; }
    }
    /// <summary>One common solved DC bias for diode terminal derivatives and nonlinear
    /// Q/flux derivatives. No DC affine intercept is injected into the AC RHS.</summary>
    public sealed class BiasedAcCircuit
    {
        public IReadOnlyList<LabElement> Elements { get; }
        public IReadOnlyList<DiodeBiasReadback> Diodes { get; }
        public double BiasResidual { get; }
        public OperatingPointResult OperatingPoint { get; }
        private BiasedAcCircuit(List<LabElement> elements,List<DiodeBiasReadback> diodes,double residual,OperatingPointResult operatingPoint=null)
        { Elements=elements.AsReadOnly(); Diodes=diodes.AsReadOnly(); BiasResidual=residual; OperatingPoint=operatingPoint; }
        public static BiasedAcCircuit Create(CircuitGraph graph,IList<LabElement> elements,IList<DiodeElement> diodes=null,
            IReadOnlyList<NonlinearStorageBinding> storage=null,bool requireOperatingPoint=false)
        {
            if(graph==null||elements==null) throw new ArgumentNullException();
            storage=JunctionStorageNetwork.Bindings(elements,storage);
            var owners=new HashSet<ComponentInstanceId>();
            foreach(var e in elements) if(e!=null)
            {
                if(!owners.Add(e.Owner)) throw new ArgumentException("Duplicate AC primitive owner: "+e.Owner);
                e.CheckRange(0);
            }
            if(diodes!=null) foreach(var d in diodes)
            {
                if(d==null||!owners.Add(d.Owner)) throw new ArgumentException("Null/duplicate diode or primitive owner in biased AC.");
                if(graph.Net(d.Anode)==null||graph.Net(d.Cathode)==null) throw new ArgumentException("Diode AC terminal is not a declared net: "+d.Owner);
                foreach(var p in new[]{d.Model.SaturationCurrent,d.Model.Emission,d.Model.SeriesResistance}) if(p!=null)
                    if(!double.IsFinite(p.Typ)||(p.Validity!=null&&!p.Validity.Contains(p.Typ)))
                        throw new ArgumentException("Diode coefficient is nonfinite or outside its declared value validity: "+d.Owner);
            }
            var readbacks=new List<DiodeBiasReadback>();
            // Linear circuits need no artificial DC solve: an AC-coupled island can
            // be well posed at frequency while its DC voltage is undefined.
            if(!requireOperatingPoint&&(diodes==null||diodes.Count==0)&&(storage==null||storage.Count==0))
                return new BiasedAcCircuit(new List<LabElement>(elements),readbacks,0);
            var bias=NonlinearStorageSolver.OperatingPoint(graph,elements,diodes,null,storage);
            if(!bias.Ok) throw new InvalidOperationException("AC operating-point solve refused: "+bias.FailureDetail);
            var linear=NonlinearStorageSolver.LinearizeAtBias(elements,storage,bias);
            if(diodes!=null) foreach(var diode in diodes)
            {
                double voltage=diode.VoltageAcross(bias.X,bias.System),g;
                if(diode.Pin!=null)
                {
                    double charge=diode.Pin.Charge(bias.System,bias.X);
                    var pin=diode.Pin.AtAcBias(voltage,charge); var evaluation=pin.AcBias;
                    if(evaluation.TerminalVoltageDerivative<=0) throw new ArgumentException("PIN AC at a zero frozen-carrier conductance needs an explicit open-port topology, not an invented shunt.");
                    bool replaced=false;
                    for(int i=0;i<linear.Count;i++) if(linear[i].Owner==pin.Primitive)
                    { linear[i]=pin.StateElement(); replaced=true; break; }
                    if(!replaced) throw new ArgumentException("PIN AC numerical carrier state was lost during linearization.");
                    var pinResistance=ParameterSpec.Exact("PIN_fixed_Q_R","ohm",1/evaluation.TerminalVoltageDerivative,pin.Law.Model.ContactResistance.Provenance);
                    pinResistance.ValidWithinFrequency(double.Epsilon,pin.Law.Model.MaximumFrequency.Typ);
                    linear.Add(new LabElement(diode.Owner,ElementKind.Resistor,diode.Anode,diode.Cathode,pinResistance));
                    readbacks.Add(new DiodeBiasReadback(diode,voltage,evaluation.TerminalAmps,evaluation.TerminalVoltageDerivative));
                    continue;
                }
                double current=diode.Model.Current(voltage,out g);
                if(!double.IsFinite(voltage)||!double.IsFinite(current)||!double.IsFinite(g)||g<0)
                    throw new ArgumentException("Nonfinite/nonpassive diode tangent: "+diode.Owner);
                diode.Model.CheckValidity(diode.Model.Extension==null?voltage-current*(diode.Model.SeriesResistance?.Typ??0):voltage);
                var coefficients=new List<ParameterSpec> {diode.Model.SaturationCurrent,diode.Model.Emission,diode.Model.SeriesResistance};
                if(diode.Model.Extension!=null)
                {
                    diode.Model.Extension.CheckFrequency(0);
                    coefficients.AddRange(diode.Model.Extension.Parameters);
                }
                readbacks.Add(new DiodeBiasReadback(diode,voltage,current,g));
                // Zero derivative is a true open circuit, never an invented gmin.
                if(g==0)
                {
                    if(diode.Model.Extension?.Illumination!=null)
                        throw new InvalidOperationException("Illuminated diode tangent underflows to zero; its optical-owner frequency ceiling cannot be silently discarded as an unrestricted open branch: "+diode.Owner);
                    foreach(var coefficient in coefficients)
                        if(coefficient?.FrequencyValidity!=null) throw new ArgumentException("Zero diode tangent with a declared frequency band cannot be represented by an open primitive: "+diode.Owner);
                    continue;
                }
                double resistance=1/g;
                if(!double.IsFinite(resistance)||resistance<=0) throw new ArgumentException("Diode tangent resistance is outside finite numerical support: "+diode.Owner);
                var p=ParameterSpec.Exact("r_diff","ohm",resistance,diode.Model.SaturationCurrent.Provenance);
                bool band=false; double lower=0,upper=double.MaxValue;
                foreach(var coefficient in coefficients)
                    if(coefficient?.FrequencyValidity!=null)
                    { band=true; lower=Math.Max(lower,coefficient.FrequencyValidity.Min??0); upper=Math.Min(upper,coefficient.FrequencyValidity.Max??double.MaxValue); }
                if(diode.Model.Extension?.Illumination!=null)
                {
                    band=true;
                    lower=Math.Max(lower,double.Epsilon);
                    upper=Math.Min(upper,diode.Model.Extension.Illumination.MaximumFrequency.Typ);
                }
                if(lower>upper) throw new ArgumentException("Diode coefficient frequency bands do not overlap: "+diode.Owner);
                if(band) p.ValidWithinFrequency(lower,upper);
                linear.Add(new LabElement(diode.Owner,ElementKind.Resistor,diode.Anode,diode.Cathode,p));
            }
            return new BiasedAcCircuit(linear,readbacks,bias.Residual,bias);
        }
    }
}
