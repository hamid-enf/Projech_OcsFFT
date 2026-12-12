using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalSurfaceBoundary
    {
        public const double StefanBoltzmannWattsPerSquareMetreKelvin4 = 5.670374419e-8;
        public ComponentInstanceId Component { get; }
        public double AreaSquareMetres { get; }
        public double Emissivity { get; }
        public double ConvectionWattsPerSquareMetreKelvin { get; }
        public string Basis { get; }
        public ThermalSurfaceBoundary(ComponentInstanceId component, double area, double emissivity, double convection, string basis)
        {
            if (component.IsEmpty || !double.IsFinite(area) || area <= 0 || area > 1e6 ||
                !double.IsFinite(emissivity) || emissivity < 0 || emissivity > 1 ||
                !double.IsFinite(convection) || convection < 0 || convection > 1e9 ||
                emissivity == 0 && convection == 0 || string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Surface boundary needs owner, area (0,1e6] m2, emissivity [0,1], h [0,1e9] W/m2K, nonzero mechanism and explicit basis.");
            Component = component;
            AreaSquareMetres = area;
            Emissivity = emissivity;
            ConvectionWattsPerSquareMetreKelvin = convection;
            Basis = basis.Trim();
        }
        public ThermalSurfaceExchange AtTemperature(double kelvin, double ambientKelvin)
        {
            if (!double.IsFinite(kelvin) || !double.IsFinite(ambientKelvin) || kelvin <= 0 || ambientKelvin <= 0 ||
                kelvin > 3000 || ambientKelvin > 3000)
                throw new ArgumentException("Surface exchange temperatures must be finite Kelvin in (0,3000].");
            double delta = kelvin - ambientKelvin;
            double radiativeCoefficient = Emissivity * StefanBoltzmannWattsPerSquareMetreKelvin4 * AreaSquareMetres;
            // Factoring T^4-Ta^4 avoids subtracting nearly equal fourth powers.
            double radiation = radiativeCoefficient * delta * (kelvin + ambientKelvin) *
                (kelvin * kelvin + ambientKelvin * ambientKelvin);
            double convection = AreaSquareMetres * ConvectionWattsPerSquareMetreKelvin * delta;
            double derivative = 4 * radiativeCoefficient * kelvin * kelvin * kelvin +
                AreaSquareMetres * ConvectionWattsPerSquareMetreKelvin;
            double total = radiation + convection;
            if (!double.IsFinite(radiation) || !double.IsFinite(convection) || !double.IsFinite(derivative) ||
                !double.IsFinite(total) || derivative < 0)
                throw new ArgumentException("Surface heat flow/derivative exceeds finite passive support.");
            double entropy = total * ((kelvin - ambientKelvin) / kelvin / ambientKelvin);
            if (!double.IsFinite(entropy) || entropy < 0)
                throw new ArgumentException("Passive surface exchange entropy production exceeds nonnegative finite support.");
            return new ThermalSurfaceExchange
            {
                Component = Component, Kelvin = kelvin, AmbientKelvin = ambientKelvin, RadiationWatts = radiation,
                ConvectionWatts = convection, OutwardWatts = total, DerivativeWattsPerKelvin = derivative,
                EntropyProductionWattsPerKelvin = entropy
            };
        }
    }
    public sealed class ThermalSurfaceExchange
    {
        public ComponentInstanceId Component { get; internal set; }
        public double Kelvin { get; internal set; }
        public double AmbientKelvin { get; internal set; }
        public double RadiationWatts { get; internal set; }
        public double ConvectionWatts { get; internal set; }
        public double OutwardWatts { get; internal set; }
        public double DerivativeWattsPerKelvin { get; internal set; }
        public double EntropyProductionWattsPerKelvin { get; internal set; }
    }
    public sealed class ThermalSurfacePlan
    {
        private readonly List<MixedThermalNode> _nodes;
        private readonly Dictionary<ComponentInstanceId, ThermalSurfaceBoundary> _models = new Dictionary<ComponentInstanceId, ThermalSurfaceBoundary>();
        public IReadOnlyList<ThermalSurfaceBoundary> Models { get; }
        public ThermalSurfacePlan(IReadOnlyList<MixedThermalNode> nodes, IReadOnlyList<ThermalSurfaceBoundary> boundaries)
        {
            if (nodes == null || nodes.Count < 1 || nodes.Count > 64 || boundaries == null || boundaries.Count > 64)
                throw new ArgumentException("Surface plan requires 1..64 thermal nodes and up to 64 explicit surface boundaries.");
            _nodes = new List<MixedThermalNode>(nodes);
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var node in nodes)
                if (node == null || !owners.Add(node.Component))
                    throw new ArgumentException("Surface plan needs unique configured thermal node identities.");
            foreach (var model in boundaries)
            {
                if (model == null || !owners.Contains(model.Component) || _models.ContainsKey(model.Component))
                    throw new ArgumentException("Null, unmatched or duplicate thermal surface owner.");
                _models.Add(model.Component, model);
            }
            Models = new List<ThermalSurfaceBoundary>(boundaries).AsReadOnly();
        }
        public IReadOnlyList<ThermalSurfaceExchange> AtTemperatures(IReadOnlyList<double> temperatures)
        {
            if (temperatures == null || temperatures.Count != _nodes.Count)
                throw new ArgumentException("Surface evaluation requires a complete actual thermal temperature set.");
            var rows = new List<ThermalSurfaceExchange>();
            for (int i = 0; i < _nodes.Count; i++)
            {
                var node = _nodes[i];
                if (!double.IsFinite(temperatures[i]) || temperatures[i] <= 0)
                    throw new ArgumentException("Surface temperature must be finite positive Kelvin.");
                ThermalSurfaceBoundary model;
                if (_models.TryGetValue(node.Component, out model))
                    rows.Add(model.AtTemperature(temperatures[i], node.AmbientKelvin));
                else
                    rows.Add(new ThermalSurfaceExchange { Component = node.Component, Kelvin = temperatures[i], AmbientKelvin = node.AmbientKelvin });
            }
            return rows.AsReadOnly();
        }
        public IReadOnlyList<IReadOnlyList<ThermalSurfaceExchange>> EvaluateHistory(IReadOnlyList<MixedThermalRow> history, int solves)
        {
            if (history == null || solves < 1 || solves > 64 || history.Count != _nodes.Count * solves)
                throw new ArgumentException("Surface audit needs complete ordered mixed thermal history.");
            var result = new List<IReadOnlyList<ThermalSurfaceExchange>>();
            for (int iteration = 0; iteration < solves; iteration++)
            {
                var temperatures = new double[_nodes.Count];
                for (int i = 0; i < _nodes.Count; i++)
                {
                    var row = history[iteration * _nodes.Count + i];
                    if (row == null || row.Iteration != iteration || row.Component != _nodes[i].Component)
                        throw new ArgumentException("Surface audit history ordering/identity changed.");
                    temperatures[i] = row.SolvedKelvin;
                }
                result.Add(AtTemperatures(temperatures));
            }
            return result.AsReadOnly();
        }
    }
}
