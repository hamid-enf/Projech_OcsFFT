using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitLabReleaseScopeTests
    {
        // Authored for owner execution; no solver or full host is invoked here.
        public static void Run()
        {
            var functions=Enum.GetValues<GeneralIcFunction>().Where(CircuitLabScope.Includes).ToArray();
            var atlas=new IcPhysicalFamilyAtlas(functions);
            SelfTestHost.Check(atlas.Entries.Select(entry=>entry.Function).SequenceEqual(functions),
                "filtered package atlas constructs every requested active function in order");
            foreach(var required in new[] {
                GeneralIcFunction.TimerLatch,
                GeneralIcFunction.OpenDrainComparator,
                GeneralIcFunction.BilateralSwitch,
                GeneralIcFunction.AnalogMux4,
                GeneralIcFunction.ExternalRampPwm,
                GeneralIcFunction.HBridgeDriver,
                GeneralIcFunction.FloatingPowerSwitch,
                GeneralIcFunction.PiecewisePowerRectifier })
            {
                SelfTestHost.Check(atlas.Entries.Any(entry=>entry.Function==required),
                    "existing active analog package cannot be hidden by whole-case scope exclusion: "+required);
            }
            if(CircuitLabScope.AnalogOnly)
            {
                SelfTestHost.Check(!atlas.Entries.Any(entry=>entry.Function==GeneralIcFunction.ParallelAdc8
                    ||entry.Function==GeneralIcFunction.ParallelDac8||entry.Function==GeneralIcFunction.SpiSram256),
                    "analog package coverage does not execute excluded converter or serial-memory recipes");
            }
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new IcPhysicalFamilyAtlas(null),
                "coverage selection requires explicit function inventory");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new IcPhysicalFamilyAtlas(new[] {
                GeneralIcFunction.BilateralSwitch,GeneralIcFunction.BilateralSwitch }),
                "duplicate package functions cannot inflate coverage counts");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new IcPhysicalFamilyAtlas(new[] {(GeneralIcFunction)int.MaxValue}),
                "unknown package function is refused before recipe construction");
            SelfTestHost.Check(new IcPhysicalFamilyAtlas(Array.Empty<GeneralIcFunction>()).Entries.Count==0,
                "explicit empty coverage selection never falls back silently to full digital execution");
            var analog=PeripheralIcTests.CoverageFunctions(true);
            var digital=PeripheralIcTests.CoverageFunctions(false);
            var all=Enum.GetValues<GeneralIcFunction>().Where(PeripheralIcDefinition.IsPeripheral).ToArray();
            SelfTestHost.Check(analog.Intersect(digital).Count()==0,
                "analog and digital peripheral cases cannot duplicate coverage");
            SelfTestHost.Check(analog.Concat(digital).OrderBy(function=>function)
                .SequenceEqual(all.OrderBy(function=>function)),
                "split peripheral cases preserve every previously registered peripheral");
            SelfTestHost.Check(analog.All(CircuitLabScope.Includes),
                "every analog power peripheral is included in package catalog and construction scope");
            SelfTestHost.Check(digital.SequenceEqual(new[] {GeneralIcFunction.ParallelAdc8,
                GeneralIcFunction.ParallelDac8,GeneralIcFunction.SpiSram256}),
                "only explicitly deferred conversion and serial-memory peripherals enter digital case");
            SelfTestHost.Check(analog.Contains(GeneralIcFunction.ExternalRampPwm)
                &&analog.Contains(GeneralIcFunction.HBridgeDriver),
                "PWM and bridge are covered independently of deferred digital case");
            var targeted=SelfTestHost.CoreSkipSummary(289,5);
            SelfTestHost.Check(targeted.Contains("section filter: 289",StringComparison.Ordinal)
                &&targeted.Contains("product scope: 5",StringComparison.Ordinal),
                "skip report separates other-section registrations from owner scope exclusions");
            SelfTestHost.Check(!targeted.Contains("executes them all",StringComparison.Ordinal),
                "skip report never promises master execution of deferred scope");
            var master=SelfTestHost.CoreSkipSummary(0,3);
            SelfTestHost.Check(master.Contains("section filter: 0",StringComparison.Ordinal)
                &&master.Contains("product scope: 3",StringComparison.Ordinal),
                "master report still exposes owner scope exclusions");
            SelfTestHost.CheckThrows<ArgumentException>(()=>SelfTestHost.CoreSkipSummary(-1,0),
                "negative section count cannot produce misleading acceptance report");
            SelfTestHost.CheckThrows<ArgumentException>(()=>SelfTestHost.CoreSkipSummary(0,-1),
                "negative scope count cannot produce misleading acceptance report");
        }
    }
}
