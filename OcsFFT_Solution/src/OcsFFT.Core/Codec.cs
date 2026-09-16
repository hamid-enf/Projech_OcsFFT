// =====================================================================
// ENF OcsFFT — Core / Codec.cs
// ---------------------------------------------------------------------------
// Hex/ASCII formatting and payload building for the serial console.
//
// Ported from serial_console/core/codec.py (github.com/hamid-enf/Serial_App).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>Validation failures that are shown to the user as plain text.</summary>
    [Serializable]
    public class ValidationError : Exception
    {
        public ValidationError(string message) : base(message) { }
        protected ValidationError(System.Runtime.Serialization.SerializationInfo info,
            System.Runtime.Serialization.StreamingContext context) : base(info, context) { }
    }

    /// <summary>Hex/ASCII encoding and decoding helpers.</summary>
    public static class Codec
    {
        // ------------------------------------------------------------------
        // Hex parsing
        // ------------------------------------------------------------------
        /// <summary>
        /// Parse a user-typed hex payload into raw bytes. Accepts
        /// "48 65 6C", "0x48,0x65", "48-65-6C", "4865 6C" — tokens separated by
        /// whitespace, commas, semicolons, colons or dashes, each with an
        /// optional 0x prefix. Tokens of odd digit length are rejected with a
        /// message that names the offending token.
        /// </summary>
        public static byte[] ParseHex(string text)
        {
            if (string.IsNullOrEmpty(text)) return new byte[0];

            string normalized = text.Replace("0x", " ").Replace("0X", " ");
            char[] separators = { ' ', ',', ';', ':', '-', '\t', '\r', '\n', '|', '_' };
            string[] tokens = normalized.Split(separators, StringSplitOptions.RemoveEmptyEntries);

            var bytes = new List<byte>(tokens.Length);
            foreach (string token in tokens)
            {
                if (token.Length % 2 != 0)
                {
                    throw new ValidationError(
                        "Hex token \"" + token + "\" has an odd number of digits. " +
                        "Each byte needs two hex digits, e.g. 48 or 0x48.");
                }
                for (int i = 0; i < token.Length; i += 2)
                {
                    int hi = HexDigit(token[i]);
                    int lo = HexDigit(token[i + 1]);
                    if (hi < 0 || lo < 0)
                    {
                        throw new ValidationError(
                            "\"" + token + "\" is not valid hexadecimal. Use digits 0-9 and letters A-F.");
                    }
                    bytes.Add((byte)((hi << 4) | lo));
                }
            }
            return bytes.ToArray();
        }

        private static int HexDigit(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        /// <summary>True when <paramref name="text"/> parses cleanly as hex.</summary>
        public static bool TryParseHex(string text, out byte[] result)
        {
            try
            {
                result = ParseHex(text);
                return true;
            }
            catch (ValidationError)
            {
                result = null;
                return false;
            }
        }

        // ------------------------------------------------------------------
        // Hex formatting
        // ------------------------------------------------------------------
        public static string FormatHex(byte[] data, int offset, int count, bool uppercase = true, string separator = " ")
        {
            if (data == null || count == 0) return string.Empty;
            string hexDigits = uppercase ? "0123456789ABCDEF" : "0123456789abcdef";
            var sb = new StringBuilder(count * 3);
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(separator);
                byte b = data[offset + i];
                sb.Append(hexDigits[b >> 4]);
                sb.Append(hexDigits[b & 0x0F]);
            }
            return sb.ToString();
        }

        public static string FormatHex(byte[] data, bool uppercase = true, string separator = " ")
        {
            if (data == null) return string.Empty;
            return FormatHex(data, 0, data.Length, uppercase, separator);
        }

        /// <summary>
        /// Classic hexdump: "00000000  48 65 6C 6C 6F 20 57 6F  72 6C 64 21 0D 0A        Hello World!.."
        /// </summary>
        public static string FormatHexDump(byte[] data, int offset, int count, int bytesPerLine = 16, bool uppercase = true)
        {
            if (data == null || count <= 0) return string.Empty;
            if (bytesPerLine < 1) bytesPerLine = 16;
            string hexDigits = uppercase ? "0123456789ABCDEF" : "0123456789abcdef";

            var sb = new StringBuilder(count * 5);
            for (int lineStart = 0; lineStart < count; lineStart += bytesPerLine)
            {
                int lineLength = Math.Min(bytesPerLine, count - lineStart);

                // Offset column.
                long lineOffset = (long)offset + lineStart;
                sb.Append(lineOffset.ToString("X8"));
                sb.Append("  ");

                // Hex column: two 8-byte groups with an extra space between them.
                for (int i = 0; i < bytesPerLine; i++)
                {
                    if (i == 8) sb.Append(' ');
                    if (i < lineLength)
                    {
                        byte b = data[offset + lineStart + i];
                        sb.Append(hexDigits[b >> 4]);
                        sb.Append(hexDigits[b & 0x0F]);
                    }
                    else
                    {
                        sb.Append("  ");
                    }
                    sb.Append(' ');
                }
                sb.Append(' ');

                // ASCII column.
                for (int i = 0; i < lineLength; i++)
                {
                    sb.Append(ToPrintableChar(data[offset + lineStart + i]));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public static string FormatHexDump(byte[] data, int bytesPerLine = 16, bool uppercase = true)
        {
            if (data == null) return string.Empty;
            return FormatHexDump(data, 0, data.Length, bytesPerLine, uppercase);
        }

        private static char ToPrintableChar(byte b)
        {
            return (b >= 0x20 && b <= 0x7E) ? (char)b : '.';
        }

        /// <summary>Map every byte to printable ASCII, replacing the rest with
        /// <paramref name="placeholder"/> (used for hexdump ASCII columns).</summary>
        public static string ToPrintableAscii(byte[] data, int offset, int count, char placeholder = '.')
        {
            if (data == null || count <= 0) return string.Empty;
            var chars = new char[count];
            for (int i = 0; i < count; i++)
            {
                byte b = data[offset + i];
                chars[i] = (b >= 0x20 && b <= 0x7E) ? (char)b : placeholder;
            }
            return new string(chars);
        }

        public static string ToPrintableAscii(byte[] data, char placeholder = '.')
        {
            if (data == null) return string.Empty;
            return ToPrintableAscii(data, 0, data.Length, placeholder);
        }

        // ------------------------------------------------------------------
        // Text decoding
        // ------------------------------------------------------------------
        /// <summary>Resolve a user-facing encoding name to a System.Text encoding.
        /// Unknown names fall back to UTF-8 rather than throwing.</summary>
        public static Encoding ResolveEncoding(string name)
        {
            if (string.IsNullOrEmpty(name)) return Encoding.UTF8;
            try
            {
                var enc = Encoding.GetEncoding(name.Trim());
                return enc ?? Encoding.UTF8;
            }
            catch (ArgumentException)
            {
                return Encoding.UTF8;
            }
        }

        public static string DecodeText(byte[] data, int offset, int count, string encodingName)
        {
            if (data == null || count <= 0) return string.Empty;
            // Replacement fallback keeps a flood of binary junk from throwing.
            return ResolveEncoding(encodingName).GetString(data, offset, count);
        }

        public static string DecodeText(byte[] data, string encodingName)
        {
            if (data == null) return string.Empty;
            return DecodeText(data, 0, data.Length, encodingName);
        }

        // ------------------------------------------------------------------
        // Payload building
        // ------------------------------------------------------------------
        /// <summary>
        /// Build the wire payload for a send: text (encoded) or hex (parsed),
        /// plus the selected line-ending suffix.
        /// </summary>
        public static byte[] BuildPayload(string text, bool hexMode, LineEnding lineEnding, string encodingName)
        {
            byte[] body;
            if (hexMode)
            {
                body = ParseHex(text); // throws ValidationError with a clear message
            }
            else
            {
                body = string.IsNullOrEmpty(text)
                    ? new byte[0]
                    : ResolveEncoding(encodingName).GetBytes(text);
            }

            byte[] suffix = lineEnding.SuffixBytes();
            if (suffix.Length == 0) return body;

            var payload = new byte[body.Length + suffix.Length];
            Buffer.BlockCopy(body, 0, payload, 0, body.Length);
            Buffer.BlockCopy(suffix, 0, payload, body.Length, suffix.Length);
            return payload;
        }

        // ------------------------------------------------------------------
        // Line splitting
        // ------------------------------------------------------------------
        /// <summary>
        /// Split text into lines, keeping the terminator attached to each line
        /// ("\r\n", "\n" or a lone "\r" all count as line breaks).
        /// </summary>
        public static List<string> SplitLinesKeepEnds(string text)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text)) return lines;

            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n')
                {
                    lines.Add(text.Substring(start, i - start + 1));
                    start = i + 1;
                }
                else if (c == '\r')
                {
                    int end = (i + 1 < text.Length && text[i + 1] == '\n') ? i + 2 : i + 1;
                    lines.Add(text.Substring(start, end - start));
                    start = end;
                    if (end > i + 1) i++; // consumed the \n of a \r\n
                }
            }
            if (start < text.Length) lines.Add(text.Substring(start));
            return lines;
        }
    }

    /// <summary>
    /// Incremental text decoder used by the terminal renderer. A multi-byte
    /// UTF-8 character split across two serial reads must be reassembled, and
    /// an unfinished RX character must not be completed by the next TX echo —
    /// so the renderer keeps one decoder per direction.
    /// </summary>
    public sealed class StreamDecoder
    {
        private readonly Decoder _decoder;
        private int _pendingBytes;

        public StreamDecoder(string encodingName)
        {
            Encoding encoding = Codec.ResolveEncoding(encodingName);
            // Replacement fallback: invalid sequences become U+FFFD, never throw.
            _decoder = encoding.GetDecoder();
        }

        public string Decode(byte[] data, int count)
        {
            if (data == null || count <= 0) return string.Empty;
            char[] chars = new char[_decoder.GetCharCount(data, 0, count, false)];
            int produced = _decoder.GetChars(data, 0, count, chars, 0, false);
            _pendingBytes = 0; // approximation: decoder holds partials internally
            return new string(chars, 0, produced);
        }

        /// <summary>
        /// Approximate byte count still held back as an incomplete character.
        /// The BCL decoder hides its internal state, so this tracks only what
        /// Decode has been asked for; it exists so callers can note that a
        /// partial character may be pending (used by exports).
        /// </summary>
        public int PendingBytes
        {
            get { return _pendingBytes; }
        }
    }
}
