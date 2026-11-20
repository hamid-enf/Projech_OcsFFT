// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumEditor.cs
// ---------------------------------------------------------------------------
// The spectrum EDITOR (stage 5.2) — the capability none of the 24 scanned
// competitors has. Editing domain = the ONE-SIDED spectrum (bins 0..N/2),
// exactly the FFTA model (ffta_spectrum_edit.h + ffta_ifft.h):
//
//   * edits (mask gains, bin amplitude gain, bin phase rotation) touch
//     only the one-sided buffer — FFTA's ChangeBinAmplitudeF32 /
//     ChangeBinPhaseF32 / ApplyRealMaskF32 semantics;
//   * the IFFT round-trip (ToWaveform) enforces the real-output
//     constraints FIRST (Im[0] = Im[N/2] = 0, FFTA_EnforceOneSidedReal-
//     IfftF32), then rebuilds the full conjugate-symmetric spectrum
//     (X[N-k] = conj(X[k])) and inverts — so the output is a REAL time
//     frame by construction (the residual imaginary part is exposed as
//     an honesty metric, LastInverseImaginaryResidue);
//   * the waveform domain is the ANALYSIS FRAME (windowed signal), not
//     the raw capture: the editor edits the spectrum the analyzer
//     produced, and IFFT returns that frame in the time domain. The
//     diff view therefore compares edited vs unedited in the SAME
//     domain — the effect of an edit is exactly what the diff shows.
//
// Undo/redo: snapshot stacks of the one-sided buffer (bounded), so any
// edit sequence is reversible bit-exactly. Reset returns to the
// analysis-time spectrum (and is itself undoable).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Summary of the difference between the original and edited spectrum/frame.</summary>
    public struct SpectrumEditDiff
    {
        /// <summary>One-sided bins whose magnitude changed.</summary>
        public int BinsChanged;
        /// <summary>Largest |20·log10(edited/original)| over changed bins (dB).</summary>
        public double MaxDeltaDb;
        /// <summary>RMS of the unedited frame (IFFT of the original spectrum).</summary>
        public double RmsBefore;
        /// <summary>RMS of the edited frame.</summary>
        public double RmsAfter;
        /// <summary>RMS of (unedited frame - edited frame) — the removed/added content.</summary>
        public double ErrorRms;
    }

    /// <summary>IEEE-style reconstruction quality summary for linear-phase filtered IFFT output.</summary>
    public struct IfftQualityReport
    {
        public double PassbandGain;
        public double StopbandAttenuationDb;
        public double RmsBefore;
        public double RmsAfter;
        public double RemovedRms;
        public int PassbandBins;
        public int StopbandBins;
        public bool UsedLinearPhaseConvolution;
    }

    /// <summary>
    /// Editable one-sided spectrum with an FFTA-aligned operation set,
    /// bounded undo/redo, and the one-sided-real IFFT round-trip.
    /// </summary>
    public sealed class SpectrumEditor
    {
        /// <summary>Maximum undo steps kept (snapshots of the one-sided buffer).</summary>
        public const int UndoLimit = 16;

        private readonly double[] _origRe;
        private readonly double[] _origIm;
        private double[] _re;
        private double[] _im;
        private readonly double[][] _undoRe = new double[UndoLimit][];
        private readonly double[][] _undoIm = new double[UndoLimit][];
        private readonly double[][] _redoRe = new double[UndoLimit][];
        private readonly double[][] _redoIm = new double[UndoLimit][];
        private int _undoCount;
        private int _redoCount;

        /// <summary>Max |imaginary part| left by the last inverse transform (realness health metric).</summary>
        public double LastInverseImaginaryResidue { get; private set; }

        /// <summary>Create from a forward transform (pass SpectrumResult.Re/.Im — only bins 0..N/2 are used).</summary>
        public SpectrumEditor(double[] spectrumRe, double[] spectrumIm, int fftSize, double sampleRateHz)
            : this(spectrumRe, spectrumIm, fftSize, sampleRateHz, false)
        {
        }

        /// <summary>R282aq (the analyzer GC-diet — the borrow ctor): the
        /// live path opens a fresh editor over a frame whose transform
        /// arrays nobody else will ever write, so the originals may be
        /// BORROWED by reference instead of copied — two N/2+1 arrays per
        /// frame stay out of the GC's way. The originals are READ-ONLY by
        /// the editor's own law (only the working _re/_im are ever
        /// written; every read is bounded by Half), and the working copies
        /// stay exactly Half+1 long whatever the originals carry. The
        /// copying ctor remains the default for every other caller.</summary>
        public SpectrumEditor(double[] spectrumRe, double[] spectrumIm, int fftSize, double sampleRateHz, bool borrowSpectrum)
        {
            if (spectrumRe == null) throw new ArgumentNullException("spectrumRe");
            if (spectrumIm == null) throw new ArgumentNullException("spectrumIm");
            if (!FftEngine.IsPowerOfTwo(fftSize)) throw new ArgumentException("FFT size must be a power of two.");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            int half = fftSize / 2;
            if (spectrumRe.Length <= half || spectrumIm.Length <= half)
            {
                throw new ArgumentException("Spectrum arrays must hold at least N/2+1 bins.");
            }

            Length = fftSize;
            Half = half;
            SampleRateHz = sampleRateHz;
            BinWidthHz = sampleRateHz / fftSize;

            if (borrowSpectrum)
            {
                // R282aq: the frame's own transform arrays, by reference —
                // read-only from here on (the editor writes only _re/_im).
                _origRe = spectrumRe;
                _origIm = spectrumIm;
            }
            else
            {
                _origRe = new double[half + 1];
                _origIm = new double[half + 1];
                Array.Copy(spectrumRe, _origRe, half + 1);
                Array.Copy(spectrumIm, _origIm, half + 1);
            }
            // R282aq: the working copies are EXACTLY Half+1 long whatever
            // the originals carry (a borrowed original is the full N — the
            // old Clone would have sized the working arrays N with a dead
            // conjugate tail).
            _re = new double[half + 1];
            _im = new double[half + 1];
            Array.Copy(_origRe, _re, half + 1);
            Array.Copy(_origIm, _im, half + 1);
        }

        /// <summary>FFT size N (power of two).</summary>
        public int Length { get; private set; }
        /// <summary>Highest one-sided bin index (N/2).</summary>
        public int Half { get; private set; }
        /// <summary>Sample rate in Hz.</summary>
        public double SampleRateHz { get; private set; }
        /// <summary>Bin resolution fs/N.</summary>
        public double BinWidthHz { get; private set; }

        /// <summary>True when the working spectrum differs from the analysis-time original.</summary>
        public bool IsModified
        {
            get
            {
                for (int k = 0; k <= Half; k++)
                {
                    if (_re[k] != _origRe[k] || _im[k] != _origIm[k]) return true;
                }
                return false;
            }
        }

        /// <summary>True when at least one undo step is available.</summary>
        public bool CanUndo { get { return _undoCount > 0; } }
        /// <summary>True when at least one redo step is available.</summary>
        public bool CanRedo { get { return _redoCount > 0; } }

        // ------------------------------------------------------------------
        // Edits (FFTA primitives on the one-sided domain)
        // ------------------------------------------------------------------
        /// <summary>
        /// Apply a real gain mask (length N/2+1, values typically 0..1) to
        /// the one-sided spectrum — FFTA_ApplyRealMaskF32 semantics.
        /// </summary>
        public void ApplyMask(double[] gain)
        {
            if (gain == null) throw new ArgumentNullException("gain");
            if (gain.Length != Half + 1)
            {
                throw new ArgumentException("Mask length must be N/2+1 = " + (Half + 1) + ", got " + gain.Length + ".");
            }
            PushUndo();
            ApplyMaskCore(gain);
        }

        /// <summary>R264 (the live mask ride): apply a gain array to the
        /// working spectrum WITHOUT touching the undo history. The ride
        /// re-applies the mask to every fresh frame on the worker — a
        /// per-frame PushUndo both churned the undo stack and made the
        /// Undo button "undo" ONE FRAME's mask (a meaningless action that
        /// read as the mask misbehaving). The interactive path (ApplyMask)
        /// keeps its undo entry.</summary>
        public void ApplyMaskWithoutUndo(double[] gain)
        {
            if (gain == null) throw new ArgumentNullException("gain");
            if (gain.Length != Half + 1)
            {
                throw new ArgumentException("Mask length must be N/2+1 = " + (Half + 1) + ", got " + gain.Length + ".");
            }
            ApplyMaskCore(gain);
        }

        private void ApplyMaskCore(double[] gain)
        {
            for (int k = 0; k <= Half; k++)
            {
                _re[k] *= gain[k];
                _im[k] *= gain[k];
            }
        }

        /// <summary>Multiply one bin's complex value by a gain — FFTA_ChangeBinAmplitudeF32.</summary>
        public void ScaleBin(int bin, double gain)
        {
            CheckBin(bin);
            PushUndo();
            _re[bin] *= gain;
            _im[bin] *= gain;
        }

        public void ScaleBinWithoutUndo(int bin, double gain)
        {
            CheckBin(bin);
            _re[bin] *= gain;
            _im[bin] *= gain;
        }

        /// <summary>Rotate one bin's complex value by a phase in radians — FFTA_ChangeBinPhaseF32.</summary>
        public void RotateBin(int bin, double phaseRad)
        {
            CheckBin(bin);
            PushUndo();
            double c = Math.Cos(phaseRad);
            double s = Math.Sin(phaseRad);
            double re = _re[bin];
            double im = _im[bin];
            _re[bin] = re * c - im * s;
            _im[bin] = re * s + im * c;
        }

        /// <summary>Scale and rotate a single bin as one atomic undo step.</summary>
        public void SetBinScaleAndRotate(int bin, double gain, double phaseRad)
        {
            CheckBin(bin);
            PushUndo();
            SetBinScaleAndRotateWithoutUndo(bin, gain, phaseRad);
        }

        public void SetBinScaleAndRotateWithoutUndo(int bin, double gain, double phaseRad)
        {
            CheckBin(bin);
            double re = _re[bin] * gain;
            double im = _im[bin] * gain;
            if (Math.Abs(phaseRad) > 1e-12)
            {
                double c = Math.Cos(phaseRad);
                double s = Math.Sin(phaseRad);
                double r2 = re * c - im * s;
                double i2 = re * s + im * c;
                re = r2;
                im = i2;
            }
            _re[bin] = re;
            _im[bin] = im;
        }

        // ------------------------------------------------------------------
        // History
        // ------------------------------------------------------------------
        /// <summary>Undo the last edit (no-op when none). Returns true when a step was undone.</summary>
        public bool Undo()
        {
            if (_undoCount == 0) return false;
            PushRedo();
            _undoCount--;
            _re = _undoRe[_undoCount];
            _im = _undoIm[_undoCount];
            return true;
        }

        /// <summary>Redo the last undone edit (no-op when none). Returns true when a step was redone.</summary>
        public bool Redo()
        {
            if (_redoCount == 0) return false;
            // Reuse the undo stack slot (PushUndo clears redo — do it manually here).
            StoreUndo(_re, _im);
            _redoCount--;
            _re = _redoRe[_redoCount];
            _im = _redoIm[_redoCount];
            return true;
        }

        /// <summary>Return to the analysis-time spectrum (undoable like any other edit).</summary>
        public void Reset()
        {
            PushUndo();
            // R282as (agent C F-12): the working copies stay EXACTLY Half+1
            // (the R282aq borrow law) — the old Clone() sized them to the
            // originals (N under the borrow ctor) with a dead conjugate
            // tail, silently breaking the length invariant after the first
            // Reset.
            _re = new double[Half + 1];
            _im = new double[Half + 1];
            Array.Copy(_origRe, _re, Half + 1);
            Array.Copy(_origIm, _im, Half + 1);
        }

        // ------------------------------------------------------------------
        // Output
        // ------------------------------------------------------------------
        /// <summary>Copy of the working one-sided spectrum (real part, N/2+1 entries).</summary>
        public double[] CopySpectrumRe()
        {
            return (double[])_re.Clone();
        }

        /// <summary>Copy of the working one-sided spectrum (imaginary part, N/2+1 entries).</summary>
        public double[] CopySpectrumIm()
        {
            return (double[])_im.Clone();
        }

        /// <summary>Copy of the original (analysis-time) one-sided spectrum, real part.</summary>
        public double[] CopyOriginalSpectrumRe()
        {
            return (double[])_origRe.Clone();
        }


        /// <summary>
        /// IFFT round-trip of the edited spectrum: enforce real-output
        /// constraints, rebuild the conjugate-symmetric full spectrum,
        /// invert (1/N convention). Returns the real time frame (N samples).
        /// </summary>
        public double[] ToWaveform()
        {
            return WaveformFrom(_re, _im);
        }

        /// <summary>IFFT round-trip of the unedited spectrum (= the analysis frame in the time domain).</summary>
        public double[] OriginalWaveform()
        {
            return WaveformFrom(_origRe, _origIm);
        }

        /// <summary>R146 (Report V3 B-01): the FILTERED signal in the RAW
        /// (un-windowed) domain — `rawBlock` re-transformed WITHOUT a
        /// window, this editor's effective per-bin transfer applied, and
        /// inverted. Every edit the editor can express is a per-bin
        /// complex gain (ApplyMask / ScaleBin / RotateBin), so the
        /// transfer G = Edited/Original is well defined; bins the
        /// analysis left at exactly zero cannot gain energy under
        /// multiplicative edits and take gain 1. This is the frame
        /// metrology must read (TotalRms / DcOffset and everything
        /// derived from them): ToWaveform() lives in the windowed
        /// domain and carries the window's own scaling (Hann: RMS
        /// x0.61, DC x0.5), so feeding IT to the measure made the first
        /// edit — even a 0.999 gain on one distant bin — move the
        /// readings by the window instead of by the edit. The windowed
        /// reconstruction stays for the compensated DISPLAY.</summary>
        public double[] ToFilteredWaveform(double[] rawBlock)
        {
            if (rawBlock == null) throw new ArgumentNullException("rawBlock");
            if (rawBlock.Length != Length)
            {
                throw new ArgumentException("The raw block must hold one sample per FFT bin (N = " + Length + ").");
            }
            double[] re = (double[])rawBlock.Clone();
            double[] im = new double[Length];
            FftEngine.Forward(re, im);
            var reH = new double[Half + 1];
            var imH = new double[Half + 1];
            for (int k = 0; k <= Half; k++)
            {
                double rr = _re[k];
                double ri = _im[k];
                double orr = _origRe[k];
                double ori = _origIm[k];
                if (rr == orr && ri == ori)
                {
                    reH[k] = re[k];
                    imH[k] = im[k];
                    continue;
                }
                if (rr == 0.0 && ri == 0.0)
                {
                    reH[k] = 0.0;
                    imH[k] = 0.0;
                    continue;
                }
                double den = orr * orr + ori * ori;
                double gr = 1.0, gi = 0.0;
                if (den > 0.0)
                {
                    gr = (rr * orr + ri * ori) / den;
                    gi = (ri * orr - rr * ori) / den;
                }
                reH[k] = re[k] * gr - im[k] * gi;
                imH[k] = re[k] * gi + im[k] * gr;
            }
            return WaveformFrom(reH, imH);
        }

        /// <summary>
        /// IEEE-standard zero-phase linear spectral filtering via DC-separated
        /// C1 odd-symmetric boundary reflection + zero-padded 2x-grid FFT convolution.
        /// Eliminates Hann-window edge collapse, circular wrap-around discontinuities,
        /// and boundary Gibbs spikes while preserving passband unity gain and exact phase.
        /// </summary>
        public double[] ToLinearPhaseFilteredWaveform(double[] rawBlock, double[] explicitGainMask, out IfftQualityReport quality)
        {
            if (rawBlock == null) throw new ArgumentNullException("rawBlock");
            if (rawBlock.Length != Length)
            {
                throw new ArgumentException("The raw block must hold one sample per FFT bin (N = " + Length + ").");
            }
            quality = new IfftQualityReport();
            int n = Length;

            // Compute raw DC mean and input RMS
            double sum = 0.0;
            double sumSqIn = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = rawBlock[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
                sum += v;
                sumSqIn += v * v;
            }
            double dcMean = sum / n;
            quality.RmsBefore = Math.Sqrt(sumSqIn / n);

            if (!IsModified && explicitGainMask == null)
            {
                quality.PassbandGain = 1.0;
                quality.RmsAfter = quality.RmsBefore;
                quality.UsedLinearPhaseConvolution = false;
                return (double[])rawBlock.Clone();
            }

            // Build complex per-bin transfer G[k] on bins 0..Half.
            // If explicitGainMask is supplied (real zero-phase mask in [0..1+]), use it directly;
            // otherwise compute Wiener/Tikhonov-regularized complex gain G = Edited / Original.
            var gRe = new double[Half + 1];
            var gIm = new double[Half + 1];
            bool pureRealZeroPhase = explicitGainMask != null && explicitGainMask.Length == Half + 1;

            if (pureRealZeroPhase)
            {
                for (int k = 0; k <= Half; k++)
                {
                    double g = explicitGainMask[k];
                    if (double.IsNaN(g) || double.IsInfinity(g)) g = 1.0;
                    if (g < 0.0) g = 0.0;
                    gRe[k] = g;
                    gIm[k] = 0.0;
                }
            }
            else
            {
                double meanPow = 0.0;
                for (int k = 0; k <= Half; k++)
                {
                    meanPow += _origRe[k] * _origRe[k] + _origIm[k] * _origIm[k];
                }
                meanPow /= (Half + 1);
                double reg = Math.Max(1e-24, meanPow * 1e-8);
                pureRealZeroPhase = true;
                for (int k = 0; k <= Half; k++)
                {
                    double rr = _re[k];
                    double ri = _im[k];
                    double orr = _origRe[k];
                    double ori = _origIm[k];
                    if (rr == orr && ri == ori)
                    {
                        gRe[k] = 1.0;
                        gIm[k] = 0.0;
                    }
                    else if (rr == 0.0 && ri == 0.0)
                    {
                        gRe[k] = 0.0;
                        gIm[k] = 0.0;
                    }
                    else
                    {
                        double den = orr * orr + ori * ori + reg;
                        gRe[k] = (rr * orr + ri * ori) / den;
                        gIm[k] = (ri * orr - rr * ori) / den;
                        if (Math.Abs(gIm[k]) > 1e-9) pureRealZeroPhase = false;
                    }
                }
            }

            // Separate DC so zero-padding outside the reflected guard band produces zero DC step.
            double dcGain = gRe[0];
            if (dcGain < 0.0) dcGain = 0.0;

            int pad = Math.Max(32, Math.Min(n / 2, 1024));
            int extLen = n + 2 * pad;
            int fftLen = 16;
            while (fftLen < extLen + pad) fftLen <<= 1;
            int fftHalf = fftLen / 2;

            var re = new double[fftLen];
            var im = new double[fftLen];

            // Center signal (DC-removed)
            for (int i = 0; i < n; i++)
            {
                double v = rawBlock[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) v = dcMean;
                re[pad + i] = v - dcMean;
            }
            // C1 odd-symmetric boundary reflection with smooth Hann edge taper in outer half of pad
            int taperLen = Math.Max(8, pad / 2);
            for (int m = 0; m < pad; m++)
            {
                double leftRef = 2.0 * re[pad] - re[pad + Math.Min(n - 1, m + 1)];
                double rightRef = 2.0 * re[pad + n - 1] - re[pad + Math.Max(0, n - 2 - m)];
                double wLeft = m < pad - taperLen ? 1.0
                    : 0.5 * (1.0 + Math.Cos(Math.PI * (m - (pad - taperLen)) / Math.Max(1, taperLen)));
                double wRight = wLeft;
                re[pad - 1 - m] = leftRef * wLeft;
                re[pad + n + m] = rightRef * wRight;
            }

            FftEngine.Forward(re, im);

            // Interpolate transfer function onto the zero-padded frequency grid and enforce Hermitian symmetry.
            double binScale = (double)n / fftLen;
            for (int k = 0; k <= fftHalf; k++)
            {
                double pos = k * binScale;
                int idx = (int)pos;
                double gr, gi;
                if (idx >= Half)
                {
                    gr = gRe[Half];
                    gi = gIm[Half];
                }
                else
                {
                    double t = pos - idx;
                    gr = gRe[idx] + t * (gRe[idx + 1] - gRe[idx]);
                    gi = gIm[idx] + t * (gIm[idx + 1] - gIm[idx]);
                }
                if (k == 0 || k == fftHalf) gi = 0.0;

                double rk = re[k];
                double ik = im[k];
                double outR = rk * gr - ik * gi;
                double outI = rk * gi + ik * gr;
                re[k] = outR;
                im[k] = outI;
                if (k > 0 && k < fftHalf)
                {
                    re[fftLen - k] = outR;
                    im[fftLen - k] = -outI;
                }
            }

            FftEngine.Inverse(re, im);

            double residue = 0.0;
            var result = new double[n];
            double dcOut = dcMean * dcGain;
            double sumSqOut = 0.0;
            double sumSqDiff = 0.0;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Abs(im[pad + i]);
                if (a > residue) residue = a;
                double val = re[pad + i] + dcOut;
                result[i] = val;
                double origV = rawBlock[i];
                if (double.IsNaN(origV) || double.IsInfinity(origV)) origV = dcMean;
                double d = origV - val;
                sumSqOut += val * val;
                sumSqDiff += d * d;
            }
            LastInverseImaginaryResidue = residue;
            quality.RmsAfter = Math.Sqrt(sumSqOut / n);
            quality.RemovedRms = Math.Sqrt(sumSqDiff / n);
            quality.UsedLinearPhaseConvolution = pureRealZeroPhase;

            // Measure actual achieved passband gain and stopband attenuation on Hann-windowed spectrum
            double[] winIn = WindowFunctions.Apply(WindowKind.Hann, rawBlock);
            double[] winOut = WindowFunctions.Apply(WindowKind.Hann, result);
            var imIn = new double[n];
            var imOut = new double[n];
            FftEngine.Forward(winIn, imIn);
            FftEngine.Forward(winOut, imOut);

            double passPowIn = 0.0, passPowOut = 0.0;
            double stopPowIn = 0.0, stopPowOut = 0.0;
            int passBins = 0, stopBins = 0;
            for (int k = 1; k < Half; k++)
            {
                double gMag = Math.Sqrt(gRe[k] * gRe[k] + gIm[k] * gIm[k]);
                double pIn = winIn[k] * winIn[k] + imIn[k] * imIn[k];
                double pOut = winOut[k] * winOut[k] + imOut[k] * imOut[k];
                if (gMag >= 0.9)
                {
                    passBins++;
                    passPowIn += pIn;
                    passPowOut += pOut;
                }
                else if (gMag <= 0.1)
                {
                    stopBins++;
                    stopPowIn += pIn;
                    stopPowOut += pOut;
                }
            }
            quality.PassbandBins = passBins;
            quality.StopbandBins = stopBins;
            quality.PassbandGain = passPowIn > 1e-24 ? Math.Sqrt(passPowOut / passPowIn) : 1.0;
            quality.StopbandAttenuationDb = (stopPowIn > 1e-24)
                ? 10.0 * Math.Log10(Math.Max(stopPowOut, 1e-30) / stopPowIn)
                : 0.0;

            return result;
        }

        /// <summary>
        /// Difference summary between the original and the working spectrum.
        /// Pass the two frames (OriginalWaveform / ToWaveform outputs).
        /// </summary>
        public SpectrumEditDiff Diff(double[] originalFrame, double[] editedFrame)
        {
            if (originalFrame == null) throw new ArgumentNullException("originalFrame");
            if (editedFrame == null) throw new ArgumentNullException("editedFrame");
            if (originalFrame.Length != Length || editedFrame.Length != Length)
            {
                throw new ArgumentException("Frames must have one sample per FFT bin (N = " + Length + ").");
            }

            var diff = new SpectrumEditDiff();
            for (int k = 0; k <= Half; k++)
            {
                double rr = _re[k];
                double ri = _im[k];
                double orr = _origRe[k];
                double ori = _origIm[k];
                if (rr == orr && ri == ori) continue;
                diff.BinsChanged++;
                double a0 = Math.Sqrt(orr * orr + ori * ori);
                double a1 = Math.Sqrt(rr * rr + ri * ri);
                double delta = Math.Abs(20.0 * Math.Log10(Math.Max(a1, 1e-12) / Math.Max(a0, 1e-12)));
                if (delta > diff.MaxDeltaDb) diff.MaxDeltaDb = delta;
            }
            double s0 = 0, s1 = 0, se = 0;
            for (int i = 0; i < Length; i++)
            {
                double d = editedFrame[i] - originalFrame[i];
                s0 += originalFrame[i] * originalFrame[i];
                s1 += editedFrame[i] * editedFrame[i];
                se += d * d;
            }
            diff.RmsBefore = Math.Sqrt(s0 / Length);
            diff.RmsAfter = Math.Sqrt(s1 / Length);
            diff.ErrorRms = Math.Sqrt(se / Length);
            return diff;
        }

        // ------------------------------------------------------------------
        // Internals
        // ------------------------------------------------------------------
        private double[] WaveformFrom(double[] reH, double[] imH)
        {
            // Real-output constraints (FFTA_EnforceOneSidedRealIfftF32):
            // DC and Nyquist bins must be purely real.
            double[] re = new double[Length];
            double[] im = new double[Length];
            for (int k = 0; k <= Half; k++)
            {
                re[k] = reH[k];
                im[k] = imH[k];
            }
            im[0] = 0.0;
            im[Half] = 0.0;
            for (int k = 1; k < Half; k++)
            {
                re[Length - k] = re[k];
                im[Length - k] = -im[k];
            }
            FftEngine.Inverse(re, im);
            double residue = 0;
            for (int i = 0; i < Length; i++)
            {
                double a = Math.Abs(im[i]);
                if (a > residue) residue = a;
            }
            LastInverseImaginaryResidue = residue;
            return re;
        }

        private void PushUndo()
        {
            StoreUndo(_re, _im);
            _redoCount = 0;
        }

        private void StoreUndo(double[] re, double[] im)
        {
            if (_undoCount == UndoLimit)
            {
                // Drop the oldest snapshot (ring semantics).
                Array.Copy(_undoRe, 1, _undoRe, 0, UndoLimit - 1);
                Array.Copy(_undoIm, 1, _undoIm, 0, UndoLimit - 1);
                _undoCount--;
            }
            _undoRe[_undoCount] = re;
            _undoIm[_undoCount] = im;
            _undoCount++;
            _re = (double[])_re.Clone();
            _im = (double[])_im.Clone();
        }

        private void PushRedo()
        {
            if (_redoCount == UndoLimit)
            {
                Array.Copy(_redoRe, 1, _redoRe, 0, UndoLimit - 1);
                Array.Copy(_redoIm, 1, _redoIm, 0, UndoLimit - 1);
                _redoCount--;
            }
            _redoRe[_redoCount] = _re;
            _redoIm[_redoCount] = _im;
            _redoCount++;
        }

        private void CheckBin(int bin)
        {
            if (bin < 0 || bin > Half)
            {
                throw new ArgumentOutOfRangeException("bin", "Bin index must be 0..N/2 (got " + bin + ").");
            }
        }
    }
}
