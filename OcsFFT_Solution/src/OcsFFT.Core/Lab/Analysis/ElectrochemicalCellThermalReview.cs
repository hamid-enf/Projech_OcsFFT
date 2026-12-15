using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellThermalRow
    {
        public double Seconds { get; }
        public double SeriesJoules { get; }
        public double FastJoules { get; }
        public double SlowJoules { get; }
        public double InsulationJoules { get; }
        public double SensibleJoules { get; }
        public double AmbientJoules { get; }
        public double StoredEntropy { get; }
        public double ChamberEntropy { get; }
        public double JouleEntropy { get; }
        public double ContactEntropy { get; }
        public double MethodEntropy { get; }
        public double Heat => SeriesJoules+FastJoules+SlowJoules+InsulationJoules;
        public double EnergyResidual => SensibleJoules+AmbientJoules-Heat;
        public double EntropyResidual => StoredEntropy+ChamberEntropy-JouleEntropy-ContactEntropy-MethodEntropy;
        internal ElectrochemicalCellThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=new ElectrochemicalCellInterval(run,component,endpoint).Reconstructed;
            double old=run.Samples[endpoint-1].State(run.Layout,part,ElectrochemicalCellModel.Temperature);
            Seconds=run.Samples[endpoint].Seconds;
            SeriesJoules=p.Step*p.SeriesHeat;
            FastJoules=p.Step*p.FastHeat;
            SlowJoules=p.Step*p.SlowHeat;
            InsulationJoules=p.Step*p.InsulationHeat;
            SensibleJoules=p.ThermalIncrement;
            AmbientJoules=p.AmbientWork;
            StoredEntropy=m.V("thermalCapacity")*Math.Log(p.Kelvin/old);
            ChamberEntropy=AmbientJoules/p.Ambient;
            JouleEntropy=Heat/p.Kelvin;
            ContactEntropy=p.Step*m.V("ambientConductance")*(p.Kelvin-p.Ambient)*(p.Kelvin-p.Ambient)/(p.Kelvin*p.Ambient);
            MethodEntropy=StoredEntropy-SensibleJoules/p.Kelvin;
        }
    }
    public sealed class ElectrochemicalCellThermalReview
    {
        public IReadOnlyList<ElectrochemicalCellThermalRow> Rows { get; }
        public ElectrochemicalCellThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial cell thermal window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ElectrochemicalCellThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual cell irreversible heat and lumped thermal entropy\n");
            text.AppendLine("Series / fast relaxation / slow relaxation / insulation heat "+N(Rows.Sum(p=>p.SeriesJoules))+" / "+N(Rows.Sum(p=>p.FastJoules))+" / "+N(Rows.Sum(p=>p.SlowJoules))+" / "+N(Rows.Sum(p=>p.InsulationJoules))+" J");
            text.AppendLine("Sensible increment / chamber export "+N(Rows.Sum(p=>p.SensibleJoules))+" / "+N(Rows.Sum(p=>p.AmbientJoules))+" J; energy residual "+N(Rows.Sum(p=>p.EnergyResidual))+" J");
            text.AppendLine("Stored / chamber / Joule / contact / discrete sensible entropy "+N(Rows.Sum(p=>p.StoredEntropy))+" / "+N(Rows.Sum(p=>p.ChamberEntropy))+" / "+N(Rows.Sum(p=>p.JouleEntropy))+" / "+N(Rows.Sum(p=>p.ContactEntropy))+" / "+N(Rows.Sum(p=>p.MethodEntropy))+" J/K");
            text.AppendLine("Entropy residual "+N(Rows.Sum(p=>p.EntropyResidual))+" J/K");
            text.AppendLine("OCV is temperature independent, so no reversible entropic heat is guessed. The discrete sensible entropy term and chemical/polarization BE defects are numerical, not additional physical heating. Signed chamber export may reverse while finite-contact entropy production remains nonnegative. This constant-capacity lump omits spatial gradients, phase changes, side reactions, gas, thermal runaway and damage; it does not certify battery safety or chemical thermodynamics.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,series_J,fast_J,slow_J,insulation_J,sensible_J,ambient_J,stored_entropy_J_K,chamber_entropy_J_K,joule_entropy_J_K,contact_entropy_J_K,BE_entropy_J_K,energy_residual_J,entropy_residual_J_K\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.SeriesJoules),N(p.FastJoules),N(p.SlowJoules),N(p.InsulationJoules),N(p.SensibleJoules),N(p.AmbientJoules),N(p.StoredEntropy),N(p.ChamberEntropy),N(p.JouleEntropy),N(p.ContactEntropy),N(p.MethodEntropy),N(p.EnergyResidual),N(p.EntropyResidual)));
            return text.ToString();
        }
    }
}
