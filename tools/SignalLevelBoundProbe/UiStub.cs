// Minimal fake UI types for the extracted product handler; not WPF.
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.App.Views
{
    public sealed class FakeText { public string Text = ""; }
    public sealed class FakeCombo { public int SelectedIndex; }
    public partial class SignalLabWindow
    {
        public FakeText OutputLevelText = new FakeText();
        public FakeText OutputLoadOhmsBox = new FakeText();
        public FakeCombo OutputLoadCombo = new FakeCombo();
        public FakeCombo KindCombo = new FakeCombo();
        public SignalRecipe Recipe;
        public string DefinitionError;
        private SignalRecipe BuildPanelsRecipe(out string error) { error=DefinitionError; return Recipe; }
        public string Run() { UpdateOutputLevelText(); return OutputLevelText.Text; }
    }
}
