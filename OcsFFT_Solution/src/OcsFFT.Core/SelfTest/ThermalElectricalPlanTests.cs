using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ThermalElectricalPlanTests
    {
        private static double Finite(double value)
        {
            if (!double.IsFinite(value)) throw new ArgumentException("Nonfinite test reference arithmetic.");
            return value;
        }
        internal static void Compare(PassiveNetwork physical, IList<DiodeElement> diodes,
            IReadOnlyList<MixedThermalNode> nodes, double[] baseline)
        {
            var plan = new MixedThermalElectricalPlan(physical, diodes, nodes);
            bool same = true;
            foreach (double offset in new[] { 0.0, .01, -.01, .005, 0.0 })
            {
                var temperatures = (double[])baseline.Clone();
                for (int i = 0; i < nodes.Count; i++)
                    if (nodes[i].ThetaKelvinPerWatt > 0)
                        temperatures[i] += offset;
                bool withinBounds=true;
                for(int i=0;i<nodes.Count;i++)
                    withinBounds&=temperatures[i]>=nodes[i].MinimumKelvin&&temperatures[i]<=nodes[i].MaximumKelvin;
                if(!withinBounds)
                {
                    string legacyRefusal=null,preparedRefusal=null;
                    try { double residual; LegacyEvaluate(physical,diodes,nodes,temperatures,default(CancellationToken),out residual); }
                    catch(ArgumentException ex) { legacyRefusal=ex.Message; }
                    try { double residual; plan.Evaluate(temperatures,default(CancellationToken),out residual); }
                    catch(ArgumentException ex) { preparedRefusal=ex.Message; }
                    SelfTestHost.Check(legacyRefusal!=null&&preparedRefusal==legacyRefusal,
                        "prepared thermal trials: perturbation below ambient/above bounds retains explicit original refusal");
                    continue;
                }
                double expectedResidual, actualResidual;
                var expected = LegacyEvaluate(physical, diodes, nodes, temperatures,
                    default(CancellationToken), out expectedResidual);
                var actual = plan.Evaluate(temperatures, default(CancellationToken), out actualResidual);
                same &= actual.Count == expected.Count && actualResidual == expectedResidual;
                for (int i = 0; i < actual.Count; i++)
                    same &= BitConverter.DoubleToInt64Bits(actual[i]) == BitConverter.DoubleToInt64Bits(expected[i]);
                if (actual.Count > 0) actual[0] = 42;
                var again = plan.Evaluate(temperatures, default(CancellationToken), out actualResidual);
                for (int i = 0; i < again.Count; i++) same &= again[i] == expected[i];
            }
            bool cancelled = false;
            try { double residual; plan.Evaluate(baseline, new CancellationToken(true), out residual); }
            catch (OperationCanceledException) { cancelled = true; }
            var invalid = (double[])baseline.Clone(); invalid[0] = nodes[0].MaximumKelvin + 1;
            bool refused = false;
            try { double residual; plan.Evaluate(invalid, default(CancellationToken), out residual); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(same && cancelled && refused,
                "prepared mixed electrical trials: original power/residual parity across perturbations, independent results, bounds and cancellation");
        }
        // Frozen pre-plan evaluator: independent source oracle for index reuse.
        private static List<double> LegacyEvaluate(PassiveNetwork physical, IList<DiodeElement> original,
            IReadOnlyList<MixedThermalNode> nodes, double[] temperature, CancellationToken token, out double residual)
        {
            token.ThrowIfCancellationRequested();
            var elements = new List<LabElement>(physical.Elements);
            var index = new Dictionary<ComponentInstanceId, int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (temperature[i] < nodes[i].MinimumKelvin || temperature[i] > nodes[i].MaximumKelvin)
                    throw new ArgumentException("Thermal derivative perturbation left explicit validity interval.");
                index.Add(nodes[i].Component, i);
            }
            var primitiveIndex = new Dictionary<ComponentInstanceId, int>(elements.Count);
            for (int i = 0; i < elements.Count; i++)
                if (!primitiveIndex.TryAdd(elements[i].Owner, i))
                    throw new ArgumentException("Duplicate local thermal primitive.");
            foreach (var binding in physical.ThermalBindings)
            {
                int position;
                if (!primitiveIndex.TryGetValue(binding.Primitive, out position))
                    throw new ArgumentException("Missing local thermal resistor primitive.");
                var e = elements[position];
                elements[position] = new LabElement(e.Owner, e.Kind, e.NetA, e.NetB,
                    binding.AtTemperature(temperature[index[binding.Owner]] - 273.15));
            }
            var diodes = new List<DiodeElement>();
            foreach (var diode in original)
            {
                var model = diode.Model;
                diodes.Add(new DiodeElement(diode.Owner, diode.Anode, diode.Cathode,
                    new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance,
                        temperature[index[diode.Owner]], model.ReferenceTemperatureKelvin)));
            }
            var solved = BiasedAcCircuit.Create(physical.Graph, elements, diodes, physical.StorageBindings, true);
            residual = solved.BiasResidual;
            var powers = new double[nodes.Count];
            foreach (var binding in physical.ThermalBindings)
            {
                var element = elements[primitiveIndex[binding.Primitive]];
                double voltage = TransientSolver.ElementVoltage(solved.OperatingPoint.System, solved.OperatingPoint.X, element);
                powers[index[binding.Owner]] = Finite(voltage * (voltage / element.Primary.Typ));
            }
            var models = new Dictionary<ComponentInstanceId, DiodeElement>();
            foreach (var diode in diodes)
                models.Add(diode.Owner, diode);
            foreach (var bias in solved.Diodes)
            {
                var diode = models[bias.Component];
                double junction = Finite(bias.Voltage - bias.Current * (diode.Model.SeriesResistance?.Typ ?? 0));
                diode.Model.CheckValidity(junction);
                if (diode.Model.CriticalVoltage <= 0 || junction > diode.Model.CriticalVoltage)
                    throw new ArgumentException("Thermal derivative refuses diode numerical vcrit continuation.");
                powers[index[bias.Component]] = Finite(bias.Voltage * bias.Current);
            }
            foreach (double power in powers)
                if (power < 0)
                    throw new ArgumentException("Thermal derivative does not model negative/photoactive dissipation.");
            token.ThrowIfCancellationRequested();
            return new List<double>(powers);
        }
    }
}
