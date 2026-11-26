# Ingress recording-rate probe

The Scope records tap samples before host decimation. This probe extracts its
actual rate method and checks a real ENFDEEP2 header, duration and readback at
low and high rates, plus invalid inputs. A compiled mutant that omits the
factor must fail the named rate and header checks. The wiring check is static;
this does not run WPF, a host decimator, a network or hardware.

Build the current Core DLL first with a compatible CoreCLR 3.1 toolchain.
Then, with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` and the runtime's required
OpenSSL available, run with scratch output outside the checkout:

```bash
python3 tools/StreamRateIntegrityProbe/check_record_rate.py \
  --dotnet "$D" --csc "$C" --runtime-dir "$RT" \
  --core "$P/Enf.OcsFFT.Core.dll" --out "$P/record-rate"
```

Any local WMI or serial stubs are compilation stand-ins only. This probe
does not replace a production .NET 10 Windows build or board test. Existing
recordings are not modified.
