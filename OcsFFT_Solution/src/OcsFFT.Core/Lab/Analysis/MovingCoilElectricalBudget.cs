using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilElectricalRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double TerminalWork { get; }
        public double CoilJoule { get; }
        public double InsulationHeat { get; }
        public double BackEmfWork { get; }
        public double MagneticWork { get; }
        public double ElectricWork { get; }
        public double MagneticIncrement { get; }
        public double ElectricIncrement { get; }
        public double FieldDefect { get; }
        public double TerminalBalance => TerminalWork-CoilJoule-InsulationHeat-BackEmfWork-MagneticWork-ElectricWork;
        public double FieldIdentity => MagneticWork+ElectricWork-MagneticIncrement-ElectricIncrement-FieldDefect;
        internal MovingCoilElectricalRow(MovingCoilModel m,double seconds,double dt,double volts,double oldVolts,double amps,double oldAmps,double x,double u,double kelvin,double terminal)
        {
            Seconds=seconds;
            Step=dt;
            TerminalWork=terminal;
            double resistance=m.V("resistance")*(1+m.V("resistanceAlpha")*(kelvin-m.V("referenceKelvin")));
            double bl=m.V("forceFactor")/(1+x*x/(m.V("factorLength")*m.V("factorLength")));
            CoilJoule=dt*resistance*amps*amps;
            InsulationHeat=dt*volts*volts/m.V("leakOhms");
            BackEmfWork=dt*bl*u*amps;
            MagneticWork=m.V("inductance")*amps*(amps-oldAmps);
            ElectricWork=m.V("pinFarads")*volts*(volts-oldVolts);
            MagneticIncrement=.5*m.V("inductance")*(amps*amps-oldAmps*oldAmps);
            ElectricIncrement=.5*m.V("pinFarads")*(volts*volts-oldVolts*oldVolts);
            FieldDefect=.5*m.V("inductance")*(amps-oldAmps)*(amps-oldAmps)+.5*m.V("pinFarads")*(volts-oldVolts)*(volts-oldVolts);
        }
    }
    public sealed class MovingCoilElectricalBudget
    {
        public IReadOnlyList<MovingCoilElectricalRow> Rows { get; }
        public double GrossTerminalInput { get; }
        public double GrossTerminalReturn { get; }
        public double GrossElectromechanicalInput { get; }
        public double GrossElectromechanicalReturn { get; }
        public MovingCoilElectricalBudget(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained electrical receipts required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            var rows=new List<MovingCoilElectricalRow>();
            double input=0,returned=0,motoring=0,generating=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var p=run.Samples[index];
                var old=run.Samples[index-1];
                double dt=p.Seconds-old.Seconds;
                double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")];
                double ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
                double work=dt*MovingCoilModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
                var row=new MovingCoilElectricalRow(m,p.Seconds,dt,v,ov,p.State(run.Layout,part,MovingCoilModel.Current),old.State(run.Layout,part,MovingCoilModel.Current),
                    p.State(run.Layout,part,MovingCoilModel.Position),p.State(run.Layout,part,MovingCoilModel.Velocity),p.State(run.Layout,part,MovingCoilModel.Temperature),work);
                rows.Add(row);
                input+=Math.Max(0,work);
                returned+=Math.Max(0,-work);
                motoring+=Math.Max(0,row.BackEmfWork);
                generating+=Math.Max(0,-row.BackEmfWork);
            }
            Rows=rows.AsReadOnly();
            GrossTerminalInput=input;
            GrossTerminalReturn=returned;
            GrossElectromechanicalInput=motoring;
            GrossElectromechanicalReturn=generating;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent winding/insulation/terminal-field electrical work budget\n");
            text.AppendLine("Gross terminal input / returned "+N(GrossTerminalInput)+" / "+N(GrossTerminalReturn)+" J; net "+N(GrossTerminalInput-GrossTerminalReturn)+" J");
            text.AppendLine("Gross electrical-to-mechanical / regenerative exchange "+N(GrossElectromechanicalInput)+" / "+N(GrossElectromechanicalReturn)+" J");
            text.AppendLine("Winding Joule / insulation work "+N(Rows.Sum(p=>p.CoilJoule))+" / "+N(Rows.Sum(p=>p.InsulationHeat))+" J");
            text.AppendLine("Magnetic / terminal electric endpoint work "+N(Rows.Sum(p=>p.MagneticWork))+" / "+N(Rows.Sum(p=>p.ElectricWork))+" J");
            text.AppendLine("Maximum electrical decomposition residual "+N(Rows.Max(p=>Math.Abs(p.TerminalBalance)))+" J; maximum electrical field identity "+N(Rows.Max(p=>Math.Abs(p.FieldIdentity)))+" J");
            text.AppendLine("This independently reconstructs electrical paths only. Cavity compressive energy belongs downstream of the reciprocal mechanical port, not a parallel electrical capacitor. Returned terminal work can be magnetic or mechanical release and is not automatically useful recovered source energy. Gross input/return retain sign cancellation without inventing efficiency. Finite source and amplifier losses are outside this device electrical sub-budget. No clamp, current limiter or real driver sink capability is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,terminal_J,coil_J,insulation_J,back_EMF_J,magnetic_work_J,electric_work_J,magnetic_increment_J,electric_increment_J,electrical_BE_J,decomposition_residual_J,field_identity_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.TerminalWork),N(p.CoilJoule),N(p.InsulationHeat),N(p.BackEmfWork),N(p.MagneticWork),N(p.ElectricWork),N(p.MagneticIncrement),N(p.ElectricIncrement),N(p.FieldDefect),N(p.TerminalBalance),N(p.FieldIdentity)));
            return text.ToString();
        }
    }
}
