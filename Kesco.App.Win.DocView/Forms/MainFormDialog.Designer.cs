using Kesco.App.Win.DocView.Extensions;
using Kesco.App.Win.DocView.Grids;
using Kesco.App.Win.DocView.Misc;
using Kesco.Lib.Win.Data.DALC.Documents;
using Kesco.Lib.Win.Document;
using Kesco.Lib.Win.Document.Controls;
using Kesco.Lib.Win.Document.DragDropper;
using Kesco.Lib.Win.DocumentImageEditor.Models;
using Kesco.Lib.Win.Options;

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Kesco.App.Win.DocView.Forms
{
	partial class MainFormDialog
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
			try
			{
				Lib.Win.Document.DocumentEnvironment.UIThreadSynchronizationContext = null;
				if (Lib.Win.HookClass.hHook != 0)
					while (!Lib.Win.HookClass.UnhookWindowsHookEx(Lib.Win.HookClass.hHook))
					{
					}
				if (docChangedReceiver != null)
				{
					docChangedReceiver.Exit();
					docChangedReceiver.Received -= receiver_Received;
					docChangedReceiver = null;
				}
				if (AppEnvironment.CmdManager != null)
				{
					AppEnvironment.CmdManager.Commands.Clear();
					AppEnvironment.CmdManager.Dispose();
				}
				if (mlmDialog != null)
				{
					mlmDialog.FormClosed -= mlmDialog_FormClosed;
					mlmDialog.Dispose();
					mlmDialog = null;
				}
				if (Disposing || IsDisposed)
				{
					if (components != null)
					{
						components.Dispose();
					}
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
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
			reselectedLastGridRowTimer.Tick += ReselectLastSelectedDocGridRow;

			this.components = new System.ComponentModel.Container();
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainFormDialog));
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle4 = new System.Windows.Forms.DataGridViewCellStyle();
			this.splitContainerMain = new System.Windows.Forms.SplitContainer();
			this.splitContainerGrids = new System.Windows.Forms.SplitContainer();
			this.splitContainerTree = new System.Windows.Forms.SplitContainer();
			this.folders = new Kesco.App.Win.DocView.FolderTree.FolderTree();
			this.foldersList = new System.Windows.Forms.ImageList(this.components);
			this.splitContainerList = new System.Windows.Forms.SplitContainer();
			this.infoGrid = new Kesco.App.Win.DocView.Grids.InfoGrid();
			this.docGrid = new Kesco.App.Win.DocView.Grids.DocGrid();
			this.splitContainerDoc = new System.Windows.Forms.SplitContainer();
			this.docControl = new Kesco.Lib.Win.Document.Controls.DocControl();
			this.mainMenu = new System.Windows.Forms.MainMenu(this.components);
			this.menuDoc = new System.Windows.Forms.MenuItem();
			this.menuAddDocData = new System.Windows.Forms.MenuItem();
			this.menuScan = new System.Windows.Forms.MenuItem();
			this.menuScanCurrentDoc = new System.Windows.Forms.MenuItem();
			this.menuAddImageCurrentDoc = new System.Windows.Forms.MenuItem();
			this.menuLinkEform = new System.Windows.Forms.MenuItem();
			this.menuSeparator = new System.Windows.Forms.MenuItem();
			this.menuSearch = new System.Windows.Forms.MenuItem();
			this.menuFindID = new System.Windows.Forms.MenuItem();
			this.menuSeparator1 = new System.Windows.Forms.MenuItem();
			this.menuSave = new System.Windows.Forms.MenuItem();
			this.menuSavePart = new System.Windows.Forms.MenuItem();
			this.menuItemSaveSelected = new System.Windows.Forms.MenuItem();
			this.menuItemSaveSelectedAsStamp = new System.Windows.Forms.MenuItem();
			this.menuSeparator2 = new System.Windows.Forms.MenuItem();
			this.menuAddEForm = new System.Windows.Forms.MenuItem();
			this.menuSeparator3 = new System.Windows.Forms.MenuItem();
			this.menuAddToWork = new System.Windows.Forms.MenuItem();
			this.menuWorkPlaces = new System.Windows.Forms.MenuItem();
			this.menuEndWork = new System.Windows.Forms.MenuItem();
			this.menuSeparator4 = new System.Windows.Forms.MenuItem();
			this.menuFaxDescr = new System.Windows.Forms.MenuItem();
			this.menuSpam = new System.Windows.Forms.MenuItem();
			this.menuSeparator5 = new System.Windows.Forms.MenuItem();
			this.menuGotoPerson = new System.Windows.Forms.MenuItem();
			this.menuSeparator6 = new System.Windows.Forms.MenuItem();
			this.menuNewWindow = new System.Windows.Forms.MenuItem();
			this.menuDeletePart = new System.Windows.Forms.MenuItem();
			this.menuDelete = new System.Windows.Forms.MenuItem();
			this.menuDeleteFromFound = new System.Windows.Forms.MenuItem();
			this.menuSeparator7 = new System.Windows.Forms.MenuItem();
			this.menuItemSendEmailOfDocMenu = new System.Windows.Forms.MenuItem();
			this.menuItemSaveToDiskOfDocMenu = new System.Windows.Forms.MenuItem();
			this.menuSeparator8 = new System.Windows.Forms.MenuItem("-");
			this.menuDocPropertes = new System.Windows.Forms.MenuItem();
			this.menuItemExit = new System.Windows.Forms.MenuItem();
			this.menuDoc4View = new System.Windows.Forms.MenuItem();
			this.menuRefresh = new System.Windows.Forms.MenuItem();
			this.menuSettingsGroupOrder = new System.Windows.Forms.MenuItem();
			this.menuSettingsFilter = new System.Windows.Forms.MenuItem();
			this.menuDoc7 = new System.Windows.Forms.MenuItem();
			this.menuShowPagesPanel = new System.Windows.Forms.MenuItem();
			this.menuShowWebPanel = new System.Windows.Forms.MenuItem();
			this.menuShowMessage = new System.Windows.Forms.MenuItem();
			this.menuItemBetween = new System.Windows.Forms.MenuItem();
			this.menuItemLeft = new System.Windows.Forms.MenuItem();
			this.menuItemUnder = new System.Windows.Forms.MenuItem();
			this.menuDoc8Separator = new System.Windows.Forms.MenuItem();
			this.menuItem6Page = new System.Windows.Forms.MenuItem();
			this.menuPageBack = new System.Windows.Forms.MenuItem();
			this.menuPageForward = new System.Windows.Forms.MenuItem();
			this.menuRotateCCW = new System.Windows.Forms.MenuItem();
			this.menuRotateCW = new System.Windows.Forms.MenuItem();
			this.menuPageMoveBack = new System.Windows.Forms.MenuItem();
			this.menuPageMoveForward = new System.Windows.Forms.MenuItem();
			this.menuItem5Scale = new System.Windows.Forms.MenuItem();
			this.menuZoomChose = new System.Windows.Forms.MenuItem();
			this.menuZoomIn = new System.Windows.Forms.MenuItem();
			this.menuZoomOut = new System.Windows.Forms.MenuItem();
			this.menuSelection = new System.Windows.Forms.MenuItem();
			this.menuZoomSelection = new System.Windows.Forms.MenuItem();
			this.mINotes = new System.Windows.Forms.MenuItem();
			this.mIShowNoteBar = new System.Windows.Forms.MenuItem();
			this.mISetMarkerTiffAnnotation = new System.Windows.Forms.MenuItem();
			this.mISetFrameTiffAnnotation = new System.Windows.Forms.MenuItem();
			this.mISetSimpleTextTiffAnnotation = new System.Windows.Forms.MenuItem();
			this.mISetTextWithBackgroundTiffAnnotation = new System.Windows.Forms.MenuItem();
			this.mISetStamp = new System.Windows.Forms.MenuItem();
			this.miSetDSP = new System.Windows.Forms.MenuItem();
			this.mIHideAllTiffAnnotations = new System.Windows.Forms.MenuItem() { Checked = false };
			this.mIShowCurrentUserTiffAnnotationsOnly = new System.Windows.Forms.MenuItem() { Checked = false };
			this.mIShowAllTiffAnnotations = new System.Windows.Forms.MenuItem() { Checked = true }; 
			this.mISeparator = new System.Windows.Forms.MenuItem("-");
			this.menuItem8 = new System.Windows.Forms.MenuItem();
			this.menuSettingsMessages = new System.Windows.Forms.MenuItem();
			this.menuSettingsMailingLists = new System.Windows.Forms.MenuItem();
			this.menuSettingsFaxes = new System.Windows.Forms.MenuItem();
			this.menuSettingsShow = new System.Windows.Forms.MenuItem();
			this.menuSettingsLinkShow = new System.Windows.Forms.MenuItem();
			this.mIColumns = new System.Windows.Forms.MenuItem();
			this.menuItemFolders = new System.Windows.Forms.MenuItem();
			this.menuItem1 = new System.Windows.Forms.MenuItem();
			this.menuDoc6InterpolationMode = new System.Windows.Forms.MenuItem();
			this.menuScale1 = new System.Windows.Forms.MenuItem();
			this.menuScale2 = new System.Windows.Forms.MenuItem();
			this.menuScale3 = new System.Windows.Forms.MenuItem();
			this.menuDocImageDesign = new System.Windows.Forms.MenuItem();
			this.menuDocImageAdditionalIcons = new System.Windows.Forms.MenuItem();
			this.menuDocImageUseConversations = new System.Windows.Forms.MenuItem(); //менюшка включения бесед. пока не используем
			this.menuItem10 = new System.Windows.Forms.MenuItem();
			this.menuPrintSettings = new System.Windows.Forms.MenuItem();
			this.menuSettingsScaner = new System.Windows.Forms.MenuItem();
			this.menuSettingsLanguage = new System.Windows.Forms.MenuItem();
			this.menuGoto = new System.Windows.Forms.MenuItem();
			this.menuGotoWorkFolder = new System.Windows.Forms.MenuItem();
			this.menuGotoFind = new System.Windows.Forms.MenuItem();
			this.menuGotoCatalog = new System.Windows.Forms.MenuItem();
			this.menuGotoFaxIn = new System.Windows.Forms.MenuItem();
			this.menuGotoScaner = new System.Windows.Forms.MenuItem();
			this.menuSend = new System.Windows.Forms.MenuItem();
			this.menuPrintImage = new System.Windows.Forms.MenuItem();
			//this.menuPrintAll = new System.Windows.Forms.MenuItem();
			this.menuPrintDoc = new System.Windows.Forms.MenuItem();
			this.menuPrintFolder = new System.Windows.Forms.MenuItem();
			this.menuItemPrintSeparator = new System.Windows.Forms.MenuItem();
			this.menuSendMessage = new System.Windows.Forms.MenuItem();
			this.menuItemSendEmailOfMenuSend = new System.Windows.Forms.MenuItem();
			this.menuItemSaveToDiskOfMenuSend = new System.Windows.Forms.MenuItem();
			this.buttonSendDocumentsFromArchive = new ToolStripSplitButton();
			this.buttonSendDocumentsFromArchiveJustEmail = new ToolStripButton();
			this.buttonSendDocumentsFromArchiveJustSaveToDisk = new ToolStripButton();
			this.menuItemSendEmailOfSendDocumentsOutButton = new ToolStripMenuItem();
			this.menuItemSaveToDiskOfSendDocumentsOutButton = new ToolStripMenuItem();
			this.menuNewLink = new System.Windows.Forms.MenuItem();
			this.menuLinkOpenDoc = new System.Windows.Forms.MenuItem();
			this.menuLinkWorkDoc = new System.Windows.Forms.MenuItem();
			this.menuLinkDoc = new System.Windows.Forms.MenuItem();
			this.menuItem4 = new System.Windows.Forms.MenuItem();
			this.menuOpenFolder = new System.Windows.Forms.MenuItem();
			this.menuHelp = new System.Windows.Forms.MenuItem();
			this.menuItem9 = new System.Windows.Forms.MenuItem();
			this.toolbarImageList = new System.Windows.Forms.ImageList(this.components);
			this.statusBar = new System.Windows.Forms.StatusBar();
			this.statusBarPanelArchive = new System.Windows.Forms.StatusBarPanel();
			this.statusBarPanelDoc = new System.Windows.Forms.StatusBarPanel();
			this.statusBarPanelSecure = new System.Windows.Forms.StatusBarPanel();
			this.statusBarPanelDSP = new System.Windows.Forms.StatusBarPanel();
			this.statusBarPanelCount = new System.Windows.Forms.StatusBarPanel();
			this.statusBarPanelPage = new System.Windows.Forms.StatusBarPanel();
			this.statusBarPanelDate = new System.Windows.Forms.StatusBarPanel();
			this.statusBarPanelTime = new System.Windows.Forms.StatusBarPanel();
			this.info = new System.Windows.Forms.RichTextBox();
			this.notifyIcon = new System.Windows.Forms.NotifyIcon(this.components);
			this.notifyMenu = new System.Windows.Forms.ContextMenu();
			this.mIShowWindow = new System.Windows.Forms.MenuItem();
			this.menuDoc9 = new System.Windows.Forms.MenuItem();
			this.mIClose = new System.Windows.Forms.MenuItem();
			this.toolBar = new System.Windows.Forms.ToolStrip();
			this.buttonSearch = new System.Windows.Forms.ToolStripButton();
			this.windowButton = new System.Windows.Forms.ToolStripButton();
			this.separator3 = new System.Windows.Forms.ToolStripSeparator();
			this.scanButton = new System.Windows.Forms.ToolStripButton();
			this.propertiesButton = new System.Windows.Forms.ToolStripButton();
			this.saveButton = new System.Windows.Forms.ToolStripButton();
			this.savePartButton = new System.Windows.Forms.ToolStripButton();
			this.saveSelectedButton = new System.Windows.Forms.ToolStripButton();
			this.separator6 = new System.Windows.Forms.ToolStripSeparator();
			this.refreshButton = new System.Windows.Forms.ToolStripButton();
			this.settingsGroupOrderButton = new System.Windows.Forms.ToolStripButton();
			this.settingsFilterButton = new System.Windows.Forms.ToolStripButton();
			this.separator11 = new System.Windows.Forms.ToolStripSeparator();
			this.undoButton = new System.Windows.Forms.ToolStripSplitButton();
			this.redoButton = new System.Windows.Forms.ToolStripSplitButton();
			this.separator9_ = new System.Windows.Forms.ToolStripSeparator();
			this.openFolderButton = new System.Windows.Forms.ToolStripButton();
			this.separator1 = new System.Windows.Forms.ToolStripSeparator();
			this.showWebPanelButton = new System.Windows.Forms.ToolStripButton();
			this.tBBShowMessage = new Kesco.Lib.Win.Document.Items.ToolStripSplitButtonCheckable();
			this.TS_menuItemBetween = new System.Windows.Forms.ToolStripMenuItem();
			this.TS_menuItemLeft = new System.Windows.Forms.ToolStripMenuItem();
			this.TS_menuItemUnder = new System.Windows.Forms.ToolStripMenuItem();
			this.separator4 = new System.Windows.Forms.ToolStripSeparator();
			this.separator7 = new System.Windows.Forms.ToolStripSeparator();
			this.printButton = new System.Windows.Forms.ToolStripButton();
			this.sendMessageButton = new System.Windows.Forms.ToolStripButton();
			this.separator8 = new System.Windows.Forms.ToolStripSeparator();
			this.linksButton = new System.Windows.Forms.ToolStripButton();
			this.tbbGoTo = new System.Windows.Forms.ToolStripButton();
			this.gotoWorkFolderButton = new System.Windows.Forms.ToolStripButton();
			this.gotoScanerButton = new System.Windows.Forms.ToolStripButton();
			this.gotoFaxInButton = new System.Windows.Forms.ToolStripButton();
			this.profButton = new System.Windows.Forms.ToolStripButton();
			this.gotoFoloderButton = new System.Windows.Forms.ToolStripButton();
			this.blank4 = new System.Windows.Forms.ToolStripButton();
			this.blank1 = new System.Windows.Forms.ToolStripButton();
			this.blankseparator1 = new System.Windows.Forms.ToolStripButton();
			this.blank2 = new System.Windows.Forms.ToolStripButton();
			this.blankseparator2 = new System.Windows.Forms.ToolStripButton();
			this.blank3 = new System.Windows.Forms.ToolStripButton();
			this.blankseparator3 = new System.Windows.Forms.ToolStripButton();
			this.flowLayoutPanelTools = new System.Windows.Forms.FlowLayoutPanel();
			this.opinionControl = new Kesco.Lib.Win.Opinion.OpinionControl();
			this.tiffAnnotationBar = new ToolStrip();
			this.buttonSetMarkerTiffAnnotation = new System.Windows.Forms.ToolStripButton();
			this.buttonSetFrameTiffAnnotation = new System.Windows.Forms.ToolStripButton();
			this.buttonSetSimpleTextTiffAnnotation = new System.Windows.Forms.ToolStripButton();
			this.buttonSetTextWithBackgroundTiffAnnotation = new System.Windows.Forms.ToolStripButton();
			this.buttonSetStamp = new System.Windows.Forms.ToolStripButton();
			this.buttonSetDSP = new System.Windows.Forms.ToolStripButton();
			((System.ComponentModel.ISupportInitialize)(this.splitContainerMain)).BeginInit();
			this.splitContainerMain.Panel1.SuspendLayout();
			this.splitContainerMain.Panel2.SuspendLayout();
			this.splitContainerMain.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.splitContainerGrids)).BeginInit();
			this.splitContainerGrids.Panel1.SuspendLayout();
			this.splitContainerGrids.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.splitContainerTree)).BeginInit();
			this.splitContainerTree.Panel1.SuspendLayout();
			this.splitContainerTree.Panel2.SuspendLayout();
			this.splitContainerTree.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.splitContainerList)).BeginInit();
			this.splitContainerList.Panel1.SuspendLayout();
			this.splitContainerList.Panel2.SuspendLayout();
			this.splitContainerList.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.infoGrid)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.docGrid)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.splitContainerDoc)).BeginInit();
			this.splitContainerDoc.Panel1.SuspendLayout();
			this.splitContainerDoc.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelArchive)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelDoc)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelSecure)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelDSP)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelCount)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelPage)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelDate)).BeginInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelTime)).BeginInit();
			this.toolBar.SuspendLayout();
			this.flowLayoutPanelTools.SuspendLayout();
			this.SuspendLayout();
			// 
			// splitContainerMain
			// 
			resources.ApplyResources(this.splitContainerMain, "splitContainerMain");
			this.splitContainerMain.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
			this.splitContainerMain.Name = "splitContainerMain";
			// 
			// splitContainerMain.Panel1
			// 
			this.splitContainerMain.Panel1.Controls.Add(this.splitContainerGrids);
			this.splitContainerMain.Panel1.Padding = new Padding(3, 0, 0, 0);
			// 
			// splitContainerMain.Panel2
			// 
			this.splitContainerMain.Panel2.Controls.Add(this.splitContainerDoc);
			this.splitContainerMain.ClientSizeChanged += new System.EventHandler(this.splitContainerMain_ClientSizeChanged);
			// 
			// splitContainerGrids
			// 
			resources.ApplyResources(this.splitContainerGrids, "splitContainerGrids");
			this.splitContainerGrids.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
			this.splitContainerGrids.Name = "splitContainerGrids";
			// 
			// splitContainerGrids.Panel1
			// 
			this.splitContainerGrids.Panel1.Controls.Add(this.splitContainerTree);
			this.splitContainerGrids.Panel2Collapsed = true;
			this.splitContainerGrids.ClientSizeChanged += new System.EventHandler(this.splitContainerGrids_ClientSizeChanged);
			// 
			// splitContainerTree
			// 
			resources.ApplyResources(this.splitContainerTree, "splitContainerTree");
			this.splitContainerTree.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
			this.splitContainerTree.Name = "splitContainerTree";
			// 
			// splitContainerTree.Panel1
			// 
			this.splitContainerTree.Panel1.Controls.Add(this.folders);
			// 
			// splitContainerTree.Panel2
			// 
			this.splitContainerTree.Panel2.Controls.Add(this.splitContainerList);
			this.splitContainerTree.ClientSizeChanged += new System.EventHandler(this.splitContainerTree_ClientSizeChanged);
			// 
			// folders
			// 
			this.folders.AllowDrop = true;
			resources.ApplyResources(this.folders, "folders");
			this.folders.DrawMode = System.Windows.Forms.TreeViewDrawMode.OwnerDrawText;
			this.folders.HideSelection = false;
			this.folders.ImageList = this.foldersList;
			this.folders.ItemHeight = 16;
			this.folders.Name = "folders";
			this.folders.SelectedNode = null;
			this.folders.BeforeSelect += CheckDocumentChangesOnFolderChanged;
			this.folders.AfterSelect += folders_AfterSelect;
			this.folders.DragOver += WorkFolderDragOver;
			this.folders.DragDrop += WorkFolderDragDrop;
			// 
			// foldersList
			// 
			this.foldersList.ImageStream = ((System.Windows.Forms.ImageListStreamer)(resources.GetObject("foldersList.ImageStream")));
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
			this.foldersList.Images.SetKeyName(12, "");
			this.foldersList.Images.SetKeyName(13, "");
			this.foldersList.Images.SetKeyName(14, "");
			this.foldersList.Images.SetKeyName(15, "");
			this.foldersList.Images.SetKeyName(16, "");
			this.foldersList.Images.SetKeyName(17, "");
			// 
			// splitContainerList
			// 
			resources.ApplyResources(this.splitContainerList, "splitContainerList");
			this.splitContainerList.FixedPanel = System.Windows.Forms.FixedPanel.Panel2;
			this.splitContainerList.Name = "splitContainerList";
			// 
			// splitContainerList.Panel1
			// 
			this.splitContainerList.Panel1.Controls.Add(this.infoGrid);
			// 
			// splitContainerList.Panel2
			// 
			this.splitContainerList.Panel2.Controls.Add(this.docGrid);
			this.splitContainerList.ClientSizeChanged += new System.EventHandler(this.splitContainerList_ClientSizeChanged);
			// 
			// infoGrid
			// 
			this.infoGrid.AllowUserToAddRows = false;
			this.infoGrid.AllowUserToDeleteRows = false;
			this.infoGrid.AllowUserToResizeRows = false;
			this.infoGrid.AutoSizeRowsMode = System.Windows.Forms.DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
			this.infoGrid.BackgroundColor = System.Drawing.SystemColors.Window;
			this.infoGrid.BorderStyle = System.Windows.Forms.BorderStyle.Fixed3D;
			this.infoGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.None;
			this.infoGrid.ColumnHeadersBorderStyle = System.Windows.Forms.DataGridViewHeaderBorderStyle.None;
			dataGridViewCellStyle1.BackColor = System.Drawing.SystemColors.Control;
			dataGridViewCellStyle1.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
			dataGridViewCellStyle1.ForeColor = System.Drawing.SystemColors.WindowText;
			dataGridViewCellStyle1.SelectionBackColor = System.Drawing.SystemColors.Highlight;
			dataGridViewCellStyle1.SelectionForeColor = System.Drawing.SystemColors.HighlightText;
			dataGridViewCellStyle1.WrapMode = System.Windows.Forms.DataGridViewTriState.False;
			this.infoGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.infoGrid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
			this.infoGrid.Cursor = System.Windows.Forms.Cursors.Default;
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			dataGridViewCellStyle2.BackColor = System.Drawing.SystemColors.Window;
			dataGridViewCellStyle2.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
			dataGridViewCellStyle2.ForeColor = System.Drawing.SystemColors.ControlText;
			dataGridViewCellStyle2.SelectionBackColor = System.Drawing.SystemColors.Highlight;
			dataGridViewCellStyle2.SelectionForeColor = System.Drawing.SystemColors.HighlightText;
			dataGridViewCellStyle2.WrapMode = System.Windows.Forms.DataGridViewTriState.False;
			this.infoGrid.DefaultCellStyle = dataGridViewCellStyle2;
			resources.ApplyResources(this.infoGrid, "infoGrid");
			this.infoGrid.EditMode = System.Windows.Forms.DataGridViewEditMode.EditProgrammatically;
			this.infoGrid.GridColor = this.infoGrid.BackgroundColor;
			this.infoGrid.ImageTime = new System.DateTime(((long)(0)));
			this.infoGrid.MainForm = null;
			this.infoGrid.MultiSelect = false;
			this.infoGrid.Name = "infoGrid";
			this.infoGrid.ReadOnly = true;
			this.infoGrid.RowHeadersVisible = false;
			this.infoGrid.RowHeadersWidthSizeMode = System.Windows.Forms.DataGridViewRowHeadersWidthSizeMode.DisableResizing;
			dataGridViewCellStyle3.WrapMode = System.Windows.Forms.DataGridViewTriState.True;
			this.infoGrid.RowsDefaultCellStyle = dataGridViewCellStyle3;
			this.infoGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.CellSelect;
			this.infoGrid.ShowCellErrors = false;
			this.infoGrid.ShowCellToolTips = false;
			this.infoGrid.ShowEditingIcon = false;
			this.infoGrid.ShowRowErrors = false;
			this.infoGrid.Style = null;
			// 
			// docGrid
			// 
			this.docGrid.AllowUserToAddRows = false;
			this.docGrid.AllowUserToDeleteRows = false;
			this.docGrid.AllowUserToResizeRows = false;
			this.docGrid.BackgroundColor = System.Drawing.SystemColors.Window;
			this.docGrid.BorderStyle = System.Windows.Forms.BorderStyle.None;
			this.docGrid.ClipboardCopyMode = System.Windows.Forms.DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
			this.docGrid.ColumnHeadersBorderStyle = System.Windows.Forms.DataGridViewHeaderBorderStyle.Single;
			dataGridViewCellStyle4.BackColor = System.Drawing.SystemColors.Control;
			dataGridViewCellStyle4.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
			dataGridViewCellStyle4.ForeColor = System.Drawing.SystemColors.WindowText;
			dataGridViewCellStyle4.SelectionBackColor = System.Drawing.SystemColors.Highlight;
			dataGridViewCellStyle4.SelectionForeColor = System.Drawing.SystemColors.HighlightText;
			dataGridViewCellStyle4.WrapMode = System.Windows.Forms.DataGridViewTriState.False;
			this.docGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle4;
			this.docGrid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
			this.docGrid.Cursor = System.Windows.Forms.Cursors.Default;
			resources.ApplyResources(this.docGrid, "docGrid");
			this.docGrid.EditMode = System.Windows.Forms.DataGridViewEditMode.EditProgrammatically;
			this.docGrid.ImageTime = new System.DateTime(0L);
			this.docGrid.MainForm = null;
			this.docGrid.Name = "docGrid";
			this.docGrid.ReadOnly = true;
			this.docGrid.RowHeadersVisible = false;
			this.docGrid.RowHeadersWidthSizeMode = System.Windows.Forms.DataGridViewRowHeadersWidthSizeMode.DisableResizing;
			this.docGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.docGrid.ShowCellErrors = false;
			this.docGrid.ShowEditingIcon = false;
			this.docGrid.ShowRowErrors = false;
			this.docGrid.Style = null;
			this.docGrid.DataSourceChanged += docGrid_DataSourceChanged;
			this.docGrid.SelectionChanged += docGrid_CurrentCellChanged;
			this.docGrid.DoubleClick += docGrid_DoubleClick;
			this.docGrid.KeyDown += docGrid_KeyDown;
			this.docGrid.RowStateChanged += CheckDocumentChangesOnDataGridSelectedRowsChanged;
			// 
			// splitContainerDoc
			// 
			resources.ApplyResources(this.splitContainerDoc, "splitContainerDoc");
			this.splitContainerDoc.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
			this.splitContainerDoc.Name = "splitContainerDoc";
			// 
			// splitContainerDoc.Panel1
			// 
			this.splitContainerDoc.Panel1.Controls.Add(this.docControl);
			this.splitContainerDoc.Panel2Collapsed = true;
			this.splitContainerDoc.ClientSizeChanged += new System.EventHandler(this.splitContainerDoc_ClientSizeChanged);
			// 
			// docControl
			// 
			this.docControl.AlwaysShow = true;
			resources.ApplyResources(this.docControl, "docControl");
			this.docControl.SetDocumentModelAsCurrent(null);
			this.docControl.EmpName = null;
			this.docControl.SetImageID(-1);
			this.docControl.IsMain = true;
			this.docControl.Name = "docControl";
			this.docControl.PersonParamStr = "clid=4&return=1";
			this.docControl.ShowWebPanel = false;
			this.docControl.SplitterPlace = new System.Drawing.Point(200, 61);
			this.docControl.Subscribe = new System.Guid("00000000-0000-0000-0000-000000000000");
			this.docControl.WatchOnFile = false;
			this.docControl.VarListIndexChange += docControl_VarListIndexChange;
			this.docControl.PageChanged += docControl_PageChanged;
			this.docControl.DocChanged += docControl_DocChanged;
			this.docControl.ImageSigned += (o, e) => StatusBar_UpdatePage();
			this.docControl.FaxInSave += docControl_FaxInSave;
			this.docControl.LinkDoc += docControl_LinkDoc;
			this.docControl.KeyDown += docControl_KeyDown;
			this.docControl.SaveToFileEvent += (o, e) => 
			{
				var dialog = docControl.SaveToFile();
				dialog.NotifyOfImagesToSendSaveParameters += SaveParametersOfImagesToSend;
				dialog.AskToOpenDocumentInSubForm += OpenDocumentInSubForm;
			};
			this.docControl.SendByEmailEvent += (o, e) =>
			{
				var dialog = docControl.SendByEmail();
				dialog.NotifyOfImagesToSendSaveParameters += SaveParametersOfImagesToSend;
				dialog.AskToOpenDocumentInSubForm += OpenDocumentInSubForm;
			};
			//
			// docControl.DocControlImageEditor
			//
			this.docControl.DocControlImageEditor.TiffAnnotationEvent += BuildTiffAnnotationOiGroupMenuItems;
			this.docControl.DocControlImageEditor.AfterChangeCurrentPageModel += AdjustPageOiTags;
			this.docControl.DocControlImageEditor.AfterChangeCurrentImageModel += AfterChangeCurrentImageModel;
			this.docControl.DocControlImageEditor.RegisterNewUndoObject += RegisterNewUndoObject;
			this.docControl.DocControlImageEditor.SetStamp += ReleaseStumpButtons;
			// 
			// mainMenu
			// 
			this.mainMenu.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuDoc,
				this.menuDoc4View,
				this.mINotes,
				this.menuItem8,
				this.menuGoto,
				this.menuSend,
				this.menuNewLink,
				this.menuItem4,
				this.menuHelp
			});

			// 
			// menuDoc
			// 
			this.menuDoc.Index = 0;
			this.menuDoc.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuAddDocData,
				this.menuScan,
				this.menuScanCurrentDoc,
				this.menuAddImageCurrentDoc,
				this.menuLinkEform,
				this.menuSeparator,
				this.menuSearch,
				this.menuFindID,
				this.menuSeparator1,
				this.menuSave,
				this.menuSavePart,
				this.menuItemSaveSelected,
				this.menuItemSaveSelectedAsStamp,
				this.menuSeparator2,
				this.menuAddEForm,
				this.menuSeparator3,
				this.menuAddToWork,
				this.menuWorkPlaces,
				this.menuEndWork,
				this.menuSeparator4,
				this.menuFaxDescr,
				this.menuSpam,
				this.menuSeparator5,
				this.menuGotoPerson,
				this.menuSeparator6,
				this.menuNewWindow,
				this.menuDeletePart,//временно убираем, потом решить, чем заменить
				this.menuDelete,
				this.menuDeleteFromFound,
				this.menuSeparator7,
				this.menuItemSendEmailOfDocMenu,
				this.menuItemSaveToDiskOfDocMenu,
				this.menuSeparator8,
				this.menuDocPropertes,
				this.menuItemExit
			});

			resources.ApplyResources(this.menuDoc, "menuDoc");
			this.menuDoc.Popup += new System.EventHandler(this.menuDoc_Popup);
			// 
			// menuAddDocData
			// 
			resources.ApplyResources(this.menuAddDocData, "menuAddDocData");
			// 
			// menuScan
			// 
			resources.ApplyResources(this.menuScan, "menuScan");
			this.menuScan.Click += new System.EventHandler(this.menuScan_Click);
			// 
			// menuScanCurrentDoc
			// 
			resources.ApplyResources(this.menuScanCurrentDoc, "menuScanCurrentDoc");
			// 
			// menuAddImageCurrentDoc
			// 
			resources.ApplyResources(this.menuAddImageCurrentDoc, "menuAddImageCurrentDoc");
			// 
			// menuLinkEform
			// 
			resources.ApplyResources(this.menuLinkEform, "menuLinkEform");
			// 
			// menuSeparator
			// 
			resources.ApplyResources(this.menuSeparator, "menuSeparator");
			// 
			// menuSearch
			// 
			resources.ApplyResources(this.menuSearch, "menuSearch");
			// 
			// menuFindID
			// 
			resources.ApplyResources(this.menuFindID, "menuFindID");
			// 
			// menuSeparator1
			// 
			resources.ApplyResources(this.menuSeparator1, "menuSeparator1");
			// 
			// menuSave
			// 
			resources.ApplyResources(this.menuSave, "menuSave");
			// 
			// menuSavePart
			// 
			resources.ApplyResources(this.menuSavePart, "menuSavePart");
			// 
			// menuItemSaveSelected
			// 
			resources.ApplyResources(this.menuItemSaveSelected, "menuItemSaveSelected");
			// 
			// menuItemSaveSelectedAsStamp
			// 
			resources.ApplyResources(this.menuItemSaveSelectedAsStamp, "menuItemSaveSelectedAsStamp");
			// 
			// menuSeparator2
			// 
			resources.ApplyResources(this.menuSeparator2, "menuSeparator2");
			// 
			// menuAddEForm
			// 
			resources.ApplyResources(this.menuAddEForm, "menuAddEForm");
			// 
			// menuSeparator3
			// 
			resources.ApplyResources(this.menuSeparator3, "menuSeparator3");
			// 
			// menuAddToWork
			// 
			resources.ApplyResources(this.menuAddToWork, "menuAddToWork");
			// 
			// menuWorkPlaces
			// 
			resources.ApplyResources(this.menuWorkPlaces, "menuWorkPlaces");
			// 
			// menuEndWork
			// 
			resources.ApplyResources(this.menuEndWork, "menuEndWork");
			// 
			// menuSeparator4
			// 
			resources.ApplyResources(this.menuSeparator4, "menuSeparator4");
			// 
			// menuFaxDescr
			// 
			resources.ApplyResources(this.menuFaxDescr, "menuFaxDescr");
			// 
			// menuSpam
			// 
			resources.ApplyResources(this.menuSpam, "menuSpam");
			// 
			// menuSeparator5
			// 
			resources.ApplyResources(this.menuSeparator5, "menuSeparator5");
			// 
			// menuGotoPerson
			// 
			resources.ApplyResources(this.menuGotoPerson, "menuGotoPerson");
			// 
			// menuSeparator6
			// 
			resources.ApplyResources(this.menuSeparator6, "menuSeparator6");
			// 
			// menuNewWindow
			// 
			resources.ApplyResources(this.menuNewWindow, "menuNewWindow");
			// 
			// menuDeletePart
			// 
			resources.ApplyResources(this.menuDeletePart, "menuDeletePart");
			// 
			// menuDelete
			// 
			resources.ApplyResources(this.menuDelete, "menuDelete");
			// 
			// menuDeleteFromFound
			// 
			resources.ApplyResources(this.menuDeleteFromFound, "menuDeleteFromFound");
			// 
			// menuSeparator7
			// 
			resources.ApplyResources(this.menuSeparator7, "menuSeparator7");
			// 
			// menuItemSendEmailOfDocMen
			// 
			this.menuItemSendEmailOfDocMenu.Text = resources.GetString("SendDocumentsByEmail");
			// 
			// menuItemSaveToDiskOfDocMenu
			// 
			this.menuItemSaveToDiskOfDocMenu.Text = resources.GetString("SaveDocumentsToDisk");
			// 
			// menuSeparator8
			// 
			// 
			// menuDocPropertes
			// 
			resources.ApplyResources(this.menuDocPropertes, "menuDocPropertes");
			// 
			// menuItemExit
			// 
			resources.ApplyResources(this.menuItemExit, "menuItemExit");
			this.menuItemExit.Click += new System.EventHandler(this.mIClose_Click);
			// 
			// menuDoc4
			// 
			this.menuDoc4View.Index = 1;
			this.menuDoc4View.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuRefresh,
				this.menuSettingsGroupOrder,
				this.menuSettingsFilter,
				this.menuDoc7,
				this.menuShowPagesPanel,
				this.menuShowWebPanel,
				this.menuShowMessage,
				this.menuDoc8Separator, 
				this.menuItem6Page, 
				this.menuItem5Scale //меню масштаб, убираем пока что
			});

			resources.ApplyResources(this.menuDoc4View, "menuDoc4");
			// 
			// menuRefresh
			// 
			this.menuRefresh.Index = 0;
			resources.ApplyResources(this.menuRefresh, "menuRefresh");
			// 
			// menuSettingsGroupOrder
			// 
			this.menuSettingsGroupOrder.Index = 1;
			resources.ApplyResources(this.menuSettingsGroupOrder, "menuSettingsGroupOrder");
			// 
			// menuSettingsFilter
			// 
			this.menuSettingsFilter.Index = 2;
			resources.ApplyResources(this.menuSettingsFilter, "menuSettingsFilter");
			// 
			// menuDoc7
			// 
			this.menuDoc7.Index = 3;
			resources.ApplyResources(this.menuDoc7, "menuDoc7");
			// 
			// menuShowPagesPanel
			// 
			this.menuShowPagesPanel.Index = 4;
			resources.ApplyResources(this.menuShowPagesPanel, "menuShowPagesPanel");
			this.menuShowPagesPanel.Click += new System.EventHandler(this.menuShowPagesPanel_Click);
			// 
			// menuShowWebPanel
			// 
			this.menuShowWebPanel.Index = 5;
			resources.ApplyResources(this.menuShowWebPanel, "menuShowWebPanel");
			// 
			// menuShowMessage
			// 
			this.menuShowMessage.Index = 6;
			this.menuShowMessage.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuItemBetween,
				this.menuItemLeft,
				this.menuItemUnder
			});

			resources.ApplyResources(this.menuShowMessage, "menuShowMessage");
			// 
			// menuItemBetween
			// 
			this.menuItemBetween.Index = 0;
			resources.ApplyResources(this.menuItemBetween, "menuItemBetween");
			this.menuItemBetween.Click += new System.EventHandler(this.menuItemBetween_Click);
			// 
			// menuItemLeft
			// 
			this.menuItemLeft.Index = 1;
			resources.ApplyResources(this.menuItemLeft, "menuItemLeft");
			this.menuItemLeft.Click += new System.EventHandler(this.menuItemLeft_Click);
			// 
			// menuItemUnder
			// 
			this.menuItemUnder.Index = 2;
			resources.ApplyResources(this.menuItemUnder, "menuItemUnder");
			this.menuItemUnder.Click += new System.EventHandler(this.menuItemUnder_Click);
			// 
			// menuDoc8
			// 
			this.menuDoc8Separator.Index = 7;
			resources.ApplyResources(this.menuDoc8Separator, "menuDoc8");
			
			// 
			// menuItem6
			// 
			this.menuItem6Page.Index = 8;
			this.menuItem6Page.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuPageBack,
				this.menuPageForward,
				new MenuItem("-"),
				this.menuRotateCCW,
				this.menuRotateCW,
				new MenuItem("-"),
				this.menuPageMoveBack,
				this.menuPageMoveForward
			});

			resources.ApplyResources(this.menuItem6Page, "menuItem6");
			// 
			// menuPageBack
			// 
			resources.ApplyResources(this.menuPageBack, "menuPageBack");
			// 
			// menuPageForward
			// 
			resources.ApplyResources(this.menuPageForward, "menuPageForward");
			// 
			// menuRotateCCW
			// 
			resources.ApplyResources(this.menuRotateCCW, "menuRotateCCW");
			// 
			// menuRotateCW
			// 
			resources.ApplyResources(this.menuRotateCW, "menuRotateCW");
			// 
			// menuPageMoveBack
			// 
			resources.ApplyResources(this.menuPageMoveBack, "menuPageMoveBack");
			// 
			// menuPageMoveForward
			// 
			resources.ApplyResources(this.menuPageMoveForward, "menuPageMoveForward");
			
			// 
			// menuItem5
			// 
			this.menuItem5Scale.Index = 9;
			this.menuItem5Scale.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuZoomChose,
				new MenuItem("-"),
				this.menuZoomIn,
				this.menuZoomOut,
				new MenuItem("-"),
				this.menuSelection,
				this.menuZoomSelection
			});

			resources.ApplyResources(this.menuItem5Scale, "menuItem5");
			// 
			// menuZoom
			// 
			resources.ApplyResources(this.menuZoomChose, "menuZoom");
			// 
			// menuZoomIn
			// 
			resources.ApplyResources(this.menuZoomIn, "menuZoomIn");
			// 
			// menuZoomOut
			// 
			resources.ApplyResources(this.menuZoomOut, "menuZoomOut");
			// 
			// menuSelection
			// 
			resources.ApplyResources(this.menuSelection, "menuSelection");
			// 
			// menuZoomSelection
			// 
			resources.ApplyResources(this.menuZoomSelection, "menuZoomSelection");
			// 
			// mINotes
			// 
			resources.ApplyResources(this.mINotes, "mINotes");

			this.mINotes.Index = 2;
			this.mINotes.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.mIShowNoteBar,
				new MenuItem("-"),
				this.mISetMarkerTiffAnnotation,
				this.mISetFrameTiffAnnotation,
				this.mISetSimpleTextTiffAnnotation,
				this.mISetTextWithBackgroundTiffAnnotation,
				new MenuItem("-"),
				this.mISetStamp,
				this.miSetDSP,
				new MenuItem("-"),
				this.mIHideAllTiffAnnotations,
				this.mIShowCurrentUserTiffAnnotationsOnly,
				this.mIShowAllTiffAnnotations,
				this.mISeparator
			});

			// 
			// menuShowNoteBar
			// 
			resources.ApplyResources(this.mIShowNoteBar, "menuShowNoteBar");
			this.mIShowNoteBar.Click += MenuShowNoteBar_Click;
			// 
			// mISetMarkerAnnotation
			// 
			resources.ApplyResources(this.mISetMarkerTiffAnnotation, "mIHighlighter");
			// 
			// mISetFrameAnnotation
			// 
			resources.ApplyResources(this.mISetFrameTiffAnnotation, "mIRectangle");
			// 
			// mISetSimpleTextAnnotation
			// 
			resources.ApplyResources(this.mISetSimpleTextTiffAnnotation, "mIText");
			// 
			// mISetTextWithBackgroundAnnotation
			// 
			resources.ApplyResources(this.mISetTextWithBackgroundTiffAnnotation, "mINote");
			//
			// mIStamp
			// 
			resources.ApplyResources(this.mISetStamp, "mIStamp");
			// 
			// mISetStamp
			// 
			resources.ApplyResources(this.miSetDSP, "miDSP");
			// 
			// mIHideAllAnnotations
			// 
			resources.ApplyResources(this.mIHideAllTiffAnnotations, "mIHide");
			// 
			// mIShowCurrentUserAnnotationsOnly
			// 
			resources.ApplyResources(this.mIShowCurrentUserTiffAnnotationsOnly, "mISelf");
			// 
			// mIShowAllAnnotations
			// 
			resources.ApplyResources(this.mIShowAllTiffAnnotations, "mIShow");
			// 
			// menuItem8
			// 
			this.menuItem8.Index = 3;
			this.menuItem8.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuSettingsMessages,
				this.menuSettingsMailingLists,
				this.menuSettingsFaxes,
				this.menuSettingsShow,
				this.menuSettingsLinkShow,
				this.mIColumns,
				this.menuItemFolders,
				this.menuItem1,
				this.menuDoc6InterpolationMode,
				this.menuDocImageDesign,
				this.menuItem10,
				this.menuPrintSettings,
				this.menuSettingsScaner,
				this.menuSettingsLanguage
			});

			resources.ApplyResources(this.menuItem8, "menuItem8");
			this.menuItem8.Popup += new System.EventHandler(this.menuItem8_Popup);
			// 
			// menuSettingsMessages
			// 
			resources.ApplyResources(this.menuSettingsMessages, "menuSettingsMessages");
			// 
			// menuSettingsMailingLists
			// 
			resources.ApplyResources(this.menuSettingsMailingLists, "menuSettingsMailingLists");
			// 
			// menuSettingsFaxes
			// 
			resources.ApplyResources(this.menuSettingsFaxes, "menuSettingsFaxes");
			// 
			// menuSettingsShow
			// 
			resources.ApplyResources(this.menuSettingsShow, "menuSettingsShow");
			// 
			// menuSettingsLinkShow
			// 
			resources.ApplyResources(this.menuSettingsLinkShow, "menuSettingsLinkShow");
			this.menuSettingsLinkShow.Click += new System.EventHandler(this.menuSettingsLinkShow_Click);
			// 
			// mIColumns
			// 
			resources.ApplyResources(this.mIColumns, "mIColumns");
			// 
			// menuItemFolders
			// 
			resources.ApplyResources(this.menuItemFolders, "menuItemFolders");
			// 
			// menuItem1
			// 
			resources.ApplyResources(this.menuItem1, "menuItem1");
			// 
			// menuDoc6
			// 
			this.menuDoc6InterpolationMode.MenuItems.AddRange(new System.Windows.Forms.MenuItem[]
			{
				this.menuScale1,
				this.menuScale2,
				this.menuScale3
			});
			resources.ApplyResources(this.menuDoc6InterpolationMode, "menuDoc6");
			// 
			// menuScale1
			// 
			this.menuScale1.Index = 0;
			resources.ApplyResources(this.menuScale1, "menuScale1");
			this.menuScale1.Click += new System.EventHandler(this.menuScale1_Click);
			// 
			// menuScale2
			// 
			this.menuScale2.Index = 1;
			resources.ApplyResources(this.menuScale2, "menuScale2");
			this.menuScale2.Click += new System.EventHandler(this.menuScale2_Click);
			// 
			// menuScale3
			// 
			this.menuScale3.Index = 2;
			resources.ApplyResources(this.menuScale3, "menuScale3");
			this.menuScale3.Click += new System.EventHandler(this.menuScale3_Click);
			// 
			// menuDocImageDesign
			// 
			this.menuDocImageDesign.MenuItems.AddRange(new MenuItem[]
			{
				this.menuDocImageAdditionalIcons,
				//this.menuDocImageUseConversations, //менюшка включения бесед. пока не используем
			});
			resources.ApplyResources(this.menuDocImageDesign, "menuDocImageDesign");
			// 
			// menuDocImageAdditionalIcons
			// 
			this.menuDocImageAdditionalIcons.Index = 0;
			this.menuDocImageAdditionalIcons.Checked = Kesco.Lib.Win.Document.DocumentEnvironment.Layout.LoadIntOption("ShowAdditionalIcons", 0) == 1;
			resources.ApplyResources(this.menuDocImageAdditionalIcons, "menuDocImageAdditionalIcons");
			this.menuDocImageAdditionalIcons.Click += new System.EventHandler(this.menuDocImageAdditionalIcons_Click);
			// 
			// menuDocImageAdditionalIcons  //менюшка включения бесед. пока не используем
			// 
			this.menuDocImageUseConversations.Index = 1;
			this.menuDocImageUseConversations.Checked = Kesco.Lib.Win.Document.DocumentEnvironment.Layout.LoadIntOption("UseConversations", 0) == 1;
			resources.ApplyResources(this.menuDocImageUseConversations, "menuDocImageUseConversations");
			this.menuDocImageUseConversations.Click += new System.EventHandler(this.menuDocImageUseConversations_Click);
			// 
			// menuItem10
			// 
			resources.ApplyResources(this.menuItem10, "menuItem10");
			// 
			// menuPrintSettings
			// 
			resources.ApplyResources(this.menuPrintSettings, "menuPrintSettings");
			this.menuPrintSettings.Click += new System.EventHandler(this.menuPrintSettings_Click);
			// 
			// menuSettingsScaner
			// 
			resources.ApplyResources(this.menuSettingsScaner, "menuSettingsScaner");
			// 
			// menuSettingsLanguage
			// 
			resources.ApplyResources(this.menuSettingsLanguage, "menuSettingsLanguage");
			this.menuSettingsLanguage.Click += new System.EventHandler(this.menuSettingsLanguage_Click);
			// 
			// menuGoto
			// 
			this.menuGoto.Index = 4;
			this.menuGoto.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuGotoWorkFolder,
				this.menuGotoFind,
				this.menuGotoCatalog,
				this.menuGotoFaxIn,
				this.menuGotoScaner
			});

			resources.ApplyResources(this.menuGoto, "menuGoto");
			// 
			// menuGotoWorkFolder
			// 
			this.menuGotoWorkFolder.Index = 0;
			resources.ApplyResources(this.menuGotoWorkFolder, "menuGotoWorkFolder");
			// 
			// menuGotoFind
			// 
			this.menuGotoFind.Index = 1;
			resources.ApplyResources(this.menuGotoFind, "menuGotoFind");
			// 
			// menuGotoCatalog
			// 
			this.menuGotoCatalog.Index = 2;
			resources.ApplyResources(this.menuGotoCatalog, "menuGotoCatalog");
			// 
			// menuGotoFaxIn
			// 
			this.menuGotoFaxIn.Index = 3;
			resources.ApplyResources(this.menuGotoFaxIn, "menuGotoFaxIn");
			// 
			// menuGotoScaner
			// 
			this.menuGotoScaner.Index = 4;
			resources.ApplyResources(this.menuGotoScaner, "menuGotoScaner");
			// 
			// menuSend
			// 
			this.menuSend.Index = 5;
			this.menuSend.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuPrintImage,
				//this.menuPrintSelection,
				//this.menuPrintAll,
				this.menuPrintDoc,
				this.menuPrintFolder,
				this.menuItemPrintSeparator,
				this.menuSendMessage,
				this.menuItemSendEmailOfMenuSend,
				this.menuItemSaveToDiskOfMenuSend,
			});

			resources.ApplyResources(this.menuSend, "menuSend");
			// 
			// menuPrintPage
			// 
			this.menuPrintImage.Index = 0;
			resources.ApplyResources(this.menuPrintImage, "menuPrintImage");
			//// 
			//// menuPrintSelection
			//// 
			//resources.ApplyResources(this.menuPrintSelection, "menuPrintSelection");
			//this.menuPrintSelection.Index = 1;
			//this.menuPrintSelection.Click += new System.EventHandler(this.menuPrintSelection_Click);
			//// 
			//// menuPrintAll
			//// 
			//this.menuPrintAll.Index = 2;
			//resources.ApplyResources(this.menuPrintAll, "menuPrintAll");
			//this.menuPrintAll.Click += new System.EventHandler(this.menuPrintAll_Click);
			// 
			// menuPrintDoc
			// 
			this.menuPrintDoc.Index = 1;
			resources.ApplyResources(this.menuPrintDoc, "menuPrintDoc");
			// 
			// menuFolder
			// 
			this.menuPrintFolder.Index = 2;
			resources.ApplyResources(this.menuPrintFolder, "menuFolder");
			// 
			// menuItem2
			// 
			this.menuItemPrintSeparator.Index = 3;
			this.menuItemPrintSeparator.Text = "-";
			// 
			// menuSendMessage
			// 
			this.menuSendMessage.Index = 4;
			resources.ApplyResources(this.menuSendMessage, "menuSendMessage");
			// 
			// menuSendEmail
			// 
			this.menuItemSendEmailOfMenuSend.Index = 5;
			resources.ApplyResources(this.menuItemSendEmailOfMenuSend, "menuSendEmail");
			// 
			// menuSaveToDisk
			// 
			this.menuItemSaveToDiskOfMenuSend.Index = 6;
			resources.ApplyResources(this.menuItemSaveToDiskOfMenuSend, "menuSaveToDisk");
			// 
			// menuNewLink
			// 
			this.menuNewLink.Index = 6;
			this.menuNewLink.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.menuLinkOpenDoc,
				this.menuLinkWorkDoc,
				this.menuLinkDoc
			});

			resources.ApplyResources(this.menuNewLink, "menuNewLink");
			this.menuNewLink.Popup += new System.EventHandler(this.menuNewLink_Popup);
			// 
			// menuLinkOpenDoc
			// 
			this.menuLinkOpenDoc.Index = 0;
			resources.ApplyResources(this.menuLinkOpenDoc, "menuLinkOpenDoc");
			// 
			// menuLinkWorkDoc
			// 
			this.menuLinkWorkDoc.Index = 1;
			resources.ApplyResources(this.menuLinkWorkDoc, "menuLinkWorkDoc");
			// 
			// menuLinkDoc
			// 
			this.menuLinkDoc.Index = 2;
			resources.ApplyResources(this.menuLinkDoc, "menuLinkDoc");
			// 
			// menuItem4
			// 
			this.menuItem4.Index = 7;
			this.menuItem4.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] {this.menuOpenFolder});
			resources.ApplyResources(this.menuItem4, "menuItem4");
			// 
			// menuOpenFolder
			// 
			this.menuOpenFolder.Index = 0;
			resources.ApplyResources(this.menuOpenFolder, "menuOpenFolder");
			// 
			// menuHelp
			// 
			this.menuHelp.Index = 8;
			resources.ApplyResources(this.menuHelp, "menuHelp");
			// 
			// menuItem9
			// 
			this.menuItem9.Index = -1;
			resources.ApplyResources(this.menuItem9, "menuItem9");
			// 
			// toolbarImageList
			// 
			this.toolbarImageList.ImageStream = ((System.Windows.Forms.ImageListStreamer)(resources.GetObject("toolbarImageList.ImageStream")));
			this.toolbarImageList.TransparentColor = System.Drawing.SystemColors.Control;
			this.toolbarImageList.Images.SetKeyName(0, "");
			this.toolbarImageList.Images.SetKeyName(1, "");
			this.toolbarImageList.Images.SetKeyName(2, "");
			this.toolbarImageList.Images.SetKeyName(3, "");
			this.toolbarImageList.Images.SetKeyName(4, "");
			this.toolbarImageList.Images.SetKeyName(5, "");
			this.toolbarImageList.Images.SetKeyName(6, "");
			this.toolbarImageList.Images.SetKeyName(7, "");
			this.toolbarImageList.Images.SetKeyName(8, "");
			this.toolbarImageList.Images.SetKeyName(9, "");
			this.toolbarImageList.Images.SetKeyName(10, "");
			this.toolbarImageList.Images.SetKeyName(11, "");
			this.toolbarImageList.Images.SetKeyName(12, "");
			this.toolbarImageList.Images.SetKeyName(13, "");
			this.toolbarImageList.Images.SetKeyName(14, "");
			this.toolbarImageList.Images.SetKeyName(15, "");
			this.toolbarImageList.Images.SetKeyName(16, "");
			this.toolbarImageList.Images.SetKeyName(17, "");
			this.toolbarImageList.Images.SetKeyName(18, "");
			this.toolbarImageList.Images.SetKeyName(19, "");
			this.toolbarImageList.Images.SetKeyName(20, "");
			this.toolbarImageList.Images.SetKeyName(21, "");
			this.toolbarImageList.Images.SetKeyName(22, "");
			this.toolbarImageList.Images.SetKeyName(23, "");
			this.toolbarImageList.Images.SetKeyName(24, "");
			this.toolbarImageList.Images.SetKeyName(25, "");
			this.toolbarImageList.Images.SetKeyName(26, "");
			this.toolbarImageList.Images.SetKeyName(27, "");
			this.toolbarImageList.Images.SetKeyName(28, "");
			this.toolbarImageList.Images.SetKeyName(29, "");
			this.toolbarImageList.Images.SetKeyName(30, "");
			this.toolbarImageList.Images.SetKeyName(31, "");
			this.toolbarImageList.Images.SetKeyName(32, "");
			this.toolbarImageList.Images.SetKeyName(33, "");
			this.toolbarImageList.Images.SetKeyName(34, "");
			this.toolbarImageList.Images.SetKeyName(35, "");
			this.toolbarImageList.Images.SetKeyName(36, "");
			this.toolbarImageList.Images.SetKeyName(37, "");
			this.toolbarImageList.Images.SetKeyName(38, "");
			this.toolbarImageList.Images.SetKeyName(39, "");
			this.toolbarImageList.Images.SetKeyName(40, "");
			this.toolbarImageList.Images.SetKeyName(41, "");
			this.toolbarImageList.Images.SetKeyName(42, "");
			this.toolbarImageList.Images.SetKeyName(43, "");
			this.toolbarImageList.Images.SetKeyName(44, "");
			this.toolbarImageList.Images.SetKeyName(45, "");
			this.toolbarImageList.Images.SetKeyName(46, "");
			this.toolbarImageList.Images.SetKeyName(47, "ДСП");
			// 
			// statusBar
			// 
			resources.ApplyResources(this.statusBar, "statusBar");
			this.statusBar.Name = "statusBar";
			this.statusBar.Panels.AddRange(new System.Windows.Forms.StatusBarPanel[] 
			{
				this.statusBarPanelArchive,
				this.statusBarPanelDoc,
				this.statusBarPanelSecure,
				this.statusBarPanelDSP,
				this.statusBarPanelCount,
				this.statusBarPanelPage,
				this.statusBarPanelDate
			});

			this.statusBar.ShowPanels = true;
			// 
			// statusBarPanelArchive
			// 
			resources.ApplyResources(this.statusBarPanelArchive, "statusBarPanelArchive");
			// 
			// statusBarPanelDoc
			// 
			resources.ApplyResources(this.statusBarPanelDoc, "statusBarPanelDoc");
			// 
			// statusBarPanelSecure
			// 
			resources.ApplyResources(this.statusBarPanelSecure, "statusBarPanelSecure");
			// 
			// statusBarPanelDSP
			// 
			resources.ApplyResources(this.statusBarPanelDSP, "statusBarPanelDSP");
			// 
			// statusBarPanelCount
			// 
			resources.ApplyResources(this.statusBarPanelCount, "statusBarPanelCount");
			this.statusBarPanelCount.AutoSize = System.Windows.Forms.StatusBarPanelAutoSize.Contents;
			// 
			// statusBarPanelPage
			// 
			resources.ApplyResources(this.statusBarPanelPage, "statusBarPanelPage");
			// 
			// statusBarPanelDate
			// 
			resources.ApplyResources(this.statusBarPanelDate, "statusBarPanelDate");
			// 
			// statusBarPanelTime
			// 
			resources.ApplyResources(this.statusBarPanelTime, "statusBarPanelTime");
			// 
			// info
			// 
			resources.ApplyResources(this.info, "info");
			this.info.Name = "info";
			this.info.ReadOnly = true;
			// 
			// notifyIcon
			// 
			this.notifyIcon.ContextMenu = this.notifyMenu;
			resources.ApplyResources(this.notifyIcon, "notifyIcon");
			this.notifyIcon.DoubleClick += new System.EventHandler(this.mIShowWindow_Click);
			this.notifyIcon.MouseUp += new System.Windows.Forms.MouseEventHandler(this.notifyIcon_MouseUp);
			// 
			// notifyMenu
			// 
			this.notifyMenu.MenuItems.AddRange(new System.Windows.Forms.MenuItem[] 
			{
				this.mIShowWindow,
				this.menuDoc9,
				this.mIClose
			});

			this.notifyMenu.Popup += new System.EventHandler(this.notifyMenu_Popup);
			// 
			// mIShowWindow
			// 
			this.mIShowWindow.DefaultItem = true;
			this.mIShowWindow.Index = 0;
			resources.ApplyResources(this.mIShowWindow, "mIShowWindow");
			this.mIShowWindow.Click += new System.EventHandler(this.mIShowWindow_Click);
			// 
			// menuDoc9
			// 
			this.menuDoc9.Index = 1;
			resources.ApplyResources(this.menuDoc9, "menuDoc9");
			// 
			// mIClose
			// 
			this.mIClose.Index = 2;
			resources.ApplyResources(this.mIClose, "mIClose");
			this.mIClose.Click += new System.EventHandler(this.mIClose_Click);
			// 
			// toolBar
			// 
			this.toolBar.Name = "toolBar";
			this.toolBar.LayoutStyle = System.Windows.Forms.ToolStripLayoutStyle.Flow;
			this.toolBar.RenderMode = ToolStripRenderMode.ManagerRenderMode;
			this.toolBar.Renderer = new NoBorderToolStripSystemRenderer();
			this.toolBar.BackColor = SystemColors.Control;
			this.toolBar.Margin = new Padding(0, 5, 0, 0);
			this.toolBar.TabIndex = 0;
			this.toolBar.ImageList = this.toolbarImageList;
			this.toolBar.Items.AddRange(new System.Windows.Forms.ToolStripItem[]
			{
				this.buttonSearch,
				this.windowButton,
				this.separator3,
				this.scanButton,
				this.propertiesButton,
				this.saveButton,
				this.savePartButton,
				this.saveSelectedButton,
				this.separator6,
				this.refreshButton,
				this.settingsGroupOrderButton,
				this.settingsFilterButton,
				this.separator9_,
				this.openFolderButton,
				this.separator1,
				this.showWebPanelButton,
				this.tBBShowMessage,
				this.separator4,
				this.printButton,
				this.sendMessageButton,
				this.buttonSendDocumentsFromArchive,
				this.buttonSendDocumentsFromArchiveJustEmail,
				this.buttonSendDocumentsFromArchiveJustSaveToDisk,
				this.separator8,
				this.linksButton,
				this.tbbGoTo,
				this.gotoWorkFolderButton,
				this.gotoScanerButton,
				this.gotoFaxInButton,
				this.profButton,
				this.gotoFoloderButton,
				this.separator11,
				this.undoButton,
				this.redoButton,
			});
			// 
			// annotationBar
			// 
			this.tiffAnnotationBar.Name = "tiffAnnotationBarNew";
			this.tiffAnnotationBar.LayoutStyle = System.Windows.Forms.ToolStripLayoutStyle.Flow;
			this.tiffAnnotationBar.RenderMode = ToolStripRenderMode.Professional;
			this.tiffAnnotationBar.BackColor = SystemColors.Control;
			this.tiffAnnotationBar.Margin = new Padding(0, 5, 0, 0);
			this.tiffAnnotationBar.TabIndex = 0;
			this.tiffAnnotationBar.ImageList = this.toolbarImageList;
			this.tiffAnnotationBar.Items.AddRange(new System.Windows.Forms.ToolStripItem[]
			{
				this.buttonSetMarkerTiffAnnotation,
				this.buttonSetFrameTiffAnnotation,
				this.buttonSetSimpleTextTiffAnnotation,
				this.buttonSetTextWithBackgroundTiffAnnotation,

				this.buttonSetStamp,
				this.buttonSetDSP,
			});
			// 
			// buttonSearch
			// 
			this.buttonSearch.BackColor = System.Drawing.SystemColors.Control;
			this.buttonSearch.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.buttonSearch, "buttonSearch");
			this.buttonSearch.Name = "buttonSearch";
			this.buttonSearch.Tag = "Search";
			// 
			// windowButton
			// 
			this.windowButton.BackColor = System.Drawing.SystemColors.Control;
			this.windowButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.windowButton, "windowButton");
			this.windowButton.Name = "windowButton";
			this.windowButton.Tag = "Window";
			// 
			// separator3
			// 
			this.separator3.Name = "separator3";
			resources.ApplyResources(this.separator3, "separator3");
			// 
			// scanButton
			// 
			this.scanButton.BackColor = System.Drawing.SystemColors.Control;
			this.scanButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.scanButton, "scanButton");
			this.scanButton.Name = "scanButton";
			this.scanButton.Tag = "Scan";
			// 
			// propertiesButton
			// 
			this.propertiesButton.BackColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.propertiesButton, "propertiesButton");
			this.propertiesButton.ForeColor = System.Drawing.SystemColors.Control;
			this.propertiesButton.Name = "propertiesButton";
			this.propertiesButton.Tag = "Property";
			// 
			// saveButton
			// 
			this.saveButton.BackColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.saveButton, "saveButton");
			this.saveButton.ForeColor = System.Drawing.SystemColors.Control;
			this.saveButton.Name = "saveButton";
			this.saveButton.Tag = "Save";
			// 
			// savePartButton
			// 
			this.savePartButton.BackColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.savePartButton, "savePartButton");
			this.savePartButton.ForeColor = System.Drawing.SystemColors.Control;
			this.savePartButton.Name = "savePartButton";
			this.savePartButton.Tag = "SavePart";
			// 
			// saveSelectedButton
			// 
			this.saveSelectedButton.BackColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.saveSelectedButton, "saveSelectedButton");
			this.saveSelectedButton.ForeColor = System.Drawing.SystemColors.Control;
			this.saveSelectedButton.Name = "saveSelectedButton";
			this.saveSelectedButton.Tag = "SaveSelected";
			// 
			// separator6
			// 
			this.separator6.Name = "separator6";
			resources.ApplyResources(this.separator6, "separator6");
			// 
			// refreshButton
			// 
			this.refreshButton.BackColor = System.Drawing.SystemColors.Control;
			this.refreshButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.refreshButton, "refreshButton");
			this.refreshButton.Name = "refreshButton";
			this.refreshButton.Tag = "Refresh";
			// 
			// settingsGroupOrderButton
			// 
			this.settingsGroupOrderButton.BackColor = System.Drawing.SystemColors.Control;
			this.settingsGroupOrderButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.settingsGroupOrderButton, "settingsGroupOrderButton");
			this.settingsGroupOrderButton.Name = "settingsGroupOrderButton";
			this.settingsGroupOrderButton.Tag = "SettingsGroupOrder";
			// 
			// settingsFilterButton
			// 
			this.settingsFilterButton.BackColor = System.Drawing.SystemColors.Control;
			this.settingsFilterButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.settingsFilterButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.settingsFilterButton, "settingsFilterButton");
			this.settingsFilterButton.Name = "settingsFilterButton";
			this.settingsFilterButton.Tag = "SettingsFilter";
			// 
			// separator11
			// 
			this.separator11.Name = "separator11";
			resources.ApplyResources(this.separator11, "separator11");
			// 
			// undoButton
			// 
			this.undoButton.BackColor = System.Drawing.SystemColors.Control;
			this.undoButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.undoButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.undoButton, "undoButton");
			this.undoButton.Image = Resources.ImageUndo;
			this.undoButton.Name = "undoButton";
			this.undoButton.Tag = "Undo";
			this.undoButton.DropDownOpening += new System.EventHandler(this.undoButton_DropDownOpening);
			this.undoButton.DropDownItemClicked += new System.Windows.Forms.ToolStripItemClickedEventHandler(this.undoButton_DropDownItemClicked);
			// 
			// redoButton
			// 
			this.redoButton.BackColor = System.Drawing.SystemColors.Control;
			this.redoButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.redoButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.redoButton, "redoButton");
			this.redoButton.Image = Resources.ImageRedo;
			this.redoButton.Name = "redoButton";
			this.redoButton.Tag = "Redo";
			this.redoButton.DropDownOpening += new System.EventHandler(this.redoButton_DropDownOpening);
			this.redoButton.DropDownItemClicked += new System.Windows.Forms.ToolStripItemClickedEventHandler(this.redoButton_DropDownItemClicked);
			// 
			// separator9_
			// 
			this.separator9_.Name = "separator9_";
			resources.ApplyResources(this.separator9_, "separator9_");
			// 
			// openFolderButton
			// 
			this.openFolderButton.BackColor = System.Drawing.SystemColors.Control;
			this.openFolderButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.openFolderButton, "openFolderButton");
			this.openFolderButton.Name = "openFolderButton";
			this.openFolderButton.Tag = "OpenFolder";
			// 
			// separator1
			// 
			this.separator1.Name = "separator1";
			resources.ApplyResources(this.separator1, "separator1");
			// 
			// showWebPanelButton
			// 
			this.showWebPanelButton.BackColor = System.Drawing.SystemColors.Control;
			this.showWebPanelButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.showWebPanelButton, "showWebPanelButton");
			this.showWebPanelButton.Name = "showWebPanelButton";
			this.showWebPanelButton.Tag = "ShowWeb";
			// 
			// tBBShowMessage
			// 
			this.tBBShowMessage.Checked = false;
			this.tBBShowMessage.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.tBBShowMessage.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] 
			{
				this.TS_menuItemBetween,
				this.TS_menuItemLeft,
				this.TS_menuItemUnder
			});

			resources.ApplyResources(this.tBBShowMessage, "tBBShowMessage");
			this.tBBShowMessage.Name = "tBBShowMessage";
			this.tBBShowMessage.Overflow = System.Windows.Forms.ToolStripItemOverflow.Always;
			this.tBBShowMessage.Tag = "ShowMessage";
			// 
			// TS_menuItemBetween
			// 
			this.TS_menuItemBetween.Name = "TS_menuItemBetween";
			resources.ApplyResources(this.TS_menuItemBetween, "TS_menuItemBetween");
			this.TS_menuItemBetween.Click += new System.EventHandler(this.menuItemBetween_Click);
			// 
			// TS_menuItemLeft
			// 
			this.TS_menuItemLeft.Name = "TS_menuItemLeft";
			resources.ApplyResources(this.TS_menuItemLeft, "TS_menuItemLeft");
			this.TS_menuItemLeft.Click += new System.EventHandler(this.menuItemLeft_Click);
			// 
			// TS_menuItemUnder
			// 
			this.TS_menuItemUnder.Name = "TS_menuItemUnder";
			resources.ApplyResources(this.TS_menuItemUnder, "TS_menuItemUnder");
			this.TS_menuItemUnder.Click += new System.EventHandler(this.menuItemUnder_Click);
			// 
			// separator7
			// 
			this.separator7.Name = "separator7";
			resources.ApplyResources(this.separator7, "separator7");
			// 
			// printButton
			// 
			this.printButton.BackColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.printButton, "printButton");
			this.printButton.ForeColor = System.Drawing.SystemColors.Control;
			this.printButton.Name = "printButton";
			this.printButton.Tag = "Print";
			//
			// sendEmailMenuItem
			//
			this.menuItemSendEmailOfSendDocumentsOutButton.Text = resources.GetString("SendDocumentsByEmail");
			//
			// sendEmailMenuItem
			//
			this.menuItemSaveToDiskOfSendDocumentsOutButton.Text = resources.GetString("SaveDocumentsToDisk");
			// 
			// sendDocumentsOutButton
			// 
			this.buttonSendDocumentsFromArchive.Name = "sendDocumentsFromArchiveButton";
			this.buttonSendDocumentsFromArchive.BackColor = System.Drawing.SystemColors.Control;
			this.buttonSendDocumentsFromArchive.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.buttonSendDocumentsFromArchive.ForeColor = System.Drawing.SystemColors.Control;
			this.buttonSendDocumentsFromArchive.ImageIndex = 16;
			this.buttonSendDocumentsFromArchive.DropDownItems.Add(this.menuItemSendEmailOfSendDocumentsOutButton);
			this.buttonSendDocumentsFromArchive.DropDownItems.Add(this.menuItemSaveToDiskOfSendDocumentsOutButton);
			this.buttonSendDocumentsFromArchive.ToolTipText = resources.GetString("SendDocumentsFromArchive");
			this.buttonSendDocumentsFromArchive.Click += ExpandOnClick;
			// 
			// sendDocumentsOutButton
			// 
			this.buttonSendDocumentsFromArchiveJustEmail.Name = "sendDocumentsFromArchiveButton";
			this.buttonSendDocumentsFromArchiveJustEmail.BackColor = System.Drawing.SystemColors.Control;
			this.buttonSendDocumentsFromArchiveJustEmail.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.buttonSendDocumentsFromArchiveJustEmail.ForeColor = System.Drawing.SystemColors.Control;
			this.buttonSendDocumentsFromArchiveJustEmail.ImageIndex = 16;
			this.buttonSendDocumentsFromArchiveJustEmail.ToolTipText = resources.GetString("SendDocumentsFromArchive");
			// 
			// sendDocumentsOutButton
			// 
			this.buttonSendDocumentsFromArchiveJustSaveToDisk.Name = "sendDocumentsFromArchiveButton";
			this.buttonSendDocumentsFromArchiveJustSaveToDisk.BackColor = System.Drawing.SystemColors.Control;
			this.buttonSendDocumentsFromArchiveJustSaveToDisk.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.buttonSendDocumentsFromArchiveJustSaveToDisk.ForeColor = System.Drawing.SystemColors.Control;
			this.buttonSendDocumentsFromArchiveJustSaveToDisk.ImageIndex = 16;
			this.buttonSendDocumentsFromArchiveJustSaveToDisk.ToolTipText = resources.GetString("SendDocumentsFromArchive");
			// 
			// sendMessageButton
			// 
			this.sendMessageButton.BackColor = System.Drawing.SystemColors.Control;
			this.sendMessageButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.sendMessageButton, "sendMessageButton");
			this.sendMessageButton.Name = "sendMessageButton";
			this.sendMessageButton.Tag = "SendMessage";
			// 
			// separator8
			// 
			this.separator8.Name = "separator8";
			resources.ApplyResources(this.separator8, "separator8");
			// 
			// linksButton
			// 
			this.linksButton.BackColor = System.Drawing.SystemColors.Control;
			this.linksButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.linksButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.linksButton, "linksButton");
			this.linksButton.Name = "linksButton";
			this.linksButton.Tag = "Links";
			// 
			// tbbGoTo
			// 
			this.tbbGoTo.BackColor = System.Drawing.SystemColors.Control;
			this.tbbGoTo.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			resources.ApplyResources(this.tbbGoTo, "tbbGoTo");
			this.tbbGoTo.ForeColor = System.Drawing.SystemColors.Control;
			this.tbbGoTo.Name = "tbbGoTo";
			this.tbbGoTo.Tag = "Goto";
			// 
			// gotoWorkFolderButton
			// 
			this.gotoWorkFolderButton.BackColor = System.Drawing.SystemColors.Control;
			this.gotoWorkFolderButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.gotoWorkFolderButton, "gotoWorkFolderButton");
			this.gotoWorkFolderButton.Name = "gotoWorkFolderButton";
			this.gotoWorkFolderButton.Tag = "GotoWorkFolder";
			// 
			// gotoScanerButton
			// 
			this.gotoScanerButton.BackColor = System.Drawing.SystemColors.Control;
			this.gotoScanerButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.gotoScanerButton, "gotoScanerButton");
			this.gotoScanerButton.Name = "gotoScanerButton";
			this.gotoScanerButton.Tag = "GotoScaner";
			// 
			// gotoFaxInButton
			// 
			this.gotoFaxInButton.BackColor = System.Drawing.SystemColors.Control;
			this.gotoFaxInButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.gotoFaxInButton, "gotoFaxInButton");
			this.gotoFaxInButton.Name = "gotoFaxInButton";
			this.gotoFaxInButton.Tag = "GotoFaxIn";
			// 
			// profButton
			// 
			this.profButton.BackColor = System.Drawing.SystemColors.Control;
			this.profButton.ForeColor = System.Drawing.SystemColors.Control;
			this.profButton.Name = "profButton";
			resources.ApplyResources(this.profButton, "profButton");
			this.profButton.Tag = "11";
			// 
			// gotoFoloderButton
			// 
			this.gotoFoloderButton.BackColor = System.Drawing.SystemColors.Control;
			this.gotoFoloderButton.ForeColor = System.Drawing.SystemColors.Control;
			resources.ApplyResources(this.gotoFoloderButton, "gotoFoloderButton");
			this.gotoFoloderButton.Name = "gotoFoloderButton";
			this.gotoFoloderButton.Tag = "GotoCatalog";
			// 
			// blank4
			// 
			resources.ApplyResources(this.blank4, "blank4");
			this.blank4.Name = "blank4";
			// 
			// blank1
			// 
			resources.ApplyResources(this.blank1, "blank1");
			this.blank1.Name = "blank1";
			// 
			// blankseparator1
			// 
			resources.ApplyResources(this.blankseparator1, "blankseparator1");
			this.blankseparator1.Name = "blankseparator1";
			// 
			// blank2
			// 
			resources.ApplyResources(this.blank2, "blank2");
			this.blank2.Name = "blank2";
			// 
			// blankseparator2
			// 
			resources.ApplyResources(this.blankseparator2, "blankseparator2");
			this.blankseparator2.Name = "blankseparator2";
			// 
			// blank3
			// 
			resources.ApplyResources(this.blank3, "blank3");
			this.blank3.Name = "blank3";
			// 
			// blankseparator3
			// 
			resources.ApplyResources(this.blankseparator3, "blankseparator3");
			this.blankseparator3.Name = "blankseparator3";
			// 
			// flowLayoutPanelTools
			// 
			this.flowLayoutPanelTools.Name = "flowLayoutPanelTools";
			this.flowLayoutPanelTools.AutoSize = true;
			this.flowLayoutPanelTools.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			this.flowLayoutPanelTools.Dock = DockStyle.Top;
			this.flowLayoutPanelTools.TabIndex = 10;
			this.flowLayoutPanelTools.Controls.Add(this.toolBar);
			this.docControl.DocControlImageEditor.SetFlowLayoutPanelViewToolsOut(flowLayoutPanelTools);
			// 
			// opinionControl
			// 
			resources.ApplyResources(this.opinionControl, "opinionControl");
			this.opinionControl.ConnectionString = null;
			this.opinionControl.Name = "opinionControl";
			// 
			// buttonSetMarkerAnnotation
			// 
			this.buttonSetMarkerTiffAnnotation.Name = "markerButton";
			resources.ApplyResources(this.buttonSetMarkerTiffAnnotation, "markerButton");
			this.buttonSetMarkerTiffAnnotation.ImageIndex = 27;
			// 
			// buttonSetFrameAnnotation
			// 
			this.buttonSetFrameTiffAnnotation.Name = "rectangleButton";
			resources.ApplyResources(this.buttonSetFrameTiffAnnotation, "rectangleButton");
			this.buttonSetFrameTiffAnnotation.ImageIndex = 28;
			// 
			// buttonSetSimpleTextAnnotation
			// 
			this.buttonSetSimpleTextTiffAnnotation.Name = "textButton";
			resources.ApplyResources(this.buttonSetSimpleTextTiffAnnotation, "textButton");
			this.buttonSetSimpleTextTiffAnnotation.ImageIndex = 29;
			// 
			// buttonSetTextWithBackgroundAnnotation
			// 
			this.buttonSetTextWithBackgroundTiffAnnotation.Name = "NoteButton";
			resources.ApplyResources(this.buttonSetTextWithBackgroundTiffAnnotation, "NoteButton");
			this.buttonSetTextWithBackgroundTiffAnnotation.ImageIndex = 30;
			// 
			// imageStampButton
			// 
			resources.ApplyResources(this.buttonSetStamp, "imageStampButton");
			this.buttonSetStamp.Name = "imageStampButton";
			this.buttonSetStamp.Tag = "ImageStamp";
			this.buttonSetStamp.ImageIndex = 46;
			// 
			// dspStampButton
			// 
			resources.ApplyResources(this.buttonSetDSP, "dspStampButton");
			this.buttonSetDSP.Name = "dspStampButton";
			this.buttonSetDSP.Tag = "DSPStamp";
			this.buttonSetDSP.ImageIndex = 47;
			// 
			// MainFormDialog
			// 
			resources.ApplyResources(this, "$this");
			this.Controls.Add(this.splitContainerMain);
			this.Controls.Add(this.info);
			this.Controls.Add(this.statusBar);
			this.Controls.Add(this.flowLayoutPanelTools);
			this.flowLayoutPanelTools.Controls.Add(this.tiffAnnotationBar);
			this.KeyPreview = true;
			this.Menu = this.mainMenu;
			this.Name = "MainFormDialog";
			this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.MainFormDialog_FormClosing);
			this.Load += new System.EventHandler(this.MainFormDialog_Load);
			this.LocationChanged += new System.EventHandler(this.MainFormDialog_LocationChanged);
			this.SizeChanged += new System.EventHandler(this.MainFormDialog_SizeChanged);
			this.KeyDown += new System.Windows.Forms.KeyEventHandler(this.MainFormDialog_KeyDown);
			this.KeyUp += new System.Windows.Forms.KeyEventHandler(this.MainFormDialog_KeyUp);
			this.splitContainerMain.Panel1.ResumeLayout(false);
			this.splitContainerMain.Panel2.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.splitContainerMain)).EndInit();
			this.splitContainerMain.ResumeLayout(false);
			this.splitContainerGrids.Panel1.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.splitContainerGrids)).EndInit();
			this.splitContainerGrids.ResumeLayout(false);
			this.splitContainerTree.Panel1.ResumeLayout(false);
			this.splitContainerTree.Panel2.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.splitContainerTree)).EndInit();
			this.splitContainerTree.ResumeLayout(false);
			this.splitContainerList.Panel1.ResumeLayout(false);
			this.splitContainerList.Panel2.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.splitContainerList)).EndInit();
			this.splitContainerList.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.infoGrid)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.docGrid)).EndInit();
			this.splitContainerDoc.Panel1.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.splitContainerDoc)).EndInit();
			this.splitContainerDoc.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelArchive)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelDoc)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelSecure)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelDSP)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelCount)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelPage)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelDate)).EndInit();
			((System.ComponentModel.ISupportInitialize)(this.statusBarPanelTime)).EndInit();
			this.toolBar.ResumeLayout(false);
			this.toolBar.PerformLayout();
			this.flowLayoutPanelTools.ResumeLayout(false);
			this.flowLayoutPanelTools.PerformLayout();
			this.ResumeLayout(false);
			this.PerformLayout();
		}
		#endregion

		#region GUI
		private MainMenu mainMenu;
		private MenuItem menuSend;
		private ToolStrip toolBar;
		private ToolStrip tiffAnnotationBar;
		private ImageList toolbarImageList;
		private StatusBar statusBar;
		internal FolderTree.FolderTree folders;
		private RichTextBox info;
		private ToolStripButton refreshButton;
		private ToolStripSeparator separator1;
		private ToolStripButton blank1;
		private ToolStripButton blank2;
		private ToolStripButton blank3;
		private ToolStripButton blankseparator1;
		private ToolStripButton blankseparator2;
		private ToolStripButton blankseparator3;
		private ToolStripSeparator separator3;
		private ToolStripButton openFolderButton;
		private ToolStripSeparator separator4;
		private ImageList foldersList;
		internal Grids.DocGrid docGrid;
		private Grids.InfoGrid infoGrid;
		private ToolStripButton blank4;
		private ToolStripButton scanButton;
		private ToolStripSeparator separator6;
		private ToolStripButton saveButton;
		private ToolStripButton printButton;
		private MenuItem menuPrintSettings;
		private MenuItem menuPrintImage;

		[Obsolete]
		private MenuItem menuPrintAll;

		[Obsolete]
		private MenuItem menuPrintSelection;
		
		private MenuItem menuItemPrintSeparator;
		private MenuItem menuDoc;
		private MenuItem menuSave;
		private MenuItem menuItem5Scale;
		private MenuItem menuZoomChose;
		private MenuItem menuZoomIn;
		private MenuItem menuZoomOut;
		private MenuItem menuSelection;
		private MenuItem menuZoomSelection;
		private MenuItem menuItem6Page;
		private MenuItem menuRotateCCW;
		private MenuItem menuRotateCW;
		private MenuItem menuPageForward;
		private MenuItem menuPageBack;
		private ToolStripButton sendMessageButton;
		private MenuItem menuSendMessage;
		private MenuItem menuItem8;
		private MenuItem mIHideAllTiffAnnotations;
		private MenuItem mIShowCurrentUserTiffAnnotationsOnly;
		private MenuItem mIShowAllTiffAnnotations;
		private MenuItem mISetMarkerTiffAnnotation;
		private MenuItem mISetFrameTiffAnnotation;
		private MenuItem mISetSimpleTextTiffAnnotation;
		private MenuItem mISetTextWithBackgroundTiffAnnotation;
		private ToolStripButton windowButton;
		private MenuItem mISeparator;
		private MenuItem mINotes;
		private ToolStripSplitButton buttonSendDocumentsFromArchive;
		private ToolStripButton buttonSendDocumentsFromArchiveJustEmail;
		private ToolStripButton buttonSendDocumentsFromArchiveJustSaveToDisk;
		private ToolStripMenuItem menuItemSendEmailOfSendDocumentsOutButton;
		private ToolStripMenuItem menuItemSaveToDiskOfSendDocumentsOutButton;
		private MenuItem menuItemSendEmailOfMenuSend;
		private MenuItem menuItemSaveToDiskOfMenuSend;
		private StatusBarPanel statusBarPanelTime;
		private StatusBarPanel statusBarPanelDate;
		private StatusBarPanel statusBarPanelPage;
		private StatusBarPanel statusBarPanelCount;
		private StatusBarPanel statusBarPanelDoc;
		private ToolStripSeparator separator7;
		private ToolStripSeparator separator8;
		private ToolStripButton gotoWorkFolderButton;
		private ToolStripButton gotoScanerButton;
		private ToolStripButton gotoFaxInButton;
		private ToolStripButton settingsGroupOrderButton;
		private ToolStripButton settingsFilterButton;
		private MenuItem menuItem9;
		private MenuItem menuSavePart;
		private MenuItem menuLinkEform;
		private MenuItem menuPageMoveBack;
		private MenuItem menuPageMoveForward;
		private MenuItem menuDoc4View;
		private MenuItem menuDoc6InterpolationMode;
		private MenuItem menuScale1;
		private MenuItem menuScale2;
		private MenuItem menuScale3;
		private MenuItem menuDocImageDesign;
		private MenuItem menuDocImageAdditionalIcons;
		private MenuItem menuDocImageUseConversations; //менюшка включения бесед. пока не используем
		private MenuItem menuGotoCatalog;
		private MenuItem menuGotoWorkFolder;
		private MenuItem menuGotoScaner;
		private MenuItem menuGotoFaxIn;
		private MenuItem menuDoc8Separator;
		private MenuItem menuShowPagesPanel;
		private ToolStripButton linksButton;
		private ToolStripButton profButton;
		private ToolStripButton buttonSetMarkerTiffAnnotation;
		private ToolStripButton buttonSetFrameTiffAnnotation;
		private ToolStripButton buttonSetSimpleTextTiffAnnotation;
		private ToolStripButton buttonSetTextWithBackgroundTiffAnnotation;
		public NotifyIcon notifyIcon;
		private MenuItem mIShowWindow;
		private MenuItem mIClose;
		private ContextMenu notifyMenu;
		private MenuItem menuDoc9;
		private MenuItem menuItem4;
		private MenuItem menuOpenFolder;
		private MenuItem menuGoto;
		private ToolStripButton gotoFoloderButton;
		private ToolStripSeparator separator9_;
		private ToolStripButton tbbGoTo;
		private MenuItem menuRefresh;
		private MenuItem mIShowNoteBar;
		private ToolStripButton savePartButton;
		private ToolStripButton buttonSearch;
		private MenuItem menuSearch;
		private MenuItem menuFindID;
		private MenuItem menuDoc7;
		private MenuItem menuGotoFind;
		private MenuItem menuNewWindow;
		private MenuItem menuDocPropertes;
		private MenuItem menuLinkOpenDoc;
		private MenuItem menuLinkWorkDoc;
		private MenuItem menuLinkDoc;
		private MenuItem menuScan;
		private MenuItem menuScanCurrentDoc;
		private MenuItem menuAddImageCurrentDoc;
		private MenuItem menuNewLink;
		private MenuItem menuAddDocData;
		private MenuItem menuAddEForm;
		private MenuItem menuSeparator;
		private MenuItem menuSeparator1;
		private MenuItem menuSeparator2;
		private ToolStripButton propertiesButton;
		internal Kesco.Lib.Win.Document.Controls.DocControl docControl;
		private MenuItem menuSeparator3;
		private MenuItem menuAddToWork;
		private MenuItem menuWorkPlaces;
		private MenuItem menuEndWork;
		private MenuItem menuSeparator4;
		private MenuItem menuFaxDescr;
		private MenuItem menuSpam;
		private MenuItem menuSeparator5;
		private MenuItem menuSeparator6;
		private MenuItem menuGotoPerson;
		private MenuItem menuSeparator7;
		private MenuItem menuItemSendEmailOfDocMenu;
		private MenuItem menuItemSaveToDiskOfDocMenu;
		private MenuItem menuSeparator8;
		private MenuItem menuDelete;
		private MenuItem menuDeleteFromFound;
		private MenuItem menuSettingsMessages;
		private MenuItem menuSettingsGroupOrder;
		private MenuItem menuSettingsFilter;
		private MenuItem menuSettingsScaner;
		private MenuItem menuSettingsLanguage;
		private MenuItem menuDeletePart;
		private MenuItem menuSettingsFaxes;
		private MenuItem menuItem1;
		private MenuItem menuItem10;
		private MenuItem menuSettingsMailingLists;
		private MenuItem menuPrintFolder;
		private MenuItem menuPrintDoc;
		private ToolStripButton showWebPanelButton;
		private MenuItem menuHelp;
		private MenuItem menuItemSaveSelected;
		private ToolStripButton saveSelectedButton;
		private MenuItem menuSettingsShow;
		private Kesco.Lib.Win.Document.Items.ToolStripSplitButtonCheckable tBBShowMessage;
		private MenuItem menuItemBetween;
		private MenuItem menuItemLeft;
		private MenuItem menuItemUnder;
		private ToolStripMenuItem TS_menuItemBetween;
		private ToolStripMenuItem TS_menuItemLeft;
		private ToolStripMenuItem TS_menuItemUnder;
		private MenuItem menuShowMessage;
		private MenuItem menuShowWebPanel;
		private MenuItem mIColumns;
		private ToolStripSeparator separator11;
		private MenuItem mISetStamp;
		private ToolStripButton buttonSetStamp;
		private SplitContainer splitContainerMain;
		private SplitContainer splitContainerGrids;
		private SplitContainer splitContainerTree;
		private SplitContainer splitContainerList;
		private SplitContainer splitContainerDoc;
		private MenuItem menuItemSaveSelectedAsStamp;
		private MenuItem menuSettingsLinkShow;
		private MenuItem menuItemFolders;
		private ToolStripSplitButton undoButton;
		private ToolStripSplitButton redoButton;
		private StatusBarPanel statusBarPanelArchive;
		private StatusBarPanel statusBarPanelSecure;
		private StatusBarPanel statusBarPanelDSP;
		private ToolStripButton buttonSetDSP;
		private MenuItem miSetDSP;
		private MenuItem menuItemExit;
		private FlowLayoutPanel flowLayoutPanelTools;
		private Lib.Win.Opinion.OpinionControl opinionControl;
		#endregion
	}
}