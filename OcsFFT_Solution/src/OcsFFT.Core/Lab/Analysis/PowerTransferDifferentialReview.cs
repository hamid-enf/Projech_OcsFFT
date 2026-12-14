using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerTransferDifferentialReview
    {
        public string Component { get; }
        public double ActualSeconds { get; }
        public double ActualVoltage { get; }
        public double ActualKelvin { get; }
        public double ActualAmps { get; }
        public double VoltageProbe { get; }
        public double KelvinProbe { get; }
        public double AnalyticConductance { get; }
        public double AnalyticCurrentTemperatureSlope { get; }
        public double AnalyticHeatVoltageSlope { get; }
        public double AnalyticHeatTemperatureSlope { get; }
        public double FiniteConductance { get; }
        public double FiniteCurrentTemperatureSlope { get; }
        public double FiniteHeatVoltageSlope { get; }
        public double FiniteHeatTemperatureSlope { get; }
        public bool VoltageProbeCrossesKnee { get; }
        public bool TemperatureProbeCrossesKnee { get; }
        public PowerTransferDifferentialReview(PhysicalAssemblyRun run,string component,int index,double voltageProbe,double kelvinProbe)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted power transfer endpoint required.");
            if(!double.IsFinite(voltageProbe)||!double.IsFinite(kelvinProbe)||voltageProbe<=0||kelvinProbe<=0)
                throw new ArgumentException("Explicit finite positive LOCAL voltage and temperature probes required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual power-transfer construction required.");
            if(!PowerTransferDefinition.IsTransfer(model.Function)) throw new ArgumentException("Known actual transfer law required.");
            var point=new GeneralIcInterval(run,component,index);
            bool diode=model.Function==GeneralIcFunction.PiecewisePowerRectifier;
            string name=diode?"rectifier.A-K":"power.P-N";
            string positive=diode?"A":"P";
            var branch=point.Branches.Single(p=>p.Name==name);
            double v=branch.Voltage,t=point.Kelvin;
            model.RequireKelvin(t-kelvinProbe);
            model.RequireKelvin(t+kelvinProbe);
            model.RequirePin(positive,point.PinVoltages[positive]-voltageProbe,point.Supply);
            model.RequirePin(positive,point.PinVoltages[positive]+voltageProbe,point.Supply);
            PowerTransferBranches.LocalDerivatives(model,point,branch,out double g,out double dIdT);
            double Current(double volts,double kelvin)
            {
                if(diode)
                {
                    double knee=Math.Max(0,model.V("rectifierKneeVolts")+model.V("rectifierKneeAlpha")*(kelvin-model.V("referenceKelvin")));
                    double ohms=model.V("rectifierSlopeOhms")*(1+model.V("switchAlpha")*(kelvin-model.V("referenceKelvin")));
                    return volts/model.V("offOhms")+Math.Max(0,volts-knee)/ohms;
                }
                bool active=point.IntervalEnabled&&(point.DrivenWord&1)!=0;
                double r=active?model.V("powerOnOhms")*(1+model.V("switchAlpha")*(kelvin-model.V("referenceKelvin"))):model.V("offOhms");
                return volts/r;
            }
            double plusV=Current(v+voltageProbe,t),minusV=Current(v-voltageProbe,t);
            double plusT=Current(v,t+kelvinProbe),minusT=Current(v,t-kelvinProbe);
            Component=component;
            ActualSeconds=point.End;
            ActualVoltage=v;
            ActualKelvin=t;
            ActualAmps=branch.Amps;
            VoltageProbe=voltageProbe;
            KelvinProbe=kelvinProbe;
            AnalyticConductance=g;
            AnalyticCurrentTemperatureSlope=dIdT;
            AnalyticHeatVoltageSlope=branch.Amps+v*g;
            AnalyticHeatTemperatureSlope=v*dIdT;
            FiniteConductance=(plusV-minusV)/(2*voltageProbe);
            FiniteCurrentTemperatureSlope=(plusT-minusT)/(2*kelvinProbe);
            FiniteHeatVoltageSlope=((v+voltageProbe)*plusV-(v-voltageProbe)*minusV)/(2*voltageProbe);
            FiniteHeatTemperatureSlope=v*(plusT-minusT)/(2*kelvinProbe);
            if(diode)
            {
                double knee=PowerTransferDefinition.Knee(model,t);
                VoltageProbeCrossesKnee=(v-voltageProbe<knee)!=(v+voltageProbe<knee);
                TemperatureProbeCrossesKnee=(v<PowerTransferDefinition.Knee(model,t-kelvinProbe))!=(v<PowerTransferDefinition.Knee(model,t+kelvinProbe));
            }
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate LOCAL constitutive derivative check / "+Component+"\n");
            text.AppendLine("Actual accepted bias = "+N(ActualVoltage)+" V / "+N(ActualAmps)+" A / "+N(ActualKelvin)+" K at "+N(ActualSeconds)+" s");
            text.AppendLine("Explicit central probes = ±"+N(VoltageProbe)+" V / ±"+N(KelvinProbe)+" K; voltage / temperature probe crosses knee = "+VoltageProbeCrossesKnee+" / "+TemperatureProbeCrossesKnee);
            text.AppendLine("dI/dV analytic / finite = "+N(AnalyticConductance)+" / "+N(FiniteConductance)+" A/V");
            text.AppendLine("dI/dT analytic / finite = "+N(AnalyticCurrentTemperatureSlope)+" / "+N(FiniteCurrentTemperatureSlope)+" A/K");
            text.AppendLine("dP/dV analytic / finite = "+N(AnalyticHeatVoltageSlope)+" / "+N(FiniteHeatVoltageSlope)+" W/V");
            text.AppendLine("dP/dT analytic / finite = "+N(AnalyticHeatTemperatureSlope)+" / "+N(FiniteHeatTemperatureSlope)+" W/K");
            text.AppendLine("For a forward rectifier, secant I/V is NOT differential dI/dV. Heat derivative is I+V*dI/dV, not blindly 2*I. Probes crossing the piecewise knee are secant averages, not a unique local derivative; exact-knee analytic response is refused. These are retained-model consistency checks, not manufacturer calibration or new MAIN trajectories.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,actual_s,quantity,unit,analytic,finite_probe,difference\n");
            void Row(string name,string unit,double analytic,double finite)
                => text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(ActualSeconds),name,unit,N(analytic),N(finite),N(finite-analytic)));
            Row("dI_dV","A/V",AnalyticConductance,FiniteConductance);
            Row("dI_dT","A/K",AnalyticCurrentTemperatureSlope,FiniteCurrentTemperatureSlope);
            Row("dP_dV","W/V",AnalyticHeatVoltageSlope,FiniteHeatVoltageSlope);
            Row("dP_dT","W/K",AnalyticHeatTemperatureSlope,FiniteHeatTemperatureSlope);
            return text.ToString();
        }
    }
}
