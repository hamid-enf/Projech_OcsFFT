# STOP acknowledgement and stale verdict — R282.512

The actual `EnfDevice.Stop` is exercised with the synthetic `HandshakeBoard` command plane. Seven explicit non-OK statuses, a faulted active SID, an OK response with legacy empty counters, a normal OK with finals, and a timeout are tested. A non-OK status now raises the same refusal form used by other commands. Both a refusal and a timeout invalidate old finals and retire the **host** SID; the board's physical state remains unknown. An OK with no counters is accepted for backward compatibility but `LastFinals.Valid` stays false. A successful ACK still does not prove all data reached Scope.

Scope logs an exception from the device Stop and names the STOP as unconfirmed in the eventual UI verdict; a generation token prevents an old queued verdict from replacing the hint of a newer run even if that run has already stopped. The actual guard is executed against fake fields; the rest of the asynchronous UI wiring is checked with negative source controls. Scope still detaches taps before STOP, the 250 ms pause is not a drain, and a valid packet arriving after the reply can be ignored. Firmware final DMA/NDTR/cache, late UDP, physical stop and replay/recovery are **not** fixed here. Host `Idle` is not evidence the board stopped.

Using the [build playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md), compile current Core/Transport then run `run_linux.py`, `run_mutations.py`, `run_ui.py` and `test_wiring.py` in new scratch directories. The same behavioral fixture was **3 pass / 8 fail** on R511 and **11/0** on R512; **5/5** compiled Transport mutants and **5/0** fake generation checks. `StartRaceProbe` remains **64/0** synthetic. None of these runs Windows/WPF, hardware, network loss in production or proves zero loss.

R535: the original structural guard failed on R534 because R530 added a third
correctly generation-gated accounting callback while the test still required
exactly two. The corrected guard checks the accounting, ENF wire verdict and
non-ENF STOP failure callbacks *individually*; it has **13/13** negative source
controls, including removing each of the three guards separately. This was a
test maintenance issue, not proof of a product regression. These callbacks
still require an actual Windows/WPF test for runtime routing.
