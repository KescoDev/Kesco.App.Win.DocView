using System;
using Kesco.Lib.Win;

namespace Kesco.App.Win.DocView.Settings
{
    public partial class SettingsLinkShowDialog : FreeDialog
    {
        public SettingsLinkShowDialog()
        {
            InitializeComponent();
        }

        private void SettingsLinkShowDialog_Load(object sender, EventArgs e)
        {
            comboBoxType.SelectedIndex = Lib.Win.Document.DocumentEnvironment.Settings.LoadIntOption("LinkMode", 1);
            comboBoxDocs.SelectedIndex = Lib.Win.Document.DocumentEnvironment.Settings.LoadIntOption("LinkSort", 2);
            textBoxCount.Text = Lib.Win.Document.DocumentEnvironment.Settings.LoadIntOption("OldLinkCount", 15).ToString();
        }

        private void buttonOK_Click(object sender, EventArgs e)
        {
            int count = 0;
            Lib.Win.Document.DocumentEnvironment.Settings.Option("LinkMode").Value = comboBoxType.SelectedIndex;
            Lib.Win.Document.DocumentEnvironment.Settings.Option("LinkSort").Value = comboBoxDocs.SelectedIndex;
            if (int.TryParse(textBoxCount.Text.Trim(), out count) && count > -1)
                Lib.Win.Document.DocumentEnvironment.Settings.Option("OldLinkCount").Value = count;
            Lib.Win.Document.DocumentEnvironment.Settings.Save();
            Close();
        }
    }
}