using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;

using Kesco.App.Win.DocView.FolderTree.FolderNodes.WorkNodes;
using Kesco.Lib.Win;
using Kesco.Lib.Win.Document;
using Kesco.Lib.Win.Document.Components;
using Kesco.Lib.Win.Document.Dialogs;

namespace Kesco.App.Win.DocView.Dialogs
{
	/// <summary>
	/// Диалог сохранения параметров отправки изображений из Архива
	/// </summary>
	public class ImageToSendSaveParametersDialog : FreeDialog
	{
		#region fields
		private readonly IContainer components = new Container();
		private readonly ComponentResourceManager resources = new(typeof(ImageToSendSaveParametersDialog));

		private readonly TableLayoutPanel mainPanel = new();
		private readonly FolderTree.FolderTree tree = new(true);
		private readonly ImageList foldersList;
		private readonly Panel buttonsPanel = new();
		private readonly Button buttonOK = new();
		private readonly Button buttonCancel = new();
		private readonly Button buttonCreateFolder = new();

		private readonly List<ImageToSendSaveParameters> imagesToSendSaveParameters;
		private readonly int[] docIDs;
		private readonly SendType sendType;
		#endregion

		public ImageToSendSaveParametersDialog(NotifyOfImagesToSendSaveParametersEventArgs e, int empID)
		{
			var notFromDBdocs = e.ImagesToSendSaveParameters //документы не из архива, их параметры отправки не могут быть сохранены
				.Where(x => x.ImageID <= 0)
				.Select(y => y.DocName);

			if (notFromDBdocs.Any())
			{
				//вариант с выводом списка несохраняемых документов
				//var messageText =
				//	$"{resources.GetString("The documents below are not from Archive. Their send parameters cannot be save!")}:" +
				//	$"{System.Environment.NewLine}" +
				//	$"{System.Environment.NewLine}" +
				//	$"{notFromDBdocs.Aggregate((res, x) => $"{res}{System.Environment.NewLine}{x}")}";

				var messageText =
					resources.GetString("It is impossible to save the sending parameters for documents which are not from the Archive!");

				var controlText = AppEnvironment.StringResources.GetString("Warning");

				if (MessageBox.Show(messageText, controlText, MessageBoxButtons.OKCancel) == DialogResult.Cancel)
				{
					return;
				}
			}

			this.imagesToSendSaveParameters = e.ImagesToSendSaveParameters.Where(x => x.ImageID > 0).ToList();

			if (!this.imagesToSendSaveParameters.Any())
			{
				return;
			}

			this.sendType = e.SendType;
			var docs = new HashSet<int>();

			foreach (var imgId in imagesToSendSaveParameters.Select(x => x.ImageID))
			{
				docs.Add(AppEnvironment.DocImageData.GetDocID(imgId));
			}

			this.docIDs = docs.ToArray();
			foldersList = new ImageList(this.components);

			InitializeComponent();
			ResizeForm();
			Show();

			Cursor = Cursors.WaitCursor;
			Enabled = false;
			Slave.DoWork("BuildFriendlyDocList", new object[] { docIDs }, OnBuildFriendlyDocListComplete);

			tree.CreateWorkFolderRoot();
			tree.CreateSharedWorkFolderRoot(true);

			var nodes = tree.Nodes
				.Cast<TreeNode>()
				.Where(node => node is WorkFolderNode workFolderNode && workFolderNode.Emp.ID != empID);

			foreach (TreeNode node in nodes)
			{
				node.Remove();
			}

			tree.UpdateWorkFolderStatus();
			tree.ExpandAll();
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

		private void InitializeComponent()
		{
			this.mainPanel.Dock = DockStyle.Fill;
			this.mainPanel.Margin = new(0);
			this.mainPanel.CellBorderStyle = TableLayoutPanelCellBorderStyle.None;
			this.mainPanel.RowStyles.Add(new(SizeType.Percent, 100));
			this.mainPanel.RowStyles.Add(new (SizeType.AutoSize));
			this.mainPanel.Controls.Add(tree, 0, 0);
			this.mainPanel.Controls.Add(buttonsPanel, 0, 1);
			// 
			// tree
			// 
			this.tree.Name = "tree";
			this.tree.Margin = new(4);
			this.tree.Dock = DockStyle.Fill;
			this.tree.ItemHeight = 16;
			this.tree.Indent = 20;
			this.tree.AllowDrop = true;
			this.tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
			this.tree.HideSelection = false;
			this.tree.ImageList = this.foldersList;
			this.tree.ImageIndex = 0;
			this.tree.SelectedImageIndex = 0;
			this.tree.SelectedNode = null;
			this.tree.AfterSelect += SelectNode;
			// 
			// foldersList
			// 
			this.foldersList.ImageStream = (ImageListStreamer)resources.GetObject("foldersList.ImageStream");
			this.foldersList.TransparentColor = System.Drawing.SystemColors.Window;
			this.foldersList.Images.SetKeyName(0, "");
			this.foldersList.Images.SetKeyName(1, "");
			this.foldersList.Images.SetKeyName(2, "");
			this.foldersList.Images.SetKeyName(3, "");
			this.foldersList.Images.SetKeyName(4, "");
			this.foldersList.Images.SetKeyName(5, "");
			this.foldersList.Images.SetKeyName(6, "");
			this.foldersList.Images.SetKeyName(7, "");
			this.foldersList.Images.SetKeyName(8, "");
			this.foldersList.Images.SetKeyName(9, "");
			this.foldersList.Images.SetKeyName(10, "");
			this.foldersList.Images.SetKeyName(11, "");
			//
			// buttonsPanel
			//
			this.buttonsPanel.Name = "buttonsPanel";
			this.buttonsPanel.Dock = DockStyle.Fill;
			this.buttonsPanel.AutoSize = true;
			this.buttonsPanel.Margin = new(0);
			this.buttonsPanel.Controls.Add(buttonCreateFolder);
			this.buttonsPanel.Controls.Add(buttonCancel);
			this.buttonsPanel.Controls.Add(buttonOK);
			// 
			// buttonCancel
			// 
			this.buttonCancel.Name = "buttonCancel";
			resources.ApplyResources(this.buttonCancel, "buttonCancel");
			this.buttonCancel.Location = new(buttonsPanel.Width - buttonCancel.Width, 0);
			this.buttonCancel.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
			this.buttonCancel.FlatStyle = FlatStyle.Popup;
			this.buttonCancel.ImeMode = ImeMode.NoControl;
			this.buttonCancel.AutoSize = true;
			this.buttonCancel.DialogResult = DialogResult.Cancel;
			this.buttonCancel.Click += DoCancel;
			// 
			// buttonOK
			// 
			this.buttonOK.Name = "buttonOK";
			this.buttonOK.Text = "OK";
			this.buttonOK.Location = new System.Drawing.Point(buttonCancel.Location.X - buttonOK.Width, 0);
			this.buttonOK.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
			this.buttonOK.FlatStyle = FlatStyle.Popup;
			this.buttonOK.ImeMode = ImeMode.NoControl;
			this.buttonOK.AutoSize = true;
			this.buttonOK.Click += AddDocsToFolder;
			// 
			// buttonCreateFolder
			// 
			this.buttonCreateFolder.Name = "buttonCreateFolder";
			resources.ApplyResources(this.buttonCreateFolder, "buttonCreateFolder");
			this.buttonCreateFolder.Location = new(buttonOK.Location.X - buttonOK.Width, 0);
			this.buttonCreateFolder.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
			this.buttonCreateFolder.Enabled = false;
			this.buttonCreateFolder.FlatStyle = FlatStyle.Popup;
			this.buttonCreateFolder.AutoSize = true;
			this.buttonCreateFolder.UseVisualStyleBackColor = true;
			this.buttonCreateFolder.Click += CreateFolder;
			// 
			// FolderSelectDialog
			// 
			this.AcceptButton = this.buttonOK;
			resources.ApplyResources(this, "$this");
			this.Margin = new(0);
			this.CancelButton = this.buttonCancel;
			this.Controls.Add(mainPanel);
			this.FormBorderStyle = FormBorderStyle.FixedDialog;
			this.StartPosition = FormStartPosition.CenterScreen;
			this.MaximizeBox = false;
			this.MinimizeBox = false;
			this.Name = "FolderSelectDialog";
		}

		//подгонка под размер заголовка
		private void ResizeForm()
		{
			var g = this.CreateGraphics();
			var renderer = new VisualStyleRenderer(VisualStyleElement.Window.CloseButton.Normal);
			var closeButtonSize = renderer.GetPartSize(g, ThemeSizeType.True).Width;
			var borderWidth = renderer.GetPartSize(g, ThemeSizeType.True).Width * 2;
			this.Width = TextRenderer.MeasureText(this.Text, SystemFonts.CaptionFont).Width + closeButtonSize + borderWidth;
		}

		private void OnBuildFriendlyDocListComplete(object sender, RunWorkerCompletedEventArgs e)
		{
			Enabled = true;
			Cursor = Cursors.Default;
		}

		private void AddDocsToFolder(object sender, EventArgs e)
		{
			if (tree.SelectedNode is WorkNode node)
			{
				Enabled = false;

				var folderDocIDs = AppEnvironment.WorkDocData.GetAllDocsFromFolderAsSet(node.ID, node.Emp.ID);
				var extraFolderDocIDs = folderDocIDs.Except(docIDs).ToArray();

				if (extraFolderDocIDs.Length > 0)
				{
					var text = resources.GetString("Remove extra documents?");
					var caption = resources.GetString("There are extra documents in the folder");
					var res = MessageBox.Show(text, caption, MessageBoxButtons.YesNoCancel);

					if (!(res == DialogResult.Yes || res == DialogResult.No))
					{
						End(DialogResult.Cancel);
					}
					else if (res == DialogResult.Yes)
					{
						AppEnvironment.WorkDocData.RemoveDocFromWorkFolder(extraFolderDocIDs, node.ID, node.Emp.ID);
					}
				}

				SaveSendParametersForFolderAndEmployee(node.ID, node.Emp.ID, imagesToSendSaveParameters);
				AppEnvironment.WorkDocData.AddDocToWorkFolder(docIDs, node.ID, node.Emp.ID);
				End(DialogResult.OK);
			}
		}

		private void SelectNode(object sender, TreeViewEventArgs e)
		{
			bool okEnabled = false;
			bool createEnabled = false;

			if (tree.SelectedNode is FolderTree.FolderNodes.Node node && node.IsWork())
			{
				createEnabled = true;
				okEnabled = node.ID > 0;
			}

			buttonOK.Enabled = okEnabled;
			buttonCreateFolder.Enabled = createEnabled;
		}

		private void DoCancel(object sender, EventArgs e) => End(DialogResult.Cancel);

		private void SaveSendParametersForFolderAndEmployee(int folderId, int employeeId, List<ImageToSendSaveParameters> itsps)
		{
			foreach (var itsp in itsps)
			{
				AppEnvironment.DocImageToSendDALC.DocImageToSendInsertORUpdate(
					itsp.ImageID, folderId, employeeId, (int)sendType, (int)itsp.PagesType, itsp.PagesAsString,
					(int)itsp.FormatType, (int)itsp.ColorType, (int)itsp.NotesType, itsp.BurnStamps == Lib.Win.DocumentImageEditor.Models.ExtraObjectsSaveType.Burn, itsp.FileName);
			}
		}

		private void CreateFolder(object sender, EventArgs e)
		{
			if (tree.SelectedNode is WorkFolderNode node)
			{
				try
				{
					using var dialog = new EnterStringDialog(
						AppEnvironment.StringResources.GetString("FolderName"),
						AppEnvironment.StringResources.GetString("FolderNameInput"),
						AppEnvironment.StringResources.GetString("NewFolder"));

					if (dialog.ShowDialog(this) == DialogResult.OK)
					{
						var newNode = WorkFolderNode.CreateNewFolder(node, dialog.Input);
						tree.Nodes.Add(newNode);
						newNode.RemoveBold();
						newNode.EnsureVisible();
						tree.SelectedNode = newNode;
					}
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
			}

			tree.UpdateWorkFolderStatus();
		}
	}
}