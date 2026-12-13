using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum TransientInitialState { DcEquilibrium, UnenergizedStorage }

    /// <summary>Consistent t=0 algebraic constraints for explicitly unenergized
    /// storage. A capacitor is constrained to 0 V, an inductor to 0 A. This is
    /// not a tiny fake timestep, a shunt or a reset during subsequent playback.
    /// Incompatible ideal sources fail assembly/solve rather than overwrite ICs.</summary>
    public static class TransientInitialConditions
    {
        public static List<LabElement> ConstrainUnenergized(IList<LabElement> elements)
        {
            if(elements==null) throw new ArgumentNullException(nameof(elements));
            var result=new List<LabElement>(elements.Count);
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit transient initial condition: zero capacitor voltage / zero inductor current; algebraic t=0 constraint only");
            var parent=new Dictionary<NetId,NetId>();
            NetId Root(NetId net)
            {
                if(!parent.ContainsKey(net)) parent.Add(net,net);
                var root=net; while(parent[root]!=root) root=parent[root];
                return root;
            }
            foreach(var element in elements) if(element!=null&&element.Kind==ElementKind.VoltageSource&&element.Source.Typ==0
                &&(element.SeriesResistance==null||element.SeriesResistance.Typ==0))
            { var a=Root(element.NetA); var b=Root(element.NetB); if(a!=b) parent[b]=a; }
            foreach(var element in elements)
            {
                if(element==null) { result.Add(null); continue; }
                if(element.Kind==ElementKind.Capacitor)
                {
                    // Parallel capacitors/capacitor loops must not create
                    // redundant zero-volt branch unknowns. A spanning forest
                    // imposes exactly the independent zero-voltage constraints.
                    var a=Root(element.NetA); var b=Root(element.NetB);
                    if(a!=b)
                    {
                        parent[b]=a;
                        result.Add(new LabElement(element.Owner,ElementKind.VoltageSource,element.NetA,element.NetB,null,ParameterSpec.Exact("Vinitial","V",0,provenance),pinCarrier:element.PinCarrier));
                    }
                    else result.Add(new LabElement(element.Owner,ElementKind.CurrentSource,element.NetA,element.NetB,null,ParameterSpec.Exact("Iredundant","A",0,provenance)));
                }
                else if(element.Kind==ElementKind.Inductor)
                    result.Add(new LabElement(element.Owner,ElementKind.CurrentSource,element.NetA,element.NetB,null,ParameterSpec.Exact("Iinitial","A",0,provenance)));
                else result.Add(element);
            }
            return result;
        }
    }
}
