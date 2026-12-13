using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcAssemblyOptimizationTests
    {
        private static ParameterSpec P(string name, double value)
        {
            return ParameterSpec.Exact(name, "test", value,
                new Provenance(SourceKind.UserDefined, "Assembly ordering regression, not physical calibration"));
        }
        internal static void Run()
        {
            foreach (int count in new[] { 1, 2, 9, 32 })
            {
                var graph = new CircuitGraph();
                var ground = new NetId("g");
                graph.AddNet(ground, true);
                var nets = new List<NetId>();
                for (int i = 0; i < count; i++)
                {
                    var net = new NetId("n" + i);
                    nets.Add(net); graph.AddNet(net, false);
                }
                var elements = new List<LabElement>();
                var drives = new Dictionary<ComponentInstanceId, AcExcitation>();
                for (int i = 0; i < count; i++)
                {
                    var a = nets[i];
                    var b = i == 0 ? ground : nets[i - 1];
                    var owner = new ComponentInstanceId("source" + i);
                    elements.Add(new LabElement(owner, ElementKind.VoltageSource, a, b, null, P("V", 0), P("Rs", i + .5)));
                    elements.Add(new LabElement(new ComponentInstanceId("l" + i), ElementKind.Inductor, a, ground, P("L", .001 * (i + 1))));
                    elements.Add(new LabElement(new ComponentInstanceId("r" + i), ElementKind.Resistor, a, b, P("R", 10 + i)));
                    elements.Add(new LabElement(new ComponentInstanceId("c" + i), ElementKind.Capacitor, b, a, P("C", 1e-6 * (i + 1))));
                    // Distinct branch objects deliberately share an owner. The
                    // assembler numbers objects, not owners, even if a higher
                    // level circuit compiler refuses such physical input.
                    elements.Add(new LabElement(owner, ElementKind.VoltageSource, b, ground, null, P("V", 0)));
                    var current = new ComponentInstanceId("i" + i);
                    elements.Add(new LabElement(current, ElementKind.CurrentSource, b, a, null, P("I", 0)));
                    if (i % 2 == 0) drives.Add(owner, new AcExcitation(.125 * i, -.25));
                    drives.Add(current, new AcExcitation(-.01, .02 * i));
                }
                // Preserve the legacy first-reference IndexOf behavior, even
                // when the same object occurs again after other branches.
                elements.Add(elements[0]);
                elements.Insert(1, null);
                foreach (double frequency in new[] { .125, 1000.0, 1e6 })
                {
                    Compare(graph, elements, frequency, null);
                    Compare(graph, elements, frequency, new Dictionary<ComponentInstanceId, AcExcitation>());
                    Compare(graph, elements, frequency, drives);
                }
                var invalid = new Dictionary<ComponentInstanceId, AcExcitation>
                {
                    { new ComponentInstanceId("absent"), new AcExcitation(0, 0) }
                };
                bool refused = false;
                try
                {
                    AssemblyFailure failure; string detail;
                    AcAnalysis.Assemble(elements, graph, 1000, out failure, out detail, invalid);
                }
                catch (ArgumentException ex) { refused = ex.Message.Contains("names no independent source"); }
                SelfTestHost.Check(refused, "AC indexed source validation: unknown owner is still refused");
            }
        }
        private static void Compare(CircuitGraph graph, List<LabElement> elements, double frequency,
            IReadOnlyDictionary<ComponentInstanceId, AcExcitation> drives)
        {
            AssemblyFailure failure; string detail;
            var actual = AcAnalysis.Assemble(elements, graph, frequency, out failure, out detail, drives);
            var nets = new List<NetId>();
            var branches = new List<LabElement>();
            NetId ground = default(NetId);
            foreach (var net in graph.Nets) if (net.IsGround) ground = net.Id;
            foreach (var element in elements)
            {
                if (element == null) continue;
                foreach (var net in new[] { element.NetA, element.NetB })
                    if (net != ground && !nets.Contains(net)) nets.Add(net);
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches.Add(element);
            }
            int n = nets.Count + branches.Count;
            var matrix = new Complex[n, n];
            var rhs = new Complex[n];
            Action<int, int, Complex> add = (r, c, value) => { if (r >= 0 && c >= 0) matrix[r, c] += value; };
            foreach (var element in elements)
            {
                if (element == null) continue;
                int a = nets.IndexOf(element.NetA), b = nets.IndexOf(element.NetB);
                if (element.Kind == ElementKind.Resistor || element.Kind == ElementKind.Capacitor)
                {
                    var y = element.Kind == ElementKind.Resistor ? new Complex(element.Conductance, 0) :
                        new Complex(0, 2 * Math.PI * frequency * element.Primary.Typ);
                    add(a, a, y); add(b, b, y); add(a, b, -y); add(b, a, -y);
                    continue;
                }
                AcExcitation excitation;
                if (drives == null)
                    excitation = new AcExcitation(element.Kind == ElementKind.VoltageSource ? 1 : 0, 0);
                else if (!drives.TryGetValue(element.Owner, out excitation))
                    excitation = new AcExcitation(0, 0);
                if (element.Kind == ElementKind.CurrentSource)
                {
                    if (a >= 0) rhs[a] -= new Complex(excitation.Real, excitation.Imaginary);
                    if (b >= 0) rhs[b] += new Complex(excitation.Real, excitation.Imaginary);
                    continue;
                }
                int branch = nets.Count + branches.IndexOf(element);
                add(a, branch, 1); add(branch, a, 1); add(b, branch, -1); add(branch, b, -1);
                add(branch, branch, element.Kind == ElementKind.Inductor ?
                    new Complex(0, -2 * Math.PI * frequency * element.Primary.Typ) :
                    new Complex(-(element.SeriesResistance?.Typ ?? 0), 0));
                if (element.Kind == ElementKind.VoltageSource)
                    rhs[branch] = new Complex(excitation.Real, excitation.Imaginary);
            }
            bool same = actual != null && failure == AssemblyFailure.None && actual.Order == n && actual.NodeRows == nets.Count;
            if (same)
                for (int r = 0; r < n; r++)
                {
                    same &= actual.BReal[r] == rhs[r].Real && actual.BImaginary[r] == rhs[r].Imaginary;
                    same &= actual.RowLabels[r] == (r < nets.Count ? "node:" + nets[r] : "branch:" + branches[r - nets.Count].Owner);
                    if (r < nets.Count) same &= actual.RowNet[r] == nets[r];
                    for (int c = 0; c < n; c++)
                        same &= actual.Real[r * n + c] == matrix[r, c].Real && actual.Imaginary[r * n + c] == matrix[r, c].Imaginary;
                }
            SelfTestHost.Check(same,
                "AC indexed assembly: original first-reference branch rows, stamps, source semantics and traversal order match reference", detail);
        }
    }
}
