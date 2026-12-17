using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcPort
    {
        public string Name { get; }
        public NetId Positive { get; }
        public NetId Negative { get; }
        public double ReferenceOhms { get; }
        public AcPort(string name,NetId positive,NetId negative,double referenceOhms)
        {
            if(string.IsNullOrWhiteSpace(name)||name.Length>128||positive.IsEmpty||negative.IsEmpty||positive==negative||
                !double.IsFinite(referenceOhms)||referenceOhms<=0||referenceOhms>1e12)
                throw new ArgumentException("A port needs a name, distinct nonempty nets and a finite positive reference resistance <= 1e12 ohm.");
            Name=name;
            Positive=positive;
            Negative=negative;
            ReferenceOhms=referenceOhms;
        }
    }
    public sealed class AcPortExperiment
    {
        public int DrivenPort { get; internal set; }
        public Complex Voltage1 { get; internal set; }
        public Complex Voltage2 { get; internal set; }
        public double MaximumRelativeResidual { get; internal set; }
    }
    public sealed partial class AcTwoPortReport
    {
        public double FrequencyHz { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public AcPort Port1 { get; internal set; }
        public AcPort Port2 { get; internal set; }
        public Complex Z11 { get; internal set; }
        public Complex Z12 { get; internal set; }
        public Complex Z21 { get; internal set; }
        public Complex Z22 { get; internal set; }
        public Complex? Y11 { get; internal set; }
        public Complex? Y12 { get; internal set; }
        public Complex? Y21 { get; internal set; }
        public Complex? Y22 { get; internal set; }
        public Complex? S11 { get; internal set; }
        public Complex? S12 { get; internal set; }
        public Complex? S21 { get; internal set; }
        public Complex? S22 { get; internal set; }
        public string AdmittanceQualification { get; internal set; }
        public string ScatteringQualification { get; internal set; }
        public double? RelativeReciprocityMismatch { get; internal set; }
        public double MinimumHermitianEigenvalueOhms { get; internal set; }
        public IReadOnlyList<AcPortExperiment> Experiments { get; internal set; }
        public string BiasQualification { get; internal set; }
        public Complex? Port1ImpedanceWithPort2ReferenceLoad { get; internal set; }
        public Complex? Port2ImpedanceWithPort1ReferenceLoad { get; internal set; }
    }
    public static class AcTwoPort
    {
        private static bool Finite(Complex c)=>double.IsFinite(c.Real)&&double.IsFinite(c.Imaginary)&&double.IsFinite(c.Magnitude);
        private static Complex Check(Complex c)
        {
            if(!Finite(c))
                throw new ArgumentException("Two-port computation exceeds finite numeric support.");
            return c;
        }
        private static Complex Voltage(AcSystem system,double[] real,double[] imaginary,AcPort port,NetId ground)
        {
            Complex Read(NetId id)
            {
                if(id==ground)
                    return Complex.Zero;
                for(int i=0;i<system.NodeRows;i++)
                    if(system.RowNet[i]==id)
                        return new Complex(real[i],imaginary[i]);
                throw new ArgumentException("Port terminal has no solved row: "+id);
            }
            return Check(Read(port.Positive)-Read(port.Negative));
        }
        private static double Residual(AcSystem system,double[] real,double[] imaginary)
        {
            double maximum=0;
            for(int r=0;r<system.Order;r++)
            {
                var rhs=new Complex(system.BReal[r],system.BImaginary[r]);
                Complex sum=Complex.Zero;
                double scale=rhs.Magnitude;
                for(int c=0;c<system.Order;c++)
                {
                    var a=new Complex(system.Real[r*system.Order+c],system.Imaginary[r*system.Order+c]);
                    var x=new Complex(real[c],imaginary[c]);
                    sum=Check(sum+a*x);
                    scale+=a.Magnitude*x.Magnitude;
                }
                if(!double.IsFinite(scale))
                    throw new ArgumentException("Two-port residual scale exceeds numeric support.");
                var residual=Check(sum-rhs);
                if(scale>0)
                    maximum=Math.Max(maximum,residual.Magnitude/scale);
            }
            return maximum;
        }
        private static bool Invert(Complex a,Complex b,Complex c,Complex d,out Complex ia,out Complex ib,out Complex ic,out Complex id)
        {
            ia=ib=ic=id=Complex.Zero;
            double scale=Math.Max(Math.Max(a.Magnitude,b.Magnitude),Math.Max(c.Magnitude,d.Magnitude));
            if(!double.IsFinite(scale)||scale==0)
                return false;
            a/=scale;
            b/=scale;
            c/=scale;
            d/=scale;
            var determinant=a*d-b*c;
            // A conservative numerical refusal, not proof that a physical inverse cannot exist.
            if(!Finite(determinant)||determinant.Magnitude<1e-12)
                return false;
            ia=d/determinant/scale;
            ib=-b/determinant/scale;
            ic=-c/determinant/scale;
            id=a/determinant/scale;
            return Finite(ia)&&Finite(ib)&&Finite(ic)&&Finite(id);
        }
        private static Complex? LoadedInput(Complex self,Complex forward,Complex reverse,Complex other,double load)
        {
            var denominator=other+load;
            if(!Finite(denominator)||denominator==Complex.Zero)
                return null;
            double scale=Math.Max(other.Magnitude,load);
            if(scale==0||denominator.Magnitude/scale<1e-12)
                return null;
            var correction=(forward/denominator)*reverse;
            var result=self-correction;
            return Finite(correction)&&Finite(result)?result:(Complex?)null;
        }
        private static void Convert(AcTwoPortReport report)
        {
            Complex a,b,c,d;
            if(Invert(report.Z11,report.Z12,report.Z21,report.Z22,out a,out b,out c,out d))
            {
                report.Y11=a; report.Y12=b; report.Y21=c; report.Y22=d;
                report.AdmittanceQualification="Y = inverse(Z), S; scaled determinant numerical threshold applied.";
            }
            else
                report.AdmittanceQualification="Y undefined: Z inverse is singular/near-singular or outside finite support; no regularization inserted.";
            double r1=report.Port1.ReferenceOhms,r2=report.Port2.ReferenceOhms;
            report.Port1ImpedanceWithPort2ReferenceLoad=LoadedInput(report.Z11,report.Z12,report.Z21,report.Z22,r2);
            report.Port2ImpedanceWithPort1ReferenceLoad=LoadedInput(report.Z22,report.Z21,report.Z12,report.Z11,r1);
            double cross=Math.Sqrt(r1)*Math.Sqrt(r2);
            var n11=report.Z11/r1;
            var n12=report.Z12/cross;
            var n21=report.Z21/cross;
            var n22=report.Z22/r2;
            if(Invert(n11+1,n12,n21,n22+1,out a,out b,out c,out d))
            {
                var s11=(n11-1)*a+n12*c;
                var s12=(n11-1)*b+n12*d;
                var s21=n21*a+(n22-1)*c;
                var s22=n21*b+(n22-1)*d;
                if(Finite(s11)&&Finite(s12)&&Finite(s21)&&Finite(s22))
                {
                    report.S11=s11; report.S12=s12; report.S21=s21; report.S22=s22;
                    report.ScatteringQualification="Real-positive resistance power-wave normalization; S = (Rn-I) inverse(Rn+I), Rn=R^-1/2 Z R^-1/2. Not a calibrated RF fixture.";
                }
            }
            if(!report.S11.HasValue)
                report.ScatteringQualification="S undefined: normalized Z+I inverse is numerically unsupported; no substituted match or finite gain.";
            double scale=Math.Max(Math.Max(report.Z11.Magnitude,report.Z12.Magnitude),Math.Max(report.Z21.Magnitude,report.Z22.Magnitude));
            if(scale>0)
                report.RelativeReciprocityMismatch=(report.Z12/scale-report.Z21/scale).Magnitude;
            // Hermitian part: diagonal real(Z), off-diagonal (Z12+conj(Z21))/2.
            var off=Check(.5*report.Z12+.5*Complex.Conjugate(report.Z21));
            double mean=.5*report.Z11.Real+.5*report.Z22.Real;
            double halfDifference=.5*report.Z11.Real-.5*report.Z22.Real;
            double radius=new Complex(halfDifference,off.Magnitude).Magnitude;
            double minimum=mean-radius;
            if(!double.IsFinite(minimum))
                throw new ArgumentException("Two-port Hermitian diagnostic exceeds finite numeric support.");
            report.MinimumHermitianEigenvalueOhms=minimum;
        }
        /// <summary>Everything a two-port analysis needs that does NOT depend
        /// on frequency: the validated port/graph snapshot, the compiled
        /// network, the DC-bias linearisation and the audit-probe identity.
        /// A sweep builds this ONCE instead of recompiling and re-solving the
        /// operating point at every grid frequency — the bias solve is the
        /// expensive, frequency-independent part (VH-06).</summary>
        internal sealed class AcTwoPortPreparation
        {
            internal CircuitGraph Graph;
            internal NetId Ground;
            internal IReadOnlyList<LabElement> LinearElements;
            internal ComponentInstanceId Probe;
        }

        /// <summary>Frequency-independent validation, compilation and DC bias.
        /// Throws exactly what Run used to throw for the same inputs, before
        /// any frequency-specific work.</summary>
        internal static AcTwoPortPreparation Prepare(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,IList<DiodeElement> diodes,
            double ambient,AcPort port1,AcPort port2,CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||primitives==null||values==null||port1==null||port2==null)
                throw new ArgumentNullException();
            if((port1.Positive==port2.Positive&&port1.Negative==port2.Negative)||(port1.Positive==port2.Negative&&port1.Negative==port2.Positive))
                throw new ArgumentException("Ports cannot be identical or polarity-reversed copies.");
            var snapshot=new CircuitGraph();
            NetId ground=default(NetId);
            var nets=new HashSet<NetId>();
            foreach(var net in graph.Nets)
            {
                snapshot.AddNet(net.Id,net.IsGround);
                nets.Add(net.Id);
                if(net.IsGround)
                    ground=net.Id;
            }
            foreach(var terminal in new[]{port1.Positive,port1.Negative,port2.Positive,port2.Negative})
                if(!nets.Contains(terminal))
                    throw new ArgumentException("Two-port terminal is not declared: "+terminal);
            cancellation.ThrowIfCancellationRequested();
            var physical=PassiveNetwork.Compile(snapshot,new List<LabElement>(primitives),values,ambient);
            int branches=0;
            foreach(var e in physical.Elements)
            {
                if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor)
                    branches++;
                if(e.Kind==ElementKind.CurrentSource&&e.SeriesResistance!=null)
                    throw new ArgumentException("Current-source series resistance has no supported AC two-port stamp: "+e.Owner);
            }
            double order=Math.Max(1,physical.Graph.Nets.Count+branches);
            if(Math.Pow(order,3)*(diodes!=null&&diodes.Count>0?104:4)>2e8)
                throw new ArgumentException("Two-port dense/bias work budget exceeded.");
            var linear=BiasedAcCircuit.Create(physical.Graph,physical.Elements,diodes,physical.StorageBindings);
            var owners=new HashSet<ComponentInstanceId>();
            foreach(var e in linear.Elements)
                owners.Add(e.Owner);
            var probe=new ComponentInstanceId("audit.port.current");
            int suffix=0;
            while(owners.Contains(probe))
                probe=new ComponentInstanceId("audit.port.current."+(++suffix));
            return new AcTwoPortPreparation
            {
                Graph=physical.Graph,
                Ground=ground,
                LinearElements=linear.Elements,
                Probe=probe
            };
        }

        /// <summary>The two AC experiments and the report, against a
        /// preparation built by <see cref="Prepare"/>. LabElement and the
        /// biased network are immutable, so one preparation may serve every
        /// frequency of a sweep; each call still assembles and factorises its
        /// own frequency-dependent system.</summary>
        internal static AcTwoPortReport RunPrepared(AcTwoPortPreparation prepared,
            double frequency,double ambient,AcPort port1,AcPort port2,CancellationToken cancellation=default(CancellationToken))
        {
            if(prepared==null)
                throw new ArgumentNullException(nameof(prepared));
            if(port1==null||port2==null)
                throw new ArgumentNullException();
            if(!double.IsFinite(frequency)||frequency<=0||!double.IsFinite(ambient)||ambient<=-273.15)
                throw new ArgumentException("Two-port analysis needs positive finite frequency and absolute temperature.");
            var experiments=new List<AcPortExperiment>(2);
            AcRepeatedRightHandSides factorization = null;
            var ports=new[]{port1,port2};
            for(int p=0;p<2;p++)
            {
                cancellation.ThrowIfCancellationRequested();
                var port=ports[p];
                var elements=new List<LabElement>(prepared.LinearElements);
                elements.Add(new LabElement(prepared.Probe,ElementKind.CurrentSource,port.Negative,port.Positive,null,
                    ParameterSpec.Exact("port test current","A",0,new Provenance(SourceKind.UserDefined,"Small-signal 1 A normalization only; not a physical large-signal drive"))));
                var drive=new Dictionary<ComponentInstanceId,AcExcitation>{{prepared.Probe,new AcExcitation(1,0)}};
                AssemblyFailure failure;
                string detail;
                var system=AcAnalysis.Assemble(elements,prepared.Graph,frequency,out failure,out detail,drive);
                if(system==null)
                    throw new ArgumentException("Two-port assembly refused: "+detail);
                double[] real,imaginary;
                try { AcRepeatedRightHandSides.Solve(system,ref factorization,out real,out imaginary); }
                catch(SingularMatrixException ex) { throw new ArgumentException("Open-circuit Z experiment refused: "+ex.Message); }
                experiments.Add(new AcPortExperiment
                {
                    DrivenPort=p+1,Voltage1=Voltage(system,real,imaginary,port1,prepared.Ground),Voltage2=Voltage(system,real,imaginary,port2,prepared.Ground),
                    MaximumRelativeResidual=Residual(system,real,imaginary)
                });
            }
            var report=new AcTwoPortReport
            {
                FrequencyHz=frequency,AmbientCelsius=ambient,Port1=port1,Port2=port2,Z11=experiments[0].Voltage1,Z21=experiments[0].Voltage2,
                Z12=experiments[1].Voltage1,Z22=experiments[1].Voltage2,Experiments=experiments.AsReadOnly(),
                BiasQualification="Original source DC values retained for supported diode/material bias; ALL independent AC signals suppressed except one normalized test current. No external AC termination inserted."
            };
            Convert(report);
            cancellation.ThrowIfCancellationRequested();
            return report;
        }

        /// <summary>Single-frequency entry point. Behaviour and exception
        /// order are unchanged: argument/frequency validation, then the
        /// frequency-independent preparation, then the experiments.</summary>
        public static AcTwoPortReport Run(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,IList<DiodeElement> diodes,
            double frequency,double ambient,AcPort port1,AcPort port2,CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||primitives==null||values==null||port1==null||port2==null)
                throw new ArgumentNullException();
            if(!double.IsFinite(frequency)||frequency<=0||!double.IsFinite(ambient)||ambient<=-273.15)
                throw new ArgumentException("Two-port analysis needs positive finite frequency and absolute temperature.");
            var prepared=Prepare(graph,primitives,values,diodes,ambient,port1,port2,cancellation);
            return RunPrepared(prepared,frequency,ambient,port1,port2,cancellation);
        }
    }
}
