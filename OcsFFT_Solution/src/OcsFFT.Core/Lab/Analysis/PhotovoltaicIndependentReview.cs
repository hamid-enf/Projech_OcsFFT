using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicIndependentRow
    {
        public double Seconds { get; }
        public double PinResidual { get; }
        public double PinKcl { get; }
        public double JunctionResidual { get; }
        public double CarrierResidual { get; }
        public double ThermalResidual { get; }
        public double EnergyResidual { get; }
        public double ResidualIdentity { get; }
        public double MinimumHeatChannel { get; }
        public double OpticalPartition { get; }
        public double IncidentWatts { get; }
        public double ElectricalWatts { get; }
        internal PhotovoltaicIndependentRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent finite-carrier photovoltaic junction required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Seconds=p.Seconds;
            double dt=p.Seconds-old.Seconds;
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            double j=p.State(run.Layout,part,PhotovoltaicModel.Junction),oj=old.State(run.Layout,part,PhotovoltaicModel.Junction);
            double charge=p.State(run.Layout,part,PhotovoltaicModel.Carrier),oldCharge=old.State(run.Layout,part,PhotovoltaicModel.Carrier);
            double t=p.State(run.Layout,part,PhotovoltaicModel.Temperature),ot=old.State(run.Layout,part,PhotovoltaicModel.Temperature);
            double knee=m.V("kneeVolts")+m.V("kneeSlope")*(t-m.V("referenceKelvin"));
            double r=m.V("leadOhms")*(1+m.V("leadAlpha")*(t-m.V("referenceKelvin")));
            double lead=(v-j)/r,y=Math.Max(0,j-knee);
            double avalanche=m.V("avalancheSiemens")*y*y/(y+m.V("kneeRounding"));
            double vt=8.617333262145e-5*m.V("ideality")*t;
            double forward=j<0?-m.V("forwardAmps")*(Math.Exp(-j/vt)-1):0;
            double dark=avalanche+forward+j/m.V("junctionLeakOhms");
            double Q(double voltage)
            {
                if(voltage<=0) return m.V("zeroFarads")*voltage;
                return 2*m.V("zeroFarads")*voltage/(Math.Sqrt(1+voltage/m.V("builtInVolts"))+1);
            }
            double E(double voltage)
            {
                if(voltage<=0) return .5*m.V("zeroFarads")*voltage*voltage;
                double u=(voltage/m.V("builtInVolts"))/(Math.Sqrt(1+voltage/m.V("builtInVolts"))+1);
                return 2*m.V("zeroFarads")*m.V("builtInVolts")*m.V("builtInVolts")*u*u*(1+u/3);
            }
            double light=part.Drive.At((p.Seconds+old.Seconds)*.5);
            IncidentWatts=light*m.V("activeArea");
            double reflected=IncidentWatts*(1-m.V("windowTransmission"));
            double transmitted=IncidentWatts*m.V("windowTransmission")*(1-m.V("absorptivity"));
            double absorbed=IncidentWatts*m.V("windowTransmission")*m.V("absorptivity");
            OpticalPartition=IncidentWatts-reflected-transmitted-absorbed;
            double generation=absorbed*m.V("quantumYield")/m.V("photonEv");
            double collection=charge/m.V("collectionSeconds");
            double recombination=charge/m.V("recombinationSeconds")+m.V("bimolecular")*charge*charge;
            double radiated=m.V("gapEv")*m.V("radiativeFraction")*recombination;
            double leadHeat=(v-j)*lead,darkHeat=j*dark,insulationHeat=v*v/m.V("pinLeakOhms");
            double genHeat=absorbed-m.V("gapEv")*generation;
            double colHeat=(m.V("gapEv")+j)*collection;
            double recHeat=m.V("gapEv")*(1-m.V("radiativeFraction"))*recombination;
            double heat=leadHeat+darkHeat+insulationHeat+genHeat+colHeat+recHeat;
            MinimumHeatChannel=new[] {leadHeat,darkHeat,insulationHeat,genHeat,colHeat,recHeat}.Min();
            double dq=Q(j)-Q(oj),junctionIncrement=E(j)-E(oj);
            PinResidual=p.TerminalCurrents[component+":P"]-lead-m.V("pinFarads")*(v-ov)/dt-v/m.V("pinLeakOhms");
            PinKcl=p.TerminalCurrents[component+":P"]+p.TerminalCurrents[component+":N"];
            JunctionResidual=lead-dark-collection-dq/dt;
            CarrierResidual=charge-oldCharge-dt*(generation-collection-recombination);
            double thermal=m.V("thermalCapacity")*(t-ot);
            double ambient=dt*m.V("ambientConductance")*(t-part.Environment.At((p.Seconds+old.Seconds)*.5));
            ThermalResidual=thermal-dt*heat+ambient;
            double field=junctionIncrement+.5*m.V("pinFarads")*(v*v-ov*ov);
            double defect=j*dq-junctionIncrement+.5*m.V("pinFarads")*(v-ov)*(v-ov);
            double work=dt*PhotovoltaicModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            ElectricalWatts=work/dt;
            EnergyResidual=work+dt*(absorbed-radiated)-field-defect-m.V("gapEv")*(charge-oldCharge)-thermal-ambient;
            ResidualIdentity=EnergyResidual-dt*j*JunctionResidual+m.V("gapEv")*CarrierResidual+ThermalResidual;
        }
    }
    public sealed class PhotovoltaicIndependentReview
    {
        public IReadOnlyList<PhotovoltaicIndependentRow> Rows { get; }
        public PhotovoltaicIndependentReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual noninitial illuminated receipts required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new PhotovoltaicIndependentRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent optical/carrier/electrical/thermal reconstruction\n");
            text.AppendLine("Maximum pin reconstruction / KCL "+N(Rows.Max(p=>Math.Abs(p.PinResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.PinKcl)))+" A");
            text.AppendLine("Maximum junction KCL / carrier residual "+N(Rows.Max(p=>Math.Abs(p.JunctionResidual)))+" A / "+N(Rows.Max(p=>Math.Abs(p.CarrierResidual)))+" C");
            text.AppendLine("Maximum thermal / residual-work identity "+N(Rows.Max(p=>Math.Abs(p.ThermalResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.ResidualIdentity)))+" J");
            text.AppendLine("Minimum physical heat-channel power "+N(Rows.Min(p=>p.MinimumHeatChannel))+" W; optical partition maximum error "+N(Rows.Max(p=>Math.Abs(p.OpticalPartition)))+" W");
            text.AppendLine("No constitutive evaluator is invoked. The same declared coefficients are reconstructed independently from actual retained fields and actual midpoint light/chamber programs. Positive collected current under negative P-to-N voltage delivers electrical power, with the gap-energy difference thermalized. Reservoir carrier energy and depletion energy are distinct. Numerical identities do not establish microscopic collection physics, detailed balance, transient convergence, spectrum integration, noise or manufacturer agreement.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,pin_residual_A,pin_KCL_A,junction_KCL_A,carrier_residual_C,thermal_residual_J,energy_residual_J,residual_identity_J,minimum_heat_channel_W,optical_partition_W,incident_W,electrical_input_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.PinResidual),N(p.PinKcl),N(p.JunctionResidual),N(p.CarrierResidual),N(p.ThermalResidual),N(p.EnergyResidual),N(p.ResidualIdentity),N(p.MinimumHeatChannel),N(p.OpticalPartition),N(p.IncidentWatts),N(p.ElectricalWatts)));
            return text.ToString();
        }
    }
}
