using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceThermalRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double LeadJoules { get; }
        public double JunctionJoules { get; }
        public double InsulationJoules { get; }
        public double SensibleJoules { get; }
        public double ExportJoules { get; }
        public double StoredEntropy { get; }
        public double JouleEntropy { get; }
        public double ContactEntropy { get; }
        public double ChamberEntropy { get; }
        public double MethodEntropy { get; }
        public double EnergyResidual => SensibleJoules+ExportJoules-LeadJoules-JunctionJoules-InsulationJoules;
        public double EntropyResidual => StoredEntropy+ChamberEntropy-JouleEntropy-ContactEntropy-MethodEntropy;
        internal ShuntReferenceThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(candidate=>candidate.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            var p=new ShuntReferenceInterval(run,component,endpoint).Reconstructed;
            double old=run.Samples[endpoint-1].State(run.Layout,part,ShuntReferenceModel.Temperature);
            Seconds=run.Samples[endpoint].Seconds;
            Step=p.Step;
            Kelvin=p.Kelvin;
            Ambient=p.Ambient;
            LeadJoules=Step*p.LeadHeat;
            JunctionJoules=Step*p.JunctionHeat;
            InsulationJoules=Step*p.InsulationHeat;
            SensibleJoules=p.ThermalIncrement;
            ExportJoules=p.AmbientWork;
            StoredEntropy=m.V("thermalCapacity")*Math.Log(Kelvin/old);
            JouleEntropy=(LeadJoules+JunctionJoules+InsulationJoules)/Kelvin;
            ChamberEntropy=ExportJoules/Ambient;
            ContactEntropy=Step*m.V("ambientConductance")*(Kelvin-Ambient)*(Kelvin-Ambient)/(Kelvin*Ambient);
            MethodEntropy=StoredEntropy-SensibleJoules/Kelvin;
        }
    }
    public sealed class ShuntReferenceThermalReview
    {
        public IReadOnlyList<ShuntReferenceThermalRow> Rows { get; }
        public ShuntReferenceThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial thermal window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ShuntReferenceThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual avalanche-shunt single-die thermal and entropy bookkeeping\n");
            text.AppendLine("Lead / junction / insulation heat "+N(Rows.Sum(p=>p.LeadJoules))+" / "+N(Rows.Sum(p=>p.JunctionJoules))+" / "+N(Rows.Sum(p=>p.InsulationJoules))+" J");
            text.AppendLine("Sensible change / signed chamber export "+N(Rows.Sum(p=>p.SensibleJoules))+" / "+N(Rows.Sum(p=>p.ExportJoules))+" J; energy residual "+N(Rows.Sum(p=>p.EnergyResidual))+" J");
            text.AppendLine("Stored die / chamber entropy "+N(Rows.Sum(p=>p.StoredEntropy))+" / "+N(Rows.Sum(p=>p.ChamberEntropy))+" J/K");
            text.AppendLine("Joule / contact production "+N(Rows.Sum(p=>p.JouleEntropy))+" / "+N(Rows.Sum(p=>p.ContactEntropy))+" J/K");
            text.AppendLine("Discrete sensible entropy term "+N(Rows.Sum(p=>p.MethodEntropy))+" J/K; entropy residual "+N(Rows.Sum(p=>p.EntropyResidual))+" J/K");
            text.AppendLine("Constant thermal capacity gives deltaS=C*ln(T/Told). Contact production uses actual endpoint die and midpoint prescribed chamber temperatures; signed chamber export may be negative while contact production remains nonnegative. The sensible BE entropy term is numerical, not an additional physical heat source. This lump does not resolve junction hot spots, lead temperature, package gradients, phonon transport, thermal fatigue or damage. The external source's own thermal reservoirs are outside this component review.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,die_K,chamber_K,lead_J,junction_J,insulation_J,sensible_J,export_J,stored_entropy_J_per_K,chamber_entropy_J_per_K,joule_entropy_J_per_K,contact_entropy_J_per_K,BE_entropy_J_per_K,energy_residual_J,entropy_residual_J_per_K\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.Kelvin),N(p.Ambient),N(p.LeadJoules),N(p.JunctionJoules),N(p.InsulationJoules),N(p.SensibleJoules),N(p.ExportJoules),N(p.StoredEntropy),N(p.ChamberEntropy),N(p.JouleEntropy),N(p.ContactEntropy),N(p.MethodEntropy),N(p.EnergyResidual),N(p.EntropyResidual)));
            return text.ToString();
        }
    }
}
