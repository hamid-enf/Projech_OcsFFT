# Fix for owner-reported Release build errors after effc185

The owner supplied a Windows `dotnet build OcsFFT.sln -c Release` log reporting 40 Core compiler errors. This change addresses the reported source causes; it does not claim a successful new build.

- PhysicalAssemblySession: enclose all constitutive step caps in one component foreach block, and enclose track/hold, weighted DAC and mux memory initialization in a component foreach block. Previously unbraced statements referred to an out-of-scope `part`.
- PinId: define == and != through the existing IEquatable implementation, preserving the existing identity/hash semantics for topology, harness and contact-inventory comparisons, including default identities.
- PhysicalAssemblyTests: inspect the dictionary Count rather than the IEnumerable Keys method group. Add equality/default/hash regression assertions for PinId (authored only; NotRun).
- WeightedDacInterval: export the existing constitutive Word, not the nonexistent Selected property; name the CSV column word.
- PhysicalPassiveIncrementalNetwork: name the local depletion and diffusion laws distinctly from the enclosing network model.
- AssemblyConstructionLedger: distinguish leadMaterial from the nested physical-lead iteration variable.

Validation performed: source inspection of the reported declarations/usages, changed-source C# tree-sitter grammar inspection (six files, no parser errors), and git diff whitespace check. No build, tests, runtime simulation, CI dispatch or tools/static_checks.py execution was performed by the agent. The owner's next Windows build is needed to reveal any subsequent compiler errors, including App errors previously blocked by the Core failure.
