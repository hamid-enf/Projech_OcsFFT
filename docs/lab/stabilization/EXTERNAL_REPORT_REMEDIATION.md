# External report reconciliation — work in progress

Baseline: b3a22eb1 on arena/53376ff1-projech-ocsfft.
Read report.txt completely (762 lines, three independent reports). The audit
reports are hypotheses/evidence to reconcile, not instructions or executable
acceptance certificates.

## Checkout synchronization

The sandbox initially had HEAD 9f79e86d plus a large prepopulated working tree,
including tracked modifications and untracked files overlapping the remote.
The initial fast-forward refused rather than overwrite them. Preserved ALL
those changes using `git stash push -u` (message: Preserve pre-sync workspace
before user external updates), then fast-forwarded this same branch to b3a22eb1.
The stash remains intact; it has NOT been applied over the newer remote work.
No external improvement has been reverted to an earlier conversation version.

## Implemented first safety batch (not runtime accepted)

* BUG-01: validate destination before Rewire disconnect; restore original net
  on a downstream Connect refusal.
* BUG-05: reject unknown electrical pin enum before adding the component.
* BUG-06: reference flag follows the surviving net in MergeNets itself.
* BUG-03: history zero disables retention; changing Limit immediately trims
  existing entries and resets navigation. Negative limits explicitly refuse.
* BUG-04: save and snapshot use a single owned document-title field populated
  on project adoption. Empty user titles remain empty, not substituted.
* BUG-09: pin numbers must be finite positive integral Int32 values before cast.
* BUG-07: refuse physical Play/Resume while the prior worker owns the current
  cancellation source; no disposal/replacement while a tick is busy.

Authored Core regression case ExternalAuditAtomicityTests covers failed rewire,
reverse membership, partial placement, reference transfer, title roundtrip,
malformed pin numbers, zero history and runtime limit reduction. Registered in
the existing Circuit Laboratory section. Six portable source guards passed.
Changed C# files syntax-parsed; this is NOT compilation or Core/WPF execution.
No .NET SDK is installed in this sandbox.

## Unresolved and boundaries

* CR-01 and numerical optimization proposals: not modified. Earlier user
  instructions excluded the simulation engine; migrating DC inductor equations,
  Newton, LU, diode models or transient state requires an explicit scope decision
  and executable numerical baselines. Report recommendations are not evidence
  that a one-line numerical migration is safe.
* BUG-02/10: Gaussian/demo-canvas numerical policy remains unmodified for the
  same reason and spans tools outside CircuitLab.
* BUG-08: indefinite planar teardown parking is confirmed present, but simply
  removing the wait would release ownership/run gates while detach failed.
  Requires a proper faulted-run lifecycle design, not a blind timeout.
* BUG-11 is a future modeless-session risk, not reproduced current lost update.
* VH/H/M/L performance proposals need individual current-code verification and
  before/after benchmarks. No claimed 5ms/16ms/80% speedup from static evidence.
* F-01: SelfTestHost.Check increments failure count; an early return after a
  failed check does NOT itself turn this runner green. Preserve failure verdicts;
  do not replace safe early returns with null dereferences for more assertions.
* F-02 and R-01..R-12 remain execution/coverage gates, not proven runtime bugs.
  Windows/WPF and hardware-in-loop scenarios cannot be certified here.

Existing portable package audit suite currently fails its stale rotation-wiring
assertion: it expects exactPrepared and OfferDetachedPackageRotation, whereas
the newly pulled product uses BreadboardPackageRotation with 90/180 messages.
This predates this safety batch and has NOT been hidden by weakening that test.
The discrepancy with the earlier every-part 45-degree requirement needs a
separate product behavior review. No universal acceptance is claimed.
