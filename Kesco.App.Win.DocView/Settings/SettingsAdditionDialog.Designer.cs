using System.Drawing;
using System.Windows.Forms;

namespace Kesco.App.Win.DocView.Settings
{
	partial class SettingsAdditionDialog
	{
		/// <summary>
		/// Required designer variable.
		/// </summary>
		private System.ComponentModel.IContainer components = null;

		/// <summary>
		/// Clean up any resources being used.
		/// </summary>
		/// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
		protected override void Dispose(bool disposing)
		{
			if(disposing && (components != null))
			{
				components.Dispose();
			}
			base.Dispose(disposing);
		}

		#region Windows Form Designer generated code

		/// <summary>
		/// Required method for Designer support - do not modify
		/// the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(SettingsAdditionDialog));
			this.checkBoxSeachReload = new CheckBox();
			this.numericUpDownMinutes = new System.Windows.Forms.NumericUpDown();
			this.labelM = new System.Windows.Forms.Label();
			this.buttonOk = new System.Windows.Forms.Button();
			this.buttonCancel = new System.Windows.Forms.Button();
			((System.ComponentModel.ISupportInitialize)(this.numericUpDownMinutes)).BeginInit();
			this.SuspendLayout();
			// 
			// checkBoxSeachReload
			// 
			resources.ApplyResources(this.checkBoxSeachReload, "checkBoxSeachReload");
			this.checkBoxSeachReload.Name = "checkBoxSeachReload";
			this.checkBoxSeachReload.UseVisualStyleBackColor = true;
			this.checkBoxSeachReload.CheckedChanged += new System.EventHandler(this.checkBoxSeachReload_CheckedChanged);
			// 
			// numericUpDownMinutes
			// 
			resources.ApplyResources(this.numericUpDownMinutes, "numericUpDownMinutes");
			this.numericUpDownMinutes.Name = "numericUpDownMinutes";
			// 
			// labelM
			// 
			resources.ApplyResources(this.labelM, "labelM");
			this.labelM.Name = "labelM";
			// 
			// buttonOk
			// 
			resources.ApplyResources(this.buttonOk, "buttonOk");
			this.buttonOk.Name = "buttonOk";
			this.buttonOk.Location = new Point(215, 113);
			this.buttonOk.Size = new Size(75, 23);
			this.buttonOk.TabIndex = 3;
			this.buttonOk.Text = "OK";
			this.buttonOk.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			this.buttonOk.UseVisualStyleBackColor = true;
			this.buttonOk.Click += new System.EventHandler(this.buttonOk_Click);
			// 
			// buttonCancel
			// 
			resources.ApplyResources(this.buttonCancel, "buttonCancel");
			this.buttonCancel.DialogResult = System.Windows.Forms.DialogResult.Cancel;
			this.buttonCancel.Name = "buttonCancel";
			this.buttonCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			this.buttonCancel.Location = new Point(buttonOk.Right + 10, 113);
			this.buttonCancel.Size = new Size(75, 23);
			this.buttonCancel.TabIndex = 4;
			this.buttonCancel.UseVisualStyleBackColor = true;
			this.buttonCancel.Click += new System.EventHandler(this.buttonCancel_Click);
			// 
			// SettingsAdditionDialog
			// 
			this.AcceptButton = this.buttonOk;
			resources.ApplyResources(this, "$this");
			this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			this.CancelButton = this.buttonCancel;
			this.Controls.Add(this.buttonCancel);
			this.Controls.Add(this.buttonOk);
			this.Controls.Add(this.labelM);
			this.Controls.Add(this.numericUpDownMinutes);
			this.Controls.Add(this.checkBoxSeachReload);
			this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
			this.MaximizeBox = false;
			this.MinimizeBox = false;
			this.Name = "SettingsAdditionDialog";
			this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.SettingsAdditionDialog_FormClosing);
			this.Load += new System.EventHandler(this.SettingsAdditionDiaolg_Load);
			((System.ComponentModel.ISupportInitialize)(this.numericUpDownMinutes)).EndInit();
			this.ResumeLayout(false);
			this.PerformLayout();

		}

		#endregion

		private System.Windows.Forms.CheckBox checkBoxSeachReload;
		private System.Windows.Forms.NumericUpDown numericUpDownMinutes;
		private System.Windows.Forms.Label labelM;
		private System.Windows.Forms.Button buttonOk;
		private System.Windows.Forms.Button buttonCancel;
	}
}