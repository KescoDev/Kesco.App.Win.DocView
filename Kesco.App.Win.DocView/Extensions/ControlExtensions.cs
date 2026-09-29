using System;
using System.Windows.Forms;

namespace Kesco.App.Win.DocView.Extensions
{
	public static class ControlExtensions
	{
		public static void SafeThreadInvoke(this Control control, Action action)
		{
			if (control is null || control.Disposing || control.IsDisposed)
			{
				return;
			}
			else
			{
				if (control.InvokeRequired)
				{
					control.Invoke(action);
				}
				else
				{
					action();
				}
			}
		}

		public static double GetRealRelativeValue(this ScrollBar scrollBar)
		{
			var res =
				(scrollBar.Value - scrollBar.Minimum) /
				(double)(scrollBar.Maximum - scrollBar.LargeChange - scrollBar.Minimum);
			res = res < 0 ? 0 : res > 1 ? 1 : res;
			
			return res;
		}

		public static void SetRealRelativeValue(this ScrollBar scrollBar, double value)
		{
			if (value > 1 || value < 0)
			{
				throw new ArgumentOutOfRangeException("the value must be >=0 and <= 1");
			}

			var res = scrollBar.Minimum + (int)(value * (scrollBar.Maximum - scrollBar.LargeChange - scrollBar.Minimum));
			res = res > scrollBar.Maximum ? scrollBar.Maximum : res < scrollBar.Minimum ? scrollBar.Minimum : res;

			scrollBar.Value = res;
		}
	}
}
