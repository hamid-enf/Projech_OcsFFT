using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcPowerBranch
    {
        public ComponentInstanceId Owner { get; internal set; }
        public ElementKind Kind { get; internal set; }
        public NetId A { get; internal set; }
        public NetId B { get; internal set; }
        public Complex VoltagePeak { get; internal set; }
        public Complex CurrentPeak { get; internal set; }
        public Complex AbsorbedPower { get; internal set; }
        public double ApparentVoltAmperes => AbsorbedPower.Magnitude;
        public double? SignedPowerFactor { get; internal set; }
        public Complex? TerminalImpedance { get; internal set; }
        public Complex? SingleDriveLoadImpedance { get; internal set; }
        public double SourceSeriesLossWatts { get; internal set; }
        public Complex? IdealSourceAbsorbedPower { get; internal set; }
        public string Interpretation { get; internal set; }
        public Complex ConstitutiveResidual { get; internal set; }
        public string ConstitutiveResidualUnit { get; internal set; }
        public double? RelativeConstitutiveResidual { get; internal set; }
    }
    public sealed class AcPowerNode
    {
        public NetId Net { get; internal set; }
        public Complex VoltagePeak { get; internal set; }
        public bool VoltageDefined { get; internal set; }
        public Complex LeavingCurrentResidual { get; internal set; }
        public double SumCurrentMagnitudes { get; internal set; }
        public double? RelativeKclResidual { get; internal set; }
    }
    public sealed class AcPowerResidual
    {
        public string Row { get; internal set; }
        public string Unit { get; internal set; }
        public Complex Residual { get; internal set; }
        public double? RelativeBackwardError { get; internal set; }
    }
    public sealed partial class AcPowerReport
    {
        public double FrequencyHz { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public string ExcitationDescription { get; internal set; }
        public IReadOnlyList<AcPowerBranch> Branches { get; internal set; }
        public IReadOnlyList<AcPowerNode> Nodes { get; internal set; }
        public IReadOnlyList<AcPowerResidual> Residuals { get; internal set; }
        public Complex TotalAbsorbedPower { get; internal set; }
        public double SumApparentPowers { get; internal set; }
        public double? RelativePowerImbalance { get; internal set; }
        public double MaximumRelativeBackwardError { get; internal set; }
        public string BiasQualification { get; internal set; }
    }
    public static class AcPowerAudit
    {
        private static bool Finite(Complex value)=>double.IsFinite(value.Real)&&double.IsFinite(value.Imaginary)&&double.IsFinite(value.Magnitude);
        private static Complex Checked(Complex value,string context)
        {
            if(!Finite(value))
                throw new ArgumentException("AC power audit exceeds finite numeric support: "+context);
            return value;
        }
        private static Complex Drive(LabElement element,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> drive)
        {
            AcExcitation value;
            if(drive==null)
                return element.Kind==ElementKind.VoltageSource?Complex.One:Complex.Zero;
            return drive.TryGetValue(element.Owner,out value)?new Complex(value.Real,value.Imaginary):Complex.Zero;
        }
        private static IReadOnlyList<AcPowerResidual> Residuals(AcSystem system,double[] real,double[] imaginary,out double maximum)
        {
            maximum=0;
            var result=new List<AcPowerResidual>();
            for(int r=0;r<system.Order;r++)
            {
                var rhs=new Complex(system.BReal[r],system.BImaginary[r]);
                Complex sum=Complex.Zero;
                double scale=rhs.Magnitude;
                for(int c=0;c<system.Order;c++)
                {
                    var a=new Complex(system.Real[r*system.Order+c],system.Imaginary[r*system.Order+c]);
                    var x=new Complex(real[c],imaginary[c]);
                    sum=Checked(sum+a*x,"matrix residual sum");
                    scale+=a.Magnitude*x.Magnitude;
                }
                if(!double.IsFinite(scale))
                    throw new ArgumentException("Nonfinite AC backward-error scale.");
                var residual=Checked(sum-rhs,"matrix residual");
                double? relative=scale>0?residual.Magnitude/scale:(double?)null;
                if(relative.HasValue)
                    maximum=Math.Max(maximum,relative.Value);
                result.Add(new AcPowerResidual {Row=system.RowLabels[r],Unit=r<system.NodeRows?"A":"V",Residual=residual,RelativeBackwardError=relative});
            }
            return result.AsReadOnly();
        }
        private static void CheckConstitutive(AcPowerBranch row,LabElement element,double frequency,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> drive)
        {
            Complex left,right;
            double omega=2*Math.PI*frequency;
            switch(element.Kind)
            {
                case ElementKind.Resistor:
                    left=row.CurrentPeak;
                    right=element.Conductance*row.VoltagePeak;
                    row.ConstitutiveResidualUnit="A";
                    break;
                case ElementKind.Capacitor:
                    left=row.CurrentPeak;
                    right=new Complex(0,omega*element.Primary.Typ)*row.VoltagePeak;
                    row.ConstitutiveResidualUnit="A";
                    break;
                case ElementKind.Inductor:
                    left=row.VoltagePeak;
                    right=new Complex(0,omega*element.Primary.Typ)*row.CurrentPeak;
                    row.ConstitutiveResidualUnit="V";
                    break;
                case ElementKind.VoltageSource:
                    left=row.VoltagePeak;
                    right=Drive(element,drive)+(element.SeriesResistance?.Typ??0)*row.CurrentPeak;
                    row.ConstitutiveResidualUnit="V";
                    break;
                case ElementKind.CurrentSource:
                    left=row.CurrentPeak;
                    right=Drive(element,drive);
                    row.ConstitutiveResidualUnit="A";
                    break;
                default:
                    throw new ArgumentException("Unsupported constitutive relation.");
            }
            Checked(left,"constitutive left side");
            Checked(right,"constitutive right side");
            row.ConstitutiveResidual=Checked(left-right,"constitutive residual");
            double scale=left.Magnitude+right.Magnitude;
            if(!double.IsFinite(scale))
                throw new ArgumentException("Nonfinite constitutive residual scale.");
            if(scale>0)
                row.RelativeConstitutiveResidual=row.ConstitutiveResidual.Magnitude/scale;
        }
        public static AcPowerReport Run(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,IList<DiodeElement> diodes,
            double frequency,double ambient,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitation=null,CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||primitives==null||values==null)
                throw new ArgumentNullException();
            if(!double.IsFinite(frequency)||frequency<=0||!double.IsFinite(ambient)||ambient<=-273.15)
                throw new ArgumentException("AC power needs positive finite frequency and absolute temperature.");
            cancellation.ThrowIfCancellationRequested();
            var snapshot=new CircuitGraph();
            foreach(var net in graph.Nets)
                snapshot.AddNet(net.Id,net.IsGround);
            var drive=excitation==null?null:new ReadOnlyDictionary<ComponentInstanceId,AcExcitation>(new Dictionary<ComponentInstanceId,AcExcitation>(excitation));
            var physical=PassiveNetwork.Compile(snapshot,new List<LabElement>(primitives),values,ambient);
            var nonlinear=diodes==null?new List<DiodeElement>():new List<DiodeElement>(diodes);
            int branchCount=0;
            foreach(var e in physical.Elements)
            {
                if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor)
                    branchCount++;
                if(e.Kind==ElementKind.CurrentSource&&e.SeriesResistance!=null)
                    throw new ArgumentException("Current-source series-resistance semantics unsupported in AC power audit: "+e.Owner);
            }
            double order=Math.Max(1,physical.Graph.Nets.Count+branchCount);
            if(order*order*order*(nonlinear.Count>0?102:3)>2e8)
                throw new ArgumentException("AC power audit exceeds conservative dense solve work budget.");
            var linear=BiasedAcCircuit.Create(physical.Graph,physical.Elements,nonlinear,physical.StorageBindings);
            var elements=new List<LabElement>(linear.Elements);
            AssemblyFailure failure;
            string detail;
            var system=AcAnalysis.Assemble(elements,physical.Graph,frequency,out failure,out detail,drive);
            if(system==null)
                throw new ArgumentException("AC power assembly refused: "+detail);
            cancellation.ThrowIfCancellationRequested();
            double[] real,imaginary;
            try { AcAnalysis.SolveComplex(system,out real,out imaginary); }
            catch(SingularMatrixException ex) { throw new ArgumentException("AC power solve singular: "+ex.Message); }
            var nodes=new Dictionary<NetId,AcPowerNode>();
            foreach(var net in physical.Graph.Nets)
                nodes.Add(net.Id,new AcPowerNode {Net=net.Id,VoltageDefined=net.IsGround});
            for(int i=0;i<system.NodeRows;i++)
            {
                nodes[system.RowNet[i]].VoltagePeak=new Complex(real[i],imaginary[i]);
                nodes[system.RowNet[i]].VoltageDefined=true;
            }
            var branchRows=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=system.NodeRows;i<system.Order;i++)
                branchRows.Add(system.RowLabels[i],i);
            var diodeOwners=new HashSet<ComponentInstanceId>();
            foreach(var d in nonlinear)
                diodeOwners.Add(d.Owner);
            int activeDrives=0;
            foreach(var e in elements)
                if((e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.CurrentSource)&&Drive(e,drive)!=Complex.Zero)
                    activeDrives++;
            var rows=new List<AcPowerBranch>();
            Complex total=Complex.Zero;
            double apparent=0;
            foreach(var e in elements)
            {
                cancellation.ThrowIfCancellationRequested();
                Complex voltage=Checked(nodes[e.NetA].VoltagePeak-nodes[e.NetB].VoltagePeak,"terminal voltage");
                Complex current;
                switch(e.Kind)
                {
                    case ElementKind.Resistor:
                        current=voltage*e.Conductance;
                        break;
                    case ElementKind.Capacitor:
                        current=voltage*new Complex(0,2*Math.PI*frequency*e.Primary.Typ);
                        break;
                    case ElementKind.Inductor:
                    case ElementKind.VoltageSource:
                        int row=branchRows["branch:"+e.Owner];
                        current=new Complex(real[row],imaginary[row]);
                        break;
                    case ElementKind.CurrentSource:
                        current=Drive(e,drive);
                        break;
                    default:
                        throw new ArgumentException("Unsupported AC power primitive: "+e.Kind);
                }
                current=Checked(current,"terminal current");
                var power=Checked(.5*voltage*Complex.Conjugate(current),"complex power");
                var item=new AcPowerBranch
                {
                    Owner=e.Owner,Kind=e.Kind,A=e.NetA,B=e.NetB,VoltagePeak=voltage,CurrentPeak=current,AbsorbedPower=power,
                    SignedPowerFactor=power.Magnitude>0?power.Real/power.Magnitude:(double?)null,
                    Interpretation=diodeOwners.Contains(e.Owner)?"Diode differential tangent: incremental equivalent power, NOT junction DC heat.":
                        e.Kind==ElementKind.Resistor&&e.Primary.Typ==0?"Finite 1e12 S short convention: numerical equivalent loss, NOT a physical conductor model.":
                        "Expanded local AC primitive; passive sign convention, current A to B. Not total large-signal/DC heat."
                };
                if(current!=Complex.Zero)
                {
                    var impedance=voltage/current;
                    if(Finite(impedance))
                        item.TerminalImpedance=impedance;
                }
                bool source=e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.CurrentSource;
                if(source&&activeDrives==1&&Drive(e,drive)!=Complex.Zero&&item.TerminalImpedance.HasValue)
                    item.SingleDriveLoadImpedance=-item.TerminalImpedance.Value;
                if(e.Kind==ElementKind.VoltageSource)
                {
                    double rs=e.SeriesResistance?.Typ??0;
                    item.SourceSeriesLossWatts=.5*rs*current.Magnitude*current.Magnitude;
                    if(!double.IsFinite(item.SourceSeriesLossWatts))
                        throw new ArgumentException("Nonfinite source series loss.");
                    item.IdealSourceAbsorbedPower=Checked(power-new Complex(item.SourceSeriesLossWatts,0),"source decomposition");
                }
                CheckConstitutive(item,e,frequency,drive);
                total=Checked(total+power,"power sum");
                apparent+=power.Magnitude;
                if(!double.IsFinite(apparent))
                    throw new ArgumentException("Nonfinite apparent-power scale.");
                nodes[e.NetA].LeavingCurrentResidual=Checked(nodes[e.NetA].LeavingCurrentResidual+current,"KCL");
                nodes[e.NetB].LeavingCurrentResidual=Checked(nodes[e.NetB].LeavingCurrentResidual-current,"KCL");
                nodes[e.NetA].SumCurrentMagnitudes+=current.Magnitude;
                nodes[e.NetB].SumCurrentMagnitudes+=current.Magnitude;
                rows.Add(item);
            }
            var nodeRows=new List<AcPowerNode>(nodes.Values);
            foreach(var node in nodeRows)
            {
                if(!double.IsFinite(node.SumCurrentMagnitudes))
                    throw new ArgumentException("Nonfinite KCL scale.");
                if(node.SumCurrentMagnitudes>0)
                    node.RelativeKclResidual=node.LeavingCurrentResidual.Magnitude/node.SumCurrentMagnitudes;
            }
            nodeRows.Sort((a,b)=>string.CompareOrdinal(a.Net.Value,b.Net.Value));
            double maximum;
            var residuals=Residuals(system,real,imaginary,out maximum);
            cancellation.ThrowIfCancellationRequested();
            return new AcPowerReport
            {
                FrequencyHz=frequency,AmbientCelsius=ambient,ExcitationDescription=AcUncertaintyCampaign.DescribeDrive(drive),Branches=rows.AsReadOnly(),
                Nodes=nodeRows.AsReadOnly(),Residuals=residuals,TotalAbsorbedPower=total,SumApparentPowers=apparent,
                RelativePowerImbalance=apparent>0?total.Magnitude/apparent:(double?)null,MaximumRelativeBackwardError=maximum,
                BiasQualification="Supported diode/material local tangents at separately solved DC bias; no DC power, finite-amplitude nonlinear heating, electrothermal equilibrium or noise power included."
            };
        }
    }
}
