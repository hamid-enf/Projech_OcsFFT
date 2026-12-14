using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentedLawReceipt
    {
        public string Equation { get; }
        public string Unit { get; }
        public double MaximumAbsoluteResidual { get; private set; }
        public double Seconds { get; private set; }
        public int Observations { get; private set; }
        public InstrumentedLawReceipt(string equation,string unit)
        {
            Equation=equation;
            Unit=unit;
        }
        public void Observe(double residual,double seconds)
        {
            if(!double.IsFinite(residual)||!double.IsFinite(seconds)||seconds<0) throw new ArgumentException("Finite equation receipt required.");
            if(Math.Abs(residual)>MaximumAbsoluteResidual)
            {
                MaximumAbsoluteResidual=Math.Abs(residual);
                Seconds=seconds;
            }
            Observations++;
        }
    }
    public static class InstrumentedInspection
    {
        public static string Contract(InstrumentedExperiment e)
        {
            if(e==null) throw new ArgumentNullException(nameof(e));
            var text=new StringBuilder(InstrumentedIdentity.Description(e.Family)+"\n");
            text.AppendLine("Stable searchable identity: "+InstrumentedIdentity.StableId(e.Family));
            text.AppendLine("Standalone connected fixture. General project placement/stamping is not supplied by this window.");
            text.AppendLine("No manufacturer part, tolerance calibration, mechanical CAD verification or safety certification is claimed.");
            text.AppendLine("Independent physical construction:");
            var p=e.Package;
            text.AppendLine(p.Id+"; length="+N(p.Length)+" m; width="+N(p.Width)+" m; height="+N(p.Height)+" m");
            text.AppendLine("Body: "+p.BodyMaterial+"; leads: "+p.LeadMaterial);
            text.AppendLine("Physical evidence: "+p.Evidence);
            foreach(var pin in p.Pins)
                text.AppendLine("Pin "+pin.Number+" "+pin.Id+": body ["+N(pin.X)+", "+N(pin.Y)+", "+N(pin.Z)+"] m -> exposed ["+N(pin.EndX)+", "+N(pin.EndY)+", "+N(pin.EndZ)+"] m");
            foreach(var inputs in new[] {e.Model,e.Fixture})
            {
                text.AppendLine(inputs.Id);
                var values=inputs.Export().ToDictionary(v=>v.Name,StringComparer.Ordinal);
                foreach(var rule in inputs.Rules)
                {
                    var value=values[rule.Key];
                    text.AppendLine(rule.Key+" = "+N(value.Typ)+" "+rule.Unit+"; support ["+N(rule.Minimum)+", "+N(rule.Maximum)+"]; "+rule.Meaning);
                    text.AppendLine("  Evidence: "+value.Provenance);
                }
            }
            if(e.Connector!=null)
                foreach(var path in e.Connector.Paths)
                {
                    text.AppendLine(path.Id+": contact="+N(path.ContactOhms)+" ohm, lead="+N(path.LeadOhms)+" ohm, Cth="+N(path.ThermalCapacity)+" J/K, Gth="+N(path.AmbientConductance)+" W/K");
                    text.AppendLine("  Independent path evidence: "+path.Evidence);
                }
            if(e.Buck!=null)
            {
                text.AppendLine("Buck fixture terminal contract: VIN is the fixed positive ideal regenerative source; GND is common input/output return; VOUT drives the explicit pulse-selected resistor; EN is held logically high by the fixture. No EN input current or gate-drive power model is declared.");
                text.AppendLine("The inductor and capacitor belong to this educational module's model inventory; representative coil and capacitor graphics are not manufacturer winding/CAD dimensions.");
            }
            text.AppendLine("Full package/pin/path JSON can be edited and applied with strict validation. Changing a package never changes coefficients implicitly.");
            text.AppendLine(CoupledTimeGrid.Describe());
            return text.ToString();
        }
        public static IReadOnlyList<InstrumentedLawReceipt> Inspect(InstrumentedRun run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var e=run.Experiment;
            var f=e.Fixture;
            var p=e.Model;
            var receipts=new Dictionary<string,InstrumentedLawReceipt>(StringComparer.Ordinal);
            void Observe(string equation,string unit,double residual,double seconds)
            {
                if(!receipts.TryGetValue(equation,out var receipt)) receipts.Add(equation,receipt=new InstrumentedLawReceipt(equation,unit));
                receipt.Observe(residual,seconds);
            }
            double accumulatedJoule=0,accumulatedCooling=0;
            var pathHeat=e.Connector==null?Array.Empty<double>():new double[e.Connector.Paths.Count];
            var pathCooling=new double[pathHeat.Length];
            for(int index=1;index<run.Samples.Count;index++)
            {
                var a=run.Samples[index-1];
                var b=run.Samples[index];
                double dt=b.Seconds-a.Seconds;
                if(e.Temperature!=null)
                {
                    double r=e.Temperature.Resistance(b["temperature"]),i=f["sourceV"]/(f["seriesR"]+r);
                    double power=i*i*r,loss=p["thermalConductance"]*(b["temperature"]-b["ambient"]);
                    Observe("material resistance law","ohm",b["resistance"]-r,b.Seconds);
                    Observe("actual divider loop law","A",b["current"]-i,b.Seconds);
                    Observe("actual terminal voltage law","V",b["terminal"]-i*r,b.Seconds);
                    Observe("actual sensing-element Joule heat","W",b["joule"]-power,b.Seconds);
                    Observe("implicit sensing-element thermal law","W",p["heatCapacity"]*(b["temperature"]-a["temperature"])/dt+loss-power,b.Seconds);
                    accumulatedJoule+=dt*power;
                    accumulatedCooling+=dt*loss;
                    double stored=p["heatCapacity"]*(b["temperature"]-run.Samples[0]["temperature"]);
                    Observe("independent cumulative sensing thermal balance","J",accumulatedJoule-accumulatedCooling-stored,b.Seconds);
                }
                else if(e.Photodiode!=null)
                {
                    double v=b["anode"]-f["biasV"],old=a["anode"]-f["biasV"];
                    double ic=p["junctionC"]*(v-old)/dt;
                    double j=e.Photodiode.ConductiveCurrent(v,b["photocurrent"]);
                    Observe("photodiode junction pin polarity","V",b["junction"]-v,b.Seconds);
                    Observe("photodiode conductive law","A",b["conductive-current"]-j,b.Seconds);
                    Observe("photodiode capacitor history law","A",b["capacitor-current"]-ic,b.Seconds);
                    Observe("photodiode actual anode KCL","A",j+ic+b["anode"]/f["loadR"],b.Seconds);
                    Observe("photo carrier collection implicit law","A/s",(b["photocurrent"]-a["photocurrent"])/dt-(e.Photodiode.PhotoTarget(b["incident"])-b["photocurrent"])/p["collectionTau"],b.Seconds);
                    double delta=.5*p["junctionC"]*(v*v-old*old),defect=.5*p["junctionC"]*(v-old)*(v-old);
                    Observe("photodiode capacitor BE identity","J",dt*v*ic-delta-defect,b.Seconds);
                }
                else if(e.Hall!=null)
                {
                    double current=(b["internal-source"]-b["output"])/p["outputOhms"];
                    Observe("Hall ratiometric response equation","V/s",(b["internal-source"]-a["internal-source"])/dt-(e.Hall.Target(b["field"],f["supplyV"])-b["internal-source"])/p["responseTau"],b.Seconds);
                    Observe("Hall actual output resistor law","A",b["output-current"]-current,b.Seconds);
                    Observe("Hall actual output KCL","A",current-b["output"]/f["loadR"]-f["outputC"]*(b["output"]-a["output"])/dt,b.Seconds);
                    Observe("Hall idle supply-power assumption","W",b["idle-power"]-f["supplyV"]*p["supplyAmps"],b.Seconds);
                }
                else if(e.Connector!=null)
                {
                    for(int pathIndex=0;pathIndex<e.Connector.Paths.Count;pathIndex++)
                    {
                        var path=e.Connector.Paths[pathIndex];
                        string id=path.Id;
                        double kelvin=b[id+".temperature"],depth=b["depth"];
                        bool engaged=b["engaged"]==1;
                        double r=e.Connector.Resistance(pathIndex,kelvin,depth,engaged),current=f["sourceV"]/(f["sourceR"]+f["loadR"]+r);
                        double joule=current*current*r,loss=path.AmbientConductance*(kelvin-f["ambientK"]);
                        Observe(id+" independent resistance construction","ohm",b[id+".resistance"]-r,b.Seconds);
                        Observe(id+" actual isolated circuit current","A",b[id+".current"]-current,b.Seconds);
                        Observe(id+" thermal interval equation","W",path.ThermalCapacity*(kelvin-a[id+".temperature"])/dt+loss-joule,b.Seconds);
                        pathHeat[pathIndex]+=dt*joule;
                        pathCooling[pathIndex]+=dt*loss;
                        Observe(id+" independent cumulative thermal identity","J",pathHeat[pathIndex]-pathCooling[pathIndex]-path.ThermalCapacity*(kelvin-f["ambientK"]),b.Seconds);
                    }
                    bool expected=e.Connector.Engaged(a["engaged"]==1,b["depth"]);
                    Observe("connector accepted endpoint contact hysteresis","1",b["engaged"]-(expected?1:0),b.Seconds);
                }
                else if(e.Regulator!=null)
                {
                    bool intervalShutdown=b["interval-shutdown"]==1;
                    double current=e.Regulator.PassCurrent(b["input"],b["output"],intervalShutdown);
                    double watts=e.Regulator.PassHeat(b["input"],b["output"],current);
                    Observe("regulator interval-state continuity","1",b["interval-shutdown"]-a["shutdown"],b.Seconds);
                    Observe("regulator actual pass law","A",b["pass-current"]-current,b.Seconds);
                    Observe("regulator output capacitor KCL","A",current-b["output"]*(1/f["loadR"]+1/p["offOhms"])-f["outputC"]*(b["output"]-a["output"])/dt,b.Seconds);
                    Observe("regulator junction thermal interval law","W",p["heatCapacity"]*(b["junction"]-a["junction"])/dt+(b["junction"]-f["ambientK"])/p["thermalResistance"]-watts,b.Seconds);
                    bool expected=e.Regulator.NextShutdown(intervalShutdown,b["junction"]);
                    Observe("regulator next-interval thermal hysteresis","1",b["shutdown"]-(expected?1:0),b.Seconds);
                }
                else if(e.Buck!=null)
                {
                    bool high=b["high-phase"]==1;
                    double drive=high?f["inputV"]:0,path=e.Buck.PathResistance(high);
                    double current=b["inductor-current"],output=b["output"],load=b["load-resistance"];
                    double previousCurrent=a["inductor-current"],previousOutput=a["output"];
                    double watts=current*current*path;
                    Observe("buck actual switched inductor KVL","V",drive-current*path-output-p["inductance"]*(current-previousCurrent)/dt,b.Seconds);
                    Observe("buck actual output capacitor KCL","A",current-output/load-p["outputC"]*(output-previousOutput)/dt,b.Seconds);
                    Observe("buck actual input switch branch current","A",b["input-current"]-(high?current:0),b.Seconds);
                    Observe("buck actual switch-node voltage","V",b["switch-node"]-drive+current*p[high?"highOhms":"lowOhms"],b.Seconds);
                    Observe("buck actual winding and switch Joule heat","W",b["construction-heat"]-watts,b.Seconds);
                    Observe("buck construction thermal interval law","W",p["heatCapacity"]*(b["construction-temperature"]-a["construction-temperature"])/dt+(b["construction-temperature"]-f["ambientK"])/p["thermalResistance"]-watts,b.Seconds);
                    double magneticDelta=.5*p["inductance"]*(current*current-previousCurrent*previousCurrent);
                    double magneticDefect=.5*p["inductance"]*Math.Pow(current-previousCurrent,2);
                    Observe("buck inductor field implicit-work identity","J",dt*current*(drive-current*path-output)-magneticDelta-magneticDefect,b.Seconds);
                    double capacitorDelta=.5*p["outputC"]*(output*output-previousOutput*previousOutput);
                    double capacitorDefect=.5*p["outputC"]*Math.Pow(output-previousOutput,2);
                    Observe("buck capacitor implicit-work identity","J",dt*output*(current-output/load)-capacitorDelta-capacitorDefect,b.Seconds);
                    if(b["cycle"]!=a["cycle"])
                    {
                        var sampled=e.Buck.SampleControl(a["integrator"],a["output"],f["inputV"]);
                        Observe("buck cycle-boundary sampled PI duty","1",b["duty"]-sampled.AppliedDuty,b.Seconds);
                        Observe("buck cycle-boundary conditional antiwindup state","1",b["integrator"]-sampled.IntegratorDuty,b.Seconds);
                        Observe("buck cycle counter advances exactly one","1",b["cycle"]-a["cycle"]-1,b.Seconds);
                    }
                    else
                    {
                        Observe("buck duty held constant inside cycle","1",b["duty"]-a["duty"],b.Seconds);
                        Observe("buck integrator held constant inside cycle","1",b["integrator"]-a["integrator"],b.Seconds);
                    }
                }
                else
                {
                    var m=e.Amplifier;
                    double target=m.Target(b["plus"],b["minus"],b["reference"],f["negativeRail"],f["positiveRail"]);
                    double first=m.NextFirst(a["first-state"],target,dt),second=m.NextSecond(a["second-state"],first,dt);
                    double current=m.OutputCurrent(second,b["output"]);
                    bool feedback=e.Family==InstrumentedFamily.HighSpeedAmplifier;
                    double fb=feedback?(b["output"]-b["minus"])/f["feedbackR"]:0;
                    Observe("amplifier finite gain / CMRR / reference target","V",b["target"]-target,b.Seconds);
                    Observe("amplifier implicit first pole / slew law","V",b["first-state"]-first,b.Seconds);
                    Observe("amplifier implicit independent second pole","V",b["second-state"]-second,b.Seconds);
                    Observe("amplifier actual limited output current law","A",b["output-current"]-current,b.Seconds);
                    Observe("amplifier loaded output KCL","A",current-b["output"]/f["loadR"]-fb-f["outputC"]*(b["output"]-a["output"])/dt,b.Seconds);
                    double source=e.Pulse(a.Seconds+dt*.5)?f["plusHigh"]:f["plusLow"];
                    Observe("amplifier actual loaded noninverting input","A",(source-b["plus"])/f["plusSourceR"]-m.InputCurrent(b["plus"]),b.Seconds);
                    double minusRs=feedback?f["groundR"]+f["minusSourceR"]:f["minusSourceR"];
                    Observe("amplifier actual loaded inverting input","A",(f["minusSource"]-b["minus"])/minusRs+fb-m.InputCurrent(b["minus"]),b.Seconds);
                }
            }
            return Array.AsReadOnly(receipts.Values.ToArray());
        }
        public static string Describe(InstrumentedRun run)
        {
            var text=new StringBuilder("Constitutive and accepted-method equation receipts, independently re-evaluated from retained state histories.\n");
            text.AppendLine("Small residuals only confirm these equations and bookkeeping, NOT model accuracy, convergence, manufacturer calibration, stability or certified safety.");
            text.AppendLine("equation | unit | max absolute residual | endpoint time | interval observations");
            foreach(var receipt in Inspect(run))
                text.AppendLine(receipt.Equation+" | "+receipt.Unit+" | "+N(receipt.MaximumAbsoluteResidual)+" | "+N(receipt.Seconds)+" | "+receipt.Observations);
            text.AppendLine("Initial state is excluded from interval equation checks; endpoint events are not claimed to be continuously localized.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
