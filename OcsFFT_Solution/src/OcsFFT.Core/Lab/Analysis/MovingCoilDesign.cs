using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum MovingCoilExperiment { Pulse, AlternatingDrive, RingDown, HotCoil, WeakMotor, StiffSuspension, AcousticLoad, AmbientPulse, WeakSource }
    public sealed class MovingCoilDesign
    {
        public MovingCoilModel Model { get; }
        public MovingCoilExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("sourceVolts","V",-100,100,1,"Actual finite source EMF, not forced coil voltage/current"),
            Rule("sourceOhms","ohm",.001,1e8,.2,"Electrical source internal resistance"),
            Rule("loadOhms","ohm",1,1e14,1e8,"External terminal bleed load"),
            Rule("reservoirFarads","F",1e-12,.1,1e-9,"Actual external terminal reservoir"),
            Rule("initialVolts","V",-100,100,0,"Explicit terminal field initialization"),
            Rule("ambientKelvin","K",100,1000,298.15,"Prescribed chamber temperature"),
            Rule("pulseKelvin","K",100,1000,330,"Prescribed chamber pulse plateau"),
            Rule("eventFraction","1",.05,.6,.1,"First electrical/chamber event fraction"),
            Rule("recoveryFraction","1",.2,.95,.5,"Electrical/chamber restoration fraction"),
            Rule("halfPeriod","s",1e-6,1,.002,"Alternating source dwell, not actual diaphragm period"),
            Rule("duration","s",1e-5,1,.02,"Actual electromechanical observation window"),
            Rule("maximumStep","s",1e-8,.01,5e-6,"Common electrical/mechanical/thermal integration cap"),
            Rule("bodyLength","m",.01,.3,.065,"Fixed basket envelope length"),
            Rule("bodyWidth","m",.01,.3,.065,"Fixed basket envelope width"),
            Rule("bodyHeight","m",.003,.1,.025,"Fixed basket/magnet envelope depth"),
            Rule("leadReach","m",.001,.03,.006,"Fixed electrical terminal reach"),
            Rule("leadRadius","m",.00005,.002,.0005,"Fixed electrical terminal radius")
        });
        public MovingCoilDesign(MovingCoilModel model,MovingCoilExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Exact independent moving-coil experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("moving-coil-circuit."+experiment,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered actual source event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Bounded common integration step/window required.");
            if(V("halfPeriod")<4*Step||Duration/V("halfPeriod")>256) throw new ArgumentException("Bounded source dwell inventory resolving shared step required.");
            if(Math.Abs(V("sourceVolts"))>model.V("maximumVolts")||Math.Abs(V("initialVolts"))>model.V("maximumVolts")) throw new ArgumentException("Explicit electrical source/field outside support.");
            model.RequireAmbient(V("ambientKelvin"));
            model.RequireAmbient(V("pulseKelvin"));
            if(V("leadRadius")*8>=V("bodyWidth")) throw new ArgumentException("Distinct fixed electrical lead geometry required.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact circuit units required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public MovingCoilDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing moving-coil circuit coefficient required.");
            return new MovingCoilDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static MovingCoilDesign Educational(MovingCoilExperiment experiment=MovingCoilExperiment.Pulse)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent voice-coil circuit; no manufacturer sensitivity, impedance or SPL calibration");
            var model=MovingCoilModel.Educational();
            if(experiment==MovingCoilExperiment.RingDown) model=model.With("initialPosition",.001,evidence);
            if(experiment==MovingCoilExperiment.HotCoil) model=model.With("initialKelvin",350,evidence);
            if(experiment==MovingCoilExperiment.WeakMotor) model=model.With("forceFactor",1,evidence);
            if(experiment==MovingCoilExperiment.StiffSuspension) model=model.With("cubicStiffness",1e10,evidence);
            if(experiment==MovingCoilExperiment.AcousticLoad) model=model.With("acousticDamping",2,evidence);
            var design=new MovingCoilDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==MovingCoilExperiment.WeakSource) design=design.With("sourceOhms",10,evidence);
            return design;
        }
    }
}
