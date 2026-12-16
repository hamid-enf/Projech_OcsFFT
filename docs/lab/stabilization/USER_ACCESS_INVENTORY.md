# Circuit Laboratory user-access source inventory

**NOT CERTIFIED — Windows layout and functional operation have not been executed**

CircuitLabWindow.xaml and its partial-class event declarations; not the entire application or child dialogs

Declared interactive controls: 547; event bindings: 352; distinct handlers: 313.
Source wiring errors: 0.

## Runtime acceptance still required

- Build Release on Windows; open laboratory at 100%, 150%, 200% DPI and available laptop work area
- Use F1 to locate controls in every inspector section, expander and instrument tab; verify scroll and focus
- Use compatible native, retained, diode, potentiometer and reference selections to reveal conditional controls
- Exercise create/open/save, placement/movement/rotation, wiring/seating, protection, runtime and analysis/export
- Exercise exact wire editor: preview/apply/cancel/close/refusal/local Undo/Redo and document Undo/Redo
- Verify no active preview or invalid input can bypass document, runtime or shunt-confirmation guards
- Run Circuit Laboratory core AND App external tests; a core-only pass is not GUI acceptance

## Core APIs not presented as delivered interactive commands

- `WirePathSelectionDraft`: No group-route selection UI; low-level API, not a delivered user command
- `WireControlDragSession / WirePathPicking`: No authored-control drag handles; exact numeric editing is exposed instead

## Declared actions and inputs

The table is an inventory, not a claim that each action was executed. Hidden ancestors may be legitimate dock or contextual containers.

| Control | Label / name | Hidden ancestors | Handler declaration |
|---|---|---|---|
| Button | ▶ Start |  | OnRuntimePlay ✓ |
| Button | Ⅱ Pause |  | OnRuntimePause ✓ |
| Button | ■ Stop |  | OnRuntimeStop ✓ |
| Button | Run settings |  | OnOpenWorkspaceDock ✓ |
| Button | Open… |  | OnOpen ✓ |
| Button | Save… |  | OnSave ✓ |
| Button | Library… |  | OnBrowseSupportedLibrary ✓ |
| Button | Properties |  | OnOpenWorkspaceDock ✓ |
| Button | Undo |  | OnUndoPhysicalDocument ✓ |
| Button | Redo |  | OnRedoPhysicalDocument ✓ |
| Button | Find feature · F1 |  | OnFindLabFeature ✓ |
| Button | Starter circuits… | InspectorTools | OnStarterCircuits ✓ |
| Button | Connections… | InspectorTools | OnInspectBenchConnections ✓ |
| Button | Check bundle… | InspectorTools | OnExportBenchCheckBundle ✓ |
| Button | Open project | InspectorTools | OnOpen ✓ |
| Button | Save project | InspectorTools | OnSave ✓ |
| TextBox | Display scale multiplier only, independent of engine step and playback speed. | InspectorTools, RuntimeStepBox |  |
| ComboBox | RuntimeStepUnit | InspectorTools |  |
| CheckBox | Start C/L unenergized | InspectorTools |  |
| CheckBox | Timed record | InspectorTools |  |
| TextBox | RuntimeDurationBox | InspectorTools |  |
| ComboBox | RuntimeDurationUnit | InspectorTools |  |
| CheckBox | Ideal lumped · up to 1 GHz | InspectorTools |  |
| TextBox | Independent internal integration ceiling. 1 ns does not imply real-time execution or calibrated GHz circuit physics. | InspectorTools |  |
| ComboBox | RuntimeEngineStepUnit | InspectorTools |  |
| TextBox | Explicit playback speed in physical seconds per wall second. Time display units do not change this rate. Slower CPUs never skip physics. | InspectorTools |  |
| TextBox | RuntimeAmbientBox | InspectorTools |  |
| Button | Cursor: observed min V | InspectorTools | OnCursorObservedElectricalExtremum ✓ |
| Button | Observed max V | InspectorTools | OnCursorObservedElectricalExtremum ✓ |
| Button | Observed min I | InspectorTools | OnCursorObservedElectricalExtremum ✓ |
| Button | Observed max I | InspectorTools | OnCursorObservedElectricalExtremum ✓ |
| Button | Clear publication cursors | InspectorTools | OnClearElectricalHistoryCursors ✓ |
| Button | Inspect publication / motion details… | InspectorTools | OnInspectElectricalHistory ✓ |
| Button | Export selected dots + original V/I (.zip) | InspectorTools | OnExportElectricalHistory ✓ |
| Button | Check selected V/I limits · pinned DC point or transient dots… | InspectorTools | OnReviewSelectedObservationLimits ✓ |
| Button | Clear owner-bundle observation pins | InspectorTools | OnClearPinnedObservationChecks ✓ |
| Button | Accepted balance (.zip) | InspectorTools | OnExportRuntimeBalance ✓ |
| Button | Export accepted thermal state / ledger (.zip) | InspectorTools | OnExportRuntimeThermalEvidence ✓ |
| TextBox | RuntimeThermalQueryStartBox | InspectorTools |  |
| TextBox | RuntimeThermalQueryEndBox | InspectorTools |  |
| Button | Use retained span | InspectorTools | OnUseRuntimeThermalHistorySpan ✓ |
| Button | Inspect and pin | InspectorTools | OnInspectRuntimeThermalQuery ✓ |
| Button | Export pinned thermal query (.zip) | InspectorTools | OnExportRuntimeThermalQuery ✓ |
| ComboBox | RuntimeThermalPlotMassCombo | InspectorTools | OnRuntimeThermalPlotMassChanged ✓ |
| ComboBox | RuntimeEventTargetCombo | InspectorTools | OnRuntimeEventTargetChanged ✓ |
| TextBox | RuntimeEventTimeBox | InspectorTools |  |
| ComboBox | RuntimeEventTimeUnit | InspectorTools |  |
| TextBox | RuntimeEventValueBox | InspectorTools |  |
| ComboBox | RuntimeEventPatternCombo | InspectorTools |  |
| TextBox | RuntimeEventWidthBox | InspectorTools |  |
| TextBox | RuntimeEventPeriodBox | InspectorTools |  |
| TextBox | RuntimeEventCountBox | InspectorTools |  |
| TextBox | RuntimeEventDescriptionBox | InspectorTools |  |
| Button | Add entire pattern | InspectorTools | OnAddRuntimeEvent ✓ |
| Button | Use accepted time | InspectorTools | OnUseRuntimeEventTime ✓ |
| Button | Refresh schedule | InspectorTools | OnRefreshRuntimeSchedule ✓ |
| Button | Cancel selected pending | InspectorTools | OnCancelRuntimeEvents ✓ |
| Button | Import pending JSON | InspectorTools | OnImportRuntimeSchedule ✓ |
| Button | Export pending JSON | InspectorTools | OnExportRuntimeSchedule ✓ |
| Button | Export accepted CSV | InspectorTools | OnExportRuntimeReceipts ✓ |
| ListBox | RuntimePendingEvents | InspectorTools |  |
| TextBox | RuntimeSourceLookAheadBox | InspectorTools |  |
| ComboBox | RuntimeSourceLookAheadUnit | InspectorTools |  |
| Button | Export finite source evidence (.zip) | InspectorTools | OnExportRuntimeGeneratorBoundaries ✓ |
| Button | Junction / RGB channel parameters… | InspectorTools, JunctionConfigureAction | OnConfigureJunctionExtension ✓ |
| Button | RGB accepted endpoint / retained trace… | InspectorTools, RgbEvidenceAction | OnShowRgbTrace ✓ |
| Button | PIN carrier population / accepted extraction… | InspectorTools, PinEvidenceAction | OnShowPinCarrier ✓ |
| Button | PN charge / accepted reverse extraction… | InspectorTools, DiffusionEvidenceAction | OnShowDiffusionCharge ✓ |
| Button | Magnetic assembly accepted endpoint… | InspectorTools, MagneticEvidenceAction | OnShowMagneticEvidence ✓ |
| Button | Native passive accepted branch endpoint… | InspectorTools, NativeEvidenceAction | OnShowNativePassiveEndpoint ✓ |
| Button | Photodiode / accepted electrical endpoint… | InspectorTools, OpticalEvidenceAction | OnShowPhotodiodeEndpoint ✓ |
| Button | Double-layer storage / accepted aggregate endpoint… | InspectorTools, DoubleLayerEvidenceAction | OnShowDoubleLayerCapacitorEndpoint ✓ |
| Button | Oxide construction / accepted electrical endpoint… | InspectorTools, OxideEvidenceAction | OnShowOxideCapacitorEndpoint ✓ |
| Button | Layered dielectric / accepted electrical endpoint… | InspectorTools, LayeredEvidenceAction | OnShowLayeredCapacitorEndpoint ✓ |
| Button | Foil/film roll / accepted electrical endpoint… | InspectorTools, FilmEvidenceAction | OnShowFilmRollEndpoint ✓ |
| Button | Constructed core / printed stack endpoint… | InspectorTools, ConstructionEvidenceAction | OnShowConstructedInductorEndpoint ✓ |
| Button | Physical winding / accepted electrical endpoint… | InspectorTools, WindingEvidenceAction | OnShowPhysicalWindingEndpoint ✓ |
| Button | Static tuning / accepted electrical endpoint… | InspectorTools, TuningEvidenceAction | OnShowMechanicalTuningEndpoint ✓ |
| Button | Configure selected passive model… | InspectorTools, PassiveConfigureAction | OnConfigureSelectedPassive ✓ |
| Button | Delete selected component  ·  Del | InspectorTools | OnDeleteSelected ✓ |
| Button | Open component library — all analog families… | InspectorTools | OnBrowseSupportedLibrary ✓ |
| ComboBox | PaletteFamilyCombo | InspectorTools | OnPaletteFamilyChanged ✓ |
| TextBox | Search by part name, category or definition id | InspectorTools | OnPaletteSearchChanged ✓ |
| ComboBox | PaletteCombo | InspectorTools |  |
| Button | Place selected component | InspectorTools | OnPlacePart ✓ |
| Button | Advanced analog physical construction… | InspectorTools | OnPlaceProjectPhysical ✓ |
| Button | Technology curves / detailed discrete explorer… | InspectorTools | OnExploreDiscreteTechnology ✓ |
| Button | Edit selected MAIN physical part… | InspectorTools | OnEditProjectPhysical ✓ |
| Button | Analyze MAIN physical graph… | InspectorTools | OnAnalyzeProjectPhysical ✓ |
| Button | Export MAIN physical accepted runtime… | InspectorTools | OnExportProjectPhysicalRuntime ✓ |
| Button | Review MAIN physical runtime KCL / work | InspectorTools | OnReviewProjectPhysicalRuntime ✓ |
| Button | Operate MAIN physical part | InspectorTools | OnOperateProjectPhysical ✓ |
| Button | Wire / group MAIN physical parts | InspectorTools | OnHarnessProjectPhysical ✓ |
| Button | Undo document edit | InspectorTools | OnUndoPhysicalDocument ✓ |
| Button | Redo document edit | InspectorTools | OnRedoPhysicalDocument ✓ |
| Button | Review document history | InspectorTools | OnReviewPhysicalDocumentHistory ✓ |
| Button | Export history… | InspectorTools | OnExportPhysicalDocumentHistory ✓ |
| Button | Import history… | InspectorTools | OnImportPhysicalDocumentHistory ✓ |
| Button | Compare archive… | InspectorTools | OnInspectHistoryWorkspaceConflict ✓ |
| Button | Recover archived document… | InspectorTools | OnRecoverArchivedDocument ✓ |
| Button | Start document history here… | InspectorTools | OnResetPhysicalDocumentHistory ✓ |
| Button | Import complete physical network into MAIN project… | InspectorTools | OnImportProjectPhysical ✓ |
| Button | Wire physical components into an editable assembly… | InspectorTools | OnOpenPhysicalAssembly ✓ |
| Button | Sensors / connectors / regulators / precision amplifiers… | InspectorTools | OnOpenInstrumentedWorkbench ✓ |
| Button | Relay / thyristor / optocoupler / fuse operating workbenches… | InspectorTools | OnOpenCoupledFamilyWorkbench ✓ |
| Button | General op-amp / closed feedback workbench… | InspectorTools | OnOpenOperationalAmplifier ✓ |
| Button | Incandescent lamp / electrothermal workbench… | InspectorTools | OnOpenIncandescentLamp ✓ |
| Button | BJT / MOSFET / IGBT connected workbench… | InspectorTools | OnOpenDeviceWorkbench ✓ |
| Button | Switch mechanics / connected RC-RL workbench… | InspectorTools | OnOpenSwitchWorkbench ✓ |
| Button | Expanded families / datasheet catalog… | InspectorTools | OnOpenExpandedComponentLibrary ✓ |
| Button | Inspect library model / evidence boundaries… | InspectorTools | OnInspectPartLibraryEvidence ✓ |
| Button | Exact part-number references / pin maps… | InspectorTools | OnPartNumberReferences ✓ |
| Button | Placed source identities / audit | InspectorTools | OnDiscreteSourceAudit ✓ |
| Button | DC operating point | InspectorTools | OnRunOperatingPoint ✓ |
| Button | Export DC local references | InspectorTools | OnExportOperatingPointReferences ✓ |
| Button | Resistor DC thermal equilibrium | InspectorTools | OnElectrothermalOperatingPoint ✓ |
| Button | AC frequency sweep | InspectorTools | OnRunAcSweep ✓ |
| Button | Transient analysis | InspectorTools | OnRunTransient ✓ |
| TextBox | FrequencyBox | InspectorTools |  |
| TextBox | AcSourceIdBox | InspectorTools |  |
| Button | Use selected source for AC | InspectorTools | OnUseSelectedAcSource ✓ |
| TextBox | AcMagnitudeBox | InspectorTools |  |
| TextBox | AcPhaseBox | InspectorTools |  |
| Button | AC at single frequency | InspectorTools | OnRunAcFrequency ✓ |
| Button | Selected passive: AC effect report | InspectorTools | OnPassiveEffectReport ✓ |
| TextBox | CablePartIndexBox | InspectorTools |  |
| TextBox | CableBendRadiusBox | InspectorTools |  |
| TextBox | CableChordToleranceBox | InspectorTools |  |
| Button | Cable path lengths / sampled bend profiles | InspectorTools | OnCableGeometrySummary ✓ |
| Button | Preview circular cable bends (no document edit) | InspectorTools | OnPreviewCableBends ✓ |
| Button | Clear / cancel preview | InspectorTools | OnClearCableGeometryPreview ✓ |
| Button | Export candidate CSV | InspectorTools | OnExportCableGeometry ✓ |
| Button | Cable clearance report | InspectorTools | OnCableClearanceReport ✓ |
| Button | Whole circuit: effects / corners / resistor noise | InspectorTools | OnCircuitAcAudit ✓ |
| Button | Cancel audit | InspectorTools | OnCancelCircuitAudit ✓ |
| Button | Export audit | InspectorTools | OnExportCircuitAudit ✓ |
| ComboBox | UncertaintyModeBox | InspectorTools |  |
| TextBox | UncertaintySamplesBox | InspectorTools |  |
| TextBox | UncertaintySeedBox | InspectorTools |  |
| CheckBox | Include declared passive/material/diode coefficient intervals | InspectorTools |  |
| Button | Run joint AC uncertainty | InspectorTools | OnRunAcUncertainty ✓ |
| Button | Export assumptions / all samples CSV | InspectorTools | OnExportAcUncertainty ✓ |
| TextBox | SensitivityStepBox | InspectorTools |  |
| Button | Run local AC sensitivity (fine/coarse rebias) | InspectorTools | OnRunAcSensitivity ✓ |
| Button | Export local slopes / perturbations CSV | InspectorTools | OnExportAcSensitivity ✓ |
| TextBox | Logarithmic points, 3..513; whole-campaign work budget also applies | InspectorTools |  |
| CheckBox | Check sampled output magnitude limits (V, not gain) | InspectorTools |  |
| TextBox | Minimum output magnitude in volts | InspectorTools |  |
| TextBox | Maximum output magnitude in volts | InspectorTools |  |
| Button | Run band uncertainty (sampled curves only) | InspectorTools | OnRunBandUncertainty ✓ |
| Button | Show band curves / phase / delay diagnostics | InspectorTools | OnShowBandCurves ✓ |
| Button | Export band envelopes / all responses CSV | InspectorTools | OnExportBandUncertainty ✓ |
| Button | Audit AC currents / complex power / KCL | InspectorTools | OnAcPowerAudit ✓ |
| Button | Export AC power / residuals CSV | InspectorTools | OnExportAcPower ✓ |
| TextBox | Port 1 positive net ID | InspectorTools |  |
| TextBox | Port 1 negative net ID | InspectorTools |  |
| TextBox | Port 1 reference resistance, ohm | InspectorTools |  |
| TextBox | Port 2 positive net ID | InspectorTools |  |
| TextBox | Port 2 negative net ID | InspectorTools |  |
| TextBox | Port 2 reference resistance, ohm | InspectorTools |  |
| Button | Fill port 1 from measured / reference nets | InspectorTools | OnUseMeasuredPort1 ✓ |
| Button | Run local Z/Y/S (original AC drives suppressed) | InspectorTools | OnRunTwoPort ✓ |
| Button | Export two-port matrices / qualifications CSV | InspectorTools | OnExportTwoPort ✓ |
| TextBox | TwoPortSweepPointsBox | InspectorTools |  |
| Button | Sweep two-port Z/Y/S | InspectorTools | OnRunTwoPortSweep ✓ |
| TextBox | Source series resistance, ohm | InspectorTools |  |
| TextBox | Source series inductance, H | InspectorTools |  |
| TextBox | Source series capacitance, F; 0 omitted | InspectorTools |  |
| TextBox | Load series resistance, ohm | InspectorTools |  |
| TextBox | Load series inductance, H | InspectorTools |  |
| TextBox | Load series capacitance, F; 0 omitted | InspectorTools |  |
| CheckBox | Accept fixed original DC bias and infinitesimal 1 V RMS normalization | InspectorTools |  |
| Button | Apply external source/load to current two-port sweep | InspectorTools | OnLoadTwoPort ✓ |
| Button | Export loaded two-port power / gain CSV | InspectorTools | OnExportLoadedTwoPort ✓ |
| TextBox | TerminationSourceDcBox | InspectorTools |  |
| CheckBox | Accept analysis-only terminations, retained original DC sources and infinitesimal AC basis | InspectorTools |  |
| Button | Recompute terminated DC bias and sweep AC | InspectorTools | OnRebiasedTermination ✓ |
| Button | Export terminated DC bias / AC CSV | InspectorTools | OnExportRebiasedTermination ✓ |
| Button | Export two-port sweep diagnostics CSV | InspectorTools | OnExportTwoPortSweepCsv ✓ |
| Button | Export complete S sweep as Touchstone 2 (.s2p) | InspectorTools | OnExportTouchstone ✓ |
| Button | Inspect supported Touchstone 2 file (no circuit edit) | InspectorTools | OnInspectTouchstone ✓ |
| TextBox | Absolute complex S tolerance | InspectorTools |  |
| TextBox | Relative complex S tolerance (fraction, not percent) | InspectorTools |  |
| CheckBox | Allow complex RI versus log-frequency interpolation | InspectorTools |  |
| TextBox | Maximum adjacent reference frequency ratio for interpolation | InspectorTools |  |
| Button | Compare current sweep with Touchstone 2 reference | InspectorTools | OnCompareTwoPortReference ✓ |
| Button | Export reference comparison / tolerances CSV | InspectorTools | OnExportReferenceComparison ✓ |
| TextBox | Output 2 positive net | InspectorTools |  |
| TextBox | Output 2 negative net | InspectorTools |  |
| TextBox | CrossNoisePoleBox | InspectorTools |  |
| Button | Copy measured/reference into output 2 | InspectorTools | OnUseMeasuredCrossNoise ✓ |
| Button | Run cross spectrum / differential resistor noise | InspectorTools | OnCrossNoise ✓ |
| Button | Export cross spectrum / covariance CSV | InspectorTools | OnExportCrossNoise ✓ |
| TextBox | User-supplied theta K/W; 0 is isothermal | InspectorTools |  |
| TextBox | User-supplied minimum valid K | InspectorTools |  |
| TextBox | User-supplied maximum valid K | InspectorTools |  |
| TextBox | Required source or explicit assumption for theta and limits | InspectorTools |  |
| TextBox | DiodeThermalIterationsBox | InspectorTools |  |
| TextBox | DiodeThermalRelaxationBox | InspectorTools |  |
| TextBox | DiodeThermalStepBox | InspectorTools |  |
| TextBox | DiodeThermalToleranceBox | InspectorTools |  |
| CheckBox | Accept generic XTI=3, Eg=1.11 eV and independent lumped theta assumptions; not manufacturer calibrated | InspectorTools |  |
| Button | Solve diode-only electrothermal DC | InspectorTools | OnDiodeThermal ✓ |
| Button | Export latest thermal equilibrium / dynamics / trajectory CSV | InspectorTools | OnExportDiodeThermal ✓ |
| TextBox | MixedThermalLinksBox | InspectorTools |  |
| Button | Load thermal link request | InspectorTools | OnLoadThermalLinks ✓ |
| Button | Save thermal link request | InspectorTools | OnSaveThermalLinks ✓ |
| TextBox | ThermalSurfaceBox | InspectorTools |  |
| Button | Load surface boundary request | InspectorTools | OnLoadThermalSurfaces ✓ |
| Button | Save surface boundary request | InspectorTools | OnSaveThermalSurfaces ✓ |
| TextBox | OperatingMapRequestBox | InspectorTools | OnOperatingMapRequestChanged ✓ |
| Button | Load operating-map request | InspectorTools | OnLoadOperatingMapRequest ✓ |
| Button | Save operating-map request | InspectorTools | OnSaveOperatingMapRequest ✓ |
| Button | Solve mixed thermal / AC map | InspectorTools | OnElectrothermalOperatingMap ✓ |
| Button | View latest sampled map | InspectorTools | OnShowElectrothermalOperatingMap ✓ |
| TextBox | MixedNoiseSettingsBox | InspectorTools | OnMixedNoiseSettingsChanged ✓ |
| Button | Load mixed-noise settings | InspectorTools | OnLoadMixedNoiseSettings ✓ |
| Button | Save mixed-noise settings | InspectorTools | OnSaveMixedNoiseSettings ✓ |
| Button | Solve mixed thermal / noise map | InspectorTools | OnMixedNoiseMap ✓ |
| Button | View latest noise source accounting | InspectorTools | OnShowMixedNoiseMap ✓ |
| TextBox | DiodeChargeRequestBox | InspectorTools | OnDiodeChargeRequestChanged ✓ |
| Button | Load charge request | InspectorTools | OnLoadDiodeChargeRequest ✓ |
| Button | Save charge request | InspectorTools | OnSaveDiodeChargeRequest ✓ |
| Button | Solve paired junction charge AC | InspectorTools | OnDiodeChargeAc ✓ |
| Button | View charge response | InspectorTools | OnViewDiodeChargeAc ✓ |
| Button | Export charge AC CSV | InspectorTools | OnExportDiodeChargeAc ✓ |
| TextBox | JunctionNoiseRequestBox | InspectorTools | OnJunctionNoiseRequestChanged ✓ |
| Button | Load junction noise request | InspectorTools | OnLoadJunctionNoiseRequest ✓ |
| Button | Save junction noise request | InspectorTools | OnSaveJunctionNoiseRequest ✓ |
| Button | Solve paired junction noise | InspectorTools | OnJunctionNoise ✓ |
| Button | View junction noise | InspectorTools | OnViewJunctionNoise ✓ |
| Button | Export junction noise CSV | InspectorTools | OnExportJunctionNoise ✓ |
| TextBox | ThermalModulationRequestBox | InspectorTools | OnThermalModulationRequestChanged ✓ |
| Button | Load thermal modulation request | InspectorTools | OnLoadThermalModulationRequest ✓ |
| Button | Save thermal modulation request | InspectorTools | OnSaveThermalModulationRequest ✓ |
| Button | Solve quasi-static heat modulation | InspectorTools | OnThermalModulation ✓ |
| Button | View harmonic thermal readback | InspectorTools | OnShowThermalModulation ✓ |
| Button | Solve common resistor + diode electrothermal DC | InspectorTools | OnMixedDiodeThermal ✓ |
| TextBox | DiodeThermalCapacityBox | InspectorTools |  |
| TextBox | ThermalDerivativeStepBox | InspectorTools |  |
| Button | Inspect local thermal feedback / sufficient decay condition | InspectorTools | OnMixedThermalDynamics ✓ |
| TextBox | ThermalEvolutionDurationBox | InspectorTools |  |
| TextBox | ThermalEvolutionMaxStepBox | InspectorTools |  |
| TextBox | ThermalEvolutionMinStepBox | InspectorTools |  |
| TextBox | ThermalEvolutionBudgetBox | InspectorTools |  |
| TextBox | ThermalPulseOwnerBox | InspectorTools |  |
| TextBox | ThermalPulseWattsBox | InspectorTools |  |
| TextBox | ThermalPulseStartBox | InspectorTools |  |
| TextBox | ThermalPulseStopBox | InspectorTools |  |
| TextBox | Required explicit source/assumption for external heat pulse | InspectorTools |  |
| Button | Solve thermal pulse trajectory (quasi-static electrical bias) | InspectorTools | OnThermalPulseEvolution ✓ |
| CheckBox | Accept n=1 exponential-region low-frequency diffusion-noise assumptions | InspectorTools |  |
| TextBox | NoiseBandCountBox | InspectorTools |  |
| Button | Run diode diffusion + resistor Johnson noise | InspectorTools | OnDiffusionNoise ✓ |
| TextBox | Maximum solved nested levels | InspectorTools |  |
| TextBox | Relative variance-change tolerance (0..1 exclusive) | InspectorTools |  |
| TextBox | Absolute variance-change tolerance per compared quantity, V² | InspectorTools |  |
| Button | Solve nested noise grids / inspect observed stability | InspectorTools | OnRefineDiffusionNoise ✓ |
| Button | Export restricted diffusion-noise CSV | InspectorTools | OnExportDiffusionNoise ✓ |
| Button | Compare ambient vs accepted diode-heated noise | InspectorTools | OnDiodeThermalNoise ✓ |
| Button | Export both thermal/noise spectra and changes CSV | InspectorTools | OnExportDiodeThermalNoise ✓ |
| TextBox | NoisePointsBox | InspectorTools |  |
| TextBox | NoiseReceiverPoleBox | InspectorTools |  |
| CheckBox | Solve configured resistor self-heating at DC | InspectorTools |  |
| Button | Integrate resistor noise over sweep band | InspectorTools | OnCircuitNoiseSpectrum ✓ |
| Button | Export noise spectrum CSV | InspectorTools | OnExportNoiseSpectrum ✓ |
| TextBox | FStartBox | InspectorTools |  |
| TextBox | FStopBox | InspectorTools |  |
| Button | Insert selected pin into breadboard | InspectorTools | OnInsertSelectedPin ✓ |
| Button | Disconnect selected pin | InspectorTools | OnDisconnectSelectedPin ✓ |
| ComboBox | NetChoiceCombo | InspectorTools |  |
| Button | Assign selected pin to net | InspectorTools | OnWireToChosen ✓ |
| Button | DC Power · voltage / current settings | InspectorTools | OnOpenSupplyEditor ✓ |
| Button | Generator · waveform / frequency settings | InspectorTools | OnOpenGeneratorEditor ✓ |
| Button | Scope · four-channel acquisition | InspectorTools | OnOpenScope ✓ |
| TextBox | JumperColorBox | InspectorTools |  |
| TextBox | JumperResistanceBox | InspectorTools |  |
| CheckBox | Add bulk conductor R(T) and explicit series L | InspectorTools |  |
| Button | Copper estimate | InspectorTools | OnJumperConductorPreset ✓ |
| Button | Aluminium estimate | InspectorTools | OnJumperConductorPreset ✓ |
| TextBox | JumperMaterialBox | InspectorTools |  |
| TextBox | JumperLengthBox | InspectorTools |  |
| TextBox | JumperDiameterBox | InspectorTools |  |
| TextBox | JumperResistivityBox | InspectorTools |  |
| TextBox | JumperAlphaBox | InspectorTools |  |
| TextBox | JumperInductanceBox | InspectorTools |  |
| Button | Apply jumper settings | InspectorTools | OnApplyJumperSettings ✓ |
| Button | Read selected jumper into draft / show drag handles | InspectorTools | OnReadJumperGeometry ✓ |
| Button | Pick new start hole | InspectorTools | OnRetargetJumperStart ✓ |
| Button | Pick new end hole | InspectorTools | OnRetargetJumperEnd ✓ |
| Button | Cancel contact pick | InspectorTools | OnCancelJumperRetarget ✓ |
| TextBox | JumperGeometryRequestBox | InspectorTools | OnJumperGeometryTextChanged ✓ |
| Button | Load geometry draft | InspectorTools | OnLoadJumperGeometry ✓ |
| Button | Save geometry draft | InspectorTools | OnSaveJumperGeometry ✓ |
| Button | Prepare / preview | InspectorTools | OnPrepareJumperGeometry ✓ |
| Button | Discard preview | InspectorTools | OnClearJumperGeometryPreview ✓ |
| TextBox | JumperBendCommandBox | InspectorTools |  |
| Button | Stage command in draft | InspectorTools | OnStageJumperCommand ✓ |
| Button | List draft anchors | InspectorTools | OnListJumperDraftVertices ✓ |
| Button | Command help | InspectorTools | OnJumperCommandHelp ✓ |
| TextBox | JumperDraftVerticesBox | InspectorTools |  |
| TextBox | JumperClearanceMarginBox | InspectorTools | OnJumperClearanceSettingsChanged ✓ |
| TextBox | JumperClearanceBudgetBox | InspectorTools | OnJumperClearanceSettingsChanged ✓ |
| Button | Check prepared body / peer clearance | InspectorTools | OnCheckJumperClearance ✓ |
| Button | Cancel clearance check | InspectorTools | OnCancelJumperClearance ✓ |
| Button | Freeze captured path as direct polyline | InspectorTools | OnFreezeCapturedJumperPolyline ✓ |
| Button | Copy captured path as editable anchors | InspectorTools | OnCopyCapturedJumperAnchors ✓ |
| CheckBox | I understand supplied checks do not certify exact solids, bend radius or electrical safety | InspectorTools |  |
| CheckBox | I explicitly accept contact/topology changes (also required for their undo/redo) | InspectorTools |  |
| Button | Apply prepared jumper edit | InspectorTools | OnApplyJumperGeometry ✓ |
| Button | Undo jumper edit | InspectorTools | OnUndoJumperGeometry ✓ |
| Button | Redo jumper edit | InspectorTools | OnRedoJumperGeometry ✓ |
| Button | Export candidate geometry | InspectorTools | OnExportJumperGeometry ✓ |
| TextBox | JumperBatchIdsBox | InspectorTools |  |
| Button | Read selected jumper IDs into batch draft | InspectorTools | OnReadJumperBatch ✓ |
| Button | Capture selected actual paths as direct polylines | InspectorTools | OnCaptureJumperBatchPolylines ✓ |
| TextBox | JumperBatchRequestBox | InspectorTools | OnJumperBatchTextChanged ✓ |
| Button | Prepare batch preview | InspectorTools | OnPrepareJumperBatch ✓ |
| Button | Check whole batch | InspectorTools | OnCheckJumperBatch ✓ |
| Button | Load draft | InspectorTools | OnLoadJumperBatch ✓ |
| Button | Save draft | InspectorTools | OnSaveJumperBatch ✓ |
| Button | Export batch ledger | InspectorTools | OnExportJumperBatchClearance ✓ |
| CheckBox | I acknowledge supplied-check limitations for the entire batch | InspectorTools |  |
| CheckBox | I acknowledge batch contact / electrical-model changes | InspectorTools |  |
| Button | Apply checked batch | InspectorTools | OnApplyJumperBatch ✓ |
| Button | Undo batch with fresh check | InspectorTools | OnUndoJumperBatch ✓ |
| Button | Redo batch with fresh check | InspectorTools | OnRedoJumperBatch ✓ |
| TextBox | BoardNameBox | InspectorTools |  |
| TextBox | BoardColumnsBox | InspectorTools |  |
| TextBox | BoardRowsBox | InspectorTools |  |
| TextBox | BoardRailsBox | InspectorTools |  |
| TextBox | BoardRailColumnsBox | InspectorTools |  |
| TextBox | BoardPitchBox | InspectorTools |  |
| TextBox | BoardWidthBox | InspectorTools |  |
| TextBox | BoardDepthBox | InspectorTools |  |
| TextBox | BoardHeightBox | InspectorTools |  |
| Button | Apply physical geometry | InspectorTools | OnApplyBoardGeometry ✓ |
| TextBox | BreadboardContactResistanceBox | InspectorTools |  |
| TextBox | BreadboardCopperResistanceBox | InspectorTools |  |
| TextBox | BreadboardInductanceBox | InspectorTools |  |
| TextBox | BreadboardCouplingBox | InspectorTools |  |
| TextBox | BreadboardRailBreakBox | InspectorTools |  |
| Button | Apply breadboard model | InspectorTools | OnApplyBreadboardProfile ✓ |
| ComboBox | Select a saved wire route | InspectorTools | OnWireRouteSelectionChanged ✓ |
| ComboBox | WireRoutingModeCombo | InspectorTools |  |
| TextBox | WireColorBox | InspectorTools |  |
| TextBox | WireRadiusBox | InspectorTools |  |
| Button | Apply wire appearance | InspectorTools | OnApplyWireAppearance ✓ |
| Button | Edit path bends | InspectorTools | OnToggleWireBendEditMode ✓ |
| Button | Edit exact controls / private Undo… | InspectorTools | OnEditExactWirePath ✓ |
| Button | Clear bend points | InspectorTools | OnClearWireBends ✓ |
| Button | Delete visual route | InspectorTools | OnDeleteWireRoute ✓ |
| Button | Captured cable identity / body inventory | InspectorTools | OnCableCaptureInventory ✓ |
| Button | Export captured geometry / identities CSV | InspectorTools | OnExportCableCaptureInventory ✓ |
| Button | Explain current mandatory clearance gate | InspectorTools | OnExplainAuthoredClearanceGate ✓ |
| Button | Prepare authored circular bends (amber preview) | InspectorTools | OnPrepareAuthoredWireBends ✓ |
| CheckBox | I accept geometry edit; supplied checks are not physical certification | InspectorTools |  |
| Button | Apply prepared bends to saved route | InspectorTools | OnApplyAuthoredWireBends ✓ |
| Button | Undo geometry | InspectorTools | OnUndoAuthoredWireBends ✓ |
| Button | Redo geometry | InspectorTools | OnRedoAuthoredWireBends ✓ |
| Button | Export prepared before/after controls CSV | InspectorTools | OnExportAuthoredWireBends ✓ |
| Button | Edit selected component parameters… | InspectorTools | OnEditSelectedLibraryPart ✓ |
| TextBox | ValueBox | InspectorTools |  |
| Button | Apply component value | InspectorTools | OnApplyValue ✓ |
| TextBox | DiodeEmissionBox | InspectorTools, DiodeParametersPanel |  |
| TextBox | DiodeSeriesResistanceBox | InspectorTools, DiodeParametersPanel |  |
| Button | Apply diode model | InspectorTools, DiodeParametersPanel | OnApplyDiodeParameters ✓ |
| TextBox | AmbientTemperatureBox | InspectorTools |  |
| Button | Apply environment | InspectorTools | OnApplyEnvironment ✓ |
| ComboBox | ProbeModeCombo | InspectorTools | OnProbeModeChanged ✓ |
| ComboBox | Select the physical breadboard used for placement and pin insertion |  | OnBreadboardSelectionChanged ✓ |
| Button | + Board |  | OnAddBreadboard ✓ |
| Button | ← |  | OnMoveBoardLeft ✓ |
| Button | → |  | OnMoveBoardRight ✓ |
| Button | ↑ |  | OnMoveBoardUp ✓ |
| Button | ↓ |  | OnMoveBoardDown ✓ |
| Button | ↻ |  | OnRotateBoard ✓ |
| Button | ⌁ |  | OnToggleWireTool ✓ |
| Button | ⏚ 0 V |  | OnPlaceVoltageReference ✓ |
| Button | ⏚ RET |  | OnChooseJumperRole ✓ |
| Button | + DC |  | OnChooseJumperRole ✓ |
| Button | ∿ SIG |  | OnChooseJumperRole ✓ |
| Button | Fit |  | OnCameraFit ✓ |
| Button | Iso |  | OnCameraIsometric ✓ |
| ComboBox | Automatic cable geometry; manual saved routes keep their own style |  | OnAutomaticCableModeChanged ✓ |
| Button | Top |  | OnCameraTop ✓ |
| Button | Front |  | OnCameraFront ✓ |
| Button | Studio |  | OnToggleWorkbenchAppearance ✓ |
| Button | Wire properties | CompactWireSelection | OnEditSelectedWire ✓ |
| Button | Delete | CompactWireSelection | OnCompactDeleteWire ✓ |
| Button | ✕ | CompactWireSelection | OnDismissWireSelection ✓ |
| Button | ✕ | ScopePanel | OnCloseScope ✓ |
| Button | ▶ Run | ScopePanel | OnRuntimePlay ✓ |
| Button | Roll | ScopePanel | OnChooseScopeRoll ✓ |
| Button | Ⅱ Pause | ScopePanel | OnRuntimePause ✓ |
| Button | ■ Reset | ScopePanel | OnRuntimeStop ✓ |
| Button | Hold frame | ScopePanel | OnHoldScope ✓ |
| Button | Fit | ScopePanel | OnAutoScaleScope ✓ |
| CheckBox | Auto range · include 0 V | ScopePanel | OnScopeDisplayOptionsChanged ✓, OnScopeDisplayOptionsChanged ✓ |
| CheckBox | Live time window | ScopePanel |  |
| TextBox | ScopeHistoryQueryStartBox | ScopePanel |  |
| TextBox | ScopeHistoryQueryEndBox | ScopePanel |  |
| Button | Use captured coverage | ScopePanel | OnUseHistoryQueryCoverage ✓ |
| Button | Inspect / pin | ScopePanel | OnInspectHistoryQuery ✓ |
| Button | Export pinned query (.zip) | ScopePanel | OnExportHistoryQuery ✓ |
| ComboBox | ScopeTopologyCombo | ScopePanel |  |
| ComboBox | ScopeChannelCombo | ScopePanel | OnScopeChannelChanged ✓ |
| ComboBox | ScopeCouplingCombo | ScopePanel |  |
| ComboBox | ScopeProbeCombo | ScopePanel | OnScopeProbeDefaults ✓ |
| CheckBox | Trace enabled | ScopePanel |  |
| Button | Attach tip | ScopePanel | OnArmScopeTip ✓ |
| Button | Attach ground | ScopePanel | OnArmScopeTip ✓ |
| Button | Unplug tip | ScopePanel | OnUnplugScopeTip ✓ |
| Button | Unplug ground | ScopePanel | OnUnplugScopeTip ✓ |
| CheckBox | Explicitly bond shared scope common to the circuit reference | ScopePanel |  |
| ComboBox | ScopeTriggerModeCombo | ScopePanel |  |
| ComboBox | ScopeTriggerChannelCombo | ScopePanel |  |
| ComboBox | ScopeSlopeCombo | ScopePanel |  |
| TextBox | ScopeCursorABox | ScopePanel |  |
| TextBox | ScopeCursorBBox | ScopePanel |  |
| Button | Measure selected CH | ScopePanel | OnMeasureScopeCursors ✓ |
| Button | Use captured span | ScopePanel | OnScopeCursorSpan ✓ |
| Button | Export captured frame (.zip) | ScopePanel | OnExportScopeCapture ✓ |
| CheckBox | Export measurements across whole raw capture (ignore cursor boxes) | ScopePanel |  |
| TextBox | ScopeExponentialStartBox | ScopePanel |  |
| TextBox | ScopeExponentialEndBox | ScopePanel |  |
| TextBox | ScopeExponentialTargetBox | ScopePanel |  |
| TextBox | ScopeExponentialFloorBox | ScopePanel |  |
| TextBox | ScopeExponentialTargetPerturbationBox | ScopePanel |  |
| ComboBox | ScopeExponentialPassiveMode | ScopePanel |  |
| TextBox | ScopeExponentialReferenceRsBox | ScopePanel |  |
| TextBox | ScopeExponentialReferenceLoadBox | ScopePanel |  |
| TextBox | ScopeExponentialReferenceStorageBox | ScopePanel |  |
| Button | Use latest raw span | ScopePanel | OnUseExponentialRawSpan ✓ |
| Button | Use after selected captured event | ScopePanel | OnUseExponentialAfterEvent ✓ |
| Button | Fit selected CH and pin | ScopePanel | OnFitScopeExponential ✓ |
| Button | Export pinned decay (.zip) | ScopePanel | OnExportScopeExponential ✓ |
| Button | Analyze captured raw CH | ScopePanel | OnAnalyzeScopeRaw ✓ |
| CheckBox | Include explicit-reference step observations and export | ScopePanel |  |
| TextBox | ScopeStepInitialBox | ScopePanel |  |
| TextBox | ScopeStepTargetBox | ScopePanel |  |
| TextBox | ScopeStepReferenceBox | ScopePanel | OnScopeStepReferenceEdited ✓ |
| TextBox | ScopeStepToleranceBox | ScopePanel |  |
| TextBox | ScopeStepTailBox | ScopePanel |  |
| Button | Use captured start as step reference | ScopePanel | OnUseScopeStepStart ✓ |
| Button | List captured law receipts | ScopePanel | OnListScopeCapturedEvents ✓ |
| Button | Use chosen law boundary | ScopePanel | OnUseScopeCapturedEvent ✓ |
| ComboBox | ScopeCapturedEventCombo | ScopePanel |  |
| TextBox | ScopeBoundaryBeforeBox | ScopePanel |  |
| TextBox | ScopeBoundaryAfterBox | ScopePanel |  |
| Button | Inspect and pin raw neighborhood | ScopePanel | OnInspectScopeBoundaryNeighborhood ✓ |
| Button | Export pinned neighborhood (.zip) | ScopePanel | OnExportScopeBoundaryNeighborhood ✓ |
| Button | Apply settings | ScopePanel | OnApplyScope ✓ |
| Button | Apply + acquire | ScopePanel | OnAcquireScope ✓ |
| Button | Apply selected output · keep running | GeneratorEditorPanel | OnApplyGenerator ✓ |
| Button | ✕ | GeneratorEditorPanel | OnCloseGeneratorEditor ✓ |
| Button | Apply + run | GeneratorEditorPanel | OnApplyAndRunGenerator ✓ |
| Button | Ⅱ Pause | GeneratorEditorPanel | OnRuntimePause ✓ |
| Button | All outputs off | GeneratorEditorPanel | OnAllGeneratorOff ✓ |
| ComboBox | GeneratorChannelCombo | GeneratorEditorPanel | OnGeneratorChannelChanged ✓ |
| CheckBox | Selected output enabled · Apply commits | GeneratorEditorPanel |  |
| ComboBox | GeneratorWaveCombo | GeneratorEditorPanel |  |
| ComboBox | GeneratorModeCombo | GeneratorEditorPanel |  |
| ComboBox | GeneratorLoadCombo | GeneratorEditorPanel |  |
| Button | Attach + | GeneratorEditorPanel | OnArmGeneratorTip ✓ |
| Button | Attach − | GeneratorEditorPanel | OnArmGeneratorTip ✓ |
| Button | Unplug + | GeneratorEditorPanel | OnUnplugGeneratorTip ✓ |
| Button | Unplug − | GeneratorEditorPanel | OnUnplugGeneratorTip ✓ |
| CheckBox | Explicitly bond negative to circuit ground | GeneratorEditorPanel |  |
| TextBox | GeneratorArbitraryBox | GeneratorEditorPanel |  |
| Button | Choose safe source sampling | GeneratorEditorPanel | OnAutoGeneratorTiming ✓ |
| Button | ✕ | SupplyEditorPanel | OnCloseSupplyEditor ✓ |
| Button | CH 1 | SupplyEditorPanel | OnSelectSupplyChannel ✓ |
| Button | CH 2 | SupplyEditorPanel | OnSelectSupplyChannel ✓ |
| Button | CH 3 | SupplyEditorPanel | OnSelectSupplyChannel ✓ |
| Button | CH 4 | SupplyEditorPanel | OnSelectSupplyChannel ✓ |
| ComboBox | SupplyChannelCombo | SupplyEditorPanel | OnSupplyChannelChanged ✓ |
| TextBox | SupplyVoltageBox | SupplyEditorPanel |  |
| TextBox | SupplyCurrentBox | SupplyEditorPanel |  |
| CheckBox | Output enabled | SupplyEditorPanel |  |
| Button | Apply this channel | SupplyEditorPanel | OnApplySupplyChannel ✓ |
| Button | Measure / run DC operating point | SupplyEditorPanel | OnRunOperatingPoint ✓ |
| ComboBox | SupplyRangeCombo | SupplyEditorPanel |  |
| TextBox | SupplyOvpBox | SupplyEditorPanel |  |
| TextBox | SupplyResistanceBox | SupplyEditorPanel |  |
| TextBox | SupplyCapacitanceBox | SupplyEditorPanel |  |
| TextBox | SupplyNoiseBox | SupplyEditorPanel |  |
| TextBox | SupplyNoiseRateBox | SupplyEditorPanel |  |
| TextBox | SupplyNoiseSeedBox | SupplyEditorPanel |  |
| CheckBox | OCP: latch OFF instead of sustained CC | SupplyEditorPanel |  |
| CheckBox | Explicitly bond negative to circuit ground | SupplyEditorPanel |  |
| Button | Reset protection latch | SupplyEditorPanel | OnResetSupplyTrip ✓ |
| Button | Attach + | SupplyEditorPanel | OnArmSupplyTip ✓ |
| Button | Attach − | SupplyEditorPanel | OnArmSupplyTip ✓ |
| Button | Unplug + | SupplyEditorPanel | OnUnplugSupplyTip ✓ |
| Button | Unplug − | SupplyEditorPanel | OnUnplugSupplyTip ✓ |
| Button | ALL OUTPUTS OFF | SupplyEditorPanel | OnAllSupplyOff ✓ |
| ComboBox | StudioLightingCombo | WorkbenchAppearancePanel |  |
| Slider | StudioExposureSlider | WorkbenchAppearancePanel |  |
| Slider | StudioAccentSlider | WorkbenchAppearancePanel |  |
| CheckBox | Gentle ambient motion | WorkbenchAppearancePanel |  |
| CheckBox | Full studio details | WorkbenchAppearancePanel |  |
| Button | Apply studio lighting | WorkbenchAppearancePanel | OnApplyStudioLighting ✓ |
| CheckBox | Enable voltage / current overlays globally | WorkbenchAppearancePanel | OnElectricalVisualMasterChanged ✓, OnElectricalVisualMasterChanged ✓ |
| CheckBox | Move symbolic arrows with accepted time (off = static directions) | WorkbenchAppearancePanel |  |
| CheckBox | Conventional-current direction arrows | WorkbenchAppearancePanel |  |
| CheckBox | Signed terminal-voltage bars | WorkbenchAppearancePanel |  |
| TextBox | ElectricalVoltageReferenceBox | WorkbenchAppearancePanel |  |
| TextBox | ElectricalCurrentReferenceBox | WorkbenchAppearancePanel |  |
| Button | Apply global V/I mapping | WorkbenchAppearancePanel | OnApplyElectricalVisualPreferences ✓ |
| Button | Inspect selected part / wire / lead V/I… | WorkbenchAppearancePanel | OnInspectSelectedElectricalVisual ✓ |
| Button | Inspect accepted electrical graphics… | WorkbenchAppearancePanel | OnInspectElectricalVisualFrame ✓ |
| Button | Explain missing / stationary V/I markers… | WorkbenchAppearancePanel | OnInspectElectricalPresentation ✓ |
| Button | Pin current V/I for pause / reset comparison | WorkbenchAppearancePanel | OnPinElectricalCheckpoint ✓ |
| Button | Compare current V/I with pinned checkpoint… | WorkbenchAppearancePanel | OnCompareElectricalCheckpoint ✓ |
| Button | Clear historical V/I checkpoint | WorkbenchAppearancePanel | OnClearElectricalCheckpoint ✓ |
| Button | Export pinned electrical graphics (.zip) | WorkbenchAppearancePanel | OnExportElectricalVisualFrame ✓ |
| ComboBox | WorkbenchSurfaceCombo | WorkbenchAppearancePanel | OnWorkbenchSurfaceSelectionChanged ✓ |
| ComboBox | WorkbenchBackgroundCombo | WorkbenchAppearancePanel | OnWorkbenchBackgroundSelectionChanged ✓ |
| TextBox | #RRGGBB or #AARRGGBB | WorkbenchAppearancePanel |  |
| TextBox | #RRGGBB or #AARRGGBB | WorkbenchAppearancePanel |  |
| TextBox | DeskMatColorBox | WorkbenchAppearancePanel |  |
| TextBox | DeskMatTrimColorBox | WorkbenchAppearancePanel |  |
| Button | Apply custom desk | WorkbenchAppearancePanel | OnApplyCustomDeskColors ✓ |
| Button | Use preset | WorkbenchAppearancePanel | OnResetCustomDeskColors ✓ |
| TextBox | BackdropTopColorBox | WorkbenchAppearancePanel |  |
| TextBox | BackdropBottomColorBox | WorkbenchAppearancePanel |  |
| Button | Apply custom background | WorkbenchAppearancePanel | OnApplyCustomWorkbenchBackground ✓ |
| Button | Preset | WorkbenchAppearancePanel | OnResetCustomWorkbenchBackground ✓ |
| Button | ▤ |  | OnOpenWorkspaceDock ✓ |
| Button | ⚙ |  | OnOpenWorkspaceDock ✓ |
| Button | ∿ |  | OnOpenWorkspaceDock ✓ |
| Button | LOG |  | OnOpenWorkspaceDock ✓ |
| Button | ≡ |  | OnOpenWorkspaceDock ✓ |
| Button | DC |  | OnOpenWorkspaceDock ✓ |
| Button | GEN |  | OnOpenWorkspaceDock ✓ |
| Button | SCP |  | OnOpenWorkspaceDock ✓ |
| Button | ◈ |  | OnOpenWorkspaceDock ✓ |
| Button | Apply output | RightDockHost | OnApplyGenerator ✓ |
| CheckBox | Pin | RightDockHost |  |
| Button | ↗ | RightDockHost | OnFloatWorkspaceDock ✓ |
| Button | □ | RightDockHost | OnMaximizeWorkspaceDock ✓ |
| Button | — | RightDockHost | OnHideWorkspaceDock ✓ |
| ComboBox | LabDiagnosticLevel | LabDiagnosticsHost | OnLabDiagnosticLevelChanged ✓ |
| Button | Export recent log | LabDiagnosticsHost | OnLabDiagnosticExport ✓ |
| TextBox | LabDiagnosticOutput | LabDiagnosticsHost |  |
| TextBox | ResultBox | AnalysisResultsHost |  |
