using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalInitialStorage
    {
        public string Component { get; }
        public string Branch { get; }
        public string Origin { get; }
        public string StateUnit { get; }
        public double State { get; }
        public double StoredEnergy { get; }
        public bool Nonlinear { get; }
        internal PhysicalInitialStorage(string component,InfrastructureBranch branch,string stateUnit,double state,double energy)
        {
            Component=component;
            Branch=branch.Id;
            Origin=branch.Origin;
            StateUnit=stateUnit;
            State=state;
            StoredEnergy=energy;
            Nonlinear=branch.StorageLaw!=null||branch.JunctionLaw?.Dynamics!=null;
            if(!double.IsFinite(state)||!double.IsFinite(energy)||energy<0) throw new ArgumentException("Finite nonnegative initial retained field energy required.");
        }
    }
    public static class AssemblyInfrastructureInitialization
    {
        public static IReadOnlyList<PhysicalInitialStorage> Inspect(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var storage=new List<PhysicalInitialStorage>();
            foreach(var component in document.Components.Where(c=>c.Infrastructure!=null))
            {
                var model=component.Infrastructure;
                var topology=new PhysicalInfrastructureTopology(model,PhysicalConnectivityView.AllDeclaredBranches);
                if(topology.Islands.Any(i=>!i.HasMainInterface))
                    throw new ArgumentException("Completely private infrastructure island has no retained main interface/reference constraint: "+component.Id+". It cannot be silently grounded or discarded.");
                if(component.Drive.Before!=0||component.Drive.During!=0||component.Drive.Timeline!=null)
                    throw new ArgumentException("Derived infrastructure has no implicit global electrical drive port. Retain independent source settings on its actual branches instead: "+component.Id);
                double Voltage(string id)
                {
                    var node=model.Nodes.Single(n=>n.Id==id);
                    if(node.Pin==null) return node.Initial;
                    var main=document.Nodes.Single(n=>n.Id==component.Node(node.Pin));
                    if(main.InitialVolts!=node.Initial) throw new ArgumentException("Duplicate infrastructure interface initial potential conflicts with its authoritative main node: "+component.Id+"/"+node.Pin);
                    return main.InitialVolts;
                }
                foreach(var branch in model.Branches)
                {
                    double volts=Voltage(branch.Positive)-Voltage(branch.Negative);
                    if(branch.Kind==InfrastructureBranchKind.Capacitance)
                    {
                        branch.StorageLaw?.Validate(volts);
                        double energy=branch.StorageLaw==null?.5*branch.Value*volts*volts:branch.StorageLaw.Energy(branch.Value,volts);
                        storage.Add(new PhysicalInitialStorage(component.Id,branch,"V",volts,energy));
                    }
                    if(branch.Kind==InfrastructureBranchKind.Inductance)
                    {
                        branch.StorageLaw?.Validate(0);
                        storage.Add(new PhysicalInitialStorage(component.Id,branch,"A",0,0));
                    }
                    if(branch.ThermalLaw!=null)
                    {
                        var law=branch.ThermalLaw;
                        law.Validate(law.InitialKelvin);
                        RequireFixedBoundary(component,law.InitialKelvin,"heated resistor ambient");
                        double actual=law.Resistance(law.InitialKelvin);
                        if(Math.Abs(actual-branch.Value)>1e-12*Math.Max(1,actual)) throw new ArgumentException("Retained initial resistor coefficient disagrees with original nominal/TCR/ambient law: "+component.Id+"/"+branch.Id);
                    }
                    if(branch.JunctionLaw!=null)
                    {
                        var law=branch.JunctionLaw;
                        RequireFixedBoundary(component,law.Kelvin,"junction temperature");
                        law.Dynamics?.CheckFrequency(0);
                        law.Optics?.Model.CheckFrequency(0);
                        if(law.PinLaw!=null)
                        {
                            law.PinLaw.Accepted(volts,0);
                            storage.Add(new PhysicalInitialStorage(component.Id,branch,"C",0,0));
                        }
                        else if(law.Dynamics!=null)
                        {
                            law.Current(volts,out _,true);
                            double energy=law.DiffusionLaw!=null?law.DiffusionLaw.Energy(law.Dynamics.Diffusion.BaseCapacitance.Typ,volts):law.Dynamics.Depletion.Energy(law.Dynamics.Depletion.ZeroBiasCapacitance.Typ,volts);
                            storage.Add(new PhysicalInitialStorage(component.Id,branch,"V",volts,energy));
                        }
                    }
                }
            }
            return storage.AsReadOnly();
        }
        private static void RequireFixedBoundary(AssemblyComponent component,double kelvin,string role)
        {
            if(component.Environment.Before!=kelvin||component.Environment.During!=kelvin||component.Environment.Timeline!=null)
                throw new ArgumentException("Retained "+role+" is an explicit constant branch construction, not an ignored environment schedule: "+component.Id);
        }
        public static string Describe(PhysicalAssemblyDocument document)
        {
            var states=Inspect(document);
            var text=new StringBuilder("Explicit retained infrastructure initial conditions\n");
            foreach(var component in document.Components.Where(c=>c.Infrastructure!=null))
            {
                text.Append(component.Id).Append(" | ").AppendLine(component.Infrastructure.Description);
                foreach(var node in component.Infrastructure.Nodes)
                    text.Append("  node ").Append(node.Id).Append(" → ").Append(node.Origin).Append(" = ").Append(N(node.Initial)).Append(" V | ").AppendLine(node.Pin==null?"private prescribed potential":"exact matching authoritative main initial");
                foreach(var branch in component.Infrastructure.Branches.Where(b=>b.ThermalLaw!=null))
                    text.Append("  thermal ").Append(branch.Id).Append(" = ").Append(N(branch.ThermalLaw.InitialKelvin)).AppendLine(" K; initially ambient, not a forced hot/DC equilibrium");
            }
            foreach(var state in states)
                text.Append(state.Component).Append('/').Append(state.Branch).Append(" → ").Append(state.Origin).Append(" | initial ").Append(N(state.State)).Append(' ').Append(state.StateUnit).Append(" | field energy ").Append(N(state.StoredEnergy)).Append(" J | ").AppendLine(state.Nonlinear?"integral nonlinear field law":"linear field law");
            text.Append("Total initial infrastructure field energy: ").Append(N(states.Sum(s=>s.StoredEnergy))).AppendLine(" J");
            text.AppendLine("Initial branch currents and work receipts are absent. Capacitor voltages need not form a DC equilibrium, and ideal-inductor currents initialize explicitly at zero. Resistive branch currents emerge only from accepted shared intervals. A contradictory/unsupported initial domain is refused before advancing a trial.");
            return text.ToString();
        }
        public static string Csv(PhysicalAssemblyDocument document)
        {
            var text=new StringBuilder("component,branch,origin,state,state_unit,initial_field_J,nonlinear\n");
            foreach(var state in Inspect(document))
                text.Append(Q(state.Component)).Append(',').Append(Q(state.Branch)).Append(',').Append(Q(state.Origin)).Append(',').Append(N(state.State)).Append(',').Append(state.StateUnit).Append(',').Append(N(state.StoredEnergy)).Append(',').Append(state.Nonlinear).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
