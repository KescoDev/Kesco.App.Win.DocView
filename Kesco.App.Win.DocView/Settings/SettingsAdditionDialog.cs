using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Kesco.App.Win.DocView.Settings
{
	public partial class SettingsAdditionDialog : Lib.Win.FreeDialog
	{
		public SettingsAdditionDialog()
		{
			InitializeComponent();
		}

		private void SettingsAdditionDiaolg_Load(object sender, EventArgs e)
		{
			checkBoxSeachReload.Checked =  numericUpDownMinutes.Enabled = AppEnvironment.UserSettings.FolderUpdateTime > 0;
			if(numericUpDownMinutes.Enabled)
				numericUpDownMinutes.Value = AppEnvironment.UserSettings.FolderUpdateTime;
			else
				numericUpDownMinutes.Value = 15;
		}

		private void SettingsAdditionDialog_FormClosing(object sender, FormClosingEventArgs e)
		{
			if(this.DialogResult == DialogResult.OK)
			if(checkBoxSeachReload.Checked && (AppEnvironment.UserSettings.FolderUpdateTime != (int)numericUpDownMinutes.Value))
			{
				AppEnvironment.UserSettings.FolderUpdateTime = (int)numericUpDownMinutes.Value;
				AppEnvironment.UserSettings.Save();
			}
			if(!checkBoxSeachReload.Checked && AppEnvironment.UserSettings.FolderUpdateTime > 0)
			{
				AppEnvironment.UserSettings.FolderUpdateTime = 0;
				AppEnvironment.UserSettings.Save();
			}
		}

		private void checkBoxSeachReload_CheckedChanged(object sender, EventArgs e)
		{
			numericUpDownMinutes.Enabled = checkBoxSeachReload.Enabled;
		}

		private void buttonOk_Click(object sender, EventArgs e)
		{
			End(DialogResult.OK);
		}

		private void buttonCancel_Click(object sender, EventArgs e)
		{
			End(DialogResult.Cancel);
		}
	}
}
