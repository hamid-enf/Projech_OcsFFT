using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed partial class BenchDcElectricalVisualSnapshot
    {
        private static string DescribeOriginalDcPoint(OperatingPointResult op,IReadOnlyList<BenchElectricalVisualItem> items,
            IReadOnlyDictionary<ComponentInstanceId,PassiveTerminalBinding> bindings,
            IReadOnlyDictionary<ComponentInstanceId,double?> currents,
            IReadOnlyDictionary<ComponentInstanceId,Tuple<NetId,NetId>> terminals)
        {
            var text=new StringBuilder();
            text.AppendLine("ORIGINAL ACCEPTED DC OBSERVATIONS — detached at capture");
            text.Append("Original nonlinear iterations: ").AppendLine(op.Iterations.ToString(CultureInfo.InvariantCulture));
            text.Append("Original solver residual: ").AppendLine(DcNumber(Finite(op.Residual)));
            text.Append("Original node rows: ").AppendLine(op.System.NodeRows.ToString(CultureInfo.InvariantCulture));
            text.Append("Original branch rows: ").AppendLine(op.System.BranchRows.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("No reassembly, new Newton solve, state advance or physical timestamp was used to generate this report. Values are copied from the accepted original point and exact original element/model inventory.");
            text.AppendLine("Resistor current uses the actual declared conductance; independent current source uses its declared A-to-B source; voltage-source current uses its original branch row. Capacitor DC current is zero. Inductor current uses an original explicit branch row when present, otherwise the declared finite-short DC convention. Diode current evaluates its original terminal law at the accepted voltage, not a new operating point.");
            text.AppendLine("The supply's regulator-only internal active-set sources are not guessed from user settings. Explicit instrument lead currents use their original physical resistor branch; OFF and reverse-blocked equipment can still carry circuit-driven lead currents.");
            text.AppendLine("Only mapped supported component targets are listed below. Jumper and instrument rows remain in the frame inventory. Nonideal passive current sums compiler-owned primitives touching the actual external terminal and excludes the zero-current readout.");
            foreach(var item in items)
            {
                if(item.TargetKind!=BenchVisualTargetKind.Component) continue;
                text.AppendLine();
                text.AppendLine(item.Id);
                text.Append("V(A-B): ").Append(DcNumber(item.VoltageVolts)).AppendLine(" V");
                text.Append("I into A: ").Append(DcNumber(item.CurrentAmps)).AppendLine(" A");
                if(!bindings.TryGetValue(new ComponentInstanceId(item.Id),out var binding))
                {
                    text.AppendLine("No compiler-owned nonideal terminal binding for this target; ordinary primitive current convention applies or current was withheld.");
                    continue;
                }
                var a=SumDcTerminal(binding,binding.TerminalA,currents,terminals);
                var b=SumDcTerminal(binding,binding.TerminalB,currents,terminals);
                double? residual=null;
                if(a.HasValue&&b.HasValue)
                {
                    var sum=new TransientBalanceSum();
                    sum.Add(a.Value);
                    sum.Add(b.Value);
                    residual=sum.Sum;
                }
                text.Append("Physical primitive count: ").AppendLine(binding.Primitives.Count.ToString(CultureInfo.InvariantCulture));
                text.Append("External terminal A: ").AppendLine(binding.TerminalA.Value);
                text.Append("External terminal B: ").AppendLine(binding.TerminalB.Value);
                text.Append("Independent sum into A: ").Append(DcNumber(a)).AppendLine(" A");
                text.Append("Independent sum into B: ").Append(DcNumber(b)).AppendLine(" A");
                text.Append("Terminal-current sum A+B: ").Append(DcNumber(residual)).AppendLine(" A");
                text.AppendLine("This is an exact diagnostic residual of reconstructed terminal currents, not an imposed zero, global KCL certificate, tolerance pass or measured current uncertainty.");
            }
            text.AppendLine();
            text.AppendLine("DC does not identify initial capacitor charge, inductor transient history, charging duration, thermal equilibrium or a time-zero waveform. To observe those, use a separately accepted transient trajectory. Display magnitude references never change this detached original-point report.");
            return text.ToString();
        }
        private static double? SumDcTerminal(PassiveTerminalBinding binding,NetId terminal,
            IReadOnlyDictionary<ComponentInstanceId,double?> currents,
            IReadOnlyDictionary<ComponentInstanceId,Tuple<NetId,NetId>> terminals)
        {
            var sum=new TransientBalanceSum();
            int count=0;
            foreach(var owner in binding.Primitives)
            {
                if(!terminals.TryGetValue(owner,out var pair)||!currents.TryGetValue(owner,out var current)) return null;
                bool atA=pair.Item1==terminal,atB=pair.Item2==terminal;
                if(!atA&&!atB) continue;
                if(!current.HasValue) return null;
                if(atA) sum.Add(current.Value);
                if(atB) sum.Add(-current.Value);
                count++;
            }
            return count==0?null:sum.Sum;
        }
        private static string DcNumber(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable (not zero)";
        }
    }
}
