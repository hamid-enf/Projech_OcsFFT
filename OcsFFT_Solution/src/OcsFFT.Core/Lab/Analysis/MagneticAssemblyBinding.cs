using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Checks the full derived DCR/winding network against the physical
    /// owner before presenting evidence; never merges independent return nets.</summary>
    public sealed class MagneticAssemblyBinding
    {
        public ComponentInstanceId Owner { get; }
        public PartValue Value { get; }
        private readonly NetId[] _dots;
        private readonly NetId[] _ends;
        private readonly LabElement[] _windings;
        private readonly LabElement[] _resistors;
        private MagneticAssemblyBinding(CircuitGraph graph,ComponentInstance component,PartValue value,IList<LabElement> elements)
        {
            if(graph==null||component==null||value?.Magnetic==null||elements==null)
                throw new ArgumentException("Complete physical magnetic assembly and derived primitive inventory required.");
            MagneticCircuitCompiler.ValidatePins(component,value.Magnetic);
            MagneticWinding.Inventory(elements);
            Owner=component.Id; Value=value;
            int n=value.Magnetic.WindingCount;
            _dots=new NetId[n]; _ends=new NetId[n]; _windings=new LabElement[n]; _resistors=new LabElement[n];
            for(int i=0;i<n;i++)
            {
                _dots[i]=graph.NetOf(PinId.Of(Owner,MagneticCircuitCompiler.Pin(i,true)));
                _ends[i]=graph.NetOf(PinId.Of(Owner,MagneticCircuitCompiler.Pin(i,false)));
                if(_dots[i].IsEmpty||_ends[i].IsEmpty) throw new ArgumentException("Magnetic physical winding endpoint is not connected.");
            }
            foreach(var e in elements)
            {
                if(e==null) continue;
                for(int i=0;i<n;i++)
                {
                    var primitive=MagneticWinding.Id(Owner,i);
                    if(e.Owner==primitive)
                    {
                        if(_windings[i]!=null||e.Magnetic==null||e.Magnetic.Index!=i||e.Magnetic.Assembly!=Owner||!e.Magnetic.ResistanceExpanded)
                            throw new ArgumentException("Missing/duplicate magnetic winding marker.");
                        var model=e.Magnetic.Model; var declared=value.Magnetic;
                        if(!TransformerConstructionJson.Same(model.Transformer,declared.Transformer)||model.WindingCount!=declared.WindingCount||model.ReverseSecondary!=declared.ReverseSecondary
                            ||model.Coupling.Typ!=declared.Coupling.Typ||model.TurnsRatio.Typ!=declared.TurnsRatio.Typ||model.WindingResistance.Typ!=declared.WindingResistance.Typ
                            ||e.Magnetic.PrimaryInductance.Typ!=value.Primary.Typ)
                            throw new ArgumentException("Accepted magnetic winding model differs from selected configured coefficients.");
                        _windings[i]=e;
                    }
                    if(e.Owner.Value=="$passive."+primitive.Value+".rw")
                    {
                        if(_resistors[i]!=null||e.Kind!=ElementKind.Resistor||e.Primary.Typ!=value.Magnetic.Resistance(i).Typ)
                            throw new ArgumentException("Missing/duplicate or conflicting explicit winding DCR primitive.");
                        _resistors[i]=e;
                    }
                }
            }
            for(int i=0;i<n;i++)
            {
                var winding=_windings[i]; var resistor=_resistors[i];
                if(winding==null||resistor==null||resistor.NetA!=_dots[i]||resistor.NetB!=winding.NetA||winding.NetB!=_ends[i])
                    throw new ArgumentException("Derived DCR and inductive winding do not preserve the physical dot/end terminals.");
            }
            if(value.Magnetic.Transformer!=null) TransformerTerminalNetwork.RequireInventory(Owner,value.Magnetic.Transformer,_dots,_ends,elements);
        }
        public static MagneticAssemblyBinding Create(CircuitGraph graph,ComponentInstance component,PartValue value,IList<LabElement> elements)
        {
            return new MagneticAssemblyBinding(graph,component,value,elements);
        }
        public void ValidateEndpoint(TransientResult run)
        {
            if(run?.BranchStates==null||run.Time==null||run.Time.Length==0) throw new ArgumentException("No accepted magnetic branch inventory.");
            double time=run.Time[run.Time.Length-1];
            if(Value.Magnetic.Transformer!=null) TransformerTerminalNetwork.RequireAccepted(Owner,Value.Magnetic.Transformer,_dots,_ends,run);
            var windings=new TransientBranchState[_windings.Length]; var copper=new TransientBranchState[_windings.Length];
            foreach(var state in run.BranchStates)
            {
                if(state==null) throw new ArgumentException("Null accepted magnetic branch entry.");
                for(int i=0;i<_windings.Length;i++)
                {
                    if(state.Owner==_windings[i].Owner)
                    {
                        if(windings[i]!=null) throw new ArgumentException("Duplicate accepted magnetic winding.");
                        CheckState(state,_windings[i],time); windings[i]=state;
                    }
                    if(state.Owner==_resistors[i].Owner)
                    {
                        if(copper[i]!=null) throw new ArgumentException("Duplicate accepted winding DCR.");
                        CheckState(state,_resistors[i],time); copper[i]=state;
                    }
                }
            }
            var currents=new double[windings.Length];
            for(int i=0;i<windings.Length;i++)
            {
                if(windings[i]==null||copper[i]==null) throw new ArgumentException("Incomplete magnetic accepted winding/DCR inventory.");
                double amps=windings[i].CurrentAtoBAmps;
                double scale=Math.Max(1e-15,Math.Max(Math.Abs(amps),Math.Abs(copper[i].CurrentAtoBAmps)));
                if(Math.Abs(amps-copper[i].CurrentAtoBAmps)>1e-7*scale+1e-12)
                    throw new ArgumentException("Accepted DCR and winding currents disagree; series path is not consistent.");
                currents[i]=amps;
            }
            double shared=Value.Magnetic.Energy(Value.Primary.Typ,currents);
            foreach(var winding in windings)
                if(Math.Abs(winding.StoredEnergyJoules-shared/windings.Length)>1e-10*Math.Max(1e-30,shared))
                    throw new ArgumentException("Accepted winding shared-energy allocation differs from the selected magnetic model.");
        }
        private static void CheckState(TransientBranchState state,LabElement primitive,double time)
        {
            if(state.PhysicalSeconds!=time||state.TerminalA!=primitive.NetA||state.TerminalB!=primitive.NetB||state.Kind!=primitive.Kind||!state.IsCurrentDetermined)
                throw new ArgumentException("Magnetic state is stale or mapped to different physical terminals.");
        }
        public MagneticAssemblyEvidence Endpoint(TransientResult run)
        {
            ValidateEndpoint(run); return MagneticAssemblyEvidence.FromTransient(Owner,Value,run);
        }
        public MagneticAssemblyEvidence OperatingPoint(OperatingPointResult point,IList<LabElement> elements)
        {
            return MagneticAssemblyEvidence.AtOperatingPoint(Owner,Value,point,elements);
        }
    }
}
