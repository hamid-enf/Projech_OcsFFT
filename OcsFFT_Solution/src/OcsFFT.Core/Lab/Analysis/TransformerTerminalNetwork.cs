using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class TransformerTerminalNetwork
    {
        public static ComponentInstanceId Id(ComponentInstanceId owner,string suffix)
        {
            if(owner.IsEmpty||string.IsNullOrWhiteSpace(suffix)) throw new ArgumentException("Explicit transformer primitive identity required.");
            return new ComponentInstanceId("$transformer."+owner.Value+"."+suffix);
        }
        public static IReadOnlyList<LabElement> Create(ComponentInstanceId owner,TransformerConstruction construction,IReadOnlyList<NetId> dots,IReadOnlyList<NetId> ends)
        {
            if(owner.IsEmpty||construction==null||dots==null||ends==null||dots.Count!=construction.WindingCount||ends.Count!=dots.Count)
                throw new ArgumentException("Complete transformer physical terminal binding required.");
            if(dots.Any(n=>n.IsEmpty)||ends.Any(n=>n.IsEmpty)) throw new ArgumentException("No missing transformer terminal may be grounded implicitly.");
            var result=new List<LabElement>();
            Add(result,owner,"core-loss",ElementKind.Resistor,dots[0],ends[0],construction.Parameter("coreLossResistance"));
            for(int i=0;i<dots.Count;i++)
            {
                var capacitance=construction.Parameter(TransformerConstruction.Key(i,"selfCapacitance"));
                if(capacitance.Typ>0) Add(result,owner,"w"+(i+1)+"-cap",ElementKind.Capacitor,dots[i],ends[i],capacitance);
                if(i>0&&construction.Value("interwindingCapacitance")>0)
                    Add(result,owner,"inter-1-"+(i+1),ElementKind.Capacitor,dots[0],dots[i],construction.Parameter("interwindingCapacitance"));
            }
            return result.AsReadOnly();
        }
        private static void Add(List<LabElement> result,ComponentInstanceId owner,string suffix,ElementKind kind,NetId a,NetId b,ParameterSpec input)
        {
            var parameter=ParameterSpec.Exact(kind==ElementKind.Resistor?"R":"C",kind==ElementKind.Resistor?"ohm":"F",input.Typ,input.Provenance);
            result.Add(new LabElement(Id(owner,suffix),kind,a,b,parameter));
        }
        public static void RequireInventory(ComponentInstanceId owner,TransformerConstruction construction,IReadOnlyList<NetId> dots,IReadOnlyList<NetId> ends,IList<LabElement> elements)
        {
            if(elements==null) throw new ArgumentNullException(nameof(elements));
            var expected=Create(owner,construction,dots,ends);
            var actual=elements.Where(e=>e!=null&&e.Owner.Value.StartsWith("$transformer."+owner.Value+".",StringComparison.Ordinal)).ToList();
            if(actual.Count!=expected.Count) throw new ArgumentException("Transformer terminal parasitic/loss inventory differs from its retained construction.");
            foreach(var branch in expected)
            {
                var matches=actual.Where(e=>e.Owner==branch.Owner).ToList();
                if(matches.Count!=1) throw new ArgumentException("Missing or duplicate transformer terminal primitive: "+branch.Owner);
                var e=matches[0];
                if(e.Kind!=branch.Kind||e.NetA!=branch.NetA||e.NetB!=branch.NetB||e.Primary?.Typ!=branch.Primary.Typ||e.Primary?.Unit!=branch.Primary.Unit)
                    throw new ArgumentException("Transformer terminal equivalent differs from retained terminals/coefficient: "+branch.Owner);
            }
        }
        public static void RequireAccepted(ComponentInstanceId owner,TransformerConstruction construction,IReadOnlyList<NetId> dots,IReadOnlyList<NetId> ends,TransientResult accepted)
        {
            if(accepted?.Ok!=true||accepted.Time.Length==0||accepted.BranchStates==null) throw new ArgumentException("Accepted transformer branch publication required.");
            double time=accepted.Time.Last();
            foreach(var expected in Create(owner,construction,dots,ends))
            {
                var matches=accepted.BranchStates.Where(s=>s.Owner==expected.Owner).ToList();
                if(matches.Count!=1) throw new ArgumentException("Missing/duplicate accepted transformer loss/capacitive branch.");
                var s=matches[0];
                if(s.PhysicalSeconds!=time||s.TerminalA!=expected.NetA||s.TerminalB!=expected.NetB||s.Kind!=expected.Kind||!s.IsCurrentDetermined)
                    throw new ArgumentException("Accepted transformer terminal equivalent is stale or differs from its retained binding.");
                if(expected.Kind==ElementKind.Resistor)
                {
                    double expectedCurrent=s.VoltageAminusB/expected.Primary.Typ;
                    if(Math.Abs(s.CurrentAtoBAmps-expectedCurrent)>1e-12+1e-8*Math.Abs(expectedCurrent)||s.AbsorbedPowerWatts<0)
                        throw new ArgumentException("Accepted transformer terminal core-loss resistor does not close to V/R.");
                }
                else
                {
                    double energy=.5*expected.Primary.Typ*s.VoltageAminusB*s.VoltageAminusB;
                    if(!s.IsStorage||Math.Abs(s.StoredEnergyJoules-energy)>1e-18+1e-8*Math.Abs(energy))
                        throw new ArgumentException("Accepted transformer terminal C lacks its actual electric-field energy.");
                }
            }
        }
    }
}
