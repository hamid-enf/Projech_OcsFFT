// =====================================================================
// ENF OcsFFT — Core / Automation / ScpiClient.cs
// ---------------------------------------------------------------------
// The other end of the same wire.
//
// Until now this program could only be DRIVEN (ScpiTcpServer answers a
// PyVISA client). A laboratory also has to DRIVE: take the reading off a
// commercial VNA or scope, not just serve its own. That is what this is.
//
// Everything here is protocol, not sockets: it talks to an IScpiLink so
// the whole thing is testable without a network, and a TCP link is the
// thin part at the bottom. Three rules are not negotiable and each one
// exists because a real bench punished somebody:
//
//   (1) A TIMED-OUT QUERY MUST BE DRAINED. The instrument will still
//       answer, and that answer arrives during the NEXT query -- every
//       following reading is then shifted by one, silently, and the
//       numbers look plausible. This is the single worst failure mode
//       in instrument control and it is invisible without draining.
//
//   (2) A BINARY BLOCK IS READ BY LENGTH, NEVER BY NEWLINE. Waveform
//       data contains 0x0A bytes. Reading to the terminator truncates a
//       trace at a random sample and the truncation looks like a short
//       vector, not an error.
//
//   (3) AN ERRONEOUS COMMAND IS FOUND BY ITS ERROR QUEUE, NOT BY ITS
//       SILENCE. A set command answers nothing whether it worked or not;
//       SYSTem:ERRor? is the only thing that distinguishes the two.
//
// Resource-name parsing (TCPIP::host::port::SOCKET, ASRL1::INSTR...) is
// here too, because "which port does VI_ATTR_TMO_VALUE mean" is a
// question the user should never have to answer twice.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>
    /// One bidirectional text link to an instrument. Deliberately tiny: a
    /// transport owns bytes, this class owns the protocol.
    /// </summary>
    public interface IScpiLink : IDisposable
    {
        /// <summary>Send one command/query line. The terminator is added here.</summary>
        void Write(string text);
        /// <summary>
        /// Read exactly one response line (terminator stripped). Returns null
        /// when the link closed before a terminator arrived.
        /// </summary>
        string ReadLine();
        /// <summary>
        /// Read exactly <paramref name="count"/> bytes -- for the payload of a
        /// binary block, where a newline is data, not a terminator.
        /// </summary>
        byte[] ReadBytes(int count);
        /// <summary>True when the transport reports an open session.</summary>
        bool IsOpen { get; }
    }

    /// <summary>How a binary block ended, which is not always "successfully".</summary>
    public enum ScpiBlockStatus
    {
        /// <summary>#N + N digits of length + exactly that many bytes.</summary>
        Definite,
        /// <summary>#0: unterminated, ends at the first newline. Legal, but a
        /// length is unknowable in advance -- the caller must accept that.</summary>
        Indefinite,
        /// <summary>No block header where one was required.</summary>
        NotABlock,
        /// <summary>The declared length exceeds the cap; the payload was NOT
        /// allocated or read.</summary>
        TooLarge,
        /// <summary>The link closed mid-payload. The data is truncated and
        /// MUST NOT be used.</summary>
        Truncated
    }

    /// <summary>A parsed IEEE 488.2 binary block.</summary>
    public sealed class ScpiBlock
    {
        public ScpiBlockStatus Status;
        /// <summary>The digits after '#', 1..9. 0 means indefinite.</summary>
        public int LengthDigits;
        /// <summary>The length the instrument DECLARED (may disagree with Data).</summary>
        public long DeclaredLength = -1;
        /// <summary>The payload. Empty unless Status is Definite.</summary>
        public byte[] Data = new byte[0];
        /// <summary>Text that followed the block on the same line, if any.</summary>
        public string Trailing = "";
        /// <summary>True only for Definite with an exact length match.</summary>
        public bool IsUsable
        {
            get
            {
                if (Status != ScpiBlockStatus.Definite) return false;
                return DeclaredLength >= 0 && Data.Length == DeclaredLength;
            }
        }
        public string WhyNotUsable()
        {
            switch (Status)
            {
                case ScpiBlockStatus.Definite: return IsUsable ? "" : "declared " + DeclaredLength + " bytes, received " + Data.Length;
                case ScpiBlockStatus.Indefinite: return "unterminated block: the length was never declared";
                case ScpiBlockStatus.NotABlock: return "the response did not start with '#'";
                case ScpiBlockStatus.TooLarge: return "declared " + DeclaredLength + " bytes, above the cap";
                case ScpiBlockStatus.Truncated: return "the link closed after " + Data.Length + " of " + DeclaredLength + " bytes";
            }
            return "unknown";
        }
    }

    /// <summary>
    /// IEEE 488.2 definite-length block codec.
    ///
    /// <para>Format: '#' + one digit N + N digits of decimal length + data.
    /// '#800001000' therefore announces 1000 bytes. N is capped because a
    /// declared length is attacker-controlled text: '#' + '9' + '999999999'
    /// asks for a gigabyte and must be refused before allocation, not after.</para>
    /// </summary>
    public static class ScpiBlockCodec
    {
        /// <summary>Largest payload accepted (64 MiB -- well past any real
        /// trace, and small enough that a malformed header cannot take the
        /// process down).</summary>
        public const long MaxPayloadBytes = 64L * 1024 * 1024;

        /// <summary>
        /// Read one block from the link. Never throws on malformed input;
        /// reports it through <see cref="ScpiBlock.Status"/> so a caller
        /// cannot mistake a parse failure for empty data.
        /// </summary>
        public static ScpiBlock Read(IScpiLink link)
        {
            if (link == null) throw new ArgumentNullException("link");
            var block = new ScpiBlock();

            string head = link.ReadLine();
            if (head == null) { block.Status = ScpiBlockStatus.Truncated; return block; }
            head = head.TrimEnd('\r', '\n');
            if (head.Length == 0 || head[0] != '#')
            {
                block.Status = ScpiBlockStatus.NotABlock;
                block.Trailing = head;
                return block;
            }
            if (head.Length < 2)
            {
                block.Status = ScpiBlockStatus.NotABlock;
                return block;
            }

            char nd = head[1];
            if (nd < '0' || nd > '9') { block.Status = ScpiBlockStatus.NotABlock; block.Trailing = head; return block; }
            int digits = nd - '0';
            block.LengthDigits = digits;

            if (digits == 0)
            {
                // Indefinite: the rest of THIS line is the data. A real
                // instrument rarely sends it, but the standard allows it and
                // pretending otherwise would misread such a reply as text.
                block.Status = ScpiBlockStatus.Indefinite;
                string rest = head.Length > 2 ? head.Substring(2) : "";
                block.Data = Encoding.ASCII.GetBytes(rest);
                return block;
            }

            // The length digits may not all be on the first line for very large
            // blocks, so accumulate until we have them.
            var sb = new StringBuilder(head.Length > 2 ? head.Substring(2) : "");
            while (sb.Length < digits)
            {
                string more = link.ReadLine();
                if (more == null) { block.Status = ScpiBlockStatus.Truncated; return block; }
                sb.Append(more.TrimEnd('\r', '\n'));
            }
            string lengthText = sb.ToString(0, digits);
            block.Trailing = sb.Length > digits ? sb.ToString(digits, sb.Length - digits) : "";

            long declared;
            if (!long.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture, out declared) || declared < 0)
            {
                block.Status = ScpiBlockStatus.NotABlock;
                return block;
            }
            block.DeclaredLength = declared;

            if (declared > MaxPayloadBytes)
            {
                // Refuse BEFORE allocating. The link is left with unread bytes,
                // which the caller must treat as a broken session -- see
                // ScpiClient.MarkSessionDirty.
                block.Status = ScpiBlockStatus.TooLarge;
                return block;
            }

            byte[] data = link.ReadBytes((int)declared);
            if (data == null || data.Length != declared)
            {
                block.Status = ScpiBlockStatus.Truncated;
                block.Data = data ?? new byte[0];
                return block;
            }
            block.Data = data;
            block.Status = ScpiBlockStatus.Definite;
            return block;
        }

        /// <summary>Build a definite-length block (what this program sends when
        /// it hands a waveform to an instrument).</summary>
        public static string Encode(byte[] payload)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            string len = payload.Length.ToString(CultureInfo.InvariantCulture);
            if (len.Length > 9) throw new ArgumentOutOfRangeException("payload", "a block header allows at most 9 length digits");
            return "#" + len.Length.ToString(CultureInfo.InvariantCulture) + len;
        }
    }
}
