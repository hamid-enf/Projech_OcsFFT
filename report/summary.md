# Static + firmware verdict

- commit: `d0a6f7867a90b6242b1cc04eb961f8219ea753f8`
- branch: `arena/f45dac3d-projech-ocsfft`
- run: #2620

| check | outcome | result |
|---|---|---|
| static_checks.py | cancelled |  |
| verify_checkout.py | skipped |  |
| ledger_check.py | skipped |  |
| firmware C | skipped |  |

## Static failures

```
[FAIL] Window roots themed
       - Window root lacks Style="{DynamicResource WindowStyle}": OcsFFT_Solution/src/OcsFFT.App/Views/PowerLabCalculatorWindow.xaml
[PASS] SciChart usings map
--
[FAIL] type uses carry their using
       - OcsFFT_Solution/src/OcsFFT.Core/SelfTest/WorkbenchNominalCommandTests.cs uses Evidence (namespace Enf.OcsFFT.Core.Health) with no 'using Enf.OcsFFT.Core.Health;'
       - OcsFFT_Solution/src/OcsFFT.Core/SelfTest/AnalogEnvelopeInventoryBudgetTests.cs uses Evidence (namespace Enf.OcsFFT.Core.Health) with no 'using Enf.OcsFFT.Core.Health;'
--
[FAIL] BCL type uses carry their using
       - OcsFFT_Solution/src/OcsFFT.Core/SelfTest/ConnectorConstructionProducerTests.cs uses Path with no 'using System.IO;'
       - OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/RelayThermalEquilibrium.cs uses Point with no 'using System.Windows;'
--
[FAIL] repo properties are never invoked (R162a)
       - OcsFFT_Solution/tests/OcsFFT.App.Planar.Tests/ScopeRollingWindowIntegration.cs:1496: 'Exists' is a property (never a method) but it is invoked: .Exists(
       - OcsFFT_Solution/tests/OcsFFT.App.Planar.Tests/ScopeRollingWindowIntegration.cs:1551: 'Exists' is a property (never a method) but it is invoked: .Exists(
--
[FAIL] plain string literals close before the line ends (R175b CS1010)
       - OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PowerLabSelfTest.cs:6340: a plain string literal does not close before the line ends - a raw quote inside a verbatim @-string block? (R175b CS1010)
       - OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PowerLabSelfTest.cs:6341: a plain string literal does not close before the line ends - a raw quote inside a verbatim @-string block? (R175b CS1010)
--
[FAIL] a static receiver resolves to a real type (R193a CS0103)
       - src/OcsFFT.Core/PowerLab/PowerLabValidator.cs:8: 'Errors.' is used as a static receiver, but Errors names no type anywhere in the solution - it is only a source FILE stem (the file-stem shadow; the class in that file has another name). A typo'd receiver? (R193a CS0103)
       - src/OcsFFT.Core/PowerLab/PowerLabValidator.cs:16: 'Errors.' is used as a static receiver, but Errors names no type anywhere in the solution - it is only a source FILE stem (the file-stem shadow; the class in that file has another name). A typo'd receiver? (R193a CS0103)
--
[FAIL] a sibling class never calls another class's private member (R248-2 CS0103)
       - src/OcsFFT.Core/SelfTest/FunctionalGraphTimeGridTests.cs:27: 'Passive(' is called here, but Passive is a PRIVATE member of class CircuitAcAudit - invisible outside it (own type, nested, enclosing). Same-assembly internal members are fine; private needs a shared helper. (R248-2 CS0103)
       - src/OcsFFT.Core/SelfTest/FunctionalGraphTimeGridTests.cs:31: 'Near(' is called here, but Near is a PRIVATE member of class WireSelfTest - invisible outside it (own type, nested, enclosing). Same-assembly internal members are fine; private needs a shared helper. (R248-2 CS0103)
--
[FAIL] no local is used before its declaration (E-3b CS0841)
       - OcsFFT_Solution/src/OcsFFT.Core/SelfTest/AssemblyAnalogTests.cs: local 'p' is USED at line 61 before its declaration (line 71) — a block's local owns the whole block for lookup (the E-3b CS0841/CS0844 class)
       - OcsFFT_Solution/src/OcsFFT.Core/SelfTest/AssemblyAnalogTests.cs: local 'p' is USED at line 63 before its declaration (line 71) — a block's local owns the whole block for lookup (the E-3b CS0841/CS0844 class)
--
[FAIL] R73 the volt-tick round (the R271 inventory's C27, the law's live remainder -- 'the same law, the other axis': R269/R270 put SI units on the X ticks, five windows already ride (Si, Si) on volt axes and the scope's X-Y mode turns its Y Si with the mode, but TWO stragglers kept VOLT-BEARING axes on the Plain style -- bare gridlines, the unit only in the title: the modulation constellation ('I (V)'/'Q (V)', Plain/Plain -- a 16-QAM point at (0.5, -0.25) read ticks '0.5'/'-0.25') and the audio sweep's level axis ('Level (V)', Plain); THE LAW, generalised: a volt-bearing title means a unit-bearing tick style -- every SetAxisStyle axis whose title contains '(V)' must ride Si, the provider parses the unit from the title's parentheses ('I (V)' -> 'V', the tick reads '500 mV'), and the static check enforces exactly this over EVERY call site in the tree; Plain stays HONEST for dB/deg/%/samples/unitless titles (the enum's own doc -- the R72 dB axes ride the title, never the ticks); the provider rides the console-pinned EngineeringFormat (no new number formatting: '1' -> '1V', '0' -> '0 V', '500 m' -> '500 mV'); UI-side law, the R53/R54/R70-R72 precedent: mirror mirror_r73_volt_ticks.py (10 laws) is the executable spec, no headless console card)
       - CircuitLabWindow.xaml.cs: the Y axis 'voltage (V)' carries volts but rides a bare tick style (AxisTickStyle.Plain) -- the volt-tick law (C27/R73)
[PASS] R74 the math.pos schema round (the R271 inventory's C19 -- config["math.pos"] carried VOLTS while the knob speaks DIVISIONS: the unit lived in the writer's code version, and the restore divided by the slider's CURRENT V/div, so a pre-R261 file (no math.vdiv key) divided by today's V/div and could pin the slider to its rail -- the writer's +3 div at 2 V/div saved 6.0 volts, restoring at 0.5 V/div gave 12 divisions, clamped to +5; THE LAW: version the schema -- the save writes BOTH keys (math.pos.div = the slider's own divisions, unit-free across app versions; math.pos = the legacy volts, byte-unchanged for old readers, the two written by one block, never mixed versions); the restore PREFERS .div (a direct clamp, never a conversion -- immune to the denominator by construction), the legacy volts path runs only when .div is absent (a pre-R74 file) with its V/div dependence documented, and a hand-edited disagreement resolves to .div (the newer key is the writer's intent, the winner named); the round-trip holds at every writer/reader Vdiv pair (the position is a property of the user's knob, not of either session's scale); UI-side law, the R53/R54/R70-R73 precedent: mirror mirror_r74_mathpos_schema.py (10 laws) is the executable spec, no headless console card)
--
[FAIL] R183a + R183b SelfTestCases CS0117/CS0200 + MeasurementSuiteWindow ScopeTapHub.Channels[ch].SnapshotLatest CS1061 Build Fixes, Whole-Solution Object-Initializer & Nested Outer.Inner : IDisposable Compiler Guard in cs_member_model.py, and Coherent 3-Parameter Mains-Notch Metrology. Mirror: mirror_r167_member_exists.py (19)
       - R183b/R189a: mirror_r167_member_exists.py did not pass 30/30:
est', 'WHITE'), ('PowerStageSourceTimelineReview', 'Following'), ('PowerStageTracePlot', 'private'), ('RelayContactGeometrySnapshot', 'public'), ('RelayContactHistoryPlot', 'private'), ('RetainedParameterPanel', 'SetDock'), ('RetainedParameterPanel', 'SetDock'), ('ScopeMeasurements', 'Text'), ('ScopeMeasurements', 'Text'), ('ScopeMeasurements', 'Text'), ('SelfTestHost', 'Check'), ('SwitchExperimentDocument', 'Bound'), ('SwitchExperimentDocument', 'Bound'), ('ThermalPhasePlot', 'SetRow'), ('ThermalPhasePlot', 'SetRow')]
--
[FAIL] R186a EnfDevice.Logic LogicBlockHeader.First Fix + 340-Pair UDP EvLogicStream Ceiling (LogicBlock.MaxStreamPairs), Proactive EyeJitterWindow Port H Packed Lane Mask & CS1061 Fix, and Multi-Hop .M1.M2 + var Return-Type Static Compiler Guard across all 335 .cs files. Mirror: mirror_r167_member_exists.py (25)
       - R186a/R189a: mirror_r167_member_exists.py did not pass 30/30:
est', 'WHITE'), ('PowerStageSourceTimelineReview', 'Following'), ('PowerStageTracePlot', 'private'), ('RelayContactGeometrySnapshot', 'public'), ('RelayContactHistoryPlot', 'private'), ('RetainedParameterPanel', 'SetDock'), ('RetainedParameterPanel', 'SetDock'), ('ScopeMeasurements', 'Text'), ('ScopeMeasurements', 'Text'), ('ScopeMeasurements', 'Text'), ('SelfTestHost', 'Check'), ('SwitchExperimentDocument', 'Bound'), ('SwitchExperimentDocument', 'Bound'), ('ThermalPhasePlot', 'SetRow'), ('ThermalPhasePlot', 'SetRow')]
--
[FAIL] R644 THE DEFECT THE BATTERY WAS STRUCTURALLY UNABLE TO SEE. The owner pasted a build log from his own machine. It was green, and it carried one warning: LiveIngestBuffer.cs(530,13) warning CS0162, Unreachable code detected. The statement was _nextIsSeam = true sitting after return discarded inside Reset(), in the live capture buffer, on the data-continuity path. 570 checks had never seen it and could not have: this sandbox has no dotnet, csc or mono, so every check reads C# as text and none can ask the compiler anything. HONEST ABOUT WHAT IT WAS. Not a live hole. ResetFor(true) on the line above marks the fill BLOCK, and LiveIngestBufferTests already asserts exactly this -- the first block after a Reset always begins a segment, even when the caller does not say so, with isDiscontinuity deliberately false -- so the seam reached the consumer. What was broken is narrower and still real: Reset() left the FIELD holding whatever the pre-reset history had put there, so a method whose entire job is to forget everything did not forget that. Every other discarding path declares the seam through the field, as RefuseAll has since R611. Now Reset does too, and the block marking became the belt rather than the only brace. THE CLASS, NOT THE INSTANCE. One fix is worth little when the reason it survived is that nothing could look. tools/unreachable_code.py walks all 502 C# files by brace, with literals and both comment forms blanked first and never a regex over raw source, and reports any statement after return, break, continue, throw or goto in the same block. It found exactly one, which is now zero. THE EXEMPTION WAS EARNED BY MEASUREMENT RATHER THAN ARGUMENT. A C# local function may legally follow a return because it is hoisted, and I2sDecoder.cs:233 declares void SampleWord there. The first draft of the census flagged it as dead; the owner compiler had reported only ONE CS0162 for the whole solution, so the census was wrong and was corrected instead of defended. A declaration with a body is a declaration, not a statement. AND THE ROUND NAMES A ROW. R-01 of stream 3 -- uninterrupted retention under unlimited pressure with zero loss proven -- is named and deliberately NOT closed, because this removed one latent state-hygiene defect on that path and proved nothing about pressure. That distinction is now machine-checked: closes:true is legal only when the book own status cell already reads done, so a round cannot promote itself. 15 laws
       - no C# statement may follow a return, break, continue, throw or goto in the same block:
unreachable_code: 3365 C# files walked
```
