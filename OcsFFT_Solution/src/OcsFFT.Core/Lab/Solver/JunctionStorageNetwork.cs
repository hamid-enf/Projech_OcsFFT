using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Build-time primitive and constitutive binding share one stable
    /// identity. No private node or physical connection is added to the document.</summary>
    public static class JunctionStorageNetwork
    {
        private const string Prefix="$junction.charge.";
        public static ComponentInstanceId Primitive(ComponentInstanceId owner)
        {
            if(owner.IsEmpty) throw new ArgumentException("Junction storage requires an owner.");
            return new ComponentInstanceId(Prefix+owner.Value);
        }
        internal static IReadOnlyList<NonlinearStorageBinding> Bindings(IList<LabElement> elements,IReadOnlyList<NonlinearStorageBinding> existing)
        {
            bool needed=false;
            foreach(var e in elements) if(e?.RequiredStorageLaw!=null) { needed=true; break; }
            if(!needed) return existing;
            var result=existing==null?new List<NonlinearStorageBinding>():new List<NonlinearStorageBinding>(existing);
            var index=new Dictionary<ComponentInstanceId,NonlinearStorageBinding>();
            foreach(var binding in result)
                if(binding==null||!index.TryAdd(binding.Primitive,binding)) throw new ArgumentException("Duplicate/null storage binding.");
            foreach(var e in elements)
            {
                if(e?.RequiredStorageLaw==null) continue;
                if(!e.Owner.Value.StartsWith(Prefix,StringComparison.Ordinal)) throw new ArgumentException("Intrinsic depletion primitive has an invalid identity: "+e.Owner);
                if(index.TryGetValue(e.Owner,out var previous))
                {
                    if(!ReferenceEquals(previous.Model,e.RequiredStorageLaw)||previous.Nominal.Typ!=e.Primary.Typ)
                        throw new ArgumentException("Explicit binding conflicts with the primitive's required depletion law: "+e.Owner);
                    continue;
                }
                var owner=new ComponentInstanceId(e.Owner.Value.Substring(Prefix.Length));
                var binding=new NonlinearStorageBinding(owner,e.Owner,e.Primary,e.RequiredStorageLaw);
                index.Add(e.Owner,binding); result.Add(binding);
            }
            return result.AsReadOnly();
        }
        internal static void Bind(PassiveNetwork network,CircuitGraph graph,ValueMap values)
        {
            var bindings=Bindings(network.Elements,network.StorageBindings);
            if(ReferenceEquals(bindings,network.StorageBindings)) return;
            network.StorageBindings.Clear();
            network.StorageBindings.AddRange(bindings);
            foreach(var element in network.Elements)
            {
                if(element?.RequiredStorageLaw==null) continue;
                var owner=new ComponentInstanceId(element.Owner.Value.Substring(Prefix.Length));
                var component=graph.Component(owner);
                if(component!=null)
                {
                    if(PartLibrary.Find(component.Definition)?.IsDiode!=true||component.Pins.Count!=2
                        ||graph.NetOf(PinId.Of(owner,component.Pins[0].Name))!=element.NetA
                        ||graph.NetOf(PinId.Of(owner,component.Pins[1].Name))!=element.NetB)
                        throw new ArgumentException("Depletion primitive does not match physical owner terminals: "+owner);
                }
                if(values.TryGet(owner,out var value))
                {
                    if(element.RequiredStorageLaw.Diffusion!=null)
                    {
                        if(!element.RequiredStorageLaw.Diffusion.Matches(value)) throw new ArgumentException("Diffusion primitive and configured conduction/storage coefficients disagree: "+owner);
                    }
                    else
                    {
                    var declared=value.Junction?.Depletion;
                    var compiled=element.RequiredStorageLaw.Depletion;
                    if(declared==null||declared.ZeroBiasCapacitance.Typ!=element.Primary.Typ
                        ||declared.JunctionPotential.Typ!=compiled.JunctionPotential.Typ||declared.Grading.Typ!=compiled.Grading.Typ
                        ||declared.MinimumVoltage.Typ!=compiled.MinimumVoltage.Typ||declared.MaximumFrequency.Typ!=compiled.MaximumFrequency.Typ)
                        throw new ArgumentException("Depletion primitive and saved coefficients disagree: "+owner);
                    }
                }
                network.TerminalBindings.Add(new PassiveTerminalBinding(owner,element.NetA,element.NetB,new[]{owner,element.Owner}));
            }
        }
    }
}
