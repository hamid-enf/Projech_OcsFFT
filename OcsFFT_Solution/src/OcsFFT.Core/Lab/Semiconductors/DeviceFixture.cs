using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceFixtureSettings
    {
        public double SupplyVolts { get; }
        public double LoadResistanceOhms { get; }
        public double ControlResistanceOhms { get; }
        public double ReturnResistanceOhms { get; }
        public double OutputCapacitanceFarads { get; }
        public double OutputBleederOhms { get; }
        public double InputLowVolts { get; }
        public double InputHighVolts { get; }
        public double TurnOnSeconds { get; }
        public double RiseSeconds { get; }
        public double TurnOffSeconds { get; }
        public double FallSeconds { get; }
        public DeviceSolveOptions Solve { get; }
        public DeviceFixtureSettings(double supplyVolts,double loadResistanceOhms,double controlResistanceOhms,double returnResistanceOhms,
            double outputCapacitanceFarads,double outputBleederOhms,double inputLowVolts,double inputHighVolts,
            double turnOnSeconds,double riseSeconds,double turnOffSeconds,double fallSeconds,DeviceSolveOptions solve)
        {
            DeviceRules.Range(supplyVolts,"normalized supply",.1,1000);
            DeviceRules.Range(loadResistanceOhms,"load resistance",.001,1e9);
            DeviceRules.Range(controlResistanceOhms,"control resistance",.001,1e12);
            DeviceRules.Range(returnResistanceOhms,"emitter/source return resistance",.001,1e9);
            DeviceRules.Range(outputCapacitanceFarads,"output C",0,.1);
            DeviceRules.Range(outputBleederOhms,"output bleeder",1,1e15);
            DeviceRules.Range(inputLowVolts,"normalized low drive",-30,30);
            DeviceRules.Range(inputHighVolts,"normalized high drive",-30,30);
            Solve=solve??throw new ArgumentNullException(nameof(solve));
            DeviceWaveform.Pulse(inputLowVolts,inputHighVolts,turnOnSeconds,riseSeconds,turnOffSeconds,fallSeconds);
            if(turnOffSeconds+fallSeconds>=solve.DurationSeconds) throw new ArgumentException("Fixture horizon must include time after the explicit falling ramp.");
            SupplyVolts=supplyVolts;
            LoadResistanceOhms=loadResistanceOhms;
            ControlResistanceOhms=controlResistanceOhms;
            ReturnResistanceOhms=returnResistanceOhms;
            OutputCapacitanceFarads=outputCapacitanceFarads;
            OutputBleederOhms=outputBleederOhms;
            InputLowVolts=inputLowVolts;
            InputHighVolts=inputHighVolts;
            TurnOnSeconds=turnOnSeconds;
            RiseSeconds=riseSeconds;
            TurnOffSeconds=turnOffSeconds;
            FallSeconds=fallSeconds;
        }
        public static DeviceFixtureSettings Educational(DeviceFamily family)
        {
            DeviceRules.Named(family);
            return new DeviceFixtureSettings(12,100,family==DeviceFamily.Bipolar?10000:100,1,1e-9,1e8,0,
                family==DeviceFamily.Bipolar?3:8,.0001,.00001,.0006,.00001,new DeviceSolveOptions(.000002,.001));
        }
        public DeviceCircuit Compile(DeviceDefinition model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            double sign=model.Sign;
            var pulse=DeviceWaveform.Pulse(sign*InputLowVolts,sign*InputHighVolts,TurnOnSeconds,RiseSeconds,TurnOffSeconds,FallSeconds);
            var nodes=new[] {
                new DeviceNode("reference",DeviceWaveform.Constant(0)),new DeviceNode("supply",DeviceWaveform.Constant(sign*SupplyVolts)),
                new DeviceNode("drive",pulse),new DeviceNode("output"),new DeviceNode("control"),new DeviceNode("return")
            };
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit common-emitter/source fixture, not manufacturer switching test conditions");
            var branches=new[] {
                new DevicePassiveBranch("load","supply","output",LoadResistanceOhms,0,provenance),
                new DevicePassiveBranch("control-resistor","drive","control",ControlResistanceOhms,0,provenance),
                new DevicePassiveBranch("return-resistor","return","reference",ReturnResistanceOhms,0,provenance),
                new DevicePassiveBranch("output-bleeder-C","output","reference",OutputBleederOhms,OutputCapacitanceFarads,provenance)
            };
            return new DeviceCircuit(nodes,branches,new[] {new DevicePlacement("device-under-study",model,new[] {"output","control","return"})});
        }
    }
    public sealed class DeviceExperiment
    {
        public DeviceDefinition Model { get; }
        public DevicePhysicalPackage Package { get; }
        public DeviceFixtureSettings Fixture { get; }
        public DeviceExperiment(DeviceDefinition model,DevicePhysicalPackage package,DeviceFixtureSettings fixture)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            Package=package??throw new ArgumentNullException(nameof(package));
            Fixture=fixture??throw new ArgumentNullException(nameof(fixture));
            fixture.Compile(model);
        }
        public DeviceRun Run(System.Threading.CancellationToken cancellation=default(System.Threading.CancellationToken))
        {
            return DeviceTransient.Run(Fixture.Compile(Model),Fixture.Solve,cancellation);
        }
    }
}
