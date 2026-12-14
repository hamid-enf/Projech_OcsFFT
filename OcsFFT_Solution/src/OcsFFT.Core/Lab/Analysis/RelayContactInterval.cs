using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayContactInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Seconds => End-Start;
        public double Position { get; }
        public double IntervalVelocity { get; }
        public double Linkage { get; }
        public double CoilKelvin { get; }
        public double NoKelvin { get; }
        public double NcKelvin { get; }
        public double Ambient { get; }
        public RelayPressureContact No { get; }
        public RelayPressureContact Nc { get; }
        public double CoilAmps { get; }
        public double NoAmps { get; }
        public double NcAmps { get; }
        public double CoilOhms { get; }
        public double ActualMagneticForce { get; }
        public double AppliedSplitForce { get; }
        public double ConstraintReaction { get; }
        public double HardStopWork { get; }
        public double CoilJouleWork { get; }
        public double NoJouleWork { get; }
        public double NcJouleWork { get; }
        public double FrameDampingWork { get; }
        public double ContactDampingWork { get; }
        public double CoreTerminalWork { get; }
        public double CompleteComponentWork { get; }
        public double AddedDielectricWork => CompleteComponentWork-CoreTerminalWork;
        public double MagneticIncrement { get; }
        public double MechanicalIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double MagneticDefect { get; }
        public double KineticDefect { get; }
        public double SpringDefect { get; }
        public double ContactDefect { get; }
        public double TotalMethodDefect => MagneticDefect+KineticDefect+SpringDefect+ContactDefect;
        public double Closure => CoreTerminalWork-MagneticIncrement-MechanicalIncrement-ThermalIncrement-AmbientWork-TotalMethodDefect;
        public double KinematicResidual { get; }
        public double CoilThermalResidual { get; }
        public double NoThermalResidual { get; }
        public double NcThermalResidual { get; }
        public double MaximumNodeHeatExchange { get; }
        public RelayContactInterval(PhysicalAssemblyRun run,string componentId,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted compliant-relay interval required.");
            var part=run.Document.Components.Single(c=>c.Id==componentId);
            var model=part.Coupled?.RelayContacts??throw new ArgumentException("Actual retained pressure-contact relay required.");
            var relay=part.Coupled.Relay;
            var sample=run.Samples[index];
            var previous=run.Samples[index-1];
            if(!sample.HasIntervalReceipt||sample.Seconds<=previous.Seconds) throw new ArgumentException("Increasing accepted relay endpoints required; initial states carry no operating work.");
            Component=componentId;
            Start=previous.Seconds;
            End=sample.Seconds;
            double S(string key) => sample.State(run.Layout,part,key);
            double P(string key) => previous.State(run.Layout,part,key);
            double V(string plus,string minus) => sample.NodeVolts[part.Node(plus)]-sample.NodeVolts[part.Node(minus)];
            double O(string key,string unit)
            {
                if(!sample.Observations.TryGetValue(part.Id+".relay-contact."+key,out var value)||value.Unit!=unit) throw new ArgumentException("Missing dimensioned actual compliant relay observation: "+key);
                return value.Value;
            }
            Position=S("position");
            IntervalVelocity=S("velocity");
            Linkage=S("linkage");
            CoilKelvin=S(RelayContactPhysics.CoilTemperature);
            NoKelvin=S(RelayContactPhysics.NoTemperature);
            NcKelvin=S(RelayContactPhysics.NcTemperature);
            Ambient=part.Environment.At(Start+Seconds*.5);
            No=model.Contact(relay,true,Position,IntervalVelocity,NoKelvin);
            Nc=model.Contact(relay,false,Position,IntervalVelocity,NcKelvin);
            var oldNo=model.Contact(relay,true,P("position"),P("velocity"),P(RelayContactPhysics.NoTemperature));
            var oldNc=model.Contact(relay,false,P("position"),P("velocity"),P(RelayContactPhysics.NcTemperature));
            CoilOhms=model.CoilOhms(relay,CoilKelvin);
            CoilAmps=relay.Current(Linkage,Position);
            NoAmps=V("COM","NO")*(No.Conductance+1/relay.Value("openOhms"));
            NcAmps=V("COM","NC")*(Nc.Conductance+1/relay.Value("openOhms"));
            CoilJouleWork=Seconds*CoilOhms*CoilAmps*CoilAmps;
            NoJouleWork=Seconds*V("COM","NO")*NoAmps;
            NcJouleWork=Seconds*V("COM","NC")*NcAmps;
            ActualMagneticForce=relay.Force(Linkage);
            AppliedSplitForce=relay.Force(P("linkage"));
            double dx=Position-P("position"),dv=IntervalVelocity-P("velocity"),dl=Linkage-P("linkage");
            ConstraintReaction=relay.Value("mass")*dv/Seconds+relay.Value("damping")*IntervalVelocity+relay.Value("preload")+relay.Value("spring")*Position+No.NormalForce-Nc.NormalForce-AppliedSplitForce;
            bool atStop=Position<=0||Position>=relay.Value("travel");
            HardStopWork=atStop?Math.Max(0,-ConstraintReaction*dx):0;
            FrameDampingWork=Seconds*relay.Value("damping")*IntervalVelocity*IntervalVelocity;
            ContactDampingWork=Seconds*(No.DampingWatts+Nc.DampingWatts);
            MagneticIncrement=relay.MagneticEnergy(Linkage,Position)-relay.MagneticEnergy(P("linkage"),P("position"));
            double Mechanical(double position,double velocity,double contactEnergy) => relay.SpringPotential(position)+.5*relay.Value("mass")*velocity*velocity+contactEnergy;
            MechanicalIncrement=Mechanical(Position,IntervalVelocity,No.ElasticEnergy+Nc.ElasticEnergy)-Mechanical(P("position"),P("velocity"),oldNo.ElasticEnergy+oldNc.ElasticEnergy);
            ThermalIncrement=model.Value("coilThermalCapacity")*(CoilKelvin-P(RelayContactPhysics.CoilTemperature))+model.Value("noThermalCapacity")*(NoKelvin-P(RelayContactPhysics.NoTemperature))+model.Value("ncThermalCapacity")*(NcKelvin-P(RelayContactPhysics.NcTemperature));
            AmbientWork=Seconds*(model.Value("coilAmbientConductance")*(CoilKelvin-Ambient)+model.Value("noAmbientConductance")*(NoKelvin-Ambient)+model.Value("ncAmbientConductance")*(NcKelvin-Ambient));
            MagneticDefect=.5*dl*dl/relay.Inductance(Position);
            KineticDefect=.5*relay.Value("mass")*dv*dv;
            SpringDefect=.5*relay.Value("spring")*dx*dx;
            ContactDefect=No.ElasticNormalForce*dx-(No.ElasticEnergy-oldNo.ElasticEnergy)-Nc.ElasticNormalForce*dx-(Nc.ElasticEnergy-oldNc.ElasticEnergy);
            CoreTerminalWork=Seconds*(V("coil+","coil-")*CoilAmps+V("COM","NO")*NoAmps+V("COM","NC")*NcAmps);
            CompleteComponentWork=Seconds*part.PinIds.Sum(pin=>sample.NodeVolts[part.Node(pin)]*sample.TerminalCurrents[part.Id+":"+pin]);
            KinematicResidual=IntervalVelocity-dx/Seconds;
            CoilThermalResidual=O("coil-thermal-residual","W");
            NoThermalResidual=O("no-thermal-residual","W");
            NcThermalResidual=O("nc-thermal-residual","W");
            MaximumNodeHeatExchange=new[] {O("coil-to-no","W"),O("coil-to-nc","W"),O("no-to-nc","W")}.Max(value=>Math.Abs(value));
            void Agree(double actual,string key,string unit,double floor)
            {
                double observed=O(key,unit);
                if(Math.Abs(actual-observed)>floor+1e-10*Math.Max(Math.Abs(actual),Math.Abs(observed))) throw new ArgumentException("Actual relay reconstruction differs from accepted stamped evidence: "+key);
            }
            Agree(CoreTerminalWork,"core-terminal-work","J",1e-18);
            Agree(Closure,"combined-closure","J",1e-16);
            Agree(CoilOhms,"coil-resistance","ohm",1e-12);
            Agree(No.NormalForce,"no.normal-force","N",1e-12);
            Agree(Nc.NormalForce,"nc.normal-force","N",1e-12);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted compliant relay interval / "+Component+"\n");
            text.AppendLine("("+N(Start)+", "+N(End)+"] s; actual position = "+N(Position)+" m; BE displacement rate = "+N(IntervalVelocity)+" m/s");
            text.AppendLine("Actual / applied partitioned magnetic forces = "+N(ActualMagneticForce)+" / "+N(AppliedSplitForce)+" N");
            text.AppendLine("Actual coil/frame / NO / NC temperatures = "+N(CoilKelvin)+" / "+N(NoKelvin)+" / "+N(NcKelvin)+" K; interval ambient = "+N(Ambient)+" K");
            text.AppendLine("Actual coil resistance = "+N(CoilOhms)+" ohm; coil / NO / NC currents = "+N(CoilAmps)+" / "+N(NoAmps)+" / "+N(NcAmps)+" A");
            void Contact(string name,RelayPressureContact c)
            {
                text.AppendLine(name+": compression = "+N(c.Compression)+" m; normal force = "+N(c.NormalForce)+" N; pressure conductance = "+N(c.Conductance)+" S");
                text.AppendLine("  Geometrically touching = "+c.Touching+"; actual damping = "+N(c.DampingWatts)+" W; spring energy = "+N(c.ElasticEnergy)+" J");
            }
            Contact("NO",No);
            Contact("NC",Nc);
            text.AppendLine("Core terminal work = "+N(CoreTerminalWork)+" J; complete component terminal work = "+N(CompleteComponentWork)+" J; separately added dielectric contribution = "+N(AddedDielectricWork)+" J");
            text.AppendLine("Magnetic / mechanical / thermal increments = "+N(MagneticIncrement)+" / "+N(MechanicalIncrement)+" / "+N(ThermalIncrement)+" J");
            text.AppendLine("Signed ambient export = "+N(AmbientWork)+" J; total method defect = "+N(TotalMethodDefect)+" J; core closure = "+N(Closure)+" J");
            text.AppendLine("Physical damping / hard-stop work deposited as heat = "+N(FrameDampingWork+ContactDampingWork)+" / "+N(HardStopWork)+" J; numerical defects are NOT deposited as physical heat.");
            text.AppendLine("Kinematic residual = "+N(KinematicResidual)+" m/s; three thermal residuals = "+N(CoilThermalResidual)+" / "+N(NoThermalResidual)+" / "+N(NcThermalResidual)+" W");
            text.AppendLine("Pressure determines electrical contact conductance; the legacy operated memory does not switch these contacts. Force uses the declared passive first-order linkage partition, not a claimed continuous-time impact solution. No prescribed bounce duration, arc, welding, wear, rated interrupt capability or calibrated temperature is inferred.");
            return text.ToString();
        }
    }
}
