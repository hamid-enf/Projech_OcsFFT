# Expanded component library — inspection foundation

## Delivered scope

The right-side laboratory library tools now open **Expanded families / datasheet catalog**. The catalog contains 16 independent families and 220 requested type definitions with priority/search filters. These are requirements, **not 220 implemented components**. The existing executable educational discrete library is unchanged. This new browser does not place parts, invent terminals, substitute a supported primitive or modify an accepted run.

Physical package references, exact manufacturer/ordering identities, pin functions, electrical/thermal extraction rows, source documents and behavior definitions are independent records. Multiple exact parts can reference one package without sharing quantities. IGBT remains independent from MOSFET; instrumentation amplifiers remain amplifier types; digital potentiometers are explicitly IC types. A transformer requirement explicitly says winding ratio and wiring determine step-up/down, not the package label.

## First manufacturer extraction

- Manufacturer: onsemi.
- Exact ordering code: **2N3904BU**, listed on page 6, Ordering Information.
- Original source: https://www.onsemi.com/download/data-sheet/pdf/2n3904-d.pdf
- Retrieved: 2026-12-06.
- Main datasheet revision/date: **Unknown**; retrieval date and extraction revision do not substitute for them.
- Page 1: maximum ratings, thermal characteristics and pin-number/function marking diagram.
- Page 2: selected electrical characteristics, including hFE **minimum 100 / maximum 300** at IC=10 mA, VCE=1 V, TA=25 degC. Typical remains null/Unknown. Pulse-test note applicability is retained; uncertain parsed inequalities were not reconstructed.
- The page-6 TO-92-3 LF package entry is retained, but its association with CASE 135AN vs CASE 135AR and the mechanical drawings' numeric axis/callout associations were not verified from the parsed text. Dimensions and physical viewing orientation remain unqualified. No guessed TO-92 mesh is enabled.
- Typical plotted curves were not digitized. Intrinsic saturation current, reverse beta, full SOA and missing dynamic/temperature laws remain Unknown. Datasheet gain/capacitance/bandwidth limits do not uniquely define an Ebers-Moll/Gummel-Poon model.

This is a referenced extraction, not manufacturer authentication, a complete model fit, runtime verification or release qualification. Other requested example part numbers have not been bulk-created with borrowed specifications.

## External data format

`OcsFFT.Core/Lab/Parts/ExpandedComponents.json` is an embedded catalog, also exportable as a complete schema-1 JSON file. New exact part numbers can be added in JSON without modifying Core if they reference declared types, packages, behavior records and documents. The browser loads a replacement catalog only after structural validation and a semantic revision-change review. Cancel/failure preserves the prior catalog. Import never downloads source URLs or runs code.

All fields are explicit. Duplicate/unknown keys, unresolved references, duplicate manufacturer/exact ordering identities, inconsistent pin inventories, invalid enum names, nonfinite values and invalid min/typ/max ordering are refused. Unknown quantities require a reason and no invented numeric value/evidence. Known rows require document/page/table/row evidence and explicit test conditions. Absolute maximum ratings cannot populate a typical slot. Every exact ordering identity requires its own source reference. JSON cannot claim executable geometry or simulation adapters.

Missing min/typ/max slots stay null. There is no midpoint fallback, cross-part copying or silent unit/condition conversion. Observation comparison only compares reported bounds when supplied units and condition text match exactly; even then it does not establish SOA or safe operation. Independent-part comparison explains why a shared outline/pin label is not interchangeability. Revision review reports changes in each numeric slot, conditions, sources, pin roles, package references and behavior claims.

Available exports: complete catalog JSON, filtered search CSV, electrical/thermal CSV, package-dimension CSV, selected evidence/validation report, source inventory, declared family coverage and revision/independent-part reviews. User text exported to CSV is quoted and spreadsheet-formula-prefixed cells are escaped. File writes use a same-directory temporary file before replacement.

## Not delivered yet

No new switch, BJT, MOSFET, IGBT, op-amp, relay, lamp, potentiometer, thyristor, sensor or regulator solver/scene adapter is enabled by this foundation. No manufacturer CAD, physically qualified new package mesh, moving actuator, contact arc/bounce/wear, charge-conserving transistor model, amplifier pole/noise model or thermal/failure history is claimed. The requested implementation priorities and required quantities are represented for review, not marked completed.

Source fixtures are authored and registered for strict import, min/typ/max preservation, Unknown handling, independent families, ordering evidence and model-activation refusal. They were **not executed**. No build, executable test, CI or `tools/static_checks.py` was run.
