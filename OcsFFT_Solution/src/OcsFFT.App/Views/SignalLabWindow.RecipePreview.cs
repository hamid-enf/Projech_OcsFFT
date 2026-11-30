// Actual Signal Lab recipe-preview body, split for a testable partial boundary.
// The product XAML handler delegates here; synthesis and native chart rendering are unchanged.
using System;
using System.Windows;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class SignalLabWindow
    {
        private void RenderRecipePreview(object sender, RoutedEventArgs e)
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // A valid new attempt invalidates the old native copy before any
            // product rendering; a failed attempt cannot publish partial data.
            _nativeRecipeSnapshot = null;
            _nativeRecipeDescription = null;
            StopPlay();
            _previewShows = "recipe";
            PreviewChart.ClearMarkers();
            try
            {
                int viewMode = SelectedChartViewIndex();
                // Auto-enable Signal 2 when the user picks Signal 2, Math/Result, Both, All 3, OR XY mode
                // so the chart never renders a blank channel or kicks out of XY.
                if ((viewMode != 0 || _xyMode) && recipe.ChannelB == null && ChanBEnable != null && ChanBEnable.IsChecked != true)
                {
                    EnableChannelBSilently();
                    string rebuildErr;
                    SignalRecipe rebuilt = BuildRecipe(out rebuildErr);
                    if (rebuildErr == null && rebuilt != null) recipe = rebuilt;
                }

                EnsureXyUsable(recipe);
                int count = ResolvePreviewSampleCount(recipe);
                bool enforceSeamless = SeamlessLoopCheck == null || SeamlessLoopCheck.IsChecked == true;
                SignalLabMathOp mathOp = SelectedMathOp();

                if (recipe.ChannelB != null)
                {
                    DualChannelSource pair = SignalFactory.CreatePair(recipe);
                    double[][] both = pair.GeneratePair(count);
                    double[] chA = both[0];
                    double[] chB = both[1];
                    double loopA = EstimatePreviewLoopHz(recipe);
                    double loopB = EstimatePreviewLoopHz(recipe.ChannelB);

                    if (enforceSeamless && loopA > 0 && !SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe))
                    {
                        chA = SignalLabDacPlanner.EnforcePeriodicContinuity(chA, recipe.SampleRateHz, loopA, false);
                    }
                    if (enforceSeamless && loopB > 0 && !SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe.ChannelB))
                    {
                        chB = SignalLabDacPlanner.EnforcePeriodicContinuity(chB, recipe.SampleRateHz, loopB, false);
                    }

                    double[] mathTrace = SignalLabDacPlanner.ComputeMath(chA, chB, mathOp);
                    if (enforceSeamless && loopA > 0
                        && !SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe)
                        && !SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe.ChannelB))
                    {
                        mathTrace = SignalLabDacPlanner.EnforcePeriodicContinuity(mathTrace, recipe.SampleRateHz, loopA, false);
                    }

                    if (_xyMode)
                    {
                        both[0] = chA;
                        both[1] = chB;
                        XyChart.SetParametricData(0, both[0], both[1]);
                    }

                    // R719 (F-14): the badge must describe the trace that is
                    // DRAWN. For the math view it was measured over mathTrace
                    // but against CH A's period and CH A's discontinuity flag
                    // — so "CH A sine x CH B 10 kHz PRBS" was judged on A's
                    // 1-sample grid. The enforcement above is gated on BOTH
                    // channels; the badge now agrees with it.
                    double viewLoop = viewMode == 1 ? loopB
                        : (viewMode == 2 ? Math.Max(loopA, loopB) : loopA);
                    bool viewStep = viewMode == 1
                        ? SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe.ChannelB)
                        : (viewMode == 2
                            ? (SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe)
                                || SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe.ChannelB))
                            : SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe));
                    UpdateContinuityBadge(
                        viewMode == 1 ? chB : (viewMode == 2 ? mathTrace : chA),
                        recipe.SampleRateHz,
                        viewLoop,
                        viewStep);

                    if (viewMode == 0)
                    {
                        PreviewChart.SetLineData(0, chA, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        PreviewChart.ClearLine(1);
                        PreviewChart.ClearLine(2);
                        ShowChannelLegend(true, false, false);
                        PreviewStatus.Text = "Signal 1 (CH A): " + recipe.Describe();
                    }
                    else if (viewMode == 1)
                    {
                        PreviewChart.ClearLine(0);
                        PreviewChart.SetLineData(1, chB, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        PreviewChart.ClearLine(2);
                        ShowChannelLegend(false, true, false);
                        PreviewStatus.Text = "Signal 2 (CH B): " + recipe.ChannelB.Describe();
                    }
                    else if (viewMode == 2)
                    {
                        PreviewChart.ClearLine(0);
                        PreviewChart.ClearLine(1);
                        PreviewChart.SetLineData(2, mathTrace, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        ShowChannelLegend(false, false, true);
                        PreviewStatus.Text = "Math / Result (" + MathOpShortName(mathOp) + "): CH1 ∘ CH2";
                    }
                    else if (viewMode == 4)
                    {
                        PreviewChart.SetLineData(0, chA, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        PreviewChart.SetLineData(1, chB, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        PreviewChart.SetLineData(2, mathTrace, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        ShowChannelLegend(true, true, true);
                        PreviewStatus.Text = "All 3 (CH1 + CH2 + " + MathOpShortName(mathOp) + "): " + recipe.Describe();
                    }
                    else
                    {
                        PreviewChart.SetLineData(0, chA, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        PreviewChart.SetLineData(1, chB, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        ShowChannelLegend(true, true, recipe.ChannelBSumEnabled);
                        if (recipe.ChannelBSumEnabled)
                        {
                            PreviewChart.SetLineData(2, mathTrace, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                        }
                        else
                        {
                            PreviewChart.ClearLine(2);
                        }
                        PreviewStatus.Text = "Both (CH1 + CH2): " + recipe.Describe()
                            + (recipe.ChannelBSumEnabled ? " · +" + MathOpShortName(mathOp) : "");
                    }

                    // Retain previewed arrays too so real-time view/math switching is instant
                    _retainedPlayA.Clear();
                    _retainedPlayB.Clear();
                    _retainedPlayA.AddRange(chA);
                    _retainedPlayB.AddRange(chB);
                    _retainedPlayRateHz = recipe.SampleRateHz;

                    if (VdivCombo != null && VdivCombo.SelectedIndex <= 0)
                    {
                        PreviewChart.ZoomExtents();
                    }
                    UpdateStatus("preview (" + ViewModeLabel(viewMode) + "): " + chA.Length + " of " + count + " paired samples @ " +
                                 Format.Points((int)Math.Min(int.MaxValue, recipe.SampleRateHz)) + " Hz");
                    PublishNativeRecipe(recipe.SampleRateHz, viewMode, recipe.ChannelBSumEnabled,
                        enforceSeamless, mathOp, chA, chB, mathTrace);
                }
                else
                {
                    ISampleSource source = SignalFactory.Create(recipe);
                    double[] samples = source.Generate(count);
                    double loopA = EstimatePreviewLoopHz(recipe);
                    bool intentionalStep = SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe);
                    if (enforceSeamless && loopA > 0 && !intentionalStep)
                    {
                        samples = SignalLabDacPlanner.EnforcePeriodicContinuity(samples, recipe.SampleRateHz, loopA, false);
                    }
                    UpdateContinuityBadge(samples, recipe.SampleRateHz, loopA, intentionalStep);
                    // R719 (F-04): the single-channel branch used to leave
                    // the retained PLAY pair untouched, so after playing a
                    // pair and then previewing a single-channel recipe the
                    // XY toggle drew the OLD pair and labelled it the
                    // current CH1/CH2 relationship. The retained frame is
                    // this document now: A is the samples shown, and there
                    // is no B — not an empty list left over from a pair,
                    // and not A repeated.
                    _retainedPlayA.Clear();
                    _retainedPlayB.Clear();
                    _retainedPlayA.AddRange(samples);
                    _retainedPlayRateHz = recipe.SampleRateHz;
                    PreviewChart.SetLineData(0, samples, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                    PreviewChart.ClearLine(1);
                    PreviewChart.ClearLine(2);
                    ShowChannelLegend(true, false, false);
                    if (VdivCombo != null && VdivCombo.SelectedIndex <= 0)
                    {
                        PreviewChart.ZoomExtents();
                    }
                    PreviewStatus.Text = "Signal 1 (CH A): " + recipe.Describe();
                    UpdateStatus("preview (Signal 1): " + samples.Length + " samples @ " +
                                 Format.Points((int)Math.Min(int.MaxValue, recipe.SampleRateHz)) + " Hz");
                    PublishNativeRecipe(recipe.SampleRateHz, 0, false, enforceSeamless, mathOp, samples, null, null);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Preview failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

    }
}
