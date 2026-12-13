using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalEquilibriumReadback
    {
        public ComponentInstanceId Component { get; internal set; }
        public ComponentInstanceId Primitive { get; internal set; }
        public double Celsius { get; internal set; }
        public double PowerWatts { get; internal set; }
        public double ResistanceOhms { get; internal set; }
    }
    public sealed class ElectrothermalDcResult
    {
        public IReadOnlyList<LabElement> Elements { get; internal set; }
        public IReadOnlyList<ThermalEquilibriumReadback> Resistors { get; internal set; }
        public IReadOnlyDictionary<ComponentInstanceId,double> PrimitiveTemperaturesCelsius { get; internal set; }
        public int Iterations { get; internal set; }
        public double MaximumThermalResidualKelvin { get; internal set; }
        public string Stability { get; internal set; }
    }
    /// <summary>Static coupled equilibrium for the existing independent single-mass
    /// resistor models. Electrical DC is re-solved at every thermal trial. No
    /// temperatures, supply settings or transient histories are mutated.</summary>
    public static class ElectrothermalDcAnalysis
    {
        private sealed class Trial
        {
            public List<LabElement> Elements;
            public double[] Residual,Power,Resistance;
            public double Norm;
        }
        public static ElectrothermalDcResult Solve(PassiveNetwork network,IList<DiodeElement> diodes=null,CancellationToken cancellation=default(CancellationToken))
        {
            if(network==null) throw new ArgumentNullException(nameof(network));
            cancellation.ThrowIfCancellationRequested();
            var bindings=network.ThermalBindings; int count=bindings.Count;
            if(count>16) throw new ArgumentException("Electrothermal DC supports at most 16 thermal masses per solve.");
            var temperatures=new double[count]; var owners=new HashSet<ComponentInstanceId>();
            for(int i=0;i<count;i++)
            {
                var binding=bindings[i];
                if(binding==null||!owners.Add(binding.Primitive)) throw new ArgumentException("Duplicate/null thermal primitive binding.");
                temperatures[i]=binding.AmbientCelsius;
                if(!double.IsFinite(binding.Tcr.Typ)||(binding.Tcr.Validity!=null&&!binding.Tcr.Validity.Contains(binding.Tcr.Typ))
                    ||(binding.Nominal.Validity!=null&&!binding.Nominal.Validity.Contains(binding.Nominal.Typ)))
                    throw new ArgumentException("Thermal resistor nominal/TCR outside declared value validity.");
                foreach(var p in binding.Model.Parameters) if(p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new ArgumentException("Thermal coefficient outside declared value validity.");
            }
            if(count==0) return new ElectrothermalDcResult {Elements=new List<LabElement>(network.Elements).AsReadOnly(),
                Resistors=new List<ThermalEquilibriumReadback>().AsReadOnly(),PrimitiveTemperaturesCelsius=new ReadOnlyDictionary<ComponentInstanceId,double>(new Dictionary<ComponentInstanceId,double>()),Stability="No configured resistor thermal masses; no extra DC solve required."};
            int branches=0; foreach(var e in network.Elements) if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor) branches++;
            double order=Math.Max(1,network.Graph.Nets.Count+branches);
            if(60.0*(2*count+26)*order*order*order*(diodes!=null&&diodes.Count>0?100:1)>2e8)
                throw new ArgumentException("Coupled electrothermal DC exceeds dense work estimate; simplify the network.");
            var firstPrimitiveIndex = new Dictionary<ComponentInstanceId, int>(network.Elements.Count);
            for (int i = 0; i < network.Elements.Count; i++)
                firstPrimitiveIndex.TryAdd(network.Elements[i].Owner, i);
            var positions = new int[count];
            for (int i = 0; i < count; i++)
                if (!firstPrimitiveIndex.TryGetValue(bindings[i].Primitive, out positions[i]))
                    positions[i] = -1;
            Trial current=Evaluate(network,diodes,positions,temperatures,cancellation);
            for(int iteration=0;iteration<60;iteration++)
            {
                cancellation.ThrowIfCancellationRequested();
                var jacobian=Jacobian(network,diodes,positions,temperatures,current,cancellation);
                if(current.Norm<=1e-6)
                {
                    // Thermal dynamics Jacobian = -diag(1/tau)*dResidual/dT.
                    // Strict row diagonal dominance of positive dResidual/dT is
                    // a sufficient Hurwitz condition, not a necessary one.
                    bool certified=true;
                    for(int row=0;row<count;row++)
                    {
                        double off=0; for(int col=0;col<count;col++) if(col!=row) off+=Math.Abs(jacobian[row,col]);
                        certified&=jacobian[row,row]>off+1e-6;
                    }
                    if(count==1&&jacobian[0,0]<=0) throw new InvalidOperationException("Thermal equilibrium is unstable/marginal under the configured single-mass dynamics; no stable operating point published.");
                    var readings=new List<ThermalEquilibriumReadback>(); var map=new Dictionary<ComponentInstanceId,double>();
                    for(int i=0;i<count;i++)
                    {
                        map.Add(bindings[i].Primitive,temperatures[i]);
                        readings.Add(new ThermalEquilibriumReadback {Component=bindings[i].Owner,Primitive=bindings[i].Primitive,
                            Celsius=temperatures[i],PowerWatts=current.Power[i],ResistanceOhms=current.Resistance[i]});
                    }
                    cancellation.ThrowIfCancellationRequested();
                    return new ElectrothermalDcResult {Elements=current.Elements.AsReadOnly(),Resistors=readings.AsReadOnly(),
                        PrimitiveTemperaturesCelsius=new ReadOnlyDictionary<ComponentInstanceId,double>(map),Iterations=iteration+1,
                        MaximumThermalResidualKelvin=current.Norm,Stability=certified?"Sufficient local stability check passed (finite-difference Jacobian, strict row dominance).":"Local stability NOT certified: coupled thermal Jacobian is not strictly row dominant. No stable-equilibrium claim."};
                }
                var lu=new DenseLu(count); lu.SetMatrix(jacobian); double[] step;
                try { lu.Factor(); var rhs=new double[count]; for(int i=0;i<count;i++) rhs[i]=-current.Residual[i]; step=lu.Solve(rhs); }
                catch(SingularMatrixException ex) { throw new InvalidOperationException("Thermal equilibrium Jacobian is singular: "+ex.Message); }
                bool accepted=false; double scale=1;
                for(int backtrack=0;backtrack<24;backtrack++,scale*=.5)
                {
                    cancellation.ThrowIfCancellationRequested(); var next=new double[count]; bool inside=true;
                    for(int i=0;i<count;i++)
                    {
                        next[i]=temperatures[i]+scale*step[i];
                        inside&=double.IsFinite(next[i])&&next[i]>=bindings[i].AmbientCelsius&&next[i]<=bindings[i].Model.MaximumCelsius.Typ;
                    }
                    if(!inside) continue;
                    Trial trial;
                    try { trial=Evaluate(network,diodes,positions,next,cancellation); }
                    catch(InvalidOperationException) { continue; }
                    catch(ArgumentException) { continue; }
                    if(trial.Norm<current.Norm)
                    { temperatures=next; current=trial; accepted=true; break; }
                }
                if(!accepted) throw new InvalidOperationException("No decreasing in-range electrothermal DC step; possible runaway, model ceiling or ill-conditioned coupling. No equilibrium published.");
            }
            throw new InvalidOperationException("Electrothermal DC did not converge within 60 iterations; no temperature or operating state committed.");
        }
        private static Trial Evaluate(PassiveNetwork network,IList<DiodeElement> diodes,int[] positions,double[] temperature,CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var elements=new List<LabElement>(network.Elements); int count=network.ThermalBindings.Count;
            var result=new Trial {Elements=elements,Residual=new double[count],Power=new double[count],Resistance=new double[count]};
            for(int i=0;i<count;i++)
            {
                var b=network.ThermalBindings[i];
                if(!double.IsFinite(temperature[i])||temperature[i]<b.AmbientCelsius||temperature[i]>b.Model.MaximumCelsius.Typ) throw new ArgumentException("Thermal trial outside model interval.");
                int position = positions[i];
                if(position < 0) throw new ArgumentException("Missing thermal resistor primitive: "+b.Primitive);
                var e = elements[position];
                var p = b.AtTemperature(temperature[i]);
                result.Resistance[i] = p.Typ;
                elements[position] = new LabElement(e.Owner,e.Kind,e.NetA,e.NetB,p);
            }
            var op=NonlinearStorageSolver.OperatingPoint(network.Graph,elements,diodes,null,network.StorageBindings);
            if(!op.Ok) throw new InvalidOperationException("Electrothermal candidate DC failed: "+op.FailureDetail);
            for(int i=0;i<count;i++)
            {
                var b=network.ThermalBindings[i];
                var primitive=elements[positions[i]];
                double v=TransientSolver.ElementVoltage(op.System,op.X,primitive),power=v*v/result.Resistance[i];
                double residual=temperature[i]-b.AmbientCelsius-b.Model.Resistance.Typ*power;
                if(!double.IsFinite(power)||!double.IsFinite(residual)) throw new InvalidOperationException("Nonfinite electrothermal residual.");
                result.Power[i]=power; result.Residual[i]=residual; result.Norm=Math.Max(result.Norm,Math.Abs(residual));
            }
            token.ThrowIfCancellationRequested(); return result;
        }
        private static double[,] Jacobian(PassiveNetwork network,IList<DiodeElement> diodes,int[] positions,double[] temperatures,Trial current,CancellationToken token)
        {
            int count=temperatures.Length; var jacobian=new double[count,count];
            for(int col=0;col<count;col++)
            {
                var b=network.ThermalBindings[col]; double up=b.Model.MaximumCelsius.Typ-temperatures[col],down=temperatures[col]-b.AmbientCelsius;
                double desired=1e-3; double delta=up>=down?Math.Min(desired,up):-Math.Min(desired,down);
                if(Math.Abs(delta)<1e-9) throw new InvalidOperationException("No thermal interval remains for local Jacobian/stability assessment.");
                var shifted=(double[])temperatures.Clone(); shifted[col]+=delta;
                var trial=Evaluate(network,diodes,positions,shifted,token);
                for(int row=0;row<count;row++) jacobian[row,col]=(trial.Residual[row]-current.Residual[row])/delta;
            }
            return jacobian;
        }
    }
}
