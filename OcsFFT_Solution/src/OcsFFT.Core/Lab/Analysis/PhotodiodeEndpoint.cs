using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotodiodeEndpoint
    {
        public ComponentInstanceId Owner { get; }
        public double PhysicalSeconds { get; }
        public double Voltage { get; }
        public double ConductionCurrentAmps { get; }
        public double ConductionAbsorbedWatts { get; }
        public double? StorageCurrentAmps { get; }
        public double? TerminalCurrentAmps { get; }
        public double? TerminalAbsorbedWatts { get; }
        public double TransmittedOpticalWatts { get; }
        public double PrescribedPhotocurrentAmps { get; }
        public double? ConductionConversionFraction { get; }
        public string OpticalDescription { get; }
        private PhotodiodeEndpoint(ComponentInstanceId owner,PartTemplate template,PartValue value,
            IList<DiodeElement> compiled,TransientResult publication)
        {
            if(owner.IsEmpty||template==null||value?.Junction?.Illumination==null||compiled==null
                ||publication==null||!publication.Ok||publication.Time==null||publication.Time.Length==0||publication.BranchStates==null)
                throw new ArgumentException("Photodiode endpoint requires a configured spectrum, compiled diode and successful accepted electrical publication.");
            var optical=value.Junction.Illumination;
            optical.ValidatePackage(template.Definition.Value,template.Footprint);
            DiodeElement diode=null;
            foreach(var candidate in compiled)
            {
                if(candidate.Owner!=owner) continue;
                if(diode!=null) throw new ArgumentException("Duplicate compiled photodiode owner.");
                diode=candidate;
            }
            if(diode==null||!ReferenceEquals(diode.Model.Extension,value.Junction)
                ||!ReferenceEquals(diode.Model.SaturationCurrent,value.Primary)
                ||!ReferenceEquals(diode.Model.Emission,value.Source)
                ||!ReferenceEquals(diode.Model.SeriesResistance,value.SeriesResistance))
                throw new ArgumentException("Current optical/dark parameters are not those of the compiled photodiode; rebuild before reading evidence.");
            double time=publication.Time[publication.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Invalid accepted endpoint timestamp.");
            TransientBranchState conduction=null;
            foreach(var branch in publication.BranchStates)
            {
                if(branch.Owner!=owner) continue;
                if(conduction!=null) throw new ArgumentException("Duplicate accepted photodiode conduction branch.");
                conduction=branch;
            }
            if(conduction==null||!conduction.IsDiode||!conduction.IsCurrentDetermined||conduction.PhysicalSeconds!=time
                ||conduction.TerminalA!=diode.Anode||conduction.TerminalB!=diode.Cathode)
                throw new ArgumentException("Missing, stale or oppositely oriented accepted photodiode conduction branch.");
            double voltage=conduction.VoltageAminusB;
            double current=conduction.CurrentAtoBAmps;
            diode.Model.CheckValidity(voltage);
            double expected=diode.Model.Current(voltage,out _);
            if(!Close(current,expected)||!Close(conduction.AbsorbedPowerWatts,voltage*current))
                throw new ArgumentException("Accepted conduction evidence does not satisfy the selected illuminated diode law and V*I.");
            Owner=owner;
            PhysicalSeconds=time;
            Voltage=voltage;
            ConductionCurrentAmps=current;
            ConductionAbsorbedWatts=conduction.AbsorbedPowerWatts;
            TransmittedOpticalWatts=optical.TotalTransmittedPower();
            PrescribedPhotocurrentAmps=optical.TotalPhotocurrent();
            OpticalDescription=optical.Describe();
            if(value.Junction.Depletion!=null)
            {
                var storage=JunctionStorageEvidence.Create(owner,value,publication);
                StorageCurrentAmps=storage.DisplacementCurrentAmps;
                TerminalCurrentAmps=storage.TerminalCurrentAmps;
                TerminalAbsorbedWatts=storage.TerminalElectricalPowerWatts;
            }
            else
            {
                TerminalCurrentAmps=current;
                TerminalAbsorbedWatts=ConductionAbsorbedWatts;
            }
            if(TransmittedOpticalWatts>0&&ConductionAbsorbedWatts<=0)
                ConductionConversionFraction=-ConductionAbsorbedWatts/TransmittedOpticalWatts;
        }
        public static PhotodiodeEndpoint Create(ComponentInstanceId owner,PartTemplate template,PartValue value,
            IList<DiodeElement> compiled,TransientResult publication)
        {
            return new PhotodiodeEndpoint(owner,template,value,compiled,publication);
        }
        private static bool Close(double actual,double expected)
        {
            return double.IsFinite(actual)&&double.IsFinite(expected)
                &&Math.Abs(actual-expected)<=1e-12+1e-8*Math.Max(Math.Abs(actual),Math.Abs(expected));
        }
        public string Describe()
        {
            var text=new StringBuilder("ACCEPTED ELECTRICAL ENDPOINT WITH PRESCRIBED OPTICAL INPUT\n");
            text.Append("Owner ").Append(Owner.Value).Append("; accepted time ").Append(N(PhysicalSeconds)).AppendLine(" s");
            text.Append("Anode-minus-cathode voltage ").Append(N(Voltage)).Append(" V; conduction anode current ").Append(N(ConductionCurrentAmps)).AppendLine(" A");
            text.Append("Conduction absorbed electrical power ").Append(N(ConductionAbsorbedWatts)).AppendLine(" W");
            text.Append("Terminal current ").Append(Optional(TerminalCurrentAmps)).Append(" A; terminal absorbed power ").Append(Optional(TerminalAbsorbedWatts)).AppendLine(" W");
            text.Append("Storage displacement current ").Append(Optional(StorageCurrentAmps)).AppendLine(" A (blank when absent or not determined)");
            text.Append("Prescribed transmitted input ").Append(N(TransmittedOpticalWatts)).Append(" W; prescribed collected current ").Append(N(PrescribedPhotocurrentAmps)).AppendLine(" A");
            text.Append("Net photovoltaic conduction fraction ").AppendLine(Optional(ConductionConversionFraction));
            text.AppendLine("Electrical quantities above are accepted endpoint data. Optical quantities are prescribed settings, not measurements or a solved optical trajectory. Matching the current law at this endpoint is not proof that every retained historical sample used these settings. Capacitive release can contribute to terminal output and is not counted as fresh optical conversion. Absorbed electrical power is not itself heat without a thermal model. No integrated photon energy, heat balance or optical work is invented.");
            text.AppendLine(OpticalDescription);
            return text.ToString();
        }
        public string ToCsv()
        {
            var text=new StringBuilder("# accepted electrical endpoint; optical input is prescribed, not measured\nowner,time_s,voltage_V,conduction_A,conduction_absorbed_W,storage_A,terminal_A,terminal_absorbed_W,transmitted_optical_W,prescribed_photocurrent_A,conduction_conversion_fraction\n");
            text.Append('"').Append(Owner.Value.Replace("\"","\"\"")).Append("\",").Append(N(PhysicalSeconds)).Append(',').Append(N(Voltage)).Append(',')
                .Append(N(ConductionCurrentAmps)).Append(',').Append(N(ConductionAbsorbedWatts)).Append(',').Append(Optional(StorageCurrentAmps)).Append(',')
                .Append(Optional(TerminalCurrentAmps)).Append(',').Append(Optional(TerminalAbsorbedWatts)).Append(',').Append(N(TransmittedOpticalWatts)).Append(',')
                .Append(N(PrescribedPhotocurrentAmps)).Append(',').Append(Optional(ConductionConversionFraction)).AppendLine();
            return text.ToString();
        }
        private static string Optional(double? value)
        {
            return value.HasValue?N(value.Value):"";
        }
        private static string N(double value)
        {
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite accepted optical readback.");
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
