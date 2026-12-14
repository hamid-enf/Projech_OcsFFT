using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class InfrastructureMutualField
    {
        public string Id { get; }
        public IReadOnlyList<string> Windings { get; }
        public IReadOnlyList<double> Ratios { get; }
        public IReadOnlyList<int> DotSigns { get; }
        public RetainedPhysicalScalar PrimaryInductance { get; }
        public RetainedPhysicalScalar Coupling { get; }
        public string Basis { get; }
        public RetainedPhysicalScalar OriginalTurnsRatio { get; }
        public IReadOnlyList<RetainedPhysicalScalar> OriginalWindingResistances { get; }
        [JsonConstructor]
        public InfrastructureMutualField(string id,IReadOnlyList<string> windings,IReadOnlyList<double> ratios,IReadOnlyList<int> dotSigns,RetainedPhysicalScalar primaryInductance,RetainedPhysicalScalar coupling,string basis,RetainedPhysicalScalar originalTurnsRatio=null,IReadOnlyList<RetainedPhysicalScalar> originalWindingResistances=null)
        {
            PhysicalAssemblyDocument.Identifier(id,"independent shared magnetic field");
            if(windings==null||windings.Count<2||windings.Count>3||windings.Any(string.IsNullOrWhiteSpace)||windings.Distinct(StringComparer.Ordinal).Count()!=windings.Count)
                throw new ArgumentException("Two or three independently identified actual winding branches required.");
            if(ratios==null||dotSigns==null||ratios.Count!=windings.Count||dotSigns.Count!=windings.Count||ratios.Any(r=>!double.IsFinite(r)||r<.01||r>100)||dotSigns.Any(d=>d!=-1&&d!=1)||ratios[0]!=1)
                throw new ArgumentException("Complete original positive winding ratios and independent signed dot inventory required.");
            var primary=primaryInductance?.RequireExact("H")??throw new ArgumentException("Original exact primary inductance required.");
            var k=coupling?.RequireExact("1")??throw new ArgumentException("Original exact shared-field coupling required.");
            if(primary.Typ<=0||primary.Typ>1e6||k.Typ<0||k.Typ>.9999) throw new ArgumentException("Positive finite field scale and coupling in [0,.9999] required; singular ideal coupling is not silently regularized.");
            if(string.IsNullOrWhiteSpace(basis)||basis.Length>4000) throw new ArgumentException("Independent magnetic approximation/evidence basis required.");
            if(originalTurnsRatio!=null)
            {
                originalTurnsRatio.RequireExact("1");
                if(ratios.Skip(1).Any(r=>r!=originalTurnsRatio.Selected)) throw new ArgumentException("Original shared secondary turns-ratio evidence conflicts with its retained winding vector.");
            }
            var copper=originalWindingResistances?.ToArray()??Array.Empty<RetainedPhysicalScalar>();
            if(copper.Length!=0&&(copper.Length!=windings.Count||copper.Any(p=>p==null))) throw new ArgumentException("Complete independent original winding-resistance evidence vector required when retained.");
            foreach(var resistance in copper)
                if(resistance.RequireExact("ohm").Typ<=0) throw new ArgumentException("Each original winding copper path must retain finite positive resistance.");
            OriginalWindingResistances=Array.AsReadOnly(copper);
            OriginalTurnsRatio=originalTurnsRatio;
            Id=id;
            Windings=Array.AsReadOnly(windings.ToArray());
            Ratios=Array.AsReadOnly(ratios.ToArray());
            DotSigns=Array.AsReadOnly(dotSigns.ToArray());
            PrimaryInductance=primaryInductance;
            Coupling=coupling;
            Basis=basis;
            var probe=new double[windings.Count];
            for(int i=0;i<probe.Length;i++)
            {
                probe[i]=1;
                Energy(probe);
                probe[i]=0;
            }
        }
        public double Inductance(int row,int column)
        {
            if(row<0||column<0||row>=Windings.Count||column>=Windings.Count) throw new ArgumentOutOfRangeException(nameof(row));
            double result=PrimaryInductance.Selected*Ratios[row]*Ratios[column]*(row==column?1:Coupling.Selected*DotSigns[row]*DotSigns[column]);
            if(!double.IsFinite(result)||Math.Abs(result)>1e12) throw new InvalidOperationException("Retained mutual inductance exceeds finite support.");
            return result;
        }
        public double Energy(IReadOnlyList<double> currents)
        {
            RequireCurrents(currents);
            double leakage=0,magnetization=0;
            for(int i=0;i<currents.Count;i++)
            {
                double scaled=Ratios[i]*currents[i];
                leakage+=scaled*scaled;
                magnetization+=DotSigns[i]*scaled;
            }
            double result=.5*PrimaryInductance.Selected*((1-Coupling.Selected)*leakage+Coupling.Selected*magnetization*magnetization);
            if(!double.IsFinite(result)||result<0) throw new InvalidOperationException("Shared-field stored energy must remain finite and nonnegative.");
            return result;
        }
        public double[] Flux(IReadOnlyList<double> currents)
        {
            RequireCurrents(currents);
            var flux=new double[currents.Count];
            for(int row=0;row<currents.Count;row++)
            {
                for(int column=0;column<currents.Count;column++) flux[row]+=Inductance(row,column)*currents[column];
                if(!double.IsFinite(flux[row])) throw new InvalidOperationException("Shared-field winding flux linkage exceeds finite support.");
            }
            return flux;
        }
        public double[] PartitionedEnergy(IReadOnlyList<double> currents)
        {
            var flux=Flux(currents);
            return currents.Select((current,index)=>.5*current*flux[index]).ToArray();
        }
        private void RequireCurrents(IReadOnlyList<double> currents)
        {
            if(currents==null||currents.Count!=Windings.Count||currents.Any(i=>!double.IsFinite(i))) throw new ArgumentException("Complete finite independently solved winding-current vector required.");
        }
        public void RequireBranches(IReadOnlyList<InfrastructureBranch> branches)
        {
            for(int i=0;i<Windings.Count;i++)
            {
                var branch=branches.SingleOrDefault(b=>b.Id==Windings[i])??throw new ArgumentException("Mutual field refers to an absent actual winding branch.");
                if(branch.Kind!=InfrastructureBranchKind.Inductance||branch.StorageLaw!=null) throw new ArgumentException("Shared linear field cannot silently combine a nonlinear single-winding storage law.");
                double diagonal=Inductance(i,i);
                if(branch.Value!=diagonal) throw new ArgumentException("Winding self-inductance must equal the diagonal of its independently retained field matrix.");
                if(OriginalWindingResistances.Count!=0)
                {
                    var copper=branches.SingleOrDefault(b=>b.Kind==InfrastructureBranchKind.Resistance&&b.Negative==branch.Positive)??throw new ArgumentException("Original winding-resistance evidence requires its actual distinct oriented series copper branch.");
                    if(copper.Value!=OriginalWindingResistances[i].Selected) throw new ArgumentException("Original winding-resistance evidence and actual series branch cannot disagree.");
                }
            }
        }
    }
}
