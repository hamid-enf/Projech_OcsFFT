using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalIncrementalBranch
    {
        public string Identity { get; }
        public string Origin { get; }
        public Complex Voltage { get; }
        public Complex Current { get; }
        public double MeanAbsorbedPower { get; }
        internal PhysicalIncrementalBranch(InfrastructureBranch branch,Complex voltage,Complex current)
        {
            Identity=branch.Id;
            Origin=branch.Origin;
            Voltage=voltage;
            Current=current;
            MeanAbsorbedPower=.5*(voltage*Complex.Conjugate(current)).Real;
        }
    }
    public sealed class PhysicalPassiveIncrementalNetwork
    {
        public string Component { get; }
        public double BiasSeconds { get; }
        public double Hertz { get; }
        public Complex Admittance { get; }
        public Complex? Impedance { get; }
        public IReadOnlyDictionary<string,Complex> NodeVolts { get; }
        public IReadOnlyList<PhysicalIncrementalBranch> Branches { get; }
        public double MaximumKclResidual { get; }
        public double PowerSplitResidual { get; }
        public double MaximumScaledKclResidual { get; }
        public bool IncludesThermalFeedback { get; }
        public bool UsesJunctionContinuation { get; }
        public bool HasNonpositiveThermalTangentDamping { get; }
        private PhysicalPassiveIncrementalNetwork(ProjectPhysicalRun run,ComponentInstanceId owner,int index,double hertz,bool thermalFeedback)
        {
            if(run==null||index<1||index>=run.Samples.Count||!double.IsFinite(hertz)||hertz<=0||hertz>1e9)
                throw new ArgumentException("A real accepted bias endpoint and explicit frequency in (0,1 GHz] required.");
            var part=run.Run.Document.Components.Single(c=>c.Id==run.ComponentKey(owner));
            var model=part.Infrastructure??throw new ArgumentException("Retained independent passive/junction network required.");
            if(model.MutualFields.Count>0) throw new ArgumentException("Mutually coupled windings require a complete complex multiport matrix; no independent-diagonal impedance substitution is allowed.");
            if(model.Pins.Count!=2||model.PhysicalLeads.Count!=2||part.Id=="infrastructure")
                throw new ArgumentException("Incremental terminal characterization requires one actual independent two-terminal body, not an aggregate bench or silently reduced multiport.");
            if(model.Branches.Any(b=>b.Supply!=null||b.Generator!=null))
                throw new ArgumentException("Active bench sources cannot masquerade as an isolated passive impedance.");
            var sample=run.Run.Samples[index];
            string positive=model.Nodes.Single(n=>n.Pin==part.PinIds[0]).Id;
            string negative=model.Nodes.Single(n=>n.Pin==part.PinIds[1]).Id;
            var internalNodes=model.Nodes.Where(n=>n.Pin==null).Select(n=>n.Id).ToArray();
            var rows=internalNodes.Select((id,row)=>(id,row)).ToDictionary(p=>p.id,p=>p.row,StringComparer.Ordinal);
            var matrix=new Complex[rows.Count,rows.Count];
            var rhs=new Complex[rows.Count];
            var admittances=new Dictionary<string,Complex>(StringComparer.Ordinal);
            double omega=2*Math.PI*hertz;
            bool continued=false,nonpositiveThermalDamping=false;
            foreach(var branch in model.Branches)
            {
                Complex y;
                double Observation(string key)
                {
                    if(!sample.Observations.TryGetValue(part.Id+"."+branch.Id+"."+key,out var observation))
                        throw new ArgumentException("Missing accepted bias quantity for retained incremental law: "+key);
                    return observation.Value;
                }
                switch(branch.Kind)
                {
                    case InfrastructureBranchKind.Resistance:
                        double resistance=branch.ThermalLaw==null?branch.Value:Observation("resistance");
                        y=1/resistance;
                        if(branch.ThermalLaw!=null&&thermalFeedback)
                        {
                            var law=branch.ThermalLaw;
                            double volts=Observation("voltage");
                            double derivative=law.NominalResistance.Selected*law.TemperatureCoefficient.Selected;
                            Complex denominator=new Complex(1/law.ThermalResistance.Selected+volts*volts*derivative/(resistance*resistance),omega*law.ThermalCapacity.Selected);
                            if(denominator.Real<=0) nonpositiveThermalDamping=true;
                            if(denominator.Magnitude==0) throw new InvalidOperationException("Retained electrothermal tangent is singular; no feedback is suppressed silently.");
                            y-=volts*derivative/(resistance*resistance)*(2*volts/resistance)/denominator;
                        }
                        break;
                    case InfrastructureBranchKind.Capacitance:
                        double c=branch.StorageLaw==null?branch.Value:branch.StorageLaw.Differential(branch.Value,Observation("voltage"));
                        y=new Complex(0,omega*c);
                        break;
                    case InfrastructureBranchKind.Inductance:
                        double l=branch.StorageLaw==null?branch.Value:branch.StorageLaw.Differential(branch.Value,Observation("current"));
                        y=1/new Complex(0,omega*l);
                        break;
                    case InfrastructureBranchKind.Junction:
                        var junction=branch.JunctionLaw;
                        junction.Dynamics?.CheckFrequency(hertz);
                        junction.Optics?.Model.CheckFrequency(hertz);
                        double biasVoltage=Observation("voltage");
                        if(junction.PinLaw!=null)
                        {
                            double population=Observation("carrier-charge");
                            junction.PinLaw.ValidateSmallSignalBias(biasVoltage,population);
                            var point=junction.PinLaw.Accepted(biasVoltage,population);
                            var populationResponse=point.RateVoltageDerivative/new Complex(-point.RateChargeDerivative,omega);
                            y=point.TerminalVoltageDerivative+point.TerminalChargeDerivative*populationResponse;
                        }
                        else
                        {
                            double biasCurrent=junction.Current(biasVoltage,out double conductance,true);
                            y=conductance;
                            if(junction.Dynamics?.Depletion!=null)
                            {
                                var depletion=junction.Dynamics.Depletion;
                                y+=new Complex(0,omega*depletion.Differential(depletion.ZeroBiasCapacitance.Typ,biasVoltage));
                            }
                            if(junction.DiffusionLaw!=null)
                            {
                                var diffusion=junction.DiffusionLaw;
                                y+=new Complex(0,omega*diffusion.Differential(diffusion.Model.BaseCapacitance.Typ,biasVoltage));
                            }
                            if(junction.UsesContinuation(biasVoltage,biasCurrent)) continued=true;
                        }
                        break;
                    default:
                        throw new ArgumentException("Unsupported incremental branch; no equivalent scalar is substituted.");
                }
                RequireFinite(y);
                admittances.Add(branch.Id,y);
                Stamp(branch.Positive,branch.Negative,y);
                Stamp(branch.Negative,branch.Positive,y);
            }
            void Stamp(string node,string other,Complex y)
            {
                if(!rows.TryGetValue(node,out int row)) return;
                matrix[row,row]+=y;
                if(rows.TryGetValue(other,out int column)) matrix[row,column]-=y;
                else if(other==positive) rhs[row]+=y;
                else if(other!=negative) throw new ArgumentException("Unrecognized external incremental interface; multiport reduction refused.");
            }
            var solution=Solve(matrix,rhs);
            var nodes=new Dictionary<string,Complex>(StringComparer.Ordinal) {{positive,Complex.One},{negative,Complex.Zero}};
            foreach(var node in rows) nodes.Add(node.Key,solution[node.Value]);
            var currents=model.Nodes.ToDictionary(n=>n.Id,n=>Complex.Zero,StringComparer.Ordinal);
            var branches=new List<PhysicalIncrementalBranch>();
            foreach(var branch in model.Branches)
            {
                Complex volts=nodes[branch.Positive]-nodes[branch.Negative];
                Complex current=admittances[branch.Id]*volts;
                currents[branch.Positive]+=current;
                currents[branch.Negative]-=current;
                branches.Add(new PhysicalIncrementalBranch(branch,volts,current));
            }
            var port=currents[positive];
            Component=owner.Value;
            BiasSeconds=sample.Seconds;
            Hertz=hertz;
            Admittance=port;
            Impedance=port.Magnitude==0?null:Complex.One/port;
            NodeVolts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(nodes);
            Branches=branches.AsReadOnly();
            MaximumKclResidual=internalNodes.Length==0?0:internalNodes.Max(n=>currents[n].Magnitude);
            PowerSplitResidual=.5*port.Real-branches.Sum(b=>b.MeanAbsorbedPower);
            double scaledMaximum=0;
            foreach(string node in internalNodes)
            {
                double norm=branches.Where(b=>model.Branches.Single(source=>source.Id==b.Identity).Positive==node||model.Branches.Single(source=>source.Id==b.Identity).Negative==node).Sum(b=>b.Current.Magnitude);
                double scale=1e-12+1e-8*norm;
                double scaled=currents[node].Magnitude/scale;
                if(!double.IsFinite(scaled)) throw new InvalidOperationException("Nonfinite reconstructed complex KCL scaling.");
                scaledMaximum=Math.Max(scaledMaximum,scaled);
            }
            MaximumScaledKclResidual=scaledMaximum;
            if(scaledMaximum>1) throw new InvalidOperationException("Retained complex solve failed independent reconstructed nodal KCL; no response is published.");
            double absolutePower=branches.Sum(b=>Math.Abs(b.MeanAbsorbedPower));
            if(!double.IsFinite(absolutePower)||Math.Abs(PowerSplitResidual)>1e-12+1e-8*absolutePower)
                throw new InvalidOperationException("Retained incremental branch/port mean-power split failed independent reconstruction.");
            UsesJunctionContinuation=continued;
            HasNonpositiveThermalTangentDamping=nonpositiveThermalDamping;
            IncludesThermalFeedback=thermalFeedback&&model.Branches.Any(b=>b.ThermalLaw!=null);
            RequireFinite(port);
        }
        public static PhysicalPassiveIncrementalNetwork At(ProjectPhysicalRun run,ComponentInstanceId owner,int acceptedIndex,double hertz,bool thermalFeedback=false)
        {
            return new PhysicalPassiveIncrementalNetwork(run,owner,acceptedIndex,hertz,thermalFeedback);
        }
        private static Complex[] Solve(Complex[,] coefficients,Complex[] vector)
        {
            int size=vector.Length;
            if(size==0) return Array.Empty<Complex>();
            var a=(Complex[,])coefficients.Clone();
            var b=(Complex[])vector.Clone();
            for(int column=0;column<size;column++)
            {
                int pivot=-1;
                double best=0;
                for(int row=column;row<size;row++)
                {
                    double scale=0;
                    for(int k=column;k<size;k++) scale=Math.Max(scale,a[row,k].Magnitude);
                    double score=scale==0?0:a[row,column].Magnitude/scale;
                    if(score>best)
                    {
                        best=score;
                        pivot=row;
                    }
                }
                if(pivot<0||best<1e-13) throw new InvalidOperationException("Singular/ill-conditioned retained complex nodal system; no hidden shunt or pseudoinverse added.");
                if(pivot!=column)
                {
                    for(int k=column;k<size;k++) (a[column,k],a[pivot,k])=(a[pivot,k],a[column,k]);
                    (b[column],b[pivot])=(b[pivot],b[column]);
                }
                for(int row=column+1;row<size;row++)
                {
                    Complex factor=a[row,column]/a[column,column];
                    a[row,column]=Complex.Zero;
                    for(int k=column+1;k<size;k++) a[row,k]-=factor*a[column,k];
                    b[row]-=factor*b[column];
                }
            }
            var x=new Complex[size];
            for(int row=size-1;row>=0;row--)
            {
                Complex sum=b[row];
                for(int column=row+1;column<size;column++) sum-=a[row,column]*x[column];
                x[row]=sum/a[row,row];
                RequireFinite(x[row]);
            }
            return x;
        }
        private static void RequireFinite(Complex value)
        {
            if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new InvalidOperationException("Retained incremental response exceeded finite arithmetic support.");
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" | frozen accepted endpoint "+N(BiasSeconds)+" s\n");
            text.Append("Frequency: ").Append(N(Hertz)).AppendLine(" Hz; terminal excitation convention: 1 V PEAK");
            text.Append("Y: ").Append(C(Admittance)).AppendLine(" S");
            text.Append("Z: ").AppendLine(Impedance.HasValue?C(Impedance.Value)+" ohm":"open (zero incremental port current)");
            text.Append("Bias touches numerical junction continuation: ").Append(UsesJunctionContinuation).AppendLine();
            text.Append("Nonpositive local electrothermal damping: ").Append(HasNonpositiveThermalTangentDamping).AppendLine();
            if(UsesJunctionContinuation) text.AppendLine("CAUTION: part of this tangent is a numerical conduction continuation, not a calibrated physical junction characteristic.");
            if(HasNonpositiveThermalTangentDamping) text.AppendLine("CAUTION: the retained local thermal feedback is not positively damped. A finite sinusoidal algebraic response is not a stability or equilibrium claim.");
            text.Append("Electrothermal feedback: ").Append(IncludesThermalFeedback).AppendLine();
            text.Append("Maximum internal complex KCL residual: ").Append(N(MaximumKclResidual)).AppendLine(" A");
            text.Append("Maximum independently scaled KCL residual: ").Append(N(MaximumScaledKclResidual)).AppendLine(" (1e-12 A + 1e-8 branch-current norm)");
            text.Append("Mean power split residual: ").Append(N(PowerSplitResidual)).AppendLine(" W");
            foreach(var branch in Branches)
                text.Append(branch.Identity).Append(" → ").Append(branch.Origin).Append(" | ").Append(C(branch.Voltage)).Append(" V | ").Append(C(branch.Current)).Append(" A | mean absorbed ").Append(N(branch.MeanAbsorbedPower)).AppendLine(" W");
            text.AppendLine("This is the local continuous-law tangent of one actual retained two-terminal construction at a frozen accepted endpoint. It is not a full-main-network AC solve, an assertion that the transient endpoint is an equilibrium, or a stable linear-time-invariant response around a changing trajectory. Nonlinear Q/flux derivatives use actual solved bias, not nominal differential values. No unretained RF loss, skin effect, recovery or manufacturer frequency qualification is added. Negative incremental electrothermal absorption is a tangent result, not a new energy source model.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("branch,origin,voltage_real_V,voltage_imag_V,current_real_A,current_imag_A,mean_absorbed_W\n");
            foreach(var b in Branches)
                text.Append(Q(b.Identity)).Append(',').Append(Q(b.Origin)).Append(',').Append(N(b.Voltage.Real)).Append(',').Append(N(b.Voltage.Imaginary)).Append(',').Append(N(b.Current.Real)).Append(',').Append(N(b.Current.Imaginary)).Append(',').Append(N(b.MeanAbsorbedPower)).AppendLine();
            return text.ToString();
        }
        private static string C(Complex value) => N(value.Real)+(value.Imaginary<0?" - ":" + ")+N(Math.Abs(value.Imaginary))+" j";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
