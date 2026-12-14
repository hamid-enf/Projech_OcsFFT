using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorTimeScaleWitness
    {
        public double Seconds { get; }
        public double AcceptedStep { get; }
        public double ElectricalSeconds { get; }
        public double? DragSeconds { get; }
        public double? SpringRadiansPerSecond { get; }
        public double? SpringDampingRatio { get; }
        public double ReciprocalCouplingRadiansPerSecond { get; }
        public double? ThermalSeconds { get; }
        public double? FixedCurrentThermalGrowthPerSecond { get; }
        public double MaximumDiagonalRatio { get; }
        internal MotorTimeScaleWitness(BrushMotorModel model,BrushMotorInterval point,double externalOhms)
        {
            Seconds=point.End;
            AcceptedStep=point.Step;
            double inductance=model.V("inductance"),inertia=model.Inertia;
            double resistance=model.Resistance(point.Kelvin)+model.BrushSlope(point.Amps)+externalOhms;
            double drag=model.MotorDragSlope(point.Speed)+model.Load.DragSlope(point.Speed);
            double spring=model.Load.TangentStiffness(point.Angle);
            double capacity=model.V("thermalCapacity"),conductance=model.V("ambientConductance");
            ElectricalSeconds=inductance/resistance;
            if(drag>0) DragSeconds=inertia/drag;
            if(spring>0)
            {
                SpringRadiansPerSecond=Math.Sqrt(spring/inertia);
                SpringDampingRatio=drag/(2*Math.Sqrt(spring*inertia));
            }
            ReciprocalCouplingRadiansPerSecond=model.V("constant")/Math.Sqrt(inductance*inertia);
            if(conductance>0) ThermalSeconds=capacity/conductance;
            FixedCurrentThermalGrowthPerSecond=(model.ResistanceSlope*point.Amps*point.Amps-conductance)/capacity;
            MaximumDiagonalRatio=Math.Max(point.Step/ElectricalSeconds,Math.Max(DragSeconds.HasValue?point.Step/DragSeconds.Value:0,ThermalSeconds.HasValue?point.Step/ThermalSeconds.Value:0));
        }
    }
    public sealed class BrushMotorTimeScales
    {
        public IReadOnlyList<MotorTimeScaleWitness> Points { get; }
        public double ExplicitExternalOhms { get; }
        public double MaximumElectricalRatio { get; }
        public double MaximumSpringPhase { get; }
        public double MaximumReciprocalPhase { get; }
        public double MaximumDiagonalRatio { get; }
        public BrushMotorTimeScales(PhysicalAssemblyRun run,string component,double explicitExternalOhms)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(explicitExternalOhms)||explicitExternalOhms<0||explicitExternalOhms>1e9)
                throw new ArgumentException("Actual trajectory and explicit nonnegative hypothetical differential termination required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Motor?.Model??throw new ArgumentException("Actual retained motor required.");
            var rows=new List<MotorTimeScaleWitness>();
            for(int index=1;index<run.Samples.Count;index++)
                rows.Add(new MotorTimeScaleWitness(m,new BrushMotorInterval(run,component,index),explicitExternalOhms));
            Points=rows.AsReadOnly();
            ExplicitExternalOhms=explicitExternalOhms;
            MaximumElectricalRatio=rows.Max(p=>p.AcceptedStep/p.ElectricalSeconds);
            MaximumSpringPhase=rows.Max(p=>p.AcceptedStep*(p.SpringRadiansPerSecond??0));
            MaximumReciprocalPhase=rows.Max(p=>p.AcceptedStep*p.ReciprocalCouplingRadiansPerSecond);
            MaximumDiagonalRatio=rows.Max(p=>p.MaximumDiagonalRatio);
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"No finite decaying time scale";
            var text=new StringBuilder("Actual motor endpoint coefficient scales with EXPLICIT hypothetical termination\n");
            text.AppendLine("External differential resistance = "+N(ExplicitExternalOhms)+" ohm; not inferred from bridge duty or nominal supply");
            text.AppendLine("Maximum dt/tauElectrical "+N(MaximumElectricalRatio)+"; dt*omegaSpring "+N(MaximumSpringPhase)+" rad; dt*omegaReciprocal "+N(MaximumReciprocalPhase)+" rad; maximum separate diagonal ratio "+N(MaximumDiagonalRatio));
            foreach(var p in Points)
                text.AppendLine(N(p.Seconds)+" s | tauE "+N(p.ElectricalSeconds)+" s | tauDrag "+N(p.DragSeconds)+" s | spring "+N(p.SpringRadiansPerSecond)+" rad/s | drag-only spring damping "+N(p.SpringDampingRatio)+" | tauThermal "+N(p.ThermalSeconds)+" s | fixed-current thermal growth "+N(p.FixedCurrentThermalGrowthPerSecond)+" 1/s");
            text.AppendLine("Electrical scale uses L/(R(T)+brush tangent+explicit external resistance). Mechanical drag scale is J/(motor+load drag tangent). Spring natural rate and drag-only damping ignore feedback through current. Reciprocal rate K/sqrt(L*J) is a coupling scale, not a closed-system pole. Thermal time scale C/G excludes incremental electrical feedback. Fixed-current thermal growth holds current artificially fixed and is NOT an electrothermal stability verdict. Zero conductance/drag leaves unavailable finite decay time, not a zero-second response. No single diagonal ratio proves step sufficiency; coupled eigenmodes, switching edges, stop corners and controller paths remain separate. This report neither adapts nor executes the MAIN time grid.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("seconds,accepted_step_s,electrical_tau_s,drag_tau_s,spring_rad_s,drag_only_spring_damping,reciprocal_rad_s,thermal_tau_s,fixed_current_thermal_growth_1_s,max_diagonal_ratio\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Seconds),N(p.AcceptedStep),N(p.ElectricalSeconds),N(p.DragSeconds),N(p.SpringRadiansPerSecond),N(p.SpringDampingRatio),N(p.ReciprocalCouplingRadiansPerSecond),N(p.ThermalSeconds),N(p.FixedCurrentThermalGrowthPerSecond),N(p.MaximumDiagonalRatio)));
            return text.ToString();
        }
    }
}
