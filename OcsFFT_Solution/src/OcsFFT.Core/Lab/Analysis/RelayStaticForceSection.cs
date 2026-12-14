using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayStaticForcePoint
    {
        public double Position { get; }
        public double CoilAmps { get; }
        public double Linkage { get; }
        public double Tesla { get; }
        public double MagneticForce { get; }
        public double ReturnForce { get; }
        public double NoNormalForce { get; }
        public double NcNormalForce { get; }
        public double NetForce => MagneticForce-ReturnForce-NoNormalForce+NcNormalForce;
        public double NoConductance { get; }
        public double NcConductance { get; }
        public double MagneticCoenergy { get; }
        public double ElasticEnergy { get; }
        internal RelayStaticForcePoint(RelayConstruction relay,RelayContactPhysics contacts,double position,double amps,double noKelvin,double ncKelvin)
        {
            Position=position;
            CoilAmps=amps;
            Linkage=relay.Inductance(position)*amps;
            Tesla=relay.FluxDensity(Linkage);
            if(Math.Abs(amps)>relay.Value("maximumCoilAmps")||Math.Abs(Tesla)>relay.Value("maximumTesla")) throw new ArgumentException("Local force section leaves original relay current/linear-core support; saturation is not extrapolated.");
            MagneticForce=relay.Force(Linkage);
            ReturnForce=relay.Value("preload")+relay.Value("spring")*position;
            var no=contacts.Contact(relay,true,position,0,noKelvin);
            var nc=contacts.Contact(relay,false,position,0,ncKelvin);
            if(Math.Max(no.NormalForce,nc.NormalForce)>contacts.Value("maximumNormalForce")) throw new ArgumentException("Local static section exceeds explicit contact-force support.");
            NoNormalForce=no.NormalForce;
            NcNormalForce=nc.NormalForce;
            NoConductance=no.Conductance;
            NcConductance=nc.Conductance;
            MagneticCoenergy=.5*relay.Inductance(position)*amps*amps;
            ElasticEnergy=relay.SpringPotential(position)+no.ElasticEnergy+nc.ElasticEnergy;
        }
    }
    public sealed class RelayStaticForceSection
    {
        public string Component { get; }
        public double CoilSourceVolts { get; }
        public double CoilSourceOhms { get; }
        public double CoilKelvin { get; }
        public double NoKelvin { get; }
        public double NcKelvin { get; }
        public IReadOnlyList<RelayStaticForcePoint> Points { get; }
        public IReadOnlyList<(double lower,double upper)> RepresentedEquilibriumBrackets { get; }
        public RelayStaticForceSection(PhysicalAssemblyRun run,string component,int index,double sourceVolts,double sourceOhms,int count)
        {
            if(run==null||index<1||index>=run.Samples.Count||count<3||count>501) throw new ArgumentException("Actual accepted relay thermal endpoint and 3–501 explicit static section samples required.");
            InstrumentedInputs.Range(sourceVolts,-1000,1000,"Explicit LOCAL coil source voltage");
            InstrumentedInputs.Range(sourceOhms,.001,1e12,"Explicit LOCAL finite coil source resistance");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Coupled?.RelayContacts??throw new ArgumentException("Actual retained compliant relay required.");
            var relay=part.Coupled.Relay;
            var sample=run.Samples[index];
            CoilKelvin=sample.State(run.Layout,part,RelayContactPhysics.CoilTemperature);
            NoKelvin=sample.State(run.Layout,part,RelayContactPhysics.NoTemperature);
            NcKelvin=sample.State(run.Layout,part,RelayContactPhysics.NcTemperature);
            double amps=sourceVolts/(sourceOhms+model.CoilOhms(relay,CoilKelvin));
            var points=Enumerable.Range(0,count).Select(i=>new RelayStaticForcePoint(relay,model,relay.Value("travel")*i/(count-1),amps,NoKelvin,NcKelvin)).ToArray();
            var brackets=new List<(double lower,double upper)>();
            for(int i=1;i<points.Length;i++)
                if(points[i-1].NetForce==0||points[i].NetForce==0||Math.Sign(points[i-1].NetForce)!=Math.Sign(points[i].NetForce)) brackets.Add((points[i-1].Position,points[i].Position));
            Component=component;
            CoilSourceVolts=sourceVolts;
            CoilSourceOhms=sourceOhms;
            Points=Array.AsReadOnly(points);
            RepresentedEquilibriumBrackets=brackets.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate LOCAL frozen-temperature relay static force section / "+Component+"\n");
            text.AppendLine("Explicit local coil source = "+N(CoilSourceVolts)+" V through "+N(CoilSourceOhms)+" ohm; frozen actual coil / NO / NC = "+N(CoilKelvin)+" / "+N(NoKelvin)+" / "+N(NcKelvin)+" K");
            text.AppendLine("Each local point uses its own real L(x), fixed source-implied DC current and resulting linkage/flux density. Contact compliance reacts on the armature. No local source, current, temperature or displacement is written into MAIN.");
            text.AppendLine("position m | magnetic N | return N | NO N | NC N | net N | NO pressure S | NC pressure S");
            foreach(var p in Points) text.AppendLine(N(p.Position)+" | "+N(p.MagneticForce)+" | "+N(p.ReturnForce)+" | "+N(p.NoNormalForce)+" | "+N(p.NcNormalForce)+" | "+N(p.NetForce)+" | "+N(p.NoConductance)+" | "+N(p.NcConductance));
            text.AppendLine("Represented interior zero-force brackets: "+RepresentedEquilibriumBrackets.Count);
            foreach(var bracket in RepresentedEquilibriumBrackets) text.AppendLine("  ["+N(bracket.lower)+", "+N(bracket.upper)+"] m");
            text.AppendLine("Brackets are sampled static candidates only. No unresolved root, stability classification, constrained hard-stop equilibrium, thermal equilibrium, pickup threshold or operate delay is inferred. Magnetic coenergy belongs to this explicit fixed-current section, not a substituted main transient energy trajectory.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,local_source_v,local_source_ohms,position_m,coil_a,linkage_Vs,tesla,magnetic_N,return_N,NO_N,NC_N,net_N,NO_pressure_S,NC_pressure_S,magnetic_coenergy_J,elastic_energy_J,scope\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component)}.Concat(new[] {CoilSourceVolts,CoilSourceOhms,p.Position,p.CoilAmps,p.Linkage,p.Tesla,p.MagneticForce,p.ReturnForce,p.NoNormalForce,p.NcNormalForce,p.NetForce,p.NoConductance,p.NcConductance,p.MagneticCoenergy,p.ElasticEnergy}.Select(N)).Append("LOCAL_FROZEN_TEMPERATURE_NOT_MAIN_REWIRING")));
            return text.ToString();
        }
    }
}
