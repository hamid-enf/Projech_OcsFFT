// =====================================================================
// ENF OcsFFT — Charting / ChartingBoot.cs
// ---------------------------------------------------------------------------
// One-time SciChart bootstrap. The runtime licence key is owned by the App
// (SciChartRuntimeLicense.cs); this class applies it and reports honestly:
// a missing/invalid key must never crash the application — SciChart then
// simply shows its trial watermark and we log the reason.
// =====================================================================

using System;

namespace Enf.OcsFFT.Charting
{
    public static class ChartingBoot
    {
        private static readonly LazyChartInitialization _lazy = new LazyChartInitialization();

        /// <summary>Called by the App at startup; does not initialize SciChart.</summary>
        public static void ConfigureLazyInitialization(Action bootstrap) { _lazy.Configure(bootstrap); }
        /// <summary>Must precede InitializeComponent for any SciChart surface.</summary>
        public static void EnsureInitialized() { _lazy.EnsureInitialized(); }
        public static bool IsInitialized { get { return _lazy.IsInitialized; } }

        private static bool _applied;
        private static bool _rendererConfigured;
        private static bool _softwareRender;

        /// <summary>True when the licence was applied without throwing this session.</summary>
        public static bool WasApplied { get { return _applied; } }

        /// <summary>Exception message from the last apply attempt (null when none).</summary>
        public static string LastApplyError { get; private set; }

        /// <summary>Exception message from the last renderer-preference
        /// attempt (null when none).</summary>
        public static string LastRendererError { get; private set; }

        /// <summary>Exception message from the last engine-tuning attempt
        /// (null when none).</summary>
        public static string LastEngineError { get; private set; }

        /// <summary>R251l: the chart frame cap (config:
        /// performance.render_max_fps; 0 = unlimited). Set by the App at
        /// startup BEFORE any chart is constructed; SimpleLineChart reads
        /// it once at construction and applies SciChart's official
        /// MaxFrameRate to its surface (the property lives on the surface
        /// base — verified against the repo's own SciChart DLL by a
        /// metadata walk). The R251-k A/B proved the ~500 ms draw stalls
        /// are backend-independent while the normal 9.4k-point draw is
        /// nearly free (6-13 ms on D3D11): capping the redraw rate halves
        /// the stall opportunities and the per-second GPU load.</summary>
        public static double FrameCap;

        /// <summary>R251n (the sharpness tax): the engine-level fullscreen
        /// anti-aliasing switch. Set by the App at startup BEFORE
        /// ApplyEngineTuning — when false, the engine restarts with
        /// fullscreen MSAA OFF (the render settings object's public
        /// fullscreen-AA property, verified against the repo's own
        /// SciChart DLL by a metadata walk: get/set public, the enum is
        /// None/MSAA2x/MSAA4x/MSAA8x). The engine's own current mode is
        /// readable back via its public static probe, so the startup log
        /// can name what actually engaged (DescribeEngineAntiAliasing).
        /// Default true = SciChart's own default, untouched (no restart
        /// happens for it — the "auto" config path stays byte-identical
        /// to the R251-m behavior).</summary>
        public static bool FullscreenAa = true;

        /// <summary>R251n: the per-series anti-aliasing switch (line
        /// smoothing on every line series; the property is public on the
        /// series base type — verified in the repo's own SciChart DLL).
        /// Set by the App at startup before any chart is constructed;
        /// SimpleLineChart reads it once at construction and, when false,
        /// turns the smoothing off on every line (the DSO look: crisp
        /// thin traces). Default true = untouched.</summary>
        public static bool SeriesAa = true;

        /// <summary>
        /// Apply the SciChart runtime licence. Call once at application
        /// startup, before the first SciChartSurface is created.
        /// </summary>
        /// <returns>True when the key was accepted.</returns>
        public static bool ApplyRuntimeLicense(string runtimeKey)
        {
            if (_applied) return true;
            LastApplyError = null;
            try
            {
                SciChart.Charting.Visuals.SciChartSurface.SetRuntimeLicenseKey(runtimeKey);
                _applied = true;
                return true;
            }
            catch (Exception ex)
            {
                LastApplyError = ex.Message;
                // Unlicensed mode: watermark on charts, application keeps working.
                System.Diagnostics.Debug.WriteLine("SciChart licence apply failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>R251g: choose the renderer BEFORE the first
        /// SciChartSurface is created. softwareRender = true sets the
        /// official switch (SciChart v6.5+) —
        /// VisualXcceleratorEngine.IsEnabledByDefault = false — and the
        /// HighQuality SOFTWARE renderer takes over. The board machine's
        /// iGPU (128 MB of VRAM) is marginal; the census's fmax instrument
        /// decides whether the FPS dips live in the GPU/driver. App calls
        /// this at startup, right after the licence apply, before any
        /// surface exists.</summary>
        public static bool ApplyRendererPreference(bool softwareRender)
        {
            _rendererConfigured = true;
            _softwareRender = softwareRender;
            LastRendererError = null;
            if (!softwareRender) return true;
            try
            {
                SciChart.Charting.VisualXcceleratorEngine.IsEnabledByDefault = false;
                return true;
            }
            catch (Exception ex)
            {
                LastRendererError = ex.Message;
                return false;
            }
        }

        /// <summary>R251k (the engine A/B): tune the GPU renderer's
        /// backend at startup, BEFORE the first chart surface. The
        /// R251-j board census proved the stall is the chart draw itself
        /// (dmax 443-506 ms on a 9.4k-point series; the frame gap IS the
        /// draw) on an Intel HD 530 — whose D3D11 driver path is the
        /// prime suspect. The official API (verified against the repo's
        /// own SciChart 8.0.0.27737 DLLs by a metadata walk): the engine
        /// exposes a public static RestartEngine(VxRenderSettings),
        /// VxRenderSettings carries a public DirectXMode setter, and the
        /// enum is None/AutoDetect/DirectX9c/DirectX11 in
        /// SciChart.Drawing.VisualXcceleratorRasterizer.
        /// directXMode: "auto" = leave the engine's own detection alone;
        /// "d3d9"/"d3d11" = restart the engine with that backend.
        /// forceWaitForGpu: the engine's public static switch for drivers
        /// that report GPU idle wrongly (the classic Intel iGPU stutter
        /// lever). Failures are logged honestly and never crash the
        /// startup.</summary>
        public static bool ApplyEngineTuning(string directXMode, bool forceWaitForGpu)
        {
            LastEngineError = null;
            try
            {
                if (forceWaitForGpu)
                {
                    SciChart.Charting.VisualXcceleratorEngine.EnableForceWaitForGPU = true;
                }
                // R251n (the sharpness tax): the engine restart now serves
                // TWO masters — an explicit backend choice OR a fullscreen-MSAA
                // shutoff (the R251-m census proved the frame budget is GPU-side:
                // chart visible = 19-37 fps with dmax only 8-12 ms, hidden =
                // 49-63 on the same run). The restart is the only way to change
                // the fullscreen AA mode, so "auto" + FullscreenAa=false
                // restarts with AutoDetect + AA None — everything else about
                // the engine's own detection stays untouched.
                bool explicitBackend = directXMode == "d3d9" || directXMode == "d3d11";
                if (explicitBackend || !FullscreenAa)
                {
                    var mode = directXMode == "d3d9"
                        ? SciChart.Drawing.VisualXcceleratorRasterizer.DirectXMode.DirectX9c
                        : directXMode == "d3d11"
                            ? SciChart.Drawing.VisualXcceleratorRasterizer.DirectXMode.DirectX11
                            : SciChart.Drawing.VisualXcceleratorRasterizer.DirectXMode.AutoDetect;
                    var settings = new SciChart.Drawing.VisualXcceleratorRasterizer.VxRenderSettings
                    {
                        DirectXMode = mode
                    };
                    if (!FullscreenAa)
                    {
                        settings.FullScreenAntiAliasingMode =
                            SciChart.Drawing.VisualXcceleratorRasterizer.FullScreenAntiAliasingMode.None;
                    }
                    SciChart.Charting.VisualXcceleratorEngine.RestartEngine(settings);
                }
                return true;
            }
            catch (Exception ex)
            {
                LastEngineError = ex.Message;
                return false;
            }
        }

        /// <summary>R251n: the engine's ACTUAL fullscreen anti-aliasing
        /// mode, for the startup log — the public static probe read back
        /// honestly (None/MSAA2x/MSAA4x/MSAA8x), so a verdict line can
        /// always name its own state (the R251-l A/B pastes could not
        /// prove which arm ran; that class of doubt dies here).</summary>
        public static string DescribeEngineAntiAliasing()
        {
            try
            {
                var mode = SciChart.Charting.VisualXcceleratorEngine.AntiAliasingMode;
                if (mode == SciChart.Drawing.VisualXcceleratorRasterizer.FullScreenAntiAliasingMode.None)
                    return "off";
                return mode.ToString();   // MSAA2x / MSAA4x / MSAA8x
            }
            catch (Exception)
            {
                return "unreported";
            }
        }

        /// <summary>The engine's ACTUAL backend, for the startup log —
        /// the honest readback of what the GPU renderer is using (the
        /// public static IsUsingD3D9 probe, verified in the repo's own
        /// SciChart DLL).</summary>
        public static string DescribeEngineBackend()
        {
            try
            {
                return SciChart.Charting.VisualXcceleratorEngine.IsUsingD3D9
                    ? "GPU (DirectX 9c)"
                    : "GPU (DirectX 11)";
            }
            catch (Exception)
            {
                return "GPU (backend unreported)";
            }
        }

        /// <summary>The active renderer mode, for the startup log line.</summary>
        /// <summary>R282at-B34 (the Claude report's D4): the charting
        /// library's own version — the identity line names not just the
        /// machine but the exact chart build the dying process carried
        /// (the repo swaps SciChart DLLs by hand; the log must say which
        /// one was live).</summary>
        public static string DescribeLibraryVersions()
        {
            try
            {
                var scichart = typeof(SciChart.Charting.Visuals.SciChartSurface)
                    .Assembly.GetName().Version.ToString();
                // R282at-B36 (his compiler caught the CS0118): VisualXcceleratorRasterizer
                // is a NAMESPACE, not a type — the probe must name the concrete
                // VxRenderSettings this file already uses in ApplyEngineTuning.
                string drawing = "n/a";
                try
                {
                    drawing = typeof(SciChart.Drawing.VisualXcceleratorRasterizer.VxRenderSettings)
                        .Assembly.GetName().Version.ToString();
                }
                catch (Exception) { }
                return "SciChart " + scichart + " · SciChart.Drawing " + drawing;
            }
            catch (Exception ex)
            {
                return "chart libraries unknown (" + ex.GetType().Name + ")";
            }
        }

        public static string DescribeRenderer()
        {
            if (!_rendererConfigured) return "GPU (VisualXccelerator, default)";
            if (!_softwareRender) return "GPU (VisualXccelerator)";
            return LastRendererError == null
                ? "SOFTWARE (VisualXccelerator disabled by config)"
                : "GPU (software preferred, the switch failed)";
        }
    }
}
