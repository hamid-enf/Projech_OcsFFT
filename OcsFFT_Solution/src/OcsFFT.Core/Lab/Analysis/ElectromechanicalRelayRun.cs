using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayFixtureSettings
    {
        public double CoilVolts { get; }
        public double CoilSourceOhms { get; }
        public double ContactVolts { get; }
        public double ContactSourceOhms { get; }
        public double NormallyOpenLoadOhms { get; }
        public double NormallyClosedLoadOhms { get; }
        public double TurnOnSeconds { get; }
        public double TurnOffSeconds { get; }
        public RelayFixtureSettings(double coilVolts,double coilSourceOhms,double contactVolts,double contactSourceOhms,double noLoad,double ncLoad,double turnOn,double turnOff)
        {
            foreach(double voltage in new[] {coilVolts,contactVolts}) if(!double.IsFinite(voltage)||Math.Abs(voltage)>1000) throw new ArgumentException("Bounded explicit relay fixture voltages required.");
            foreach(double ohms in new[] {coilSourceOhms,contactSourceOhms,noLoad,ncLoad}) if(!double.IsFinite(ohms)||ohms<.001||ohms>1e12) throw new ArgumentException("Positive finite explicit relay source/load resistances required.");
            if(!double.IsFinite(turnOn)||!double.IsFinite(turnOff)||turnOn<0||turnOff<=turnOn||turnOff>10) throw new ArgumentException("Ordered bounded relay coil pulse edges required.");
            CoupledTimeGrid.RequirePulse(turnOn,turnOff);
            CoilVolts=coilVolts;
            CoilSourceOhms=coilSourceOhms;
            ContactVolts=contactVolts;
            ContactSourceOhms=contactSourceOhms;
            NormallyOpenLoadOhms=noLoad;
            NormallyClosedLoadOhms=ncLoad;
            TurnOnSeconds=turnOn;
            TurnOffSeconds=turnOff;
        }
        public double CoilDrive(double seconds) => seconds>=TurnOnSeconds&&seconds<TurnOffSeconds?CoilVolts:0;
        public static RelayFixtureSettings Educational() => new RelayFixtureSettings(12,10,5,1,100,100,.005,.06);
    }
    public sealed class RelayContactPoint
    {
        public double CommonVolts { get; }
        public double NormallyOpenVolts { get; }
        public double NormallyClosedVolts { get; }
        public double NormallyOpenAmps { get; }
        public double NormallyClosedAmps { get; }
        public double ContactWatts { get; }
        public double LoadWatts { get; }
        public double SourceResistorWatts { get; }
        public double SourceWatts { get; }
        public double PowerResidualWatts => SourceWatts-ContactWatts-LoadWatts-SourceResistorWatts;
        public bool WithinContactCurrentBoundary { get; }
        public RelayContactPoint(RelayConstruction model,RelayFixtureSettings fixture,bool operated)
        {
            double no=operated?model.Value("closedOhms"):model.Value("openOhms"),nc=operated?model.Value("openOhms"):model.Value("closedOhms");
            double conductance=1/(no+fixture.NormallyOpenLoadOhms)+1/(nc+fixture.NormallyClosedLoadOhms);
            CommonVolts=fixture.ContactVolts/(1+fixture.ContactSourceOhms*conductance);
            NormallyOpenAmps=CommonVolts/(no+fixture.NormallyOpenLoadOhms);
            NormallyClosedAmps=CommonVolts/(nc+fixture.NormallyClosedLoadOhms);
            NormallyOpenVolts=NormallyOpenAmps*fixture.NormallyOpenLoadOhms;
            NormallyClosedVolts=NormallyClosedAmps*fixture.NormallyClosedLoadOhms;
            ContactWatts=NormallyOpenAmps*NormallyOpenAmps*no+NormallyClosedAmps*NormallyClosedAmps*nc;
            LoadWatts=NormallyOpenAmps*NormallyOpenVolts+NormallyClosedAmps*NormallyClosedVolts;
            double total=NormallyOpenAmps+NormallyClosedAmps;
            SourceResistorWatts=total*total*fixture.ContactSourceOhms;
            SourceWatts=fixture.ContactVolts*total;
            WithinContactCurrentBoundary=Math.Max(Math.Abs(NormallyOpenAmps),Math.Abs(NormallyClosedAmps))<=model.Value("maximumContactAmps");
            if(Math.Abs(PowerResidualWatts)>1e-12+1e-8*Math.Abs(SourceWatts)) throw new InvalidOperationException("Relay independent contact-circuit power balance failed.");
        }
    }
    public sealed class ElectromechanicalRelaySample
    {
        public double Seconds { get; internal set; }
        public double PositionMetres { get; internal set; }
        public double VelocityMetresPerSecond { get; internal set; }
        public double FluxLinkage { get; internal set; }
        public double CoilAmps { get; internal set; }
        public double CoilVolts { get; internal set; }
        public double InductanceHenries { get; internal set; }
        public double CoreTesla { get; internal set; }
        public double MagneticForceNewtons { get; internal set; }
        public double MagneticJoules { get; internal set; }
        public double MechanicalJoules { get; internal set; }
        public double CoilCopperWatts { get; internal set; }
        public double CoilSourceResistorWatts { get; internal set; }
        public double DampingWatts { get; internal set; }
        public double ImpactLossJoules { get; internal set; }
        public double CumulativeNumericalDefectJoules { get; internal set; }
        public double FluxEquationResidualVolts { get; internal set; }
        public double FreeMotionResidualNewtons { get; internal set; }
        public bool AtHardStop { get; internal set; }
        public bool NormallyOpenClosed { get; internal set; }
        public bool ContactChanged { get; internal set; }
        public RelayContactPoint Contacts { get; internal set; }
    }
    public sealed class ElectromechanicalRelayRun
    {
        public RelayConstruction Model { get; }
        public RelayFixtureSettings Fixture { get; }
        public double MaximumStep { get; }
        public IReadOnlyList<ElectromechanicalRelaySample> Samples { get; }
        private ElectromechanicalRelayRun(RelayConstruction model,RelayFixtureSettings fixture,double step,List<ElectromechanicalRelaySample> samples)
        {
            Model=model;
            Fixture=fixture;
            MaximumStep=step;
            Samples=samples.AsReadOnly();
        }
        public static ElectromechanicalRelayRun Solve(RelayConstruction model,RelayFixtureSettings fixture,double step,double duration,CancellationToken cancellation=default(CancellationToken))
        {
            if(model==null||fixture==null||!double.IsFinite(step)||!double.IsFinite(duration)||step<=0||duration<=0||duration>10)
                throw new ArgumentException("Bounded relay construction/fixture and at most 16000 nominal implicit intervals required.");
            CoupledTimeGrid.RequireRun(step,duration,16000);
            double time=0,x=0,velocity=0,linkage=0,defect=0;
            bool operated=false;
            var initial=Make(model,fixture,0,0,0,0,false);
            var samples=new List<ElectromechanicalRelaySample> {initial};
            int count=0;
            while(time<duration)
            {
                cancellation.ThrowIfCancellationRequested();
                if(++count>16003) throw new InvalidOperationException("Relay accepted interval budget exhausted.");
                double next=CoupledTimeGrid.Next(time,duration,step,fixture.TurnOnSeconds,fixture.TurnOffSeconds);
                double dt=next-time,emf=fixture.CoilDrive(time+.5*dt),resistance=model.CoilOhms+fixture.CoilSourceOhms;
                double numerator=linkage+dt*emf,c=model.InductanceNumerator,travel=model.Value("travel");
                double minimumDenominator=c+dt*resistance*model.EffectiveGap(travel);
                double forceSlope=c*numerator*numerator*dt*resistance/Math.Pow(minimumDenominator,3);
                double motionSlope=model.Value("mass")/(dt*dt)+model.Value("damping")/dt+model.Value("spring");
                if(motionSlope<=forceSlope) throw new InvalidOperationException("Relay implicit step lacks a unique monotone coupled motion root; reduce timestep.");
                double LinkageAt(double position) => numerator/(1+dt*resistance/model.Inductance(position));
                double Residual(double position) => model.Value("mass")*(position-x-dt*velocity)/(dt*dt)+model.Value("damping")*(position-x)/dt+
                    model.Value("spring")*position+model.Value("preload")-model.Force(LinkageAt(position));
                double lo=0,hi=travel,newX;
                bool constrained=false;
                if(Residual(lo)>=0) { newX=lo;constrained=true; }
                else if(Residual(hi)<=0) { newX=hi;constrained=true; }
                else
                {
                    for(int iteration=0;iteration<85;iteration++)
                    {
                        double middle=lo+(hi-lo)*.5;
                        if(Residual(middle)>0) hi=middle; else lo=middle;
                    }
                    newX=lo+(hi-lo)*.5;
                }
                double freeVelocity=(newX-x)/dt,newVelocity=constrained?0:freeVelocity,newLinkage=LinkageAt(newX);
                double impact=constrained?.5*model.Value("mass")*freeVelocity*freeVelocity:0;
                bool newOperated=operated?newX>travel*model.Value("releaseFraction"):newX>=travel*model.Value("pickupFraction");
                var sample=Make(model,fixture,next,newX,newVelocity,newLinkage,newOperated);
                if(Math.Abs(sample.CoreTesla)>model.Value("maximumTesla")||Math.Abs(sample.CoilAmps)>model.Value("maximumCoilAmps"))
                    throw new InvalidOperationException("Relay accepted state exceeds linear-core B or coil-current support; no saturation/failure waveform invented.");
                double startCurrent=linkage/model.Inductance(x);
                if(Math.Abs(startCurrent)>model.Value("maximumCoilAmps")) throw new InvalidOperationException("Relay interval-start current exceeds support.");
                sample.CoilVolts=emf-fixture.CoilSourceOhms*sample.CoilAmps;
                sample.CoilSourceResistorWatts=fixture.CoilSourceOhms*sample.CoilAmps*sample.CoilAmps;
                sample.DampingWatts=model.Value("damping")*freeVelocity*freeVelocity;
                sample.ImpactLossJoules=impact;
                sample.AtHardStop=constrained;
                sample.ContactChanged=newOperated!=operated;
                sample.FluxEquationResidualVolts=(newLinkage-linkage)/dt+resistance*sample.CoilAmps-emf;
                sample.FreeMotionResidualNewtons=Residual(newX);
                double oldEnergy=model.MagneticEnergy(linkage,x)+.5*model.Value("mass")*velocity*velocity+model.SpringPotential(x);
                defect+=dt*(emf*sample.CoilAmps-sample.CoilCopperWatts-sample.CoilSourceResistorWatts-sample.DampingWatts)-impact-
                    (sample.MagneticJoules+sample.MechanicalJoules-oldEnergy);
                sample.CumulativeNumericalDefectJoules=defect;
                if(!double.IsFinite(defect)||!double.IsFinite(sample.FreeMotionResidualNewtons)) throw new InvalidOperationException("Nonfinite coupled relay evidence.");
                samples.Add(sample);
                time=next;
                x=newX;
                velocity=newVelocity;
                linkage=newLinkage;
                operated=newOperated;
            }
            return new ElectromechanicalRelayRun(model,fixture,step,samples);
        }
        private static ElectromechanicalRelaySample Make(RelayConstruction model,RelayFixtureSettings fixture,double time,double x,double velocity,double linkage,bool operated)
        {
            double current=model.Current(linkage,x);
            return new ElectromechanicalRelaySample {
                Seconds=time,PositionMetres=x,VelocityMetresPerSecond=velocity,FluxLinkage=linkage,CoilAmps=current,InductanceHenries=model.Inductance(x),CoreTesla=model.FluxDensity(linkage),
                MagneticForceNewtons=model.Force(linkage),MagneticJoules=model.MagneticEnergy(linkage,x),MechanicalJoules=.5*model.Value("mass")*velocity*velocity+model.SpringPotential(x),
                CoilCopperWatts=model.CoilOhms*current*current,NormallyOpenClosed=operated,Contacts=new RelayContactPoint(model,fixture,operated)
            };
        }
        public string Csv()
        {
            var text=new StringBuilder("# Implicit coupled linkage/mass-spring motion; endpoint stop projection; source voltage columns at pulse boundaries use left-interval drive. Numerical defect is NOT physical heat.\ntime_s,x_m,velocity_m_per_s,linkage_Wb_turn,coil_A,coil_terminal_V,L_H,core_T,force_N,field_J,mechanical_J,copper_W,source_R_W,damping_W,impact_J,numerical_defect_J,flux_residual_V,free_motion_residual_N,at_stop,NO_closed,contact_changed,NO_V,NC_V,contact_W,contact_power_residual_W\n");
            foreach(var s in Samples)
                text.Append(string.Join(",",new[] {s.Seconds,s.PositionMetres,s.VelocityMetresPerSecond,s.FluxLinkage,s.CoilAmps,s.CoilVolts,s.InductanceHenries,s.CoreTesla,s.MagneticForceNewtons,
                    s.MagneticJoules,s.MechanicalJoules,s.CoilCopperWatts,s.CoilSourceResistorWatts,s.DampingWatts,s.ImpactLossJoules,s.CumulativeNumericalDefectJoules,s.FluxEquationResidualVolts,s.FreeMotionResidualNewtons}.Select(N)))
                    .Append(',').Append(s.AtHardStop?"true":"false").Append(',').Append(s.NormallyOpenClosed?"true":"false").Append(',').Append(s.ContactChanged?"true":"false").Append(',')
                    .Append(N(s.Contacts.NormallyOpenVolts)).Append(',').Append(N(s.Contacts.NormallyClosedVolts)).Append(',').Append(N(s.Contacts.ContactWatts)).Append(',').Append(N(s.Contacts.PowerResidualWatts)).AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            return Model.Describe()+"\nAccepted samples "+Samples.Count+"; sampled contact transfers "+Samples.Count(s=>s.ContactChanged)+"; final numerical balance defect "+N(Samples.Last().CumulativeNumericalDefectJoules)+
                " J. The signed numerical balance defect includes implicit discretization, variable-L coupling and endpoint impact projection errors; it is not coil heat or an accuracy certificate. Free-motion residual at a stop is a reaction constraint, not a failed free trajectory. Contact threshold crossing is detected at accepted endpoints, not exactly localized in continuous time. The off source is explicitly 0 V through source R, giving a closed coil discharge path, not an open circuit or a flyback diode. Fixture-only, not general-project relay stamping.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
