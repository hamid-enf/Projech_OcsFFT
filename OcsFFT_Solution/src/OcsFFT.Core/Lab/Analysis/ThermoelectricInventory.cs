using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricStore
    {
        public string Name { get; }
        public string CoordinateUnit { get; }
        public double Coefficient { get; }
        public double Coordinate { get; }
        public double Energy { get; }
        public double Entropy { get; }
        public double? Conjugate { get; }
        internal ThermoelectricStore(string name,string unit,double coefficient,double coordinate,double energy,double entropy,double? conjugate)
        {
            Name=name;
            CoordinateUnit=unit;
            Coefficient=coefficient;
            Coordinate=coordinate;
            Energy=energy;
            Entropy=entropy;
            Conjugate=conjugate;
        }
    }
    public sealed class ThermoelectricInventory
    {
        public IReadOnlyList<ThermoelectricStore> Stores { get; }
        public double ReferenceKelvin { get; }
        public bool IsInitialization { get; }
        public double Seconds { get; }
        public double FieldEnergy => Stores.Where(p=>p.CoordinateUnit!="K").Sum(p=>p.Energy);
        public double ThermalEnergyAboveReference => Stores.Where(p=>p.CoordinateUnit=="K").Sum(p=>p.Energy);
        public double ThermalEntropyAboveReference => Stores.Sum(p=>p.Entropy);
        public ThermoelectricInventory(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent module required.");
            double volts=document.Nodes.Single(n=>n.Id==part.Node("P")).InitialVolts-document.Nodes.Single(n=>n.Id==part.Node("N")).InitialVolts;
            ReferenceKelvin=m.V("referenceKelvin");
            IsInitialization=true;
            Seconds=0;
            Stores=Enumerate(m,volts,m.V("initialCurrent"),m.V("initialHotKelvin"),m.V("initialColdKelvin"));
        }
        public ThermoelectricInventory(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent module required.");
            var point=run.Samples[endpoint];
            double volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
            ReferenceKelvin=m.V("referenceKelvin");
            IsInitialization=endpoint==0;
            Seconds=point.Seconds;
            Stores=Enumerate(m,volts,point.State(run.Layout,part,ThermoelectricModel.Current),point.State(run.Layout,part,ThermoelectricModel.Hot),point.State(run.Layout,part,ThermoelectricModel.Cold));
        }
        private static IReadOnlyList<ThermoelectricStore> Enumerate(ThermoelectricModel m,double volts,double amps,double hot,double cold)
        {
            double reference=m.V("referenceKelvin");
            var stores=new List<ThermoelectricStore> {
                new ThermoelectricStore("terminal electric field","V",m.V("pinFarads"),volts,.5*m.V("pinFarads")*volts*volts,0,m.V("pinFarads")*volts),
                new ThermoelectricStore("series magnetic field","A",m.V("inductance"),amps,.5*m.V("inductance")*amps*amps,0,m.V("inductance")*amps),
                new ThermoelectricStore("hot-face sensible store","K",m.V("hotCapacity"),hot,m.V("hotCapacity")*(hot-reference),m.V("hotCapacity")*Math.Log(hot/reference),null),
                new ThermoelectricStore("cold-face sensible store","K",m.V("coldCapacity"),cold,m.V("coldCapacity")*(cold-reference),m.V("coldCapacity")*Math.Log(cold/reference),null)
            };
            return stores.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(IsInitialization?"Explicit pre-receipt two-face inventory\n":"Actual retained two-face energy inventory\n");
            text.AppendLine("Time "+N(Seconds)+" s; sensible/entropy reference "+N(ReferenceKelvin)+" K");
            foreach(var row in Stores) text.AppendLine(row.Name+" | coordinate "+N(row.Coordinate)+" "+row.CoordinateUnit+" | energy "+N(row.Energy)+" J | entropy relative to reference "+N(row.Entropy)+" J/K | conjugate "+(row.Conjugate.HasValue?N(row.Conjugate.Value):"not an electrical field"));
            text.AppendLine("Electric+magnetic field "+N(FieldEnergy)+" J; two-face sensible energy "+N(ThermalEnergyAboveReference)+" J; relative entropy "+N(ThermalEntropyAboveReference)+" J/K");
            text.AppendLine("Electric conjugate is signed P-plate charge C; magnetic conjugate is signed linkage Wb. Thermal reference values may be negative; only increments enter conservation. This inventory enumerates stores independently and does not invoke the constitutive evaluator. Initialization is an assumption, not a solved DC equilibrium or current receipt. External capacitor, load, source and reservoirs are outside device inventory. No extra Peltier energy store exists: reciprocal transport is represented in the face power equations.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("store,coordinate_unit,coefficient,coordinate,energy_J,relative_entropy_JpK,conjugate\n");
            foreach(var row in Stores) text.AppendLine(string.Join(",",row.Name,row.CoordinateUnit,N(row.Coefficient),N(row.Coordinate),N(row.Energy),N(row.Entropy),row.Conjugate.HasValue?N(row.Conjugate.Value):""));
            return text.ToString();
        }
    }
    public sealed class ThermoelectricStoreReview
    {
        public double FieldIncrementResidual { get; }
        public double ThermalIncrementResidual { get; }
        public double EntropyIncrementResidual { get; }
        public double ElectricBeResidual { get; }
        public double MagneticBeResidual { get; }
        public ThermoelectricStoreReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var interval=new ThermoelectricInterval(run,component,endpoint);
            var old=new ThermoelectricInventory(run,component,endpoint-1);
            var now=new ThermoelectricInventory(run,component,endpoint);
            FieldIncrementResidual=now.FieldEnergy-old.FieldEnergy-interval.Reconstructed.FieldIncrement;
            ThermalIncrementResidual=now.ThermalEnergyAboveReference-old.ThermalEnergyAboveReference-interval.Reconstructed.ThermalIncrement;
            EntropyIncrementResidual=now.ThermalEntropyAboveReference-old.ThermalEntropyAboveReference-interval.Reconstructed.EntropyIncrement;
            double Identity(int store)
            {
                double before=old.Stores[store].Coordinate,after=now.Stores[store].Coordinate,c=now.Stores[store].Coefficient;
                return c*after*(after-before)-(now.Stores[store].Energy-old.Stores[store].Energy)-.5*c*(after-before)*(after-before);
            }
            ElectricBeResidual=Identity(0);
            MagneticBeResidual=Identity(1);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "Independent inventory difference identities\nField increment residual "+N(FieldIncrementResidual)+" J\nTwo-face sensible increment residual "+N(ThermalIncrementResidual)+" J\nRelative entropy increment residual "+N(EntropyIncrementResidual)+" J/K\nElectric/magnetic backward Euler quadratic identities "+N(ElectricBeResidual)+" / "+N(MagneticBeResidual)+" J\nThese are arithmetic store identities and comparisons with retained interval reconstruction, not a separate physical experiment, executable test or conservation acceptance criterion.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "field_increment_J,thermal_increment_J,entropy_increment_JpK,electric_BE_J,magnetic_BE_J\n"+string.Join(",",N(FieldIncrementResidual),N(ThermalIncrementResidual),N(EntropyIncrementResidual),N(ElectricBeResidual),N(MagneticBeResidual))+"\n";
        }
    }
}
