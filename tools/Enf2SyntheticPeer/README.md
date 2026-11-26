# ENF2 synthetic TCP peer — not a board

Run this explicitly to exercise the real EN2N/TCP connection between two
processes on the same Windows machine; it emits deterministic counter-coded
synthetic samples, **not ADC values**. It binds loopback only, serves one
client, stops after at most five minutes or a socket timeout, creates no files,
and does not certify TCP/hardware capacity, terminal completeness, DMA or
losslessness. It accepts the workbench's two channels, int8/int16 and integer
rates up to 1,000,000 samples/s/channel. Only use with a trusted local client.

From the repository root, with the .NET 10 SDK:

```powershell
dotnet run --project .\tools\Enf2SyntheticPeer\Enf2SyntheticPeer.csproj -c Release
```

In the application open **ENF2 raw scope — experimental**, choose **EN2N /
TCP peer**, enter IP `127.0.0.1`, port `50002`, and for example rate `100000`.
Choose int8 or int16 and click Start. Recording stays off unless explicitly
selected. After Stop, rerun the peer before connecting again. The peer identifies its data as synthetic. The workbench treats all TCP peers
as unverified and does not claim the data originate from a board.
