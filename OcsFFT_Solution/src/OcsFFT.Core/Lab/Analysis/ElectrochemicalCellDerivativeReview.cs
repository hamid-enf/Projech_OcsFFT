using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellDerivativeRow
    {
        public string Output { get; }
        public string Input { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double Centered { get; }
        public double Error => Centered-Analytic;
        public double Probe { get; }
        internal ElectrochemicalCellDerivativeRow(string output,string input,string unit,double analytic,double centered,double probe)
        {
            Output=output;
            Input=input;
            Unit=unit;
            Analytic=analytic;
            Centered=centered;
            Probe=probe;
        }
    }
    public sealed class ElectrochemicalCellDerivativeReview
    {
        public IReadOnlyList<ElectrochemicalCellDerivativeRow> Rows { get; }
        public ElectrochemicalCellDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual supported retained cell point required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=new ElectrochemicalCellSnapshotReview(run,component,endpoint);
            double s=p.Fraction,t=p.Kelvin,v=p.Volts,f=p.Fast,z=p.Slow;
            double ds=Probe(s,m.V("minimumFraction"),m.V("maximumFraction"),1e-5);
            double dt=Probe(t,m.V("minimumKelvin"),m.V("maximumKelvin"),.001);
            double dv=Probe(v,-m.V("maximumVolts"),m.V("maximumVolts"),1e-5);
            double df=Probe(f,-m.V("maximumPolarization"),m.V("maximumPolarization"),1e-5);
            double dz=Probe(z,-m.V("maximumPolarization"),m.V("maximumPolarization"),1e-5);
            double r=m.SeriesResistance(t),i=m.DeliveredAmps(v,s,f,z,t);
            var rows=new List<ElectrochemicalCellDerivativeRow>();
            void Add(string output,string input,string unit,double analytic,double centered,double probe) => rows.Add(new ElectrochemicalCellDerivativeRow(output,input,unit,analytic,centered,probe));
            Add("OCV","fraction","V",m.OpenCircuitSlope(s),(m.OpenCircuitVolts(s+ds)-m.OpenCircuitVolts(s-ds))/(2*ds),ds);
            Add("chemical energy","fraction","J",m.V("capacityCoulombs")*m.OpenCircuitVolts(s),(m.ChemicalEnergy(s+ds)-m.ChemicalEnergy(s-ds))/(2*ds),ds);
            Add("delivered current","terminal voltage","S",-1/r,(m.DeliveredAmps(v+dv,s,f,z,t)-m.DeliveredAmps(v-dv,s,f,z,t))/(2*dv),dv);
            Add("delivered current","fraction","A",m.OpenCircuitSlope(s)/r,(m.DeliveredAmps(v,s+ds,f,z,t)-m.DeliveredAmps(v,s-ds,f,z,t))/(2*ds),ds);
            Add("delivered current","fast polarization","S",-1/r,(m.DeliveredAmps(v,s,f+df,z,t)-m.DeliveredAmps(v,s,f-df,z,t))/(2*df),df);
            Add("delivered current","slow polarization","S",-1/r,(m.DeliveredAmps(v,s,f,z+dz,t)-m.DeliveredAmps(v,s,f,z-dz,t))/(2*dz),dz);
            Add("delivered current","temperature","A/K",-i*m.V("seriesOhms")*m.V("seriesAlpha")/r,(m.DeliveredAmps(v,s,f,z,t+dt)-m.DeliveredAmps(v,s,f,z,t-dt))/(2*dt),dt);
            Rows=rows.AsReadOnly();
        }
        private static double Probe(double value,double lower,double upper,double selected)
        {
            double margin=Math.Min(value-lower,upper-value);
            if(margin<=0) throw new ArgumentException("Interior supported coordinate required for centered cell derivative receipt.");
            return Math.Min(selected,margin*.2);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual-point cell analytic versus centered local derivatives\n");
            foreach(var p in Rows) text.AppendLine(p.Output+" / "+p.Input+" ["+p.Unit+"]: analytic "+N(p.Analytic)+", centered "+N(p.Centered)+", difference "+N(p.Error)+", probe "+N(p.Probe));
            text.AppendLine("Every centered probe stays inside declared charge, polarization, voltage and thermal support. No transient solver is launched or external circuit re-solved. Local derivatives are not total loaded network sensitivity, measured impedance, thermal stability or chemistry validation. Current sign remains delivered-positive, opposite the conductive component of terminal-entering current.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("output,input,unit,analytic,centered,error,probe\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Output,p.Input,p.Unit,N(p.Analytic),N(p.Centered),N(p.Error),N(p.Probe)));
            return text.ToString();
        }
    }
}
