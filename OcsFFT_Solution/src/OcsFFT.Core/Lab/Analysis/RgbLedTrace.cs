using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RgbLedTraceSample
    {
        public double PhysicalSeconds { get; }
        public IReadOnlyList<double?> ForwardVoltage { get; }
        public IReadOnlyList<double?> ForwardCurrent { get; }
        public IReadOnlyList<double?> ElectricalPower { get; }
        public double? CurrentEnteringCommon { get; }
        internal RgbLedTraceSample(double time,bool commonAnode,double?[] voltage,double?[] current)
        {
            PhysicalSeconds=time;
            ForwardVoltage=Array.AsReadOnly((double?[])voltage.Clone());
            ForwardCurrent=Array.AsReadOnly((double?[])current.Clone());
            var power=new double?[3]; bool complete=true; double common=0;
            for(int i=0;i<3;i++)
            {
                if(voltage[i].HasValue!=current[i].HasValue) throw new ArgumentException("RGB trace voltage/current presence mismatch.");
                if(voltage[i].HasValue)
                {
                    power[i]=voltage[i].Value*current[i].Value;
                    common+=(commonAnode?1:-1)*current[i].Value;
                    if(!double.IsFinite(power[i].Value)) throw new ArgumentException("RGB trace power overflow.");
                }
                else complete=false;
            }
            if(!double.IsFinite(common)) throw new ArgumentException("RGB trace common-current overflow.");
            ElectricalPower=Array.AsReadOnly(power);
            if(complete) CurrentEnteringCommon=common;
        }
    }
    public sealed class RgbLedTraceChannel
    {
        public string Channel { get; }
        public int AvailableSamples { get; }
        public double? MinimumCurrentAmps { get; }
        public double? MaximumCurrentAmps { get; }
        public double? MeanCurrentAmps { get; }
        public double? RmsCurrentAmps { get; }
        public double? IntegratedElectricalJoules { get; }
        public double? ReverseBiasFraction { get; }
        internal RgbLedTraceChannel(int channel,IReadOnlyList<RgbLedTraceSample> rows)
        {
            Channel=RgbLedModel.ColorPin(channel);
            double minimum=double.PositiveInfinity,maximum=double.NegativeInfinity;
            int available=0;
            foreach(var row in rows)
            {
                var current=row.ForwardCurrent[channel]; if(!current.HasValue) continue;
                available++; minimum=Math.Min(minimum,current.Value); maximum=Math.Max(maximum,current.Value);
            }
            AvailableSamples=available;
            if(available==0) return;
            MinimumCurrentAmps=minimum; MaximumCurrentAmps=maximum;
            // Integrals are over the retained voltage knots only, not every
            // adaptive solver step. Single points have no fabricated duration.
            if(rows.Count<2||available!=rows.Count) return;
            double area=0,square=0,energy=0,reverseDuration=0;
            for(int i=1;i<rows.Count;i++)
            {
                var a=rows[i-1]; var b=rows[i]; double dt=b.PhysicalSeconds-a.PhysicalSeconds;
                double ia=a.ForwardCurrent[channel].Value,ib=b.ForwardCurrent[channel].Value;
                area+=dt*(ia*.5+ib*.5);
                square+=dt*(ia*ia*.5+ib*ib*.5);
                energy+=dt*(a.ElectricalPower[channel].Value*.5+b.ElectricalPower[channel].Value*.5);
                double va=a.ForwardVoltage[channel].Value,vb=b.ForwardVoltage[channel].Value;
                if(va<0&&vb<0) reverseDuration+=dt;
                else if(va<0||vb<0)
                {
                    // Explicit linear interpolation of voltage only for this
                    // reported retained-knot crossing estimate.
                    double fraction=Math.Abs(va)/(Math.Abs(va)+Math.Abs(vb));
                    reverseDuration+=dt*(va<0?fraction:1-fraction);
                }
            }
            double duration=rows[rows.Count-1].PhysicalSeconds-rows[0].PhysicalSeconds;
            if(!double.IsFinite(area)||!double.IsFinite(square)||!double.IsFinite(energy)||duration<=0)
                throw new ArgumentException("RGB retained-knot integral overflow or invalid interval.");
            MeanCurrentAmps=area/duration; RmsCurrentAmps=Math.Sqrt(Math.Max(0,square/duration));
            IntegratedElectricalJoules=energy; ReverseBiasFraction=reverseDuration/duration;
        }
    }
    /// <summary>Fixed-temperature memoryless diode-law reconstruction at the
    /// retained solved voltage knots. Not an optical waveform or work ledger.</summary>
    public sealed class RgbLedTrace
    {
        public ComponentInstanceId Owner { get; }
        public bool CommonAnode { get; }
        public double TemperatureKelvin { get; }
        public bool LastAcceptedBeforeFault { get; }
        public IReadOnlyList<RgbLedTraceSample> Samples { get; }
        public IReadOnlyList<RgbLedTraceChannel> Channels { get; }
        public string Interpretation { get; }="RGB currents are reconstructed from retained simulated voltage knots using the compiled fixed-temperature, memoryless diode law. Endpoint inventory is checked separately. Trapezoidal time summaries use retained knots, not all adaptive steps, and are not the accepted solver work ledger. Reverse-bias fraction linearly interpolates only retained voltage crossings. Missing color branches remain unavailable. Electrical joules are not optical output or a thermal heat partition. No luminous spectrum, recovery or charge dynamics are inferred.";
        private RgbLedTrace(RgbTerminalBinding binding,TransientResult run,IList<DiodeElement> diodes,int maximumSamples)
        {
            if(binding==null||run?.Time==null||run.Time.Length==0||run.Time.Length>maximumSamples||maximumSamples<1||maximumSamples>1000000)
                throw new ArgumentException("RGB trace requires 1..1000000 bounded retained voltage knots.");
            binding.ValidateCompiled(diodes); binding.ValidateAcceptedEndpoint(run);
            Owner=binding.Owner; CommonAnode=binding.CommonAnode; LastAcceptedBeforeFault=!run.Ok;
            var models=new DiodeModel[3]; var voltage=new double[3][]; double? temperature=null;
            foreach(var diode in diodes)
                foreach(var channel in binding.Channels) if(channel.Primitive==diode.Owner)
                {
                    if(temperature.HasValue&&temperature.Value!=diode.Model.TemperatureKelvin)
                        throw new ArgumentException("RGB shared trace requires a single explicit fixed model temperature.");
                    temperature=diode.Model.TemperatureKelvin; models[channel.ChannelIndex]=diode.Model;
                    voltage[channel.ChannelIndex]=run.Voltage(channel.Primitive);
                    if(voltage[channel.ChannelIndex].Length!=run.Time.Length)
                        throw new ArgumentException("Connected RGB voltage history does not cover all retained timestamps.");
                    if(run.TemperatureCelsiusByComponent.ContainsKey(channel.Primitive))
                        throw new ArgumentException("Temperature-varying RGB reconstruction requires a matching temperature history and is not supported.");
                }
            if(!temperature.HasValue) throw new ArgumentException("No connected RGB color branch available for trace.");
            TemperatureKelvin=temperature.Value;
            var rows=new List<RgbLedTraceSample>();
            for(int sample=0;sample<run.Time.Length;sample++)
            {
                double time=run.Time[sample];
                if(!double.IsFinite(time)||time<0||sample>0&&time<=run.Time[sample-1]) throw new ArgumentException("RGB retained timestamps must be finite, nonnegative and increasing.");
                var v=new double?[3]; var current=new double?[3];
                for(int channel=0;channel<3;channel++)
                {
                    if(models[channel]==null) continue;
                    double value=voltage[channel][sample]; models[channel].CheckValidity(value);
                    double amps=models[channel].Current(value,out _);
                    if(!double.IsFinite(value)||!double.IsFinite(amps)) throw new ArgumentException("Nonfinite retained RGB trace sample.");
                    v[channel]=value; current[channel]=amps;
                }
                rows.Add(new RgbLedTraceSample(time,CommonAnode,v,current));
            }
            Samples=new ReadOnlyCollection<RgbLedTraceSample>(rows);
            var summaries=new List<RgbLedTraceChannel>();
            for(int channel=0;channel<3;channel++) summaries.Add(new RgbLedTraceChannel(channel,Samples));
            Channels=new ReadOnlyCollection<RgbLedTraceChannel>(summaries);
        }
        public static RgbLedTrace Create(RgbTerminalBinding binding,TransientResult run,IList<DiodeElement> diodes,int maximumSamples=100000)
        {
            return new RgbLedTrace(binding,run,diodes,maximumSamples);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine();
            text.Append(Owner).Append(" · ").Append(Samples.Count).Append(" retained knots at ").Append(N(TemperatureKelvin)).AppendLine(" K");
            if(LastAcceptedBeforeFault) text.AppendLine("Last accepted data before a fault; failed steps are not included.");
            text.AppendLine("channel\tavailable\tmin_A\tmax_A\tmean_A\tRMS_A\telectrical_J\treverse_fraction");
            foreach(var row in Channels)
                text.Append(row.Channel).Append('\t').Append(row.AvailableSamples).Append('\t').Append(N(row.MinimumCurrentAmps)).Append('\t')
                    .Append(N(row.MaximumCurrentAmps)).Append('\t').Append(N(row.MeanCurrentAmps)).Append('\t').Append(N(row.RmsCurrentAmps)).Append('\t')
                    .Append(N(row.IntegratedElectricalJoules)).Append('\t').AppendLine(N(row.ReverseBiasFraction));
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("owner,time_s,common_anode,temperature_K,channel,forward_V,reconstructed_A,electrical_W,current_entering_common_A\n");
            foreach(var sample in Samples)
                for(int i=0;i<3;i++)
                    csv.Append(Owner.Value).Append(',').Append(N(sample.PhysicalSeconds)).Append(',').Append(CommonAnode?"true":"false").Append(',')
                        .Append(N(TemperatureKelvin)).Append(',').Append(RgbLedModel.ColorPin(i)).Append(',').Append(Cell(sample.ForwardVoltage[i])).Append(',')
                        .Append(Cell(sample.ForwardCurrent[i])).Append(',').Append(Cell(sample.ElectricalPower[i])).Append(',').AppendLine(Cell(sample.CurrentEnteringCommon));
            return csv.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
        private static string N(double? value) { return value.HasValue?N(value.Value):"unavailable"; }
        private static string Cell(double? value) { return value.HasValue?N(value.Value):""; }
    }
}
