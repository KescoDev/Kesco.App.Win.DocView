using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

using Kesco.App.Win.DocView.Grids.Styles;
using Kesco.Lib.Win.Data.DALC.Documents;
using Kesco.Lib.Win.Document;
using Kesco.Lib.Win.Document.Components;
using Kesco.Lib.Win.Document.Controls;
using Kesco.Lib.Win.DocumentImageEditor;
using Kesco.Lib.Win.DocumentImageEditor.Models;
using Kesco.Lib.Win.DocumentImageEditor.Undo;
using Kesco.Lib.Win.Options;
using Kesco.App.Win.DocView.Extensions;

namespace Kesco.App.Win.DocView.Dialogs
{
	/// <summary>
	/// Даилога добавления нового изображения к документу
	/// </summary>
	public class NewImageAddDialog : Lib.Win.FreeDialog
	{
		private readonly DocumentModel documentModelToUpdate;
		private ImageModel imageModelInserting;

		private readonly IContainer components = new Container();
		private readonly ComponentResourceManager resources = new ComponentResourceManager(typeof(NewImageAddDialog));
		private readonly DataGridViewCellStyle dataGridViewCellStyle1 = new DataGridViewCellStyle();
		private readonly DataGridViewCellStyle dataGridViewCellStyle2 = new DataGridViewCellStyle();
		private readonly Panel panelBottom = new Panel();
		private readonly Panel panelTree = new Panel();
		private readonly DocControlImageEditor editor = 
			new DocControlImageEditor(ImageEditorControlSettings.All
				^ ImageEditorControlSettings.CanAddExtraFiles
				^ ImageEditorControlSettings.CanChangeFileName
				^ ImageEditorControlSettings.CanSetStamps
				^ ImageEditorControlSettings.ShowSaveStamps, 
				0
				);
		private readonly FolderTree.FolderTree tree = new FolderTree.FolderTree();
		private readonly Grids.DocGrid docGrid = new Grids.DocGrid();
		private readonly Button buttonSave = new Button();
		private readonly Button buttonCancel = new Button();
		private readonly Splitter splitterVertical = new Splitter();
		private readonly Splitter splitterHorizontal = new Splitter();
		private readonly CheckBox chbImageMain = new CheckBox();
		private readonly Button buttonAdd = new Button();
		private ImageList foldersList;

		private readonly System.Timers.Timer timerLoadDocumentModel = new System.Timers.Timer(200);
		private Folder subLayout;

		public bool IsImageMain => chbImageMain.Checked;
		public int DocumentID => documentModelToUpdate is null ? 0 : documentModelToUpdate.DocumentID;
		public SendRight SendRight => documentModelToUpdate is null || documentModelToUpdate.SendRight is null ? SendRight.CanNone : (SendRight)documentModelToUpdate.SendRight;
		public ImageFileFormat ImageFileFormatCurrent => imageModelInserting is null ? ImageFileFormat.Unknown : imageModelInserting.ImageFileFormatChosen;
		public bool IsPdf => ImageFileFormatCurrent == ImageFileFormat.Pdf;
		public int PagesCount => editor.PageCount;

		public NewImageAddDialog(DocumentModel documentModelToUpdate)
		{
			if (documentModelToUpdate is not null && documentModelToUpdate.IsDBDocument)
			{
				this.documentModelToUpdate = documentModelToUpdate;
				InitializeComponent();
				LoadReg();
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (docGrid != null)
			{
				docGrid.Style = null;
				docGrid.Dispose();
			}

			OuterScanerStyle.Clear();

			if (disposing)
			{
				components?.Dispose();
			}

			base.Dispose(disposing);
		}

		#region starting
		private void InitializeComponent()
		{
			this.timerLoadDocumentModel.AutoReset = false;
			this.timerLoadDocumentModel.Elapsed += LoadDocumentModel;
			this.timerLoadDocumentModel.Enabled = true;

			this.foldersList = new ImageList(this.components);
			this.panelBottom.SuspendLayout();
			this.panelTree.SuspendLayout();
			((ISupportInitialize)this.docGrid).BeginInit();
			//this.panelEditor.SuspendLayout();
			//this.groupBoxPages.SuspendLayout();
			//this.minPageBox.BeginInit();
			//this.maxPageBox.BeginInit();
			this.SuspendLayout();
			// 
			// panelBottom
			// 
			resources.ApplyResources(this.panelBottom, "panelBottom");
			this.panelBottom.Name = "panelBottom";
			this.panelBottom.Dock = DockStyle.Bottom;
			this.panelBottom.Location = new Point(0, 272);
			this.panelBottom.Size = new Size(584, 40);
			this.panelBottom.TabIndex = 3;
			this.panelBottom.Controls.Add(this.buttonAdd);
			this.panelBottom.Controls.Add(this.chbImageMain);
			this.panelBottom.Controls.Add(this.buttonCancel);
			this.panelBottom.Controls.Add(this.buttonSave);
			// 
			// buttonAdd
			// 
			resources.ApplyResources(this.buttonAdd, "buttonAdd");
			this.buttonAdd.Name = "buttonAdd";
			this.buttonAdd.UseVisualStyleBackColor = true;
			this.buttonAdd.Enabled = false;
			this.buttonAdd.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			this.buttonAdd.Location = new Point(270, 9);
			this.buttonAdd.Size = new Size(149, 23);
			this.buttonAdd.TabIndex = 5;
			this.buttonAdd.Click += ButtonAdd_Click;
			// 
			// chbImageMain
			// 
			resources.ApplyResources(this.chbImageMain, "chbImageMain");
			this.chbImageMain.Name = "chbImageMain";
			this.chbImageMain.ImeMode = ImeMode.NoControl;
			this.chbImageMain.Location = new Point(16, 8);
			this.chbImageMain.Size = new Size(128, 24);
			this.chbImageMain.TabIndex = 4;
			this.chbImageMain.Checked = true;
			this.chbImageMain.CheckState = CheckState.Checked;
			// 
			// buttonCancel
			// 
			resources.ApplyResources(this.buttonCancel, "buttonCancel");
			this.buttonCancel.DialogResult = DialogResult.Cancel;
			this.buttonCancel.Name = "buttonCancel";
			this.buttonCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			this.buttonCancel.FlatStyle = FlatStyle.System;
			this.buttonCancel.ImageIndex = 0;
			this.buttonCancel.Location = new Point(506, 8);
			this.buttonCancel.Size = new Size(75, 24);
			this.buttonCancel.TabIndex = 3;
			this.buttonCancel.Click += ButtonCancel_Click;
			// 
			// buttonSave
			// 
			resources.ApplyResources(this.buttonSave, "buttonSave");
			this.buttonSave.Name = "buttonSave";
			this.buttonSave.Enabled = false;
			this.buttonSave.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			this.buttonSave.FlatStyle = FlatStyle.System;
			this.buttonSave.ImageIndex = 2;
			this.buttonSave.Location = new Point(425, 8);
			this.buttonSave.Size = new Size(75, 24);
			this.buttonSave.TabIndex = 0;
			this.buttonSave.Click += ButtonSave_Click;
			// 
			// panelTree
			// 
			this.panelTree.Name = "panelTree";
			this.panelTree.Dock = DockStyle.Left | DockStyle.Top;
			this.panelTree.Location = new Point();
			this.panelTree.Size = new Size(200, 272);
			this.panelTree.TabIndex = 1;
			this.panelTree.Controls.Add(this.docGrid);
			this.panelTree.Controls.Add(this.splitterHorizontal);
			this.panelTree.Controls.Add(this.tree);
			// 
			// docGrid
			// 
			this.dataGridViewCellStyle1.Alignment = DataGridViewContentAlignment.MiddleLeft;
			this.dataGridViewCellStyle1.BackColor = SystemColors.Control;
			this.dataGridViewCellStyle1.Font = new Font("Microsoft Sans Serif", 8.25F, FontStyle.Regular, GraphicsUnit.Point, 204);
			this.dataGridViewCellStyle1.ForeColor = SystemColors.ControlText;
			this.dataGridViewCellStyle1.SelectionBackColor = SystemColors.Highlight;
			this.dataGridViewCellStyle1.SelectionForeColor = SystemColors.HighlightText;
			this.dataGridViewCellStyle1.WrapMode = DataGridViewTriState.False;

			this.dataGridViewCellStyle2.Alignment = DataGridViewContentAlignment.MiddleLeft;
			this.dataGridViewCellStyle2.BackColor = SystemColors.Window;
			this.dataGridViewCellStyle2.Font = new Font("Microsoft Sans Serif", 8.25F, FontStyle.Regular, GraphicsUnit.Point, 204);
			this.dataGridViewCellStyle2.ForeColor = SystemColors.ControlText;
			this.dataGridViewCellStyle2.SelectionBackColor = SystemColors.Highlight;
			this.dataGridViewCellStyle2.SelectionForeColor = Color.White;
			this.dataGridViewCellStyle2.WrapMode = DataGridViewTriState.False;

			this.docGrid.AllowUserToAddRows = false;
			this.docGrid.AllowUserToDeleteRows = false;
			this.docGrid.AllowUserToResizeRows = false;
			this.docGrid.BackgroundColor = SystemColors.Window;
			this.docGrid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
			this.docGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.docGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
			this.docGrid.DefaultCellStyle = dataGridViewCellStyle2;
			this.docGrid.EditMode = DataGridViewEditMode.EditProgrammatically;
			this.docGrid.ImageTime = new DateTime(((long)(0)));
			this.docGrid.MainForm = null;
			this.docGrid.Name = "docGrid";
			this.docGrid.ReadOnly = true;
			this.docGrid.RowHeadersVisible = false;
			this.docGrid.RowHeadersWidth = 16;
			this.docGrid.RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing;
			this.docGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
			this.docGrid.ShowCellErrors = false;
			this.docGrid.ShowEditingIcon = false;
			this.docGrid.ShowRowErrors = false;
			this.docGrid.Dock = DockStyle.Fill;
			this.docGrid.Location = new Point(0, 99);
			this.docGrid.Size = new Size(200, 173);
			this.docGrid.TabIndex = 1;
			this.docGrid.Init(AppEnvironment.Layout);
			this.docGrid.Style = Style.CreateOuterScanerStyle(docGrid);
			this.docGrid.SelectionChanged += DocGrid_CurrentCellChanged;
			// 
			// splitterHorizontal
			// 
			this.splitterHorizontal.Name = "splitterHorizontal";
			this.splitterHorizontal.TabStop = false;
			this.splitterHorizontal.Dock = DockStyle.Top;
			this.splitterHorizontal.ImeMode = ImeMode.NoControl;
			this.splitterHorizontal.Location = new Point(0, 96);
			this.splitterHorizontal.Size = new Size(200, 3);
			this.splitterHorizontal.TabIndex = 2;
			// 
			// tree
			// 
			this.tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
			this.tree.ImageList = this.foldersList;
			this.tree.Indent = 19;
			this.tree.ItemHeight = 16;
			this.tree.Name = "tree";
			this.tree.SelectedNode = null;
			this.tree.SelectedImageIndex = 0;
			this.tree.Dock = DockStyle.Top;
			this.tree.ImageIndex = 0;
			this.tree.Location = new Point();
			this.tree.Size = new Size(200, 96);
			this.tree.TabIndex = 0;
			this.tree.AfterSelect += Tree_AfterSelect;
			// 
			// foldersList
			// 
			this.foldersList.ImageStream = (ImageListStreamer)resources.GetObject("foldersList.ImageStream");
			this.foldersList.TransparentColor = SystemColors.Window;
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
			// editor
			//
			this.editor.Dock = DockStyle.Fill;
			this.editor.TabIndex = 2;
			this.editor.FileOperationStarted += EditorFileOperationStarted;
			this.editor.FileOperationFinished += EditorFileOperationFinished;
			// 
			// splitterVert
			// 
			resources.ApplyResources(this.splitterVertical, "splitterVert");
			this.splitterVertical.Name = "splitterVert";
			this.splitterVertical.TabStop = false;
			this.splitterVertical.Location = new Point(200, 0);
			this.splitterVertical.Size = new Size(3, 272);
			this.splitterVertical.TabIndex = 0;
			// 
			// NewImageAddDialog
			// 
			resources.ApplyResources(this, "$this");
			this.Name = "NewImageAddDialog";
			this.AcceptButton = this.buttonSave;
			this.CancelButton = this.buttonCancel;
			this.ClientSize = new Size(584, 312);
			this.AutoScaleBaseSize = new Size(5, 13);
			this.subLayout = AppEnvironment.Layout.Folders.Add(Name);
			this.Text = AppEnvironment.StringResources.GetString("SelectImage");
			this.StartPosition = FormStartPosition.CenterScreen;
			this.Controls.Add(this.splitterVertical);
			//this.Controls.Add(this.panelEditor);
			this.Controls.Add(this.editor);
			this.Controls.Add(this.panelTree);
			this.Controls.Add(this.panelBottom);
			this.Load += NewImageAddDialog_Load;
			this.Closed += SaveOptionsAddImageAndCloseDialog;
			this.panelBottom.ResumeLayout(false);
			this.panelTree.ResumeLayout(false);
			((ISupportInitialize)(this.docGrid)).EndInit();
			//this.panelEditor.ResumeLayout(false);
			//this.groupBoxPages.ResumeLayout(false);
			//this.minPageBox.EndInit();
			//this.maxPageBox.EndInit();
			this.ResumeLayout(false);
		}

		private void NewImageAddDialog_Load(object sender, EventArgs e)
		{
			tree.CreateScanerRoot();

			string path = subLayout.LoadStringOption("SelectedNode", "");

			if (!string.IsNullOrEmpty(path))
			{
				tree.SelectScanerFolder(path, tree.ScanerNode, null);
			}
		}

		private void LoadReg()
		{
			Width = subLayout.LoadIntOption("Width", Width);
			Height = subLayout.LoadIntOption("Heigth", Height);
			splitterHorizontal.SplitPosition = subLayout.LoadIntOption("SplitterHorizont", splitterHorizontal.SplitPosition);
			splitterVertical.SplitPosition = subLayout.LoadIntOption("SplitterVertical", splitterVertical.SplitPosition);

			if (Convert.ToBoolean(subLayout.LoadStringOption("Maximized", "False")))
			{
				WindowState = FormWindowState.Maximized;
			}

			int spltx = subLayout.LoadIntOption("SplitterX", editor.SplitterPlace);

			if (spltx < 32)
			{
				spltx = 32;
			}

			editor.SplitterPlace = spltx;
		}

		private void Tree_AfterSelect(object sender, TreeViewEventArgs e)
		{
			buttonAdd.Enabled = buttonSave.Enabled = false;

			if (e.Node is FolderTree.FolderNodes.Node node)
			{
				Cursor = Cursors.WaitCursor;
				node.LoadDocs(docGrid, true, 0);
				Cursor = Cursors.Default;
			}
		}
		#endregion

		#region load image
		private void DocGrid_CurrentCellChanged(object sender, EventArgs e)
		{
			buttonSave.Enabled = false;
			buttonAdd.Enabled = false;
			timerLoadDocumentModel.Stop();
			timerLoadDocumentModel.Start();
		}

		private void LoadDocumentModel(object _, EventArgs __)
		{
			timerLoadDocumentModel.Stop();

			if (this.InvokeRequired)
			{
				Invoke(() => LoadDocumentModel(_, __));
				return;
			}

			docGrid.SendRightsHolder.ResetFilesSendRights(false);
			var sr = docGrid.SendRightsHolder.FilesSendRight;
			var dsc = docGrid.MakeFileDocumentsCollection(AppEnvironment.ScanReader.FullNameField, DocumentSource.ScanFolder, sr);

			if (dsc is null || dsc.Documents.Count != 1)
			{
				return;
			}

			var dm = dsc.Documents[0];

			if (dm is null || !dm.IsFile || !File.Exists(dm.FileNameCurrent))
			{
				editor.LoadEmptyAsync();
				return;
			}

			editor.LoadImageModelUsingCacheAsync(dm, null);
		}

		private void EditorFileOperationStarted(object _, EventArgs __)
		{
			imageModelInserting = editor.ImageModelCurrent;

			if (imageModelInserting is not null)
			{
				imageModelInserting.ChosenPagesChanged -= RefreshUI;
			}
		}

		private void EditorFileOperationFinished(object _, EventArgs __)
		{
			imageModelInserting = editor.ImageModelCurrent;

			if (imageModelInserting is not null)
			{
				imageModelInserting.ChosenPagesChanged += RefreshUI;
			}

			RefreshUI(_, __);
		}
		#endregion

		#region finishing
		private void CreateNewDocumentImage()
		{
			DateTime creationTime = DateTime.Now;

			if (imageModelInserting.ImageFileFormatChosen != ImageFileFormat.Pdf)//только pdf или tiff
			{
				imageModelInserting.ImageFileFormatChosen = imageModelInserting.ImageFileFormatChosen = ImageFileFormat.Tiff;
			}

			var extension = DocumentEnvironment.DocImageData.GetStandardExtensionName(imageModelInserting.ImageFileFormatChosen);

			//сохраняем модель
			var newFileName = DocumentEnvironment.GenerateFullTempFileName(extension);
			imageModelInserting.SaveFile(newFileName, false, null, new TiffAnnotationView());

			if (DocumentEnvironment.MoveFile(newFileName, ref creationTime, out string fName, out ServerInfo server))
			{
				int imgID = 0;
				int docId = DocumentID;
				var res = AppEnvironment.DocImageData.DocImageInsert(server.ID, fName, 
					ref imgID, ref docId, 0, "", DateTime.MinValue, "", "",
					false, creationTime, 0, IsImageMain, extension, PagesCount);

				//удаляем выбранные страницы из файла-источника
				if (res)// возможно, стоит добавить опцию удалять или не удалять выбранные страницы
				{
					DocumentEnvironment.ExtractChosenPagesAndSaveOrDelete(imageModelInserting);
				}
			}
		}

		private void UpdateExistingDocumentImage()
		{
			Lib.Win.Document.Select.SelectImageDialog cdialog = new Lib.Win.Document.Select.SelectImageDialog(documentModelToUpdate, imageModelInserting);
			cdialog.Show();
		}

		private void ImageAdding()
		{
			if (
				DocumentID <= 0 || 
				DialogResult == DialogResult.Cancel || 
				imageModelInserting is null ||
				imageModelInserting.IsDisposing ||
				imageModelInserting.FileError && imageModelInserting.SourceType != SourceType.BytesSource || 
				imageModelInserting.ImageFailed || 
				!imageModelInserting.PagesChosen.Any())
			{
				return;
			}

			try
			{
				switch (DialogResult)
				{
					case DialogResult.OK://добавляем новое изображение к документу
						new System.Threading.Tasks.Task(CreateNewDocumentImage).Start();
						break;
					case DialogResult.Yes://обновляем существующее изображение
						UpdateExistingDocumentImage();
						break;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SaveOptionsAddImageAndCloseDialog(object _, EventArgs __)
		{
			if (subLayout is not null)
			{
				subLayout.Option("Width").Value = Width;
				subLayout.Option("Heigth").Value = Height;
				subLayout.Option("Maximized").Value = (WindowState == FormWindowState.Maximized).ToString();
				subLayout.Option("SplitterX").Value = editor.SplitterPlace;
				subLayout.Option("SplitterHorizont").Value = splitterHorizontal.SplitPosition;
				subLayout.Option("SplitterVertical").Value = splitterVertical.SplitPosition;
				subLayout.Option("SelectedNode").Value = ((FolderTree.FolderNodes.PathNodes.ScanerNode)tree.SelectedNode).Path;
				subLayout.Save();

				// Сохраняю стиль сетки списка изображений
				docGrid.Style?.Save();

				ImageAdding();
			}
		}
		#endregion

		#region UI
		private void RefreshUI(object _, EventArgs __)
		{
			if (InvokeRequired)
			{
				Invoke(() => RefreshUI(_, __));
				return;
			}

			buttonSave.Enabled = true;
			buttonAdd.Enabled = true;

			// Заявка №27393
			// FIX System.ArgumentOutOfRangeException
			// Добавлена проверка значения
			var pageCount = editor.PageCount < 1 ? 1 : editor.PageCount;
		}

		private void ButtonSave_Click(object _, EventArgs __) =>  End(DialogResult.OK);

		private void ButtonCancel_Click(object _, EventArgs __) => End(DialogResult.Cancel);

		private void ButtonAdd_Click(object _, EventArgs __) => End(DialogResult.Yes);
		#endregion
	}
}