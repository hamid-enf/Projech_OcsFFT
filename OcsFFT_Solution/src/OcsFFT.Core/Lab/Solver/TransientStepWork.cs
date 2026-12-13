using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One branch's endpoint-quadrature observation. Nullable work is
    /// unavailable, not a measured zero. Stored-energy change is the difference
    /// of the model's accepted states, independent of the power quadrature.</summary>
    public sealed class TransientBranchWork
    {
        public ComponentInstanceId Owner { get; }
        public ElementKind? Kind { get; }
        public bool IsDiode { get; }
        public bool IsStorage { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double? StartAbsorbedPowerWatts { get; }
        public double? EndAbsorbedPowerWatts { get; }
        public bool BranchRepresentationChanged { get; }
        public double? AbsorbedWorkJoules { get; }
        public double StoredEnergyChangeJoules { get; }
        public double? StorageQuadratureDefectJoules { get; }
        public double? StorageDissipationWorkJoules { get; }
        public string Availability { get; }

        internal TransientBranchWork(TransientBranchState before,TransientBranchState after,IntegrationMethod method,double start,double end)
        {
            if(before==null&&after==null) throw new ArgumentException("A work row needs at least one endpoint branch.");
            var identity=after??before;
            Owner=identity.Owner;
            Kind=identity.Kind;
            IsDiode=identity.IsDiode;
            IsStorage=(before?.IsStorage??false)||(after?.IsStorage??false);
            StartSeconds=start;
            EndSeconds=end;
            if(EndSeconds<=StartSeconds||!double.IsFinite(EndSeconds-StartSeconds))
                throw new ArgumentException("Step work needs increasing finite accepted physical times.");
            StartAbsorbedPowerWatts=before!=null&&before.IsCurrentDetermined?before.AbsorbedPowerWatts:(double?)null;
            EndAbsorbedPowerWatts=after!=null&&after.IsCurrentDetermined?after.AbsorbedPowerWatts:(double?)null;
            StoredEnergyChangeJoules=(after?.StoredEnergyJoules??0)-(before?.StoredEnergyJoules??0);
            BranchRepresentationChanged=before==null||after==null||before.Owner!=after.Owner
                ||before.TerminalA!=after.TerminalA||before.TerminalB!=after.TerminalB
                ||before.Kind!=after.Kind||before.IsStorage!=after.IsStorage||before.IsDiode!=after.IsDiode;
            if(BranchRepresentationChanged)
            {
                Availability="Branch appeared, disappeared or changed representation (including regulator CV/CC/OFF). Endpoint work is withheld; no zero-work switching assumption is made.";
                return;
            }
            if(!after.IsCurrentDetermined||(method==IntegrationMethod.Trapezoidal&&!before.IsCurrentDetermined))
            {
                Availability="Endpoint current is undetermined; no quadrature work is asserted.";
                return;
            }
            double power=method==IntegrationMethod.BackwardEuler?after.AbsorbedPowerWatts
                :before.AbsorbedPowerWatts*.5+after.AbsorbedPowerWatts*.5;
            double work=power*(EndSeconds-StartSeconds);
            if(!double.IsFinite(work))
            {
                Availability="Finite accepted endpoint powers have an unrepresentable quadrature work product.";
                return;
            }
            AbsorbedWorkJoules=work;
            if(after.StorageDissipationWatts.HasValue)
            {
                if(method==IntegrationMethod.Trapezoidal&&!before.StorageDissipationWatts.HasValue)
                { Availability="Mixed dissipative storage has no matching initial dissipation; defect withheld."; return; }
                double dissipativePower=method==IntegrationMethod.BackwardEuler?after.StorageDissipationWatts.Value
                    :.5*(after.StorageDissipationWatts.Value+before.StorageDissipationWatts.Value);
                double dissipation=dissipativePower*(end-start);
                if(!double.IsFinite(dissipation)) { Availability="Mixed-storage dissipation quadrature overflow; defect withheld."; return; }
                StorageDissipationWorkJoules=dissipation;
            }
            double defect=work-(StorageDissipationWorkJoules??0)-StoredEnergyChangeJoules;
            if(IsStorage&&double.IsFinite(defect)) StorageQuadratureDefectJoules=defect;
            Availability="Available endpoint quadrature, not a continuously resolved integral or energy-conservation proof.";
        }
    }

    /// <summary>Scientific diagnostic for one accepted integration interval.
    /// BE uses right-endpoint terminal power; trapezoidal mode uses the mean of
    /// endpoint powers. Neither reconstructs generator law within the interval.
    /// A law change on the left boundary makes old/new endpoint mixing especially
    /// important to disclose. This observer never feeds back into the solve.</summary>
    public sealed class TransientStepWork
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double DurationSeconds { get { return EndSeconds-StartSeconds; } }
        public IntegrationMethod Method { get; }
        public bool StartsAtAcceptedLawBoundary { get; }
        public IReadOnlyList<TransientBranchWork> Branches { get; }
        public int UnavailableWorkBranchCount { get; }
        public int UnavailableStorageDefectBranchCount { get; }
        public int ChangedBranchRepresentationCount { get; }
        public bool AllQuadratureWorkAvailable { get { return UnavailableWorkBranchCount==0; } }
        public double? KnownSourceTerminalAbsorbedWorkJoules { get; }
        public double? KnownResistorAbsorbedWorkJoules { get; }
        public double? KnownDiodeAbsorbedWorkJoules { get; }
        public double? KnownStorageAbsorbedWorkJoules { get; }
        public double? KnownOtherAbsorbedWorkJoules { get; }
        public double? StoredEnergyChangeJoules { get; }
        public double? KnownTerminalQuadratureSumJoules { get; }
        public double? KnownTerminalQuadratureMagnitudeJoules { get; }
        public double? RelativeTerminalQuadratureResidual { get; }
        public double? KnownStorageQuadratureDefectJoules { get; }
        public double? KnownEnergyAccountingResidualJoules { get; }
        public double? RelativeEnergyAccountingResidual { get; }
        public double? KnownEnergyAccountingMagnitudeJoules { get; }
        public string Interpretation { get; }="Source work is signed terminal absorption, not internal ideal-source work. Mixed PIN storage separates explicit electrical dissipation from reversible carrier work; its diode bucket is dissipative work, not the whole terminal work. Storage work is not heat. Energy accounting combines nonstorage terminal quadrature with accepted model stored-energy change. Its residual includes quadrature/discretization/model effects; it is not automatically physical loss, calibrated accuracy, a tolerance guarantee or a global conservation certificate. Known-only sums remain incomplete when any branch work is unavailable. This report describes only the most recent accepted interval, not total session energy.";

        public TransientStepWork(IReadOnlyList<TransientBranchState> before,IReadOnlyList<TransientBranchState> after,
            IntegrationMethod method,bool startsAtAcceptedLawBoundary=false)
        {
            if(before==null||after==null||before.Count==0||after.Count==0)
                throw new ArgumentException("Step work requires two nonempty accepted branch snapshots.");
            if(method!=IntegrationMethod.BackwardEuler&&method!=IntegrationMethod.Trapezoidal)
                throw new ArgumentException("Unsupported endpoint quadrature method.");
            Method=method;
            StartsAtAcceptedLawBoundary=startsAtAcceptedLawBoundary;
            if(before[0]==null||after[0]==null) throw new ArgumentException("Accepted branch snapshots cannot contain null entries.");
            StartSeconds=before[0].PhysicalSeconds;
            EndSeconds=after[0].PhysicalSeconds;
            var lookup=new Dictionary<ComponentInstanceId,TransientBranchState>();
            foreach(var branch in before)
            {
                if(branch==null||branch.PhysicalSeconds!=StartSeconds||!lookup.TryAdd(branch.Owner,branch))
                    throw new ArgumentException("The initial branch snapshot is not a unique accepted time slice.");
            }
            var terminal=new TransientBalanceSum();
            var source=new TransientBalanceSum();
            var resistor=new TransientBalanceSum();
            var diode=new TransientBalanceSum();
            var storage=new TransientBalanceSum();
            var other=new TransientBalanceSum();
            var energy=new TransientBalanceSum();
            var energyResidual=new TransientBalanceSum();
            var storageDefect=new TransientBalanceSum();
            var rows=new List<TransientBranchWork>(after.Count);
            int unavailable=0;
            int unavailableDefects=0;
            int changedRepresentations=0;
            var final=new Dictionary<ComponentInstanceId,TransientBranchState>();
            var owners=new HashSet<ComponentInstanceId>(lookup.Keys);
            foreach(var branch in after)
            {
                if(branch==null||branch.PhysicalSeconds!=EndSeconds||!final.TryAdd(branch.Owner,branch))
                    throw new ArgumentException("The final branch snapshot is not a unique accepted time slice.");
                owners.Add(branch.Owner);
            }
            foreach(var owner in owners)
            {
                TransientBranchState previous,current;
                lookup.TryGetValue(owner,out previous);
                final.TryGetValue(owner,out current);
                var row=new TransientBranchWork(previous,current,method,StartSeconds,EndSeconds);
                rows.Add(row);
                if(row.BranchRepresentationChanged) changedRepresentations++;
                if(row.IsStorage&&!row.StorageQuadratureDefectJoules.HasValue) unavailableDefects++;
                energy.Add(row.StoredEnergyChangeJoules);
                if(row.IsStorage) energyResidual.Add(row.StoredEnergyChangeJoules);
                if(!row.AbsorbedWorkJoules.HasValue) { unavailable++; continue; }
                double work=row.AbsorbedWorkJoules.Value;
                terminal.Add(work);
                if(row.IsStorage)
                {
                    double dissipative=row.StorageDissipationWorkJoules??0;
                    storage.Add(work-dissipative);
                    if(row.StorageDissipationWorkJoules.HasValue)
                    { diode.Add(dissipative); energyResidual.Add(dissipative); }
                    if(row.StorageQuadratureDefectJoules.HasValue) storageDefect.Add(row.StorageQuadratureDefectJoules.Value);
                }
                else
                {
                    energyResidual.Add(work);
                    if(row.IsDiode) diode.Add(work);
                    else if(row.Kind==ElementKind.Resistor) resistor.Add(work);
                    else if(row.Kind==ElementKind.VoltageSource||row.Kind==ElementKind.CurrentSource) source.Add(work);
                    else other.Add(work);
                }
            }
            Branches=rows.AsReadOnly();
            UnavailableWorkBranchCount=unavailable;
            UnavailableStorageDefectBranchCount=unavailableDefects;
            ChangedBranchRepresentationCount=changedRepresentations;
            KnownSourceTerminalAbsorbedWorkJoules=source.Sum;
            KnownResistorAbsorbedWorkJoules=resistor.Sum;
            KnownDiodeAbsorbedWorkJoules=diode.Sum;
            KnownStorageAbsorbedWorkJoules=storage.Sum;
            KnownOtherAbsorbedWorkJoules=other.Sum;
            StoredEnergyChangeJoules=energy.Sum;
            KnownTerminalQuadratureSumJoules=terminal.Sum;
            KnownTerminalQuadratureMagnitudeJoules=terminal.SumMagnitudes;
            RelativeTerminalQuadratureResidual=unavailable==0?terminal.RelativeResidual:null;
            KnownStorageQuadratureDefectJoules=storageDefect.Sum;
            KnownEnergyAccountingResidualJoules=energyResidual.Sum;
            RelativeEnergyAccountingResidual=unavailable==0?energyResidual.RelativeResidual:null;
            KnownEnergyAccountingMagnitudeJoules=energyResidual.SumMagnitudes;
        }
    }
}
