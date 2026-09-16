// =====================================================================
// ENF OcsFFT — Core / Errors.cs
// ---------------------------------------------------------------------------
// Every hardware/OS failure is translated into a plain-language message with
// a suggested fix before it reaches the UI. Ported from
// serial_console/core/errors.py and adapted to .NET exception types.
// =====================================================================

using System;
using System.IO;

namespace Enf.OcsFFT.Core
{
    /// <summary>A user-facing error: title + message + optional hint.</summary>
    public sealed class UserError
    {
        public string Title;
        public string Message;
        public string Hint;

        public UserError(string title, string message, string hint = null)
        {
            Title = title ?? "Error";
            Message = message ?? "An unexpected error occurred.";
            Hint = hint;
        }

        public override string ToString()
        {
            return Hint == null
                ? Title + ": " + Message
                : Title + ": " + Message + " " + Hint;
        }
    }

    /// <summary>Exception translation for the serial layer.</summary>
    public static class ErrorMapper
    {
        /// <summary>Map a failure raised while opening a port.</summary>
        public static UserError MapOpenError(Exception ex, string port)
        {
            string where = string.IsNullOrEmpty(port) ? "the serial port" : port;

            if (ex is UnauthorizedAccessException)
            {
                return new UserError(
                    "Cannot open " + where,
                    "Access was denied. The port may already be in use by another application, or your account lacks permission.",
                    "Close other terminal applications (including the Arduino Serial Monitor) and try again.");
            }
            if (ex is IOException)
            {
                return new UserError(
                    "Cannot open " + where,
                    "The port could not be opened. It may have been unplugged, or the driver refused the configuration.",
                    "Unplug and reconnect the device, refresh the port list, and verify the settings.");
            }
            if (ex is ArgumentException || ex is ArgumentOutOfRangeException)
            {
                return new UserError(
                    "Invalid serial settings",
                    "The driver rejected one of the settings for " + where + " (baud rate, data bits, parity or stop bits).",
                    "Try a standard combination such as 115200 8-N-1.");
            }
            if (ex is InvalidOperationException)
            {
                return new UserError(
                    "Port already open",
                    "The connection is already open on " + where + ".",
                    "Disconnect first, then connect again.");
            }
            return Unexpected(ex, "opening " + where);
        }

        /// <summary>Map a failure raised while reading (typically an unplug).</summary>
        public static UserError MapReadError(Exception ex, string port)
        {
            string where = string.IsNullOrEmpty(port) ? "the serial port" : port;
            if (ex is IOException || ex is OperationCanceledException)
            {
                return new UserError(
                    "Connection lost",
                    "Reading from " + where + " failed. The device was most likely unplugged.",
                    "Reconnect the device and open the port again.");
            }
            if (ex is UnauthorizedAccessException)
            {
                return new UserError(
                    "Connection lost",
                    "Access to " + where + " was revoked while reading.",
                    "Reconnect the device and open the port again.");
            }
            if (ex is TimeoutException)
            {
                // Not really an error in our polling design, but map it anyway.
                return new UserError("Read timeout", "No data arrived from " + where + " within the read window.");
            }
            return Unexpected(ex, "reading from " + where);
        }

        /// <summary>Map a failure raised while writing.</summary>
        public static UserError MapWriteError(Exception ex, string port)
        {
            string where = string.IsNullOrEmpty(port) ? "the serial port" : port;
            if (ex is TimeoutException)
            {
                return new UserError(
                    "Write timeout",
                    "The driver could not send the data to " + where + " in time.",
                    "Check the cable and flow-control settings; a device holding CTS low blocks RTS/CTS writes.");
            }
            if (ex is IOException)
            {
                return new UserError(
                    "Connection lost",
                    "Writing to " + where + " failed. The device was most likely unplugged.",
                    "Reconnect the device and open the port again.");
            }
            if (ex is UnauthorizedAccessException)
            {
                return new UserError(
                    "Connection lost",
                    "Access to " + where + " was revoked while writing.",
                    "Reconnect the device and open the port again.");
            }
            return Unexpected(ex, "writing to " + where);
        }

        private static UserError Unexpected(Exception ex, string context)
        {
            return new UserError(
                "Unexpected error",
                "An unexpected error occurred while " + context + ": " + ex.Message,
                "If this keeps happening, check the log files for a full traceback.");
        }
    }
}
