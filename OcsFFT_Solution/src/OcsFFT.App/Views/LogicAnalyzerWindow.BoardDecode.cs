// Explicit decoded-only SPI path. The main raw chart and its HOST decoder
// remain unchanged; this separate result view never draws nonexistent lanes.
using System;
using System.ComponentModel;
using System.Windows;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow
    {
        private BoardDecodedOnlyWindow _boardDecodedOnlyWindow;

        private void OpenBoardDecodedOnly(object sender, RoutedEventArgs e)
        {
            if (_boardDecodedOnlyWindow != null)
            { _boardDecodedOnlyWindow.Activate(); return; }
            if (_decodeSourceRequested != (int)DecodeSource.Board)
            {
                HintText.Text = "Decoded-only SPI requires Source = BOARD. Reconstructed clock is not a measured raw lane.";
                return;
            }
            EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
            if (board == null || _liveRunning || _boardCaptureBusy || _liveBoardOpening
                || (_liveWorker != null && _liveWorker.IsAlive))
            {
                HintText.Text = "BOARD decoded-only refused: connect the board and stop raw capture/Live first. One DMA reader owns the stream.";
                return;
            }
            if (_rateOverCeiling || !LogicLaws.AcceptStandardBoardRate((int)Math.Round(Fs), IsMaxPerfActive()))
            { HintText.Text = "BOARD decoded-only refused: choose a supported LA rate before arming."; return; }
            HarvestEditor();
            if (_selectedInstance < 0 || _selectedInstance >= _instances.Count
                || _instances[_selectedInstance].DecoderIndex < 0
                || _instances[_selectedInstance].DecoderIndex >= _decoders.Length
                || !(_decoders[_instances[_selectedInstance].DecoderIndex] is SpiDecoder))
            {
                HintText.Text = "BOARD decoded-only currently supports the selected SPI instance only; other decoders remain HOST.";
                return;
            }
            ReadLaneSetup();
            int groups = ResolveActiveCaptureGroups();
            int lanes = LogicLaws.CaptureLaneExtent(board.Capabilities, groups);
            ushort mask = ActiveLaneMask16();
            string refusal;
            bool primaryIsMiso;
            HwDecodeConfig cfg = BoardSpiDecodePlan.TryCreate(
                _instances[_selectedInstance].Config, lanes, mask, out primaryIsMiso, out refusal);
            if (cfg == null)
            { HintText.Text = "BOARD SPI refusal → HOST remains available: " + refusal; return; }
            int rate = (int)Math.Round(Fs);
            if ((IsMaxPerfActive() || rate > LogicLaws.MaxRateHz) && !board.IsLogicMaxPerfActive)
            {
                string note;
                if (!TryApplyHardwareMaxPerf(true, out note))
                { HintText.Text = "BOARD SPI refused: MAXPERF not confirmed. " + note; return; }
            }
            var view = new BoardDecodedOnlyWindow(board, cfg, rate, SelectedDepth(), groups,
                mask, lanes, primaryIsMiso, delegate {
                    _boardDecodedOnlyWindow = null;
                    UpdateDecodeRouteCard();
                    HintText.Text = "Decoded-only board session released. The main LA chart/rows remain HOST raw-capture results.";
                }, delegate(string reason) {
                    StartLive();
                    HintText.Text = "BOARD SPI startup refused (" + reason + "). "
                        + (_liveRunning ? "Fallback: HOST raw Live started. "
                            : "HOST raw Live also could not start. ") + HintText.Text;
                });
            _boardDecodedOnlyWindow = view;
            UpdateDecodeRouteCard();
            view.Owner = this;
            view.Show();
        }

        private void OnAnalyzerClosingBoardDecode(object sender, CancelEventArgs e)
        {
            if (_boardDecodedOnlyWindow == null) return;
            e.Cancel = true;
            _boardDecodedOnlyWindow.RequestStopAndClose();
            HintText.Text = "Board decode is releasing the exclusive DMA reader. Close LA again after it finishes.";
        }
    }
}
