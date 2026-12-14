using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayThermalEquilibrium
    {
        public const double HeatResidualAcceptanceWatts=1e-9;
        private sealed class Point
        {
            public double[] Kelvin;
            public double[] Residual;
            public double[] Heat;
            public double[] Ambient;
            public double CoilAmps;
            public double NoAmps;
            public double NcAmps;
            public double CommonVolts;
            public double Norm => Residual.Max(v=>Math.Abs(v));
        }
        public string Component { get; }
        public double SourceEndpointSeconds { get; }
        public double CoilSourceVolts { get; }
        public double CoilSourceOhms { get; }
        public double ContactSourceVolts { get; }
        public double ContactSourceOhms { get; }
        public double NoLoadOhms { get; }
        public double NcLoadOhms { get; }
        public double AmbientKelvin { get; }
        public double FrozenPosition { get; }
        public double FrozenNoForce { get; }
        public double FrozenNcForce { get; }
        public double CoilKelvin { get; }
        public double NoKelvin { get; }
        public double NcKelvin { get; }
        public double CoilAmps { get; }
        public double NoAmps { get; }
        public double NcAmps { get; }
        public double CommonVolts { get; }
        public double SourceDeliveredWatts { get; }
        public double ExternalResistorWatts { get; }
        public double CaseJouleWatts { get; }
        public double AmbientExportWatts { get; }
        public double ElectricalClosure => SourceDeliveredWatts-ExternalResistorWatts-CaseJouleWatts;
        public double ThermalClosure => CaseJouleWatts-AmbientExportWatts;
        public double MaximumHeatResidual { get; }
        public int NewtonIterations { get; }
        public RelayThermalEquilibrium(PhysicalAssemblyRun run,string component,int index,double coilSourceVolts,double coilSourceOhms,double contactSourceVolts,double contactSourceOhms,double noLoadOhms,double ncLoadOhms,double ambientKelvin)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted relay endpoint required as the local thermal iteration seed.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Coupled?.RelayContacts??throw new ArgumentException("Retained pressure-contact relay construction required.");
            var relay=part.Coupled.Relay;
            foreach(double r in new[] {coilSourceOhms,contactSourceOhms,noLoadOhms,ncLoadOhms}) InstrumentedInputs.Range(r,.001,1e12,"Explicit positive LOCAL source/load resistance");
            foreach(double volts in new[] {coilSourceVolts,contactSourceVolts}) InstrumentedInputs.Range(volts,-1000,1000,"Explicit finite LOCAL source EMF");
            model.RequireKelvin(ambientKelvin);
            var receipt=new RelayContactInterval(run,component,index);
            double[] seed={receipt.CoilKelvin,receipt.NoKelvin,receipt.NcKelvin};
            double position=receipt.Position,noForce=receipt.No.NormalForce,ncForce=receipt.Nc.NormalForce;
            Point Evaluate(double[] kelvin)
            {
                foreach(double t in kelvin) model.RequireKelvin(t);
                double rc=model.CoilOhms(relay,kelvin[0]);
                double coil=coilSourceVolts/(rc+coilSourceOhms);
                double gn=model.PressureConductance(true,noForce,kelvin[1])+1/relay.Value("openOhms");
                double gk=model.PressureConductance(false,ncForce,kelvin[2])+1/relay.Value("openOhms");
                double branchN=gn/(1+gn*noLoadOhms),branchK=gk/(1+gk*ncLoadOhms);
                double common=contactSourceVolts/(1+contactSourceOhms*(branchN+branchK));
                double ino=common*branchN,inc=common*branchK;
                double flux=relay.FluxDensity(relay.Inductance(position)*coil);
                if(Math.Abs(coil)>relay.Value("maximumCoilAmps")||Math.Abs(ino)>relay.Value("maximumContactAmps")||Math.Abs(inc)>relay.Value("maximumContactAmps")||Math.Abs(flux)>relay.Value("maximumTesla")) throw new ArgumentException("Local thermal circuit leaves retained current/linear-core support; no clipping or saturation is inserted.");
                double pc=rc*coil*coil,pn=ino*ino/gn,pk=inc*inc/gk;
                double ac=model.Value("coilAmbientConductance")*(kelvin[0]-ambientKelvin),an=model.Value("noAmbientConductance")*(kelvin[1]-ambientKelvin),ak=model.Value("ncAmbientConductance")*(kelvin[2]-ambientKelvin);
                double cn=model.Value("coilNoConductance")*(kelvin[0]-kelvin[1]),ck=model.Value("coilNcConductance")*(kelvin[0]-kelvin[2]),nk=model.Value("noNcConductance")*(kelvin[1]-kelvin[2]);
                return new Point {Kelvin=(double[])kelvin.Clone(),Heat=new[] {pc,pn,pk},Ambient=new[] {ac,an,ak},Residual=new[] {ac+cn+ck-pc,an-cn+nk-pn,ak-ck-nk-pk},CoilAmps=coil,NoAmps=ino,NcAmps=inc,CommonVolts=common};
            }
            Point accepted=Evaluate(seed);
            int iterations=0;
            for(;iterations<40&&accepted.Norm>HeatResidualAcceptanceWatts;iterations++)
            {
                var jacobian=new Complex[3,3];
                for(int column=0;column<3;column++)
                {
                    var perturbed=(double[])accepted.Kelvin.Clone();
                    double delta=Math.Max(1e-5,Math.Abs(perturbed[column])*1e-6);
                    double upperRoom=model.Value("maximumKelvin")-perturbed[column],lowerRoom=perturbed[column]-model.Value("minimumKelvin");
                    delta=upperRoom>=lowerRoom?Math.Min(delta,upperRoom):-Math.Min(delta,lowerRoom);
                    double before=perturbed[column];
                    perturbed[column]+=delta;
                    if(perturbed[column]==before) throw new ArgumentException("Thermal support is too narrow for a representable local derivative; no finite slope or equilibrium is invented.");
                    var point=Evaluate(perturbed);
                    for(int row=0;row<3;row++) jacobian[row,column]=(point.Residual[row]-accepted.Residual[row])/delta;
                }
                var direction=InstrumentationComplexSystem.Solve(jacobian,accepted.Residual.Select(v=>new Complex(-v,0)).ToArray());
                bool improved=false;
                double fraction=1;
                for(int reduction=0;reduction<22;reduction++,fraction*=.5)
                {
                    var candidate=accepted.Kelvin.Select((t,j)=>t+fraction*direction[j].Real).ToArray();
                    if(candidate.Any(t=>t<model.Value("minimumKelvin")||t>model.Value("maximumKelvin"))) continue;
                    Point point;
                    try {point=Evaluate(candidate);}
                    catch(ArgumentException) {continue;}
                    if(point.Norm>=accepted.Norm) continue;
                    accepted=point;
                    improved=true;
                    break;
                }
                if(!improved) throw new ArgumentException("Local thermal candidate cannot reduce the retained heat residual inside support. No thermostat clamp or fabricated equilibrium is substituted.");
            }
            if(accepted.Norm>HeatResidualAcceptanceWatts) throw new ArgumentException("Local thermal iteration budget exhausted without an accepted heat-balance candidate.");
            Component=component;
            SourceEndpointSeconds=receipt.End;
            CoilSourceVolts=coilSourceVolts;
            CoilSourceOhms=coilSourceOhms;
            ContactSourceVolts=contactSourceVolts;
            ContactSourceOhms=contactSourceOhms;
            NoLoadOhms=noLoadOhms;
            NcLoadOhms=ncLoadOhms;
            AmbientKelvin=ambientKelvin;
            FrozenPosition=position;
            FrozenNoForce=noForce;
            FrozenNcForce=ncForce;
            CoilKelvin=accepted.Kelvin[0];
            NoKelvin=accepted.Kelvin[1];
            NcKelvin=accepted.Kelvin[2];
            CoilAmps=accepted.CoilAmps;
            NoAmps=accepted.NoAmps;
            NcAmps=accepted.NcAmps;
            CommonVolts=accepted.CommonVolts;
            SourceDeliveredWatts=coilSourceVolts*CoilAmps+contactSourceVolts*(NoAmps+NcAmps);
            ExternalResistorWatts=coilSourceOhms*CoilAmps*CoilAmps+contactSourceOhms*Math.Pow(NoAmps+NcAmps,2)+noLoadOhms*NoAmps*NoAmps+ncLoadOhms*NcAmps*NcAmps;
            CaseJouleWatts=accepted.Heat.Sum();
            AmbientExportWatts=accepted.Ambient.Sum();
            MaximumHeatResidual=accepted.Norm;
            NewtonIterations=iterations;
        }
        public string Csv()
        {
            var text=new StringBuilder("component,actual_seed_seconds,inventory,key,unit,value,scope\n");
            void Row(string inventory,string key,string unit,double value)
                => text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),InstrumentationComplexSystem.Number(SourceEndpointSeconds),inventory,key,unit,InstrumentationComplexSystem.Number(value),"LOCAL_CONDITIONAL_THERMAL_CANDIDATE_NOT_MAIN"}));
            Row("explicit-local-boundary","coil-source","V",CoilSourceVolts);
            Row("explicit-local-boundary","coil-source-resistance","ohm",CoilSourceOhms);
            Row("explicit-local-boundary","contact-source","V",ContactSourceVolts);
            Row("explicit-local-boundary","contact-source-resistance","ohm",ContactSourceOhms);
            Row("explicit-local-boundary","NO-load","ohm",NoLoadOhms);
            Row("explicit-local-boundary","NC-load","ohm",NcLoadOhms);
            Row("explicit-local-boundary","ambient","K",AmbientKelvin);
            Row("frozen-actual-mechanism","position","m",FrozenPosition);
            Row("frozen-actual-mechanism","NO-normal-force","N",FrozenNoForce);
            Row("frozen-actual-mechanism","NC-normal-force","N",FrozenNcForce);
            Row("local-candidate","coil-frame","K",CoilKelvin);
            Row("local-candidate","NO-contact","K",NoKelvin);
            Row("local-candidate","NC-contact","K",NcKelvin);
            Row("local-candidate","coil-current","A",CoilAmps);
            Row("local-candidate","NO-current","A",NoAmps);
            Row("local-candidate","NC-current","A",NcAmps);
            Row("local-candidate","COM-voltage","V",CommonVolts);
            Row("local-work-rate","source-delivered","W",SourceDeliveredWatts);
            Row("local-work-rate","external-resistor-heat","W",ExternalResistorWatts);
            Row("local-work-rate","case-Joule-heat","W",CaseJouleWatts);
            Row("local-work-rate","ambient-export","W",AmbientExportWatts);
            Row("local-residual","electrical-closure","W",ElectricalClosure);
            Row("local-residual","thermal-closure","W",ThermalClosure);
            Row("local-residual","maximum-node-heat-residual","W",MaximumHeatResidual);
            Row("local-residual","explicit-acceptance-floor","W",HeatResidualAcceptanceWatts);
            return text.ToString();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate LOCAL conditional thermal-equilibrium candidate / "+Component+"\n");
            text.AppendLine("Actual seed endpoint = "+N(SourceEndpointSeconds)+" s; frozen position = "+N(FrozenPosition)+" m; fixed actual NO / NC normal force = "+N(FrozenNoForce)+" / "+N(FrozenNcForce)+" N");
            text.AppendLine("Explicit coil source = "+N(CoilSourceVolts)+" V through "+N(CoilSourceOhms)+" ohm; contact source = "+N(ContactSourceVolts)+" V through "+N(ContactSourceOhms)+" ohm");
            text.AppendLine("Explicit NO / NC loads = "+N(NoLoadOhms)+" / "+N(NcLoadOhms)+" ohm; prescribed local ambient = "+N(AmbientKelvin)+" K");
            text.AppendLine("Candidate coil / NO / NC temperatures = "+N(CoilKelvin)+" / "+N(NoKelvin)+" / "+N(NcKelvin)+" K");
            text.AppendLine("Candidate coil / NO / NC currents = "+N(CoilAmps)+" / "+N(NoAmps)+" / "+N(NcAmps)+" A; COM voltage = "+N(CommonVolts)+" V");
            text.AppendLine("Local source / external resistor / case Joule / ambient power = "+N(SourceDeliveredWatts)+" / "+N(ExternalResistorWatts)+" / "+N(CaseJouleWatts)+" / "+N(AmbientExportWatts)+" W");
            text.AppendLine("Electrical / thermal closures = "+N(ElectricalClosure)+" / "+N(ThermalClosure)+" W; maximum node heat residual = "+N(MaximumHeatResidual)+" W; Newton iterations = "+NewtonIterations);
            text.AppendLine("Explicit local heat-residual acceptance floor = "+N(HeatResidualAcceptanceWatts)+" W; this is not a temperature-error bound, especially with very weak ambient conductances.");
            text.AppendLine("This is only a locally found conditional heat-balance candidate seeded by one actual endpoint. External constraints hold contact forces and armature position fixed; physical mechanical equilibrium, uniqueness, thermal stability, bounce and time-to-settle are NOT inferred. No mechanical-damping/impact heater or added dielectric path is silently included in this local circuit. Different local initial seeds can expose other candidates; refusal does not prove no physical equilibrium exists.");
            text.AppendLine("No MAIN source, load, thermal state, geometry or accepted history is changed. This numerical construction is not manufacturer temperature, coil power or switching qualification.");
            return text.ToString();
        }
    }
}
