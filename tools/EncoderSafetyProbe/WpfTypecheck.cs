// Metadata-only wrapper for the real encoder UI method bodies extracted by
// run_linux.py. It supplies missing members from the rest of the WPF window.
// It does NOT execute WPF or substitute for the solution/XAML build.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public partial class DigitalScopeWindow : Window
    {
        private readonly List<PwmOutputInfo> _encoderBoardOutputs = new List<PwmOutputInfo>();
        private volatile bool _encoderCancel;
        private bool _encoderRunning, _encoderContinuousArmed, _hardwareLive = true;
        private int[] _activeEncoderOutputs = new int[0];
        private readonly Button _encRunBtn = new Button();
        private readonly TextBlock _encVerdictText = new TextBlock();
        private EnfDevice SessionBoard() { return null; }
        private CompiledProtocolPlan BuildCurrentEncoderPlan(out int parity, out int cpol, out int cpha)
        { parity = cpol = cpha = 0; return null; }
        private void PaintEncoderPlanOnPreview(CompiledProtocolPlan plan, bool verified) { }
        private static string FormatDurationEngineering(double seconds) { return seconds.ToString(CultureInfo.InvariantCulture); }
    }
}
