using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class PassiveEffectResult
    {
        public string Effect { get; internal set; }
        public string Failure { get; internal set; }
        public AcPoint? WithoutEffect { get; internal set; }
        public double ComplexDeltaVolts { get; internal set; }
        public double RelativeComplexChangePercent { get; internal set; }
        public double MagnitudeChangePercent { get; internal set; }
        public double PhaseChangeDegrees { get; internal set; }
    }
    public sealed class PassiveEffectReport
    {
        public ComponentInstanceId Component { get; internal set; }
        public AcPoint Baseline { get; internal set; }
        public IReadOnlyList<PassiveEffectResult> Effects { get; internal set; }
    }
    /// <summary>One-at-a-time AC ablation at a declared frequency and ambient.
    /// Differences are coupled sensitivity indicators, NOT additive physical
    /// error contributions, tolerances, calibration or an accuracy percentage.</summary>
    public static class PassiveEffectAnalysis
    {
        public static PassiveEffectReport Analyze(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,ComponentInstanceId selected,
            double frequency,double ambient,NetId measured,NetId reference,IList<DiodeElement> diodes=null,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations=null)
        {
            if(graph==null||primitives==null||values==null) throw new ArgumentNullException();
            PartValue value;
            if(!values.TryGet(selected,out value)||value.Passive==null||value.Passive.Ideal)
                throw new ArgumentException("Select a configured nonideal R/C/L part for the effect report.");
            bool present=false; foreach(var e in primitives) if(e!=null&&e.Owner==selected&&e.Kind==value.Passive.Kind) present=true;
            if(!present) throw new ArgumentException("Selected passive must be present as an unexpanded primitive.");
            var baseline=PassiveNetwork.Compile(graph,primitives,values,ambient);
            var variants=new List<KeyValuePair<string,PassiveModel>>(); var model=value.Passive;
            foreach(string effect in new[]{"seriesR","seriesL","parallelC","parallelR","absorption","tcr","temperature","conductor ambient","nonlinear storage","all ideal"})
            {
                if(effect=="nonlinear storage"&&model.NonlinearStorage==null) continue;
                if(effect=="temperature"&&model.Temperature==null) continue;
                if(effect=="conductor ambient"&&(model.Winding==null||model.Winding["resistivityAlpha"].Typ==0)&&(model.Construction==null||model.Construction["resistivityAlpha"].Typ==0)) continue;
                if(effect=="absorption"&&model["absorptionC"].Typ==0) continue;
                if(effect!="nonlinear storage"&&effect!="temperature"&&effect!="conductor ambient"&&effect!="absorption"&&effect!="all ideal"&&model[effect].Typ==0) continue;
                var coefficients=new Dictionary<string,ParameterSpec>();
                foreach(string key in PassiveModel.Keys)
                {
                    var p=model[key]; bool remove=effect=="all ideal"||effect==key||(effect=="absorption"&&key.StartsWith("absorption",StringComparison.Ordinal));
                    coefficients.Add(key,remove?ParameterSpec.Exact(key,p.Unit,0,new Provenance(SourceKind.UserDefined,"Exact counterfactual coefficient removal for AC ablation; original document unchanged")):p);
                }
                var retainedDoubleLayer=effect=="all ideal"||effect=="seriesR"||effect=="parallelR"?null:model.DoubleLayer;
                var retainedOxide=effect=="all ideal"||effect=="seriesR"||effect=="parallelR"?null:model.Oxide;
                var retainedLayered=effect=="all ideal"||effect=="seriesR"||effect=="temperature"||effect=="nonlinear storage"?null:model.Layered;
                var retainedFilm=effect=="all ideal"||effect=="seriesR"?null:model.FilmRoll;
                var retainedConstruction=effect=="all ideal"||effect=="seriesR"?null:model.Construction;
                if(effect=="conductor ambient"&&retainedConstruction!=null)
                    retainedConstruction=retainedConstruction.With("resistivityAlpha",0,new Provenance(SourceKind.UserDefined,"Counterfactual removes explicit conductor ambient alpha only"));
                var retainedWinding=effect=="all ideal"||effect=="seriesR"?null:model.Winding;
                if(effect=="conductor ambient"&&model.Winding!=null)
                    retainedWinding=model.Winding.With("resistivityAlpha",0,new Provenance(SourceKind.UserDefined,
                        "Explicit counterfactual removal of winding ambient resistivity coefficient; geometry/reference DCR unchanged"));
                var retainedTuning=effect=="all ideal"||effect=="seriesR"&&model.Tuning?.Law==MechanicalTuningKind.InsertedCoreInductor?null:model.Tuning;
                variants.Add(new KeyValuePair<string,PassiveModel>(effect,new PassiveModel(model.Kind,model.Technology,effect=="all ideal",coefficients,
                    effect=="all ideal"?null:model.Thermal,effect=="all ideal"||effect=="temperature"?null:model.Temperature,effect=="all ideal"||effect=="nonlinear storage"?null:model.NonlinearStorage,effect!="all ideal"&&model.LeakageAcrossPrimary,retainedTuning,retainedWinding,retainedFilm,retainedLayered,retainedOxide,retainedDoubleLayer,retainedConstruction)));
            }
            int branches=0; foreach(var e in baseline.Elements) if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor) branches++;
            double order=baseline.Graph.Nets.Count+branches;
            if((variants.Count+1)*order*order*order*(diodes!=null&&diodes.Count>0?100:2)>2e8) throw new ArgumentException("AC effect report exceeds bounded dense-solve budget; simplify the circuit.");
            AssemblyFailure failure; string detail;
            var point=AcAnalysis.AtFrequency(new List<LabElement>(BiasedAcCircuit.Create(baseline.Graph,baseline.Elements,diodes,baseline.StorageBindings).Elements),baseline.Graph,frequency,measured,reference,out failure,out detail,excitations);
            if(!point.HasValue) throw new ArgumentException("Baseline AC solve refused: "+detail);
            var results=new List<PassiveEffectResult>();
            foreach(var variant in variants)
            {
                var row=new PassiveEffectResult {Effect=variant.Key,RelativeComplexChangePercent=double.NaN,MagnitudeChangePercent=double.NaN,PhaseChangeDegrees=double.NaN};
                try
                {
                    var changed=new ValueMap();
                    foreach(var id in values.Ids) { PartValue current; if(values.TryGet(id,out current)) changed.Set(id,id==selected?new PartValue(value.Primary,null,null,variant.Value,value.SourceDefinition,value.Junction):current); }
                    var network=PassiveNetwork.Compile(graph,primitives,changed,ambient);
                    row.WithoutEffect=AcAnalysis.AtFrequency(new List<LabElement>(BiasedAcCircuit.Create(network.Graph,network.Elements,diodes,network.StorageBindings).Elements),network.Graph,frequency,measured,reference,out failure,out detail,excitations);
                    if(!row.WithoutEffect.HasValue) row.Failure=detail;
                    else
                    {
                        var v=row.WithoutEffect.Value; double real=v.Real-point.Value.Real,imag=v.Imaginary-point.Value.Imaginary;
                        row.ComplexDeltaVolts=Math.Sqrt(real*real+imag*imag);
                        if(point.Value.Magnitude>1e-15)
                        {
                            row.RelativeComplexChangePercent=100*row.ComplexDeltaVolts/point.Value.Magnitude;
                            row.MagnitudeChangePercent=100*(v.Magnitude/point.Value.Magnitude-1);
                        }
                        if(v.Magnitude>1e-15&&point.Value.Magnitude>1e-15)
                        { double phase=v.PhaseDegrees-point.Value.PhaseDegrees; row.PhaseChangeDegrees=(phase+540)%360-180; }
                    }
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { row.Failure=ex.Message; }
                results.Add(row);
            }
            results.Sort((a,b)=>b.ComplexDeltaVolts.CompareTo(a.ComplexDeltaVolts));
            return new PassiveEffectReport {Component=selected,Baseline=point.Value,Effects=results.AsReadOnly()};
        }
    }
}
