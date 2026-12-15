using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public PhotovoltaicConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double CombinedClosure => TerminalWork+Reconstructed.OpticalWork-Reconstructed.RadiationWork-Reconstructed.FieldIncrement-Reconstructed.FieldDefect-Reconstructed.CarrierIncrement-Reconstructed.ThermalIncrement-Reconstructed.AmbientWork;
        public PhotovoltaicInterval(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial illuminated-junction interval required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent finite-carrier photovoltaic junction required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Component=component;
            Start=old.Seconds;
            End=p.Seconds;
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")];
            double ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            Reconstructed=new PhotovoltaicConstitutive(m,Step,v,ov,p.State(run.Layout,part,PhotovoltaicModel.Junction),old.State(run.Layout,part,PhotovoltaicModel.Junction),
                p.State(run.Layout,part,PhotovoltaicModel.Carrier),old.State(run.Layout,part,PhotovoltaicModel.Carrier),p.State(run.Layout,part,PhotovoltaicModel.Temperature),old.State(run.Layout,part,PhotovoltaicModel.Temperature),part.Environment.At((Start+End)*.5),part.Drive.At((Start+End)*.5));
            TerminalWork=Step*PhotovoltaicModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=Math.Max(Math.Abs(p.TerminalCurrents[component+":P"]-Reconstructed.TerminalAmps),Math.Abs(p.TerminalCurrents[component+":N"]+Reconstructed.TerminalAmps));
            double maximum=0;
            foreach(var observation in Reconstructed.Observations)
            {
                if(!p.Observations.TryGetValue(component+".photovoltaic."+observation.Key,out var actual)||actual.Unit!=observation.Value.Unit) throw new ArgumentException("Missing/differently dimensioned photovoltaic observation "+observation.Key);
                maximum=Math.Max(maximum,Math.Abs(actual.Value-observation.Value.Value));
            }
            MaximumObservationResidual=maximum;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual finite-carrier photovoltaic interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; actual terminal / junction "+N(p.Volts)+" / "+N(p.JunctionVolts)+" V; die/chamber "+N(p.Kelvin)+" / "+N(p.Ambient)+" K");
            text.AppendLine("Incident irradiance "+N(p.Irradiance)+" W/m²; incident / absorbed / unabsorbed "+N(p.IncidentWatts)+" / "+N(p.AbsorbedWatts)+" / "+N(p.UnabsorbedWatts)+" W");
            text.AppendLine("Excess-pair reservoir "+N(p.CarrierCharge)+" C; generation / collection / recombination "+N(p.GeneratedAmps)+" / "+N(p.CollectedAmps)+" / "+N(p.RecombinedAmps)+" A");
            text.AppendLine("Terminal / lead / dark-junction / depletion current "+N(p.TerminalAmps)+" / "+N(p.LeadAmps)+" / "+N(p.DarkAmps)+" / "+N(p.ChargeAmps)+" A");
            text.AppendLine("Lead / dark-junction / insulation heat "+N(p.LeadHeat)+" / "+N(p.JunctionHeat)+" / "+N(p.InsulationHeat)+" W");
            text.AppendLine("Generation thermalization / collection thermalization / nonradiative recombination "+N(p.GenerationHeat)+" / "+N(p.CollectionHeat)+" / "+N(p.RecombinationHeat)+" W");
            text.AppendLine("All-pin electrical / absorbed optical / recombination-radiation work "+N(TerminalWork)+" / "+N(p.OpticalWork)+" / "+N(p.RadiationWork)+" J");
            text.AppendLine("Electrostatic field / carrier / sensible increments "+N(p.FieldIncrement)+" / "+N(p.CarrierIncrement)+" / "+N(p.ThermalIncrement)+" J; field BE defect "+N(p.FieldDefect)+" J");
            text.AppendLine("Chamber export "+N(p.AmbientWork)+" J; combined closure "+N(CombinedClosure)+" J; residual-work identity difference "+N(p.Closure-p.ResidualWork)+" J");
            text.AppendLine("Internal KCL "+N(p.JunctionResidual)+" A; excess-charge residual "+N(p.CarrierResidual)+" C; thermal residual "+N(p.ThermalResidual)+" J");
            text.AppendLine("Pin reconstruction "+N(MaximumPinResidual)+" A; maximum mixed-unit observation difference "+N(MaximumObservationResidual));
            text.AppendLine("Positive P-to-N voltage is reverse bias. Negative electrical work can be optical conversion or release of declared initial charge/heat stores. Carrier excess charge is not terminal electrostatic charge. Optical input is evaluated at the actual interval midpoint; reflected/transmitted energy never enters the die heat balance. This shared-evaluator receipt is not independent law validation, detailed balance, broadband solar efficiency, noise or manufacturer qualification.");
            return text.ToString();
        }
    }
    public sealed class PhotovoltaicHistory
    {
        public IReadOnlyList<PhotovoltaicInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double OpticalWork => Intervals.Sum(p=>p.Reconstructed.OpticalWork);
        public double RadiationWork => Intervals.Sum(p=>p.Reconstructed.RadiationWork);
        public double CarrierIncrement => Intervals.Sum(p=>p.Reconstructed.CarrierIncrement);
        public double FieldIncrement => Intervals.Sum(p=>p.Reconstructed.FieldIncrement);
        public double FieldDefect => Intervals.Sum(p=>p.Reconstructed.FieldDefect);
        public double ThermalIncrement => Intervals.Sum(p=>p.Reconstructed.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.Reconstructed.AmbientWork);
        public double Closure => TerminalWork+OpticalWork-RadiationWork-CarrierIncrement-FieldIncrement-FieldDefect-ThermalIncrement-AmbientWork;
        public PhotovoltaicHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty photovoltaic history required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new PhotovoltaicInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual illuminated-junction optical/electrical/thermal history\n");
            text.AppendLine("Electrical input / absorbed optical / radiative export "+N(TerminalWork)+" / "+N(OpticalWork)+" / "+N(RadiationWork)+" J");
            text.AppendLine("Field / excess-pair / sensible increments "+N(FieldIncrement)+" / "+N(CarrierIncrement)+" / "+N(ThermalIncrement)+" J");
            text.AppendLine("Field BE defect / chamber export "+N(FieldDefect)+" / "+N(AmbientWork)+" J; combined closure "+N(Closure)+" J");
            text.AppendLine("Physical internal heat "+N(Intervals.Sum(p=>p.Step*p.Reconstructed.Heat))+" J (already enters sensible/chamber accounting)");
            text.AppendLine("Stored initial carriers can deliver electrical output after light removal. Signed finite-window optical conversion is not a steady-state efficiency grade. Numerical electrostatic defects are distinct from heat; carrier storage is linear in excess charge and has no quadratic field BE defect. This receipt does not establish convergence, actual rendering or calibration.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,terminal_J,absorbed_optical_J,radiation_J,carrier_increment_J,field_increment_J,field_BE_J,sensible_increment_J,ambient_J,heat_W,closure_J,junction_residual_A,carrier_residual_C,thermal_residual_J\n");
            foreach(var interval in Intervals)
            {
                var p=interval.Reconstructed;
                text.AppendLine(string.Join(",",N(interval.Start),N(interval.End),N(interval.TerminalWork),N(p.OpticalWork),N(p.RadiationWork),N(p.CarrierIncrement),N(p.FieldIncrement),N(p.FieldDefect),N(p.ThermalIncrement),N(p.AmbientWork),N(p.Heat),N(interval.CombinedClosure),N(p.JunctionResidual),N(p.CarrierResidual),N(p.ThermalResidual)));
            }
            return text.ToString();
        }
    }
}
