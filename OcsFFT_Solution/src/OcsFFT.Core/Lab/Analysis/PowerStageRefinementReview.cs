using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageRefinementReview
    {
        public IReadOnlyList<DielectricRefinementPair> ContinuousPairs { get; }
        public IReadOnlyList<GeneralIcDiscretePair> DiscretePairs { get; }
        public int MatchedEndpoints { get; }
        public int UnmatchedCoarseEndpoints { get; }
        public double CoarseMaximumInterval { get; }
        public double FineMaximumInterval { get; }
        public double SourceWorkDifference { get; }
        public double LoadWorkDifference { get; }
        public double FieldIncrementDifference { get; }
        public double MethodDefectDifference { get; }
        public bool ActualStepReduced => FineMaximumInterval<CoarseMaximumInterval-1e-15;
        public PowerStageRefinementReview(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,PowerStagePorts finePorts)
        {
            if(coarse==null||fine==null||finePorts==null||fine.MaximumStep>=coarse.MaximumStep)
                throw new ArgumentException("Retained same-document smaller-requested-step pair required; this report never launches a solve.");
            if(PhysicalAssemblyJson.Write(coarse.Document)!=PhysicalAssemblyJson.Write(fine.Document))
                throw new ArgumentException("Actual full circuit, initial states, source timelines, coefficients, packages and attribution must match exactly.");
            double tolerance=Math.Max(1e-15,Math.Max(coarse.Samples.Last().Seconds,fine.Samples.Last().Seconds)*1e-12);
            if(Math.Abs(coarse.Samples.Last().Seconds-fine.Samples.Last().Seconds)>tolerance)
                throw new ArgumentException("Actual accepted coverage ends must match before cumulative work is compared.");
            var coarsePorts=new PowerStagePorts(coarse,finePorts.OutputPositive,finePorts.OutputNegative,finePorts.LoadComponent,finePorts.SourceComponents,
                finePorts.PhaseANode,finePorts.PhaseBNode,finePorts.Period,finePorts.WindowStart,finePorts.WindowEnd);
            var cReview=new PowerStageReview(coarse,coarsePorts);
            var fReview=new PowerStageReview(fine,finePorts);
            var continuous=new List<DielectricRefinementPair>();
            var discrete=new List<GeneralIcDiscretePair>();
            int cursor=0,matched=0;
            foreach(var c in cReview.Points)
            {
                while(cursor<fReview.Points.Count-1&&fReview.Points[cursor].End<c.End-tolerance) cursor++;
                var f=fReview.Points[cursor];
                if(Math.Abs(c.End-f.End)>tolerance) continue;
                matched++;
                void Pair(string key,string unit,double cv,double fv,double floor)
                    => continuous.Add(new DielectricRefinementPair(c.End,f.End,key,unit,cv,fv,floor));
                Pair("output","V",c.OutputVolts,f.OutputVolts,1e-8);
                Pair("load-current","A",c.LoadAmps,f.LoadAmps,1e-10);
                Pair("load-power","W",c.LoadWatts,f.LoadWatts,1e-10);
                Pair("maximum-junction","K",c.MaximumJunctionKelvin,f.MaximumJunctionKelvin,1e-7);
                Pair("external-capacitors","J",c.ExternalCapacitorEnergy,f.ExternalCapacitorEnergy,1e-15);
                Pair("magnetic-field","J",c.ExternalInductorEnergy,f.ExternalInductorEnergy,1e-15);
                var cSample=coarse.Samples.First(p=>Math.Abs(p.Seconds-c.End)<=tolerance);
                var fSample=fine.Samples.First(p=>Math.Abs(p.Seconds-f.End)<=tolerance);
                foreach(var node in coarse.Document.Nodes)
                    Pair("node."+node.Id,"V",cSample.NodeVolts[node.Id],fSample.NodeVolts[node.Id],1e-8);
                foreach(var part in coarse.Document.Components)
                {
                    if(part.Primitive==Domain.AssemblyPrimitive.Inductor)
                        Pair(part.Id+".inductor-current","A",cSample.NextMemory.Get(part.Id+".inductor-current"),fSample.NextMemory.Get(part.Id+".inductor-current"),1e-10);
                    if(part.Analog?.Transformer!=null)
                        for(int winding=0;winding<part.Analog.Transformer.WindingCount;winding++)
                            Pair(part.Id+".winding."+winding,"A",cSample.State(coarse.Layout,part,"winding-"+winding),fSample.State(fine.Layout,part,"winding-"+winding),1e-10);
                    if(part.Analog?.GeneralIc==null) continue;
                    foreach(string key in new[] {"powered","shutdown","driven","requested","pending","pending-word"})
                        discrete.Add(new GeneralIcDiscretePair(c.End,f.End,part.Id+"."+key,cSample.NextMemory.Get(GeneralIcHybrid.Key(part.Id,key)),fSample.NextMemory.Get(GeneralIcHybrid.Key(part.Id,key))));
                    Pair(part.Id+".junction","K",cSample.State(coarse.Layout,part,GeneralIcModel.Junction),fSample.State(fine.Layout,part,GeneralIcModel.Junction),1e-7);
                }
            }
            if(matched==0) throw new ArgumentException("No shared actual accepted endpoint exists in selected windows; interpolation is not substituted.");
            var cEnergy=new PowerStageEnergyLedger(coarse,coarsePorts);
            var fEnergy=new PowerStageEnergyLedger(fine,finePorts);
            ContinuousPairs=continuous.AsReadOnly();
            DiscretePairs=discrete.AsReadOnly();
            MatchedEndpoints=matched;
            UnmatchedCoarseEndpoints=cReview.Points.Count-matched;
            CoarseMaximumInterval=cReview.Points.Max(p=>p.Step);
            FineMaximumInterval=fReview.Points.Max(p=>p.Step);
            SourceWorkDifference=fReview.SourceEmfWork-cReview.SourceEmfWork;
            LoadWorkDifference=fReview.LoadWork-cReview.LoadWork;
            FieldIncrementDifference=fEnergy.FieldIncrement-cEnergy.FieldIncrement;
            MethodDefectDifference=fEnergy.MethodDefect-cEnergy.MethodDefect;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual same-document discrete power-stage refinement\n");
            text.AppendLine("Matched / unmatched coarse endpoints = "+MatchedEndpoints+" / "+UnmatchedCoarseEndpoints+"; actual maximum intervals coarse/fine = "+N(CoarseMaximumInterval)+" / "+N(FineMaximumInterval)+" s");
            text.AppendLine("Actual maximum step reduced = "+ActualStepReduced+"; exact hybrid memory disagreements = "+DiscretePairs.Count(p=>!p.Agrees));
            text.AppendLine("Fine minus coarse source/load work = "+N(SourceWorkDifference)+" / "+N(LoadWorkDifference)+" J; field-increment/BE-defect differences = "+N(FieldIncrementDifference)+" / "+N(MethodDefectDifference)+" J");
            text.AppendLine("Continuous differences retain independent dimensional comparison floors; word differences are exact integers, not normalized analog error. Matching endpoints cannot establish hidden switching crossings or manufacturer fidelity. Requested step reduction can be masked by existing model/event caps; no false added-resolution claim is made.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("kind,quantity,unit,coarse_s,fine_s,coarse,fine\n");
            foreach(var p in ContinuousPairs)
                text.AppendLine(string.Join(",","continuous",InstrumentationComplexSystem.Quote(p.Quantity),p.Unit,N(p.CoarseSeconds),N(p.FineSeconds),N(p.Coarse),N(p.Fine)));
            foreach(var p in DiscretePairs)
                text.AppendLine(string.Join(",","exact-discrete",InstrumentationComplexSystem.Quote(p.Quantity),"integer",N(p.CoarseSeconds),N(p.FineSeconds),N(p.Coarse),N(p.Fine)));
            return text.ToString();
        }
    }
}
