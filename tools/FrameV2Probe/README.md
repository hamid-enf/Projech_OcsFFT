# Experimental ENF2 frame/continuity probe

See `docs/FRAME_V2_CONTRACT.md` for the contract and all limitations. Run on
.NET 10 from the repository root:

```
dotnet run --project tools/FrameV2Probe -c Release
```

This runs synthetic validation and TCP loopback only. It does not change the
existing Scope or board, deploy a TCP protocol, record user data, prove sampling
continuity, or benchmark gigasamples. For the optional C-to-C# fixture and an
older-runtime Linux smoke test, see the contract document.
