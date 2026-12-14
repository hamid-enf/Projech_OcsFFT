using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyMutualFieldStamp
    {
        public static bool Winding(AssemblyEvaluation evaluation,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval,InfrastructureBranch branch,double voltage,double current,double previous)
        {
            var field=part.Infrastructure.MutualFields.SingleOrDefault(f=>f.Windings.Contains(branch.Id));
            if(field==null) return false;
            int row=field.Windings.ToList().IndexOf(branch.Id);
            var currents=field.Windings.Select(id=>evaluation.State(part,"current-"+id)).ToArray();
            var before=field.Windings.Select(id=>layout.State(interval.Previous,part,"current-"+id)).ToArray();
            var changes=currents.Zip(before,(a,b)=>a-b).ToArray();
            var flux=field.Flux(currents);
            var priorFlux=field.Flux(before);
            var increment=field.Flux(changes);
            evaluation.Equation(part,"current-"+branch.Id,voltage-(flux[row]-priorFlux[row])/interval.Step);
            evaluation.Observe(part,branch.Id+".flux-linkage","Wb",flux[row]);
            evaluation.Observe(part,branch.Id+".stored","J",.5*current*flux[row]);
            evaluation.Observe(part,branch.Id+".method-defect","J",.5*(current-previous)*increment[row]);
            double exchange=.5*(current*increment[row]-flux[row]*(current-previous));
            evaluation.Observe(part,branch.Id+".mutual-exchange-work","J",exchange);
            evaluation.Observe(part,branch.Id+".mutual-field","1",1);
            return true;
        }
        public static void Observe(AssemblyEvaluation evaluation,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            foreach(var field in part.Infrastructure.MutualFields)
            {
                var currents=field.Windings.Select(id=>evaluation.State(part,"current-"+id)).ToArray();
                var before=field.Windings.Select(id=>layout.State(interval.Previous,part,"current-"+id)).ToArray();
                var delta=currents.Zip(before,(a,b)=>a-b).ToArray();
                double stored=field.Energy(currents),prior=field.Energy(before),defect=field.Energy(delta);
                evaluation.Observe(part,"field-"+field.Id+".stored","J",stored);
                evaluation.Observe(part,"field-"+field.Id+".previous-stored","J",prior);
                evaluation.Observe(part,"field-"+field.Id+".method-defect","J",defect);
                evaluation.Observe(part,"field-"+field.Id+".storage-rate","W",(stored-prior)/interval.Step);
            }
        }
    }
}
