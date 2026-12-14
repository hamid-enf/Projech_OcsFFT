using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AssemblyAnalogIntervalReceipt
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double TerminalWork { get; }
        public double StorageIncrement { get; }
        public double DissipatedOrExported { get; }
        public double MethodDefect { get; }
        public double Closure { get; }
        public string Contract { get; }
        public bool HasPhysicalEnergyIdentity { get; }
        internal AssemblyAnalogIntervalReceipt(string component,double start,double end,double work,double storage,double loss,double defect,string contract,bool identity)
        {
            foreach(double value in new[] {start,end,work,storage,loss,defect})
                if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite accepted analog interval receipt.");
            Component=component;
            Start=start;
            End=end;
            TerminalWork=work;
            StorageIncrement=storage;
            DissipatedOrExported=loss;
            MethodDefect=defect;
            Closure=work-storage-loss-defect;
            Contract=contract;
            HasPhysicalEnergyIdentity=identity;
        }
    }
    public static class AssemblyAnalogReceipts
    {
        public static IReadOnlyList<AssemblyAnalogIntervalReceipt> Reconstruct(PhysicalAssemblyRun run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var receipts=new List<AssemblyAnalogIntervalReceipt>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var before=run.Samples[index-1];
                var after=run.Samples[index];
                double step=after.Seconds-before.Seconds;
                if(!after.HasIntervalReceipt||step<=0) throw new ArgumentException("Complete strictly increasing accepted intervals required.");
                foreach(var p in run.Document.Components.Where(p=>p.Analog!=null))
                {
                    var a=p.Analog;
                    double Power() => p.PinIds.Sum(pin=>after.NodeVolts[p.Node(pin)]*after.TerminalCurrents[p.Id+":"+pin]);
                    double O(string key) => after.Observation(p.Id,key);
                    double work=step*Power();
                    double storage=0,loss=0,defect=0;
                    bool identity=true;
                    string contract;
                    if(a.GeneralIc!=null)
                    {
                        var ic=new GeneralIcInterval(run,p.Id,index);
                        storage=ic.PinCapacitorIncrement+ic.ThermalIncrement;
                        loss=ic.AmbientWork;
                        defect=ic.PinCapacitorDefect;
                        contract="Finite-rail general IC actual terminal work into explicit pin C/thermal storage, signed ambient export and BE pin-C defect; digital decisions are non-energy control memory, not manufacturer validation";
                    }
                    else if(a.LinearPass!=null)
                    {
                        var pass=new LinearPassInterval(run,p.Id,index);
                        storage=pass.ThermalIncrement;
                        loss=pass.AmbientWork;
                        contract="Independent signed finite-pass regulator terminal work into retained junction thermal storage and signed ambient export; external capacitor/divider remain independent components; no manufacturer qualification";
                    }
                    else if(a.Instrumentation!=null)
                    {
                        storage=O("terminal-capacitor-stored")-O("terminal-capacitor-previous");
                        defect=O("terminal-capacitor-defect");
                        loss=step*(O("stage-dissipation")+O("passive-resistor-heat")+O("idle-power")+O("input-bias-work-rate"));
                        identity=false;
                        contract="Independent three-stage finite-gain-port instrumentation port-work closure, explicit terminal C storage and BE defect; command poles are macro signal states, not physical energy capacitors or thermally calibrated stages";
                    }
                    else if(a.Transformer!=null)
                    {
                        var m=a.Transformer;
                        double Magnetic(PhysicalAssemblySnapshot sample)
                        {
                            double result=0;
                            for(int i=0;i<m.WindingCount;i++)
                                for(int j=0;j<m.WindingCount;j++)
                                    result+=.5*sample.State(run.Layout,p,"winding-"+i)*AssemblyAnalogStamp.Inductance(m,i,j)*sample.State(run.Layout,p,"winding-"+j);
                            return result;
                        }
                        storage=Magnetic(after)-Magnetic(before);
                        defect=O("magnetic-numerical-loss");
                        loss=step*(O("copper-power")+O("core-shunt-power"));
                        void Capacitor(string plus,string minus,double capacitance)
                        {
                            double v=after.NodeVolts[p.Node(plus)]-after.NodeVolts[p.Node(minus)];
                            double old=before.NodeVolts[p.Node(plus)]-before.NodeVolts[p.Node(minus)];
                            storage+=.5*capacitance*(v*v-old*old);
                            defect+=.5*capacitance*(v-old)*(v-old);
                        }
                        for(int i=0;i<m.WindingCount;i++)
                        {
                            Capacitor("W"+(i+1)+"D","W"+(i+1)+"E",m.Value(TransformerConstruction.Key(i,"selfCapacitance")));
                            if(i>0) Capacitor("W1D","W"+(i+1)+"D",m.Value("interwindingCapacitance"));
                        }
                        contract="Linear reciprocal winding field + terminal capacitances + copper/core shunts + BE nonnegative defect; no hysteresis/saturation qualification";
                    }
                    else if(a.Lamp!=null)
                    {
                        storage=a.Lamp.HeatCapacityJoulesPerKelvin*(after.State(run.Layout,p,"filament")-before.State(run.Layout,p,"filament"));
                        loss=step*(O("radiation-to-ambient")+O("support-conduction"));
                        contract="Absolute constant-capacity filament increment; ambient exchange may be signed, display glow is not luminous calibration";
                    }
                    else if(a.Potentiometer!=null)
                    {
                        loss=step*(O("track-power")+O("contact-power"));
                        contract="Three-terminal passive manual track plus separate wiper Joule work";
                    }
                    else if(a.DigitalPot!=null)
                    {
                        loss=step*(O("track-power")+O("contact-power")+O("supply-power"));
                        contract="Held digital register ladder + contact + supply work; no digital switching energy or clock localization model";
                    }
                    else if(a.Switch!=null)
                    {
                        loss=step*a.Switch.Assembly.Electrical.Routes.Sum(route=>O(route.Id+".power"));
                        contract="Prescribed finite contact/leakage Joule work; actuator force/arc energy is not modeled";
                    }
                    else if(a.Semiconductor!=null)
                    {
                        var m=a.Semiconductor.Model;
                        double[] Voltage(PhysicalAssemblySnapshot sample) => m.TerminalNames.Select(pin=>sample.NodeVolts[p.Node(pin)]).ToArray();
                        double[] Auxiliary(PhysicalAssemblySnapshot sample) => Enumerable.Range(0,m.AuxiliaryCount).Select(i=>sample.State(run.Layout,p,"carrier-"+i)).ToArray();
                        var priorAux=Auxiliary(before);
                        var current=DeviceLaws.Evaluate(m,Voltage(after),Auxiliary(after),priorAux,step,false);
                        var prior=DeviceLaws.Evaluate(m,Voltage(before),priorAux,priorAux,step,false);
                        double chargeWork=0;
                        var voltage=Voltage(after);
                        for(int i=0;i<3;i++) chargeWork+=voltage[i]*(current.Charges[i].Value-prior.Charges[i].Value);
                        loss=step*current.ConductionPowerWatts+chargeWork;
                        identity=false;
                        contract="Terminal conduction + endpoint charge work closure only; not a physical junction/carrier stored-energy or heat identity";
                    }
                    else
                    {
                        double output=O("output-stage-power"),supply=O("supply-quiescent-power");
                        double difference=after.NodeVolts[p.Node("IN+")]-after.NodeVolts[p.Node("IN-")];
                        loss=step*(output+supply+difference*difference/a.Amplifier.InputDifferentialOhms);
                        identity=false;
                        contract="General opamp port accounting only; internal signal state is not an energy capacitor and active dissipation is not thermally solved";
                    }
                    receipts.Add(new AssemblyAnalogIntervalReceipt(p.Id,before.Seconds,after.Seconds,work,storage,loss,defect,contract,identity));
                }
            }
            return receipts.AsReadOnly();
        }
        public static string Describe(PhysicalAssemblyRun run)
        {
            var rows=Reconstruct(run);
            var text=new StringBuilder("Independent accepted analog interval reconstruction\n");
            foreach(var group in rows.GroupBy(r=>r.Component))
            {
                text.Append(group.Key).Append(": intervals ").Append(group.Count()).Append("; max absolute closure ").Append(group.Max(r=>Math.Abs(r.Closure)).ToString("G8",CultureInfo.InvariantCulture)).AppendLine(" J");
                text.AppendLine(group.First().Contract);
                text.Append("Physical energy identity declared: ").AppendLine(group.All(r=>r.HasPhysicalEnergyIdentity)?"yes, only within the retained simplified model":"NO: port-work decomposition only");
            }
            return text.ToString();
        }
        public static string Csv(PhysicalAssemblyRun run)
        {
            var text=new StringBuilder("component,start_s,end_s,terminal_work_J,storage_increment_J,loss_or_export_J,BE_defect_J,closure_J,physical_energy_identity,contract\n");
            foreach(var row in Reconstruct(run))
            {
                string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
                string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
                text.AppendLine(string.Join(",",new[] {Q(row.Component),N(row.Start),N(row.End),N(row.TerminalWork),N(row.StorageIncrement),N(row.DissipatedOrExported),N(row.MethodDefect),N(row.Closure),row.HasPhysicalEnergyIdentity?"true":"false",Q(row.Contract)}));
            }
            return text.ToString();
        }
    }
}
