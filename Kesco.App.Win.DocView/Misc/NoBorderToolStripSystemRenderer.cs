using System.Windows.Forms;

namespace Kesco.App.Win.DocView.Misc
{
	public class NoBorderToolStripSystemRenderer : ToolStripSystemRenderer
	{
		protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {}
	}
}