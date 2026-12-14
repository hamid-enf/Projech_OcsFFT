using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MagneticWinding
    {
        public ComponentInstanceId Assembly { get; }
        public MagneticAssemblyModel Model { get; }
        public ParameterSpec PrimaryInductance { get; }
        public int Index { get; }
        public bool ResistanceExpanded { get; }
        public MagneticWinding(ComponentInstanceId assembly,MagneticAssemblyModel model,ParameterSpec primary,int index,bool resistanceExpanded=false)
        {
            if(assembly.IsEmpty||model==null||primary?.Name!="L"||primary.Unit!="H"||primary.Min<=0||!double.IsFinite(primary.Max)||primary.Min>primary.Typ||primary.Typ>primary.Max)
                throw new ArgumentException("Magnetic winding needs an owner, model and positive attributed primary inductance.");
            model.ValidatePrimary(primary);
            model.Inductance(primary.Typ,index,index);
            Assembly=assembly; Model=model; PrimaryInductance=primary; Index=index; ResistanceExpanded=resistanceExpanded;
        }
        public ComponentInstanceId Primitive => Id(Assembly,Index);
        public static ComponentInstanceId Id(ComponentInstanceId owner,int index)
        {
            if(owner.IsEmpty||index<0||index>2) throw new ArgumentException("Invalid magnetic winding identity.");
            return new ComponentInstanceId("$magnetic."+owner.Value+".w"+(index+1));
        }
        public MagneticWinding Expanded() { return new MagneticWinding(Assembly,Model,PrimaryInductance,Index,true); }
        public static IReadOnlyList<MagneticWinding[]> Inventory(IList<LabElement> elements,bool requireExpanded=true)
        {
            var groups=new SortedDictionary<string,MagneticWinding[]>(StringComparer.Ordinal);
            foreach(var e in elements)
            {
                if(e!=null&&e.Kind==ElementKind.Inductor&&e.Owner.Value.StartsWith("$magnetic.",StringComparison.Ordinal)&&e.Magnetic==null)
                    throw new ArgumentException("Reserved magnetic primitive lost its constitutive marker; no independent-inductor fallback.");
                var winding=e?.Magnetic; if(winding==null) continue;
                if(e.Kind!=ElementKind.Inductor||e.Owner!=winding.Primitive||requireExpanded&&!winding.ResistanceExpanded)
                    throw new ArgumentException("Magnetic primitives require full winding and DCR compilation before solving.");
                if(!groups.TryGetValue(winding.Assembly.Value,out var group))
                { group=new MagneticWinding[winding.Model.WindingCount]; groups.Add(winding.Assembly.Value,group); }
                if(group.Length!=winding.Model.WindingCount||group[winding.Index]!=null)
                    throw new ArgumentException("Duplicate or inconsistent magnetic winding inventory.");
                if(e.Primary.Typ!=winding.Model.Inductance(winding.PrimaryInductance.Typ,winding.Index,winding.Index))
                    throw new ArgumentException("Winding self inductance differs from its shared-core model.");
                winding.Model.CheckFrequency(0);
                if(requireExpanded)
                {
                    LabElement copper=null;
                    string id="$passive."+e.Owner.Value+".rw";
                    foreach(var candidate in elements) if(candidate!=null&&candidate.Owner.Value==id)
                    {
                        if(copper!=null) throw new ArgumentException("Duplicate magnetic winding DCR branch.");
                        copper=candidate;
                    }
                    if(copper==null||copper.Kind!=ElementKind.Resistor||copper.NetB!=e.NetA||copper.Primary.Typ!=winding.Model.Resistance(winding.Index).Typ)
                        throw new ArgumentException("Expanded magnetic winding has no matching explicit series DCR branch.");
                    foreach(var candidate in elements)
                    {
                        if(candidate==null||ReferenceEquals(candidate,e)||ReferenceEquals(candidate,copper)) continue;
                        if(candidate.NetA==e.NetA||candidate.NetB==e.NetA)
                            throw new ArgumentException("Private magnetic DCR node is shared by an unexpected branch.");
                    }
                }
                group[winding.Index]=winding;
            }
            var result=new List<MagneticWinding[]>();
            foreach(var group in groups.Values)
            {
                for(int i=0;i<group.Length;i++)
                    if(group[i]==null||!ReferenceEquals(group[i].Model,group[0].Model)||group[i].PrimaryInductance.Typ!=group[0].PrimaryInductance.Typ)
                        throw new ArgumentException("Incomplete or conflicting coupled winding group; no independent-inductor fallback.");
                result.Add(group);
            }
            return result.AsReadOnly();
        }
        internal static double SharedEnergy(MagneticWinding winding,Func<ComponentInstanceId,double> current)
        {
            var vector=new double[winding.Model.WindingCount];
            for(int i=0;i<vector.Length;i++) vector[i]=current(Id(winding.Assembly,i));
            winding.Model.Transformer?.RequireLinearState(winding.PrimaryInductance.Typ,vector);
            return winding.Model.Energy(winding.PrimaryInductance.Typ,vector);
        }
        internal static void StampTransient(IList<LabElement> elements,MnaSystem system,double step,IntegrationMethod method,
            IReadOnlyDictionary<ComponentInstanceId,double> previousCurrents)
        {
            var groups=Inventory(elements);
            if(step<=0) return;
            var rows=new Dictionary<ComponentInstanceId,int>();
            for(int i=system.NodeRows;i<system.Order;i++)
                foreach(var element in elements) if(element?.Magnetic!=null&&system.RowLabels[i]=="branch:"+element.Owner) rows.Add(element.Owner,i);
            foreach(var group in groups)
                for(int a=0;a<group.Length;a++)
                    for(int b=0;b<group.Length;b++)
                    {
                        if(a==b) continue;
                        double mutual=group[a].Model.Inductance(group[a].PrimaryInductance.Typ,a,b);
                        double resistance=(method==IntegrationMethod.BackwardEuler?1:2)*mutual/step;
                        if(!rows.TryGetValue(group[a].Primitive,out int row)||!rows.TryGetValue(group[b].Primitive,out int column))
                            throw new ArgumentException("Magnetic companion branch row is missing.");
                        double previous=0;
                        previousCurrents?.TryGetValue(group[b].Primitive,out previous);
                        system.A[row,column]-=resistance;
                        system.B[row]-=resistance*previous;
                    }
        }
        internal static void StampAc(IList<LabElement> elements,AcSystem system,double frequency)
        {
            var groups=Inventory(elements); var rows=new Dictionary<ComponentInstanceId,int>();
            for(int i=system.NodeRows;i<system.Order;i++)
                foreach(var element in elements) if(element?.Magnetic!=null&&system.RowLabels[i]=="branch:"+element.Owner) rows.Add(element.Owner,i);
            foreach(var group in groups)
                for(int a=0;a<group.Length;a++) for(int b=0;b<group.Length;b++)
                {
                    if(a==b) continue;
                    var w=group[a];
                    w.Model.CheckFrequency(frequency);
                    double mutual=w.Model.Inductance(w.PrimaryInductance.Typ,a,b);
                    system.Imaginary[rows[w.Primitive]*system.Order+rows[group[b].Primitive]]-=2*Math.PI*frequency*mutual;
                }
        }
    }
}
