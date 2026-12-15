using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyAnalogStates
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> initialPin)
        {
            var a=part.Analog;
            if(a==null) return;
            if(a.Electrostatic!=null) AssemblyElectrostaticStamp.Register(part,add,initialPin);
            else if(a.Piezoelectric!=null) AssemblyPiezoelectricStamp.Register(part,add,initialPin);
            else if(a.ElectrochemicalCell!=null) AssemblyElectrochemicalCellStamp.Register(part,add,initialPin);
            else if(a.Photovoltaic!=null) AssemblyPhotovoltaicStamp.Register(part,add,initialPin);
            else if(a.ShuntReference!=null) AssemblyShuntReferenceStamp.Register(part,add,initialPin);
            else if(a.MovingCoil!=null) AssemblyMovingCoilStamp.Register(part,add,initialPin);
            else if(a.Thermoelectric!=null) AssemblyThermoelectricStamp.Register(part,add,initialPin);
            else if(a.WeightedDac!=null) AssemblyWeightedDacStamp.Register(part,add,initialPin);
            else if(a.TrackHold!=null) AssemblyTrackHoldStamp.Register(part,add,initialPin);
            else if(a.Multiplexer!=null) AssemblyMuxStamp.Register(part,add,initialPin);
            if(a.OpticalCoupler!=null) AssemblyOpticalCouplerStamp.Register(part,add,initialPin);
            if(a.DifferentialLink!=null) AssemblyDifferentialLinkStamp.Register(part,add,initialPin);
            if(a.ChargePump!=null) AssemblyChargePumpStamp.Register(part,add,initialPin);
            if(a.Motor!=null) AssemblyBrushMotorStamp.Register(part,add);
            if(a.Instrumentation!=null)
            {
                var m=a.Instrumentation;
                double positive=initialPin("V+"),negative=initialPin("V-");
                m.RequireRails(positive,negative);
                m.RequireSignalInputs(initialPin("IN+"),initialPin("IN-"),positive,negative);
                m.RequireGainPins(initialPin("RG1"),initialPin("RG2"),positive,negative);
                m.RequireOutput(initialPin("OUT"),positive,negative);
                InstrumentedInputs.Range(initialPin("REF"),negative,positive,"Explicit initial instrumentation REF support");
                double initial=(positive-negative)*.5;
                foreach(string key in new[] {ThreeStageInstrumentationModel.PlusCommand,ThreeStageInstrumentationModel.MinusCommand,ThreeStageInstrumentationModel.OutputCommand})
                    add(key,"V",initial,0,m.Value("maximumSupply"),1,1e-8);
                foreach(string key in new[] {ThreeStageInstrumentationModel.PlusOutput,ThreeStageInstrumentationModel.MinusOutput})
                    add(key,"V",initial,0,m.Value("maximumSupply"),1,1e-10);
            }
            if(a.Semiconductor!=null)
            {
                var model=a.Semiconductor.Model;
                for(int i=0;i<model.AuxiliaryCount;i++) add("carrier-"+i,"1",0,0,1e8,1,1e-9);
            }
            if(a.Transformer!=null)
                for(int i=0;i<a.Transformer.WindingCount;i++) add("winding-"+i,"A",0,-1000,1000,.1,1e-7);
            if(a.Lamp!=null)
            {
                a.Lamp.RequireKelvin(part.Environment.Before);
                add("filament","K",part.Environment.Before,a.Lamp.MinimumKelvin,a.Lamp.MaximumKelvin,300,1e-8);
            }
            if(a.Amplifier!=null)
            {
                a.Amplifier.RequireRails(initialPin("V+"),initialPin("V-"));
                double output=initialPin("OUT")-initialPin("V-");
                add("signal","V",output,-a.Amplifier.MaximumSupplyVolts,a.Amplifier.MaximumSupplyVolts,1,1e-7);
            }
        }
        public static void RequireDocument(PhysicalAssemblyDocument document)
        {
            foreach(var part in document.Components.Where(p=>p.Analog!=null))
            {
                var a=part.Analog;
                if(a.OpticalCoupler!=null)
                {
                    a.OpticalCoupler.RequireKelvin(part.Environment.Before);
                    a.OpticalCoupler.RequireKelvin(part.Environment.During);
                    if(part.Environment.Timeline!=null)
                        foreach(var edge in part.Environment.Timeline.Edges) a.OpticalCoupler.RequireKelvin(edge.ValueAfter);
                }
                if(a.DifferentialLink!=null)
                {
                    var m=a.DifferentialLink;
                    m.RequireKelvin(part.Environment.Before);
                    m.RequireKelvin(part.Environment.During);
                    if(part.Environment.Timeline!=null)
                        foreach(var edge in part.Environment.Timeline.Edges) m.RequireKelvin(edge.ValueAfter);
                }
                if(a.ChargePump!=null)
                {
                    var m=a.ChargePump;
                    m.RequireKelvin(part.Environment.Before);
                    m.RequireKelvin(part.Environment.During);
                    if(part.Environment.Timeline!=null)
                        foreach(var edge in part.Environment.Timeline.Edges) m.RequireKelvin(edge.ValueAfter);
                }
                if(a.Motor!=null)
                {
                    var m=a.Motor.Model;
                    foreach(double value in new[] {part.Drive.Before,part.Drive.During})
                        InstrumentedInputs.Range(value,-m.Load.V("maximumTorque"),m.Load.V("maximumTorque"),"Explicit motor shaft-source support");
                    if(part.Drive.Timeline!=null)
                        foreach(var edge in part.Drive.Timeline.Edges)
                            InstrumentedInputs.Range(edge.ValueAfter,-m.Load.V("maximumTorque"),m.Load.V("maximumTorque"),"Explicit motor shaft-source edge support");
                    foreach(double value in new[] {part.Environment.Before,part.Environment.During})
                        InstrumentedInputs.Range(value,m.V("minimumKelvin"),m.V("maximumKelvin"),"Motor environment support");
                    if(part.Environment.Timeline!=null)
                        foreach(var edge in part.Environment.Timeline.Edges)
                            InstrumentedInputs.Range(edge.ValueAfter,m.V("minimumKelvin"),m.V("maximumKelvin"),"Motor environment edge support");
                    if(document.Step>m.V("maximumStep")) throw new ArgumentException("Shared graph step exceeds independently declared motor support.");
                }
                if(a.LinearPass!=null)
                {
                    a.LinearPass.RequireKelvin(part.Environment.Before);
                    a.LinearPass.RequireKelvin(part.Environment.During);
                    if(part.Environment.Timeline!=null) foreach(var edge in part.Environment.Timeline.Edges) a.LinearPass.RequireKelvin(edge.ValueAfter);
                }
                if(a.Switch!=null&&a.Switch.Plan.EndSeconds>=document.Duration)
                    throw new ArgumentException("Assembly duration must include the full prescribed switch actuation/bounce plan.");
                if(a.Lamp!=null)
                {
                    a.Lamp.RequireKelvin(part.Environment.Before);
                    a.Lamp.RequireKelvin(part.Environment.During);
                }
                if(a.Semiconductor!=null&&document.Step<1e-12)
                    throw new ArgumentException("Semiconductor charge law needs a representable step of at least one picosecond.");
            }
        }
    }
}
