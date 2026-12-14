using System;
using System.Collections.Generic;
using System.Linq;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class InstrumentationStagePoint
    {
        public double Source { get; }
        public double Terminal { get; }
        public double DeliveredAmps { get; }
        public double FromPositiveRail { get; }
        public double FromNegativeRail { get; }
        public double DissipationWatts { get; }
        public bool InCurrentCompliance { get; }
        internal InstrumentationStagePoint(double source,double terminal,double positive,double negative,double resistance,double limit)
        {
            Source=source;
            Terminal=terminal;
            double normalized=(source-terminal)/(resistance*limit);
            DeliveredAmps=limit*Math.Tanh(normalized);
            FromPositiveRail=Math.Max(DeliveredAmps,0);
            FromNegativeRail=Math.Min(DeliveredAmps,0);
            DissipationWatts=positive*FromPositiveRail+negative*FromNegativeRail-terminal*DeliveredAmps;
            InCurrentCompliance=Math.Abs(normalized)>1;
            foreach(double value in new[] {DeliveredAmps,DissipationWatts})
                if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite actual instrumentation stage evaluation.");
        }
    }
    public sealed class ThreeStageInstrumentationModel
    {
        public const string Law="three-stage-instrumentation-finite-gain-ports-v1";
        public const string PlusCommand="ina-plus-command";
        public const string MinusCommand="ina-minus-command";
        public const string OutputCommand="ina-output-command";
        public const string PlusOutput="ina-plus-output";
        public const string MinusOutput="ina-minus-output";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"IN+","IN-","RG1","RG2","REF","OUT","V+","V-"});
        public string Id { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("frontOpenLoopGain","1",10,1e8,100000,"Independent finite gain of each front amplifier"),
            Rule("frontPoleHz","Hz",.01,1e8,20,"Each front command's dominant pole, not an inferred storage capacitance"),
            Rule("frontSlew","V/s",1,1e12,1e6,"Each front command's finite slew boundary"),
            Rule("frontOutputOhms","ohm",.001,1e6,20,"Finite internal front output-stage resistance"),
            Rule("frontCurrentLimit","A",1e-9,10,.01,"Smooth current compliance of each front stage"),
            Rule("feedbackOhms","ohm",1,1e9,25000,"Actual internal feedback resistance from each front output to its external gain pin"),
            Rule("differenceGain","1",.01,1000,1,"Independent downstream difference-stage gain"),
            Rule("differencePoleHz","Hz",.01,1e9,100000,"Downstream difference command pole"),
            Rule("differenceSlew","V/s",1,1e12,2e6,"Downstream command slew boundary"),
            Rule("outputOhms","ohm",.001,1e6,25,"Actual finite final output-stage resistance"),
            Rule("outputCurrentLimit","A",1e-9,100,.02,"Smooth final output current compliance"),
            Rule("inputDifferentialOhms","ohm",1e3,1e15,1e10,"Explicit passive differential input resistance"),
            Rule("inputCommonOhms","ohm",1e3,1e15,1e11,"Each input's passive resistance to the rail midpoint, realized by equal two-rail paths"),
            Rule("inputBiasAmps","A",-1e-3,1e-3,1e-9,"Separate signed current into each input, returned to V-"),
            Rule("inputOffsetVolts","V",-.1,.1,1e-5,"Input-referred differential front-end offset"),
            Rule("differenceOffsetVolts","V",-.1,.1,0,"Independent final difference-stage voltage offset"),
            Rule("cmrrDb","dB",0,180,100,"Constant input-referred common-mode error; not a CMRR spectrum"),
            Rule("referenceOhms","ohm",1,1e12,1e7,"Actual REF terminal resistance to V-"),
            Rule("idleAmps","A",0,1,.002,"Explicit rail-to-rail idle current, excluding delivered load currents"),
            Rule("minimumSupply","V",.5,100,5,"Minimum actual V+ minus V- supply span"),
            Rule("maximumSupply","V",1,200,30,"Maximum actual supply span"),
            Rule("inputHeadroom","V",0,50,1,"Each signal and gain pin's supported distance inward from actual rails"),
            Rule("outputHeadroom","V",0,50,.5,"Internal commanded-source saturation headroom"),
            Rule("maximumDifferential","V",1e-6,100,1,"Actual signal-input differential support, not protection breakdown"),
            Rule("inputCapacitance","F",0,1e-3,2e-12,"Each real signal input's independently declared capacitance to V-"),
            Rule("differentialCapacitance","F",0,1e-3,1e-12,"Independent actual capacitance between signal inputs"),
            Rule("gainPinCapacitance","F",0,1e-3,2e-12,"Each actual gain terminal's declared capacitance to V-"),
            Rule("outputCapacitance","F",0,1e-3,5e-12,"Explicit physical final-output capacitance to V-"),
            Rule("maximumFrequency","Hz",1e-3,1e12,1e7,"Owner-declared local macro characterization ceiling, not manufacturer-qualified bandwidth")
        });
        public ThreeStageInstrumentationModel(string id,IEnumerable<ParameterSpec> parameters)
        {
            PhysicalAssemblyDocument.Identifier(id,"three-stage instrumentation model");
            Inputs=new InstrumentedInputs(id,Rules,parameters);
            Id=id;
            if(Inputs["minimumSupply"]>=Inputs["maximumSupply"]||2*Inputs["inputHeadroom"]>=Inputs["minimumSupply"]||2*Inputs["outputHeadroom"]>=Inputs["minimumSupply"])
                throw new ArgumentException("Independent instrumentation rail and headroom construction is inconsistent.");
        }
        public double Value(string key) => Inputs[key];
        public ThreeStageInstrumentationModel With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent instrumentation coefficient key required.");
            if(evidence==null||evidence.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference)) throw new ArgumentException("Changed instrumentation coefficient needs explicit UserDefined evidence, never a retained manufacturer's label.");
            var replacement=ParameterSpec.Exact(key,rule.Unit,value,evidence);
            return new ThreeStageInstrumentationModel(Id,Inputs.Export().Select(p=>p.Name==key?replacement:p));
        }
        public void RequireRails(double positive,double negative)
        {
            if(!double.IsFinite(positive)||!double.IsFinite(negative)||Math.Abs(positive)>1000||Math.Abs(negative)>1000)
                throw new ArgumentException("Finite explicit actual instrumentation rails within numerical absolute support required.");
            Range(positive-negative,Value("minimumSupply"),Value("maximumSupply"),"Three-stage actual supply span");
        }
        public void RequireSignalInputs(double plus,double minus,double positive,double negative)
        {
            RequireRails(positive,negative);
            Range(plus,negative+Value("inputHeadroom"),positive-Value("inputHeadroom"),"Three-stage IN+ common-mode support");
            Range(minus,negative+Value("inputHeadroom"),positive-Value("inputHeadroom"),"Three-stage IN- common-mode support");
            Range(plus-minus,-Value("maximumDifferential"),Value("maximumDifferential"),"Three-stage actual input differential");
        }
        public void RequireGainPins(double gainPlus,double gainMinus,double positive,double negative)
        {
            RequireRails(positive,negative);
            Range(gainPlus,negative+Value("inputHeadroom"),positive-Value("inputHeadroom"),"Actual RG1 support; no clamp/protection law is invented");
            Range(gainMinus,negative+Value("inputHeadroom"),positive-Value("inputHeadroom"),"Actual RG2 support; no clamp/protection law is invented");
        }
        public void RequireOutput(double value,double positive,double negative)
        {
            Range(value,negative-1e-9,positive+1e-9,"Actual instrumentation stage output rail support; back-power and rail recovery not retained");
        }
        public double InputError(double plus,double minus,double positive,double negative)
        {
            double common=(plus+minus-positive-negative)*.5;
            return Value("inputOffsetVolts")+common*Math.Pow(10,-Value("cmrrDb")/20);
        }
        public double FrontTarget(double input,double gainTerminal,double inputReferredError,double positive,double negative)
        {
            double span=positive-negative;
            double half=Math.Max(1e-6,span*.5-Value("outputHeadroom"));
            double error=input-gainTerminal+inputReferredError;
            return span*.5+half*Math.Tanh(Value("frontOpenLoopGain")*error/half);
        }
        public double DifferenceTarget(double plusOutput,double minusOutput,double reference,double positive,double negative)
        {
            return Math.Clamp(reference-negative+Value("differenceGain")*(plusOutput-minusOutput)+Value("differenceOffsetVolts"),Value("outputHeadroom"),Math.Max(Value("outputHeadroom"),positive-negative-Value("outputHeadroom")));
        }
        public double Rate(double command,double target,bool front)
        {
            Finite(command,"Instrumentation command state");
            Finite(target,"Instrumentation target state");
            double rate=2*Math.PI*Value(front?"frontPoleHz":"differencePoleHz")*(target-command);
            double slew=Value(front?"frontSlew":"differenceSlew");
            return Math.Clamp(rate,-slew,slew);
        }
        public InstrumentationStagePoint Stage(double command,double terminal,double positive,double negative,bool front)
        {
            return new InstrumentationStagePoint(negative+command,terminal,positive,negative,Value(front?"frontOutputOhms":"outputOhms"),Value(front?"frontCurrentLimit":"outputCurrentLimit"));
        }
        public double IdealExternalResistorGain(double externalOhms)
        {
            if(!double.IsFinite(externalOhms)||externalOhms<=0) throw new ArgumentException("An explicitly positive external gain resistance is required for an ideal reference formula.");
            return Value("differenceGain")*(1+2*Value("feedbackOhms")/externalOhms);
        }
        public void CheckFrequency(double hertz)
        {
            Range(hertz,0,Value("maximumFrequency"),"Declared instrumentation local frequency support");
        }
        public static ThreeStageInstrumentationModel Educational()
        {
            return new ThreeStageInstrumentationModel("instrumentation.three-stage.educational",InstrumentedInputs.Educational(Rules));
        }
        public static AssemblyAnalogEnvelope EducationalPackage()
        {
            string[] order={"RG1","IN-","IN+","V-","REF","OUT","V+","RG2"};
            var pins=new List<AssemblyAnalogPin>();
            double length=.01,width=.0065,height=.004,pitch=.00254;
            for(int number=0;number<order.Length;number++)
            {
                bool first=number<4;
                int column=first?number:7-number;
                double x=(column-1.5)*pitch;
                double side=first?-1:1;
                pins.Add(new AssemblyAnalogPin(order[number],new IsolatedPackagePoint(x,side*width*.5,-height*.2),new IsolatedPackagePoint(x,side*.00381,-height*.5-.005),.00025));
            }
            return new AssemblyAnalogEnvelope("instrumentation.educational-dip8",length,width,height,"Assumed molded insulating DIP housing, independent from the three-stage electrical law","Assumed plated copper-alloy terminals",
                new Provenance(SourceKind.UserDefined,"Explicit educational DIP8 dimensions/pin order; not manufacturer CAD or a commercial ordering code"),pins);
        }
        public string Describe()
        {
            return "Three independent compensated amplifier commands with finite front-end outputs, two actual gain-setting terminals and separate difference-stage output. RG1/RG2 connect only through real external wiring and the retained feedback resistors; no fixed gain resistor or virtual short is inserted. Original stage gains, poles, slew, output resistance/compliance, passive input loading, offset, CMRR and physical terminal capacitances remain independent. Command voltages are macro states, not inferred energy capacitors. Explicit terminal capacitances alone carry electrical field energy. No noise, PSRR spectrum, transistor-level rail-collapse recovery, protection clamps, damage law, manufacturer calibration or safety claim is inferred.";
        }
    }
}
