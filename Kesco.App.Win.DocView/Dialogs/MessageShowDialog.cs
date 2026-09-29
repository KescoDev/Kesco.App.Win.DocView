using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

using Kesco.App.Win.DocView.Grids;
using Kesco.Lib.Win.Document;
using Kesco.Lib.Win.Options;

namespace Kesco.App.Win.DocView.Dialogs
{
	public class MessageShowDialog : DropDownForm
	{
		#region wndproc

		protected override void WndProc(ref Message m)
		{
			if (m.Msg == (int)Lib.Win.Document.Win32.Msgs.WM_SIZING)
				WmSizing(ref m);
			else
			{
				if (m.Msg == (int)Lib.Win.Document.Win32.Msgs.WM_EXITSIZEMOVE)
					MessageShowDialog_SizeChanged();
				base.WndProc(ref m);
			}
		}

		private void WmSizing(ref Message m)
		{
			var r = (Lib.Win.Document.Win32.User32.RECT)Marshal.PtrToStructure(m.LParam, typeof(Lib.Win.Document.Win32.User32.RECT));

			switch ((Lib.Win.Document.Win32.User32.WMSZ)m.WParam)
			{
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_LEFT:
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_RIGHT:
					break;
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_TOP:
					r.top = Top;
					m.Result = new IntPtr(-1);
					break;
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_BOTTOM:
					r.bottom = Bottom;
					m.Result = new IntPtr(-1);
					break;
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_TOPLEFT:
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_TOPRIGHT:
					r.top = Top;
					break;
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_BOTTOMLEFT:
				case Lib.Win.Document.Win32.User32.WMSZ.WMSZ_BOTTOMRIGHT:
					r.bottom = Bottom;
					break;
			}
			Marshal.StructureToPtr(r, m.LParam, true);

			base.WndProc(ref m);
		}

		#endregion

		private Folder optionFolder;
		private InfoGrid infoGrid;
		private IContainer components;

		public MessageShowDialog(int docID, Rectangle rect)
		    : base(rect)
		{
			InitializeComponent();

			infoGrid.Init(AppEnvironment.Layout);

			optionFolder = AppEnvironment.Layout.Folders.Add(Name);
			Width = optionFolder.LoadIntOption("Width", Width);
			Height = 32;
			infoGrid.LoadInfo(docID);
			infoGrid.DataBindingComplete += new DataGridViewBindingCompleteEventHandler(infoGrid_DataBindingComplete);
			MessageShowDialog_SizeChanged();
			DropDown();
		}

		void infoGrid_DataBindingComplete(object sender, DataGridViewBindingCompleteEventArgs e)
		{
			MessageShowDialog_SizeChanged();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				if (components != null)
				{
					components.Dispose();
				}
			}
			base.Dispose(disposing);
		}

		#region Designer generated code

		/// <summary>
		///   Required method for Designer support - do not modify the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			this.infoGrid = new Kesco.App.Win.DocView.Grids.InfoGrid();
			((System.ComponentModel.ISupportInitialize)(this.infoGrid)).BeginInit();
			this.SuspendLayout();
			// 
			// infoGrid
			// 
			this.infoGrid.AllowUserToAddRows = false;
			this.infoGrid.AllowUserToDeleteRows = false;
			this.infoGrid.AllowUserToResizeRows = false;
			this.infoGrid.BackgroundColor = System.Drawing.SystemColors.Window;
			this.infoGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.None;
			this.infoGrid.ColumnHeadersBorderStyle = System.Windows.Forms.DataGridViewHeaderBorderStyle.None;
			dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			dataGridViewCellStyle1.BackColor = System.Drawing.SystemColors.Control;
			dataGridViewCellStyle1.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
			dataGridViewCellStyle1.ForeColor = System.Drawing.SystemColors.WindowText;
			dataGridViewCellStyle1.SelectionBackColor = System.Drawing.SystemColors.Highlight;
			dataGridViewCellStyle1.SelectionForeColor = System.Drawing.SystemColors.HighlightText;
			dataGridViewCellStyle1.WrapMode = System.Windows.Forms.DataGridViewTriState.False;
			this.infoGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.infoGrid.ColumnHeadersHeight = 29;
			this.infoGrid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			dataGridViewCellStyle2.BackColor = System.Drawing.SystemColors.Window;
			dataGridViewCellStyle2.Font = new System.Drawing.Font("Microsoft Sans Serif", 7.8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
			dataGridViewCellStyle2.ForeColor = System.Drawing.SystemColors.ControlText;
			dataGridViewCellStyle2.SelectionBackColor = System.Drawing.SystemColors.Highlight;
			dataGridViewCellStyle2.SelectionForeColor = System.Drawing.SystemColors.Window;
			dataGridViewCellStyle2.WrapMode = System.Windows.Forms.DataGridViewTriState.True;
			this.infoGrid.DefaultCellStyle = dataGridViewCellStyle2;
			this.infoGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.infoGrid.EditMode = System.Windows.Forms.DataGridViewEditMode.EditProgrammatically;
			this.infoGrid.GridColor = System.Drawing.SystemColors.Window;
			this.infoGrid.ImageTime = new System.DateTime(((long)(0)));
			this.infoGrid.Location = new System.Drawing.Point(0, 0);
			this.infoGrid.MainForm = null;
			this.infoGrid.Name = "infoGrid";
			this.infoGrid.ReadOnly = true;
			this.infoGrid.RowHeadersVisible = false;
			this.infoGrid.RowHeadersWidth = 51;
			this.infoGrid.RowHeadersWidthSizeMode = System.Windows.Forms.DataGridViewRowHeadersWidthSizeMode.DisableResizing;
			dataGridViewCellStyle3.WrapMode = System.Windows.Forms.DataGridViewTriState.True;
			this.infoGrid.RowsDefaultCellStyle = dataGridViewCellStyle3;
			this.infoGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.CellSelect;
			this.infoGrid.ShowCellErrors = false;
			this.infoGrid.ShowCellToolTips = false;
			this.infoGrid.ShowEditingIcon = false;
			this.infoGrid.ShowRowErrors = false;
			this.infoGrid.Size = new System.Drawing.Size(292, 266);
			this.infoGrid.Style = null;
			this.infoGrid.TabIndex = 5;
			this.infoGrid.TabStop = false;
			// 
			// MessageShowDialog
			// 
			this.AutoScaleBaseSize = new System.Drawing.Size(6, 15);
			this.ClientSize = new System.Drawing.Size(292, 266);
			this.Controls.Add(this.infoGrid);
			this.Name = "MessageShowDialog";
			this.Closed += new System.EventHandler(this.MessageShowDialog_Closed);
			((System.ComponentModel.ISupportInitialize)(this.infoGrid)).EndInit();
			this.ResumeLayout(false);
		}

		#endregion

		private void MessageShowDialog_SizeChanged()
		{
			if (infoGrid.Rows.Count == 0)
				return;

			int totalHeight = 16 + infoGrid.Rows.Cast<DataGridViewRow>().Sum(row => row.Height);
			var screenRect = Screen.FromControl(this).WorkingArea;
			Height = totalHeight > screenRect.Bottom - Top
				     ? screenRect.Bottom - Top
				     : totalHeight;

			infoGrid.Invalidate();
			Console.WriteLine("{0}: Message resize", DateTime.Now.ToString("HH:mm:ss fff"));
		}

		private void MessageShowDialog_Closed(object sender, EventArgs e)
		{
			optionFolder.Option("Width").Value = Width;
			optionFolder.Save();
		}
	}
}