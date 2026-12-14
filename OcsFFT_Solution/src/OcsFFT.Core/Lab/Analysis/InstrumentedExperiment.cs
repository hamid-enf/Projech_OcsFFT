using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentedExperiment
    {
        public InstrumentedFamily Family { get; }
        public string Id { get; }
        public InstrumentedInputs Model { get; }
        public InstrumentedInputs Fixture { get; }
        public InstrumentedPackage Package { get; }
        public ResistiveTemperatureConstruction Temperature { get; }
        public PhotodiodeConstruction Photodiode { get; }
        public HallSensorConstruction Hall { get; }
        public MatedConnectorConstruction Connector { get; }
        public LinearRegulatorConstruction Regulator { get; }
        public SynchronousBuckConstruction Buck { get; }
        public PrecisionAmplifierConstruction Amplifier { get; }
        public InstrumentedExperiment(string id,InstrumentedFamily family,IEnumerable<ParameterSpec> model,IEnumerable<ParameterSpec> fixture,InstrumentedPackage package,IEnumerable<ConnectorPath> paths=null)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100) throw new ArgumentException("Explicit bounded experiment identity required.");
            Id=id;
            Family=family;
            Model=new InstrumentedInputs(id+".law",ModelRules(family),model);
            Fixture=new InstrumentedInputs(id+".fixture",FixtureRules(family),fixture);
            Package=package??throw new ArgumentNullException(nameof(package));
            if(package.Family!=family) throw new ArgumentException("A shared body does not imply a shared electrical family.");
            if(family!=InstrumentedFamily.MatedConnector&&paths!=null&&paths.Any()) throw new ArgumentException("Only connector may declare independent contact paths.");
            switch(family)
            {
                case InstrumentedFamily.NtcThermistor:
                case InstrumentedFamily.PlatinumRtd:
                    Temperature=new ResistiveTemperatureConstruction(id,family,Model.Export());
                    Range(Fixture["ambientLow"],Model["minimumKelvin"],Model["maximumKelvin"],"Initial sensor ambient");
                    Range(Fixture["ambientHigh"],Model["minimumKelvin"],Model["maximumKelvin"],"Driven sensor ambient");
                    break;
                case InstrumentedFamily.Photodiode:
                    Photodiode=new PhotodiodeConstruction(id,Model.Export());
                    Photodiode.PhotoTarget(Fixture["incidentW"]);
                    Range(Fixture["biasV"],0,Model["maximumReverseV"],"Photodiode cathode bias");
                    break;
                case InstrumentedFamily.HallVoltageSensor:
                    Hall=new HallSensorConstruction(id,Model.Export());
                    Hall.Target(Fixture["fieldLow"],Fixture["supplyV"]);
                    Hall.Target(Fixture["fieldHigh"],Fixture["supplyV"]);
                    break;
                case InstrumentedFamily.MatedConnector:
                    Connector=new MatedConnectorConstruction(id,Model.Export(),paths??throw new ArgumentException("Independent connector paths required."));
                    package.RequireConnectorFit(Connector);
                    Range(Fixture["ambientK"],Model["minimumKelvin"],Model["maximumKelvin"],"Connector ambient");
                    break;
                case InstrumentedFamily.LinearRegulator:
                    Regulator=new LinearRegulatorConstruction(id,Model.Export());
                    Regulator.AvailableTarget(Fixture["inputLow"]);
                    Regulator.AvailableTarget(Fixture["inputHigh"]);
                    Range(Fixture["ambientK"],Model["minimumKelvin"],Model["restartKelvin"],"Regulator ambient");
                    break;
                case InstrumentedFamily.SynchronousBuck:
                    Buck=new SynchronousBuckConstruction(id,Model.Export());
                    Range(Fixture["inputV"],Model["minimumInputV"],Model["maximumInputV"],"Buck fixed regenerative input supply");
                    Range(Fixture["ambientK"],Model["minimumKelvin"],Model["maximumKelvin"],"Buck fixed ambient");
                    if(Math.Ceiling(Fixture["duration"]*Model["switchingHz"])*2>40000) throw new ArgumentException("Known PWM edge count exceeds accepted interval budget.");
                    if(Fixture["step"]>Buck.Period) throw new ArgumentException("Configured nominal interval must not exceed one PWM cycle.");
                    break;
                default:
                    Amplifier=new PrecisionAmplifierConstruction(id,family,Model.Export());
                    Amplifier.RequireSupply(Fixture["negativeRail"],Fixture["positiveRail"]);
                    Amplifier.RequireInputs(Fixture["plusLow"],Fixture["minusSource"],Fixture["negativeRail"],Fixture["positiveRail"]);
                    Amplifier.RequireInputs(Fixture["plusHigh"],Fixture["minusSource"],Fixture["negativeRail"],Fixture["positiveRail"]);
                    break;
            }
            if(Connector!=null)
            {
                if(Fixture["rampSeconds"]<1e-10) throw new ArgumentException("Mating ramp must be representable by the physical clock.");
                if(Fixture["rampSeconds"]>Fixture["off"]-Fixture["on"]) throw new ArgumentException("This explicit mating fixture requires full insertion before withdrawal begins.");
                if(Fixture["off"]+Fixture["rampSeconds"]>Fixture["duration"]) throw new ArgumentException("Complete prescribed withdrawal must fit inside the retained run.");
            }
            if(Amplifier!=null)
            {
                double negative=Fixture["negativeRail"],positive=Fixture["positiveRail"];
                if(negative+Model["outputHeadroom"]>0||positive-Model["outputHeadroom"]<0) throw new ArgumentException("Zero-initial-state fixture requires output source headrooms straddling signal ground.");
                Range(Fixture["referenceV"],negative,positive,"Reference-terminal source support");
                Range(Model["signalReference"],negative,positive,"Input leakage signal reference support");
            }
            CoupledTimeGrid.RequireRun(Fixture["step"],Fixture["duration"],20000);
            CoupledTimeGrid.RequirePulse(Fixture["on"],Fixture["off"]);
            if(Fixture["off"]>Fixture["duration"]) throw new ArgumentException("Known pulse off edge must lie within run duration.");
        }
        public static IReadOnlyList<InstrumentedRule> ModelRules(InstrumentedFamily family)
        {
            return family switch {
                InstrumentedFamily.NtcThermistor or InstrumentedFamily.PlatinumRtd=>ResistiveTemperatureConstruction.Rules(family),
                InstrumentedFamily.Photodiode=>PhotodiodeConstruction.Rules,
                InstrumentedFamily.HallVoltageSensor=>HallSensorConstruction.Rules,
                InstrumentedFamily.MatedConnector=>MatedConnectorConstruction.Rules,
                InstrumentedFamily.LinearRegulator=>LinearRegulatorConstruction.Rules,
                InstrumentedFamily.SynchronousBuck=>SynchronousBuckConstruction.Rules,
                InstrumentedFamily.InstrumentationAmplifier or InstrumentedFamily.HighSpeedAmplifier=>PrecisionAmplifierConstruction.Rules(family),
                _=>throw new ArgumentException("Unknown instrumented law.")
            };
        }
        public static IReadOnlyList<InstrumentedRule> FixtureRules(InstrumentedFamily family)
        {
            InstrumentedIdentity.StableId(family);
            var list=new List<InstrumentedRule>();
            void Add(string key,string unit,double lo,double hi,double value,string meaning) => list.Add(Rule(key,unit,lo,hi,value,meaning));
            bool slow=family==InstrumentedFamily.NtcThermistor||family==InstrumentedFamily.PlatinumRtd||family==InstrumentedFamily.MatedConnector||family==InstrumentedFamily.LinearRegulator;
            bool fast=family==InstrumentedFamily.HighSpeedAmplifier;
            Add("step","s",1e-10,1,slow?.001:fast?1e-9:1e-6,"Maximum nominal backward-Euler interval; not an accuracy tolerance");
            Add("duration","s",1e-9,10,slow?1:fast?5e-6:.005,"Total connected fixture duration");
            Add("on","s",0,10,slow?.1:fast?5e-7:.001,"Known source pulse on edge");
            Add("off","s",1e-10,10,slow?.7:fast?3e-6:.003,"Known source pulse off edge");
            if(family==InstrumentedFamily.NtcThermistor||family==InstrumentedFamily.PlatinumRtd)
            {
                Add("ambientLow","K",150,1000,298.15,"Initial and post-pulse imposed environment temperature");
                Add("ambientHigh","K",150,1000,330,"Environment temperature during pulse");
                Add("sourceV","V",0,100,1,"Actual divider EMF");
                Add("seriesR","ohm",.001,1e12,family==InstrumentedFamily.NtcThermistor?10000:1000,"Actual divider source/ballast resistor");
            }
            else if(family==InstrumentedFamily.Photodiode)
            {
                Add("biasV","V",0,1000,5,"Cathode bias; anode connected through load to zero reference");
                Add("incidentW","W",0,1,1e-5,"Incident optical power during pulse; dark otherwise");
                Add("loadR","ohm",1,1e12,100000,"Anode to reference transimpedance resistor");
            }
            else if(family==InstrumentedFamily.HallVoltageSensor)
            {
                Add("supplyV","V",.1,100,5,"Actual Hall supply voltage");
                Add("fieldLow","T",-10,10,-.02,"Normal field outside pulse");
                Add("fieldHigh","T",-10,10,.04,"Normal field inside pulse");
                Add("loadR","ohm",1,1e12,10000,"Hall output to ground resistor");
                Add("outputC","F",1e-15,.1,1e-8,"Actual output to ground capacitance");
            }
            else if(family==InstrumentedFamily.MatedConnector)
            {
                Add("sourceV","V",-1000,1000,5,"Each isolated path source EMF; paths are not electrically shorted");
                Add("sourceR","ohm",1e-4,1e9,.1,"Each isolated path source resistance");
                Add("loadR","ohm",1e-4,1e12,10,"Per-path isolated load resistance");
                Add("ambientK","K",150,800,298.15,"Fixed ambient for independent path heating");
                Add("rampSeconds","s",1e-9,10,.02,"Prescribed insertion/withdrawal ramp duration; no force solve");
            }
            else if(family==InstrumentedFamily.LinearRegulator)
            {
                Add("inputLow","V",0,1000,0,"Input outside pulse; no reverse conduction model");
                Add("inputHigh","V",0,1000,5,"Input during pulse");
                Add("loadR","ohm",.001,1e12,33,"Actual resistive output load");
                Add("outputC","F",1e-12,1,1e-4,"Output capacitor, initially uncharged");
                Add("ambientK","K",150,500,298.15,"Fixed external ambient");
            }
            else if(family==InstrumentedFamily.SynchronousBuck)
            {
                Add("inputV","V",.1,1000,12,"Fixed ideal input explicitly capable of absorbing signed regenerated current");
                Add("loadBaseR","ohm",.001,1e12,33,"Actual load resistance outside pulse");
                Add("loadPulseR","ohm",.001,1e12,10,"Actual load resistance during pulse");
                Add("ambientK","K",150,1000,298.15,"Fixed combined-construction thermal environment");
            }
            else
            {
                Add("negativeRail","V",-100,100,-5,"Independent negative supply rail");
                Add("positiveRail","V",-100,100,5,"Independent positive supply rail");
                Add("plusLow","V",-100,100,0,"Noninverting source outside pulse");
                Add("plusHigh","V",-100,100,family==InstrumentedFamily.HighSpeedAmplifier?.02:.01,"Noninverting source inside pulse");
                Add("minusSource","V",-100,100,0,"Inverting source EMF or feedback divider bottom reference");
                Add("plusSourceR","ohm",.001,1e12,100,"Noninverting actual source resistance");
                Add("minusSourceR","ohm",.001,1e12,100,"Inverting actual source resistance");
                Add("referenceV","V",-100,100,0,"Instrumentation REF driving source EMF");
                Add("referenceR","ohm",.001,1e12,10,"Instrumentation REF source resistance");
                Add("feedbackR","ohm",.001,1e12,1000,"High-speed output to inverting input feedback resistor");
                Add("groundR","ohm",.001,1e12,1000,"High-speed inverting input to minus source resistor");
                Add("loadR","ohm",1,1e12,1000,"Actual output to signal-ground load");
                Add("outputC","F",1e-15,.1,fast?1e-11:1e-8,"Actual output to signal-ground capacitance");
            }
            return list.AsReadOnly();
        }
        public bool Pulse(double seconds) => seconds>=Fixture["on"]&&seconds<Fixture["off"];
        public double Next(double time,double step) => CoupledTimeGrid.Next(time,Fixture["duration"],step,Fixture["on"],Fixture["off"],Family==InstrumentedFamily.MatedConnector?Math.Min(Fixture["duration"],Fixture["on"]+Fixture["rampSeconds"]):Fixture["duration"],Family==InstrumentedFamily.MatedConnector?Math.Min(Fixture["duration"],Fixture["off"]+Fixture["rampSeconds"]):Fixture["duration"]);
        public InstrumentedRun Solve(CancellationToken cancellation=default,double? smallerStep=null)
        {
            double step=smallerStep??Fixture["step"];
            if(step>Fixture["step"]) throw new ArgumentException("Refinement can only reduce the retained maximum interval.");
            CoupledTimeGrid.RequireRun(step,Fixture["duration"],40000);
            if(Temperature!=null) return InstrumentedSensorRun.Temperature(this,step,cancellation);
            if(Photodiode!=null) return InstrumentedSensorRun.Optical(this,step,cancellation);
            if(Hall!=null) return InstrumentedSensorRun.Magnetic(this,step,cancellation);
            if(Connector!=null) return InstrumentedPowerRun.Connector(this,step,cancellation);
            if(Regulator!=null) return InstrumentedPowerRun.Regulator(this,step,cancellation);
            if(Buck!=null)
            {
                double upperIntervals=Math.Ceiling(Fixture["duration"]/step)+2*Math.Ceiling(Fixture["duration"]/Buck.Period)+8;
                if(upperIntervals>49000) throw new ArgumentException("Nominal plus known PWM boundary split count exceeds supported history budget for this refinement.");
                return InstrumentedBuckRun.Solve(this,step,cancellation);
            }
            return InstrumentedAmplifierRun.Solve(this,step,cancellation);
        }
        public static InstrumentedExperiment Educational(InstrumentedFamily family)
        {
            var model=ModelRules(family);
            var fixture=FixtureRules(family);
            return new InstrumentedExperiment(InstrumentedIdentity.StableId(family),family,InstrumentedInputs.Educational(model),InstrumentedInputs.Educational(fixture),InstrumentedPackage.Educational(family),family==InstrumentedFamily.MatedConnector?MatedConnectorConstruction.EducationalPaths(3):null);
        }
    }
}
