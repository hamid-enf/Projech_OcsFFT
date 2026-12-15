using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class JumperBatchDraft
    {
        public string Basis { get; }
        public IReadOnlyList<JumperGeometryDraft> Jumpers { get; }
        public JumperBatchDraft(string basis, IEnumerable<JumperGeometryDraft> jumpers)
        {
            if (string.IsNullOrWhiteSpace(basis) || basis.Length > 512 || jumpers == null)
                throw new ArgumentException("Batch draft needs a bounded batch basis and explicit jumper drafts.");
            var list = new List<JumperGeometryDraft>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var wire in jumpers)
            {
                if (wire == null || !ids.Add(wire.Id))
                    throw new ArgumentException("Null/duplicate jumper in batch draft.");
                list.Add(wire);
                if (list.Count > 64)
                    throw new ArgumentException("At most 64 jumper drafts per batch.");
            }
            if (list.Count == 0)
                throw new ArgumentException("Batch draft must not be empty.");
            Basis = basis.Trim();
            Jumpers = list.AsReadOnly();
        }
        public IReadOnlyList<BreadboardJumper> Build(JumperEditContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            var wires = new List<BreadboardJumper>();
            foreach (var draft in Jumpers)
                wires.Add(draft.Build(context, false));
            context.ValidateBatchCandidates(wires.AsReadOnly());
            return wires.AsReadOnly();
        }
        public JumperBatchChange Prepare(JumperEditContext context)
        {
            return new JumperBatchChange(context, Build(context), Basis);
        }
    }
    public static class JumperBatchText
    {
        private static string Header(string line, string key)
        {
            string[] fields = line.Split('|');
            if (fields.Length != 2 || fields[0].Trim() != key || string.IsNullOrWhiteSpace(fields[1]))
                throw new ArgumentException("Expected " + key + "|value in jumper batch.");
            return fields[1].Trim();
        }
        public static JumperBatchDraft Parse(string text)
        {
            if (text == null || text.Length > 524288)
                throw new ArgumentException("Jumper batch text must fit 512 Ki characters.");
            var lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            if (lines.Length > 8192)
                throw new ArgumentException("Jumper batch must fit 8192 lines.");
            var drafts = new List<JumperGeometryDraft>();
            string basis = null, active = null;
            StringBuilder block = null;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                if (line.StartsWith("batchbasis|", StringComparison.Ordinal))
                {
                    if (active != null || basis != null)
                        throw new ArgumentException("Batch basis is a single row outside jumper blocks.");
                    basis = Header(line, "batchbasis");
                }
                else if (line.StartsWith("begin|", StringComparison.Ordinal))
                {
                    if (active != null)
                        throw new ArgumentException("Nested jumper batch blocks are not permitted.");
                    active = Header(line, "begin");
                    new ComponentInstanceId(active);
                    block = new StringBuilder();
                }
                else if (line.StartsWith("finish|", StringComparison.Ordinal))
                {
                    if (active == null || Header(line, "finish") != active)
                        throw new ArgumentException("Batch finish id must match its open jumper block.");
                    var draft = JumperGeometryText.Parse(block.ToString());
                    if (draft.Id != active)
                        throw new ArgumentException("Block id and single-jumper draft id disagree.");
                    drafts.Add(draft);
                    if (drafts.Count > 64)
                        throw new ArgumentException("Batch draft exceeds 64 jumpers.");
                    active = null;
                    block = null;
                }
                else
                {
                    if (block == null)
                        throw new ArgumentException("Unknown row outside a jumper batch block.");
                    block.AppendLine(line);
                    if (block.Length > 131072)
                        throw new ArgumentException("Individual jumper draft exceeds 128 Ki characters.");
                }
            }
            if (active != null)
                throw new ArgumentException("Unterminated jumper draft block.");
            return new JumperBatchDraft(basis, drafts);
        }
        private static string Field(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('|') || value.Contains('\r') || value.Contains('\n'))
                throw new ArgumentException("Jumper batch field cannot be encoded losslessly.");
            return value;
        }
        public static string Format(JumperBatchDraft draft)
        {
            if (draft == null)
                throw new ArgumentNullException(nameof(draft));
            var text = new StringBuilder("# Atomic final-state jumper batch; one common clearance gate before apply\n");
            text.Append("batchbasis|").Append(Field(draft.Basis)).AppendLine();
            foreach (var wire in draft.Jumpers)
            {
                text.Append("begin|").Append(Field(wire.Id)).AppendLine();
                text.Append(JumperGeometryText.Format(wire));
                text.Append("finish|").Append(Field(wire.Id)).AppendLine();
            }
            string result = text.ToString();
            Parse(result);
            return result;
        }
        public static JumperBatchDraft FromWorkspace(BreadboardWorkspace workspace, IEnumerable<string> selectedIds)
        {
            if (workspace == null || selectedIds == null)
                throw new ArgumentNullException();
            var drafts = new List<JumperGeometryDraft>();
            foreach (string id in selectedIds)
            {
                var wire = JumperEditValue.Find(workspace, id);
                if (wire == null)
                    throw new ArgumentException("Batch export references nonexistent jumper: " + id);
                drafts.Add(JumperGeometryText.FromWire(wire));
                if (drafts.Count > 64)
                    throw new ArgumentException("Select at most 64 jumpers for a batch draft.");
            }
            return new JumperBatchDraft("Explicit final-state multi-jumper geometry/contact edit; electrical wire models retained", drafts);
        }
    }
}
