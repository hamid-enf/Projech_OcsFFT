<!-- GENERATED FILE - DO NOT EDIT BY HAND.
     Produced by tools/build_project_graph.py (v1.0.0).
     Regenerate:  python3 tools/build_project_graph.py
     The battery check `check_r708_project_graph_fresh` fails if this
     file stops matching the tree. Edit the generator, not the output. -->

# Inventory

Every first-party source file, by area. Generated - if a file is not
here it is not tracked by git.

## 1. Desktop solution

### OcsFFT.App (130 files, 166,077 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.App/App.xaml.cs | 533 | App |
| OcsFFT.App/Controls/DetachableHost.xaml.cs | 237 | DetachableHost |
| OcsFFT.App/Controls/EngineeringNumericInput.cs | 127 | EngineeringNumericInput |
| OcsFFT.App/Controls/InstrumentRailIcons.cs | 176 | InstrumentRailIcons |
| OcsFFT.App/Controls/KpiSummaryBar.cs | 76 | KpiStatusKind, KpiSummaryBar, UniformGridWithColumns4 |
| OcsFFT.App/Controls/Native3DSceneViewport.cs | 489 | Native3DSceneViewport |
| OcsFFT.App/Controls/NativeBreadboardCanvas.cs | 439 | BreadboardPart, NativeBreadboardCanvas |
| OcsFFT.App/Controls/NativeCadLayoutCanvas.cs | 181 | NativeCadLayoutCanvas, RfCadMode |
| OcsFFT.App/Controls/NativeCircuitCanvas.cs | 1,078 | CircuitTopologyKind, NativeCircuitCanvas, SchematicComponentItem, SchematicPartKind |
| OcsFFT.App/Controls/NativeDigitalGateCanvas.cs | 349 | DigitalGateMode, NativeDigitalGateCanvas |
| OcsFFT.App/Controls/NativeFftChart.cs | 2,429 | NativeFftChart |
| OcsFFT.App/Controls/NativeFlowGraphCanvas.cs | 324 | FlowGraphBlockNode, NativeFlowGraphCanvas |
| OcsFFT.App/Controls/NativeHeatmapPlot.cs | 210 | NativeHeatmapPlot |
| OcsFFT.App/Controls/NativeLinePlot.cs | 940 | AxisTickStyle, NativeLinePlot |
| OcsFFT.App/Controls/NativeMesh3DPlot.cs | 191 | NativeMesh3DPlot |
| OcsFFT.App/Controls/NativePoleZeroCanvas.cs | 218 | NativePoleZeroCanvas, PoleZeroMarker |
| OcsFFT.App/Controls/NativeRobotArenaCanvas.cs | 319 | NativeRobotArenaCanvas |
| OcsFFT.App/Controls/NativeScopeChart.cs | 6,008 | NativeScopeChart, OverviewSummary |
| OcsFFT.App/Controls/NativeScopeHeatmap.cs | 401 | NativeScopeHeatmap |
| OcsFFT.App/Controls/NativeSmithChartControl.cs | 350 | NativeSmithChartControl |
| OcsFFT.App/Controls/NativeSpectrogramChart.cs | 1,169 | NativeSpectrogramChart |
| OcsFFT.App/Controls/NativeVcdWaveCanvas.cs | 232 | NativeVcdWaveCanvas |
| OcsFFT.App/Controls/PartsVaultVisuals.cs | 521 | InventoryBarChartControl, PartVisualPreviewControl |
| OcsFFT.App/Dialogs/AboutDialog.xaml.cs | 34 | AboutDialog |
| OcsFFT.App/Dialogs/CommandEditorDialog.xaml.cs | 149 | CommandEditorDialog |
| OcsFFT.App/Dialogs/CommandPaletteDialog.xaml.cs | 124 | CommandPaletteDialog, PaletteItem |
| OcsFFT.App/Dialogs/InputDialog.xaml.cs | 34 | InputDialog |
| OcsFFT.App/Dialogs/KeyboardMapWindow.xaml.cs | 76 | KeyboardMapWindow |
| OcsFFT.App/Dialogs/ProfileDialog.xaml.cs | 193 | ProfileDialog, ProfileRow |
| OcsFFT.App/Dialogs/RfMeasurementInputDialog.xaml.cs | 118 | RfMeasurementInputDialog |
| OcsFFT.App/Dialogs/SelfTestWindow.xaml.cs | 251 | SelfTestWindow |
| OcsFFT.App/Dialogs/SettingsDialog.xaml.cs | 262 | SettingsDialog |
| OcsFFT.App/LanguageHelper.cs | 46 | LanguageHelper |
| OcsFFT.App/Loc.cs | 30 | Loc |
| OcsFFT.App/MainWindow.xaml.cs | 2,036 | MainWindow |
| OcsFFT.App/Robotics/RoboticsMesh3DBuilder.cs | 394 | RoboticsMesh3DBuilder |
| OcsFFT.App/Robotics/WpfRobotRenderers.cs | 469 | CanvasRobot2DRenderer, Viewport3DRobotRenderer |
| OcsFFT.App/SelfTest/NativeChartingTests.cs | 5,567 | NativeChartingTests |
| OcsFFT.App/Services/BoardSession.cs | 733 | BoardSession |
| OcsFFT.App/Services/DspLabBridge.cs | 122 | DspLabBridge, DspLabStimulusPayload, FftWaveHandoffPayload |
| OcsFFT.App/Services/FirewallGate.cs | 252 | FirewallGate |
| OcsFFT.App/Services/FirewallHelper.cs | 102 | FirewallHelper |
| OcsFFT.App/Services/HardwareSweepRunner.cs | 216 | HardwareSweepCapture, HardwareSweepRunner |
| OcsFFT.App/Services/PowerLiveStreamRunner.cs | 220 | PowerLiveStreamBlockEventArgs, PowerLiveStreamEndedEventArgs, PowerLiveStreamRunner, PowerLiveStreamSnapshotEventArgs |
| OcsFFT.App/Services/ScopeTapHub.cs | 2,480 | LiveFftChannelSnapshot, LiveFftConfig, ScopeTapChannel, ScopeTapHub, ScopeTapLockReport, ScopeTapProducer, ... |
| OcsFFT.App/Services/SequenceWire.cs | 142 | SequenceWire, SequenceWireHost |
| OcsFFT.App/Services/SerialService.cs | 441 | ConnectionState, SerialService |
| OcsFFT.App/Services/SerialTapHub.cs | 65 | SerialTapHub |
| OcsFFT.App/Services/SerialWorker.cs | 310 | SerialWorker, WorkerEvent, WorkerEventType |
| OcsFFT.App/Services/VnaBoardRunner.cs | 535 | VnaBoardRunResult, VnaBoardRunner |
| OcsFFT.App/Services/XmodemTransfer.cs | 102 | XmodemWire |
| OcsFFT.App/Views/AcPowerAnalyzerView.xaml.cs | 1,043 | AcPowerAnalyzerView |
| OcsFFT.App/Views/ApproximateRecordPreviewWindow.cs | 137 | ApproximateRecordPreviewWindow |
| OcsFFT.App/Views/ArbWaveEditorWindow.NativeTime.cs | 40 | ArbWaveEditorWindow |
| OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs | 3,324 | ArbWaveEditorWindow |
| OcsFFT.App/Views/AudioAnalyzerWindow.xaml.cs | 841 | AudioAnalyzerWindow |
| OcsFFT.App/Views/CanAnalyzerWindow.xaml.cs | 421 | CanAnalyzerWindow |
| OcsFFT.App/Views/ChartLabAnalysis.cs | 477 | ChartLabAnalysis, LabSpectrumPages, LabStftMesh, LabStftOwnershipComparison |
| OcsFFT.App/Views/ChartLabProtocol.cs | 336 | ChartLabProtocol, LabI2cComparison, LabProtocolSnapshot, LabUartComparison |
| OcsFFT.App/Views/ChartLabSamples.cs | 259 | ChartLabSamples |
| OcsFFT.App/Views/CommandPanel.xaml.cs | 530 | CommandPanel |
| OcsFFT.App/Views/ConnectionBar.xaml.cs | 294 | ConnectionBar |
| OcsFFT.App/Views/CorrelationWindow.xaml.cs | 274 | CorrelationWindow |
| OcsFFT.App/Views/DashboardWindow.xaml.cs | 108 | DashboardWindow |
| OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs | 1,984 | DigitalScopeWindow |
| OcsFFT.App/Views/DigitalScopeWindow.Motors.cs | 1,127 | DigitalScopeWindow |
| OcsFFT.App/Views/DigitalScopeWindow.RackFile.cs | 230 | DigitalScopeWindow |
| OcsFFT.App/Views/DigitalScopeWindow.RackPlan.cs | 173 | DigitalScopeWindow |
| OcsFFT.App/Views/DigitalScopeWindow.xaml.cs | 2,348 | DigitalScopeWindow |
| OcsFFT.App/Views/DspLabWindow.AudioLab.cs | 2,277 | DspLabWindow |
| OcsFFT.App/Views/DspLabWindow.CompleteLab.cs | 3,011 | DspLabWindow |
| OcsFFT.App/Views/DspLabWindow.CurriculumAndAdvanced.cs | 4,425 | DspLabWindow |
| OcsFFT.App/Views/DspLabWindow.IeeeLab.cs | 445 | DspLabWindow |
| OcsFFT.App/Views/DspLabWindow.xaml.cs | 3,770 | DspLabDomain, DspLabWindow |
| OcsFFT.App/Views/EresWindow.xaml.cs | 256 | EresWindow |
| OcsFFT.App/Views/EyeJitterWindow.xaml.cs | 1,086 | EyeJitterWindow |
| OcsFFT.App/Views/FftAnalyzerWindow.LiveSync.cs | 342 | FftAnalyzerWindow |
| OcsFFT.App/Views/FftAnalyzerWindow.NativeSpectrum.cs | 46 | FftAnalyzerWindow |
| OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs | 7,588 | FftAnalyzerWindow |
| OcsFFT.App/Views/FilterDesignerWindow.xaml.cs | 302 | FilterDesignerWindow |
| OcsFFT.App/Views/FraAnalyzerWindow.xaml.cs | 353 | FraAnalyzerWindow |
| OcsFFT.App/Views/ImpedanceAnalyzerWindow.xaml.cs | 517 | ImpedanceAnalyzerWindow |
| OcsFFT.App/Views/LabExpansionHubWindow.xaml.cs | 3,273 | LabExpansionHubWindow |
| OcsFFT.App/Views/LabPlayerWindow.xaml.cs | 679 | LabPlayerWindow |
| OcsFFT.App/Views/LogicAnalyzerWindow.DecodedGate.cs | 915 | LogicAnalyzerWindow |
| OcsFFT.App/Views/LogicAnalyzerWindow.FrozenGuides.cs | 301 | LogicAnalyzerWindow |
| OcsFFT.App/Views/LogicAnalyzerWindow.NativePreview.cs | 92 | LogicAnalyzerWindow |
| OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs | 13,127 | DecodeRowItem, LogicAnalyzerWindow |
| OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs | 2,684 | MeasurementSuiteWindow |
| OcsFFT.App/Views/MixedSignalWindow.NativeTime.cs | 100 | MixedSignalWindow |
| OcsFFT.App/Views/MixedSignalWindow.xaml.cs | 4,257 | MixedSignalWindow |
| OcsFFT.App/Views/ModulationAnalyzerWindow.xaml.cs | 436 | ModulationAnalyzerWindow |
| OcsFFT.App/Views/MotorAnalyzerView.xaml.cs | 728 | MotorAnalyzerView |
| OcsFFT.App/Views/NativeChartLabWindow.cs | 1,893 | NativeChartLabWindow |
| OcsFFT.App/Views/NativeDigitalPreviewWindow.cs | 128 | NativeDigitalPreviewWindow |
| OcsFFT.App/Views/NativeFilterPreviewWindow.cs | 249 | NativeFilterPreviewSource, NativeFilterPreviewWindow |
| OcsFFT.App/Views/NativeLogicDensityWindow.cs | 227 | NativeLogicDensitySurface, NativeLogicDensityWindow |
| OcsFFT.App/Views/NativeSpectrumPreviewWindow.cs | 93 | NativeSpectrumPreviewWindow |
| OcsFFT.App/Views/NativeTimePreviewWindow.cs | 132 | NativeTimePreviewWindow |
| OcsFFT.App/Views/OscilloscopeWindow.LiveFft.cs | 980 | OscilloscopeWindow |
| OcsFFT.App/Views/OscilloscopeWindow.QuickPhase.cs | 556 | OscilloscopeWindow |
| OcsFFT.App/Views/OscilloscopeWindow.RawArchive.cs | 364 | OscilloscopeWindow |
| OcsFFT.App/Views/OscilloscopeWindow.ScopeLogger.cs | 814 | OscilloscopeWindow |
| OcsFFT.App/Views/OscilloscopeWindow.xaml.cs | 34,297 | AveragingDecimator, OscilloscopeWindow, PlanarRecordEvidence |
| OcsFFT.App/Views/PartsVaultWindow.xaml.cs | 733 | PartsVaultWindow |
| OcsFFT.App/Views/PatternOutWindow.xaml.cs | 431 | PatternOutWindow |
| OcsFFT.App/Views/PlanarFastMetricsFeed.cs | 370 | PlanarFastMetricsFeed |
| OcsFFT.App/Views/PlanarFrameExchange.cs | 92 | PlanarFrameExchange |
| OcsFFT.App/Views/PolyPhaseAnalyzerView.xaml.cs | 582 | PolyPhaseAnalyzerView |
| OcsFFT.App/Views/PowerLabWaveformPlot.cs | 131 | PowerLabWaveformPlot |
| OcsFFT.App/Views/PowerLaboratoryWindow.xaml.cs | 507 | PowerLaboratoryWindow |
| OcsFFT.App/Views/PowerProfilerView.xaml.cs | 913 | PowerProfilerView |
| OcsFFT.App/Views/RfLabWindow.Advanced.cs | 3,385 | RfLabWindow |
| OcsFFT.App/Views/RfLabWindow.xaml.cs | 1,816 | RfLabWindow |
| OcsFFT.App/Views/RfVnaWindow.xaml.cs | 2,104 | RfVnaWindow |
| OcsFFT.App/Views/RoboticsLabWindow.Advanced.cs | 2,338 | RoboticsLabWindow |
| OcsFFT.App/Views/RoboticsLabWindow.xaml.cs | 1,164 | RoboticsLabWindow |
| OcsFFT.App/Views/ScalogramWindow.xaml.cs | 383 | ScalogramWindow |
| OcsFFT.App/Views/ScopeSessionBrowserWindow.cs | 258 | ScopeSessionBrowserWindow |
| OcsFFT.App/Views/ScpiConsoleWindow.xaml.cs | 115 | ScpiConsoleWindow |
| OcsFFT.App/Views/ScriptLabWindow.xaml.cs | 383 | ScriptLabWindow |
| OcsFFT.App/Views/SendPanel.xaml.cs | 431 | SendPanel |
| OcsFFT.App/Views/SignalLabWindow.NativeTime.cs | 76 | SignalLabWindow |
| OcsFFT.App/Views/SignalLabWindow.RecipePreview.cs | 210 | SignalLabWindow |
| OcsFFT.App/Views/SignalLabWindow.xaml.cs | 5,276 | SignalLabWindow |
| OcsFFT.App/Views/SimulatorWindow.xaml.cs | 2,484 | SimulatorWindow |
| OcsFFT.App/Views/SpectrogramWindow.xaml.cs | 3,272 | SpectrogramWindow |
| OcsFFT.App/Views/TerminalView.xaml.cs | 596 | TerminalView |
| OcsFFT.App/Views/TestSequenceWindow.xaml.cs | 566 | TestSequenceWindow |
| OcsFFT.App/Views/WelchPsdWindow.xaml.cs | 272 | WelchPsdWindow |

### OcsFFT.App.Planar.Tests (2 files, 3,294 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.App.Planar.Tests/Program.cs | 65 | Program |
| OcsFFT.App.Planar.Tests/ScopeRollingWindowIntegration.cs | 3,229 | ScopeRollingWindowIntegration |

### OcsFFT.Charting (18 files, 6,359 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.Charting/FpsMeter.cs | 244 | FpsMeter |
| OcsFFT.Charting/Views/AxisTickStyle.cs | 21 | AxisTickStyle |
| OcsFFT.Charting/Views/DecoderBandDensity.cs | 81 | DecoderBandDensity, DecoderBandDensityProjection |
| OcsFFT.Charting/Views/DecoderBandPolicy.cs | 153 | DecoderBandPolicy |
| OcsFFT.Charting/Views/DecoderGuideModels.cs | 75 | DecoderGuideOptions, LaneBand |
| OcsFFT.Charting/Views/FreehandEditEventArgs.cs | 22 | FreehandEditEventArgs |
| OcsFFT.Charting/Views/FrozenDecoderAtlas.cs | 76 | FrozenDecoderAtlas |
| OcsFFT.Charting/Views/IZoomableChart.cs | 38 | IVerticalPanChart, IZoomableChart |
| OcsFFT.Charting/Views/NativeDigitalLaneChart.cs | 1,089 | NativeDigitalLaneChart |
| OcsFFT.Charting/Views/NativeEncoderGuides.cs | 227 | NativeEncoderGuideReport, NativeEncoderGuides |
| OcsFFT.Charting/Views/NativeHeatmapChart.cs | 444 | NativeHeatmapChart |
| OcsFFT.Charting/Views/NativeLogicAnalyzerChart.FrozenGuides.cs | 579 | NativeLogicAnalyzerChart |
| OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs | 1,343 | DecodedSkipRegion, NativeLogicAnalyzerChart |
| OcsFFT.Charting/Views/NativeMsoUnifiedChart.cs | 787 | NativeMsoUnifiedChart |
| OcsFFT.Charting/Views/RecordNavigator.cs | 409 | RecordNavigator |
| OcsFFT.Charting/Views/ScopeDemoWindow.xaml.cs | 264 | ScopeDemoWindow |
| OcsFFT.Charting/Views/TimelineStrip.cs | 309 | TimelineStrip |
| OcsFFT.Charting/Views/ZoomToolbar.xaml.cs | 198 | ZoomToolbar |

### OcsFFT.Charting.Native (43 files, 12,111 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.Charting.Native/NativeAnnotations.cs | 86 | NativeAnnotation, NativeAnnotationKind, NativeAnnotationProjection, NativeAnnotationSet |
| OcsFFT.Charting.Native/NativeAxisTicks.cs | 87 | NativeAxisTicks |
| OcsFFT.Charting.Native/NativeChartChrome.cs | 225 | NativeChartChrome, NativeChromeLayout |
| OcsFFT.Charting.Native/NativeChartDocument.cs | 71 | NativeChartDocument, NativeChartLayout, NativeChartSeries |
| OcsFFT.Charting.Native/NativeChartSurface.cs | 4,193 | NativeChartSurface |
| OcsFFT.Charting.Native/NativeDecodeRibbon.cs | 246 | NativeDecodeRibbon, NativeRibbonLayout |
| OcsFFT.Charting.Native/NativeDenseAnalog.cs | 45 | NativeDenseAnalog |
| OcsFFT.Charting.Native/NativeDenseProjection.cs | 160 | NativeDenseView, NativeEnvelope, NativeEnvelopeBin, NativeEnvelopeProjection |
| OcsFFT.Charting.Native/NativeDigitalEdges.cs | 111 | NativeDigitalEdges |
| OcsFFT.Charting.Native/NativeDocumentProjection.cs | 55 | NativeDocumentProjection, NativeProjectedSeries, NativeProjectionSet |
| OcsFFT.Charting.Native/NativeEditor.cs | 232 | NativeEditorHistory, NativeEditorSnapshot, NativeEditorTransform |
| OcsFFT.Charting.Native/NativeEncoderChrome.cs | 388 | NativeEncoderChrome |
| OcsFFT.Charting.Native/NativeEnvelopePyramid.cs | 489 | NativeEnvelopePyramid |
| OcsFFT.Charting.Native/NativeFilterResponse.cs | 87 | NativeFilterResponse, NativeResponseValueKind |
| OcsFFT.Charting.Native/NativeFrequencyTicks.cs | 58 | NativeFrequencyTicks |
| OcsFFT.Charting.Native/NativeGestureMath.cs | 146 | NativeAxisMath, NativeCursorMath, NativeGestureMath, NativeLaneWindow |
| OcsFFT.Charting.Native/NativeHeatmap.cs | 163 | NativeHeatmap, NativeHeatmapCellProjection, NativeHeatmapColumn |
| OcsFFT.Charting.Native/NativeHeatmapSliceSurface.cs | 205 | NativeHeatmapSliceSurface |
| OcsFFT.Charting.Native/NativeHeatmapSurface.cs | 544 | NativeHeatmapSurface |
| OcsFFT.Charting.Native/NativeLaneMarks.cs | 257 | NativeLaneMarks |
| OcsFFT.Charting.Native/NativeLogicDensity.cs | 165 | NativeLogicDensity, NativeLogicDensityBin, NativeLogicDensityProjection |
| OcsFFT.Charting.Native/NativeLogicSlice.cs | 196 | NativeLogicSlice |
| OcsFFT.Charting.Native/NativeMesh3D.cs | 280 | NativeHeightMesh, NativeMeshAxes, NativeMeshDirections, NativeMeshHit, NativeMeshLine, NativeMeshNeighbor, ... |
| OcsFFT.Charting.Native/NativeMeshSurface.cs | 591 | NativeMeshSurface |
| OcsFFT.Charting.Native/NativeMsoSlice.cs | 125 | NativeDigitalSnapshot, NativeMsoSlice |
| OcsFFT.Charting.Native/NativePersistence.cs | 197 | NativePersistenceFrame, NativePersistenceHistory, NativePersistenceMap, NativePersistenceOverlay |
| OcsFFT.Charting.Native/NativePoints.cs | 57 | NativeAnalogRenderMode, NativePointProjection, NativeSamplePoint |
| OcsFFT.Charting.Native/NativeProjection.cs | 77 | NativeProjection, NativeSegment |
| OcsFFT.Charting.Native/NativeProtocolGuides.cs | 614 | NativeProtocolBitProjection, NativeProtocolDetails, NativeProtocolFrameProjection, NativeProtocolGuide, NativeProtocolGuides, NativeProtocolHit, ... |
| OcsFFT.Charting.Native/NativeRenderPolicy.cs | 63 | NativeRenderPolicy |
| OcsFFT.Charting.Native/NativeRenderStats.cs | 327 | NativeRenderStats |
| OcsFFT.Charting.Native/NativeRobotModel.cs | 101 | NativeRobotPoint, NativeRobotPose, NativeRobotScene |
| OcsFFT.Charting.Native/NativeRobotSurface.cs | 218 | NativeRobotSurface |
| OcsFFT.Charting.Native/NativeSpectrumBars.cs | 102 | NativeSpectrumBar, NativeSpectrumBars, NativeSpectrumInspector |
| OcsFFT.Charting.Native/NativeSpectrumSlice.cs | 55 | NativeSpectrumSlice, NativeSpectrumSnapshot |
| OcsFFT.Charting.Native/NativeStrokeSink.cs | 127 | NativeStrokeSink |
| OcsFFT.Charting.Native/NativeTimeSnapshot.cs | 88 | NativeTimeSnapshot |
| OcsFFT.Charting.Native/NativeTimeTicks.cs | 63 | NativeTimeTicks |
| OcsFFT.Charting.Native/NativeTrace.cs | 73 | NativeTrace, NativeTraceMode |
| OcsFFT.Charting.Native/NativeUniformAnalog.cs | 221 | NativeUniformAnalog, NativeUniformProjection |
| OcsFFT.Charting.Native/NativeUniformSpectrum.cs | 256 | NativeUniformSpectrum |
| OcsFFT.Charting.Native/NativeViewport.cs | 64 | NativeNavigation, NativeViewport |
| OcsFFT.Charting.Native/NativeXy.cs | 203 | NativeXyAspect, NativeXyDensity, NativeXyFrameGeometry, NativeXyFrameSet, NativeXyGeometry, NativeXyHitTest, ... |

### OcsFFT.Core (672 files, 302,950 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.Core/Acquisition/AcqKernelNative.cs | 136 | AcqKernelNative |
| OcsFFT.Core/Acquisition/EpochBoundary.cs | 161 | EpochBoundary, EpochBoundaryLedger, EpochBoundaryReason, EpochBoundarySnapshot |
| OcsFFT.Core/Acquisition/FastWindowMetrics.cs | 110 | FastWindowMetrics |
| OcsFFT.Core/Acquisition/GapLedger.cs | 283 | GapInterval, GapLedger, GapLedgerSnapshot |
| OcsFFT.Core/Acquisition/MetricPresentation.cs | 174 | ChannelValueStatus, MetricPresentation |
| OcsFFT.Core/Acquisition/PlanarAcquisitionContracts.cs | 309 | ChannelLinearMap, IPlanarAcquisitionDevice, PlanarFrameEventArgs, PlanarFrameGroup, PlanarStoreSnapshot, SampleCodeFormat |
| OcsFFT.Core/Acquisition/PlanarAcquisitionStore.cs | 3,130 | PlanarAcquisitionStore, PlanarCaptureWindowStatus, PyramidCompletenessReport, PyramidLevelHealth |
| OcsFFT.Core/Acquisition/PlanarAdvancedTriggerRunner.cs | 463 | PlanarAdvancedTriggerDiagnostics, PlanarAdvancedTriggerRunner |
| OcsFFT.Core/Acquisition/PlanarAdvancedTriggerScanner.cs | 238 | PlanarAdvancedTriggerCapture, PlanarAdvancedTriggerScanner, PlanarAdvancedTriggerStep |
| OcsFFT.Core/Acquisition/PlanarChannelStreamSource.cs | 340 | PlanarChannelStreamSource |
| OcsFFT.Core/Acquisition/PlanarConditioningTracker.cs | 845 | PlanarConditioningTracker |
| OcsFFT.Core/Acquisition/PlanarConsumerProgressMonitor.cs | 41 | PlanarConsumerProgressMonitor |
| OcsFFT.Core/Acquisition/PlanarDisplayFrameBuilder.cs | 1,194 | BuildRoute, DisplayFrameProvenance, FrameMode, PlanarDisplayFrameBuilder |
| OcsFFT.Core/Acquisition/PlanarFftTap.cs | 697 | PlanarFftSnapshotInfo, PlanarFftTap |
| OcsFFT.Core/Acquisition/PlanarIngressProgressMonitor.cs | 44 | PlanarIngressProgressMonitor |
| OcsFFT.Core/Acquisition/PlanarLiveReadOnlyTap.cs | 315 | PlanarLiveReadBlock, PlanarLiveReadOnlyReader, PlanarLiveReadOnlyTap, PlanarLiveReadStatus |
| OcsFFT.Core/Acquisition/PlanarLiveSession.cs | 789 | PlanarLiveSession |
| OcsFFT.Core/Acquisition/PlanarOutputRateEstimate.cs | 49 | PlanarOutputRateEstimate |
| OcsFFT.Core/Acquisition/PlanarPersistenceBudget.cs | 102 | PlanarPersistenceBudget |
| OcsFFT.Core/Acquisition/PlanarRailSurvey.cs | 154 | PlanarRailSurvey, PlanarRailSurveyResult |
| OcsFFT.Core/Acquisition/PlanarRawMetricsDiagnostic.cs | 105 | PlanarRawMetricsDiagnostic |
| OcsFFT.Core/Acquisition/PlanarRetentionPlanner.cs | 84 | PlanarRetentionPlan, PlanarRetentionPlanner |
| OcsFFT.Core/Acquisition/PlanarRollingProcessor.cs | 225 | PlanarProcessedBlock, PlanarRollingProcessor |
| OcsFFT.Core/Acquisition/PlanarStftTap.cs | 689 | PlanarStftChannelEpoch, PlanarStftHeadInfo, PlanarStftReadResult, PlanarStftTap |
| OcsFFT.Core/Acquisition/PlanarSynchronizedReader.cs | 318 | PlanarSynchronizedBlock, PlanarSynchronizedReader |
| OcsFFT.Core/Acquisition/PlanarWindowMeasurements.cs | 895 | PlanarMeasurementSnapshot, PlanarMeasurementUnavailableReason, PlanarWindowMeasurements |
| OcsFFT.Core/Acquisition/PlaneBundleSnapshot.cs | 131 | PlaneBundleChannel, PlaneBundleSnapshot |
| OcsFFT.Core/Acquisition/ScopeDataTrace.cs | 378 | IScopeDataTraceIngress, IScopeDataTraceSource, ScopeDataTrace, ScopeDataTraceSite, ScopeTraceValueStage |
| OcsFFT.Core/Acquisition/SimdEnvelopePyramid.cs | 1,228 | PyramidAggregate, SimdEnvelopePyramid |
| OcsFFT.Core/Acquisition/SlidingWindowStats.cs | 164 | SlidingWindowSnapshot, SlidingWindowStats |
| OcsFFT.Core/Acquisition/SyntheticCounterDevice.cs | 659 | SyntheticCounterDevice, SyntheticWaveformKind |
| OcsFFT.Core/Analytics/AnalyticsModels.cs | 178 | AnalyticsHelpers, Diagnosis, IFaultModel, ModelCard, ModelMismatchException |
| OcsFFT.Core/Analytics/KnnModel.cs | 189 | KnnModel |
| OcsFFT.Core/Analytics/LogisticRegressionModel.cs | 239 | LogisticRegressionModel |
| OcsFFT.Core/Analytics/MahalanobisModel.cs | 201 | MahalanobisModel |
| OcsFFT.Core/Analytics/ModelEvaluator.cs | 241 | CvResult, DriftDetector, ModelEvaluator, RocCurve |
| OcsFFT.Core/Analytics/PcaModel.cs | 289 | PcaModel |
| OcsFFT.Core/AppPaths.cs | 153 | AppPaths |
| OcsFFT.Core/Assistant/AssistantBridge.cs | 400 | ApiKeyVault, AssistantAuditEntry, AssistantRequest, AssistantResponse, HttpLlmProvider, IAssistantProvider, ... |
| OcsFFT.Core/Assistant/IntentParser.cs | 224 | Intent, IntentKind, IntentParser |
| OcsFFT.Core/Assistant/LabWizard.cs | 139 | LabWizardSession, LabWizards, WizardStep |
| OcsFFT.Core/Assistant/RuleEngine.cs | 386 | AssistantLanguage, LabRule, RuleEngine, RuleResult, RuleSeverity, ScopeChannelState, ... |
| OcsFFT.Core/Audio/ActiveNoiseCanceller.cs | 801 | ActiveNoiseCanceller, AncAlgorithmKind, AncNoiseScenario, AncPostFilterKind, AncProcessConfig, AncProcessResult |
| OcsFFT.Core/Audio/AudioAnalysis.cs | 281 | AudioWeighting, OctaveAnalysis, OctaveBand, OctaveResult, SoundWeighting |
| OcsFFT.Core/Audio/AudioLabAdvancedEngine.cs | 1,176 | AdaptiveFilterResult, AdvancedRoomResult, AudioLabAdvancedEngine, ClassAbVsClassDResult, DigitalAudioBusResult, ExtendedAudioDiagnostics, ... |
| OcsFFT.Core/Audio/AudioLabEngine.cs | 1,202 | AudioLabEngine, AudioSignalMetrics, CompressorResult, CrossoverEqResult, DitherNoiseShapingResult, FarinaEssResult, ... |
| OcsFFT.Core/Audio/DigitalSignalMixer.cs | 454 | DigitalSignalMixer, MixerChannelConfig, MixerFxConfig, MixerProcessResult, MixerWaveShape |
| OcsFFT.Core/Audio/LoudnessMeter.cs | 780 | LoudnessMeter, LoudnessMeterSnapshot, LoudnessMeterStream, LoudnessResult |
| OcsFFT.Core/Audio/RoomAcoustics.cs | 204 | RoomAcoustics, RoomAcousticsResult |
| OcsFFT.Core/Audio/RubAndBuzz.cs | 287 | RubAndBuzz, RubBuzzPoint |
| OcsFFT.Core/Audio/SpeakerEngine.cs | 584 | SpeakerEngine |
| OcsFFT.Core/Audio/SpeechIntelligibility.cs | 136 | SpeechIntelligibility, StiResult |
| OcsFFT.Core/Audio/SteppedDistortion.cs | 271 | SteppedDistortion, SteppedPoint |
| OcsFFT.Core/Audio/WavFile.cs | 349 | WavData, WavDepth, WavFile |
| OcsFFT.Core/Audio/WaveInMicrophone.cs | 599 | WaveInMicrophone |
| OcsFFT.Core/Audio/WaveOutSpeaker.cs | 328 | WaveOutSpeaker |
| OcsFFT.Core/Automation/HtmlReport.cs | 189 | HtmlReport |
| OcsFFT.Core/Automation/MaskRunCampaign.cs | 174 | MaskRunCampaign |
| OcsFFT.Core/Automation/PythonNotebook.cs | 323 | PythonNotebook |
| OcsFFT.Core/Automation/RunUntil.cs | 237 | RunUntilCampaign, RunUntilConfig, RunUntilMode |
| OcsFFT.Core/Automation/ScpiClient.cs | 223 | IScpiLink, ScpiBlock, ScpiBlockCodec, ScpiBlockStatus |
| OcsFFT.Core/Automation/ScpiDispatchTicket.cs | 29 | ScpiDispatchTicket |
| OcsFFT.Core/Automation/ScpiEngine.cs | 849 | IScpiInstrument, IScpiUnitProvider, ScpiCommand, ScpiEngine, ScpiException, ScpiMeasurement, ... |
| OcsFFT.Core/Automation/ScpiInstrumentClient.cs | 358 | ScpiErrorEntry, ScpiErrorKind, ScpiInstrumentClient, ScpiInstrumentException |
| OcsFFT.Core/Automation/ScpiResource.cs | 153 | ScpiResource |
| OcsFFT.Core/Automation/ScpiTcpLink.cs | 138 | ScpiTcpLink |
| OcsFFT.Core/Automation/ScpiTcpServer.cs | 393 | ScpiTcpServer |
| OcsFFT.Core/Automation/ScriptHost.cs | 312 | IScriptApi, ScriptCancelledException, ScriptHost, ScriptOutcome, ScriptStatus |
| OcsFFT.Core/Automation/TestSequence.cs | 1,383 | AcquireStep, AssertStep, ExpectStep, ISequenceAcquisitionSource, ISequenceWire, MaskStep, ... |
| OcsFFT.Core/Automation/TestSequenceAdvancedYaml.cs | 43 | TestSequenceAdvancedYaml |
| OcsFFT.Core/Automation/TestSequenceProExtensions.cs | 112 | SequenceConditionalResult, TestSequenceProExtensions |
| OcsFFT.Core/Automation/TestSequenceProMarket.cs | 41 | ProStepBranch, ProStepDelay, ProStepLoop, TestSequenceProMarket |
| OcsFFT.Core/Automation/TestSequenceYamlVersioning.cs | 49 | TestSequenceYamlVersioning |
| OcsFFT.Core/Automation/VnaScpiDialect.cs | 437 | VnaDataMode, VnaDialect, VnaSweepType, VnaTrace, VnaTraceParser |
| OcsFFT.Core/Automation/VnaSweepRunner.cs | 511 | VnaSweepRequest, VnaSweepResult, VnaSweepRunner |
| OcsFFT.Core/Automation/YamlScalar.cs | 37 | YamlScalar |
| OcsFFT.Core/Automation/YamlSubset.cs | 437 | YamlSubset |
| OcsFFT.Core/BuildInfo.cs | 126 | BuildInfo |
| OcsFFT.Core/Calibration/HardwareCalibration.cs | 748 | AdcChannelCal, CalTable, CalibrationSourceKind, DacChannelCal, EnfCalFile |
| OcsFFT.Core/Can/CanDatabase.cs | 389 | CanDatabase, CanMessage, CanMultiplexRole, CanSignal |
| OcsFFT.Core/Can/CanDecoder.cs | 156 | CanDecodedSignal, CanDecoder |
| OcsFFT.Core/Can/CanEventBridge.cs | 129 | CanEventBridge, CanLogFrame |
| OcsFFT.Core/Capture/CaptureAnnotations.cs | 229 | CaptureAnnotation, CaptureAnnotations, CaptureRegion |
| OcsFFT.Core/Capture/CaptureBuffer.cs | 183 | CaptureBuffer, CaptureOverflowPolicy, CaptureSnapshot |
| OcsFFT.Core/Capture/CaptureFile.Unified.cs | 683 | CaptureFile |
| OcsFFT.Core/Capture/CaptureFile.cs | 1,385 | CaptureData, CaptureFile, CaptureGap, CaptureHeaderInfo, CaptureRangeReader, SparseProtection |
| OcsFFT.Core/Capture/CaptureGapBoundaries.cs | 64 | CaptureGapBoundaries |
| OcsFFT.Core/Capture/CapturePyramidSlot.cs | 347 | CapturePyramidSlot, CapturePyramidSlotState, Claim, Holder, Lease, ReservationPool |
| OcsFFT.Core/Capture/CapturePyramidView.cs | 302 | CapturePyramidView |
| OcsFFT.Core/Capture/CaptureRecorder.cs | 69 | CaptureRecorder |
| OcsFFT.Core/Capture/CaptureSegments.cs | 105 | CaptureSegments |
| OcsFFT.Core/Capture/CaptureTraceProjection.cs | 162 | CaptureTracePoints, CaptureTraceProjection |
| OcsFFT.Core/Capture/CaptureZoomRange.cs | 97 | CaptureZoomRange |
| OcsFFT.Core/Capture/DecodeEvents.cs | 277 | DecodeEvents |
| OcsFFT.Core/Capture/DecodedGateCondition.cs | 132 | DecodedGateCondition |
| OcsFFT.Core/Capture/DecodedGateCoverage.cs | 62 | DecodedGateCoverage |
| OcsFFT.Core/Capture/DecodedGateRetention.cs | 86 | DecodedGateRetention |
| OcsFFT.Core/Capture/DecodedIntervalGate.cs | 169 | DecodedIntervalGate |
| OcsFFT.Core/Capture/DecodedValueIgnoreFilter.cs | 166 | DecodedValueIgnoreFilter |
| OcsFFT.Core/Capture/DeepRecorder.cs | 527 | DeepRecorder |
| OcsFFT.Core/Capture/DirectAnalysisIntegrity.cs | 107 | DirectAnalysisIntegrity |
| OcsFFT.Core/Capture/EventDatabase.cs | 548 | EventDatabase |
| OcsFFT.Core/Capture/HistoryStore.cs | 238 | HistoryEntry, HistoryStore |
| OcsFFT.Core/Capture/IncrementalDecodeSession.cs | 315 | DecodeSnapshot, DecodeStep, DecodedLogicFrame, IncrementalDecodeSession |
| OcsFFT.Core/Capture/LaSessionFile.cs | 599 | LaSessionDocument, LaSessionFile |
| OcsFFT.Core/Capture/LaneMeasurementExport.cs | 150 | LaneMeasurementExport |
| OcsFFT.Core/Capture/LiveIngestBuffer.cs | 800 | LiveIngestBlock, LiveIngestBuffer |
| OcsFFT.Core/Capture/LiveRecord.cs | 772 | LiveRecord |
| OcsFFT.Core/Capture/LogicCsvExport.cs | 279 | LogicCsvExport |
| OcsFFT.Core/Capture/LogicDecodeScheduler.cs | 456 | LogicDecodeScheduler, LogicDecodeSlot, LogicEdgeFifo |
| OcsFFT.Core/Capture/LogicEdgePyramid.cs | 631 | LaneColumn, LogicEdgePyramid |
| OcsFFT.Core/Capture/LogicEdgeStore.cs | 488 | LogicEdge, LogicEdgeStore |
| OcsFFT.Core/Capture/LogicGap.cs | 155 | LogicGap |
| OcsFFT.Core/Capture/MatExport.cs | 299 | MatExport |
| OcsFFT.Core/Capture/ProtocolMatcher.cs | 674 | InvalidHexPrefixException, ProtocolMatch, ProtocolMatcher, ProtocolPattern |
| OcsFFT.Core/Capture/ProtocolTriggerRange.cs | 150 | ProtocolTriggerRange, ProtocolTriggerRangeResult |
| OcsFFT.Core/Capture/RatePlan.cs | 375 | RateChoice, RateEpochLog, RateMark, RatePlan |
| OcsFFT.Core/Capture/RawAdcCapturePump.cs | 201 | RawAdcCapturePump |
| OcsFFT.Core/Capture/RawAdcJournal.cs | 336 | RawAdcBlock, RawAdcInspection, RawAdcJournal |
| OcsFFT.Core/Capture/RecorderWritePump.cs | 427 | RecorderWritePump |
| OcsFFT.Core/Capture/ScopeSessionConversion.cs | 79 | ScopeSessionConversion, ScopeSessionOutputFormat |
| OcsFFT.Core/Capture/ScopeSessionExport.cs | 384 | ScopeSessionExport |
| OcsFFT.Core/Capture/ScopeSessionIndexedView.cs | 378 | ScopeSessionEpoch, ScopeSessionFramePointer, ScopeSessionIndexedView, ScopeSessionWindow |
| OcsFFT.Core/Capture/ScopeSessionLog.cs | 462 | ScopeLogKind, ScopeLogRecord, ScopeSessionFormat, ScopeSessionInspection, ScopeSessionWriter |
| OcsFFT.Core/Capture/ScopeSessionPreview.cs | 69 | ScopeSessionPreview |
| OcsFFT.Core/Capture/ScopeSessionPreviewExport.cs | 280 | ScopeSessionExport |
| OcsFFT.Core/Capture/ScopeSessionSelection.cs | 60 | ScopeSessionSelection |
| OcsFFT.Core/Capture/SearchAndMark.cs | 121 | SearchAndMark |
| OcsFFT.Core/Capture/SegmentedCollector.cs | 307 | AcquisitionSegment, SegmentedCollector |
| OcsFFT.Core/Capture/SessionFile.cs | 661 | SessionCapture, SessionDocument, SessionFile, SessionResult |
| OcsFFT.Core/Capture/TimelineModel.cs | 216 | TimelineBin, TimelineMark, TimelineModel, TimelinePrepared |
| OcsFFT.Core/Capture/UnifiedCapture.cs | 542 | AnalogChannel, CaptureEvent, DigitalGroup, UnifiedCapture |
| OcsFFT.Core/Capture/VcdExport.cs | 418 | VcdExport |
| OcsFFT.Core/Capture/ViewAnchor.cs | 453 | MonoClock, ViewAnchor, ViewAnchorMath, ViewWindow |
| OcsFFT.Core/Channels/ChannelCatalog.cs | 127 | ChannelCatalog |
| OcsFFT.Core/Codec.cs | 309 | Codec, StreamDecoder, ValidationError |
| OcsFFT.Core/CommandButton.cs | 318 | AutoSendLimits, AutoSendSpec, CommandButton, Dicts |
| OcsFFT.Core/ConfigStore.cs | 206 | ConfigLoadResult, ConfigStore |
| OcsFFT.Core/Devices/AdcSampleTimeTable.cs | 276 | AdcSampleTimeTable |
| OcsFFT.Core/Devices/DeviceModel.cs | 393 | AcquisitionRequest, ChannelRequest, DeviceCapabilities, DeviceChannel, DeviceChannelData, DeviceDataEventArgs, ... |
| OcsFFT.Core/Devices/FileBackend.cs | 342 | FileBackend |
| OcsFFT.Core/Devices/IAcquisitionDevice.cs | 62 | IAcquisitionDevice, IDeviceChannelClockDomains |
| OcsFFT.Core/Devices/SimulationBackend.cs | 250 | SimulationBackend |
| OcsFFT.Core/Diagnostics/CrashWatch.cs | 179 | CrashWatch |
| OcsFFT.Core/Diagnostics/FlightRecorder.cs | 303 | FlightRecord, FlightRecorder |
| OcsFFT.Core/Diagnostics/ScopeDiag.cs | 239 | ScopeDiag |
| OcsFFT.Core/Education/LabCertificateAf4Engine.cs | 38 | LabCertificateAf4Engine |
| OcsFFT.Core/Education/LabEvidenceFile.cs | 270 | LabEvidenceFile |
| OcsFFT.Core/Education/LabExpansion.cs | 406 | EducationalRecipes, LabAssistantWarning, LabCapabilityRequirement, LabGating, LabReportExtras, LabSafetyProfile, ... |
| OcsFFT.Core/Education/LabJourney.cs | 537 | LabEvidenceAudit, LabEvidenceRow, LabEvidenceSource, LabEvidencedAnswer, LabJourney, LabJourneyEngine |
| OcsFFT.Core/Education/LabReport.cs | 272 | LabReport |
| OcsFFT.Core/Education/LabTemplate.cs | 692 | LabAnswer, LabGrade, LabGradeRow, LabGrader, LabStep, LabTemplate, ... |
| OcsFFT.Core/Enums.cs | 496 | BaudRates, BufferPresets, DataBitsMode, DataBitsModeExtensions, Direction, DirectionExtensions, ... |
| OcsFFT.Core/Errors.cs | 137 | ErrorMapper, UserError |
| OcsFFT.Core/Features/FeatureExtractor.cs | 71 | FeatureExtractor |
| OcsFFT.Core/Features/FeatureModels.cs | 120 | FeatureOptions, FeatureSet, FeatureValue |
| OcsFFT.Core/Features/HilbertFeatures.cs | 140 | HilbertFeatures |
| OcsFFT.Core/Features/SpectralFeatures.cs | 251 | SpectralFeatures |
| OcsFFT.Core/Features/TimeDomainFeatures.cs | 402 | TimeDomainFeatures |
| OcsFFT.Core/Fft/BoardFftReadoutGuard.cs | 169 | BoardFftReadoutGuard, BoardFftVerdict |
| OcsFFT.Core/Fft/Cwt8GAnalyzer.cs | 106 | Cwt8GAnalyzer |
| OcsFFT.Core/Fft/CwtAnalysis.cs | 205 | CwtAnalysis, CwtResult |
| OcsFFT.Core/Fft/CwtCrossWavelet.cs | 44 | CrossResult, CwtCrossWavelet |
| OcsFFT.Core/Fft/CwtProMarketAnalyzer.cs | 70 | CwtProMarketAnalyzer, CwtProResult, WaveletKind |
| OcsFFT.Core/Fft/CwtSynchrosqueeze.cs | 20 | CwtSynchrosqueeze |
| OcsFFT.Core/Fft/CwtTiledProcessor.cs | 37 | CwtTiledProcessor |
| OcsFFT.Core/Fft/CwtWaveletKernels.cs | 55 | CwtWaveletKernels |
| OcsFFT.Core/Fft/DistortionMetrics.cs | 322 | DistortionMetrics, ImdResult, SfdrResult, ThdPlusNResult |
| OcsFFT.Core/Fft/EmcAnalysis.cs | 703 | ChannelMath, CisprDetectorKind, EmcLimits, EmcUnits, LimitLine, LimitVerdict, ... |
| OcsFFT.Core/Fft/EresCsv.cs | 128 | EresCsv |
| OcsFFT.Core/Fft/FftEngine.cs | 360 | FftEngine |
| OcsFFT.Core/Fft/FftHarmonics.cs | 155 | FftHarmonic, FftHarmonics, HarmonicConfig |
| OcsFFT.Core/Fft/FftMetrics.cs | 457 | FftMetrics, FftMetricsConfig, FftMetricsResult, FftMetricsStatus |
| OcsFFT.Core/Fft/FftPeakDetector.cs | 223 | FftPeak, FftPeakDetector, PeakConfig, PeakMethod |
| OcsFFT.Core/Fft/FftaCapabilities.cs | 233 | FftaCapabilities, FftaFeature |
| OcsFFT.Core/Fft/FftaNative.cs | 596 | FftaBackendKind, FftaNative, FftaSession |
| OcsFFT.Core/Fft/HarmonicLimits.cs | 226 | HarmonicGate, HarmonicGateResult, HarmonicLimitTable, HarmonicVerdict, LimitStatus |
| OcsFFT.Core/Fft/PeakInterpolation.cs | 344 | InterpolationConfig, InterpolationMethod, PeakInterpolation |
| OcsFFT.Core/Fft/ScalogramProExport.cs | 55 | ScalogramProExport |
| OcsFFT.Core/Fft/SpectrumAnalyzer.cs | 911 | AmplitudeUnit, SpectrumAnalyzer, SpectrumResult |
| OcsFFT.Core/Fft/SpectrumAverager.cs | 188 | AveragingConfig, AveragingMethod, SpectrumAverager |
| OcsFFT.Core/Fft/SpectrumEditor.cs | 740 | IfftQualityReport, SpectrumEditDiff, SpectrumEditor |
| OcsFFT.Core/Fft/SpectrumExport.cs | 430 | SpectrumExport |
| OcsFFT.Core/Fft/SpectrumMarkers.cs | 588 | SpectrumDeltaReadout, SpectrumHold, SpectrumHoldKind, SpectrumMarker, SpectrumMarkerReadout, SpectrumMarkerSet, ... |
| OcsFFT.Core/Fft/SpectrumMask.cs | 338 | MaskShape, SpectrumMask |
| OcsFFT.Core/Fft/SpectrumPreprocess.cs | 79 | SpectrumPreprocess |
| OcsFFT.Core/Fft/SpectrumPresets.cs | 376 | Ip3Result, SnrResult, SpectrumPresets, Width3DbResult |
| OcsFFT.Core/Fft/SpectrumQualityPreprocess.cs | 134 | QualityCleanedSpectrum, SpectrumQualityPreprocess |
| OcsFFT.Core/Fft/SpectrumZoneMask.cs | 227 | SpectrumZoneMask, SpectrumZoneMaskResult, SpectrumZoneMaskSegment |
| OcsFFT.Core/Fft/StftAnalyzer.cs | 646 | PooledStft, StftAnalyzer, StftResult |
| OcsFFT.Core/Fft/StftStreamer.cs | 774 | StftStreamer |
| OcsFFT.Core/Fft/WelchPsd.cs | 335 | WelchPsd, WelchPsdResult |
| OcsFFT.Core/Fft/WelchPsdCaptureSnapshot.cs | 133 | WelchPsdCaptureSnapshot, WelchPsdCsv |
| OcsFFT.Core/Fft/WindowFunctions.cs | 553 | WindowFunctions, WindowKind, WindowParams |
| OcsFFT.Core/FrameDashboard.cs | 308 | FrameDashboard |
| OcsFFT.Core/Health/BaselineJson.cs | 217 | BaselineJson |
| OcsFFT.Core/Health/BatteryMetrics.cs | 92 | BatteryMetrics, OpenCircuitResult |
| OcsFFT.Core/Health/BusHealthMetrics.cs | 121 | BusHealthMetrics, CanSessionStats, CrossWindowEventBus, NavigationRequest |
| OcsFFT.Core/Health/DiodeMetrics.cs | 260 | DiodeIVCurve, DiodeMetrics, ShockleyFitResult |
| OcsFFT.Core/Health/HealthEvaluator.cs | 449 | HealthEvaluator |
| OcsFFT.Core/Health/HealthModels.cs | 127 | Baseline, BaselineConditions, Evidence, FeatureStat, HealthEvalOptions, HealthQualityContext, ... |
| OcsFFT.Core/Health/ImpedanceMetrics.cs | 381 | ImpedanceMetrics, RlcFitResult |
| OcsFFT.Core/History.cs | 96 | ISendHistory, SendHistory |
| OcsFFT.Core/HostIdentity.cs | 79 | HostIdentity |
| OcsFFT.Core/Inventory/PartsVaultEngine.cs | 1,604 | BomCheckReport, BomLineStatus, CategorySpecProfile, EngineeringValueParser, InventoryMovement, InventoryPartItem, ... |
| OcsFFT.Core/Json.cs | 448 | Json, JsonDict |
| OcsFFT.Core/LockMeter.cs | 147 | LockMeter, LockMeterReport |
| OcsFFT.Core/Logging.cs | 205 | Log, LogLevel, LogVerbosity, LogVerbosityExtensions |
| OcsFFT.Core/Motion/MotorMath.cs | 308 | DcLaw, MotorKind, ServoLaw, StepperLaw, StepperMode, StepperWiring |
| OcsFFT.Core/Motion/MotorPlanner.cs | 458 | MotorAllocation, MotorPin, MotorPlanner, MotorSlot |
| OcsFFT.Core/Motion/MotorWire.cs | 339 | MotorWire, MotorWireAction |
| OcsFFT.Core/Motor/MotorAnalysis.cs | 261 | OrderAnalysis, OrderRow, RpmAnalysis, RpmProfile |
| OcsFFT.Core/Motor/OrderWaterfall.cs | 186 | OrderWaterfall, OrderWaterfallResult, WaterfallBlock |
| OcsFFT.Core/NumericGuard.cs | 61 | NumericGuard |
| OcsFFT.Core/Performance.cs | 241 | HardwareCapabilities, PerformanceProfile, ProcessMemory |
| OcsFFT.Core/Pipeline/CrossLabSignalBus.cs | 156 | CrossLabBusSnapshot, CrossLabSignalBus |
| OcsFFT.Core/Pipeline/PipelineGraph.cs | 451 | ChartSinkNode, CircuitAfePipelineNode, FeatureExtractNode, LowPassFilterNode, NodeData, PipelineEdge, ... |
| OcsFFT.Core/Power/CurrentAnalysis.cs | 573 | CurrentAnalysis, CurrentAnalysisOptions, CurrentAnalysisResult, CurrentBurdenResult, CurrentInrushResult, CurrentStateSplitResult, ... |
| OcsFFT.Core/Power/EfficiencyAnalysis.cs | 118 | EfficiencyAnalysis, EfficiencyResult |
| OcsFFT.Core/Power/PolyPhaseAnalysis.cs | 269 | PolyPhaseAnalysis, PolyPhaseMetrics |
| OcsFFT.Core/Power/PowerAnalysis.cs | 394 | PowerAnalysis, PowerHarmonicRow, PowerMetrics |
| OcsFFT.Core/Power/PowerCaptureGuard.cs | 121 | PowerCaptureGuard |
| OcsFFT.Core/Power/PowerCompliance.cs | 198 | PowerCompliance |
| OcsFFT.Core/Power/PowerLaboratoryStreamProcessor.cs | 740 | PowerLaboratoryStreamConfiguration, PowerLaboratoryStreamKind, PowerLaboratoryStreamProcessor, PowerLaboratoryStreamSnapshot, PowerLaboratoryStreamStatus, PowerPolyphaseTopology |
| OcsFFT.Core/Power/PowerProfileStreamAccumulator.cs | 256 | PowerProfileStreamAccumulator, PowerProfileStreamState, PowerProfileStreamSummary |
| OcsFFT.Core/Power/PowerProfileStreamCompare.cs | 184 | PowerProfileStreamCompare, PowerProfileStreamCompareResult, PowerProfileStreamCompareRow |
| OcsFFT.Core/Power/PowerProfileTrace.cs | 89 | PowerProfileTrace, PowerProfileTraceBuilder |
| OcsFFT.Core/Power/PowerProfiler.cs | 522 | BatteryLife, PowerBand, PowerCompare, PowerCompareResult, PowerCompareRow, PowerProfile, ... |
| OcsFFT.Core/Power/PowerStreamProcessor.cs | 478 | PowerStreamBlockStatus, PowerStreamConfiguration, PowerStreamProcessor, PowerStreamSnapshot |
| OcsFFT.Core/Power/RegulatorMetrics.cs | 138 | RegulatorMetrics, RegulatorStartupResult |
| OcsFFT.Core/Power/SwitchingEventDetection.cs | 126 | SwitchingDetectedEvent, SwitchingDetectedPair, SwitchingEventDetection |
| OcsFFT.Core/Power/SwitchingPowerAnalysis.cs | 279 | SwitchingPairResult, SwitchingPowerAnalysis, SwitchingSampleWindow, SwitchingWindowResult |
| OcsFFT.Core/ProLabsCompletion.cs | 17 | ProLabsCompletion |
| OcsFFT.Core/Profile.cs | 316 | Profile, ProfileManager |
| OcsFFT.Core/Rf/Deembedding.cs | 439 | DeembedSweepResult, Deembedding, SoltCalibration, SoltErrorTerms, SoltStandards |
| OcsFFT.Core/Rf/RfAdvancedLabEngine.cs | 1,660 | BerSweepResult, CoherentDoaResult, FmcwRadarResult, LnaCirclePoint, LnaDesignResult, MemoryPolyDpdResult, ... |
| OcsFFT.Core/Rf/RfAnalogEquivalentsEngine.cs | 430 | EndToEndRfChainResult, FractionalNPllResult, PatchYagiSwrResult, RfAnalogEquivalentsEngine, RfMixerSpurResult, RfPaClassKind, ... |
| OcsFFT.Core/Rf/RfCalibrationUncertainty.cs | 264 | RfCalibrationUncertainty, VnaCalibrationBudget |
| OcsFFT.Core/Rf/RfChartGeometry.cs | 278 | RfChartGeometry, RfTrace, RfTraceKind, SmithMap, SmithPoint |
| OcsFFT.Core/Rf/RfDeepFrontierAndAnalogEngine.cs | 474 | CoupledMicrostripFilterResult, FmThresholdResult, LnaCirclesResult, OfdmChannelEstResult, RfDeepFrontierAndAnalogEngine, RisIsacResult, ... |
| OcsFFT.Core/Rf/RfFrontierEngine.cs | 411 | AnalogModPllResult, Nr5GAlamoutiResult, PmlFdtdAndMomResult, RfFrontierEngine, TouchstoneTrlResult |
| OcsFFT.Core/Rf/RfGapClosureEngine.cs | 474 | CodedOfdmSyncResult, FdtdAndSatelliteResult, MicrostripAndKurodaResult, RfGapClosureEngine, SoltAndMixedModeResult |
| OcsFFT.Core/Rf/RfLabEngine.cs | 2,343 | ArrayTaperKind, DoaMusicResult, DpdLinearizationResult, ImpedanceMatchResult, LinkBudgetResult, PhaseNoiseLeesonResult, ... |
| OcsFFT.Core/Rf/RfMeasurementRecord.cs | 429 | MeasurementConditions, RfMeasurementRecord, RfSweepStatistics, RfUncertainty, UncertaintyTerm |
| OcsFFT.Core/Rf/RfMetrics.cs | 583 | GroupDelayResult, RfMetrics, TdrResult |
| OcsFFT.Core/Rf/RfPhaseAA2FrontierEngine.cs | 477 | GnssSpecAnAndRayTraceResult, KlopfensteinAndSlottedGradeResult, MasonViaLnaAndClassFAa2ResultBridge, MasonViaLnaAndClassFResult, RadarCrtStap2dAndCispr17Result, RfPhaseAA2FrontierEngine, ... |
| OcsFFT.Core/Rf/RfPhaseAC2Engine.cs | 145 | MassiveMimoNomaAndAnalogPllAc2Result, Ofdm3gppChannelAndPaprAc2Result, RfPhaseAC2Engine |
| OcsFFT.Core/Rf/RfPhaseAD2DeepEngine.cs | 266 | DiffPcbBalunAndSmdAd2Result, MomAntennas77GHzRadarAndEmcAd2Result, RfPhaseAD2DeepEngine, Vna4PortMixedModeAndLoadPullAd2Result, Wireless5gNrOpticalAndSpurAd2Result |
| OcsFFT.Core/Rf/RfPhaseAE2OpenLabEngine.cs | 303 | BitByBit5gAndSsfmAe2Result, Fdtd2dSandboxAe2Result, MultiTargetCfarRadarAe2Result, RfPhaseAE2OpenLabEngine, VnaCalAnd2xThruAe2Result |
| OcsFFT.Core/Rf/RfPhaseAF2MasterLabEngine.cs | 239 | FdtdMatrixAndCommsCompareAf2Result, Radar2dEmcAndOpticalSsfmAf2Result, RfPhaseAF2MasterLabEngine, SmdE24AndTouchstoneVnaAf2Result |
| OcsFFT.Core/Rf/RfPhaseAG2ParametricEngine.cs | 273 | Configurable5gAndAnalogAg2Result, RfPhaseAG2ParametricEngine, UserTargetsRangeDopplerAg2Result, VnaSolt4StepWizardAg2Result |
| OcsFFT.Core/Rf/RfPhaseAH2ZeroGapEngine.cs | 170 | MimoWaterfillAndAmbiguityAh2Result, RfPhaseAH2ZeroGapEngine, TrlAndEdgeCoupledFilterAh2Result |
| OcsFFT.Core/Rf/RfPhaseS2Engine.cs | 342 | AnalogModulationBenchResult, MultiSectionAndSyncResult, RadarSarOtfsSemResult, RfAnalogEquivalentsS2Result, RfPhaseS2Engine, TwoPortSoltMuChannelResult |
| OcsFFT.Core/Rf/RfPhaseT2StandardEngine.cs | 400 | EndToEndDigitalLinkResult, OpticalFiberLinkResult, RadarCfarSfdrLayoutResult, RfPhaseT2StandardEngine, T2SmithElementKind, T2SmithStepElement, ... |
| OcsFFT.Core/Rf/RfPhaseU2Engine.cs | 303 | RadarAmbiguityOsCfarResult, RealTextPhysicalLinkResult, RfPhaseU2Engine, SuperhetTwoToneImd3Result |
| OcsFFT.Core/Rf/RfPhaseV2Engine.cs | 600 | AudioModemAndOtdrResult, CustomFdtdSParamResult, PcmDeltaAndFresnelResult, RealS2pLnaAndZeroIfResult, RfPhaseV2Engine, RfPreComplianceGerberResult, ... |
| OcsFFT.Core/Rf/RfPhaseW3Engine.cs | 697 | CompleteTransceiverResult, GmpDpdSarStapSdrResult, MultiStageCascadeSpurResult, PcbAndPracticalAntennaResult, RfPhaseW3Engine, VnaTouchstoneCalResult |
| OcsFFT.Core/Rf/RfPhaseX3Engine.cs | 595 | CisprEmcPreComplianceResult, FiberNlseAndItuPathResult, MicrowavePassiveDxfResult, RadarMicroDopplerOtfsResult, RfAnalogTwinX3Result, RfPhaseX3Engine, ... |
| OcsFFT.Core/Rf/RfPhaseY2SubLabsEngine.cs | 418 | BeamSquintAndCouplingResult, IsacAndOsCfarResult, LineCodeAndAnalogDemodResult, LnaStabilityAndTdrBounceResult, MultiSectionFiniteQMatchResult, RfPhaseY2SubLabsEngine, ... |
| OcsFFT.Core/Rf/RfPhaseZ2ResearchEngine.cs | 503 | AntennaRadomeMimoAndFfeResult, DoubleStubBodeFanoAndSmdResult, LnaNoiseGainVna12AndDohertyResult, PropagationLeoFecAndSuperhetResult, RfPhaseZ2ResearchEngine, SarRcmcTrackEwAndRadiatedEmcResult |
| OcsFFT.Core/Rf/RfStandardClosureEngine.cs | 371 | ArrayCouplingAndHybridBfResult, CircularWgAndSkinDepthResult, CoaxAndStandingWaveResult, JakesWaterFillScFdmaResult, LoadPullAndColpittsResult, RfStandardClosureEngine, ... |
| OcsFFT.Core/Rf/RfVnaCalibrationSession.cs | 825 | RfFrequencyMatch, RfVnaCalibrationSession, RfVnaTransmissionCalibration, VnaCalPoint, VnaCalStandard, VnaCalState, ... |
| OcsFFT.Core/Rf/RfVnaDesignComparison.cs | 410 | RfVnaDesignComparison, VnaComparisonMetric, VnaComparisonPoint, VnaComparisonReport, VnaComplianceBand |
| OcsFFT.Core/Rf/RfVnaErrorModel.cs | 495 | VnaCalibrationException, VnaErrorModel, VnaOnePortErrorTerms, VnaStandard, VnaTwoPortErrorTerms |
| OcsFFT.Core/Rf/RfVnaMeasurement.cs | 673 | RfVnaMeasurement, VnaAveraging, VnaMeasuredPoint, VnaMeasurementPath, VnaMeasurementResult, VnaRawCapture, ... |
| OcsFFT.Core/Rf/RfVnaProfile.cs | 374 | VnaCalibrationProfile, VnaCalibrationProfileFile, VnaProfilePoint |
| OcsFFT.Core/Rf/RfVnaSweepAxis.cs | 275 | RfVnaSweepAxis, VnaAxisPoint, VnaSweepAxis, VnaSweepSegment, VnaSweepSpacing |
| OcsFFT.Core/Rf/RfVnaSweepPlanner.cs | 247 | RfVnaSweepPlanner, VnaDeviceLimits, VnaSweepPlan, VnaSweepPoint |
| OcsFFT.Core/Rf/RfVnaTimeGating.cs | 383 | RfVnaTimeGating, VnaGateRequest, VnaGateResult, VnaGateShape, VnaGatingException |
| OcsFFT.Core/Rf/RfVnaTrlCalibration.cs | 559 | RfVnaTrlCalibration, TrlCalibrationException, TrlLineStandard, TrlMeasurementSet, TrlSolveResult |
| OcsFFT.Core/Rf/RfVnaTwoPortCorrection.cs | 156 | RfVnaTwoPortCorrection, VnaTwoPortCorrectionReport |
| OcsFFT.Core/Rf/RfVnaTwoPortSolver.cs | 488 | RfVnaTwoPortCalibration, VnaTwoPortCalPoint, VnaTwoPortSolveReport, VnaTwoPortSolvedPoint |
| OcsFFT.Core/Rf/SpectrumMetrics.cs | 161 | ObwResult, SpectrumMetrics |
| OcsFFT.Core/Rf/TouchstoneFile.cs | 907 | SParameterSet, TouchstoneDataFormat, TouchstoneFileOptions, TouchstoneFreqUnit, TouchstoneParseException, TouchstoneParser, ... |
| OcsFFT.Core/Robotics/KinematicsEngine.cs | 332 | DhLink, IkResult2Link, JointPair2Link, KinematicsEngine2Link, NLinkKinematics, Point2D |
| OcsFFT.Core/Robotics/PidControlAndTuning.cs | 278 | PidController, PidGains, SecondOrderPlant, StepMetrics, StepResponse, ZieglerNichols, ... |
| OcsFFT.Core/Robotics/RobotSafetyAndTelemetry.cs | 338 | IRobotSceneRenderer, NullRobotSceneRenderer, RobotFrame, RobotSafetyProfile, RobotStatusFlags, RobotTelemetryLog, ... |
| OcsFFT.Core/Robotics/RoboticsAdvancedLabEngine.cs | 1,326 | ArmDynamicsControllerKind, ArmDynamicsResult, DeltaRobotResult, DhFrameEntry, EkfSlamResult, MoveJvsMoveLResult, ... |
| OcsFFT.Core/Robotics/RoboticsAnalogEquivalentsEngine.cs | 334 | AnalogRoboticsSensorsResult, HydraulicAndSoftRobotResult, LuGreAndLineFollowerResult, MotorSvpwmThermalResult, RoboticsAnalogEquivalentsEngine, SimToRealRlResult |
| OcsFFT.Core/Robotics/RoboticsDeepFrontierAndAnalogEngine.cs | 302 | GraspAndStewartResult, HandEyeAndFieldbusResult, OpAmpHardwarePidResult, RgbdAprilTagResult, RoboticsDeepFrontierAndAnalogEngine, WorkcellIsoSsmResult |
| OcsFFT.Core/Robotics/RoboticsFrontierEngine.cs | 462 | IcpAndVioResult, JacobianSingularityResult, NmpcAvoidanceResult, RoboticsFrontierEngine, Ros2AndVendorExportResult, ZmpLipmWalkerResult |
| OcsFFT.Core/Robotics/RoboticsGapClosureEngine.cs | 713 | DwaMovingResult, IbvsServoResult, IlqrSwingUpResult, MclLocalizationResult, PoseGraphSlamResult, RoboticsGapClosureEngine, ... |
| OcsFFT.Core/Robotics/RoboticsLabWorldEngine.cs | 1,171 | ArFiducialTag, Arm6DofChainResult, IsoSafetyZoneKind, Manipulability6DofResult, MobilePathResult, PickPlaceKeyframe, ... |
| OcsFFT.Core/Robotics/RoboticsPhaseAD3DeepEngine.cs | 265 | AdaptiveImpedanceIso9283AndCodegenAd3Result, MechanismsParallelAndDriveAd3Result, NavSlamQuadAndSwarmAd3Result, RoboticsPhaseAD3DeepEngine, SensorsVisionEskfSafetyAd3Result |
| OcsFFT.Core/Robotics/RoboticsPhaseAE3OpenLabEngine.cs | 183 | Iso9283Cube30AndRos2PackAe3Result, MultiRobotTopologyAe3Result, RoboticsPhaseAE3OpenLabEngine, ZhangCalibAndIbvsLiveAe3Result |
| OcsFFT.Core/Robotics/RoboticsPhaseAF3MasterLabEngine.cs | 190 | CustomDhAndMotorThermalAf3Result, OfflineRos2AndUrdfAf3Result, RoboticsPhaseAF3MasterLabEngine, WristIbvsOpticalAndIso15066Af3Result |
| OcsFFT.Core/Robotics/RoboticsPhaseAG3ParametricEngine.cs | 186 | ArbitraryDhTableAg3Result, LiveSlamAndSwarmAg3Result, RoboticsPhaseAG3ParametricEngine |
| OcsFFT.Core/Robotics/RoboticsPhaseAH3ZeroGapEngine.cs | 618 | AckermannNav2Ah3Result, GeneralNLinkRneAh3Result, RoboticsPhaseAH3ZeroGapEngine, ZhangCalibSvdAh3Result |
| OcsFFT.Core/Robotics/RoboticsPhaseS2Engine.cs | 234 | AmclLidarAndPoseGraphResult, LineArenaAndImuResult, QuadSe3SafetyAndAnalogTeleopResult, RoboticsPhaseS2Engine, StepperMicrostepAnd7DofIkResult |
| OcsFFT.Core/Robotics/RoboticsPhaseT2StandardEngine.cs | 268 | IndustrialHartAndAnalogServoResult, Iso9283And13849AuditResult, LiveMobileArenaStepResult, RoboticsPhaseT2StandardEngine, SlamCostmapNavResult |
| OcsFFT.Core/Robotics/RoboticsPhaseU2Engine.cs | 263 | FullAnalogTachInaServoResult, InteractiveSlamSandboxResult, ParsedUrdfChainResult, RoboticsPhaseU2Engine, WallSegment2D |
| OcsFFT.Core/Robotics/RoboticsPhaseV2Engine.cs | 571 | AnalogBraitenbergRoverResult, DynamicUrdfJointSpec, FullDynamicUrdfResult, HBridgeAndQuadratureResult, IsoSafetyZonesAndKrlResult, LcpGraspAndWaveTeleopResult, ... |
| OcsFFT.Core/Robotics/RoboticsPhaseW4Engine.cs | 507 | DynamicDStarMultiRobotResult, Full6DofRneResult, IndustrialTcpWorkcellResult, MechanismAndSCurveResult, RobotVisionLabResult, RoboticsPhaseW4Engine |
| OcsFFT.Core/Robotics/RoboticsPhaseX4Engine.cs | 425 | ComplianceAndCSpaceResult, EightBranchIkResult, MechanismsAndHarmonicResult, RoboticsAnalogTwinX4Result, RoboticsPhaseX4Engine, SwarmAndBeginnerSensorsResult, ... |
| OcsFFT.Core/Robotics/RoboticsStandardClosureEngine.cs | 272 | AckermannMecanumQuatResult, HBridgeBatteryAndAnalogSensResult, HybridForcePositionResult, Iso9283AndEffectiveMassResult, LineFollowerArenaResult, RoboticsStandardClosureEngine |
| OcsFFT.Core/Robotics/TrajectoryGenerator.cs | 312 | CartesianTrajectory, JointTrajectory, SCurveProfile, TrapezoidalProfile |
| OcsFFT.Core/RxAggregator.cs | 164 | RxAggregator, RxBatch |
| OcsFFT.Core/SelfTest/AcPowerCancellationTests.cs | 50 | AcPowerCancellationTests |
| OcsFFT.Core/SelfTest/AmSidebandNyquistTests.cs | 100 | AmSidebandNyquistTests |
| OcsFFT.Core/SelfTest/AmplitudeGlideAndFilterGuardTests.cs | 78 | AmplitudeGlideAndFilterGuardTests |
| OcsFFT.Core/SelfTest/AnalysisCaptureIntegrityTests.cs | 205 | AnalysisCaptureIntegrityTests |
| OcsFFT.Core/SelfTest/BulkContractBatteryTests.cs | 269 | BulkContractBatteryTests |
| OcsFFT.Core/SelfTest/Can64Tests.cs | 76 | Can64Tests |
| OcsFFT.Core/SelfTest/CanMultiplexTests.cs | 121 | CanMultiplexTests |
| OcsFFT.Core/SelfTest/CaptureGapLedgerTests.cs | 577 | CaptureGapLedgerTests |
| OcsFFT.Core/SelfTest/CaptureSnapshotIntegrityTests.cs | 236 | CaptureSnapshotIntegrityTests |
| OcsFFT.Core/SelfTest/CaptureSparseEnvelopeTests.cs | 216 | CaptureSparseEnvelopeTests |
| OcsFFT.Core/SelfTest/CaptureTraceProjectionTests.cs | 115 | CaptureTraceProjectionTests |
| OcsFFT.Core/SelfTest/CaptureZoomRangeTests.cs | 87 | CaptureZoomRangeTests |
| OcsFFT.Core/SelfTest/ConditionedMetricTests.cs | 194 | ConditionedMetricTests |
| OcsFFT.Core/SelfTest/CostasQualityTests.cs | 187 | CostasQualityTests |
| OcsFFT.Core/SelfTest/DcOffsetContractTests.cs | 90 | DcOffsetContractTests |
| OcsFFT.Core/SelfTest/DecimationGeometryTests.cs | 182 | DecimationGeometryTests |
| OcsFFT.Core/SelfTest/DecodeTransportTests.cs | 323 | DecodeTransportTests |
| OcsFFT.Core/SelfTest/DecoderFleetTests.cs | 566 | DecoderFleetTests |
| OcsFFT.Core/SelfTest/DeepDecodeTests.cs | 777 | DeepDecodeTests |
| OcsFFT.Core/SelfTest/DeepMaskBlockTests.cs | 121 | DeepMaskBlockTests |
| OcsFFT.Core/SelfTest/DeepRingLossTests.cs | 234 | DeepRingLossTests |
| OcsFFT.Core/SelfTest/DerivedDomainAndTriggerIntegrityTests.cs | 79 | DerivedDomainAndTriggerIntegrityTests |
| OcsFFT.Core/SelfTest/DigitalWireTests.cs | 456 | DigitalWireTests |
| OcsFFT.Core/SelfTest/DspLabTests.cs | 2,132 | DspLabTests |
| OcsFFT.Core/SelfTest/EnvelopePyramidTests.cs | 138 | EnvelopePyramidTests |
| OcsFFT.Core/SelfTest/EresFilterTests.cs | 197 | EresFilterTests |
| OcsFFT.Core/SelfTest/FileReplayIntegrityTests.cs | 278 | FileReplayIntegrityTests |
| OcsFFT.Core/SelfTest/FileTriggerIntegrityTests.cs | 194 | FileTriggerIntegrityTests |
| OcsFFT.Core/SelfTest/FilteredNoiseRmsTests.cs | 87 | FilteredNoiseRmsTests |
| OcsFFT.Core/SelfTest/FiveFrontBatteryTests.cs | 162 | FiveFrontBatteryTests |
| OcsFFT.Core/SelfTest/FlightRecorderTests.cs | 120 | FlightRecorderTests |
| OcsFFT.Core/SelfTest/FmQualityTests.cs | 202 | FmQualityTests |
| OcsFFT.Core/SelfTest/FormatRackBatteryTests.cs | 97 | FormatRackBatteryTests |
| OcsFFT.Core/SelfTest/FrameDecoderAccountingTests.cs | 61 | FrameDecoderAccountingTests |
| OcsFFT.Core/SelfTest/GapAxisTests.cs | 369 | GapAxisTests |
| OcsFFT.Core/SelfTest/ImpedanceDividerTests.cs | 105 | ImpedanceDividerTests |
| OcsFFT.Core/SelfTest/LabExpansionPhaseATests.cs | 379 | LabExpansionPhaseATests |
| OcsFFT.Core/SelfTest/LabExpansionPhaseBTests.cs | 205 | LabExpansionPhaseBTests |
| OcsFFT.Core/SelfTest/LabExpansionPhaseCTests.cs | 359 | LabExpansionPhaseCTests |
| OcsFFT.Core/SelfTest/LabExpansionPhaseDTests.cs | 242 | LabExpansionPhaseDTests |
| OcsFFT.Core/SelfTest/LabExpansionPhaseEFTests.cs | 282 | LabExpansionPhaseEFTests |
| OcsFFT.Core/SelfTest/LabJourneyTests.cs | 479 | LabJourneyTests |
| OcsFFT.Core/SelfTest/LazyCaptureIntegrityTests.cs | 215 | LazyCaptureIntegrityTests |
| OcsFFT.Core/SelfTest/LiveEnvelopeIndexTests.cs | 695 | LiveEnvelopeIndexTests |
| OcsFFT.Core/SelfTest/LiveIngestBufferTests.cs | 743 | LiveIngestBufferTests |
| OcsFFT.Core/SelfTest/LockQualityTests.cs | 235 | LockQualityTests |
| OcsFFT.Core/SelfTest/LogicBoardProfileTests.cs | 267 | LogicBoardProfileTests |
| OcsFFT.Core/SelfTest/LogicPresetLawTests.cs | 99 | LogicPresetLawTests |
| OcsFFT.Core/SelfTest/LoopGridTests.cs | 241 | LoopGridTests |
| OcsFFT.Core/SelfTest/LoopSeamLawTests.cs | 56 | LoopSeamLawTests |
| OcsFFT.Core/SelfTest/LosslessCaptureTests.cs | 868 | LosslessCaptureTests |
| OcsFFT.Core/SelfTest/MathOpBatteryTests.cs | 143 | MathOpBatteryTests |
| OcsFFT.Core/SelfTest/MsoDepthIntegrityTests.cs | 126 | MsoDepthIntegrityTests |
| OcsFFT.Core/SelfTest/MsoExportIntegrityTests.cs | 61 | MsoExportIntegrityTests |
| OcsFFT.Core/SelfTest/MsoFileIntegrityTests.cs | 281 | MsoFileIntegrityTests |
| OcsFFT.Core/SelfTest/MsoFreshCaptureIntegrityTests.cs | 58 | MsoFreshCaptureIntegrityTests |
| OcsFFT.Core/SelfTest/MsoLiveNumericIntegrityTests.cs | 206 | MsoLiveNumericIntegrityTests |
| OcsFFT.Core/SelfTest/MsoNumericIntegrityTests.cs | 360 | MsoNumericIntegrityTests |
| OcsFFT.Core/SelfTest/MsoOutputSpanIntegrityTests.cs | 112 | MsoOutputSpanIntegrityTests |
| OcsFFT.Core/SelfTest/MsoSidebandIntegrityTests.cs | 69 | MsoSidebandIntegrityTests |
| OcsFFT.Core/SelfTest/MsoTapIntegrityTests.cs | 95 | MsoTapIntegrityTests |
| OcsFFT.Core/SelfTest/MsoTimebaseIntegrityTests.cs | 384 | MsoTimebaseIntegrityTests |
| OcsFFT.Core/SelfTest/NextGenAnalogEngineTests.cs | 10,366 | NextGenAnalogEngineTests |
| OcsFFT.Core/SelfTest/NoiseFilterBatteryTests.cs | 152 | NoiseFilterBatteryTests |
| OcsFFT.Core/SelfTest/NumericGuardContractTests.cs | 83 | NumericGuardContractTests |
| OcsFFT.Core/SelfTest/PartsVaultTests.cs | 125 | PartsVaultTests |
| OcsFFT.Core/SelfTest/PatternTruthLawTests.cs | 79 | PatternTruthLawTests |
| OcsFFT.Core/SelfTest/PeelerLockTests.cs | 190 | PeelerLockTests |
| OcsFFT.Core/SelfTest/ProfilerCancellationTests.cs | 52 | ProfilerCancellationTests |
| OcsFFT.Core/SelfTest/PyramidCaptureTests.cs | 280 | PyramidCaptureTests |
| OcsFFT.Core/SelfTest/PyramidIntegrityTests.cs | 233 | PyramidIntegrityTests |
| OcsFFT.Core/SelfTest/PyramidQueryTests.cs | 231 | PyramidQueryTests |
| OcsFFT.Core/SelfTest/PyramidSlotTests.cs | 248 | PyramidSlotTests |
| OcsFFT.Core/SelfTest/RateCounterAndOutputRackTests.cs | 76 | RateCounterAndOutputRackTests |
| OcsFFT.Core/SelfTest/RawAdcCapturePumpTests.cs | 103 | RawAdcCapturePumpTests |
| OcsFFT.Core/SelfTest/RawAdcJournalTests.cs | 152 | RawAdcJournalTests |
| OcsFFT.Core/SelfTest/RecorderWritePumpTests.cs | 181 | RecorderWritePumpTests |
| OcsFFT.Core/SelfTest/ReferenceLifecycleIntegrityTests.cs | 161 | ReferenceLifecycleIntegrityTests |
| OcsFFT.Core/SelfTest/ReferenceReadIntegrityTests.cs | 88 | ReferenceReadIntegrityTests |
| OcsFFT.Core/SelfTest/RfArefHighFreqTests.cs | 81 | RfArefHighFreqTests |
| OcsFFT.Core/SelfTest/RfAuditClosureTests.cs | 593 | RfAuditClosureTests |
| OcsFFT.Core/SelfTest/RfAuditRegressionTests.cs | 146 | RfAuditRegressionTests |
| OcsFFT.Core/SelfTest/RfCalibrationUncertaintyTests.cs | 154 | RfCalibrationUncertaintyTests |
| OcsFFT.Core/SelfTest/RfLabCurriculumTests.cs | 169 | RfLabCurriculumTests |
| OcsFFT.Core/SelfTest/RfTouchstoneAuditTests.cs | 392 | RfTouchstoneAuditTests |
| OcsFFT.Core/SelfTest/RfUncertaintyTests.cs | 135 | RfUncertaintyTests |
| OcsFFT.Core/SelfTest/RfVnaChartTests.cs | 180 | RfVnaChartTests |
| OcsFFT.Core/SelfTest/RfVnaDesignCompareTests.cs | 129 | RfVnaDesignCompareTests |
| OcsFFT.Core/SelfTest/RfVnaEndToEndTests.cs | 153 | RfVnaEndToEndTests |
| OcsFFT.Core/SelfTest/RfVnaProfileTests.cs | 138 | RfVnaProfileTests |
| OcsFFT.Core/SelfTest/RfVnaSweepAxisTests.cs | 186 | RfVnaSweepAxisTests |
| OcsFFT.Core/SelfTest/RfVnaTests.cs | 631 | RfVnaTests |
| OcsFFT.Core/SelfTest/RfVnaTimeGatingTests.cs | 376 | RfVnaTimeGatingTests |
| OcsFFT.Core/SelfTest/RfVnaTrlTests.cs | 346 | RfVnaTrlTests |
| OcsFFT.Core/SelfTest/RfVnaTwoPortTests.cs | 286 | RfVnaTwoPortTests |
| OcsFFT.Core/SelfTest/ScopeSessionAuditTests.cs | 674 | ScopeSessionAuditTests |
| OcsFFT.Core/SelfTest/ScopeSessionLogTests.cs | 162 | ScopeSessionLogTests |
| OcsFFT.Core/SelfTest/ScpiClientTests.cs | 285 | ScpiClientTests |
| OcsFFT.Core/SelfTest/SeamGridAndCycleGuardTests.cs | 97 | SeamGridAndCycleGuardTests |
| OcsFFT.Core/SelfTest/SeamGridBatteryTests.cs | 106 | SeamGridBatteryTests |
| OcsFFT.Core/SelfTest/SeamRunsTests.cs | 107 | SeamRunsTests |
| OcsFFT.Core/SelfTest/SeamSafeRowsTests.cs | 130 | SeamSafeRowsTests |
| OcsFFT.Core/SelfTest/SelfTestCases.cs | 48,944 | AccuracyTests, AdcSampleTimeTests, AdvancedTriggerTests, AgentV14NewLogicTests, AggregatorTests, AppendPointCapTests, ... |
| OcsFFT.Core/SelfTest/SelfTestHost.cs | 854 | SelfTestHost, SelfTestResult, TestSectionMapTests |
| OcsFFT.Core/SelfTest/SequencerIsolatedTests.cs | 61 | SequencerIsolatedSuite, SequencerIsolatedTests |
| OcsFFT.Core/SelfTest/SequencerProMarketTests.cs | 94 | SequencerProMarketTests |
| OcsFFT.Core/SelfTest/SignalLabMathContractTests.cs | 74 | SignalLabMathContractTests |
| OcsFFT.Core/SelfTest/SpectrumSynthesizerCoherenceTests.cs | 114 | SpectrumSynthesizerCoherenceTests |
| OcsFFT.Core/SelfTest/StatsFormatTests.cs | 55 | StatsFormatTests |
| OcsFFT.Core/SelfTest/SweepBatteryTests.cs | 163 | SweepBatteryTests |
| OcsFFT.Core/SelfTest/SweepConstructorGuardTests.cs | 57 | SweepConstructorGuardTests |
| OcsFFT.Core/SelfTest/SweepPhaseOriginTests.cs | 75 | SweepPhaseOriginTests |
| OcsFFT.Core/SelfTest/SwitchingPowerTests.cs | 78 | SwitchingPowerTests |
| OcsFFT.Core/SelfTest/TouchstoneOnePortTests.cs | 126 | TouchstoneOnePortTests |
| OcsFFT.Core/SelfTest/TriggerFeasibilityTests.cs | 35 | TriggerFeasibilityTests |
| OcsFFT.Core/SelfTest/TriggeredDecimationTests.cs | 222 | TriggeredDecimationTests |
| OcsFFT.Core/SelfTest/VnaScpiDialectTests.cs | 303 | VnaScpiDialectTests |
| OcsFFT.Core/SelfTest/VnaSweepTypeTests.cs | 270 | VnaSweepTypeTests |
| OcsFFT.Core/SelfTest/WelchPsdTests.cs | 268 | WelchPsdTests |
| OcsFFT.Core/SelfTest/ZoneTriggerSafetyTests.cs | 190 | ZoneTriggerSafetyTests |
| OcsFFT.Core/SerialTap.cs | 248 | SerialLineTap, SerialTapMode, SerialTapSource |
| OcsFFT.Core/Settings.cs | 601 | AppConfig, AppearanceSettings, CommandSettings, EnfBoardSettings, EnfDataTransport, LicenseSettings, ... |
| OcsFFT.Core/Signals/AcquisitionProvenance.cs | 471 | AcquisitionProvenance, SampleRepresentation, SpectrumEligibility, SpectrumEligibilityVerdict, WireFamily |
| OcsFFT.Core/Signals/AdvancedTrigger.cs | 413 | AcCoupledPairedStreamTrigger, AcCoupledStreamTrigger, EdgeStreamTrigger, IStreamTrigger, PulseCondition, RuntDirection, ... |
| OcsFFT.Core/Signals/AnalogActiveLabEngine.cs | 1,131 | ActiveCircuitConfig, ActiveCircuitResult, ActiveCircuitTopology, AnalogActiveLabEngine, ImpedanceAnalyzerResult, NetworkPolarResult, ... |
| OcsFFT.Core/Signals/AnalogDigitalPhaseAB3Engine.cs | 330 | AnalogDigitalPhaseAB3Engine, CircuitsPowerAndConvertersAb3Result, ControlLeadLagAndKurtogramAb3Result, DigitalLogicBusAndProbeAb3Result, SemiconductorIcAndGmIdAb3Result |
| OcsFFT.Core/Signals/AnalogDigitalPhaseAC3Engine.cs | 201 | AnalogDigitalPhaseAC3Engine, AnalogNoiseAndLoopCompAc3Result, MotorTestsBatteryAndBusAc3Result |
| OcsFFT.Core/Signals/ArbEditStack.cs | 143 | ArbEditEntry, ArbEditStack |
| OcsFFT.Core/Signals/ArbEditorSession.cs | 156 | ArbEditorChannelData, ArbEditorSession |
| OcsFFT.Core/Signals/ArbTableOps.cs | 433 | ArbTableOps |
| OcsFFT.Core/Signals/ArbitrarySignal.cs | 81 | ArbitrarySignal |
| OcsFFT.Core/Signals/AutoSetPlan.cs | 377 | AutoSet, AutoSetPlan |
| OcsFFT.Core/Signals/BitGuideCoverage.cs | 267 | BitGuideCoverage, EnfBitCellEvidence, EnfBitGuideEntry |
| OcsFFT.Core/Signals/BoardSpiDecodePlan.cs | 81 | BoardSpiDecodePlan |
| OcsFFT.Core/Signals/BpskLink.cs | 374 | BpskLink, BpskLinkResult |
| OcsFFT.Core/Signals/CaptureFileReader.cs | 265 | CaptureFileHeader, CaptureFileHeaderWriter, CaptureFileReader |
| OcsFFT.Core/Signals/CaptureToRecipe.cs | 91 | CaptureToRecipe |
| OcsFFT.Core/Signals/CircuitLabEngine.cs | 1,130 | CircuitBodeResult, CircuitLabEngine, CircuitMeasuredComparison, CircuitOutputNode, CircuitSimulationResult, CircuitSpec, ... |
| OcsFFT.Core/Signals/ClassicFilterDesign.cs | 1,215 | ClassicFilterDesign, FilterPassType, ParksMcClellanResult, SosFilter, SosFilterState, SosFrequencyResponse |
| OcsFFT.Core/Signals/ConditionedMetricFloor.cs | 232 | ConditionedMetricFloor, ConditionedMetricFloorReport |
| OcsFFT.Core/Signals/ControlSystemLabEngine.cs | 791 | ControlLabConfig, ControlLabResult, ControlLoopKind, ControlPlantPreset, ControlSystemLabEngine |
| OcsFFT.Core/Signals/CorrelationMath.cs | 268 | CoherenceResult, CorrelationMath, CorrelationResult |
| OcsFFT.Core/Signals/CursorMath.cs | 95 | CursorMath |
| OcsFFT.Core/Signals/DacClock.cs | 785 | DacClock, DacClockPlan, PointSelection, WaveShapeKind |
| OcsFFT.Core/Signals/DecimationGeometry.cs | 116 | DecimationGeometry |
| OcsFFT.Core/Signals/DecodeSourceArbiter.cs | 404 | DecodeSource, DecodeSourceArbiter, DecodeSourceDecision, ReadingKind |
| OcsFFT.Core/Signals/DecodeViewSet.cs | 305 | DecodeView, DecodeViewState, DecodeViewSwitch, TimingEvidence, TimingRun, TimingView, ... |
| OcsFFT.Core/Signals/DecoderFleet.cs | 452 | BitCell, DecodeBudget, DecoderFleet, HwDecodeTier, HwDecoderEntry, HwProtocols |
| OcsFFT.Core/Signals/Decoders/CanFdWireDecoder.cs | 804 | CanFdWire, CanFdWireDecoder |
| OcsFFT.Core/Signals/Decoders/CanWireDecoder.cs | 516 | CanWire, CanWireDecoder |
| OcsFFT.Core/Signals/Decoders/CommandChecksum.cs | 128 | CommandChecksum, CommandChecksumKind |
| OcsFFT.Core/Signals/Decoders/DecodeTrigger.cs | 195 | DecodeTrigger, DecodeTriggerMatch, DecodeTriggerProtocol |
| OcsFFT.Core/Signals/Decoders/DecoderDisplayOrder.cs | 79 | DecoderDisplayOrder |
| OcsFFT.Core/Signals/Decoders/DecoderRoundTrip.cs | 205 | DecoderRoundTrip, RoundTripVerdict |
| OcsFFT.Core/Signals/Decoders/DmxDecoder.cs | 483 | DmxDecoder |
| OcsFFT.Core/Signals/Decoders/I2cBytes.cs | 348 | I2cBytes, I2cItem |
| OcsFFT.Core/Signals/Decoders/I2cDecoder.cs | 157 | I2cDecoder |
| OcsFFT.Core/Signals/Decoders/I2sDecoder.cs | 291 | I2sDecoder |
| OcsFFT.Core/Signals/Decoders/IDecoder.cs | 656 | ActivityDecoder, CountedWarning, DecoderAnnotation, DecoderConfig, DecoderPin, DecoderResult, ... |
| OcsFFT.Core/Signals/Decoders/JtagDecoder.cs | 426 | JtagDecoder |
| OcsFFT.Core/Signals/Decoders/LinDecoder.cs | 595 | Lin, LinDecoder |
| OcsFFT.Core/Signals/Decoders/LinSyncBaud.cs | 296 | LinSyncBaud, Measurement |
| OcsFFT.Core/Signals/Decoders/ManchesterDecoder.cs | 312 | ManchesterDecoder |
| OcsFFT.Core/Signals/Decoders/ModbusDecoder.cs | 699 | Modbus, ModbusAsciiDecoder, ModbusRtuDecoder |
| OcsFFT.Core/Signals/Decoders/NecIrDecoder.cs | 418 | NecIrDecoder |
| OcsFFT.Core/Signals/Decoders/ObservedClockBitGuide.cs | 66 | ObservedClockBitGuide |
| OcsFFT.Core/Signals/Decoders/OneWireDecoder.cs | 317 | OneWire, OneWireDecoder |
| OcsFFT.Core/Signals/Decoders/ParallelBusDecoder.cs | 351 | ParallelBusDecoder |
| OcsFFT.Core/Signals/Decoders/ProtocolTrigger.cs | 130 | ProtocolHit, ProtocolTrigger |
| OcsFFT.Core/Signals/Decoders/Ps2Decoder.cs | 289 | Ps2Decoder |
| OcsFFT.Core/Signals/Decoders/SeamRuns.cs | 112 | SeamRuns |
| OcsFFT.Core/Signals/Decoders/SeamSafeRows.cs | 194 | SeamSafeRows, SeamSafeVerdict |
| OcsFFT.Core/Signals/Decoders/SmbusDecoder.cs | 508 | SmbusDecoder |
| OcsFFT.Core/Signals/Decoders/SpiDecoder.cs | 1,058 | SpiDecoder |
| OcsFFT.Core/Signals/Decoders/UartBytes.cs | 614 | UartByte, UartBytes, UartFrameDrops |
| OcsFFT.Core/Signals/Decoders/UartDecoder.cs | 208 | UartDecoder |
| OcsFFT.Core/Signals/DeepDecodePlanner.cs | 558 | DecodeScope, DecodeWindow, DeepDecodePlan, DeepDecodePlanner |
| OcsFFT.Core/Signals/DeepMeasure.cs | 725 | DeepCycle, DeepMeasure, DeepMeasureResult |
| OcsFFT.Core/Signals/DigitalBusGenerator.cs | 181 | DigitalBusGenerator, DigitalBusPattern |
| OcsFFT.Core/Signals/DigitalGenerators.cs | 160 | PatternGenerator, PwmGenerator |
| OcsFFT.Core/Signals/DigitalTrigger.cs | 336 | BusPatternMode, BusPatternTrigger, DigitalEdgeTrigger, IWordSource, IWordStreamTrigger, TriggeredWordAcquisition, ... |
| OcsFFT.Core/Signals/DiskLogger.cs | 196 | DiskLogger |
| OcsFFT.Core/Signals/DmmAnalysis.cs | 170 | DmmAnalysis, DmmReading |
| OcsFFT.Core/Signals/DrainStageProfiler.cs | 104 | DrainStageProfiler |
| OcsFFT.Core/Signals/DspAnalogEquivalentsEngine.cs | 677 | AnalogIcDesignResult, AnalogOscillatorPllResult, DcDcAndAnalogPidResult, DspAnalogEquivalentsEngine, HybridSpiceResult, InstrumentationBridgeResult, ... |
| OcsFFT.Core/Signals/DspDeepFrontierAndAnalogEngine.cs | 626 | CisprEmcResult, DatasetAndCubeExportResult, DspDeepFrontierAndAnalogEngine, GumUncertaintyResult, KoopmanCbfResult, LinearRegulatorThermalResult, ... |
| OcsFFT.Core/Signals/DspFrontierEngine.cs | 647 | AdmmBasisPursuitResult, DspFrontierEngine, GraphSignalResult, NonlinearCircuitKind, NonlinearSpiceResult, NyquistRootLocusResult, ... |
| OcsFFT.Core/Signals/DspGapClosureEngine.cs | 866 | DspGapClosureEngine, FastIcaResult, SpiceMnaResult, UkfParticleFilterResult |
| OcsFFT.Core/Signals/DspLabAdvancedEngine.cs | 927 | DspLabAdvancedEngine, FilterHardwareMetrics, FilterSpecEstimate, GoertzelToneResult, SandboxPipelineConfig, SandboxPipelineResult, ... |
| OcsFFT.Core/Signals/DspPhaseAA1FrontierEngine.cs | 476 | ConvStepperAndRocResult, DspPhaseAA1FrontierEngine, FpgaCsdGrayFifoResult, Ieee10InteractiveBenchResult, LdoFlybackAndFocMotorResult, UkfParticleAndFastIcaResult |
| OcsFFT.Core/Signals/DspPhaseAB2StandardEngine.cs | 405 | AdaptiveArrayAndEdgeAb2Result, AudioBiomedAndFpgaAb2Result, DspPhaseAB2StandardEngine, FilterAndAnalogLadderAb2Result, Ieee1241FullHistAndEmDAb2Result, SignalsSystemsAb2Result |
| OcsFFT.Core/Signals/DspPhaseAC2Engine.cs | 335 | DspPhaseAC2Engine, DualDiracJitterAndCycloAc2Result, OverlapBlockAnd2dSignalsAc2Result, SpeechHrtfEmgAndSystolicAc2Result, WaveletDenoiseAndMatchedAc2Result |
| OcsFFT.Core/Signals/DspPhaseAD1DeepEngine.cs | 388 | ControlHInfAndPhasePortraitAd1Result, DspPhaseAD1DeepEngine, MultiRateCeemdanAnd2dAd1Result, PowerAndAnalogStageAd1Result, RtlSimAndDataConvertersAd1Result, SpeechCodecKlippelAndIcaAd1Result |
| OcsFFT.Core/Signals/DspPhaseAE1OpenLabEngine.cs | 378 | Adc1057AndRoomModeAe1Result, DspPhaseAE1OpenLabEngine, OpenSignalAndTransferAe1Result, Radon2dAndEmdAe1Result, VerilogRtlEvalAe1Result |
| OcsFFT.Core/Signals/DspPhaseAF1MasterLabEngine.cs | 398 | CartPoleSignalMlAnd4fAf1Result, DspPhaseAF1MasterLabEngine, MultiLineVerilogAndCmosVtcAf1Result, MultiNodeMnaMonteCarloAf1Result, QuantizedFilterAndSweptSpecAf1Result, SignalsFlipSlideAndAnalogOpAmpAf1Result |
| OcsFFT.Core/Signals/DspPhaseAG1ParametricEngine.cs | 422 | ArbitraryTransferAg1Result, CsvSignalMlAg1Result, DspPhaseAG1ParametricEngine, GeneralMultiNodeMnaAg1Result, Image2dFftAnd4fAg1Result |
| OcsFFT.Core/Signals/DspPhaseAH1ZeroGapEngine.cs | 457 | DspPhaseAH1ZeroGapEngine, Ieee1241And1459PowerAh1Result, PanTompkinsWaveletAh1Result, PartialFractionRocAh1Result, TestbenchCdcMtbfAh1Result, TrueNxNMnaAh1Result |
| OcsFFT.Core/Signals/DspPhaseS2Engine.cs | 489 | DspAnalogEquivalentsS2Result, DspPhaseS2Engine, GspAndSystolicRtlResult, Image2dDspResult, InteractiveBreadboardDmmResult, MultirateWienerEegResult, ... |
| OcsFFT.Core/Signals/DspPhaseT2StandardEngine.cs | 393 | ControlRootLocusAnalogDigitalResult, DigitalHazardAndVcdResult, DspPhaseT2StandardEngine, MnaBranchElement, MnaSolverResult, PowerElectronicsIeee519Result |
| OcsFFT.Core/Signals/DspPhaseU2Engine.cs | 312 | AdcCalibrationIeee1241Result, DcDcConverterResult, DcDcConverterTopology, DspPhaseU2Engine, Image2dMoireFilterResult, NyquistAndBacklashResult |
| OcsFFT.Core/Signals/DspPhaseV2Engine.cs | 494 | BearingAndPowerQualityResult, ConvolutionAndFourierResult, DspPhaseV2Engine, LmsSystemIdAndScBiquadResult, MultiStageTempSweepResult, PelgromMismatchResult, ... |
| OcsFFT.Core/Signals/DspPhaseW2Engine.cs | 909 | Acoustic2dAndSstResult, BlockDiagramSimResult, BreadboardComponentNode, CustomSchematicMnaResult, DspPhaseW2Engine, DtftAndSincResult, ... |
| OcsFFT.Core/Signals/DspPhaseX2Engine.cs | 762 | AnalogTwinX2Result, DigitalLogicSuiteResult, DspPhaseX2Engine, FixedPointCycleAuditResult, MultiratePolyphaseQmfResult, SignalTheoremsResult, ... |
| OcsFFT.Core/Signals/DspPhaseY1SubLabsEngine.cs | 531 | ActiveQPointAndOpAmpResult, AnalogSallenKeyFilterResult, ControlRouthNyquistResult, DspPhaseY1SubLabsEngine, FpgaVcdAndResourceResult, Ieee1241AdcAuditResult, ... |
| OcsFFT.Core/Signals/DspPhaseZ1ResearchEngine.cs | 670 | BiomedDrLAndBearingOrderResult, DigitalSiProtocolAndTiAdcResult, DspPhaseZ1ResearchEngine, NonlinearControlAndSmithPredResult, SemiconductorCurveAndSvpwmResult, SosQuantAndSignalsRocResult, ... |
| OcsFFT.Core/Signals/DspStandardClosureEngine.cs | 568 | BreadboardSafetyResult, ControlRouthAckermannResult, DigitalLogicTrainerResult, DspStandardClosureEngine, Electronics123BenchResult, EquirippleAndFixedIirResult, ... |
| OcsFFT.Core/Signals/DualChannelSource.cs | 337 | DualChannelSource |
| OcsFFT.Core/Signals/EdgeTrigger.cs | 421 | CoupledEdgeDetector, EdgeTrigger, TriggerCoupling, TriggerEdge |
| OcsFFT.Core/Signals/EresFilter.cs | 172 | EresFilter, EresResult, EresRun |
| OcsFFT.Core/Signals/ExpressionEvaluator.cs | 779 | CompiledExpression, ExpressionEvaluator, Node |
| OcsFFT.Core/Signals/FaultInjection.cs | 246 | FaultInjectionSource |
| OcsFFT.Core/Signals/FilterCoefficientExporter.cs | 395 | ExportTarget, FilterCoefficientExporter, FilterExportOptions, FixedPointFormat, FixedRoundMode |
| OcsFFT.Core/Signals/FilterDesign.cs | 626 | BiquadDesign, FirDesign, RationalFilter |
| OcsFFT.Core/Signals/FilterVerifier.cs | 267 | FilterVerificationOptions, FilterVerificationResult, FilterVerifier |
| OcsFFT.Core/Signals/FilteredSource.cs | 144 | FilteredSource |
| OcsFFT.Core/Signals/FiniteGuard.cs | 57 | FiniteGuard |
| OcsFFT.Core/Signals/FpgaMixedSignalEngine.cs | 1,436 | CicDesignConfig, CicDesignResult, CordicConfig, CordicSimResult, DdcChainConfig, DdcChainResult, ... |
| OcsFFT.Core/Signals/FraAnalyzer.cs | 230 | FraAnalyzer, FraPoint, FraResult, FraStep |
| OcsFFT.Core/Signals/HardwareDecode.cs | 1,048 | DigitalWireBudget, HardwareDecodeTwin, HwDecodeConfig, HwDecodeFrame, HwFrameCodec, HwFrameKind, ... |
| OcsFFT.Core/Signals/IeeeDspStandardsEngine.cs | 1,626 | Ieee1241AdcResult, Ieee754ArithmeticResult, IeeeDspStandardsEngine, PulseEyeAdaptiveResult, SpectralEstimationResult, TimeFreqAdvancedResult |
| OcsFFT.Core/Signals/IeeePulseMetrics.cs | 2,070 | DspConditionMode, IeeeCycleRecord, IeeeDualChannelReport, IeeePulseMetrics, IeeePulseReport, IeeeReferenceMode, ... |
| OcsFFT.Core/Signals/ImpedanceDivider.cs | 68 | ImpedanceDivider |
| OcsFFT.Core/Signals/ImpedanceMath.cs | 230 | Impedance, ImpedanceMath |
| OcsFFT.Core/Signals/IqSignal.cs | 250 | IqSignal |
| OcsFFT.Core/Signals/Jitter8GAnalyzer.cs | 233 | Jitter8GAnalyzer, Jitter8GProgress, JitterCapability |
| OcsFFT.Core/Signals/JitterAnalysis.cs | 781 | DualDiracReport, EyeDiagram, EyeResult, JitterClockRecovery, JitterDemo, TieAnalysis, ... |
| OcsFFT.Core/Signals/JitterCdrPllReal.cs | 62 | JitterCdrPllReal, PllState |
| OcsFFT.Core/Signals/JitterComplianceEngine.cs | 62 | ComplianceSpec, JitterComplianceEngine |
| OcsFFT.Core/Signals/JitterDecomposition.cs | 270 | JitterDecomposition, JitterSplit |
| OcsFFT.Core/Signals/JitterDeembedding.cs | 63 | JitterDeembedding, SParam |
| OcsFFT.Core/Signals/JitterEqualizer.cs | 54 | JitterEqualizer |
| OcsFFT.Core/Signals/JitterInteractiveMask.cs | 65 | InteractiveMask |
| OcsFFT.Core/Signals/JitterMaskRenderer.cs | 66 | JitterMaskRenderer, MaskPolygon |
| OcsFFT.Core/Signals/JitterProDetailed.cs | 38 | JitterProDetailed |
| OcsFFT.Core/Signals/JitterProMarketAnalyzer.cs | 115 | CdrPll, JitterMarketSpec, JitterProMarketAnalyzer |
| OcsFFT.Core/Signals/LabCurriculumEngine.cs | 491 | AcademicTierKind, GuidedLabExperiment, LabCurriculumEngine, LabDomainKind, LabGradingResult, MonteCarloEnvelopeResult |
| OcsFFT.Core/Signals/LaneMeasurements.cs | 842 | LaneMeasurementReport, LaneMeasurements |
| OcsFFT.Core/Signals/LaneRules.cs | 264 | LaneRules |
| OcsFFT.Core/Signals/LazyTriggerScan.cs | 78 | LazyTriggerScan |
| OcsFFT.Core/Signals/LinearSystemSim.cs | 212 | LinearSystem2, SystemMetrics |
| OcsFFT.Core/Signals/ListSweepGenerator.cs | 129 | ListSweepGenerator |
| OcsFFT.Core/Signals/LivePlayPump.cs | 437 | LivePlayBlock, LivePlayPump |
| OcsFFT.Core/Signals/LogicAnalyzer.cs | 556 | EdgeList, LaneStats, LogicAnalyzer, LogicCapture |
| OcsFFT.Core/Signals/LogicBlock.cs | 562 | LogicBlock, LogicBlockHeader, LogicPullMode |
| OcsFFT.Core/Signals/LogicCaptureSlicer.cs | 96 | LogicCaptureSlicer |
| OcsFFT.Core/Signals/LogicFilter.cs | 428 | LogicFilter |
| OcsFFT.Core/Signals/LogicLaws.cs | 974 | LogicLaws |
| OcsFFT.Core/Signals/LogicRateOffer.cs | 247 | LogicRateExchange, LogicRateOffer |
| OcsFFT.Core/Signals/LogicSpikeCensus.cs | 349 | Census, LaneCensus, LogicSpikeCensus |
| OcsFFT.Core/Signals/LogicTrigger.cs | 292 | LogicPattern, LogicQualifier, LogicTrigger |
| OcsFFT.Core/Signals/LogicTriggeredCollector.cs | 144 | LogicTriggeredCollector |
| OcsFFT.Core/Signals/LoopSeam.cs | 1,314 | FirstReturnReport, LoopClosureReport, LoopSeam, SeamSpurReport |
| OcsFFT.Core/Signals/LosslessCaptureStore.cs | 928 | LosslessCaptureReport, LosslessCaptureStore |
| OcsFFT.Core/Signals/MaskActions.cs | 549 | MaskActionKind, MaskActionPolicy, MaskActionSettings, MaskEventEntry, MaskEventLog |
| OcsFFT.Core/Signals/MaskLibrary.cs | 351 | MaskLibrary, MaskRunStats |
| OcsFFT.Core/Signals/MathEngine.cs | 1,022 | MathEngine |
| OcsFFT.Core/Signals/MeasurementMath.cs | 811 | MeasurementMath, MeasurementStats |
| OcsFFT.Core/Signals/MeasurementSuite.cs | 886 | MeasurementDemo, MeasurementLog, MeasurementLogEntry, ThresholdMath, ThresholdSet, TrendSeries, ... |
| OcsFFT.Core/Signals/MixedCapture.cs | 1,146 | MixedCapture, MixedCaptureBuffers, MixedCorrelationMath, MixedCorrelationReport, MixedDemo, MixedViewMath |
| OcsFFT.Core/Signals/ModernControlAndCircuitsEngine.cs | 1,376 | AecDoubleTalkResult, BispectrumResult, CircuitFaultKind, CompressedSensingResult, DiodeRectifierResult, FpgaResourceEstimate, ... |
| OcsFFT.Core/Signals/ModulatedSignal.cs | 335 | ModulatedSignal, ModulationMode |
| OcsFFT.Core/Signals/ModulationMath.cs | 471 | ModulationMath, ModulationResult |
| OcsFFT.Core/Signals/MsoDepthPlanner.cs | 207 | MsoDepthPlanner |
| OcsFFT.Core/Signals/MsoExportGuard.cs | 26 | MsoExportGuard |
| OcsFFT.Core/Signals/MsoLiveAlignmentGuard.cs | 182 | MsoLiveAlignmentGuard |
| OcsFFT.Core/Signals/MsoMathEngine.cs | 861 | GridProvenance, MsoMathEngine, MsoMathImpact, MsoMathOp, MsoMathResult, MsoMathUnit |
| OcsFFT.Core/Signals/MsoOutputSpanPlanner.cs | 57 | MsoOutputSpanPlanner |
| OcsFFT.Core/Signals/MsoSignalPeeler.cs | 4,012 | LockQuality, MsoPeelerMode, MsoPeelerRequest, MsoPeelerResult, MsoSignalPeeler |
| OcsFFT.Core/Signals/MsoSnapshotTelemetry.cs | 151 | MsoSnapshotCounters, MsoSnapshotStamp, MsoSnapshotTelemetry, MsoViewFreshness |
| OcsFFT.Core/Signals/MsoTapSnapshotGuard.cs | 60 | MsoTapSnapshotGuard |
| OcsFFT.Core/Signals/OfflineDiskAndFormatsEngine.cs | 383 | OfflineDiskAndFormatsEngine, ParsedCf32Result, ParsedEdfResult, ParsedTouchstoneS2pResult |
| OcsFFT.Core/Signals/OfflineFirstLabPlatform.cs | 442 | CurriculumGuideEntry, CurriculumTierLevel, LabWorkspaceSnapshot, OfflineDatasetKind, OfflineDatasetPayload, OfflineFirstLabPlatform, ... |
| OcsFFT.Core/Signals/OnlineCloudFederationEngine.cs | 216 | CohortAnalyticsResult, OnlineCloudFederationEngine |
| OcsFFT.Core/Signals/OnlineLabGatewayEngine.cs | 539 | HardwareWatchdogDecision, Ieee1876HttpGateway, OnlineLabGatewayEngine, StudentLabVariant |
| OcsFFT.Core/Signals/OnlineLabPlatformEngine.cs | 344 | HardwareReservationSlot, MysteryFaultCategory, MysteryFaultChallenge, MysteryFaultGrade, OnlineLabPackage, OnlineLabPlatformEngine |
| OcsFFT.Core/Signals/OnlineLabSessionPlatform.cs | 252 | HardwareLeaseResult, LabAuthSession, LabUserRole, OnlineLabSessionPlatform |
| OcsFFT.Core/Signals/OnlineUnifiedWorkbenchEngine.cs | 258 | BreadboardCircuitPreset, BreadboardWorkshopResult, EndToEndDspChainResult, OnlineUnifiedWorkbenchEngine |
| OcsFFT.Core/Signals/OutputRack.cs | 192 | OutputLineConfig, OutputLineMode, OutputRack |
| OcsFFT.Core/Signals/ParametricXyArt.cs | 164 | ParametricXyArt |
| OcsFFT.Core/Signals/PatternFormula.cs | 417 | PatternFormula, PatternFormulaException |
| OcsFFT.Core/Signals/PatternOut.cs | 266 | PatternTable, SerialPattern |
| OcsFFT.Core/Signals/PatternSignature.cs | 85 | PatternSignature |
| OcsFFT.Core/Signals/PatternTruth.cs | 118 | PatternFacts, PatternTruth |
| OcsFFT.Core/Signals/PersistenceMap.cs | 246 | PersistenceMap, XyFrame |
| OcsFFT.Core/Signals/PhaseV1OfflineAndSpiceEngine.cs | 407 | AnalogComponentSpec, AnalogPartCategory, PhaseV1OfflineAndSpiceEngine, SpiceCircuitTopology, SpiceNonlinearResult |
| OcsFFT.Core/Signals/PhaseW1OfflineAndBatchEngine.cs | 548 | BilingualLabGuide, ComplianceBadgeResult, ComplianceLevel, ExtendedOfflineAsset, FullLabWorkspaceBundle, OfflineBatchGradeReport, ... |
| OcsFFT.Core/Signals/PhaseX1OfflineVaultAndNotebookEngine.cs | 370 | CourseCurriculumNode, LabRunComparisonResult, LabRunRecord, OfflineExamPackage, PhaseX1OfflineVaultAndNotebookEngine, SpiceComponentModel |
| OcsFFT.Core/Signals/PhaseZ3OfflineBenchAndScpiEngine.cs | 142 | ArbStandardPulseResult, PhaseZ3OfflineBenchAndScpiEngine |
| OcsFFT.Core/Signals/PixelEnvelope.cs | 114 | PixelEnvelope |
| OcsFFT.Core/Signals/PointWave.cs | 258 | PointInterpolation, PointWave, WavePoint |
| OcsFFT.Core/Signals/PoleZeroSystem.cs | 84 | PoleZeroSystem |
| OcsFFT.Core/Signals/PrbsGenerator.cs | 121 | PrbsGenerator |
| OcsFFT.Core/Signals/PreviewDensity.cs | 143 | PreviewDensity |
| OcsFFT.Core/Signals/ProtocolAutoDetect.cs | 514 | ProtocolAutoDetect, ProtocolGuess |
| OcsFFT.Core/Signals/ProtocolEncoderEngine.cs | 2,021 | CompiledProtocolPlan, EncoderProtocolKind, EncoderRepeatMode, EncoderTimeUnit, ProtocolBitCell, ProtocolBurstSegment, ... |
| OcsFFT.Core/Signals/ProtocolPatterns.cs | 201 | I2cPattern, SpiPattern |
| OcsFFT.Core/Signals/ProtocolWire.cs | 255 | I2sPattern, ProtocolBus, ProtocolPlan, ProtocolWire |
| OcsFFT.Core/Signals/PskApskMath.cs | 359 | PskApskMath |
| OcsFFT.Core/Signals/PulseSource.cs | 127 | PulseSource |
| OcsFFT.Core/Signals/PwmClockSolver.cs | 246 | PwmClockPlan, PwmClockSolver |
| OcsFFT.Core/Signals/PwmPatterns.cs | 276 | PwmPatternKind, PwmPatterns |
| OcsFFT.Core/Signals/RackFile.cs | 307 | RackDocument, RackFile, RackPin |
| OcsFFT.Core/Signals/RackPlanText.cs | 125 | RackPlanGroup, RackPlanRow, RackPlanText |
| OcsFFT.Core/Signals/RainflowAnalysis.cs | 437 | RainflowAnalysis, RainflowCycle, RainflowReport |
| OcsFFT.Core/Signals/ReferenceTriggerScan.cs | 32 | ReferenceTriggerScan |
| OcsFFT.Core/Signals/RunningMeasurements.cs | 1,789 | RunningMeasurementSnapshot, RunningMeasurements |
| OcsFFT.Core/Signals/SampleGrid.cs | 113 | SampleGrid |
| OcsFFT.Core/Signals/SampleGridRatio.cs | 208 | Cursor, SampleGridRatio |
| OcsFFT.Core/Signals/ScopeAcquisition.cs | 812 | AcquireMode, Averager, DeepRing, Envelope, ScopeAcquisition, StreamAverager, ... |
| OcsFFT.Core/Signals/ScopeAnalysis.cs | 361 | AcquisitionStats, Histogram1D, SincReconstruct |
| OcsFFT.Core/Signals/ScopeChannel.cs | 722 | ChannelCoupling, ChannelFrontEndState, FilterState, ScopeChannel |
| OcsFFT.Core/Signals/ScopeExport.cs | 338 | ScopeExport |
| OcsFFT.Core/Signals/ScopeFileTriggerSource.cs | 17 | ScopeFileTriggerSource |
| OcsFFT.Core/Signals/ScopeMeasurementClock.cs | 17 | ScopeMeasurementClock |
| OcsFFT.Core/Signals/ScopePhaseDifference.cs | 775 | Result, ScopePhaseDifference |
| OcsFFT.Core/Signals/ScopeTriggerInput.cs | 41 | ScopeTriggerInput |
| OcsFFT.Core/Signals/ScopeWavExport.cs | 78 | ScopeWavExport |
| OcsFFT.Core/Signals/SegmentedTrigger.cs | 118 | SegmentedTrigger |
| OcsFFT.Core/Signals/SequenceSource.cs | 533 | SequenceSource, SequenceStep, StepKind |
| OcsFFT.Core/Signals/SetupHoldTrigger.cs | 326 | IPairedStreamTrigger, SetupHoldFeed, SetupHoldTrigger |
| OcsFFT.Core/Signals/SharedTimeAxis.cs | 483 | SharedTimeAxis, SharedTimeAxisSnapshot, TimeAxisBreak |
| OcsFFT.Core/Signals/SignalGenerator.cs | 343 | IBufferedSampleSource, ILiveSampleSource, ISampleSource, IWireIndexedSampleSource, SignalGenerator, Tone, ... |
| OcsFFT.Core/Signals/SignalLabDacPlanner.cs | 1,418 | SignalLabDacPlan, SignalLabDacPlanner, SignalLabDacRoute, SignalLabMathOp |
| OcsFFT.Core/Signals/SignalLevelBound.cs | 358 | SignalLevelBound |
| OcsFFT.Core/Signals/SignalPresets.cs | 196 | SignalPreset, SignalPresets |
| OcsFFT.Core/Signals/SignalRecipe.cs | 1,942 | LayeredSampleSource, SequenceAdvanceMode, SequenceAdvanceModeExtensions, SequenceStepRecipe, SignalFactory, SignalLayerRecipe, ... |
| OcsFFT.Core/Signals/SignalTableParser.cs | 52 | SignalTableParser |
| OcsFFT.Core/Signals/SignalsSystemsLabEngine.cs | 544 | ConvolutionStepResult, FourierSeriesResult, FourierSeriesWaveKind, LtiPropertyReport, PoleZeroPlaneResult, SignalShapeKind, ... |
| OcsFFT.Core/Signals/SimDataExporter.cs | 346 | SignalExportOptions, SimDataExporter, SimExportFileFormat, SimNumberFormat |
| OcsFFT.Core/Signals/SimDataImporter.cs | 332 | SimDataImporter, SimImportOptions, SimImportResult |
| OcsFFT.Core/Signals/SnrMath.cs | 34 | SnrMath |
| OcsFFT.Core/Signals/SpectrumSynthesizer.cs | 75 | SpectrumSynthesizer |
| OcsFFT.Core/Signals/SpiLoopbackAdvice.cs | 52 | SpiLoopbackAdvice |
| OcsFFT.Core/Signals/StreamDrain.cs | 408 | StreamDrain, SynchronizedSkipDecision |
| OcsFFT.Core/Signals/SumSignal.cs | 86 | SumSignal |
| OcsFFT.Core/Signals/SweepGenerator.cs | 226 | SweepGenerator, SweepMode, SweepTarget |
| OcsFFT.Core/Signals/ThieleSmallMath.cs | 173 | ThieleSmallMath, ThieleSmallResult |
| OcsFFT.Core/Signals/TimeAlignment.cs | 291 | TimeAlignment, TimeOriginRelation |
| OcsFFT.Core/Signals/TouchstoneOnePort.cs | 135 | ImpedanceSweepOrigin, OnePortReflection, TouchstoneOnePort |
| OcsFFT.Core/Signals/TriggerCombo.cs | 1,246 | EventCountTrigger, SequenceTrigger, WaveformRuleStream, ZoneCondition, ZoneTrigger |
| OcsFFT.Core/Signals/TriggerFeasibility.cs | 222 | TriggerFeasibility |
| OcsFFT.Core/Signals/TriggerProof.cs | 314 | TriggerProof, TriggerProofCase |
| OcsFFT.Core/Signals/TriggeredAcquisition.cs | 1,049 | IndexedRoundReader, TriggeredAcquisition, TriggeredCaptureResult, WireCaptureDiscontinuityException |
| OcsFFT.Core/Signals/TriggeredDecimation.cs | 175 | TriggeredDecimation, TriggeredDecimationPlan |
| OcsFFT.Core/Signals/VivadoTestbenchGenerator.cs | 445 | VivadoTestbenchGenerator |
| OcsFFT.Core/Signals/VivadoVerificationEngine.cs | 852 | VivadoFftVerificationReport, VivadoFilterVerificationReport, VivadoVerificationEngine |
| OcsFFT.Core/Signals/WaveImport.cs | 362 | WaveFile, WaveImport |
| OcsFFT.Core/Signals/WaveformLibrary.cs | 155 | WaveformLibrary |
| OcsFFT.Core/Signals/WaveformMask.cs | 185 | MaskSampleFailure, MaskSegment, WaveformMask, WaveformMaskResult |
| OcsFFT.Core/Signals/WaveformRules.cs | 627 | WaveformMatch, WaveformPolarity, WaveformRule, WaveformRuleKind, WaveformRules, WaveformWidthMode |
| OcsFFT.Core/Stats.cs | 131 | Format, RateCounter |
| OcsFFT.Core/Storage/ApproximateRecordTail.cs | 103 | ApproximateRecordTail, Channel, Segment |
| OcsFFT.Core/Storage/DeepRecordStream.cs | 927 | DeepRecordStream |
| OcsFFT.Core/Storage/RecordEnvelopeIndex.cs | 426 | RecordEnvelopeBlock, RecordEnvelopeIndex |
| OcsFFT.Core/Streams/AppendPointCap.cs | 195 | AppendPointCap, HealAllocator |
| OcsFFT.Core/Streams/EnvelopePyramid.cs | 377 | EnvelopeBucket, EnvelopePyramid |
| OcsFFT.Core/Streams/FrameCodec.cs | 245 | DecodedFrame, FrameCodec, FrameDecoder |
| OcsFFT.Core/Streams/LiveEnvelopeIndex.cs | 530 | LeiRawRanges, LiveEnvelopeIndex |
| OcsFFT.Core/Streams/StreamSimulator.cs | 275 | SimulatedEvent, StreamSimulator, StreamSimulatorConfig |
| OcsFFT.Core/Streams/TeardownChain.cs | 197 | ChainState, Stage, TeardownChain |
| OcsFFT.Core/TerminalBuffer.cs | 261 | TerminalBuffer, TerminalChunk |
| OcsFFT.Core/TerminalRenderer.cs | 241 | RenderOptions, RenderSegment, TerminalRenderer |
| OcsFFT.Core/Ui/DetachModel.cs | 53 | DetachModel, DetachState |
| OcsFFT.Core/Ui/DockLayoutStore.cs | 180 | DockLayoutEntry, DockLayoutStore |
| OcsFFT.Core/Ui/KnobModel.cs | 255 | KnobFormat, KnobLadder, KnobValue |
| OcsFFT.Core/Ui/NavigationModel.cs | 308 | NavigationModel |
| OcsFFT.Core/Ui/ScreenMath.cs | 103 | ScreenMath, ScreenRect |
| OcsFFT.Core/Ui/ZoomMath.cs | 36 | ZoomMath |
| OcsFFT.Core/UiFreezeWatchdog.cs | 272 | HangVerdict, HangVerdictEventArgs, HangWatchdog, UiFreezeEventArgs, UiFreezeWatchdog |
| OcsFFT.Core/UiStallTrail.cs | 84 | UiStallTrail |
| OcsFFT.Core/Units/ChannelQuantity.cs | 226 | ChannelQuantity, QuantityKind, ShuntWizardAssessment |
| OcsFFT.Core/Units/ChannelUnits.cs | 48 | ChannelUnits |
| OcsFFT.Core/Units/EngineeringFormat.cs | 169 | EngineeringFormat |
| OcsFFT.Core/Workbench.cs | 519 | BusyChangedEventArgs, Instrument, Workbench, WorkbenchHub, WorkbenchInstrumentTier, WorkbenchInstruments, ... |
| OcsFFT.Core/Xmodem.cs | 543 | IXmodemWire, Xmodem, XmodemResult, XmodemStatus |

### OcsFFT.Core.Tests (2 files, 371 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.Core.Tests/PlanarRearmApiContract.cs | 61 | PlanarRearmApiContract |
| OcsFFT.Core.Tests/Program.cs | 310 | LicensingTests, LoopbackTests, Program |

### OcsFFT.Licensing (4 files, 825 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.Licensing/AcquisitionPolicy.cs | 183 | AcquisitionPolicy, PolicyDecision |
| OcsFFT.Licensing/Edition.cs | 158 | Edition, EditionFeatures, FeatureId, FreeLimits |
| OcsFFT.Licensing/LicenseManager.cs | 286 | DevLicenseProvider, FreeDefaultProvider, ILicenseProvider, LicenseInfo, LicenseManager |
| OcsFFT.Licensing/LicensingSelfTest.cs | 198 | LicensingSelfTest |

### OcsFFT.Transport (35 files, 33,617 lines)

| File | Lines | Public types |
|---|---:|---|
| OcsFFT.Transport/AcquisitionStopReason.cs | 25 | AcquisitionStopReason |
| OcsFFT.Transport/EnfDevice.Decode.cs | 528 | EnfDecodeBatch, EnfDecodeCaps, EnfDecodeStats, EnfDevice |
| OcsFFT.Transport/EnfDevice.EncoderSync.cs | 218 | EnfDevice |
| OcsFFT.Transport/EnfDevice.Logic.cs | 1,720 | EnfDevice, EnfLogicCapture, EnfLogicEcho, LogicStopUnconfirmedException |
| OcsFFT.Transport/EnfDevice.ReliableUdp.cs | 566 | EnfDevice, UdpReplayPolicy |
| OcsFFT.Transport/EnfDevice.cs | 7,476 | EnfDevice, EnfDeviceOptions, EnfFaultCounters, EnfFftResultsEventArgs, EnfPackedWireObservation, EnfRawAdcEventArgs, ... |
| OcsFFT.Transport/EnfDeviceSelfTest.cs | 5,862 | DirectDatagramSource, EnfDeviceSelfTest, EnfTestBytes, FakeEnfBoard |
| OcsFFT.Transport/EnfDualDatagramSource.cs | 197 | EnfDualDatagramSource |
| OcsFFT.Transport/EnfPackedAdc.cs | 151 | EnfPackedAdc |
| OcsFFT.Transport/EnfProtocol.cs | 3,410 | EnfAcqConfig, EnfCtlResponse, EnfDacEcho, EnfDacWave, EnfDatagramInfo, EnfEncoderCaps, ... |
| OcsFFT.Transport/EnfProtocolSelfTest.cs | 1,122 | EnfProtocolSelfTest |
| OcsFFT.Transport/EnfReportRemediationSelfTest.cs | 376 | EnfReportRemediationSelfTest |
| OcsFFT.Transport/EnfRunContinuationPolicy.cs | 133 | EnfRunContinuationPolicy, RunContinuationAction, RunContinuationDecision, RunContinuationFacts |
| OcsFFT.Transport/ITransport.cs | 64 | ITransport |
| OcsFFT.Transport/IngressLossCounters.cs | 134 | IngressLossReport |
| OcsFFT.Transport/LogicTriggerTransportTests.cs | 455 | LogicTriggerTransportTests |
| OcsFFT.Transport/LoopbackTransport.cs | 150 | LoopbackTransport |
| OcsFFT.Transport/PortEnumerator.cs | 158 | PortEnumerator, PortInfo |
| OcsFFT.Transport/RunEndFacts.cs | 139 | RunEndFacts |
| OcsFFT.Transport/SerialPortTransport.cs | 245 | SerialPortTransport |
| OcsFFT.Transport/SimulatedDigitalEngine.cs | 342 | SimulatedDigitalEngine, SimulatedDigitalOptions, SimulatedDigitalPattern |
| OcsFFT.Transport/SimulatedEnfBoard.Datagrams.cs | 213 | SimulatedEnfWire, SimulatedWindow |
| OcsFFT.Transport/SimulatedEnfBoard.cs | 1,519 | SimulatedEnfBoard |
| OcsFFT.Transport/SimulatedEnfBoardSelfTest.cs | 3,244 | SimulatedEnfBoardSelfTest |
| OcsFFT.Transport/SimulatedEnfSignal.cs | 1,358 | SimulatedChannelOptions, SimulatedEnfSignal, SimulatedEnfSignalOptions, SimulatedWaveform |
| OcsFFT.Transport/SimulatedImpairments.cs | 224 | SimulatedImpairments |
| OcsFFT.Transport/SimulatedLanePlan.cs | 377 | SimulatedLaneGroup, SimulatedLanePlan, SimulatedLaneRole |
| OcsFFT.Transport/SimulatedLink.cs | 300 | SimulatedLinkProfile, SimulatedLinks, SimulatedWireKind |
| OcsFFT.Transport/SimulatedProtocolCatalog.cs | 369 | SimulatedProtocolCatalog, SimulatedProtocolInfo, SimulatedProtocolSupport |
| OcsFFT.Transport/SimulatedProtocolWire.cs | 937 | SimulatedProtocolWire |
| OcsFFT.Transport/TcpStreamSource.cs | 683 | EnfTcpRecordDecoder, EnfTcpRecordFraming, TcpStreamSource |
| OcsFFT.Transport/WireDevice.cs | 321 | WireDevice |
| OcsFFT.Transport/WireProtocol.cs | 92 | WireProtocol |
| OcsFFT.Transport/WireSelfTest.cs | 425 | WireSelfTest |
| OcsFFT.Transport/WireSource.cs | 84 | WireSource |

## 2. Firmware

| File | Kind | Lines | Functions | Summary |
|---|---|---:|---:|---|
| firmware/enf/enf.h | header | 2,844 | 2 | enf.h — the ENF acquisition library for STM32H743 (P0: the wire protocols). |
| firmware/enf/enf_config.c | translation unit | 424 | 12 | enf_config.c — the effective-config model: defaults, atomic apply with |
| firmware/enf/enf_crc.c | translation unit | 69 | 3 | enf_crc.c — CRC-16/MODBUS (poly 0x8005 reflected 0xA001, init 0xFFFF, |
| firmware/enf/enf_ctl.c | translation unit | 1,998 | 18 | enf_ctl.c — the ENF-CTL v1.1 command plane: the buffer-scan parser and |
| firmware/enf/enf_dac.c | translation unit | 376 | 4 | enf_dac.c — R282m: the AWG command core (the portable half of his |
| firmware/enf/enf_device.c | translation unit | 581 | 8 | enf_device.c — ENF_Init + ENF_Poll: the main-loop heartbeat. |
| firmware/enf/enf_fft.c | translation unit | 166 | 5 | enf_fft.c — R280: the on-board FFT channel's PROTOCOL layer. |
| firmware/enf/enf_fft_engine.c | translation unit | 285 | 2 | enf_fft_engine.c — R280: the on-board FFT COMPUTE (the FFTA glue). |
| firmware/enf/enf_internal.h | header | 189 | 1 | enf_internal.h — shared internals of the ENF library (not for users). |
| firmware/enf/enf_logic.c | translation unit | 1,193 | 34 | enf_logic.c — the LOGIC CAPTURE engine's portable half (R160). |
| firmware/enf/enf_logic_decode.c | translation unit | 2,103 | 41 | enf_logic_decode.c — R604: the decoders that run ON THE BOARD. |
| firmware/enf/enf_pack.c | translation unit | 96 | 5 | enf_pack.c — window wire sizes + the P0 pattern source. |
| firmware/enf/enf_prof.c | translation unit | 240 | 6 | enf_prof.c — R682 (B28 / B30): the board's OWN cycle table. |
| firmware/enf/enf_pwm.c | translation unit | 690 | 8 | enf_pwm.c — R148: the PWM-output command core (the portable half of |
| firmware/enf/enf_stm32_port.c | translation unit | 7,749 | 175 | enf_stm32_port.c — STM32H743 (EWB-STM32H743-NANO FULL V6.0) + lwIP adapter. |
| firmware/enf/enf_stm32_port.h | header | 86 | 0 | enf_stm32_port.h — the STM32H743 + lwIP adapter for the ENF library. |
| firmware/enf/enf_stream.c | translation unit | 1,085 | 44 | enf_stream.c — the transport-neutral ENF-STREAM v1.3 encoder (device -> host, |
| firmware/enf/tests/enf_decode_goldens.h | header (test) | 99 | 0 | enf_decode_goldens.h - GENERATED by |
| firmware/enf/tests/enf_goldens.h | header (test) | 101 | 0 | enf_goldens.h — GENERATED by tools/mirrors/mirror_hw_proto.py |
| firmware/enf/tests/stubs/lwip.h | header (test) | 19 | 0 | lwip.h — HOST-TEST STUB for Cube's LWIP/App/lwip.h. |
| firmware/enf/tests/stubs/lwip/arch.h | header (test) | 29 | 0 | lwip/arch.h — HOST-TEST STUB (lwIP 2.1 shapes). |
| firmware/enf/tests/stubs/lwip/err.h | header (test) | 14 | 0 | lwip/err.h — HOST-TEST STUB (lwIP 2.1 shapes). |
| firmware/enf/tests/stubs/lwip/ip_addr.h | header (test) | 42 | 0 | lwip/ip_addr.h — HOST-TEST STUB (lwIP 2.1 shapes). |
| firmware/enf/tests/stubs/lwip/netif.h | header (test) | 29 | 0 | lwip/netif.h — HOST-TEST STUB (lwIP 2.1 shapes). |
| firmware/enf/tests/stubs/lwip/pbuf.h | header (test) | 25 | 0 | lwip/pbuf.h — HOST-TEST STUB (lwIP 2.1 shapes). |
| firmware/enf/tests/stubs/lwip/tcp.h | header (test) | 74 | 0 | lwip/tcp.h — HOST-TEST STUB (lwIP 2.1 raw API shapes). |
| firmware/enf/tests/stubs/lwip/udp.h | header (test) | 20 | 0 | lwip/udp.h — HOST-TEST STUB (lwIP 2.1 shapes). |
| firmware/enf/tests/stubs/mdma.h | header (test) | 49 | 0 | Host-only MDMA HAL model. Numeric values need only be distinct in this |
| firmware/enf/tests/stubs/stm32h7xx_hal.h | header (test) | 657 | 1 | stm32h7xx_hal.h — HOST-TEST STUB, not the real HAL. |
| firmware/enf/tests/stubs/stub_impl.c | translation unit (test) | 1,040 | 68 | stub_impl.c — the fake HAL/lwIP behaviours for the host adapter test. |
| firmware/enf/tests/stubs/test_port_stub.c | translation unit (test) | 4,321 | 5 | test_port_stub.c — the HOST smoke tests for the STM32 adapter |
| firmware/enf/tests/stubs/usart.h | header (test) | 12 | 0 | usart.h — HOST-TEST STUB for Cube's Core/Inc/usart.h. |
| firmware/enf/tests/test_ffta_parity.c | translation unit (test) | 1,778 | 48 | test_ffta_parity.c — R280: the hardware-FFT parity battery. |
| firmware/enf/tests/test_host.c | translation unit (test) | 11,700 | 143 | test_host.c — the host-side C unit tests for firmware/enf (P0). |
| firmware/enf/tests/test_mdma_host.c | translation unit (test) | 605 | 16 | Compile the ACTUAL STM32 adapter with a fake MDMA HAL. No STM32 timing, |

## 3. Libraries

### FFTA (`libs/FFT_lib`) - first-party

| Part | Count |
|---|---:|
| public headers (`include/`) | 44 |
| sources (`src/`) | 41 |
| platform shims | 8 |
| backends | 5 |
| C# glue | 1 |
| example programs | 17 |
| modules in its own graph | 44 |
| functions indexed | 261 |

This library maintains its **own** generated graph at
`libs/FFT_lib/docs/library_graph.json` - that file is the authority on
its internals, and this page deliberately does not re-derive them.

Its documentation set:

- `libs/FFT_lib/docs/CAPABILITIES.md`
- `libs/FFT_lib/docs/DECISIONS.md`
- `libs/FFT_lib/docs/FUNCTION_GRAPH.md`
- `libs/FFT_lib/docs/MEMORY.md`
- `libs/FFT_lib/docs/README.md`
- `libs/FFT_lib/docs/UNFINISHED.md`

### Vendored

| SDK | Tracked files |
|---|---:|
| AcqKernel | 3 |
| CMSIS-Core | 46 |
| CMSIS-DSP | 705 |

## 4. Documentation

514 files under `docs/`.

### ledgers

- `docs/OPTIMIZATION_LEDGER.md`
- `docs/PROGRESS_TABLE.md`
- `docs/ROADMAP.md`
- `docs/SESSION_LOG.md`
- `docs/TASK_LEDGER.md`
- `docs/ledger.json`

### architecture

- `docs/ARCHITECTURE.md`
- `docs/BUILD.md`
- `docs/CAPTURE_FORMATS.md`
- `docs/HARDWARE_EPOCH.md`
- `docs/HW_PROTOCOLS.md`
- `docs/REPO_MAP.md`

### audit prompts

- `docs/audit_prompts/AUDIT_1_FFT_LIBRARY.md`
- `docs/audit_prompts/AUDIT_2_LA_ACQUISITION.md`
- `docs/audit_prompts/AUDIT_3_LA_STORAGE_DECODE.md`
- `docs/audit_prompts/AUDIT_4_LA_RENDER_UI.md`
- `docs/audit_prompts/AUDIT_V2_1_LA_SAMPLE_AND_CLOCK.md`
- `docs/audit_prompts/AUDIT_V2_2_LA_EDGES_AND_DECODE.md`
- `docs/audit_prompts/AUDIT_V2_3_LA_DISPLAY_AND_TRUTH.md`
- `docs/audit_prompts/AUDIT_V2_4_FFT_LIBRARY_ON_TARGET.md`
- `docs/audit_prompts/AUDIT_V2_5_FFT_USAGE_IN_SYNC.md`
- `docs/audit_prompts/AUDIT_V2_6_RENDER_BOTTLENECKS.md`
- `docs/audit_prompts/README.md`
- `docs/audit_prompts/SCOPE_INDEPENDENT_AUDIT_1_FA.md`
- `docs/audit_prompts/SCOPE_INDEPENDENT_AUDIT_2_FA.md`
- `docs/audit_prompts/SCOPE_MASTER_AUDIT_FA.md`
