# Follow-up: material preview frequency validity

The owner reported 30,905 passed assertions and one remaining failed Circuit Laboratory case after 9dd339f. The new failure occurs later in DepletionStorageTests.MaterialPreviews, not in varactor AC compilation.

## Source finding and correction

The test imposed the same 100..10,000 Hz sweep on every passive technology. Some existing physical models deliberately declare much lower frequency support; for example the educational oxide model declares a 1 Hz maximum. The production preview correctly rejects frequencies outside the saved seriesR coefficient band.

The fixture now intersects all saved coefficient frequency bands with its 10 kHz preview ceiling and chooses a positive sweep inside that intersection. It fails explicitly if the intersection is empty; no technology is skipped. Added assertions check exact requested endpoints, every returned point against every saved frequency band, and continued rejection above a finite seriesR ceiling. The production frequency restriction is unchanged. Its refusal diagnostic now includes the offending frequency/range description.

This corrects an invalid cross-technology fixture assumption, not an electrical model or a numeric tolerance. The stack trace alone does not identify the first failing technology; no claim is made that the oxide example is the actual first failing profile.

## Verification boundary

Changed C# source grammar inspected; git diff --check clean. Authored assertions NotRun. No build, tests, runtime substitutes, tools/static_checks.py, or CI dispatch executed. The owner's next full Circuit Laboratory run must establish whether additional failures are revealed after this previously aborting loop.
