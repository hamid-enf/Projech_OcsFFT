using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticThermalRow
    {
        public double Seconds { get; }
        public double DielectricJoules { get; }
        public double LeakJoules { get; }
        public double DampingJoules { get; }
        public double SensibleJoules { get; }
        public double AmbientJoules { get; }
        public double StoredEntropy { get; }
        public double ChamberEntropy { get; }
        public double JouleEntropy { get; }
        public double ContactEntropy { get; }
        public double MethodEntropy { get; }
        public double Heat => DielectricJoules+LeakJoules+DampingJoules;
        public double EnergyResidual => SensibleJoules+AmbientJoules-Heat;
        public double EntropyResidual => StoredEntropy+ChamberEntropy-JouleEntropy-ContactEntropy-MethodEntropy;
        internal ElectrostaticThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal electrostatic required.");
            var p=new ElectrostaticInterval(run,component,endpoint).Reconstructed;
            double old=run.Samples[endpoint-1].State(run.Layout,part,ElectrostaticModel.Temperature);
            Seconds=run.Samples[endpoint].Seconds;
            DielectricJoules=p.Step*p.DielectricHeat;
            LeakJoules=p.Step*p.LeakHeat;
            DampingJoules=p.Step*p.DampingHeat;
            SensibleJoules=p.ThermalIncrement;
            AmbientJoules=p.AmbientWork;
            StoredEntropy=m.V("thermalCapacity")*Math.Log(p.Kelvin/old);
            ChamberEntropy=AmbientJoules/p.Ambient;
            JouleEntropy=Heat/p.Kelvin;
            ContactEntropy=p.Step*m.V("ambientConductance")*(p.Kelvin-p.Ambient)*(p.Kelvin-p.Ambient)/(p.Kelvin*p.Ambient);
            MethodEntropy=StoredEntropy-SensibleJoules/p.Kelvin;
        }
    }
    public sealed class ElectrostaticThermalReview
    {
        public IReadOnlyList<ElectrostaticThermalRow> Rows { get; }
        public ElectrostaticThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial electrostatic thermal window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ElectrostaticThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrostatic irreversible heat and lumped thermal entropy\n");
            text.AppendLine("Dielectric / leakage / internal damping heat "+N(Rows.Sum(p=>p.DielectricJoules))+" / "+N(Rows.Sum(p=>p.LeakJoules))+" / "+N(Rows.Sum(p=>p.DampingJoules))+" J");
            text.AppendLine("Sensible increment / chamber export "+N(Rows.Sum(p=>p.SensibleJoules))+" / "+N(Rows.Sum(p=>p.AmbientJoules))+" J; energy residual "+N(Rows.Sum(p=>p.EnergyResidual))+" J");
            text.AppendLine("Stored / chamber / Joule / contact / discrete sensible entropy "+N(Rows.Sum(p=>p.StoredEntropy))+" / "+N(Rows.Sum(p=>p.ChamberEntropy))+" / "+N(Rows.Sum(p=>p.JouleEntropy))+" / "+N(Rows.Sum(p=>p.ContactEntropy))+" / "+N(Rows.Sum(p=>p.MethodEntropy))+" J/K");
            text.AppendLine("Entropy residual "+N(Rows.Sum(p=>p.EntropyResidual))+" J/K");
            text.AppendLine("Electrical coupling and spring coefficients are temperature independent, so no hidden pyroelectric or thermoelastic reversible work is guessed. The discrete sensible entropy term and field/kinetic/spring BE defects are numerical, not additional physical heating. Signed chamber export may reverse while finite-contact entropy production remains nonnegative. This constant-capacity lump omits spatial gradients, phase changes, side reactions, gas, thermal runaway and damage; it does not certify actuator safety or microscopic electrode/suspension thermodynamics.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,dielectric_J,leak_J,damping_J,sensible_J,ambient_J,stored_entropy_J_K,chamber_entropy_J_K,joule_entropy_J_K,contact_entropy_J_K,BE_entropy_J_K,energy_residual_J,entropy_residual_J_K\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.DielectricJoules),N(p.LeakJoules),N(p.DampingJoules),N(p.SensibleJoules),N(p.AmbientJoules),N(p.StoredEntropy),N(p.ChamberEntropy),N(p.JouleEntropy),N(p.ContactEntropy),N(p.MethodEntropy),N(p.EnergyResidual),N(p.EntropyResidual)));
            return text.ToString();
        }
    }
}
