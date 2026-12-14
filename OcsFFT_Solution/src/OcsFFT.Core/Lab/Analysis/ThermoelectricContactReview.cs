using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricContactRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public string Face { get; }
        public double FaceKelvin { get; }
        public double ReservoirKelvin { get; }
        public double Conductance { get; }
        public double ExportWatts { get; }
        public double EntropyGeneration { get; }
        public double FaceEntropyOut { get; }
        public double ReservoirEntropyIn { get; }
        public double EntropyIdentity => ReservoirEntropyIn-FaceEntropyOut-EntropyGeneration;
        internal ThermoelectricContactRow(double seconds,double step,string face,double kelvin,double reservoir,double conductance)
        {
            Seconds=seconds;
            Step=step;
            Face=face;
            FaceKelvin=kelvin;
            ReservoirKelvin=reservoir;
            Conductance=conductance;
            ExportWatts=conductance*(kelvin-reservoir);
            FaceEntropyOut=ExportWatts/kelvin;
            ReservoirEntropyIn=ExportWatts/reservoir;
            EntropyGeneration=conductance*(kelvin-reservoir)*(kelvin-reservoir)/(kelvin*reservoir);
        }
    }
    public sealed class ThermoelectricContactReview
    {
        public IReadOnlyList<ThermoelectricContactRow> Rows { get; }
        public ThermoelectricContactReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual nonempty trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.Thermoelectric??throw new ArgumentException("Independent reciprocal module required.");
            var rows=new List<ThermoelectricContactRow>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                double start=run.Samples[index-1].Seconds,dt=point.Seconds-start;
                double chamber=part.Environment.At((start+point.Seconds)*.5);
                rows.Add(new ThermoelectricContactRow(point.Seconds,dt,"hot",point.State(run.Layout,part,ThermoelectricModel.Hot),chamber+model.V("hotAmbientOffset"),model.V("hotAmbientConductance")));
                rows.Add(new ThermoelectricContactRow(point.Seconds,dt,"cold",point.State(run.Layout,part,ThermoelectricModel.Cold),chamber+model.V("coldAmbientOffset"),model.V("coldAmbientConductance")));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent two-reservoir finite-contact entropy and work\n");
            foreach(var group in Rows.GroupBy(p=>p.Face))
            {
                text.AppendLine(group.Key+" | signed exported heat "+N(group.Sum(p=>p.Step*p.ExportWatts))+" J | reservoir entropy input "+N(group.Sum(p=>p.Step*p.ReservoirEntropyIn))+" J/K");
                text.AppendLine("  face entropy out "+N(group.Sum(p=>p.Step*p.FaceEntropyOut))+" J/K | positive contact entropy generated "+N(group.Sum(p=>p.Step*p.EntropyGeneration))+" J/K");
                text.AppendLine("  maximum absolute contact entropy identity "+N(group.Max(p=>Math.Abs(p.EntropyIdentity)))+" W/K");
                text.AppendLine("  observed face/reservoir difference min/max "+N(group.Min(p=>p.FaceKelvin-p.ReservoirKelvin))+" / "+N(group.Max(p=>p.FaceKelvin-p.ReservoirKelvin))+" K");
            }
            text.AppendLine("Each contact is a finite passive thermal conductance, including the explicitly zero insulated case. Heat can flow inward while contact entropy generation remains nonnegative. Reservoir offsets track actual prescribed chamber at the interval midpoint. Chamber jumps change a boundary condition, not face temperature or initial energy instantaneously. These prescribed reservoirs require external energy control; no heat sink mass, fan, radiation or HVAC work is simulated or silently included in efficiency.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,face,face_K,reservoir_K,conductance_WpK,export_W,face_entropy_out_WpK,reservoir_entropy_in_WpK,contact_entropy_WpK,identity_WpK\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),p.Face,N(p.FaceKelvin),N(p.ReservoirKelvin),N(p.Conductance),N(p.ExportWatts),N(p.FaceEntropyOut),N(p.ReservoirEntropyIn),N(p.EntropyGeneration),N(p.EntropyIdentity)));
            return text.ToString();
        }
    }
}
