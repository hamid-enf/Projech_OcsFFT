using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TransientNodeBalance
    {
        public NetId Net { get; }
        public double? KnownLeavingCurrentAmps { get; }
        public double? SumKnownCurrentMagnitudesAmps { get; }
        public double? RelativeKclResidual { get; }
        public int DeterminedTerminalCount { get; }
        public int UndeterminedTerminalCount { get; }
        public bool IsComplete { get { return UndeterminedTerminalCount==0; } }

        internal TransientNodeBalance(NetId net,TransientBalanceSum current,int unknown)
        {
            Net=net;
            KnownLeavingCurrentAmps=current.Sum;
            SumKnownCurrentMagnitudesAmps=current.SumMagnitudes;
            RelativeKclResidual=unknown==0?current.RelativeResidual:null;
            DeterminedTerminalCount=checked((int)current.Count);
            UndeterminedTerminalCount=unknown;
        }
    }

    /// <summary>Kirchhoff/tellegen observations at one accepted time. This is
    /// not an integrated energy ledger, error estimator, calibration claim or
    /// acceptance gate. No result from this observer feeds back into a solve.</summary>
    public sealed class TransientInstantaneousBalance
    {
        public double PhysicalSeconds { get; }
        public int BranchCount { get; }
        public int UndeterminedCurrentBranchCount { get; }
        public int UnclassifiedBranchCount { get; }
        public IReadOnlyList<TransientNodeBalance> Nodes { get; }
        public double? KnownTotalAbsorbedPowerWatts { get; }
        public double? SumKnownPowerMagnitudesWatts { get; }
        public double? RelativePowerResidual { get; }
        public double? SourceTerminalAbsorbedPowerWatts { get; }
        public double? ResistorAbsorbedPowerWatts { get; }
        public double? DiodeAbsorbedPowerWatts { get; }
        public double? StorageAbsorbedPowerWatts { get; }
        public double? UnclassifiedAbsorbedPowerWatts { get; }
        public double? MaximumRelativeKclResidual { get; }
        public bool AllBranchCurrentsDetermined { get { return UndeterminedCurrentBranchCount==0; } }
        public string Interpretation { get; }="Signed current is A to B; absorbed power is (VA-VB)*I. Source power is terminal power, so internal source losses are not added again. C/L absorbed power is not resistive heat. Known-only sums are incomplete when initial capacitor currents are undetermined. Small instantaneous residuals do not prove time integration accuracy, global energy conservation, model fidelity or hardware calibration.";

        public TransientInstantaneousBalance(IReadOnlyList<TransientBranchState> branches)
        {
            if(branches==null) throw new ArgumentNullException(nameof(branches));
            BranchCount=branches.Count;
            var totals=new TransientBalanceSum();
            var sources=new TransientBalanceSum();
            var resistors=new TransientBalanceSum();
            var diodes=new TransientBalanceSum();
            var storage=new TransientBalanceSum();
            var unknownKinds=new TransientBalanceSum();
            var nodes=new Dictionary<NetId,NodeAccumulator>();
            var owners=new HashSet<ComponentInstanceId>();
            int unknownCurrents=0;
            int unclassified=0;
            bool first=true;
            foreach(var branch in branches)
            {
                if(branch==null||!owners.Add(branch.Owner)) throw new ArgumentException("Balance needs unique nonnull accepted branches.");
                if(first) { PhysicalSeconds=branch.PhysicalSeconds; first=false; }
                else if(branch.PhysicalSeconds!=PhysicalSeconds) throw new ArgumentException("Balance cannot mix different accepted physical times.");
                var a=Node(nodes,branch.TerminalA);
                var b=Node(nodes,branch.TerminalB);
                if(!branch.IsCurrentDetermined)
                {
                    unknownCurrents++;
                    a.Unknown++;
                    b.Unknown++;
                    continue;
                }
                a.Current.Add(branch.CurrentAtoBAmps);
                b.Current.Add(-branch.CurrentAtoBAmps);
                double power=branch.AbsorbedPowerWatts;
                totals.Add(power);
                if(branch.IsDiode) diodes.Add(power);
                else if(branch.IsStorage) storage.Add(power);
                else if(branch.Kind==ElementKind.Resistor) resistors.Add(power);
                else if(branch.Kind==ElementKind.VoltageSource||branch.Kind==ElementKind.CurrentSource) sources.Add(power);
                else { unclassified++; unknownKinds.Add(power); }
            }
            UndeterminedCurrentBranchCount=unknownCurrents;
            UnclassifiedBranchCount=unclassified;
            KnownTotalAbsorbedPowerWatts=totals.Sum;
            SumKnownPowerMagnitudesWatts=totals.SumMagnitudes;
            RelativePowerResidual=unknownCurrents==0?totals.RelativeResidual:null;
            SourceTerminalAbsorbedPowerWatts=sources.Sum;
            ResistorAbsorbedPowerWatts=resistors.Sum;
            DiodeAbsorbedPowerWatts=diodes.Sum;
            StorageAbsorbedPowerWatts=storage.Sum;
            UnclassifiedAbsorbedPowerWatts=unknownKinds.Sum;
            var rows=new List<TransientNodeBalance>();
            double? maximum=null;
            foreach(var pair in nodes)
            {
                var row=new TransientNodeBalance(pair.Key,pair.Value.Current,pair.Value.Unknown);
                rows.Add(row);
                if(row.RelativeKclResidual.HasValue) maximum=Math.Max(maximum??0,row.RelativeKclResidual.Value);
            }
            rows.Sort((a,b)=>string.CompareOrdinal(a.Net.Value,b.Net.Value));
            Nodes=rows.AsReadOnly();
            MaximumRelativeKclResidual=maximum;
        }

        private static NodeAccumulator Node(Dictionary<NetId,NodeAccumulator> nodes,NetId net)
        {
            NodeAccumulator result;
            if(!nodes.TryGetValue(net,out result)) { result=new NodeAccumulator(); nodes.Add(net,result); }
            return result;
        }

        private sealed class NodeAccumulator
        {
            internal readonly TransientBalanceSum Current=new TransientBalanceSum();
            internal int Unknown;
        }
    }
}
