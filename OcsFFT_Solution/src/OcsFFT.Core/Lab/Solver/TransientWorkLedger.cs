using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Persistent accepted-interval quadrature ledger. Each update
    /// returns a separate immutable view; rejected trials, pause time, playback
    /// speed, render frequency and export calls contribute no electrical work.</summary>
    public sealed class TransientWorkLedger
    {
        private readonly TransientBalanceSum _source;
        private readonly TransientBalanceSum _resistor;
        private readonly TransientBalanceSum _diode;
        private readonly TransientBalanceSum _storage;
        private readonly TransientBalanceSum _other;
        private readonly TransientBalanceSum _storedChange;
        private readonly TransientBalanceSum _terminal;
        private readonly TransientBalanceSum _energyResidual;
        private readonly TransientBalanceSum _storageDefect;
        public IntegrationMethod Method { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public long AcceptedIntervalCount { get; }
        public long LawBoundaryIntervalCount { get; }
        public long UnavailableBranchWorkCount { get; }
        public long IntervalsWithUnavailableWork { get; }
        public long UnavailableStorageDefectTermCount { get; }
        public long ChangedBranchRepresentationCount { get; }
        public bool AllQuadratureWorkAvailable { get { return UnavailableBranchWorkCount==0; } }
        public double? KnownSourceTerminalAbsorbedWorkJoules { get { return _source.Sum; } }
        public double? KnownResistorAbsorbedWorkJoules { get { return _resistor.Sum; } }
        public double? KnownDiodeAbsorbedWorkJoules { get { return _diode.Sum; } }
        public double? KnownStorageAbsorbedWorkJoules { get { return _storage.Sum; } }
        public double? KnownOtherAbsorbedWorkJoules { get { return _other.Sum; } }
        public double? StoredEnergyChangeJoules { get { return _storedChange.Sum; } }
        public double? KnownTerminalQuadratureSumJoules { get { return _terminal.Sum; } }
        public double? SumKnownTerminalWorkMagnitudesJoules { get { return _terminal.SumMagnitudes; } }
        public double? RelativeTerminalQuadratureResidual { get { return AllQuadratureWorkAvailable?_terminal.RelativeResidual:null; } }
        public double? KnownEnergyAccountingMagnitudeJoules { get { return _energyResidual.SumMagnitudes; } }
        public double? KnownEnergyAccountingResidualJoules { get { return _energyResidual.Sum; } }
        public double? RelativeEnergyAccountingResidual { get { return AllQuadratureWorkAvailable?_energyResidual.RelativeResidual:null; } }
        public double? KnownStorageQuadratureDefectJoules { get { return _storageDefect.Sum; } }
        public string Interpretation { get; }="Accepted-step endpoint-quadrature ledger, not exact physical energy. Source values are signed terminal absorbed work. Ordinary diode/resistor terms are terminal work. Mixed PIN branches instead separate explicit electrical dissipation into the diode bucket and reversible carrier work into storage; numerical carrier capacitors are excluded. Storage work is not resistive heat. Model energy change is measured from accepted stored states. Energy residual is nonstorage quadrature plus stored-energy change. It includes discretization and endpoint quadrature error and is not automatically physical heating. Initial-state preparation work is not included. Law-boundary intervals mix one-sided states in trapezoidal quadrature. No manufacturer calibration or global accuracy guarantee is implied.";

        internal TransientWorkLedger(TransientWorkLedger previous,TransientStepWork step)
        {
            if(step==null) throw new ArgumentNullException(nameof(step));
            if(previous!=null&&previous.EndSeconds!=step.StartSeconds)
                throw new ArgumentException("An accepted work ledger cannot bridge missing physical intervals.");
            if(previous!=null&&previous.Method!=step.Method)
                throw new ArgumentException("A cumulative work ledger cannot silently change its endpoint quadrature method.");
            Method=step.Method;
            StartSeconds=previous?.StartSeconds??step.StartSeconds;
            EndSeconds=step.EndSeconds;
            AcceptedIntervalCount=checked((previous?.AcceptedIntervalCount??0)+1);
            LawBoundaryIntervalCount=checked((previous?.LawBoundaryIntervalCount??0)+(step.StartsAtAcceptedLawBoundary?1:0));
            UnavailableBranchWorkCount=checked((previous?.UnavailableBranchWorkCount??0)+step.UnavailableWorkBranchCount);
            IntervalsWithUnavailableWork=checked((previous?.IntervalsWithUnavailableWork??0)+(step.AllQuadratureWorkAvailable?0:1));
            UnavailableStorageDefectTermCount=checked((previous?.UnavailableStorageDefectTermCount??0)+step.UnavailableStorageDefectBranchCount);
            ChangedBranchRepresentationCount=checked((previous?.ChangedBranchRepresentationCount??0)+step.ChangedBranchRepresentationCount);
            _source=Copy(previous?._source);
            _resistor=Copy(previous?._resistor);
            _diode=Copy(previous?._diode);
            _storage=Copy(previous?._storage);
            _other=Copy(previous?._other);
            _storedChange=Copy(previous?._storedChange);
            _terminal=Copy(previous?._terminal);
            _energyResidual=Copy(previous?._energyResidual);
            _storageDefect=Copy(previous?._storageDefect);
            // Add individual finite branch terms, not rounded per-step totals.
            // This also retains relative closure when aggregate sums overflow.
            foreach(var branch in step.Branches)
            {
                _storedChange.Add(branch.StoredEnergyChangeJoules);
                if(branch.IsStorage) _energyResidual.Add(branch.StoredEnergyChangeJoules);
                if(!branch.AbsorbedWorkJoules.HasValue) continue;
                double work=branch.AbsorbedWorkJoules.Value;
                _terminal.Add(work);
                if(branch.IsStorage)
                {
                    double dissipative=branch.StorageDissipationWorkJoules??0;
                    _storage.Add(work-dissipative);
                    if(branch.StorageDissipationWorkJoules.HasValue)
                    { _diode.Add(dissipative); _energyResidual.Add(dissipative); }
                    if(branch.StorageQuadratureDefectJoules.HasValue) _storageDefect.Add(branch.StorageQuadratureDefectJoules.Value);
                }
                else
                {
                    _energyResidual.Add(work);
                    if(branch.IsDiode) _diode.Add(work);
                    else if(branch.Kind==ElementKind.Resistor) _resistor.Add(work);
                    else if(branch.Kind==ElementKind.VoltageSource||branch.Kind==ElementKind.CurrentSource) _source.Add(work);
                    else _other.Add(work);
                }
            }
        }

        private static TransientBalanceSum Copy(TransientBalanceSum source)
        { return source==null?new TransientBalanceSum():new TransientBalanceSum(source); }
    }
}
