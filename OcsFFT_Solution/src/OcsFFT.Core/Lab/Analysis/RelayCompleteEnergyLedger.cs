using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayCompleteEnergyLedger
    {
        public string Component { get; }
        public RelayContactHistory Core { get; }
        public double CompleteTerminalWork { get; }
        public double DielectricTerminalWork { get; }
        public double DielectricFieldIncrement { get; }
        public double DielectricThermalIncrement { get; }
        public double DielectricAmbientWork { get; }
        public double DielectricMethodDefect { get; }
        public double PortDecompositionResidual => CompleteTerminalWork-Core.CoreWork-DielectricTerminalWork;
        public double CombinedClosure => CompleteTerminalWork-Core.MagneticIncrement-Core.MechanicalIncrement-Core.ThermalIncrement-DielectricFieldIncrement-DielectricThermalIncrement-Core.AmbientWork-DielectricAmbientWork-Core.MethodDefect-DielectricMethodDefect;
        public int IndependentlyRetainedDielectricPaths { get; }
        public RelayCompleteEnergyLedger(PhysicalAssemblyRun run,string component)
        {
            Core=new RelayContactHistory(run,component);
            var part=run.Document.Components.Single(p=>p.Id==component);
            var paths=part.Coupled.Dielectrics?.Paths;
            double work=0,field=0,thermal=0,ambient=0,defect=0;
            if(paths!=null)
                foreach(var path in paths)
                {
                    var h=new DielectricHistory(run,component,path.Id);
                    work+=h.TerminalWork;
                    field+=h.FieldIncrement;
                    thermal+=h.ThermalIncrement;
                    ambient+=h.AmbientWork;
                    defect+=h.MethodDefect;
                }
            Component=component;
            CompleteTerminalWork=Core.CompleteWork;
            DielectricTerminalWork=work;
            DielectricFieldIncrement=field;
            DielectricThermalIncrement=thermal;
            DielectricAmbientWork=ambient;
            DielectricMethodDefect=defect;
            IndependentlyRetainedDielectricPaths=paths?.Count??0;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Complete retained relay core + optional dielectric energy decomposition / "+Component+"\n");
            text.AppendLine("Complete actual component terminal work = "+N(CompleteTerminalWork)+" J");
            text.AppendLine("Core terminal work = "+N(Core.CoreWork)+" J; "+IndependentlyRetainedDielectricPaths+" added dielectric paths terminal work = "+N(DielectricTerminalWork)+" J");
            text.AppendLine("Complete-port minus core/add-on decomposition residual = "+N(PortDecompositionResidual)+" J");
            text.AppendLine("Core magnetic / mechanical / thermal increments = "+N(Core.MagneticIncrement)+" / "+N(Core.MechanicalIncrement)+" / "+N(Core.ThermalIncrement)+" J");
            text.AppendLine("Added dielectric field / thermal increments = "+N(DielectricFieldIncrement)+" / "+N(DielectricThermalIncrement)+" J");
            text.AppendLine("Core / dielectric signed ambient export = "+N(Core.AmbientWork)+" / "+N(DielectricAmbientWork)+" J");
            text.AppendLine("Core / dielectric numerical defects = "+N(Core.MethodDefect)+" / "+N(DielectricMethodDefect)+" J");
            text.AppendLine("Complete retained field + mechanical + thermal work closure = "+N(CombinedClosure)+" J");
            text.AppendLine("Joule, viscous and stop heat are internal transfers already included in solved thermal increments and ambient export, not extra external losses. Added dielectric thermal states have their own declared ambient/thermal construction; no unretained cross-link to coil/contact thermal nodes is inferred. Their complete currents already contribute to actual component ports.");
            text.AppendLine("This closes only the explicit retained constitutive construction over actual accepted intervals. It does not qualify unmodeled arcs, damage, noise, manufacturer thermal fields, dielectric strength, impact microphysics or hardware accuracy.");
            return text.ToString();
        }
    }
}
