using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpNetworkRow
    {
        public string Component { get; }
        public string Topic { get; }
        public string Detail { get; }
        internal PumpNetworkRow(string component,string topic,string detail)
        {
            Component=component;
            Topic=topic;
            Detail=detail;
        }
    }
    public sealed class ChargePumpNetworkReview
    {
        public IReadOnlyList<PumpNetworkRow> Rows { get; }
        public int PumpCount { get; }
        public int SourceCount { get; }
        public ChargePumpNetworkReview(PhysicalAssemblyDocument graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            var pumps=graph.Components.Where(p=>p.Analog?.ChargePump!=null).ToArray();
            if(pumps.Length==0) throw new ArgumentException("Actual independent pump network required.");
            var rows=new List<PumpNetworkRow>();
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            void Add(string component,string topic,string detail) => rows.Add(new PumpNetworkRow(component,topic,detail));
            PumpCount=pumps.Length;
            SourceCount=graph.Components.Count(p=>p.Primitive==AssemblyPrimitive.VoltageDriver);
            foreach(var pump in pumps)
            {
                var model=pump.Analog.ChargePump;
                var package=pump.Analog.Package;
                Add(pump.Id,"Independent identity",model.Id+" / "+model.Mode+" / "+ChargePumpModel.Law+"; educational and not a commercial PN/module.");
                Add(pump.Id,"Actual local supply",pump.Node("VDD")+" minus "+pump.Node("VSS")+". A floating VSS is not silently grounded; all law thresholds and pin support are relative to this actual return.");
                Add(pump.Id,"Autonomous timing",N(model.V("frequency"))+" Hz; charge fraction "+N(model.V("chargeFraction"))+"; each explicit gap "+N(model.V("gapSeconds"))+" s; startup delay "+N(model.V("startupSeconds"))+" s. No hidden external clock source.");
                Add(pump.Id,"Protection boundary","Actual sampled UVLO/EN and thermal shutdown/restart exist. Current magnitude support "+N(model.V("maximumPinAmps"))+" A does NOT imply current limiting or damage/safety modeling.");
                Add(pump.Id,"Internal versus external storage","Internal nonsupply pin C = "+N(model.V("pinFarads"))+" F each. External flying/input/output fields remain separate connected graph components with their own actual initial states/ESR.");
                Add(pump.Id,"Actual thermal state","Initial junction "+N(model.V("initialKelvin"))+" K; Cthermal "+N(model.V("thermalCapacity"))+" J/K; ambient conductance "+N(model.V("ambientConductance"))+" W/K; prescribed ambient initial "+N(pump.Environment.Before)+" K.");
                foreach(var path in model.Paths)
                    Add(pump.Id,"Internal path "+path.Id,path.From+" -> "+path.To+"; active during "+(path.ChargePath?"Charge":"Transfer")+"; reference on/off "+N(model.V("onOhms"))+" / "+N(model.V("offOhms"))+" ohm. Bilateral finite path, not a diode/body-diode surrogate.");
                foreach(string pin in ChargePumpModel.Pins)
                {
                    string node=pump.Node(pin);
                    var attached=graph.Components.SelectMany(p=>p.PinIds.Where(id=>p.Node(id)==node).Select(id=>p.Id+":"+id)).ToArray();
                    Add(pump.Id,"Actual "+pin+" incidence","Node "+node+" | "+string.Join("; ",attached)+". Incidence does not by itself prove conductive return in every phase.");
                }
                var flying=graph.Components.Where(p=>p.Primitive==AssemblyPrimitive.Capacitor&&
                    ((p.Node("P")==pump.Node("CP")&&p.Node("N")==pump.Node("CN"))||(p.Node("N")==pump.Node("CP")&&p.Node("P")==pump.Node("CN")))).ToArray();
                Add(pump.Id,"Direct flying field incidence",flying.Length==0?
                    "No primitive field directly spans CP/CN. This is normal with an explicit series ESR; select actual field/ESR identities for the strict charge-transfer review. No absent capacitor is invented.":
                    string.Join("; ",flying.Select(p=>p.Id))+" directly spans CP/CN; additional series/external fields are not guessed.");
                Add(pump.Id,"Independent fixed package",package.Id+" | "+N(package.Length)+" x "+N(package.Width)+" x "+N(package.Height)+" m | "+package.BodyMaterial+" | "+package.LeadMaterial+" | "+package.Evidence.Reference);
                Add(pump.Id,"Geometry is not electrical calibration","No body/lead dimension determines on resistance, pin capacitance, oscillator frequency, thermal capacity or field tolerance. Explanatory die paths and educational lead order are not manufacturer CAD or numbered commercial pinout.");
            }
            foreach(var source in graph.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver))
                Add(source.Id,"Actual finite energy source",source.Node("P")+" -> "+source.Node("N")+"; Rinternal "+N(source.SeriesOhms)+" ohm. Mathematical absorption can occur; a real supply sink capability is not established.");
            foreach(var group in graph.Components.Where(p=>p.Primitive==AssemblyPrimitive.Capacitor))
            {
                double initial=graph.Nodes.Single(n=>n.Id==group.Node("P")).InitialVolts-graph.Nodes.Single(n=>n.Id==group.Node("N")).InitialVolts;
                Add(group.Id,"Actual independent initial field",N(group.Value.Typ)+" F | "+group.Node("P")+" minus "+group.Node("N")+" = "+N(initial)+" V | "+N(.5*group.Value.Typ*initial*initial)+" J. Explicit assumed field, not a solved periodic condition.");
            }
            Add("network","Manufacturer qualification","Unknown: no original manufacturer revision/date/page/table/conditions, min/typ/max, lifecycle, commercial CAD or executable vendor adapter identity was verified by constructing this educational network.");
            Add("network","Completion boundary","Autonomous inverting/doubling pumps are independent from linear and inductive switching families. This actual graph does not imply all regulator/general IC families, offline AC/DC, mains isolation, creepage or real hardware power-stage safety are implemented or qualified.");
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual autonomous pump network / separate IC and external field construction\n");
            text.AppendLine(PumpCount+" independently modeled pumps; "+SourceCount+" actual finite voltage sources");
            foreach(var row in Rows) text.AppendLine(row.Component+" | "+row.Topic+" | "+row.Detail);
            text.AppendLine("Construction declarations do not count as executed operating evidence. Accepted source currents, all-node KCL and component work/thermal receipts are required to reason about actual energy sharing. Nominal cascade multiplication is never forced into an output source.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,topic,detail\n");
            foreach(var row in Rows)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(row.Component),InstrumentationComplexSystem.Quote(row.Topic),InstrumentationComplexSystem.Quote(row.Detail)));
            return text.ToString();
        }
    }
}
