using System.Drawing;
using System.Windows.Forms;

namespace Kesco.App.Win.DocView.Misc
{
	public class NoGradientProfessionalColors(Color backColor) : ProfessionalColorTable
	{
		public override Color ToolStripGradientBegin => backColor;
		public override Color ToolStripGradientMiddle => backColor;
		public override Color ToolStripGradientEnd => backColor;
	}
}