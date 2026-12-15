using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellRelaxationRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double DeliveredAmps { get; }
        public double FastActual { get; }
        public double SlowActual { get; }
        public double FastBe { get; }
        public double SlowBe { get; }
        public double FastContinuousFrozenCurrent { get; }
        public double SlowContinuousFrozenCurrent { get; }
        public double FastBeError => FastActual-FastBe;
        public double SlowBeError => SlowActual-SlowBe;
        public double FastLocalMethodDifference => FastBe-FastContinuousFrozenCurrent;
        public double SlowLocalMethodDifference => SlowBe-SlowContinuousFrozenCurrent;
        internal ElectrochemicalCellRelaxationRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent two-polarization cell required.");
            var p=new ElectrochemicalCellInterval(run,component,endpoint).Reconstructed;
            var old=run.Samples[endpoint-1];
            Seconds=run.Samples[endpoint].Seconds;
            Step=p.Step;
            DeliveredAmps=p.DeliveredAmps;
            FastActual=p.FastVolts;
            SlowActual=p.SlowVolts;
            double of=old.State(run.Layout,part,ElectrochemicalCellModel.Fast),os=old.State(run.Layout,part,ElectrochemicalCellModel.Slow);
            double rf=m.V("fastOhms"),cf=m.V("fastFarads"),rs=m.V("slowOhms"),cs=m.V("slowFarads");
            FastBe=(of+Step*DeliveredAmps/cf)/(1+Step/(rf*cf));
            SlowBe=(os+Step*DeliveredAmps/cs)/(1+Step/(rs*cs));
            FastContinuousFrozenCurrent=rf*DeliveredAmps+(of-rf*DeliveredAmps)*Math.Exp(-Step/(rf*cf));
            SlowContinuousFrozenCurrent=rs*DeliveredAmps+(os-rs*DeliveredAmps)*Math.Exp(-Step/(rs*cs));
        }
    }
    public sealed class ElectrochemicalCellRelaxationReview
    {
        public IReadOnlyList<ElectrochemicalCellRelaxationRow> Rows { get; }
        public ElectrochemicalCellRelaxationReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted cell intervals required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrochemicalCellRelaxationRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent local two-RC backward-Euler and frozen-current relaxation\n");
            text.AppendLine("Maximum actual minus algebraic BE fast / slow difference "+N(Rows.Max(p=>Math.Abs(p.FastBeError)))+" / "+N(Rows.Max(p=>Math.Abs(p.SlowBeError)))+" V");
            text.AppendLine("Maximum BE minus continuous frozen-current fast / slow difference "+N(Rows.Max(p=>Math.Abs(p.FastLocalMethodDifference)))+" / "+N(Rows.Max(p=>Math.Abs(p.SlowLocalMethodDifference)))+" V");
            text.AppendLine("Continuous comparison restarts from each actual previous state and holds that interval's accepted delivered current fixed. It is not a separately solved full circuit, a global error estimate or a measured open-circuit recovery trace. In the real coupled solve the delivered current responds to both polarization voltages and external loading. Finite external leakage remains even in a nominal recovery recipe. No Warburg transport, diffusion PDE, distributed relaxation spectrum, capacity fade or hysteresis is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,delivered_A,fast_actual_V,slow_actual_V,fast_BE_V,slow_BE_V,fast_frozen_continuous_V,slow_frozen_continuous_V,fast_BE_error_V,slow_BE_error_V,fast_local_method_difference_V,slow_local_method_difference_V\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.DeliveredAmps),N(p.FastActual),N(p.SlowActual),N(p.FastBe),N(p.SlowBe),N(p.FastContinuousFrozenCurrent),N(p.SlowContinuousFrozenCurrent),N(p.FastBeError),N(p.SlowBeError),N(p.FastLocalMethodDifference),N(p.SlowLocalMethodDifference)));
            return text.ToString();
        }
    }
}
