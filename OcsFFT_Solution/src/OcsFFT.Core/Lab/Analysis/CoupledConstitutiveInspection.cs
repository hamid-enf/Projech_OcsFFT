using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class CoupledConstitutiveInspection
    {
        private sealed class Residual
        {
            public string Unit { get; }
            public double MaximumAbsolute { get; private set; }
            public double AtSeconds { get; private set; }
            public Residual(string unit) {Unit=unit;}
            public void Observe(double value,double seconds)
            {
                if(!double.IsFinite(value)) throw new ArgumentException("Nonfinite accepted constitutive inspection value.");
                if(Math.Abs(value)>MaximumAbsolute) {MaximumAbsolute=Math.Abs(value);AtSeconds=seconds;}
            }
        }
        public static string Describe(CoupledFamilyResult run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var residuals=new Dictionary<string,Residual>(StringComparer.Ordinal);
            var constraints=new List<string>();
            void Observe(string key,string unit,double value,double seconds)
            {
                if(!residuals.TryGetValue(key,out var residual)) residuals.Add(key,residual=new Residual(unit));
                if(residual.Unit!=unit) throw new ArgumentException("Constitutive witness unit changed within a retained channel.");
                residual.Observe(value,seconds);
            }
            string explanation;
            if(run.Relay!=null)
            {
                var m=run.Relay.Model;
                var samples=run.Relay.Samples;
                double c=m.InductanceNumerator,mass=m.Value("mass"),spring=m.Value("spring"),predictedDefect=0;
                foreach(var s in samples)
                {
                    double gap=m.Value("restGap")-s.PositionMetres,area=m.Value("coreArea"),mu0=4e-7*Math.PI;
                    double density=s.FluxLinkage/(m.Value("turns")*area);
                    double gapEnergy=density*density*area*gap/(2*mu0);
                    double coreEnergy=density*density*area*m.Value("corePath")/(2*mu0*m.Value("relativePermeability"));
                    double forceFromCurrent=.5*s.CoilAmps*s.CoilAmps*c/Math.Pow(m.EffectiveGap(s.PositionMetres),2);
                    double ampereTurns=density/mu0*(gap+m.Value("corePath")/m.Value("relativePermeability"));
                    Observe("core+gap energy minus actual linkage energy","J",gapEnergy+coreEnergy-s.MagneticJoules,s.Seconds);
                    Observe("Ampere law core+gap minus actual N*i","A.turn",ampereTurns-m.Value("turns")*s.CoilAmps,s.Seconds);
                    Observe("current-coenergy force minus flux-energy force","N",forceFromCurrent-s.MagneticForceNewtons,s.Seconds);
                    Observe("coil copper i²R minus retained heat","W",s.CoilAmps*s.CoilAmps*m.CoilOhms-s.CoilCopperWatts,s.Seconds);
                    Observe("separate contact source/load power balance","W",s.Contacts.PowerResidualWatts,s.Seconds);
                }
                for(int index=1;index<samples.Count;index++)
                {
                    var a=samples[index-1];
                    var b=samples[index];
                    double dt=b.Seconds-a.Seconds,dx=b.PositionMetres-a.PositionMetres,dlambda=b.FluxLinkage-a.FluxLinkage;
                    double currentTerm=b.InductanceHenries*(b.CoilAmps-a.CoilAmps)/dt;
                    double motionalTerm=a.CoilAmps*(b.InductanceHenries-a.InductanceHenries)/dt;
                    Observe("discrete product law Lnew*di + iold*dL minus dlambda","V",currentTerm+motionalTerm-dlambda/dt,b.Seconds);
                    Observe("actual coil voltage minus R*i and full linkage derivative","V",b.CoilVolts-m.CoilOhms*b.CoilAmps-dlambda/dt,b.Seconds);
                    double oldForce=.5*a.FluxLinkage*a.FluxLinkage/c;
                    double lambdaDefect=.5*dlambda*dlambda/b.InductanceHenries;
                    double releasedField=oldForce*dx;
                    double magneticTerminalWork=b.CoilAmps*dlambda;
                    Observe("field interval split: flux BE defect + position release","J",magneticTerminalWork-(b.MagneticJoules-a.MagneticJoules)-lambdaDefect-releasedField,b.Seconds);
                    double freeVelocity=dx/dt;
                    double kineticDefect=.5*mass*Math.Pow(freeVelocity-a.VelocityMetresPerSecond,2);
                    double springDefect=.5*spring*dx*dx;
                    double couplingDefect=(oldForce-b.MagneticForceNewtons)*dx;
                    double constrainedEndpointWork=-b.FreeMotionResidualNewtons*dx;
                    predictedDefect+=lambdaDefect+kineticDefect+springDefect+couplingDefect+constrainedEndpointWork;
                    Observe("independent discrete field/mass/spring/constraint defect identity","J",predictedDefect-b.CumulativeNumericalDefectJoules,b.Seconds);
                    if(!b.AtHardStop) Observe("free mass-spring-damper force residual","N",b.FreeMotionResidualNewtons,b.Seconds);
                    else if(b.PositionMetres==0&&b.FreeMotionResidualNewtons< -1e-10||b.PositionMetres==m.Value("travel")&&b.FreeMotionResidualNewtons>1e-10)
                        constraints.Add("Unilateral stop reaction sign inconsistent at t="+N(b.Seconds));
                    if(b.AtHardStop&&b.VelocityMetresPerSecond!=0) constraints.Add("Inelastic accepted stop retains nonzero velocity at t="+N(b.Seconds));
                }
                explanation="Relay field witnesses independently integrate uniform core/gap energy and Ampere law. Discrete linkage product law includes both current-change and motional-inductance voltage. The full numerical defect is decomposed into flux BE, kinetic BE, spring BE, variable-linkage coupling and constrained endpoint-work terms; signed algorithmic terms are not relabeled as physical loss. Impact velocity is the endpoint-projection velocity, not exact collision localization.";
            }
            else if(run.Thyristor!=null)
            {
                var m=run.Thyristor.Model;
                var f=run.Thyristor.Fixture;
                var samples=run.Thyristor.Samples;
                for(int index=1;index<samples.Count;index++)
                {
                    var a=samples[index-1];
                    var b=samples[index];
                    double dt=b.Seconds-a.Seconds,source=f.Drive(b.Seconds),capCurrent=f.SnubberFarads*(b.CapacitorVolts-a.CapacitorVolts)/dt;
                    double device=m.MainCurrent(b.TerminalVolts,b.Mode,b.ConductionDirection);
                    Observe("actual retained mode/current constitutive law","A",device-b.MainAmps,b.Seconds);
                    Observe("main source/load/device voltage KVL","V",source-b.SourceAmps*(f.SourceOhms+f.LoadOhms)-b.TerminalVolts,b.Seconds);
                    Observe("actual main node KCL including capacitor history","A",b.SourceAmps-b.MainAmps-capCurrent,b.Seconds);
                    Observe("series snubber R actual voltage/current law","V",b.TerminalVolts-b.CapacitorVolts-f.SnubberOhms*b.SnubberAmps,b.Seconds);
                    Observe("series snubber R actual heat","W",b.SnubberAmps*b.SnubberAmps*f.SnubberOhms-b.SnubberResistorWatts,b.Seconds);
                    double capWork=dt*b.CapacitorVolts*capCurrent;
                    Observe("capacitor BE terminal work minus state delta and defect","J",capWork-(b.CapacitorJoules-a.CapacitorJoules)-b.CapacitorNumericalDefectJoules,b.Seconds);
                    double gateDeviceVoltage=b.GateSourceVolts-b.GateAmps*f.GateSourceOhms;
                    Observe("gate terminal work minus junction/device bookkeeping","W",gateDeviceVoltage*b.GateAmps-b.GateDeviceWatts,b.Seconds);
                    if(m.Family==Domain.ThyristorFamily.Diac&&b.GateAmps!=0) constraints.Add("Two-terminal DIAC has a spurious gate current at t="+N(b.Seconds));
                    if(m.Family==Domain.ThyristorFamily.Scr&&b.ConductionDirection!=1) constraints.Add("SCR was treated as bilateral at t="+N(b.Seconds));
                    if(b.Mode==Domain.ThyristorMode.Recovering&&b.RecoveryRemainingSeconds<0) constraints.Add("Negative recovery interval at t="+N(b.Seconds));
                }
                explanation="Thyristor inspection independently reconstructs actual main/gate terminal equations and capacitor history. Mode thresholds remain phenomenological accepted-endpoint decisions; a small KCL/energy residual does not establish accurate latching or commutation time. No reverse-recovery storage energy is inferred from the re-arm timer.";
            }
            else if(run.Optocoupler!=null)
            {
                var m=run.Optocoupler.Model;
                var f=run.Optocoupler.Fixture;
                var samples=run.Optocoupler.Samples;
                for(int index=1;index<samples.Count;index++)
                {
                    var a=samples[index-1];
                    var b=samples[index];
                    double dt=b.Seconds-a.Seconds,injection=m.ChargeInjectionAmps(b.LedAmps),lifetime=m.Lifetime(b.CollectorVolts);
                    Observe("photo-base charge implicit state law","C",b.BaseChargeCoulombs-a.BaseChargeCoulombs-dt*(injection-b.BaseChargeCoulombs/lifetime),b.Seconds);
                    Observe("charge-controlled collector terminal law","A",m.CollectorCurrent(b.CollectorVolts,b.BaseChargeCoulombs)-b.CollectorAmps,b.Seconds);
                    double capacitor=f.CollectorFarads*(b.CollectorVolts-a.CollectorVolts)/dt;
                    Observe("collector pull-up/load/C/phototransistor KCL","A",b.PullupAmps-b.CollectorVolts/f.CollectorLoadOhms-b.CollectorAmps-capacitor,b.Seconds);
                    double capWork=dt*b.CollectorVolts*capacitor;
                    Observe("collector capacitor work/state/method-defect identity","J",capWork-(b.CollectorCapacitorJoules-a.CollectorCapacitorJoules)-b.CollectorCapacitorDefectJoules,b.Seconds);
                    Observe("internal emitted minus received and escaping radiation","W",b.InternalEmittedRadiantWatts-b.InternalReceivedRadiantWatts-b.EscapingRadiantWatts,b.Seconds);
                    Observe("explicit package algebraic power partition","W",b.LedVolts*b.LedAmps+b.CollectorVolts*b.CollectorAmps-b.LedAlgebraicHeatWatts-b.ReceiverAlgebraicHeatWatts-b.EscapingRadiantWatts,b.Seconds);
                    if(b.BaseChargeCoulombs<0||b.LedAmps<0||b.CollectorAmps<0) constraints.Add("Negative unidirectional carrier/current state at t="+N(b.Seconds));
                }
                explanation="The two electrical domains are reconstructed independently; optical transfer is not a conductive wire. The last power identity is explicitly algebraic: photo-base macro charge has no calibrated thermodynamic storage energy. A small residual therefore does not prove transient package calorimetry, CTR-bin accuracy or certified optical isolation.";
            }
            else
            {
                var m=run.Fuse.Model;
                var f=run.Fuse.Fixture;
                var samples=run.Fuse.Samples;
                for(int index=1;index<samples.Count;index++)
                {
                    var a=samples[index-1];
                    var b=samples[index];
                    double dt=b.Seconds-a.Seconds,source=f.Drive((a.Seconds+b.Seconds)*.5),external=f.SourceOhms+f.LoadOhms;
                    Observe("enthalpy-to-temperature phase law","K",m.Kelvin(b.EnthalpyJoules)-b.Kelvin,b.Seconds);
                    Observe("sensible/latent melt fraction law","1",m.MeltFraction(b.EnthalpyJoules)-b.MeltFraction,b.Seconds);
                    Observe("pre-opening interval R(T) law","ohm",m.Resistance(b.EnthalpyJoules,a.Opened)-b.IntervalResistanceOhms,b.Seconds);
                    Observe("post-opening next-state R law","ohm",m.Resistance(b.EnthalpyJoules,b.Opened)-b.NextStateResistanceOhms,b.Seconds);
                    Observe("interval actual source/fuse/load current law","A",source/(external+b.IntervalResistanceOhms)-b.IntervalAmps,b.Seconds);
                    Observe("separate post-opening source/fuse/load current law","A",source/(external+b.NextStateResistanceOhms)-b.NextStateAmps,b.Seconds);
                    Observe("accepted enthalpy/Joule/cooling interval identity","J",b.EnthalpyJoules-a.EnthalpyJoules-dt*(b.IntervalFuseWatts-b.IntervalCoolingWatts),b.Seconds);
                    Observe("measured I²t accumulation law","A2.s",b.CumulativeCurrentSquaredSeconds-a.CumulativeCurrentSquaredSeconds-dt*b.IntervalAmps*b.IntervalAmps,b.Seconds);
                    if(a.Opened&&!b.Opened) constraints.Add("Cooled fuse incorrectly reclosed at t="+N(b.Seconds));
                    if(b.OpenedThisStep!=(!a.Opened&&b.Opened)) constraints.Add("Opening receipt inconsistent with irreversible state at t="+N(b.Seconds));
                }
                explanation="Fuse inspection distinguishes actual pre-opening interval conduction from the separate next-state open leakage. It verifies sensible/latent state and irreversible memory without inventing arc energy or using measured trajectory I²t as a manufacturer rating. Opening remains accepted-endpoint detected, not a certified clearing-time prediction.";
            }
            var text=new StringBuilder("INDEPENDENT ACCEPTED CONSTITUTIVE / METHOD IDENTITIES\n");
            text.AppendLine(explanation);
            foreach(var pair in residuals)
                text.Append(pair.Key).Append(": maximum absolute residual ").Append(N(pair.Value.MaximumAbsolute)).Append(' ').Append(pair.Value.Unit)
                    .Append(" at accepted t=").Append(N(pair.Value.AtSeconds)).AppendLine(" s");
            text.Append("Explicit state-constraint inconsistencies found: ").Append(constraints.Count).AppendLine();
            foreach(var constraint in constraints.Take(40)) text.AppendLine(constraint);
            if(constraints.Count>40) text.AppendLine("Further state-constraint messages omitted from this preview.");
            text.AppendLine("No global tolerance pass or convergence certificate is assigned. Residuals have different physical units and must not be summed into a fictitious dimensionless accuracy score. These are inspections of the implemented macro and numerical method, not manufacturer validation.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
