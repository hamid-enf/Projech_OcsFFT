using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One immutable accepted physical state for animation/readout.
    /// Current is positive from terminal A to terminal B; absorbed power is V*I.
    /// Rendering may map magnitude to visual speed, but cannot advance this time.
    /// Signed current is not electron velocity or propagation speed in a cable.</summary>
    public sealed class TransientBranchState
    {
        public ComponentInstanceId Owner { get; }
        public NetId TerminalA { get; }
        public NetId TerminalB { get; }
        public double PhysicalSeconds { get; }
        public double VoltageAminusB { get; }
        public double CurrentAtoBAmps { get; }
        public double AbsorbedPowerWatts { get; }
        public double StoredEnergyJoules { get; }
        public bool IsStorage { get; }
        public double? StorageDissipationWatts { get; }
        public bool IsDiode { get; }
        public bool IsCurrentDetermined { get; }
        public ElementKind? Kind { get; }
        internal TransientBranchState(ComponentInstanceId owner,NetId a,NetId b,double time,double voltage,double current,double energy,bool storage,bool diode=false,bool currentDetermined=true,ElementKind? kind=null,double? storageDissipationWatts=null)
        {
            if(!double.IsFinite(time)||!double.IsFinite(voltage)||!double.IsFinite(current)||!double.IsFinite(energy)||energy<0||!double.IsFinite(voltage*current))
                throw new ArgumentException("Nonfinite accepted branch observable refused before state commit.");
            if(kind.HasValue&&!Enum.IsDefined(typeof(ElementKind),kind.Value)) throw new ArgumentException("Invalid accepted branch element kind.");
            if(storageDissipationWatts.HasValue&&(!storage||!double.IsFinite(storageDissipationWatts.Value)||storageDissipationWatts.Value<0))
                throw new ArgumentException("Mixed storage/dissipation state needs nonnegative finite physical electrical dissipation.");
            StorageDissipationWatts=storageDissipationWatts;
            Kind=kind;
            Owner=owner; TerminalA=a; TerminalB=b; PhysicalSeconds=time; VoltageAminusB=voltage;
            CurrentAtoBAmps=current; AbsorbedPowerWatts=voltage*current; StoredEnergyJoules=energy; IsStorage=storage; IsDiode=diode; IsCurrentDetermined=currentDetermined;
        }
    }
}
