using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicNetworkRow
    {
        public double Start { get; }
        public double End { get; }
        public double ElectricalSource { get; }
        public double IncidentOptical { get; }
        public double UnabsorbedOptical { get; }
        public double RadiativeExport { get; }
        public double ExternalHeat { get; }
        public double FieldIncrement { get; }
        public double CarrierIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double MethodDefect { get; }
        public double TerminalTellegen { get; }
        public double Closure => ElectricalSource+IncidentOptical-UnabsorbedOptical-RadiativeExport-ExternalHeat-FieldIncrement-CarrierIncrement-ThermalIncrement-AmbientWork-MethodDefect;
        internal PhotovoltaicNetworkRow(PhysicalAssemblyRun run,int endpoint)
        {
            if(!run.Document.Components.Any(p=>p.Analog?.Photovoltaic!=null)||run.Document.Components.Any(p=>p.Analog!=null&&p.Analog.Photovoltaic==null)||run.Document.Components.Any(p=>p.Analog==null&&!p.Primitive.HasValue)) throw new ArgumentException("Actual photovoltaic junctions and explicit primitives only in this complete network review.");
            Start=run.Samples[endpoint-1].Seconds;
            End=run.Samples[endpoint].Seconds;
            double source=0,optical=0,unabsorbed=0,radiation=0,heat=0,field=0,carrier=0,thermal=0,ambient=0,defect=0,terminal=0;
            foreach(var part in run.Document.Components)
            {
                if(part.Analog?.Photovoltaic!=null)
                {
                    var interval=new PhotovoltaicInterval(run,part.Id,endpoint);
                    var p=interval.Reconstructed;
                    optical+=p.Step*p.IncidentWatts;
                    unabsorbed+=p.Step*p.UnabsorbedWatts;
                    radiation+=p.RadiationWork;
                    field+=p.FieldIncrement;
                    carrier+=p.CarrierIncrement;
                    thermal+=p.ThermalIncrement;
                    ambient+=p.AmbientWork;
                    defect+=p.FieldDefect;
                    terminal+=interval.TerminalWork;
                }
                else
                {
                    var p=new PowerStageComponentWork(run,part,endpoint);
                    source+=p.SourceEmfWork;
                    heat+=p.HeatOrAmbientExport;
                    field+=p.FieldIncrement;
                    defect+=p.MethodDefect;
                    terminal+=p.TerminalWork;
                }
            }
            ElectricalSource=source;
            IncidentOptical=optical;
            UnabsorbedOptical=unabsorbed;
            RadiativeExport=radiation;
            ExternalHeat=heat;
            FieldIncrement=field;
            CarrierIncrement=carrier;
            ThermalIncrement=thermal;
            AmbientWork=ambient;
            MethodDefect=defect;
            TerminalTellegen=terminal;
        }
    }
    public sealed class PhotovoltaicNetworkReview
    {
        public IReadOnlyList<PhotovoltaicNetworkRow> Rows { get; }
        public double Closure => Rows.Sum(p=>p.Closure);
        public PhotovoltaicNetworkReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained complete photovoltaic network window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new PhotovoltaicNetworkRow(run,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual complete optical/electrical photovoltaic network work\n");
            text.AppendLine("Electrical source EMFs / incident optical / unabsorbed optical "+N(Rows.Sum(p=>p.ElectricalSource))+" / "+N(Rows.Sum(p=>p.IncidentOptical))+" / "+N(Rows.Sum(p=>p.UnabsorbedOptical))+" J");
            text.AppendLine("Recombination radiation / external heat / chamber export "+N(Rows.Sum(p=>p.RadiativeExport))+" / "+N(Rows.Sum(p=>p.ExternalHeat))+" / "+N(Rows.Sum(p=>p.AmbientWork))+" J");
            text.AppendLine("Field / excess-carrier / sensible increments "+N(Rows.Sum(p=>p.FieldIncrement))+" / "+N(Rows.Sum(p=>p.CarrierIncrement))+" / "+N(Rows.Sum(p=>p.ThermalIncrement))+" J");
            text.AppendLine("Field method defects "+N(Rows.Sum(p=>p.MethodDefect))+" J; network closure "+N(Closure)+" J; maximum all-terminal Tellegen work sum "+N(Rows.Max(p=>Math.Abs(p.TerminalTellegen)))+" J");
            text.AppendLine("External load heat is actual graph work, not a replayed optical-output voltage. Incident optical energy is partitioned before absorption. Physical internal heat is not subtracted twice after sensible/chamber terms. Every finite bias or Thevenin load EMF contributes signed electrical source work. This network identity does not imply detailed-balance efficiency, realistic driver sink capability, spectral solar qualification or continuous-time accuracy.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,electrical_source_J,incident_optical_J,unabsorbed_optical_J,radiation_J,external_heat_J,field_increment_J,carrier_increment_J,thermal_increment_J,ambient_J,field_BE_J,closure_J,terminal_tellegen_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.ElectricalSource),N(p.IncidentOptical),N(p.UnabsorbedOptical),N(p.RadiativeExport),N(p.ExternalHeat),N(p.FieldIncrement),N(p.CarrierIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.MethodDefect),N(p.Closure),N(p.TerminalTellegen)));
            return text.ToString();
        }
    }
}
