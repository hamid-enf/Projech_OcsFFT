using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricPinSnapshot
    {
        public string Pin { get; }
        public string Node { get; }
        public double AbsoluteVolts { get; }
        public double RelativeVolts { get; }
        public double? Current { get; }
        internal ThermoelectricPinSnapshot(string pin,string node,double absolute,double relative,double? current)
        {
            Pin=pin;
            Node=node;
            AbsoluteVolts=absolute;
            RelativeVolts=relative;
            Current=current;
        }
    }
    public sealed class ThermoelectricSnapshot
    {
        public double Seconds { get; }
        public bool Initialization { get; }
        public double HotKelvin { get; }
        public double ColdKelvin { get; }
        public double BranchAmps { get; }
        public double SeebeckVolts { get; }
        public IReadOnlyList<ThermoelectricPinSnapshot> Pins { get; }
        public ThermoelectricSnapshot(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained module endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.Thermoelectric??throw new ArgumentException("Independent reciprocal module required.");
            var point=run.Samples[endpoint];
            Seconds=point.Seconds;
            Initialization=endpoint==0;
            HotKelvin=point.State(run.Layout,part,ThermoelectricModel.Hot);
            ColdKelvin=point.State(run.Layout,part,ThermoelectricModel.Cold);
            BranchAmps=point.State(run.Layout,part,ThermoelectricModel.Current);
            SeebeckVolts=model.Emf(HotKelvin,ColdKelvin);
            double relative=point.NodeVolts[part.Node("N")];
            Pins=Array.AsReadOnly(ThermoelectricModel.Pins.Select(pin=>new ThermoelectricPinSnapshot(pin,part.Node(pin),point.NodeVolts[part.Node(pin)],point.NodeVolts[part.Node(pin)]-relative,Initialization?(double?)null:point.TerminalCurrents[component+":"+pin])).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual two-pin / two-face endpoint snapshot\n");
            text.AppendLine("Time "+N(Seconds)+" s; explicit initialization "+Initialization);
            text.AppendLine("Geometric hot/cold "+N(HotKelvin)+" / "+N(ColdKelvin)+" K; actual branch current "+N(BranchAmps)+" A; Seebeck voltage "+N(SeebeckVolts)+" V");
            foreach(var pin in Pins) text.AppendLine(pin.Pin+" -> "+pin.Node+" | absolute / N-relative "+N(pin.AbsoluteVolts)+" / "+N(pin.RelativeVolts)+" V | terminal current "+(pin.Current.HasValue?N(pin.Current.Value)+" A":"NoInitialReceipt"));
            text.AppendLine("Pin coordinates and graph node identities remain fixed when current or temperature reverses. Branch current includes magnetic history; total terminal current also contains leakage and displacement. Electrical pin names are not manufacturer polarity ratings. Thermal faces are internal lumped state coordinates and contact laws, not additional electrical nodes or clamped temperatures. Initialization has declared branch current but no accepted external terminal-current receipt.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("pin,node,absolute_V,N_relative_V,terminal_A\n");
            foreach(var p in Pins) text.AppendLine(string.Join(",",p.Pin,Q(p.Node),N(p.AbsoluteVolts),N(p.RelativeVolts),p.Current.HasValue?N(p.Current.Value):""));
            return text.ToString();
        }
    }
}
