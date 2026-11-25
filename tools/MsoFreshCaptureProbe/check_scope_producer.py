#!/usr/bin/env python3
"""Run selected real Scope producer methods/blocks with synthetic dependencies.

Checks AUTO, history/trigger feeds, the rolling lease, frozen provenance and
retired fault guards against the real hub. This is NOT WPF, Windows or board
validation. --emit-cs writes a NEW source for a separately supplied compiler.
"""
import argparse
import importlib.util
from pathlib import Path
import re
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("scope_extract", str(ROOT / "tools/CaptureGapProbe/check_scope_stub.py"))
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
extract = module.extract_method


def calls(text, needle):
    result, offset = [], 0
    while True:
        start = text.find(needle + "(", offset)
        if start < 0:
            return result
        opening = start + len(needle)
        depth, i = 0, opening
        while i < len(text):
            if text[i] == "(": depth += 1
            elif text[i] == ")":
                depth -= 1
                if depth == 0:
                    result.append(text[start:i + 1])
                    offset = i + 1
                    break
            i += 1
        else:
            raise ValueError("unterminated call " + needle)


def wiring_errors(source):
    """Guard that extracted snippets are genuinely wired to their owners."""
    errors = []
    try:
        spawn = extract(source, "private void SpawnDrainWorker(")
        loop = extract(source, "private void DrainWorkerLoop(")
        tick = extract(source, "private void RunDrainTick(")
        process = extract(source, "private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,")
        display = extract(source, "private void DisplayTriggered(")
        auto = extract(source, "private void AutoSweep(")
        stop = extract(source, "private string StopRunDevice(")
        trigger_loop = extract(source, "private void TriggerLoop(")
        collect = extract(source, "private bool CollectTriggeredWindows(")
        segmented = extract(source, "private bool RunSegmentedCapture(")
        segment = extract(source, "private void PushSegmentHistory(")
        display_latest = extract(source, "private void DisplayLatestTriggered(")
        front_end = extract(source, "private ChannelFrontEndState[] ApplyChannelFrontEnd(")
        holder = extract(source, "private sealed class TriggerDisplay")
        def ordered(body, *tokens):
            positions = [body.find(token) for token in tokens]
            return min(positions) >= 0 and positions == sorted(positions)
        all_calls = calls(tick, "ProcessAcquiredChunk")
        checks = [
            (source.count("out _tapProducer);") == 2, "both run starts must return the producer lease"),
            ("new DrainTapContext(_tapProducer)" in spawn and
             "DrainWorkerLoop(gen, retiree, exitAnnounce, tapContext)" in spawn,
             "spawn must retain the run lease before starting the worker"),
            ("RunDrainTick(myGen, tapContext)" in loop, "worker must pass its context to the tick"),
            (len(all_calls) == 5 and all("tapContext" in call for call in all_calls),
             "all five rolling processing paths must carry the same worker context"),
            ("TryNoteGap(tapContext.Producer, ch, gapOut)" in process and
             "TryFeedObservedChunk(tapContext.Producer, ch, chunk, observedFrontEnd, tapSubscriptionEpoch)" in process,
             "rolling gap and observed feed must use the worker's producer"),
            ("TryRunStopped(_tapProducer)" in stop, "stop must use the run's producer"),
            ("bool publishTriggeredTap = requireRunning && producer != null && ScopeTapHub.HasSubscribers;" in display and
             "object tapWindowId = publishTriggeredTap ? new object() : null;" in display and
             "TryFeedObservedTriggeredWindow(requireRunning, producer, tapWindowId, ch, window, frontEnd, capturedSubscriptionEpoch)" in display,
             "display must use the captured producer, gate history and share a lightweight event identity"),
            (source.count("ScopeTapProducer triggerProducer = _tapProducer;") == 2 and
             source.count("TriggerLoop(generation, triggerProducer)") == 2 and
             "RunSegmentedCapture(generation, producer)" in trigger_loop and
             "CollectTriggeredWindows(generation, producer)" in trigger_loop and
             "new TriggerDisplay(captured, generation, producer, capturedFrontEnds, capturedSubscriptionEpoch)" in collect and
             "DisplayTriggered(latest.Capture, true, latest.Producer, latest.FrontEnds, latest.SubscriptionEpoch)" in display_latest and
             "PushSegmentHistory(collector, queues, pushed, generation, producer, segmentTriggerChannel, segmentTriggerType)" in segmented and
             "if (generation != _triggerGeneration) return;" in segment and
             "DisplayTriggered(captured, true, producer, capturedFrontEnds, capturedSubscriptionEpoch)" in segment and
             "DisplayTriggered(result, false, null, null, -1L)" in source,
             "trigger workers, both display paths and history must carry the correct captured lease"),
            ("TryFeedObservedTriggeredWindow(true, _tapProducer, tapWindowId, ch, chunk, observedFrontEnd, tapSubscriptionEpoch)" in auto,
             "AUTO must share a logical sweep key and each channel's observation"),
            (ordered(process, "long tapSubscriptionEpoch = observeTapFrontEnd ? ScopeTapHub.MsoSubscriptionEpoch : -1L;",
                     "BeginFrontEndObservation()", "chunk = _chanCfg[ch].Process(chunk);",
                     "TryCompleteFrontEndObservation(frontEndRevision, out observedFrontEnd)",
                     "TryMarkFrontEndUnverified(tapContext.Producer, ch, tapSubscriptionEpoch)",
                     "if (chunk.Length == 0) return chunk;",
                     "TryFeedObservedChunk(tapContext.Producer, ch, chunk, observedFrontEnd, tapSubscriptionEpoch)") and
             ordered(auto, "long tapSubscriptionEpoch = observeTapFrontEnd ? ScopeTapHub.MsoSubscriptionEpoch : -1L;",
                     "BeginFrontEndObservation()", "chunk = _chanCfg[ch].Process(chunk);",
                     "TryCompleteFrontEndObservation(frontEndRevision, out observedFrontEnd)",
                     "TryFeedObservedTriggeredWindow(true, _tapProducer, tapWindowId, ch, chunk, observedFrontEnd, tapSubscriptionEpoch)"),
             "rolling and AUTO observations must surround actual Process and reach the feed"),
            (ordered(front_end, "subscriptionEpoch = -1L;", "if (observeTapFrontEnd) subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;",
                "BeginFrontEndObservation()", "CaptureFilterState()",
                "_chanCfg[ch].Prime(window[0]);", "_chanCfg[ch].Process(window);",
                "_chanCfg[ch].RestoreFilterState(saved);",
                "TryCompleteFrontEndObservation(revision, out observed[ch])"),
             "trigger observation must cover priming, processing and state restore"),
            ("public readonly ChannelFrontEndState[] FrontEnds;" in holder and
             "public readonly long SubscriptionEpoch;" in holder and
             "FrontEnds = frontEnds;" in holder and "SubscriptionEpoch = subscriptionEpoch;" in holder and
             ordered(collect, "capturedFrontEnds = ApplyChannelFrontEnd(result, out capturedSubscriptionEpoch)",
                     "new TriggerDisplay(captured, generation, producer, capturedFrontEnds, capturedSubscriptionEpoch)") and
             ordered(segment, "capturedFrontEnds = ApplyChannelFrontEnd(new TriggeredCaptureResult { Windows = windows }, out capturedSubscriptionEpoch)",
                     "DisplayTriggered(captured, true, producer, capturedFrontEnds, capturedSubscriptionEpoch)"),
             "both trigger paths must carry their capture-time observations with their window"),
            ("if (myGen != Volatile.Read(ref _drainGeneration)) return;\n                                Stop(" in loop,
             "queued drain-fault stop must recheck the generation"),
        ]
        auto_empty = extract(auto, "if (chunk == null || chunk.Length == 0)\n                {")
        checks.append((ordered(auto_empty, "if (observedFrontEnd == null && ScopeTapHub.HasSubscribers)",
                       "ScopeTapHub.TryMarkFrontEndUnverified(_tapProducer, ch, tapSubscriptionEpoch);", "continue;"),
                       "AUTO unverified empty output must retire the old MSO tail"))
        errors.extend(message for ok, message in checks if not ok)
    except (ValueError, IndexError) as exc:
        errors.append("scope producer extraction failed: " + str(exc))
    return errors


def generated_source(scope_source=None):
    source = (scope_source or ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs").read_text(encoding="utf-8-sig")
    errors = wiring_errors(source)
    if errors:
        raise ValueError("; ".join(errors))
    display = extract(source, "private void DisplayTriggered(")
    process = extract(source, "private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,")
    tick = extract(source, "private void RunDrainTick(")
    loop = extract(source, "private void DrainWorkerLoop(")
    fault = re.search(r'if \(myGen != Volatile\.Read\(ref _drainGeneration\)\) return;\s*Stop\("drain worker: 10 straight tick faults — " \+ why\);', loop)
    if fault is None:
        raise ValueError("guarded queued fault body missing")
    display_guard = re.search(r'bool publishTriggeredTap = requireRunning && producer != null && ScopeTapHub\.HasSubscribers;'
                              r'[\s\S]*?object tapWindowId = publishTriggeredTap \? new object\(\) : null;', display)
    rolling_gap = re.search(r'ScopeTapHub\.TryNoteGap\(tapContext\.Producer, ch, gapOut\);', process)
    rolling_observation = re.search(r'bool frontEndHadSamples = chunk.Length > 0;'
        r'[\s\S]*?TryCompleteFrontEndObservation\(frontEndRevision, out observedFrontEnd\);', process)
    empty_mark = re.search(r'if \(chunk.Length == 0 && frontEndHadSamples && observedFrontEnd == null && ScopeTapHub\.HasSubscribers\)'
        r'\s*ScopeTapHub\.TryMarkFrontEndUnverified\(tapContext\.Producer, ch, tapSubscriptionEpoch\);', process)
    if display_guard is None or rolling_gap is None or rolling_observation is None or empty_mark is None:
        raise ValueError("actual scope publication/gap guard missing")
    # Inject only a test scheduling hook immediately before the actual CAS;
    # the compared fields, retry and production guard remain unchanged.
    publisher = extract(source, "private bool TryPublishTriggeredDisplay(")
    cas = "            } while (Interlocked.CompareExchange(ref _latestCapture, candidate, observed) != observed);"
    if publisher.count(cas) != 1:
        raise ValueError("trigger display CAS anchor missing")
    publisher = publisher.replace(cas, "                BeforeTriggerCas(candidate);\n" + cas, 1)
    # Deterministic test-only hooks trigger an edit immediately after the real
    # Process call, before its observation completes. No hook ships in the app.
    process_call = "chunk = _chanCfg[ch].Process(chunk);"
    auto = extract(source, "private void AutoSweep()")
    observation = rolling_observation.group(0)
    front_end = extract(source, "private ChannelFrontEndState[] ApplyChannelFrontEnd(")
    trigger_call = "_chanCfg[ch].Process(window);   // in place: the window IS the coupled record now"
    if auto.count(process_call) != 1 or observation.count(process_call) != 1 or front_end.count(trigger_call) != 1:
        raise ValueError("front-end processing hook anchors changed")
    auto = auto.replace(process_call, process_call + "\n                AfterProcess(ch);", 1)
    observation = observation.replace(process_call, process_call + "\n            AfterProcess(ch);", 1)
    front_end = front_end.replace(trigger_call, trigger_call + "\n                    AfterProcess(ch);", 1)
    pieces = {
        "%TRIGGER_DISPLAY%": extract(source, "private sealed class TriggerDisplay"),
        "%TRIGGER_PUBLISH%": publisher,
        "%TRIGGER_DISPATCH%": extract(source, "private void DisplayLatestTriggered("),
        "%CONTEXT%": extract(source, "private sealed class DrainTapContext"),
        "%AUTO%": auto,
        "%APPLY_FRONT_END%": front_end,
        "%ROLL_OBSERVATION%": observation,
        "%ROLL_EMPTY_MARK%": empty_mark.group(0),
        "%RATE%": extract(source, "private double AcquiredRateHz("),
        "%PROVENANCE%": extract(source, "private Enf.OcsFFT.Core.Signals.AcquisitionProvenance BuildTapProvenance("),
        "%ANNOUNCE%": extract(source, "private void AnnounceAcquiredRate("),
        "%DISPLAY_GUARD%": display_guard.group(0),
        "%DISPLAY_PRELUDE%": extract(display, "if (requireRunning)\n"),
        "%DISPLAY_FEED%": extract(display, "if (publishTriggeredTap && ScopeTapHub.HasSubscribers)"),
        "%ROLL_GAP%": rolling_gap.group(0),
        "%ROLL_FEED%": extract(process, "if (ScopeTapHub.HasSubscribers)"),
        "%TICK_KEY%": extract(tick, "if (provSnap != null\n"),
        "%FAULT_GUARD%": fault.group(0),
    }
    template = (HERE / "ScopeProducerStubs.template").read_text(encoding="utf-8")
    for key, value in pieces.items():
        if template.count(key) != 1:
            raise ValueError("expected exactly one placeholder " + key)
        template = template.replace(key, value, 1)
    return template


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--scope-source", type=Path)
    parser.add_argument("--emit-cs", type=Path)
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    generated = generated_source(args.scope_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(generated)
        print("Wrote scope producer probe to", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    hub = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs"
    project = '''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
    <DefineConstants>SCOPE_PRODUCER_STANDALONE</DefineConstants></PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" />
    <Compile Include={hub} /></ItemGroup>
</Project>'''.format(core=quoteattr(str(core)), hub=quoteattr(str(hub)))
    with tempfile.TemporaryDirectory(prefix="enf-scope-producer-") as temp:
        directory = Path(temp)
        (directory / "ScopeProducer.cs").write_text(generated, encoding="utf-8")
        (directory / "ScopeProducer.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "ScopeProducer.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
