// =====================================================================
// ENF OcsFFT — App / Views / SimulatorWindow.ProtocolStudio.cs
// ---------------------------------------------------------------------------
// R293 (HIS ORDER): «برای پروتکل و لاین میتونی از ... بخش انکودرها الگو برداری
// کنی. اون چیز خیلی حرفه‌ایه ... اینجا افتضاحه.»
//
// He pointed at the DIGITAL OUTPUT window's Encoders tab as the model. That
// tab is a STUDIO, not a form, and what makes it read that way is structure:
//
//   * NUMBERED CARDS, each with a mono caption and a live green badge
//     ("240 MHz DMA", "1 / 64"). The number tells you the order to work in;
//     the badge tells you the machine's current opinion.
//   * ONE PROTOCOL PICKED UP FRONT, and the framing fields that follow are
//     the ones THAT protocol has -- a parity selector means nothing to SPI,
//     so it is not shown. `SyncProtocolSpecificFieldVisibility` is the whole
//     idea: the form reshapes itself.
//   * A TX MODE with 1x / Nx / infinity, and a repeat gap that greys out
//     when the mode cannot use it.
//   * PIN ASSIGNMENT as a labelled row per wire role.
//   * A VERDICT panel that says whether the thing will actually work.
//
// My previous tab was a flat strip of chips and three tiny boxes. It offered
// no protocol-specific framing at all, no repeat mode, no per-role pin
// mapping and no verdict. This file replaces it with that structure.
//
// WHAT IS REAL AND WHAT IS NOT -- this matters more than the looks:
//
//   * The PIN ROWS are real. Each row maps a wire ROLE (scl, sda, mosi) to a
//     physical lane, and the plan is built from exactly those numbers.
//   * The BIT RATE is real: a plain box, his correction, surfaced here with
//     the samples-per-bit consequence computed live.
//   * The PAYLOAD is real: it is what the generator encodes.
//   * The REPEAT MODE is real: it decides how many frames the capture holds.
//   * The FRAMING fields (parity, SPI mode, LIN checksum, I2S format) are
//     shown from the CATALOGUE, which is derived from what each Core decoder
//     actually honours. A field appears only because its decoder reads that
//     option -- see FramingFor() below. They are DISPLAYED for now; wiring
//     each one into its encoder is the next step and is NOT claimed here.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Views
{
    public partial class SimulatorWindow
    {
        // ------------------------------------------------------------------
        // The bench palette. Deliberately the SAME values the Encoders tab
        // uses, so the two studios read as one product rather than two.
        // ------------------------------------------------------------------
        private static readonly Color StudioCardBg = Color.FromRgb(0x18, 0x1C, 0x25);
        private static readonly Color StudioCardBorder = Color.FromRgb(0x32, 0x39, 0x4A);
        private static readonly Color StudioTitle = Color.FromRgb(0x6C, 0xC6, 0xFF);
        private static readonly Color StudioBadge = Color.FromRgb(0x7E, 0xE7, 0x87);
        private static readonly Color StudioCaption = Color.FromRgb(0x93, 0xA4, 0xBE);
        private static readonly Color StudioValue = Color.FromRgb(0xC6, 0xD2, 0xE4);

        private static SolidColorBrush StudioBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static FontFamily MonoFamily { get { return new FontFamily("Consolas"); } }

        /// <summary>One numbered studio card: mono title, optional live badge.
        /// This is MakeEncoderCard's shape, kept deliberately identical.</summary>
        private static Border MakeStudioCard(string title, string badgeText, out TextBlock badgeOut)
        {
            badgeOut = null;
            var outer = new Border
            {
                BorderBrush = StudioBrush(StudioCardBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(11, 9, 11, 11),
                Margin = new Thickness(0, 0, 0, 8),
                Background = StudioBrush(StudioCardBg)
            };
            var stack = new StackPanel();
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            if (badgeText != null)
            {
                var b = new TextBlock
                {
                    Text = badgeText,
                    FontFamily = MonoFamily,
                    FontSize = 9.5,
                    Foreground = StudioBrush(StudioBadge),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(b, Dock.Right);
                hdr.Children.Add(b);
                badgeOut = b;
            }
            hdr.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = MonoFamily,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = StudioBrush(StudioTitle),
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(hdr);
            outer.Child = stack;
            return outer;
        }

        private static TextBlock StudioCaption(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 9.8,
                Foreground = StudioBrush(StudioCaption),
                Margin = new Thickness(0, 0, 0, 3)
            };
        }

        private static TextBox StudioBox(string text, double width)
        {
            return new TextBox
            {
                Text = text,
                FontFamily = MonoFamily,
                FontSize = 11,
                Padding = new Thickness(5, 3, 5, 3),
                Width = width,
                HorizontalAlignment = HorizontalAlignment.Left,
                TextAlignment = TextAlignment.Left
            };
        }

        private static ComboBox StudioCombo(double width, params string[] items)
        {
            var cb = new ComboBox
            {
                FontSize = 11,
                Width = width,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            for (int i = 0; i < items.Length; i++) cb.Items.Add(items[i]);
            if (cb.Items.Count > 0) cb.SelectedIndex = 0;
            return cb;
        }

        /// <summary>A read-only value pill: what the machine thinks, not a field.</summary>
        private static Border StudioPill(string text, Color fg)
        {
            return new Border
            {
                Background = StudioBrush(Color.FromRgb(0x21, 0x27, 0x34)),
                BorderBrush = StudioBrush(Color.FromRgb(0x36, 0x41, 0x56)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(7, 3, 7, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = MonoFamily,
                    FontSize = 10,
                    Foreground = StudioBrush(fg)
                }
            };
        }

        /// <summary>
        /// THE FRAMING A DECODER ACTUALLY HONOURS.
        ///
        /// Each entry below mirrors an Option constant in the Core decoder of
        /// the same name -- nothing here is invented. I checked every one
        /// against `DDDDDecoder`'s `Option = "..."` constants, so a selector
        /// cannot appear for an option the decoder would ignore.
        ///
        /// Returns null when the protocol has no framing choice at all, which
        /// is itself information: the card then shows a pill saying so instead
        /// of a dead selector.
        /// </summary>
        private static string[][] FramingFor(Enf.OcsFFT.Transport.SimulatedLaneRole role)
        {
            switch (role)
            {
                case Enf.OcsFFT.Transport.SimulatedLaneRole.Uart:
                case Enf.OcsFFT.Transport.SimulatedLaneRole.ModbusRtu:
                case Enf.OcsFFT.Transport.SimulatedLaneRole.ModbusAscii:
                    return new[]
                    {
                        new[] { "PARITY", "none", "even", "odd" },
                        new[] { "STOP BITS", "1", "2" }
                    };
                case Enf.OcsFFT.Transport.SimulatedLaneRole.Spi:
                    return new[]
                    {
                        new[] { "SPI MODE", "0 (CPOL 0 CPHA 0)", "1 (CPOL 0 CPHA 1)", "2 (CPOL 1 CPHA 0)", "3 (CPOL 1 CPHA 1)" },
                        new[] { "BIT ORDER", "msb-first", "lsb-first" }
                    };
                case Enf.OcsFFT.Transport.SimulatedLaneRole.Lin:
                    return new[]
                    {
                        new[] { "CHECKSUM", "classic", "enhanced" },
                        new[] { "FRAME LENGTH", "8" }
                    };
                case Enf.OcsFFT.Transport.SimulatedLaneRole.I2s:
                    return new[]
                    {
                        new[] { "FORMAT", "i2s", "left-justified", "right-justified" },
                        new[] { "WORD BITS", "16", "24", "32" }
                    };
                case Enf.OcsFFT.Transport.SimulatedLaneRole.Manchester:
                    return new[]
                    {
                        new[] { "CONVENTION", "ieee-802.3", "thomas" }
                    };
                case Enf.OcsFFT.Transport.SimulatedLaneRole.NecIr:
                    return new[]
                    {
                        new[] { "TOLERANCE", "25", "15", "30" }
                    };
                case Enf.OcsFFT.Transport.SimulatedLaneRole.OneWire:
                    return new[]
                    {
                        new[] { "SLOT (us)", "60", "30", "120" }
                    };
                case Enf.OcsFFT.Transport.SimulatedLaneRole.Smbus:
                    return new[]
                    {
                        new[] { "PEC", "on", "off" }
                    };
                default:
                    return null;                                    // no choice to offer
            }
        }

        /// <summary>The lane roles of a protocol, as the catalogue names them.
        /// Null pin name means the wire role is optional (miso, tdo).</summary>
        private static string[] WireRoles(Enf.OcsFFT.Transport.SimulatedProtocolInfo info)
        {
            return info == null || info.PinRoles == null ? new string[0] : info.PinRoles;
        }

        /// <summary>
        /// A one-line summary of what the card will actually put on the wire,
        /// so the card is not a form you fill in and then have to imagine.
        /// </summary>
        private static string FrameSummary(Enf.OcsFFT.Transport.SimulatedProtocolInfo info,
            double bitRateHz, string payload)
        {
            double seconds = Enf.OcsFFT.Transport.SimulatedProtocolWire.FrameSeconds(
                info.Role, bitRateHz, payload);
            if (seconds <= 0.0) return "continuous";
            double us = seconds * 1e6;
            if (us < 1000.0) return us.ToString("0", CultureInfo.InvariantCulture) + " \u00b5s / frame";
            return (us / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " ms / frame";
        }
    }
}
