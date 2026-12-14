using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BrushMotorSupportReview
    {
        public IReadOnlyList<DielectricDomainWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public double MaximumElectricalStepRatio { get; }
        public double MaximumMechanicalStepRatio { get; }
        public double MaximumThermalStepRatio { get; }
        public BrushMotorSupportReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual motor trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Motor?.Model??throw new ArgumentException("Actual installed motor required.");
            var rows=new List<DielectricDomainWitness>();
            double electrical=0,mechanical=0,thermal=0;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                void Add(string key,string unit,double value,double low,double high,double tolerance=1e-8)
                    => rows.Add(new DielectricDomainWitness(component+"."+key,unit,sample.Seconds,sample.HasIntervalReceipt,value,low,high,tolerance));
                double i=sample.State(run.Layout,part,BrushMotorModel.Current),w=sample.State(run.Layout,part,BrushMotorModel.Speed);
                double a=sample.State(run.Layout,part,BrushMotorModel.Angle),kelvin=sample.State(run.Layout,part,BrushMotorModel.Temperature);
                Add("current","A",i,-m.V("maximumCurrent"),m.V("maximumCurrent"));
                Add("speed","rad/s",w,-m.V("maximumSpeed"),m.V("maximumSpeed"));
                Add("angle","rad",a,-10000,10000);
                Add("spring-deflection","rad",a-m.Load.V("restAngle"),-m.Load.V("maximumDeflection"),m.Load.V("maximumDeflection"));
                Add("temperature","K",kelvin,m.V("minimumKelvin"),m.V("maximumKelvin"));
                Add("terminal-voltage","V",sample.NodeVolts[part.Node("M+")]-sample.NodeVolts[part.Node("M-")],-m.V("maximumVoltage"),m.V("maximumVoltage"));
                if(index==0) continue;
                double dt=sample.Seconds-run.Samples[index-1].Seconds;
                double midpoint=(sample.Seconds+run.Samples[index-1].Seconds)*.5;
                Add("accepted-step","s",dt,0,m.V("maximumStep"),1e-14);
                Add("shaft-source","N*m",part.Drive.At(midpoint),-m.Load.V("maximumTorque"),m.Load.V("maximumTorque"));
                Add("prescribed-ambient","K",part.Environment.At(midpoint),m.V("minimumKelvin"),m.V("maximumKelvin"));
                double currentSlope=m.Resistance(kelvin)+m.BrushSlope(i);
                electrical=Math.Max(electrical,dt*currentSlope/m.V("inductance"));
                double drag=m.MotorDragSlope(w)+m.Load.DragSlope(w);
                mechanical=Math.Max(mechanical,dt*drag/m.Inertia);
                thermal=Math.Max(thermal,dt*m.V("ambientConductance")/m.V("thermalCapacity"));
                var receipt=new BrushMotorInterval(run,component,index);
                Add("convex-spring-method-defect","J",receipt.SpringDefect,0,Math.Max(0,Math.Abs(receipt.SpringDefect)),1e-9);
            }
            Witnesses=rows.AsReadOnly();
            OutsideCount=rows.Count(p=>p.Outside);
            MaximumElectricalStepRatio=electrical;
            MaximumMechanicalStepRatio=mechanical;
            MaximumThermalStepRatio=thermal;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual educational motor support and represented scale ratios\n");
            text.AppendLine("Witnesses = "+Witnesses.Count+"; outside = "+OutsideCount);
            text.AppendLine("Max dt/(L/dVresistive_dI) = "+N(MaximumElectricalStepRatio)+"; max dt/(J/dDrag_dSpeed) = "+N(MaximumMechanicalStepRatio)+"; max dt/(Cth/Gambient) = "+N(MaximumThermalStepRatio));
            foreach(var p in Witnesses.Where(p=>p.Outside))
                text.AppendLine(p.Quantity+" at "+N(p.Seconds)+" s = "+N(p.Actual)+" "+p.Unit+" outside ["+N(p.Minimum)+", "+N(p.Maximum)+"]");
            text.AppendLine("Scale ratios are frozen local diagnostics, not convergence or numerical accuracy certificates. Reciprocal electromechanical coupling, spring stiffness, source impedance and switching can introduce other scales. A zero drag ratio is not proof of instant settling. Bounds are retained educational support, not manufacturer continuous/peak ratings, insulation, demagnetization, stall protection, brush life, thermal damage or mechanical strength qualification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,seconds,has_interval,actual,min,max,tolerance,outside\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Quantity),InstrumentationComplexSystem.Quote(p.Unit),N(p.Seconds),p.HasInterval?"true":"false",N(p.Actual),N(p.Minimum),N(p.Maximum),N(p.Tolerance),p.Outside?"true":"false"));
            return text.ToString();
        }
    }
}
