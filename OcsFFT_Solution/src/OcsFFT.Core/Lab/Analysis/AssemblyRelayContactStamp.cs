using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyRelayContactStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add)
        {
            var physics=part.Coupled?.RelayContacts;
            if(physics==null) return;
            physics.RequireRelay(part.Coupled.Relay,part.Coupled.Package);
            foreach(var pair in new[] {(RelayContactPhysics.CoilTemperature,"initialCoilKelvin"),(RelayContactPhysics.NoTemperature,"initialNoKelvin"),(RelayContactPhysics.NcTemperature,"initialNcKelvin")})
                add(pair.Item1,"K",physics.Value(pair.Item2),physics.Value("minimumKelvin"),physics.Value("maximumKelvin"),300,1e-8);
            physics.RequireKelvin(part.Environment.Before);
            physics.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) physics.RequireKelvin(edge.ValueAfter);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var relay=part.Coupled.Relay;
            var model=part.Coupled.RelayContacts??throw new ArgumentException("Retained compliant relay contact construction required.");
            double State(string key) => e.State(part,key);
            double Old(string key) => layout.State(t.Previous,part,key);
            void O(string key,string unit,double value) => e.Observe(part,"relay-contact."+key,unit,value);
            double x=State("position"),v=State("velocity"),lambda=State("linkage");
            double oldX=Old("position"),oldV=Old("velocity"),oldLambda=Old("linkage"),dx=x-oldX,dt=t.Step;
            double tc=State(RelayContactPhysics.CoilTemperature),tn=State(RelayContactPhysics.NoTemperature),tk=State(RelayContactPhysics.NcTemperature);
            double ambient=part.Environment.At(t.Midpoint);
            double coilOhms=model.CoilOhms(relay,tc),current=relay.Current(lambda,x);
            var no=model.Contact(relay,true,x,v,tn);
            var nc=model.Contact(relay,false,x,v,tk);
            var oldNo=model.Contact(relay,true,oldX,oldV,Old(RelayContactPhysics.NoTemperature));
            var oldNc=model.Contact(relay,false,oldX,oldV,Old(RelayContactPhysics.NcTemperature));
            double appliedForce=relay.Force(oldLambda),actualForce=relay.Force(lambda);
            double mass=relay.Value("mass"),spring=relay.Value("spring"),damping=relay.Value("damping");
            double freeVelocity=(mass*oldV/dt+appliedForce-relay.Value("preload")-spring*x-no.NormalForce+nc.NormalForce)/(mass/dt+damping);
            double freePosition=oldX+dt*freeVelocity;
            e.Equation(part,"linkage",(lambda-oldLambda)/dt+coilOhms*current-e.Voltage(part,"coil+","coil-"));
            e.Equation(part,"position",x-Math.Clamp(freePosition,0,relay.Value("travel")));
            e.Equation(part,"velocity",v-dx/dt);
            e.Pair(part,"coil+","coil-",current);
            double leak=1/relay.Value("openOhms");
            double vn=e.Voltage(part,"COM","NO"),vk=e.Voltage(part,"COM","NC");
            double ino=vn*(leak+no.Conductance),inc=vk*(leak+nc.Conductance);
            e.Pair(part,"COM","NO",ino);
            e.Pair(part,"COM","NC",inc);
            double coilJoule=coilOhms*current*current,noJoule=vn*ino,ncJoule=vk*inc;
            double reaction=mass*(v-oldV)/dt+damping*v+relay.Value("preload")+spring*x+no.NormalForce-nc.NormalForce-appliedForce;
            bool atStop=x<=0||x>=relay.Value("travel");
            double stopWork=atStop?Math.Max(0,-reaction*dx):0;
            double frameDamping=damping*v*v;
            double cn=model.Value("coilNoConductance")*(tc-tn),ck=model.Value("coilNcConductance")*(tc-tk),nk=model.Value("noNcConductance")*(tn-tk);
            double ac=model.Value("coilAmbientConductance")*(tc-ambient),an=model.Value("noAmbientConductance")*(tn-ambient),ak=model.Value("ncAmbientConductance")*(tk-ambient);
            double capacityC=model.Value("coilThermalCapacity"),capacityN=model.Value("noThermalCapacity"),capacityK=model.Value("ncThermalCapacity");
            e.Equation(part,RelayContactPhysics.CoilTemperature,tc-Old(RelayContactPhysics.CoilTemperature)-dt*(coilJoule+frameDamping+stopWork/dt-ac-cn-ck)/capacityC);
            e.Equation(part,RelayContactPhysics.NoTemperature,tn-Old(RelayContactPhysics.NoTemperature)-dt*(noJoule+no.DampingWatts-an+cn-nk)/capacityN);
            e.Equation(part,RelayContactPhysics.NcTemperature,tk-Old(RelayContactPhysics.NcTemperature)-dt*(ncJoule+nc.DampingWatts-ak+ck+nk)/capacityK);
            if(e.Strict)
            {
                foreach(double kelvin in new[] {tc,tn,tk,ambient}) model.RequireKelvin(kelvin);
                if(Math.Abs(current)>relay.Value("maximumCoilAmps")||Math.Abs(ino)>relay.Value("maximumContactAmps")||Math.Abs(inc)>relay.Value("maximumContactAmps")) throw new InvalidOperationException("Actual compliant relay coil/contact current support exceeded; no arc or damage law is invented.");
                if(no.NormalForce>model.Value("maximumNormalForce")||nc.NormalForce>model.Value("maximumNormalForce")) throw new InvalidOperationException("Actual unilateral contact normal force exceeds retained model support.");
            }
            double magnetic=relay.MagneticEnergy(lambda,x),oldMagnetic=relay.MagneticEnergy(oldLambda,oldX);
            double mechanical=relay.SpringPotential(x)+.5*mass*v*v+no.ElasticEnergy+nc.ElasticEnergy;
            double oldMechanical=relay.SpringPotential(oldX)+.5*mass*oldV*oldV+oldNo.ElasticEnergy+oldNc.ElasticEnergy;
            double magneticDefect=.5*(lambda-oldLambda)*(lambda-oldLambda)/relay.Inductance(x);
            double kineticDefect=.5*mass*(v-oldV)*(v-oldV),springDefect=.5*spring*dx*dx;
            double noDefect=no.ElasticNormalForce*dx-(no.ElasticEnergy-oldNo.ElasticEnergy);
            double ncDefect=-nc.ElasticNormalForce*dx-(nc.ElasticEnergy-oldNc.ElasticEnergy);
            double thermalIncrement=capacityC*(tc-Old(RelayContactPhysics.CoilTemperature))+capacityN*(tn-Old(RelayContactPhysics.NoTemperature))+capacityK*(tk-Old(RelayContactPhysics.NcTemperature));
            double coreWork=dt*(e.Voltage(part,"coil+","coil-")*current+vn*ino+vk*inc);
            double defect=magneticDefect+kineticDefect+springDefect+noDefect+ncDefect;
            e.Observe(part,"position","m",x);
            e.Observe(part,"velocity","m/s",v);
            e.Observe(part,"coil-current","A",current);
            e.Observe(part,"coil-heat","W",coilJoule);
            e.Observe(part,"magnetic-energy","J",magnetic);
            e.Observe(part,"mechanical-energy","J",mechanical);
            O("position","m",x);
            O("interval-velocity","m/s",v);
            O("actual-field-force","N",actualForce);
            O("applied-split-force","N",appliedForce);
            O("hard-stop-reaction","N",atStop?reaction:0);
            O("mechanical-equation-residual","N",atStop?0:reaction);
            O("hard-stop-work","J",stopWork);
            O("frame-damping","W",frameDamping);
            O("coil-resistance","ohm",coilOhms);
            O("coil-current","A",current);
            O("coil-joule","W",coilJoule);
            O("core-terminal-work","J",coreWork);
            O("magnetic-before","J",oldMagnetic);
            O("magnetic-after","J",magnetic);
            O("mechanical-before","J",oldMechanical);
            O("mechanical-after","J",mechanical);
            O("magnetic-defect","J",magneticDefect);
            O("kinetic-defect","J",kineticDefect);
            O("return-spring-defect","J",springDefect);
            O("no-contact-defect","J",noDefect);
            O("nc-contact-defect","J",ncDefect);
            O("thermal-increment","J",thermalIncrement);
            O("ambient-work","J",dt*(ac+an+ak));
            O("combined-closure","J",coreWork-(magnetic-oldMagnetic)-(mechanical-oldMechanical)-thermalIncrement-dt*(ac+an+ak)-defect);
            O("coil-to-no","W",cn);
            O("coil-to-nc","W",ck);
            O("no-to-nc","W",nk);
            O("ambient","K",ambient);
            O("coil-ambient","W",ac);
            O("no-ambient","W",an);
            O("nc-ambient","W",ak);
            O("coil-thermal-residual","W",capacityC*(tc-Old(RelayContactPhysics.CoilTemperature))/dt-coilJoule-frameDamping-stopWork/dt+ac+cn+ck);
            O("no-thermal-residual","W",capacityN*(tn-Old(RelayContactPhysics.NoTemperature))/dt-noJoule-no.DampingWatts+an-cn+nk);
            O("nc-thermal-residual","W",capacityK*(tk-Old(RelayContactPhysics.NcTemperature))/dt-ncJoule-nc.DampingWatts+ak-ck-nk);
            void Contact(string prefix,RelayPressureContact p,double voltage,double amps,double heat)
            {
                O(prefix+".compression","m",p.Compression);
                O(prefix+".normal-force","N",p.NormalForce);
                O(prefix+".elastic-force","N",p.ElasticNormalForce);
                O(prefix+".spring-energy","J",p.ElasticEnergy);
                O(prefix+".damping","W",p.DampingWatts);
                O(prefix+".pressure-conductance","S",p.Conductance);
                O(prefix+".temperature","K",p.Temperature);
                O(prefix+".touching","1",p.Touching?1:0);
                O(prefix+".voltage","V",voltage);
                O(prefix+".current","A",amps);
                O(prefix+".joule","W",heat);
            }
            Contact("no",no,vn,ino,noJoule);
            Contact("nc",nc,vk,inc,ncJoule);
        }
    }
}
