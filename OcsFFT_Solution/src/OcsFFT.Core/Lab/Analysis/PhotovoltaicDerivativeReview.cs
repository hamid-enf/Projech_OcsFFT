using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicDerivativeRow
    {
        public string Quantity { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double Centered { get; }
        public double Probe { get; }
        public double Error => Centered-Analytic;
        internal PhotovoltaicDerivativeRow(string quantity,string unit,double analytic,double centered,double probe)
        {
            Quantity=quantity;
            Unit=unit;
            Analytic=analytic;
            Centered=centered;
            Probe=probe;
        }
    }
    public sealed class PhotovoltaicDerivativeReview
    {
        public IReadOnlyList<PhotovoltaicDerivativeRow> Rows { get; }
        public PhotovoltaicDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual interior retained photovoltaic point required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent photovoltaic junction required.");
            var p=run.Samples[endpoint];
            double j=p.State(run.Layout,part,PhotovoltaicModel.Junction),q=p.State(run.Layout,part,PhotovoltaicModel.Carrier),t=p.State(run.Layout,part,PhotovoltaicModel.Temperature);
            var local=new PhotovoltaicLinearization(m,j,q,t);
            double vMargin=Math.Min(j+m.V("maximumForwardVolts"),m.V("maximumReverseVolts")-j);
            double qMargin=Math.Min(q,m.V("maximumCarrierCoulombs")-q);
            if(vMargin<=0||qMargin<=0) throw new ArgumentException("Centered differential receipts require interior junction and positive carrier states; no boundary clipping.");
            double dj=Math.Min(vMargin*.2,Math.Max(1e-7,Math.Abs(j)*1e-5));
            double dq=Math.Min(qMargin*.2,Math.Max(1e-18,q*1e-4));
            var rows=new List<PhotovoltaicDerivativeRow>();
            rows.Add(new PhotovoltaicDerivativeRow("dark current / junction voltage","S",local.DarkSiemens,(m.ConductiveCurrent(j+dj,t)-m.ConductiveCurrent(j-dj,t))/(2*dj),dj));
            rows.Add(new PhotovoltaicDerivativeRow("depletion charge / junction voltage","F",local.DepletionFarads,(m.Charge(j+dj)-m.Charge(j-dj))/(2*dj),dj));
            rows.Add(new PhotovoltaicDerivativeRow("depletion energy / junction voltage","C",j*local.DepletionFarads,(m.Energy(j+dj)-m.Energy(j-dj))/(2*dj),dj));
            rows.Add(new PhotovoltaicDerivativeRow("collected current / excess charge","1/s",1/m.V("collectionSeconds"),(m.CollectedAmps(q+dq)-m.CollectedAmps(q-dq))/(2*dq),dq));
            rows.Add(new PhotovoltaicDerivativeRow("recombination current / excess charge","1/s",1/m.V("recombinationSeconds")+2*m.V("bimolecular")*q,(m.RecombinedAmps(q+dq)-m.RecombinedAmps(q-dq))/(2*dq),dq));
            rows.Add(new PhotovoltaicDerivativeRow("carrier energy / excess charge","V",m.V("gapEv"),(m.CarrierEnergy(q+dq)-m.CarrierEnergy(q-dq))/(2*dq),dq));
            double light=part.Drive.At(p.Seconds),margin=Math.Min(light,m.V("maximumIrradiance")-light);
            if(margin>0)
            {
                double di=Math.Min(margin*.2,Math.Max(1e-6,light*1e-5));
                rows.Add(new PhotovoltaicDerivativeRow("generation / incident irradiance","A per W/m2",local.GenerationPerIrradiance,(m.GenerationAmps(light+di)-m.GenerationAmps(light-di))/(2*di),di));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual-point analytic versus centered photovoltaic derivatives\n");
            foreach(var p in Rows) text.AppendLine(p.Quantity+" ["+p.Unit+"]: analytic "+N(p.Analytic)+", centered "+N(p.Centered)+", difference "+N(p.Error)+", probe "+N(p.Probe));
            text.AppendLine("Probes remain inside explicit support; zero-light generation derivative is omitted rather than extrapolated to negative irradiance. No transient solver is invoked. The avalanche onset and zero-bias capacitance join can affect centered truncation error. Shared coefficient agreement cannot establish semiconductor calibration, full coupled electrothermal Jacobian, nonlinear stability or frequency-domain experimental bandwidth.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string v) => "\""+v.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("quantity,unit,analytic,centered,error,probe\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",Q(p.Quantity),Q(p.Unit),N(p.Analytic),N(p.Centered),N(p.Error),N(p.Probe)));
            return text.ToString();
        }
    }
}
