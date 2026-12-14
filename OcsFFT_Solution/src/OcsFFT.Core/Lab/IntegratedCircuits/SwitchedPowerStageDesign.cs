using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum SwitchedPowerTopology
    {
        Buck,
        Boost,
        InvertingBuckBoost,
        FourSwitchBuckBoost,
        ChargePumpInverter,
        ChargePumpDoubler,
        CommonReturnFlyback
    }
    public sealed class SwitchedPowerStageDesign
    {
        public const string Law="explicit-discrete-switched-power-stage-v1";
        public string Id => Inputs.Id;
        public SwitchedPowerTopology Topology { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("inputVolts","V",.1,48,8,"Actual source setpoint; finite source resistance remains independent"),
            Rule("inputSourceOhms","ohm",.001,100,.2,"Actual power source Thevenin resistance, not an ideal input rail"),
            Rule("logicVolts","V",2.5,12,5,"Independent actual logic/control source setpoint"),
            Rule("logicSourceOhms","ohm",.01,1000,1,"Finite control-source output resistance"),
            Rule("frequency","Hz",10,200000,10000,"Explicit imposed external two-phase clock frequency; not an autonomous PWM controller"),
            Rule("duty","1",.05,.95,.4,"External active phase fraction before explicit dead intervals"),
            Rule("deadSeconds","s",1e-8,.01,2e-6,"Actual gap between nonoverlapping source clock phases"),
            Rule("clockSourceOhms","ohm",.01,1000,20,"Actual finite logic clock source impedance"),
            Rule("cycles","1",2,128,10,"Explicit finite duration in clock cycles, not a steady-state certificate"),
            Rule("maximumStep","s",1e-9,.001,1e-6,"Requested maximum shared integration step; finite per-model caps remain active"),
            Rule("onOhms","ohm",.001,1000,.15,"Independent bilateral power-switch on resistance at reference temperature"),
            Rule("offOhms","ohm",1e3,1e14,1e9,"Finite power-switch off resistance and rectifier reverse leakage resistance"),
            Rule("powerAlpha","1/K",-.001,.005,.002,"Independent effective path temperature coefficient"),
            Rule("rectifierKnee","V",0,5,.3,"Educational piecewise rectifier forward knee"),
            Rule("rectifierOhms","ohm",.001,1000,.2,"Educational rectifier forward slope resistance"),
            Rule("inductance","H",1e-7,1,.001,"External actual inductor value; not inferred from body geometry"),
            Rule("inductorDcr","ohm",.001,1000,.3,"Total actual series winding resistance, split equally between explicit external resistor and retained primitive winding DCR"),
            Rule("reservoirFarads","F",1e-9,.1,47e-6,"Actual independent output capacitor field storage"),
            Rule("reservoirEsr","ohm",.001,1000,.2,"Actual separate output-capacitor series resistance"),
            Rule("flyingFarads","F",1e-9,.1,10e-6,"Actual independent flying capacitor for charge-pump topologies"),
            Rule("flyingEsr","ohm",.001,1000,.2,"Actual separate flying-capacitor series resistance"),
            Rule("loadOhms","ohm",1,1e8,220,"Actual output resistor; output is never a prescribed source"),
            Rule("bleederOhms","ohm",1e3,1e10,1e6,"Explicit output-to-return discharge/reference path"),
            Rule("powerPinFarads","F",0,1e-7,2e-12,"Each power macro nonsupply terminal C to its actual VSS; no isolation implied"),
            Rule("thermalCapacity","J/K",1e-6,100,.05,"Per-transfer-device effective junction thermal capacity"),
            Rule("ambientConductance","W/K",1e-6,100,.02,"Per-transfer-device junction/ambient heat path"),
            Rule("initialKelvin","K",250,370,298.15,"Explicit initial device junction and prescribed ambient"),
            Rule("pinCurrentSupport","A",.01,100,30,"Actual per-terminal current support; NOT an automatic current clamp"),
            Rule("powerVoltageSupport","V",10,500,100,"Signed terminal envelope relative to VSS; NOT insulation/HV certification"),
            Rule("primaryTurns","1",5,10000,80,"Explicit flyback primary turns"),
            Rule("secondaryTurns","1",5,10000,40,"Explicit flyback secondary turns; dot orientation is retained separately"),
            Rule("coreGap","m",.0001,.02,.001,"Explicit gapped linear flyback core; not a calibrated nonlinear saturation law"),
            Rule("snubberOhms","ohm",10,1e6,10000,"Actual primary-switch terminal damping resistor, not hidden avalanche protection")
        });
        public SwitchedPowerStageDesign(string id,SwitchedPowerTopology topology,IEnumerable<ParameterSpec> coefficients)
        {
            if(!Enum.IsDefined(topology)) throw new ArgumentException("Known exact switched-power topology required.");
            Inputs=new InstrumentedInputs(id,Rules,coefficients);
            Topology=topology;
            foreach(var value in Inputs.Export())
            {
                RetainedPhysicalScalar.Exact(value);
                if(value.Validity!=null||value.FrequencyValidity!=null)
                    throw new ArgumentException("Exact stage design uses explicit law-level domains; optional scalar validity is not silently discarded by interchange.");
            }
            foreach(string key in new[] {"cycles","primaryTurns","secondaryTurns"})
                if(V(key)!=Math.Truncate(V(key))) throw new ArgumentException("Integral explicit stage count required: "+key);
            double period=Period;
            if(V("deadSeconds")>=Math.Min(V("duty"),1-V("duty"))*period*.45)
                throw new ArgumentException("Both explicit phase windows must remain positive after dead intervals.");
            if(V("maximumStep")>period/8) throw new ArgumentException("Requested stage step must resolve at least eight represented intervals per source cycle.");
            if(Duration>1||Duration/Math.Min(V("maximumStep"),1e-6)>18000)
                throw new ArgumentException("Explicit stage run exceeds conservative shared-assembly time/endpoint budget; shorten the source program.");
            if(V("powerVoltageSupport")<3*V("inputVolts"))
                throw new ArgumentException("Retained stage envelope must allow signed conversion/transient voltage; this is still not a safety rating.");
            if(V("offOhms")<=V("onOhms")) throw new ArgumentException("Declared off paths must have greater resistance than on paths.");
        }
        public double V(string key) => Inputs[key];
        public double Period => 1/V("frequency");
        public double Duration => V("cycles")*Period;
        public bool IsChargePump => Topology==SwitchedPowerTopology.ChargePumpInverter||Topology==SwitchedPowerTopology.ChargePumpDoubler;
        public bool HasNegativeOutput => Topology==SwitchedPowerTopology.InvertingBuckBoost||Topology==SwitchedPowerTopology.ChargePumpInverter;
        public SwitchedPowerStageDesign With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing stage coefficient required.");
            if(evidence?.Source!=SourceKind.UserDefined) throw new ArgumentException("Changed educational stage assumptions need explicit UserDefined attribution.");
            return new SwitchedPowerStageDesign(Id,Topology,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p));
        }
        public static SwitchedPowerStageDesign Educational(SwitchedPowerTopology topology)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational externally clocked "+topology+" actual discrete stage, not an IC/module manufacturer profile or offline safety design");
            return new SwitchedPowerStageDesign("power-stage."+topology.ToString().ToLowerInvariant(),topology,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
    }
}
