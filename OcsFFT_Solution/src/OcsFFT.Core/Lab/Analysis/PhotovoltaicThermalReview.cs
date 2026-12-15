using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicThermalRow
    {
        public double Seconds { get; }
        public double LeadHeat { get; }
        public double DarkHeat { get; }
        public double InsulationHeat { get; }
        public double GenerationHeat { get; }
        public double CollectionHeat { get; }
        public double RecombinationHeat { get; }
        public double SensibleIncrement { get; }
        public double AmbientExport { get; }
        public double TotalHeat => LeadHeat+DarkHeat+InsulationHeat+GenerationHeat+CollectionHeat+RecombinationHeat;
        public double Residual => SensibleIncrement+AmbientExport-TotalHeat;
        internal PhotovoltaicThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var p=new PhotovoltaicInterval(run,component,endpoint).Reconstructed;
            Seconds=run.Samples[endpoint].Seconds;
            LeadHeat=p.Step*p.LeadHeat;
            DarkHeat=p.Step*p.JunctionHeat;
            InsulationHeat=p.Step*p.InsulationHeat;
            GenerationHeat=p.Step*p.GenerationHeat;
            CollectionHeat=p.Step*p.CollectionHeat;
            RecombinationHeat=p.Step*p.RecombinationHeat;
            SensibleIncrement=p.ThermalIncrement;
            AmbientExport=p.AmbientWork;
        }
    }
    public sealed class PhotovoltaicThermalReview
    {
        public IReadOnlyList<PhotovoltaicThermalRow> Rows { get; }
        public PhotovoltaicThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial optical/thermal window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new PhotovoltaicThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual illuminated die six-channel heat partition\n");
            text.AppendLine("Lead / dark junction / insulation heat "+N(Rows.Sum(p=>p.LeadHeat))+" / "+N(Rows.Sum(p=>p.DarkHeat))+" / "+N(Rows.Sum(p=>p.InsulationHeat))+" J");
            text.AppendLine("Generation / collection / nonradiative recombination heat "+N(Rows.Sum(p=>p.GenerationHeat))+" / "+N(Rows.Sum(p=>p.CollectionHeat))+" / "+N(Rows.Sum(p=>p.RecombinationHeat))+" J");
            text.AppendLine("Total physical heat "+N(Rows.Sum(p=>p.TotalHeat))+" J; sensible increment "+N(Rows.Sum(p=>p.SensibleIncrement))+" J; chamber export "+N(Rows.Sum(p=>p.AmbientExport))+" J");
            text.AppendLine("Thermal residual "+N(Rows.Sum(p=>p.Residual))+" J; maximum interval thermal residual "+N(Rows.Max(p=>Math.Abs(p.Residual)))+" J");
            text.AppendLine("Generation heat includes unconverted absorbed photons and photon energy above the stored pair gap. Collection heat is (gap voltage + signed junction voltage)*collected charge rate: photovoltaic forward polarity reduces it by actual electrical output. Radiative recombination leaves optically and is not heat. The support contract keeps each physical heat channel nonnegative. This lump does not resolve temperature gradients, luminescence spectrum, optical entropy, thermal hot spots, package fatigue or damage; no solar detailed-balance limit is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,lead_J,dark_junction_J,insulation_J,generation_J,collection_J,nonradiative_recombination_J,total_heat_J,sensible_increment_J,ambient_export_J,thermal_residual_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.LeadHeat),N(p.DarkHeat),N(p.InsulationHeat),N(p.GenerationHeat),N(p.CollectionHeat),N(p.RecombinationHeat),N(p.TotalHeat),N(p.SensibleIncrement),N(p.AmbientExport),N(p.Residual)));
            return text.ToString();
        }
    }
}
