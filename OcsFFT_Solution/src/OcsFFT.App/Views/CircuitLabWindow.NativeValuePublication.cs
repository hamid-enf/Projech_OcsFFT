using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void PublishNativeValueDraft(WorkbenchValueDraft draft)
        {
            if(draft == null) throw new ArgumentNullException(nameof(draft));
            RequirePhysicalPublicationIdle();
            if(!draft.Matches(SnapshotBenchDocument()))
                throw new InvalidOperationException("Workspace changed while this value editor was open. Reopen the editor; no stale coefficients were adopted.");
            AdoptPhysicalProjectAtomically(draft.Candidate(), draft.Original());
        }

        private bool TryPublishConfiguredNativeValue(LabProject original,
            ComponentInstanceId owner, PartValue replacement)
        {
            try
            {
                var draft = WorkbenchValueDraft.Prepare(original, owner, replacement);
                PublishNativeValueDraft(draft);
                return true;
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                StatusLine.Text = "Native configuration refused; previous document retained. " + error.Message;
                ResultBox.Text = StatusLine.Text;
                return false;
            }
        }
    }
}
