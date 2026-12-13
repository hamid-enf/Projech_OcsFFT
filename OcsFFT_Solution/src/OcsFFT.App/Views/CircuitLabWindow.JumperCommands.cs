using System;
using System.Globalization;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnJumperCommandHelp(object sender, RoutedEventArgs e)
        { LabLogOperation();
            ResultBox.Text = JumperBendCommand.Help;
        }
        private void OnStageJumperCommand(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                PrepareJumperInteraction();
                var selected = SelectedGeometryJumper();
                var draft = JumperGeometryText.Parse(JumperGeometryRequestBox.Text);
                if (draft.Id != selected.Id)
                    throw new ArgumentException("Read the selected jumper before changing its draft anchors.");
                var context = JumperContext();
                var source = draft.Build(context);
                var changed = JumperBendCommand.Apply(_breadboards, source, JumperBendCommandBox.Text);
                context.ValidateCandidate(changed, selected.Id);
                if (JumperEditValue.Same(changed, source))
                    throw new InvalidOperationException("Command changes nothing in this draft.");
                JumperGeometryRequestBox.Text = JumperGeometryText.Format(JumperGeometryText.FromWire(changed));
                InvalidateJumperGeometryPreparation();
                _scene.ClearCableGeometryPreview();
                ShowJumperHandles(changed);
                var profile = JumperGeometryProfile.Create(_breadboards, changed);
                ResultBox.Text = "DRAFT COMMAND ONLY / " + JumperBendCommandBox.Text + "\n" + profile.ToText() + "\n" +
                    "Saved source, topology, conductor dimensions and session model history are unchanged. Prepare, check and explicitly Apply to retain this draft.";
                JumperGeometryStatus.Text = "Draft command staged. Preparation/clearance invalidated. No saved geometry changed.";
                ShowJumperDraftVertices(changed);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Draft command refused: " + ex.Message + "\n" + JumperBendCommand.Help;
            }
        }
        private void OnListJumperDraftVertices(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                var source = SelectedGeometryJumper();
                var draft = JumperGeometryText.Parse(JumperGeometryRequestBox.Text);
                if (draft.Id != source.Id)
                    throw new ArgumentException("Draft id differs from the selected saved jumper.");
                var wire = draft.Build(JumperContext());
                ShowJumperDraftVertices(wire);
                ResultBox.Text = JumperGeometryProfile.Create(_breadboards, wire).ToText() + "\n" + JumperBendCommand.Help;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Draft vertex listing refused: " + ex.Message;
            }
        }
        private void ShowJumperDraftVertices(BreadboardJumper wire)
        {
            if (JumperDraftVerticesBox == null)
                return;
            BreadboardInstance board;
            if (!_breadboards.TryGet(wire.Start.BoardId, out board))
                throw new InvalidOperationException("Draft start board is missing.");
            var text = new StringBuilder("Intermediate anchor index / start-board-local mm / world mm\n");
            text.Append("Mode: ").AppendLine(wire.ExactPolyline ? "direct polyline" : wire.HasAuthoredPath ? "rounded anchors" : "automatic (unknown here)");
            for (int i = 0; i < wire.Bends.Count; i++)
            {
                var point = wire.Bends[i];
                double x, y, z;
                board.LocalToWorld(point.X, point.Y, point.Z, out x, out y, out z);
                text.Append(i).Append(" / ").Append(Millimetres(point.X)).Append(", ").Append(Millimetres(point.Y)).Append(", ")
                    .Append(Millimetres(point.Z)).Append(" / ").Append(Millimetres(x)).Append(", ").Append(Millimetres(y)).Append(", ")
                    .Append(Millimetres(z)).AppendLine();
            }
            if (wire.Bends.Count == 0)
                text.AppendLine("No intermediate anchors. Direct polyline mode connects the holes directly; legacy mode invokes the obstacle router.");
            text.AppendLine("Endpoints are physical contacts, not removable intermediate anchors. Splitting a direct segment uses the full path segment index (0 starts at the first hole).");
            JumperDraftVerticesBox.Text = text.ToString();
        }
        private static string Millimetres(double metres)
        {
            return (metres * 1000).ToString("G10", CultureInfo.InvariantCulture);
        }
    }
}
