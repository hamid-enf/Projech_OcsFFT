using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceDerivativeRow
    {
        public string Output { get; }
        public string Input { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double Difference { get; }
        public double Error => Difference-Analytic;
        public double Probe { get; }
        internal ShuntReferenceDerivativeRow(string output,string input,string unit,double analytic,double difference,double probe)
        {
            Output=output;
            Input=input;
            Unit=unit;
            Analytic=analytic;
            Difference=difference;
            Probe=probe;
        }
    }
    public sealed class ShuntReferenceDerivativeReview
    {
        public IReadOnlyList<ShuntReferenceDerivativeRow> Rows { get; }
        public ShuntReferenceLinearization Local { get; }
        public ShuntReferenceDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained shunt-reference point required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            var p=run.Samples[endpoint];
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")];
            double j=p.State(run.Layout,part,ShuntReferenceModel.Junction),t=p.State(run.Layout,part,ShuntReferenceModel.Temperature);
            Local=new ShuntReferenceLinearization(m,v,j,t);
            double dv=Probe(v,-m.V("maximumForwardVolts"),m.V("maximumReverseVolts"),1e-5);
            double dj=Probe(j,-m.V("maximumForwardVolts"),m.V("maximumReverseVolts"),1e-5);
            double dt=Probe(t,m.V("minimumKelvin"),m.V("maximumKelvin"),1e-4);
            double Lead(double volts,double junction,double kelvin) => (volts-junction)/m.LeadResistance(kelvin);
            double Heat(double volts,double junction,double kelvin)
                => (volts-junction)*Lead(volts,junction,kelvin)+junction*m.ConductiveCurrent(junction,kelvin)+volts*volts/m.V("pinLeakOhms");
            var rows=new List<ShuntReferenceDerivativeRow>();
            void Add(string output,string input,string unit,double analytic,double difference,double probe) => rows.Add(new ShuntReferenceDerivativeRow(output,input,unit,analytic,difference,probe));
            Add("lead current","terminal voltage","S",Local.LeadSiemens,(Lead(v+dv,j,t)-Lead(v-dv,j,t))/(2*dv),dv);
            Add("lead current","junction voltage","S",-Local.LeadSiemens,(Lead(v,j+dj,t)-Lead(v,j-dj,t))/(2*dj),dj);
            Add("lead current","die temperature","A/K",Local.LeadCurrentKelvinSlope,(Lead(v,j,t+dt)-Lead(v,j,t-dt))/(2*dt),dt);
            Add("conductive current","junction voltage","S",Local.JunctionSiemens,(m.ConductiveCurrent(j+dj,t)-m.ConductiveCurrent(j-dj,t))/(2*dj),dj);
            Add("conductive current","die temperature","A/K",Local.CurrentKelvinSlope,(m.ConductiveCurrent(j,t+dt)-m.ConductiveCurrent(j,t-dt))/(2*dt),dt);
            Add("heat","terminal voltage","W/V",Local.HeatVoltsSlope,(Heat(v+dv,j,t)-Heat(v-dv,j,t))/(2*dv),dv);
            Add("heat","junction voltage","W/V",Local.HeatJunctionSlope,(Heat(v,j+dj,t)-Heat(v,j-dj,t))/(2*dj),dj);
            Add("heat","die temperature","W/K",Local.HeatKelvinSlope,(Heat(v,j,t+dt)-Heat(v,j,t-dt))/(2*dt),dt);
            Add("charge","junction voltage","F",Local.JunctionFarads,(m.Charge(j+dj)-m.Charge(j-dj))/(2*dj),dj);
            Add("field energy","junction voltage","C",j*Local.JunctionFarads,(m.Energy(j+dj)-m.Energy(j-dj))/(2*dj),dj);
            Rows=rows.AsReadOnly();
        }
        private static double Probe(double value,double lower,double upper,double relative)
        {
            double margin=Math.Min(value-lower,upper-value);
            if(!double.IsFinite(value)||margin<=0) throw new ArgumentException("Interior supported point needed for centered local derivative receipt.");
            return Math.Min(margin*.2,relative*Math.Max(1,Math.Abs(value)));
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Local.Describe()+"\nAnalytic versus finite-difference derivative inventory\n");
            foreach(var row in Rows) text.AppendLine(row.Output+" / "+row.Input+" ["+row.Unit+"]: analytic "+N(row.Analytic)+", centered "+N(row.Difference)+", difference "+N(row.Error)+", probe "+N(row.Probe));
            text.AppendLine("This source-defined review evaluates local constitutive expressions only; it never launches a transient run or substitutes finite differences for physical coefficient calibration. Centered probes can cross the continuous avalanche onset or capacitance-slope join; those differences remain visible. No automatic tolerance, linear stability or frequency-domain experimental agreement is claimed.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("output,input,unit,analytic,centered_difference,error,probe\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Output,p.Input,p.Unit,N(p.Analytic),N(p.Difference),N(p.Error),N(p.Probe)));
            return text.ToString();
        }
    }
}
