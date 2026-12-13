# Local reference import and conditioned evidence

This is reference-library tooling, not a new IC solver or a manufacturer-qualified library. It does not change accepted voltage/current graphics, circuit state or global graphics preferences.

## Native CAD workflow

Open the exact-part reference browser, then **Stage local native CAD / reference manifest**. Local EAGLE XML `.lbr` input is limited to 2 MiB. XML external DTD resolution is disabled, source URLs are metadata only, and processing instructions are not executed. Parsing is restricted to a library, with element, nesting and selectable-device budgets.

1. Open a local library. No device is selected automatically.
2. Select a specific deviceset/device/package, including an empty device suffix when the source explicitly uses one.
3. Supply the claimed manufacturer, full ordering code including suffix, source publisher, HTTPS metadata URL, revision, licensing basis/URL, UTC retrieval date and identity evidence.
4. Extract and read the adoption plan and omissions. Preview the staged source graphics before adopting.
5. Explicitly confirm session adoption. Conflicting exact identities or source receipts refuse the whole merge; there is no replacement option. Identical normalized records may be skipped, without implying electrical equivalence.
6. Save the session reference catalog explicitly to retain it. Reopen that JSON through the same staging flow. The embedded library, circuit project and settings are not overwritten.

Top-side unrotated rectangular SMD lands, one-to-one pad/signal mappings, straight wires, package circles and cardinal symbol-pin endpoints are supported. Through-hole pads, rotated/mirrored lands, curved wires, multi-land signals and unsupported symbol constructs refuse extraction. Omitted package text/rectangles/polygons/holes and symbol text are disclosed, not reconstructed. Pin lead-length style and internal electrical topology are not inferred. These are CAD coordinates, not verified package-body dimensions or 3D height.

The original native byte digest and normalized reference-manifest digest are different identities. Owner-supplied provenance is not independently authenticated. A local file path and unrelated library devices are not copied into a reference card. Combined bench bundles include the current session manifest and a bounded queue of the latest eight adoption receipts; this is explicitly not a complete import audit.

## Conditioned numeric evidence

Choose a reference, then **Inspect conditioned electrical / mechanical evidence**. This opens a separate, nonpersistent dossier inspector. It does not install facts in the catalog or apply them to the solver. No primary datasheet has been newly authenticated by this feature.

The strict JSON schema has these required fields, with no unknown or duplicate fields:

- Root: `schemaVersion` (1), `manufacturer`, `partNumber`, `documents`, `facts`.
- Document: `id`, `publisher`, `title`, `url` (HTTPS metadata only), `revision`, `sha256` (64 hexadecimal characters of the original document bytes).
- Fact: `id`, `domain` (`electrical` or `mechanical`), `quantity`, `unit`, `minimum`, `nominal`, `maximum`, `conditions`, `locator`, `quotation`, `documentId`.

All three numeric fields are required; use explicit `null` for unknown limits. At least one must be finite and supplied. Supplied values must be ordered minimum ≤ nominal ≤ maximum. They must belong to the same stated conditions. No value is guessed, no unit conversion is performed, and a typical value is not inferred from limits. A dossier must contain at least one source document and one fact, at most 16 documents and 128 facts, within 256 Ki characters. Exact manufacturer and complete ordering code must match the selected reference literally.

Use an actual source quotation and page/table/figure locator; placeholders do not establish evidence. The parser checks structure, not whether a quotation is true or the publisher is genuine. Local document matching compares at most 32 MiB of explicitly selected bytes with the claimed digest. A match establishes only byte identity. It does not authenticate authorship, validate numeric extraction, or transfer any manufacturer verification. Selecting another document or loading another dossier clears the receipt. No PDF interpreter is invoked, no document is executed, and no URL is fetched.

Search operates on literal quantity/unit/condition/citation strings. Revision comparison requires the same exact part identity, keys facts by supplied stable IDs and shows added/removed/changed assertions. Numeric B−A deltas appear only when domain, quantity, unit and conditions match literally; missing/overflowing values produce no delta. String equality does not prove comparable measurement methods. Neither revision is adopted or preferred automatically.

Explicit report export retains the current limited byte-match receipt if present. Evidence-exchange ZIP instead contains the literal dossier JSON, report, CSV, document inventory, linked reference manifest and release-boundary statement, with **no document-byte-match receipt** and no original source document. CSV string cells receive a leading apostrophe against spreadsheet formula interpretation; JSON remains the exact-string source. Dossier text digest is over UTF-8 text, not original file encoding/BOM and not source-document bytes.

## Validation status

Source-only syntax/member inspection and authored fixtures are not compilation or runtime verification. New import, merge and dossier fixtures are registered in `SelfTestHost` for the owner's combined run; the agent has not executed them, any build, CI or `tools/static_checks.py`. Windows dialog layout, real native files, file-system failure behavior and combined owner acceptance remain unverified. No balanced-laboratory readiness claim follows from this delivery.
