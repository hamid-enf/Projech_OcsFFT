using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class RgbChannelObservation
    {
        public string Channel { get; }
        public double? JunctionTerminalVolts { get; }
        public double? ForwardCurrentAmps { get; }
        public double? ElectricalPowerWatts { get; }
        public double DisplayLevel { get; }
        public bool ReverseBiased { get; }
        public bool AboveDisplayReference { get; }
        internal RgbChannelObservation(int channel,double? voltage,double? current)
        {
            Channel=RgbLedModel.ColorPin(channel);
            if(voltage.HasValue!=current.HasValue) throw new ArgumentException("RGB voltage/current availability must agree.");
            if(voltage.HasValue&&(!double.IsFinite(voltage.Value)||!double.IsFinite(current.Value)||!double.IsFinite(voltage.Value*current.Value)))
                throw new ArgumentException("Nonfinite RGB channel observation.");
            JunctionTerminalVolts=voltage; ForwardCurrentAmps=current;
            if(voltage.HasValue)
            {
                ElectricalPowerWatts=voltage.Value*current.Value;
                ReverseBiased=voltage.Value<0;
                AboveDisplayReference=current.Value>.02;
                DisplayLevel=Math.Clamp(Math.Max(0,current.Value)/.02,0,1);
            }
        }
    }
    /// <summary>Simulated electrical state, not a colorimetric or photometric
    /// model. Missing branches remain unavailable rather than becoming zero.</summary>
    public sealed class RgbLedObservation
    {
        public ComponentInstanceId Owner { get; }
        public bool CommonAnode { get; }
        public double? PhysicalSeconds { get; }
        public IReadOnlyList<RgbChannelObservation> Channels { get; }
        public double? CurrentEnteringCommonAmps { get; }
        public double? TotalElectricalPowerWatts { get; }
        private RgbLedObservation(ComponentInstanceId owner,RgbLedModel model,double? time,double?[] voltage,double?[] current)
        {
            if(owner.IsEmpty||model==null||voltage.Length!=3||current.Length!=3)
                throw new ArgumentException("RGB observation needs an owner, topology and three channel slots.");
            if(time.HasValue&&(!double.IsFinite(time.Value)||time.Value<0)) throw new ArgumentException("Invalid accepted RGB time.");
            Owner=owner; CommonAnode=model.CommonAnode; PhysicalSeconds=time;
            var channels=new List<RgbChannelObservation>(); bool complete=true;
            double common=0,power=0;
            for(int i=0;i<3;i++)
            {
                var row=new RgbChannelObservation(i,voltage[i],current[i]); channels.Add(row);
                if(row.ForwardCurrentAmps.HasValue)
                {
                    common+=(model.CommonAnode?1:-1)*row.ForwardCurrentAmps.Value;
                    power+=row.ElectricalPowerWatts.Value;
                }
                else complete=false;
            }
            if(complete)
            {
                if(!double.IsFinite(common)||!double.IsFinite(power)) throw new InvalidOperationException("RGB aggregate observation overflow.");
                CurrentEnteringCommonAmps=common; TotalElectricalPowerWatts=power;
            }
            Channels=new ReadOnlyCollection<RgbChannelObservation>(channels);
        }
        public static RgbLedObservation FromTransient(ComponentInstanceId owner,PartValue value,TransientResult run)
        {
            if(value?.Junction?.Rgb==null||run?.Time==null||run.Time.Length==0||run.BranchStates==null)
                throw new ArgumentException("RGB endpoint needs configured channel models and accepted samples.");
            double time=run.Time[run.Time.Length-1];
            var voltage=new double?[3]; var current=new double?[3]; var seen=new bool[3];
            foreach(var branch in run.BranchStates)
                for(int i=0;i<3;i++) if(branch.Owner==RgbLedModel.Branch(owner,i))
                {
                    if(seen[i]||!branch.IsDiode||!branch.IsCurrentDetermined||branch.PhysicalSeconds!=time)
                        throw new ArgumentException("RGB branch inventory is duplicated, stale or not an accepted diode state.");
                    seen[i]=true; voltage[i]=branch.VoltageAminusB; current[i]=branch.CurrentAtoBAmps;
                }
            return new RgbLedObservation(owner,value.Junction.Rgb,time,voltage,current);
        }
        public static RgbLedObservation AtOperatingPoint(ComponentInstanceId owner,PartValue value,OperatingPointResult point,IList<DiodeElement> diodes)
        {
            if(value?.Junction?.Rgb==null||point?.Ok!=true||diodes==null)
                throw new ArgumentException("RGB DC observation needs a successful common operating point.");
            var voltage=new double?[3]; var current=new double?[3];
            foreach(var diode in diodes)
                for(int i=0;i<3;i++) if(diode.Owner==RgbLedModel.Branch(owner,i))
                {
                    if(voltage[i].HasValue) throw new ArgumentException("Duplicate RGB DC branch.");
                    double v=diode.VoltageAcross(point.X,point.System);
                    diode.Model.CheckValidity(v);
                    voltage[i]=v; current[i]=diode.Model.Current(v,out _);
                }
            return new RgbLedObservation(owner,value.Junction.Rgb,null,voltage,current);
        }
        public string Describe()
        {
            var text=new StringBuilder(Owner+" RGB · "+(CommonAnode?"common anode":"common cathode"));
            if(PhysicalSeconds.HasValue) text.Append(" · accepted t=").Append(N(PhysicalSeconds.Value)).Append(" s");
            else text.Append(" · solved DC point");
            foreach(var row in Channels)
            {
                text.AppendLine(); text.Append(row.Channel).Append(": ");
                if(!row.ForwardCurrentAmps.HasValue) { text.Append("unavailable / no compiled connected branch"); continue; }
                text.Append(N(row.JunctionTerminalVolts.Value)).Append(" V · ").Append(N(row.ForwardCurrentAmps.Value)).Append(" A · ").Append(N(row.ElectricalPowerWatts.Value)).Append(" electrical W");
                if(row.ReverseBiased) text.Append(" · reverse biased; no breakdown/damage model");
                if(row.AboveDisplayReference) text.Append(" · above 20 mA display reference, NOT a rating");
            }
            text.AppendLine(); text.Append("Current entering common=").Append(CurrentEnteringCommonAmps.HasValue?N(CurrentEnteringCommonAmps.Value):"unavailable").Append(" A");
            text.AppendLine(" · Display is independent channel-current mapping; not luminous flux, spectrum, chromaticity, optical power, junction heat or manufacturer calibration.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("owner,physical_s,common_anode,channel,forward_V,accepted_forward_A,electrical_W,current_entering_color_A,current_entering_common_A,total_electrical_W,reverse_bias,above_display_reference\n");
            foreach(var row in Channels)
            {
                csv.Append(Owner.Value).Append(',').Append(Cell(PhysicalSeconds)).Append(',').Append(CommonAnode?"true":"false").Append(',').Append(row.Channel).Append(',');
                csv.Append(Cell(row.JunctionTerminalVolts)).Append(',').Append(Cell(row.ForwardCurrentAmps)).Append(',').Append(Cell(row.ElectricalPowerWatts)).Append(',');
                double? enteringColor=row.ForwardCurrentAmps.HasValue?(CommonAnode?-1:1)*row.ForwardCurrentAmps.Value:(double?)null;
                csv.Append(Cell(enteringColor)).Append(',').Append(Cell(CurrentEnteringCommonAmps)).Append(',').Append(Cell(TotalElectricalPowerWatts)).Append(',');
                csv.Append(row.ReverseBiased?"true":"false").Append(',').AppendLine(row.AboveDisplayReference?"true":"false");
            }
            return csv.ToString();
        }
        private static string Cell(double? value) { return value.HasValue?value.Value.ToString("G17",CultureInfo.InvariantCulture):""; }
        private static string N(double x) { return x.ToString("G7",CultureInfo.InvariantCulture); }
    }
}
