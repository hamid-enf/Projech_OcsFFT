using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilStore
    {
        public string Store { get; }
        public string CoordinateUnit { get; }
        public double Coordinate { get; }
        public double Energy { get; }
        public double? Conjugate { get; }
        internal MovingCoilStore(string store,string unit,double coordinate,double energy,double? conjugate)
        {
            Store=store;
            CoordinateUnit=unit;
            Coordinate=coordinate;
            Energy=energy;
            Conjugate=conjugate;
        }
    }
    public sealed class MovingCoilInventory
    {
        public bool Initialization { get; }
        public double Seconds { get; }
        public IReadOnlyList<MovingCoilStore> Stores { get; }
        public double NonsensibleEnergy => Stores.Where(p=>p.CoordinateUnit!="K").Sum(p=>p.Energy);
        public double SensibleEnergy => Stores.Single(p=>p.CoordinateUnit=="K").Energy;
        public MovingCoilInventory(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving-coil store inventory required.");
            double volts=document.Nodes.Single(n=>n.Id==part.Node("P")).InitialVolts-document.Nodes.Single(n=>n.Id==part.Node("N")).InitialVolts;
            Initialization=true;
            Seconds=0;
            Stores=Enumerate(m,volts,m.V("initialCurrent"),m.V("initialPosition"),m.V("initialVelocity"),m.V("initialKelvin"),m.V("initialPressure"));
        }
        public MovingCoilInventory(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            var point=run.Samples[endpoint];
            double volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
            Initialization=endpoint==0;
            Seconds=point.Seconds;
            Stores=Enumerate(m,volts,point.State(run.Layout,part,MovingCoilModel.Current),point.State(run.Layout,part,MovingCoilModel.Position),point.State(run.Layout,part,MovingCoilModel.Velocity),point.State(run.Layout,part,MovingCoilModel.Temperature),point.State(run.Layout,part,MovingCoilModel.Pressure));
        }
        private static IReadOnlyList<MovingCoilStore> Enumerate(MovingCoilModel m,double v,double i,double x,double u,double t,double pressure)
        {
            return Array.AsReadOnly(new[] {
                new MovingCoilStore("cavity compressive field","Pa",pressure,.5*m.AcousticCompliance*pressure*pressure,m.AcousticCompliance*pressure),
                new MovingCoilStore("terminal field","V",v,.5*m.V("pinFarads")*v*v,m.V("pinFarads")*v),
                new MovingCoilStore("coil magnetic field","A",i,.5*m.V("inductance")*i*i,m.V("inductance")*i),
                new MovingCoilStore("moving mass","m/s",u,.5*m.V("mass")*u*u,m.V("mass")*u),
                new MovingCoilStore("convex suspension","m",x,.5*m.V("stiffness")*x*x+.25*m.V("cubicStiffness")*x*x*x*x,m.V("stiffness")*x+m.V("cubicStiffness")*x*x*x),
                new MovingCoilStore("coil sensible","K",t,m.V("thermalCapacity")*(t-m.V("referenceKelvin")),null)
            });
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Initialization?"Explicit moving-coil initial inventory\n":"Actual endpoint moving-coil stores\n");
            text.AppendLine("Time "+N(Seconds)+" s");
            foreach(var p in Stores) text.AppendLine(p.Store+" | coordinate "+N(p.Coordinate)+" "+p.CoordinateUnit+" | stored energy "+N(p.Energy)+" J | conjugate "+(p.Conjugate.HasValue?N(p.Conjugate.Value):"thermal reference store"));
            text.AppendLine("Electric+magnetic+compressive+kinetic+potential energy "+N(NonsensibleEnergy)+" J; sensible above explicit model reference "+N(SensibleEnergy)+" J");
            text.AppendLine("Cavity conjugate is compressed volume m³. Other conjugates are signed plate charge C, magnetic linkage Wb, momentum kg*m/s and spring force N, respectively. Sensible energy may be negative relative to its stated reference, while other stores are nonnegative for supported coefficients. Initial displacement/velocity/current is not input work or a solved equilibrium. Fixed magnet has no invented energy source; reversible force/back-EMF exchange belongs to the moving system and circuit. External circuit fields and unmodelled air/room energy are excluded.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("store,coordinate_unit,coordinate,energy_J,conjugate\n");
            foreach(var p in Stores) text.AppendLine(string.Join(",",p.Store,p.CoordinateUnit,N(p.Coordinate),N(p.Energy),p.Conjugate.HasValue?N(p.Conjugate.Value):""));
            return text.ToString();
        }
    }
    public sealed class MovingCoilStoreReview
    {
        public double NonsensibleResidual { get; }
        public double ThermalResidual { get; }
        public double TotalInventoryResidual { get; }
        public MovingCoilStoreReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var interval=new MovingCoilInterval(run,component,endpoint);
            var before=new MovingCoilInventory(run,component,endpoint-1);
            var after=new MovingCoilInventory(run,component,endpoint);
            var p=interval.Reconstructed;
            NonsensibleResidual=after.NonsensibleEnergy-before.NonsensibleEnergy-p.FieldIncrement-p.KineticIncrement-p.PotentialIncrement;
            ThermalResidual=after.SensibleEnergy-before.SensibleEnergy-p.ThermalIncrement;
            TotalInventoryResidual=after.NonsensibleEnergy+after.SensibleEnergy-before.NonsensibleEnergy-before.SensibleEnergy-interval.StoredIncrement;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Independent inventory differences versus interval reconstruction\nNonsensible increment residual "+N(NonsensibleResidual)+" J\nSensible increment residual "+N(ThermalResidual)+" J\nTotal inventory increment residual "+N(TotalInventoryResidual)+" J\nStore arithmetic is independently enumerated but this comparison is not experimental validation, execution evidence or an automatic pass criterion.";
        }
    }
}
