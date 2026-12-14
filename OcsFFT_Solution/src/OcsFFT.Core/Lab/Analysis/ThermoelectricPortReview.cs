using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricPortRow
    {
        public string Pin { get; }
        public double Charge { get; }
        public double AbsoluteWork { get; }
        public double ReturnRelativeWork { get; }
        internal ThermoelectricPortRow(string pin,double charge,double absolute,double relative)
        {
            Pin=pin;
            Charge=charge;
            AbsoluteWork=absolute;
            ReturnRelativeWork=relative;
        }
    }
    public sealed class ThermoelectricPortReview
    {
        public IReadOnlyList<ThermoelectricPortRow> Pins { get; }
        public double MaximumKcl { get; }
        public double BranchCharge { get; }
        public double LeakCharge { get; }
        public double DisplacementCharge { get; }
        public double PlateChargeIncrement { get; }
        public double BranchMagneticWork { get; }
        public double MagneticIncrement { get; }
        public double MagneticDefect { get; }
        public double ElectricWork { get; }
        public double ElectricIncrement { get; }
        public double ElectricDefect { get; }
        public ThermoelectricPortReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent reciprocal module required.");
            var charge=new double[2];
            var absolute=new double[2];
            var relative=new double[2];
            double kcl=0,branch=0,leak=0,displacement=0,plate=0,magWork=0,magIncrement=0,magDefect=0,capWork=0,capIncrement=0,capDefect=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                var old=run.Samples[index-1];
                double dt=point.Seconds-old.Seconds;
                double n=point.NodeVolts[part.Node("N")];
                double v=point.NodeVolts[part.Node("P")]-n;
                double before=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
                double amps=point.State(run.Layout,part,ThermoelectricModel.Current),oldAmps=old.State(run.Layout,part,ThermoelectricModel.Current);
                for(int pin=0;pin<2;pin++)
                {
                    string name=ThermoelectricModel.Pins[pin];
                    double current=point.TerminalCurrents[component+":"+name];
                    double volts=point.NodeVolts[part.Node(name)];
                    charge[pin]+=dt*current;
                    absolute[pin]+=dt*volts*current;
                    relative[pin]+=dt*(volts-n)*current;
                }
                kcl=Math.Max(kcl,Math.Abs(point.TerminalCurrents[component+":P"]+point.TerminalCurrents[component+":N"]));
                branch+=dt*amps;
                leak+=dt*v/m.V("leakOhms");
                displacement+=m.V("pinFarads")*(v-before);
                plate+=m.V("pinFarads")*(v-before);
                magWork+=m.V("inductance")*amps*(amps-oldAmps);
                magIncrement+=.5*m.V("inductance")*(amps*amps-oldAmps*oldAmps);
                magDefect+=.5*m.V("inductance")*(amps-oldAmps)*(amps-oldAmps);
                capWork+=m.V("pinFarads")*v*(v-before);
                capIncrement+=.5*m.V("pinFarads")*(v*v-before*before);
                capDefect+=.5*m.V("pinFarads")*(v-before)*(v-before);
            }
            Pins=Array.AsReadOnly(Enumerable.Range(0,2).Select(i=>new ThermoelectricPortRow(ThermoelectricModel.Pins[i],charge[i],absolute[i],relative[i])).ToArray());
            MaximumKcl=kcl;
            BranchCharge=branch;
            LeakCharge=leak;
            DisplacementCharge=displacement;
            PlateChargeIncrement=plate;
            BranchMagneticWork=magWork;
            MagneticIncrement=magIncrement;
            MagneticDefect=magDefect;
            ElectricWork=capWork;
            ElectricIncrement=capIncrement;
            ElectricDefect=capDefect;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual two-terminal charge, gauge work and field identities\n");
            foreach(var pin in Pins) text.AppendLine(pin.Pin+" | charge "+N(pin.Charge)+" C | absolute-gauge / N-relative work "+N(pin.AbsoluteWork)+" / "+N(pin.ReturnRelativeWork)+" J");
            text.AppendLine("Maximum pin KCL "+N(MaximumKcl)+" A; total gauge difference "+N(Pins.Sum(p=>p.AbsoluteWork-p.ReturnRelativeWork))+" J");
            text.AppendLine("P charge minus branch/leak/displacement "+N(Pins[0].Charge-BranchCharge-LeakCharge-DisplacementCharge)+" C; displacement minus plate increment "+N(DisplacementCharge-PlateChargeIncrement)+" C");
            text.AppendLine("Magnetic work - increment - BE defect "+N(BranchMagneticWork-MagneticIncrement-MagneticDefect)+" J; electric identity "+N(ElectricWork-ElectricIncrement-ElectricDefect)+" J");
            text.AppendLine("Positive current/work enters each named terminal. Individual absolute-gauge work depends on reference; all-terminal work is gauge-invariant when KCL closes. N may float. Branch charge can flow from thermally generated EMF without external source input. P-plate charge belongs only to the parallel capacitor and is not the time integral of total branch current. Field BE defects are numerical and not Joule heat.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,charge_C,absolute_gauge_work_J,N_relative_work_J\n");
            foreach(var pin in Pins) text.AppendLine(string.Join(",",pin.Pin,N(pin.Charge),N(pin.AbsoluteWork),N(pin.ReturnRelativeWork)));
            return text.ToString();
        }
    }
}
