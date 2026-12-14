using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorRegenerationBin
    {
        public bool MotorTerminalExporting { get; }
        public bool SourceTerminalAbsorbing { get; }
        public double Seconds { get; internal set; }
        public double MotorSignedInputWork { get; internal set; }
        public double SourceSignedInputWork { get; internal set; }
        internal MotorRegenerationBin(bool motor,bool source)
        {
            MotorTerminalExporting=motor;
            SourceTerminalAbsorbing=source;
        }
    }
    public sealed class MotorQuadrantWitness
    {
        public string Name { get; }
        public double Seconds { get; internal set; }
        public double SignedConversionWork { get; internal set; }
        internal MotorQuadrantWitness(string name) {Name=name;}
    }
    public sealed class MotorRegenerationReview
    {
        public string Motor { get; }
        public string Source { get; }
        public double Start { get; }
        public double End { get; }
        public double MotorAbsorbedWork { get; }
        public double MotorReturnedWork { get; }
        public double SourceTerminalAbsorbedWork { get; }
        public double SourceTerminalExportedWork { get; }
        public double SourceEmfAbsorbedWork { get; }
        public double SourceEmfExportedWork { get; }
        public double SourceResistanceHeat { get; }
        public double MaximumSourceLawResidual { get; }
        public double SourceClosure => SourceEmfExportedWork-SourceEmfAbsorbedWork+SourceTerminalAbsorbedWork-SourceTerminalExportedWork-SourceResistanceHeat;
        public double InitialMechanicalEnergy { get; }
        public double FinalMechanicalEnergy { get; }
        public double InitialMagneticEnergy { get; }
        public double FinalMagneticEnergy { get; }
        public IReadOnlyList<MotorRegenerationBin> SimultaneousExposure { get; }
        public IReadOnlyList<MotorQuadrantWitness> Quadrants { get; }
        public MotorRegenerationReview(PhysicalAssemblyRun run,string motorId,string sourceId,int first,int last)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count) throw new ArgumentException("Actual retained motor/source work window required.");
            var motor=run.Document.Components.Single(p=>p.Id==motorId);
            var source=run.Document.Components.Single(p=>p.Id==sourceId);
            var model=motor.Analog?.Motor?.Model??throw new ArgumentException("Actual retained motor required.");
            if(source.Primitive!=AssemblyPrimitive.VoltageDriver) throw new ArgumentException("Actual finite Thevenin source required; no ideal sink is inferred.");
            Motor=motorId;
            Source=sourceId;
            Start=run.Samples[first].Seconds;
            End=run.Samples[last].Seconds;
            var bins=new[] {new MotorRegenerationBin(false,false),new MotorRegenerationBin(false,true),new MotorRegenerationBin(true,false),new MotorRegenerationBin(true,true)};
            var quadrants=new[] {
                new MotorQuadrantWitness("positive-speed-positive-torque"),
                new MotorQuadrantWitness("positive-speed-negative-torque"),
                new MotorQuadrantWitness("negative-speed-negative-torque"),
                new MotorQuadrantWitness("negative-speed-positive-torque"),
                new MotorQuadrantWitness("zero-speed-or-zero-torque")
            };
            double motorIn=0,motorOut=0,sourceIn=0,sourceOut=0,emfIn=0,emfOut=0,heat=0,residual=0;
            for(int index=first+1;index<=last;index++)
            {
                var sample=run.Samples[index];
                double dt=sample.Seconds-run.Samples[index-1].Seconds;
                double vm=sample.NodeVolts[motor.Node("M+")]-sample.NodeVolts[motor.Node("M-")];
                double im=sample.TerminalCurrents[motorId+":M+"];
                double vs=sample.NodeVolts[source.Node("P")]-sample.NodeVolts[source.Node("N")];
                double into=sample.TerminalCurrents[sourceId+":P"];
                double emf=source.Drive.At((sample.Seconds+run.Samples[index-1].Seconds)*.5);
                double motorPower=vm*im,sourceInput=vs*into,emfInput=emf*into;
                motorIn+=dt*Math.Max(0,motorPower);
                motorOut+=dt*Math.Max(0,-motorPower);
                sourceIn+=dt*Math.Max(0,sourceInput);
                sourceOut+=dt*Math.Max(0,-sourceInput);
                emfIn+=dt*Math.Max(0,emfInput);
                emfOut+=dt*Math.Max(0,-emfInput);
                heat+=dt*source.SeriesOhms*into*into;
                residual=Math.Max(residual,Math.Abs(vs-emf-source.SeriesOhms*into));
                int bin=(motorPower<0?2:0)+(sourceInput>0?1:0);
                bins[bin].Seconds+=dt;
                bins[bin].MotorSignedInputWork+=dt*motorPower;
                bins[bin].SourceSignedInputWork+=dt*sourceInput;
                double speed=sample.State(run.Layout,motor,BrushMotorModel.Speed),torque=model.V("constant")*im;
                int quadrant=speed==0||torque==0?4:speed>0?(torque>0?0:1):(torque<0?2:3);
                quadrants[quadrant].Seconds+=dt;
                quadrants[quadrant].SignedConversionWork+=dt*torque*speed;
            }
            var initial=new BrushMotorSnapshot(run,motorId,first);
            var final=new BrushMotorSnapshot(run,motorId,last);
            InitialMechanicalEnergy=initial.RotorKineticEnergy+initial.LoadKineticEnergy+initial.SpringEnergy;
            FinalMechanicalEnergy=final.RotorKineticEnergy+final.LoadKineticEnergy+final.SpringEnergy;
            InitialMagneticEnergy=initial.MagneticEnergy;
            FinalMagneticEnergy=final.MagneticEnergy;
            MotorAbsorbedWork=motorIn;
            MotorReturnedWork=motorOut;
            SourceTerminalAbsorbedWork=sourceIn;
            SourceTerminalExportedWork=sourceOut;
            SourceEmfAbsorbedWork=emfIn;
            SourceEmfExportedWork=emfOut;
            SourceResistanceHeat=heat;
            MaximumSourceLawResidual=residual;
            SimultaneousExposure=Array.AsReadOnly(bins);
            Quadrants=Array.AsReadOnly(quadrants);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual signed motor regeneration / finite-source absorption exposure\n");
            text.AppendLine(Motor+" and "+Source+" over "+N(Start)+" to "+N(End)+" s");
            text.AppendLine("Motor absorbed/returned terminal work "+N(MotorAbsorbedWork)+" / "+N(MotorReturnedWork)+" J");
            text.AppendLine("Selected source terminal absorbed/exported "+N(SourceTerminalAbsorbedWork)+" / "+N(SourceTerminalExportedWork)+" J; EMF absorbed/exported "+N(SourceEmfAbsorbedWork)+" / "+N(SourceEmfExportedWork)+" J");
            text.AppendLine("Source resistor heat "+N(SourceResistanceHeat)+" J; source work closure "+N(SourceClosure)+" J; source voltage-law residual "+N(MaximumSourceLawResidual)+" V");
            text.AppendLine("Motor initial/final kinetic+spring energy "+N(InitialMechanicalEnergy)+" / "+N(FinalMechanicalEnergy)+" J; magnetic energy "+N(InitialMagneticEnergy)+" / "+N(FinalMagneticEnergy)+" J");
            foreach(var p in SimultaneousExposure)
                text.AppendLine("Motor terminal exporting = "+p.MotorTerminalExporting+", source terminal absorbing = "+p.SourceTerminalAbsorbing+" | "+N(p.Seconds)+" s | signed motor/source input "+N(p.MotorSignedInputWork)+" / "+N(p.SourceSignedInputWork)+" J");
            foreach(var p in Quadrants) text.AppendLine(p.Name+" | "+N(p.Seconds)+" s | signed electromagnetic conversion "+N(p.SignedConversionWork)+" J");
            text.AppendLine("Terminal power sign and torque-speed quadrant are different diagnostics: inductive/kinetic/spring release can temporarily separate them. Simultaneous absorption/export does not prove exclusive causal energy routing; other sources, DC-link storage and branch heat remain in the whole-drive ledger. No finite-window ratio is labelled efficiency. Reversible mathematical source absorption is not evidence that an actual bench supply can sink current, remain stable or survive regeneration. Exact-zero quadrant boundaries are represented endpoint values, not noise-qualified standstill detection.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("motor_exporting,source_absorbing,seconds,motor_signed_input_J,source_signed_input_J\n");
            foreach(var p in SimultaneousExposure)
                text.AppendLine(string.Join(",",p.MotorTerminalExporting?"true":"false",p.SourceTerminalAbsorbing?"true":"false",N(p.Seconds),N(p.MotorSignedInputWork),N(p.SourceSignedInputWork)));
            text.AppendLine("quadrant,seconds,signed_conversion_J");
            foreach(var p in Quadrants) text.AppendLine(string.Join(",",p.Name,N(p.Seconds),N(p.SignedConversionWork)));
            return text.ToString();
        }
    }
}
