using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicCarrierRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double Charge { get; }
        public double OldCharge { get; }
        public double Generation { get; }
        public double Collection { get; }
        public double LinearRecombination { get; }
        public double QuadraticRecombination { get; }
        public double ExactBeCharge { get; }
        public double ChargeDifference => Charge-ExactBeCharge;
        public double Balance => Charge-OldCharge-Step*(Generation-Collection-LinearRecombination-QuadraticRecombination);
        public double CarrierEnergy { get; }
        public double Lifetime { get; }
        public double LocalCollectionFraction { get; }
        internal PhotovoltaicCarrierRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent photovoltaic carrier model required.");
            var sample=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Seconds=sample.Seconds;
            Step=sample.Seconds-old.Seconds;
            Charge=sample.State(run.Layout,part,PhotovoltaicModel.Carrier);
            OldCharge=old.State(run.Layout,part,PhotovoltaicModel.Carrier);
            double irradiance=part.Drive.At((sample.Seconds+old.Seconds)*.5);
            Generation=irradiance*m.V("activeArea")*m.V("windowTransmission")*m.V("absorptivity")*m.V("quantumYield")/m.V("photonEv");
            Collection=Charge/m.V("collectionSeconds");
            LinearRecombination=Charge/m.V("recombinationSeconds");
            QuadraticRecombination=m.V("bimolecular")*Charge*Charge;
            double a=Step*m.V("bimolecular"),b=1+Step*(1/m.V("collectionSeconds")+1/m.V("recombinationSeconds")),c=OldCharge+Step*Generation;
            ExactBeCharge=a>0?2*c/(b+Math.Sqrt(b*b+4*a*c)):c/b;
            CarrierEnergy=m.V("gapEv")*Charge;
            Lifetime=1/(1/m.V("collectionSeconds")+1/m.V("recombinationSeconds")+2*m.V("bimolecular")*Charge);
            LocalCollectionFraction=(1/m.V("collectionSeconds"))*Lifetime;
        }
    }
    public sealed class PhotovoltaicCarrierReview
    {
        public IReadOnlyList<PhotovoltaicCarrierRow> Rows { get; }
        public double IntegratedGeneration => Rows.Sum(p=>p.Step*p.Generation);
        public double IntegratedCollection => Rows.Sum(p=>p.Step*p.Collection);
        public double IntegratedRecombination => Rows.Sum(p=>p.Step*(p.LinearRecombination+p.QuadraticRecombination));
        public double ChargeChange => Rows.Last().Charge-Rows.First().OldCharge;
        public double CumulativeBalance => ChargeChange-IntegratedGeneration+IntegratedCollection+IntegratedRecombination;
        public PhotovoltaicCarrierReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained carrier window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new PhotovoltaicCarrierRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent excess-carrier population balance / positive BE root\n");
            text.AppendLine("Generated / collected / recombined charge "+N(IntegratedGeneration)+" / "+N(IntegratedCollection)+" / "+N(IntegratedRecombination)+" C");
            text.AppendLine("Excess-charge change "+N(ChargeChange)+" C; cumulative balance "+N(CumulativeBalance)+" C");
            text.AppendLine("Maximum independent positive quadratic BE-root difference "+N(Rows.Max(p=>Math.Abs(p.ChargeDifference)))+" C");
            text.AppendLine("Local carrier relaxation time range "+N(Rows.Min(p=>p.Lifetime))+" .. "+N(Rows.Max(p=>p.Lifetime))+" s");
            text.AppendLine("The rationalized positive root avoids subtracting nearly equal square roots. Carrier charge is the excess-pair inventory, not net space charge or terminal displacement charge. Linear and quadratic recombination remain separate. Local collection fraction is a differential transfer coefficient, not an automatically integrated quantum efficiency. This algebraic reconstruction does not rerun a trajectory or validate semiconductor transport, detailed balance, spectrum, noise or experimental lifetimes.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,carrier_C,old_carrier_C,generation_A,collection_A,linear_recombination_A,quadratic_recombination_A,independent_BE_C,BE_difference_C,balance_C,carrier_energy_J,local_lifetime_s,local_collection_fraction\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.Charge),N(p.OldCharge),N(p.Generation),N(p.Collection),N(p.LinearRecombination),N(p.QuadraticRecombination),N(p.ExactBeCharge),N(p.ChargeDifference),N(p.Balance),N(p.CarrierEnergy),N(p.Lifetime),N(p.LocalCollectionFraction)));
            return text.ToString();
        }
    }
}
