using Kesco.App.Win.DocView.Dialogs;
using Kesco.App.Win.DocView.Extensions;
using Kesco.App.Win.DocView.Misc;
using Kesco.Lib.Win;
using Kesco.Lib.Win.Data.DALC.Documents;
using Kesco.Lib.Win.Data.Repository;
using Kesco.Lib.Win.Data.Temp.Objects;
using Kesco.Lib.Win.Document;
using Kesco.Lib.Win.Document.Classes;
using Kesco.Lib.Win.Document.Components;
using Kesco.Lib.Win.Document.Controls;
using Kesco.Lib.Win.Document.Dialogs;
using Kesco.Lib.Win.Document.DragDropper;
using Kesco.Lib.Win.Document.Items;
using Kesco.Lib.Win.Document.Select;
using Kesco.Lib.Win.DocumentImageEditor;
using Kesco.Lib.Win.DocumentImageEditor.Models;
using Kesco.Lib.Win.Error;
using Kesco.Lib.Win.Options;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Resources;
using System.Text.RegularExpressions;
using System.Timers;
using System.Windows.Forms;

using static Kesco.Lib.Win.DocumentImageEditor.DocumentImageEditorControl;

namespace Kesco.App.Win.DocView.Forms
{
	/// <summary>
	/// Дополнительное окно для открытия документа
	/// </summary>
	public class SubFormDialog : Form
	{
		private readonly Container components = new Container();
		private readonly ComponentResourceManager resources = new ComponentResourceManager(typeof(SubFormDialog));

		private Grids.InfoGrid infoGrid;
		private ImageList toolStripImageList;
		private ContextMenuStrip linkContextMenu;

		private readonly ToolStripContainer toolStripContainer1 = new ToolStripContainer();
		private readonly Panel panelDoc = new Panel();
		private readonly SplitContainer splitContainer = new SplitContainer();
		private readonly FlowLayoutPanel flowLayoutPanelTools = new FlowLayoutPanel();
		private readonly ToolStrip toolStrip = new ToolStrip();
		private readonly ToolStripButton toolStripButtonReturn = new ToolStripButton();
		private readonly ToolStripSeparator toolStripSeparator1 = new ToolStripSeparator();
		private readonly ToolStripButton toolStripButtonProperty = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonSave = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonSavePart = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonSaveSelected = new ToolStripButton();
		private readonly ToolStripSeparator toolStripSeparator3 = new ToolStripSeparator();
		private readonly ToolStripButton toolStripButtonWeb = new ToolStripButton();
		private readonly ToolStripSplitButtonCheckable toolStripSplitButtonMessage = new ToolStripSplitButtonCheckable();
		private readonly ToolStripMenuItem ToolStripMenuItemNewWindow = new ToolStripMenuItem();
		private readonly ToolStripMenuItem ToolStripMenuItemLeft = new ToolStripMenuItem();
		private readonly ToolStripMenuItem ToolStripMenuItemBottom = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator4 = new ToolStripSeparator();
		private readonly ToolStripSplitButton toolStripButtonPrint = new ToolStripSplitButton();
		private readonly ToolStripMenuItem toolStripMenuItemPrintImage = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemPrintDoc = new ToolStripMenuItem();
		private readonly ToolStripButton toolStripButtonSendMessage = new ToolStripButton();
		private readonly ToolStripSplitButton toolStripButtonSendDocumentFromArchive = new ToolStripSplitButton();
		private readonly ToolStripMenuItem menuItemSendEmailOfSendDocumentsOutButton = new ToolStripMenuItem();
		private readonly ToolStripMenuItem menuItemSaveToDiskOfSendDocumentsOutButton = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator8 = new ToolStripSeparator();
		private readonly ToolStripButton toolStripButtonLinks = new ToolStripButton();
		private readonly StatusBar statusBar = new StatusBar();
		private readonly StatusBarPanel statusBarPanelName = new StatusBarPanel();
		private readonly StatusBarPanel statusBarPanelCount = new StatusBarPanel();
		private readonly StatusBarPanel statusBarPanelPage = new StatusBarPanel();
		private readonly StatusBarPanel statusBarPanelProtected = new StatusBarPanel();
		private readonly StatusBarPanel statusBarPanelDSP = new StatusBarPanel();
		private readonly ToolStripMenuItem mIMain = new ToolStripMenuItem();
		private readonly ToolStripMenuItem mIArchive = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator10 = new ToolStripSeparator();
		private readonly ToolStripMenuItem toolStripMenuItemNewDocEform = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemScanDocImage = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemAddImage = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemLinkEform = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemJoin = new ToolStripMenuItem();

		private ImageList toolbarImageList;//из MainForm, для согласования панелей меню

		private readonly ToolStripMenuItem toolStripMenuItemTiffAnnotations = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemShowNoteBar = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSetMarkerTiffAnnotation = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSetFrameTiffAnnotation = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSetSimpleTextTiffAnnotation = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSetTextWithBackgroundTiffAnnotation = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSetStamp = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSetDSP = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemHideAllTiffAnnotations = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemShowCurrentUserTiffAnnotationsOnly = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemShowAllTiffAnnotations = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripTiffAnnotationMemuSeparator = new ToolStripSeparator();

		private readonly ToolStrip tiffAnnotationBar = new ToolStrip();
		private readonly ToolStripButton toolStripButtonSetMarkerTiffAnnotation = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonSetFrameTiffAnnotation = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonSetSimpleTextTiffAnnotation = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonSetTextWithBackgroundTiffAnnotation = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonStamp = new ToolStripButton();
		private readonly ToolStripButton toolStripButtonDSP = new ToolStripButton();

		private readonly MenuStrip menuStrip1 = new MenuStrip();
		private readonly ToolStripMenuItem toolStripMenuItemDoc = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSave = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSavePart = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSaveSelected = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSaveStamp = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator11 = new ToolStripSeparator();
		private readonly ToolStripMenuItem toolStripMenuItemAddEform = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator12 = new ToolStripSeparator();
		private readonly ToolStripMenuItem toolStripMenuItemAddToWork = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemEditPlaces = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemEndWork = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator13 = new ToolStripSeparator();
		private	readonly ToolStripMenuItem toolStripMenuItemEditDesc = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemSpam = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator14 = new ToolStripSeparator();
		private readonly ToolStripMenuItem toolStripMenuItemProperties = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemCopyDocumentId = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemCopyDocumentName = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemCopyDocumentLink = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator15 = new ToolStripSeparator();
		private readonly ToolStripMenuItem toolStripMenuItemGotoPerson = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator16 = new ToolStripSeparator();
		private readonly ToolStripMenuItem menuItemSendEmailOfDocMenu = new ToolStripMenuItem();
		private readonly ToolStripMenuItem menuItemSaveToDiskOfDocMenu = new ToolStripMenuItem();
		private readonly ToolStripSeparator toolStripSeparator17 = new ToolStripSeparator();
		private readonly ToolStripMenuItem toolStripMenuItemDocPartDelete = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemDelFrom = new ToolStripMenuItem();
		private readonly ToolStripMenuItem toolStripMenuItemDelFromSearch = new ToolStripMenuItem();
		private readonly TableLayoutPanel tableLayoutPanel1 = new TableLayoutPanel();
		private readonly Lib.Win.Opinion.OpinionControl opinionControl = new Lib.Win.Opinion.OpinionControl();

		private readonly SynchronizedCollection<Keys> keyLocker = new SynchronizedCollection<Keys>();
		private readonly SynchronizedCollection<string> ignoreDocChanges = new SynchronizedCollection<string>();
		private readonly DocControl docControl = new DocControl();
		private DocumentModel documentModelCurrent = null;
		private readonly Context context;
		private readonly Common.ViewParameters _parameters;
		private readonly CommandManagement.CommandManager subCmdManager = new CommandManagement.CommandManager(); // подчиненый менеджер комманд +)
		private readonly Folder subLayout = AppEnvironment.Layout.Folders.Add("SubForm");// пункт в реестре

		private Lib.Win.Document.Objects.TmpFile tf = null;

		private bool stop;
		private int showMessageState;
		private int toolSelected;
		private bool showPushed;

		private Employee EmployeeCurrent => context is null || context.Emp is null ? AppEnvironment.CurEmp : context.Emp;
		public DocumentModel DocumentModelCurrent => documentModelCurrent;
		private int DocumentID => documentModelCurrent is null ? 0 : documentModelCurrent.DocumentID;
		private string FileName => documentModelCurrent?.FileNameCurrent;
		private string DocumentName => documentModelCurrent?.DocumentName;
		private SendRight SendRight =>
			documentModelCurrent is null || documentModelCurrent.SendRight is null ?
			SendRight.CanNone :
			(SendRight)documentModelCurrent.SendRight;

		public SubFormDialog(DocumentModel dm, Context context) 
		{
			this.documentModelCurrent = dm;
			this.context = context;

			if (dm is null || context is null)
			{
				return;
			}

			try
			{
				InitializeComponent();

				Slave.DoWork(InitializeCommandManager, null);
				LoadSize();
				LoadReg();
				LoadMenuImages();
				DocControlComponent.DocumentSaved += docComponent_DocumentSaved;
				TuneSubFormWithDocumentModel();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#region Load
		private void TuneSubFormWithDBDocument()
		{
			if (!documentModelCurrent.HasBeenTuned && !DocumentModelCurrent.IsTuning)
			{
				documentModelCurrent.Tune();
			}

			documentModelCurrent.StartDataBaseDocumentReceiverAsync(AppEnvironment.ConnectionStringDocument, AppEnvironment.SubscribeTable);
			documentModelCurrent.MessageReceivedEvent += GotDocumentChangeSafeThread;

			splitContainer.Panel2.Controls.Add(docControl);

			var isPrivate = Convert.ToInt32(AppEnvironment.DocData.GetField(AppEnvironment.DocData.ProtectedField, DocumentID)) is int i && i == 1;
			statusBarPanelProtected.Text = isPrivate ? (AppEnvironment.CurCultureInfo.TwoLetterISOLanguageName.Equals("ru") ? "Секретно" : "Private") : "";

			toolStripButtonSendDocumentFromArchive.Enabled = SendRight.HasFlag(SendRight.CanEmail) || SendRight.HasFlag(SendRight.CanDownload);
			toolStripButtonPrint.Enabled = SendRight.HasFlag(SendRight.CanPrint);
			statusBarPanelCount.Text = docControl.ImageCount.ToString();

			RefreshLinks();
		}

		private void TuneSubFormWithFile()
		{
			toolStripButtonLinks.Enabled = false;
			toolStripButtonProperty.Enabled = true;

			switch (this.context.Mode)
			{
				case Misc.ContextMode.FaxIn:
					int faxID = AppEnvironment.FaxData.GetFaxIDFromFileName(Path.GetFileNameWithoutExtension(FileName));

					if (faxID > 0)
					{
						docControl.CreateFaxInComponent(faxID);
					}
					else
					{
						docControl.SetNullComponent();
					}

					break;

				case Misc.ContextMode.FaxOut:
					faxID = AppEnvironment.FaxData.GetFaxIDFromFileName(Path.GetFileNameWithoutExtension(FileName));

					if (faxID > 0)
					{
						docControl.CreateFaxOutComponent(faxID);
					}
					else
					{
						docControl.SetNullComponent();
					}

					break;
			}

			splitContainer.SendToBack();

			var isReadOnly = documentModelCurrent.IsFileBytes || documentModelCurrent.IsFile && !DocumentEnvironment.IsAccessible(documentModelCurrent.FileNameCurrent);
			this.Text += isReadOnly ? " (" + AppEnvironment.StringResources.GetString("ReadOnly").Trim().ToLower() + ")" : "";

			toolStripSeparator3.Visible = toolStripButtonProperty.Available;
			toolStripButtonSendDocumentFromArchive.Enabled = SendRight.HasFlag(SendRight.CanEmail) || SendRight.HasFlag(SendRight.CanDownload); //Environment.CanOnlyEmailOnlyToNotEmployeesTheDoc(currentDocID);
																			    //toolStripComboBoxZoom.Text = zoom;
			statusBarPanelCount.Text = "1";
			toolStripMenuItemJoin.Enabled = false;
		}

		private void TuneSubFormWithFileBytes()
		{
			toolStripButtonLinks.Enabled = false;
			toolStripButtonProperty.Enabled = true;

			splitContainer.SendToBack();

			var isReadOnly = documentModelCurrent.IsFileBytes || documentModelCurrent.IsFile && !DocumentEnvironment.IsAccessible(documentModelCurrent.FileNameCurrent);
			this.Text += isReadOnly ? " (" + AppEnvironment.StringResources.GetString("ReadOnly").Trim().ToLower() + ")" : "";

			toolStripSeparator3.Visible = toolStripButtonProperty.Available;
			toolStripButtonSendDocumentFromArchive.Enabled = SendRight.HasFlag(SendRight.CanEmail) || SendRight.HasFlag(SendRight.CanDownload); //Environment.CanOnlyEmailOnlyToNotEmployeesTheDoc(currentDocID);
																			    //toolStripComboBoxZoom.Text = zoom;
			statusBarPanelCount.Text = "1";
			toolStripMenuItemJoin.Enabled = false;
		}

		private void TuneSubFormWithDocumentModel()
		{
			documentModelCurrent?.AddForm();

			if (documentModelCurrent.IsDBDocument)
			{
				TuneSubFormWithDBDocument();
			}
			else if (documentModelCurrent.IsFile)
			{
				TuneSubFormWithFile();
			}
			else if (documentModelCurrent.IsFileBytes)
			{
				TuneSubFormWithFileBytes();
			}

			docControl.SafeThreadInvoke(() => docControl.SetDocumentModelAsCurrent(documentModelCurrent));

			SetupSendDocumentsFromArchiveButtonsSafeThread();
		}

		private void SetupSendDocumentsFromArchiveButtonsSafeThread()
		{
			this.SafeThreadInvoke(() =>
			{
				if (SendRight.HasFlag(SendRight.CanEmail) && SendRight.HasFlag(SendRight.CanDownload))
				{
					this.menuItemSendEmailOfSendDocumentsOutButton.Click += EmailDocument;
					this.menuItemSaveToDiskOfSendDocumentsOutButton.Click += SaveToDiskDocument;
					this.toolStripButtonSendDocumentFromArchive.DropDownItems.Add(this.menuItemSendEmailOfSendDocumentsOutButton);
					this.toolStripButtonSendDocumentFromArchive.DropDownItems.Add(this.menuItemSaveToDiskOfSendDocumentsOutButton);
					this.toolStripButtonSendDocumentFromArchive.Click += ExpandOnClick;
					this.menuItemSendEmailOfDocMenu.Visible = true;
					this.menuItemSaveToDiskOfDocMenu.Visible = true;
				}
				else if (SendRight.HasFlag(SendRight.CanEmail))
				{
					this.toolStripButtonSendDocumentFromArchive.Click += EmailDocument;
					this.menuItemSaveToDiskOfDocMenu.Visible = false;
				}
				else if (SendRight.HasFlag(SendRight.CanDownload))
				{
					this.toolStripButtonSendDocumentFromArchive.Click += SaveToDiskDocument;
					this.menuItemSendEmailOfDocMenu.Visible = false;
				}
				else
				{
					this.toolStripButtonSendDocumentFromArchive.Visible = false;
					this.menuItemSaveToDiskOfDocMenu.Visible = false;
					this.menuItemSendEmailOfDocMenu.Visible = false;
					this.toolStripSeparator17.Visible = false;
				}
			});
		}

		private void AdjustPanelToolsHeightWithEditorPanelViewToolsHeight()
		{
			var heightButton = new Button()//для адаптации высоты панели к высоте DocControlImageEditor.FlowLayoutPanelViewTools
			{
				Height = docControl.DocControlImageEditor.FlowLayoutPanelViewTools.Height,
				Width = 1,
				BackColor = Color.Transparent,
				FlatStyle = FlatStyle.Flat,
				TabStop = false,
			};
			this.flowLayoutPanelTools.Controls.Add(heightButton);
			this.docControl.DocControlImageEditor.FlowLayoutPanelViewTools.Visible = false;
		}

		private void LoadReg()
		{
			try
			{
				// отображение панели превью
				if (AppEnvironment.Layout.Option("ShowPagesPanel") is IOption sppopt)
				{
					docControl.DocControlImageEditor.IsButtonShowThumbnailsOn = Convert.ToBoolean(sppopt.Value);
					sppopt.ValueChanged += ShowPagesPanel;
				}

				// отображение панели заметок
				if (AppEnvironment.Layout.Option("ShowNoteBar") is IOption snbopt)
				{
					bool show = Convert.ToBoolean(snbopt.Value);
					toolStripMenuItemShowNoteBar.Checked = show;
					tiffAnnotationBar.Visible = show;
					snbopt.ValueChanged += ShowNoteBar;
				}

				docControl.SplitterPlace = new Point(subLayout.LoadIntOption("SplitterY", docControl.SplitterPlace.X),
					subLayout.LoadIntOption("SplitterX", docControl.SplitterPlace.Y));

				string noUse = subLayout.LoadStringOption("noUsePagesPanel", false.ToString());
				bool noUsePagesPanel = noUse.ToLower().Trim() == "true" || noUse.Trim() == "1";
				
				if (noUsePagesPanel)
				{
					toolStripButtonWeb.Checked = docControl.ShowWebPanel;
					showMessageState = 0;
					showPushed = true;
				}
				else
				{
					var val = Convert.ToBoolean(subLayout.LoadStringOption("ShowWebPanel", docControl.ShowWebPanel.ToString()));
					docControl.ShowWebPanel = val;
					showMessageState = AppEnvironment.General.LoadIntOption("ShowInSubWindow", 0);
					showPushed = Convert.ToBoolean(AppEnvironment.General.LoadStringOption("ShowInSubWindowPushed", true.ToString()));
				}
				
				splitContainer.SplitterDistance = subLayout.LoadIntOption(splitContainer.Orientation == Orientation.Horizontal ? "SplitterDistanceHeight" : "SplitterDistanceWidth", 100);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void LoadSize()
		{
			Width = subLayout.LoadIntOption("Width", Width);
			Height = subLayout.LoadIntOption("Heigth", Height);

			if (this.IsHandleCreated)// && true.ToString().Equals(subLayout.LoadOption("Maximized", "False").Value, StringComparison.InvariantCultureIgnoreCase))
						 //WindowState = FormWindowState.Maximized;
			{
				var timer = new System.Timers.Timer(200);
				timer.AutoReset = false;
				timer.Elapsed += timer_Elapsed;
				timer.Start();

				void timer_Elapsed(object sender, ElapsedEventArgs e)
				{
					if (timer != null)
					{
						timer.Stop();
						timer.Elapsed -= new ElapsedEventHandler(timer_Elapsed);
						timer.Dispose();
					}

					this.BeginInvoke((MethodInvoker)(() =>
					{
						if (showMessageState > 0 && showPushed)
							LoadMessage();
						if (true.ToString().Equals(subLayout.LoadStringOption("Maximized", "False"), StringComparison.InvariantCultureIgnoreCase))
							WindowState = FormWindowState.Maximized;

						docControl.SplitterPlace = new Point(subLayout.LoadIntOption("SplitterY", docControl.SplitterPlace.X), subLayout.LoadIntOption("SplitterX", docControl.SplitterPlace.Y));
					}));
				}
			}
		}

		private void LoadMessage()
		{
			try
			{
				bool initGrid = (infoGrid == null);
				if (initGrid)
					infoGrid = new Grids.InfoGrid();

				((ISupportInitialize)(infoGrid)).BeginInit();
				SuspendLayout();

				if (initGrid)
				{
					infoGrid.MainForm = null;
					infoGrid.BackgroundColor = SystemColors.Window;
					infoGrid.DataMember = "";
					infoGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
					infoGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
				}

				if (splitContainer != null && splitContainer.Orientation == Orientation.Vertical)
					subLayout.OptionForced<int>("SplitterDistanceWidth").Value = splitContainer.SplitterDistance;
				if (splitContainer != null && splitContainer.Orientation == Orientation.Horizontal)
					subLayout.OptionForced<int>("SplitterDistanceHeight").Value = splitContainer.SplitterDistance;

				subLayout.Save();

				switch (showMessageState)
				{
					case 0:
						splitContainer.Orientation = Orientation.Vertical;
						splitContainer.Panel1Collapsed = true;
						splitContainer.Panel1.Controls.Remove(infoGrid);
						splitContainer.Panel1.Controls.Remove(docControl);
						splitContainer.Panel2.Controls.Remove(infoGrid);
						splitContainer.Panel2.Controls.Add(docControl);

						break;
					case 1:
						splitContainer.Orientation = Orientation.Vertical;
						splitContainer.Panel2.Controls.Remove(infoGrid);
						splitContainer.Panel1.Controls.Remove(docControl);
						splitContainer.Panel1Collapsed = false;
						splitContainer.Panel2Collapsed = false;
						splitContainer.Panel2.Controls.Add(docControl);
						splitContainer.Panel1.Controls.Add(infoGrid);
						break;
					case 2:
						splitContainer.Orientation = Orientation.Horizontal;
						splitContainer.Panel1.Controls.Remove(infoGrid);
						splitContainer.Panel2.Controls.Remove(docControl);
						splitContainer.Panel1Collapsed = false;
						splitContainer.Panel2Collapsed = false;
						splitContainer.Panel1.Controls.Add(docControl);
						splitContainer.Panel2.Controls.Add(infoGrid);
						break;
				}
				splitContainer.SplitterDistance = subLayout.LoadIntOption(splitContainer.Orientation == Orientation.Horizontal ? "SplitterDistanceHeight" : "SplitterDistanceWidth", 200);

				if (initGrid)
				{
					infoGrid.Dock = DockStyle.Fill;
					int infoGridHeight = subLayout.LoadIntOption("InfoGridHeight", 200);
					int infoGridWidth = subLayout.LoadIntOption("InfoGridWidth", 200);
					if (infoGridHeight > ClientSize.Height - docControl.VarListHeight - 100)
						infoGridHeight = ClientSize.Height - docControl.VarListHeight - 100;
					if (infoGridWidth > ClientSize.Width - 100)
						infoGridWidth = ClientSize.Width - 100;
					infoGrid.GridColor = infoGrid.BackgroundColor;
					infoGrid.ColumnHeadersDefaultCellStyle.ForeColor = SystemColors.ControlText;
					infoGrid.ImageTime = new DateTime(((0)));
					infoGrid.Location = new Point(0, 0);
					infoGrid.Name = "infoGrid";
					infoGrid.ReadOnly = true;
					infoGrid.RowHeadersVisible = false;
					infoGrid.DefaultCellStyle.SelectionBackColor = SystemColors.Highlight;
					infoGrid.DefaultCellStyle.SelectionForeColor = SystemColors.Window;
					infoGrid.Size = new Size(infoGridWidth, infoGridHeight);
					infoGrid.Style = null;
					infoGrid.TabIndex = 0;
				}

				((ISupportInitialize)(infoGrid)).EndInit();
				ResumeLayout(false);

				// инициализация инфогрида
				if (initGrid)
				{
					infoGrid.Init(AppEnvironment.Layout);
					infoGrid.LoadInfo(DocumentID);
				}
				else
					infoGrid.Invalidate();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		protected override void Dispose(bool disposing)
		{
			if (Disposing || IsDisposed)
			{
				return;
			}

			subCmdManager?.Dispose();
			
			if (disposing)
			{
				components?.Dispose();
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
			this.toolbarImageList = new ImageList(this.components); //из MainForm, для согласования панелей меню
			this.toolStripImageList = new ImageList(this.components);
			this.linkContextMenu = new ContextMenuStrip(this.components);

			this.toolStripContainer1.SuspendLayout();
			this.panelDoc.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.splitContainer)).BeginInit();
			this.splitContainer.SuspendLayout();
			this.toolStrip.SuspendLayout();
			((ISupportInitialize)this.statusBarPanelName).BeginInit();
			((ISupportInitialize)this.statusBarPanelCount).BeginInit();
			((ISupportInitialize)this.statusBarPanelPage).BeginInit();
			((ISupportInitialize)this.statusBarPanelProtected).BeginInit();
			((ISupportInitialize)this.statusBarPanelDSP).BeginInit();
			this.menuStrip1.SuspendLayout();
			this.tableLayoutPanel1.SuspendLayout();
			this.SuspendLayout();
			// 
			// toolStripContainer1
			// 
			resources.ApplyResources(this.toolStripContainer1, "toolStripContainer1");
			// 
			// toolStripContainer1.BottomToolStripPanel
			// 
			resources.ApplyResources(this.toolStripContainer1.BottomToolStripPanel, "toolStripContainer1.BottomToolStripPanel");
			// 
			// toolStripContainer1.ContentPanel
			// 
			resources.ApplyResources(this.toolStripContainer1.ContentPanel, "toolStripContainer1.ContentPanel");
			// 
			// toolStripContainer1.LeftToolStripPanel
			// 
			resources.ApplyResources(this.toolStripContainer1.LeftToolStripPanel, "toolStripContainer1.LeftToolStripPanel");
			this.toolStripContainer1.Name = "toolStripContainer1";
			// 
			// toolStripContainer1.RightToolStripPanel
			// 
			resources.ApplyResources(this.toolStripContainer1.RightToolStripPanel, "toolStripContainer1.RightToolStripPanel");
			// 
			// toolStripContainer1.TopToolStripPanel
			// 
			resources.ApplyResources(this.toolStripContainer1.TopToolStripPanel, "toolStripContainer1.TopToolStripPanel");
			// 
			// panelDoc
			// 
			resources.ApplyResources(this.panelDoc, "panelDoc");
			this.panelDoc.Controls.Add(this.splitContainer);
			this.panelDoc.Controls.Add(this.docControl);
			this.panelDoc.Name = "panelDoc";
			// 
			// splitContainer
			// 
			resources.ApplyResources(this.splitContainer, "splitContainer");
			this.splitContainer.Name = "splitContainer";
			// 
			// splitContainer.Panel1
			// 
			resources.ApplyResources(this.splitContainer.Panel1, "splitContainer.Panel1");
			this.splitContainer.Panel1Collapsed = true;
			// 
			// splitContainer.Panel2
			// 
			resources.ApplyResources(this.splitContainer.Panel2, "splitContainer.Panel2");
			// 
			// docControl
			// 
			resources.ApplyResources(this.docControl, "docControl");
			this.docControl.AlwaysShow = true;
			this.docControl.Cursor = System.Windows.Forms.Cursors.WaitCursor;
			this.docControl.SetDocumentModelAsCurrent(null);
			this.docControl.SetTiffAnnotationOiGroupCurrentUser(EmployeeCurrent.ShortName);
			this.docControl.EmpName = null;
			this.docControl.SetImageID(-1);
			this.docControl.IsMain = false;
			this.docControl.Name = "docControl";
			this.docControl.PersonParamStr = "clid=4&return=1";
			this.docControl.ShowWebPanel = false;
			this.docControl.SplitterPlace = new System.Drawing.Point(200, 61);
			this.docControl.Subscribe = new System.Guid("00000000-0000-0000-0000-000000000000");
			this.docControl.WatchOnFile = context?.Mode == Misc.ContextMode.SystemFolder;
			this.docControl.VarListIndexChange += docControl_VarListIndexChange;
			this.docControl.PageChanged += docControl_PageChanged;
			this.docControl.DocChanged += docControl_DocChanged;
			this.docControl.LoadComplete += docControl_LoadComplete;
			this.docControl.ImageSigned += docControl_ImageSigned;
			this.docControl.SaveToFileEvent += SaveToDiskDocument;
			this.docControl.SendByEmailEvent += EmailDocument;
			//
			// docControl.DocControlImageEditor
			//
			this.docControl.DocControlImageEditor.TiffAnnotationEvent += BuildTiffAnnotationOiGroupMenuItems;
			this.docControl.DocControlImageEditor.AfterChangeCurrentPageModel += AdjustPageOiTags;
			this.docControl.DocControlImageEditor.AfterChangeCurrentImageModel += AfterChangeCurrentImageModel;
			this.docControl.DocControlImageEditor.RegisterNewUndoObject += RegisterNewUndoObject;
			this.docControl.DocControlImageEditor.SetStamp += ReleaseStumpButtons;
			this.docControl.DocControlImageEditor.ButtonShowThumbnailsClicked += SaveShowThumbnailsOption;
			// 
			// toolStrip
			// 
			this.toolStrip.Name = "toolStrip";
			this.toolStrip.LayoutStyle = ToolStripLayoutStyle.Flow;
			this.toolStrip.RenderMode = ToolStripRenderMode.ManagerRenderMode;
			this.toolStrip.Renderer = new NoBorderToolStripSystemRenderer();
			this.toolStrip.BackColor = SystemColors.Control;
			this.toolStrip.Margin = new Padding(0, 5, 0, 0);
			this.toolStrip.AllowItemReorder = true;
			this.toolStrip.ImageList = this.toolStripImageList;
			this.toolStrip.Items.AddRange(new ToolStripItem[] 
			{
				this.toolStripButtonReturn,
				this.toolStripSeparator1,
				this.toolStripButtonProperty,
				this.toolStripButtonSave,
				this.toolStripButtonSavePart,
				this.toolStripButtonSaveSelected,
				this.toolStripSeparator3,
				this.toolStripButtonWeb,
				this.toolStripSplitButtonMessage,
				this.toolStripSeparator4,
				this.toolStripButtonPrint,
				this.toolStripButtonSendMessage,
				this.toolStripButtonSendDocumentFromArchive,
				this.toolStripSeparator8,
				this.toolStripButtonLinks
			});
			// 
			// toolStripImageList
			// 
			this.toolStripImageList.ImageStream = ((System.Windows.Forms.ImageListStreamer)(resources.GetObject("toolStripImageList.ImageStream")));
			this.toolStripImageList.TransparentColor = System.Drawing.SystemColors.Control;
			this.toolStripImageList.Images.SetKeyName(0, "");
			this.toolStripImageList.Images.SetKeyName(1, "");
			this.toolStripImageList.Images.SetKeyName(2, "");
			this.toolStripImageList.Images.SetKeyName(3, "");
			this.toolStripImageList.Images.SetKeyName(4, "");
			this.toolStripImageList.Images.SetKeyName(5, "");
			this.toolStripImageList.Images.SetKeyName(6, "");
			this.toolStripImageList.Images.SetKeyName(7, "");
			this.toolStripImageList.Images.SetKeyName(8, "");
			this.toolStripImageList.Images.SetKeyName(9, "");
			this.toolStripImageList.Images.SetKeyName(10, "");
			this.toolStripImageList.Images.SetKeyName(11, "");
			this.toolStripImageList.Images.SetKeyName(12, "");
			this.toolStripImageList.Images.SetKeyName(13, "");
			this.toolStripImageList.Images.SetKeyName(14, "");
			this.toolStripImageList.Images.SetKeyName(15, "");
			this.toolStripImageList.Images.SetKeyName(16, "");
			this.toolStripImageList.Images.SetKeyName(17, "");
			this.toolStripImageList.Images.SetKeyName(18, "");
			this.toolStripImageList.Images.SetKeyName(19, "");
			this.toolStripImageList.Images.SetKeyName(20, "");
			this.toolStripImageList.Images.SetKeyName(21, "");
			this.toolStripImageList.Images.SetKeyName(22, "Arrow.gif");
			this.toolStripImageList.Images.SetKeyName(23, "stamp.png");
			this.toolStripImageList.Images.SetKeyName(24, "");
			this.toolStripImageList.Images.SetKeyName(25, "ДСП.png");
			// 
			// toolbarImageList -- из MainForm, чтобы синхронизировать панели меню
			// 
			this.toolbarImageList.ImageStream = (ImageListStreamer)resources.GetObject("toolbarImageList.ImageStream");
			this.toolbarImageList.TransparentColor = SystemColors.Control;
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
			// toolStripButtonReturn
			// 
			resources.ApplyResources(this.toolStripButtonReturn, "toolStripButtonReturn");
			this.toolStripButtonReturn.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.toolStripButtonReturn.Name = "toolStripButtonReturn";
			this.toolStripButtonReturn.Click += new System.EventHandler(this.toolStripMenuItemToMain_Click);
			// 
			// toolStripSeparator1
			// 
			resources.ApplyResources(this.toolStripSeparator1, "toolStripSeparator1");
			this.toolStripSeparator1.Name = "toolStripSeparator1";
			// 
			// toolStripButtonProperty
			// 
			resources.ApplyResources(this.toolStripButtonProperty, "toolStripButtonProperty");
			this.toolStripButtonProperty.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonProperty.Name = "toolStripButtonProperty";
			this.toolStripButtonProperty.Click += toolStripButtonProperty_Click;
			// 
			// toolStripButtonSave
			// 
			resources.ApplyResources(this.toolStripButtonSave, "toolStripButtonSave");
			this.toolStripButtonSave.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonSave.Name = "toolStripButtonSave";
			this.toolStripButtonSave.Click += toolStripButtonSave_Click;
			// 
			// toolStripButtonSavePart
			// 
			resources.ApplyResources(this.toolStripButtonSavePart, "toolStripButtonSavePart");
			this.toolStripButtonSavePart.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonSavePart.Name = "toolStripButtonSavePart";
			// 
			// toolStripButtonSaveSelected
			// 
			resources.ApplyResources(this.toolStripButtonSaveSelected, "toolStripButtonSaveSelected");
			this.toolStripButtonSaveSelected.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonSaveSelected.Name = "toolStripButtonSaveSelected";
			// 
			// toolStripSeparator3
			// 
			resources.ApplyResources(this.toolStripSeparator3, "toolStripSeparator3");
			this.toolStripSeparator3.Name = "toolStripSeparator3";
			// 
			// toolStripButtonWeb
			// 
			resources.ApplyResources(this.toolStripButtonWeb, "toolStripButtonWeb");
			this.toolStripButtonWeb.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.toolStripButtonWeb.Name = "toolStripButtonWeb";
			// 
			// toolStripSplitButtonMessage
			// 
			resources.ApplyResources(this.toolStripSplitButtonMessage, "toolStripSplitButtonMessage");
			this.toolStripSplitButtonMessage.Checked = false;
			this.toolStripSplitButtonMessage.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripSplitButtonMessage.DropDownItems.AddRange(new ToolStripItem[] 
			{
				this.ToolStripMenuItemNewWindow,
				this.ToolStripMenuItemLeft,
				this.ToolStripMenuItemBottom
			});
			this.toolStripSplitButtonMessage.Name = "toolStripSplitButtonMessage";
			this.toolStripSplitButtonMessage.Tag = "Отобразить сообщения по документу";
			// 
			// ToolStripMenuItemNewWindow
			// 
			resources.ApplyResources(this.ToolStripMenuItemNewWindow, "ToolStripMenuItemNewWindow");
			this.ToolStripMenuItemNewWindow.Name = "ToolStripMenuItemNewWindow";
			this.ToolStripMenuItemNewWindow.Click += toolStripMenuItemNewWindow_Click;
			// 
			// ToolStripMenuItemLeft
			// 
			resources.ApplyResources(this.ToolStripMenuItemLeft, "ToolStripMenuItemLeft");
			this.ToolStripMenuItemLeft.Name = "ToolStripMenuItemLeft";
			this.ToolStripMenuItemLeft.Click += toolStripMenuItemLeft_Click;
			// 
			// ToolStripMenuItemBottom
			// 
			resources.ApplyResources(this.ToolStripMenuItemBottom, "ToolStripMenuItemBottom");
			this.ToolStripMenuItemBottom.Name = "ToolStripMenuItemBottom";
			this.ToolStripMenuItemBottom.Click += toolStripMenuItemBottom_Click;
			// 
			// toolStripSeparator4
			// 
			resources.ApplyResources(this.toolStripSeparator4, "toolStripSeparator4");
			this.toolStripSeparator4.Name = "toolStripSeparator4";
			// 
			// toolStripButtonPrint
			// 
			resources.ApplyResources(this.toolStripButtonPrint, "toolStripButtonPrint");
			this.toolStripButtonPrint.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonPrint.DropDownItems.AddRange(new ToolStripItem[] 
			{
				this.toolStripMenuItemPrintImage,
				this.toolStripMenuItemPrintDoc
			});
			this.toolStripButtonPrint.Name = "toolStripButtonPrint";
			// 
			// ToolStripMenuItemPrintImage
			// 
			resources.ApplyResources(this.toolStripMenuItemPrintImage, "ToolStripMenuItemPrintImage");
			this.toolStripMenuItemPrintImage.Name = "ToolStripMenuItemPrintImage";
			// 
			// ToolStripMenuItemPrintDoc
			// 
			resources.ApplyResources(this.toolStripMenuItemPrintDoc, "ToolStripMenuItemPrintDoc");
			this.toolStripMenuItemPrintDoc.Name = "ToolStripMenuItemPrintDoc";
			// 
			// toolStripButtonSendMessage
			// 
			resources.ApplyResources(this.toolStripButtonSendMessage, "toolStripButtonSendMessage");
			this.toolStripButtonSendMessage.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.toolStripButtonSendMessage.Name = "toolStripButtonSendMessage";
			//
			// menuItemSendEmailOfSendDocumentsOutButton
			//
			this.menuItemSendEmailOfSendDocumentsOutButton.Text = resources.GetString("SendDocumentsByEmail");
			//
			// menuItemSaveToDiskOfSendDocumentsOutButton
			//
			this.menuItemSaveToDiskOfSendDocumentsOutButton.Text = resources.GetString("SaveDocumentsToDisk");
			// 
			// toolStripButtonSendDocumentFromArchive
			// 
			resources.ApplyResources(this.toolStripButtonSendDocumentFromArchive, "toolStripButtonSendDocumentFromArchive");
			this.toolStripButtonSendDocumentFromArchive.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Image;
			this.toolStripButtonSendDocumentFromArchive.Name = "toolStripButtonSendDocumentFromArchive";
			// 
			// toolStripSeparator8
			// 
			resources.ApplyResources(this.toolStripSeparator8, "toolStripSeparator8");
			this.toolStripSeparator8.Name = "toolStripSeparator8";
			// 
			// toolStripButtonLinks
			// 
			resources.ApplyResources(this.toolStripButtonLinks, "toolStripButtonLinks");
			this.toolStripButtonLinks.Alignment = ToolStripItemAlignment.Right;
			this.toolStripButtonLinks.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonLinks.Name = "toolStripButtonLinks";
			this.toolStripButtonLinks.Enabled = documentModelCurrent.HasDocLinks;
			this.toolStripButtonLinks.Click += toolStripButtonLinks_Click;
			// 
			// sBPName
			// 
			resources.ApplyResources(this.statusBarPanelName, "sBPName");
			// 
			// sBPCount
			// 
			resources.ApplyResources(this.statusBarPanelCount, "sBPCount");
			// 
			// sBPPage
			// 
			resources.ApplyResources(this.statusBarPanelPage, "sBPPage");
			this.statusBarPanelPage.AutoSize = StatusBarPanelAutoSize.Contents;
			// 
			// statusBar
			// 
			resources.ApplyResources(this.statusBar, "statusBar");
			this.statusBar.Name = "statusBar";
			this.statusBar.Panels.AddRange(new StatusBarPanel[] 
			{
				this.statusBarPanelName,
				this.statusBarPanelProtected,
				this.statusBarPanelDSP,
				this.statusBarPanelCount,
				this.statusBarPanelPage
			});
			this.statusBar.ShowPanels = true;
			// 
			// statusBarPanelProtected
			// 
			resources.ApplyResources(this.statusBarPanelProtected, "statusBarPanelProtected");
			// 
			// statusBarPanelDSP
			// 
			resources.ApplyResources(this.statusBarPanelDSP, "statusBarPanelDSP");
			// 
			// linkContextMenu
			// 
			resources.ApplyResources(this.linkContextMenu, "linkContextMenu");
			this.linkContextMenu.Name = "linkContextMenu";
			// 
			// mIMain
			// 
			resources.ApplyResources(this.mIMain, "mIMain");
			this.mIMain.MergeIndex = 0;
			this.mIMain.Name = "mIMain";
			// 
			// mIArchive
			// 
			resources.ApplyResources(this.mIArchive, "mIArchive");
			this.mIArchive.MergeIndex = 1;
			this.mIArchive.Name = "mIArchive";
			// 
			// toolStripSeparator10
			// 
			resources.ApplyResources(this.toolStripSeparator10, "toolStripSeparator10");
			this.toolStripSeparator10.Name = "toolStripSeparator10";
			// 
			// toolStripMenuItemNewDocEform
			// 
			resources.ApplyResources(this.toolStripMenuItemNewDocEform, "toolStripMenuItemNewDocEform");
			this.toolStripMenuItemNewDocEform.Name = "toolStripMenuItemNewDocEform";
			this.toolStripMenuItemNewDocEform.Click += toolStripMenuItemNewDocEform_Click;
			// 
			// toolStripMenuItemScanDocImage
			// 
			resources.ApplyResources(this.toolStripMenuItemScanDocImage, "toolStripMenuItemScanDocImage");
			this.toolStripMenuItemScanDocImage.Name = "toolStripMenuItemScanDocImage";
			this.toolStripMenuItemScanDocImage.Click += toolStripMenuItemScanDocImage_Click;
			// 
			// toolStripMenuItemAddImage
			// 
			this.toolStripMenuItemAddImage.Name = "toolStripMenuItemAddImage";
			this.toolStripMenuItemAddImage.Text = AppEnvironment.StringResources.GetString("DocGrid.Styles.DBDocsStyle.Message13") + "...";
			this.toolStripMenuItemAddImage.Click += toolStripMenuItemAddImage_Click;
			// 
			// toolStripMenuItemLinkEform
			// 
			resources.ApplyResources(this.toolStripMenuItemLinkEform, "toolStripMenuItemLinkEform");
			this.toolStripMenuItemLinkEform.Name = "toolStripMenuItemLinkEform";
			this.toolStripMenuItemLinkEform.Text = AppEnvironment.StringResources.GetString("DocGrid.Styles.DBDocsStyle.Message2") + "...";
			// 
			// toolStripMenuItemJoin
			// 
			resources.ApplyResources(this.toolStripMenuItemJoin, "toolStripMenuItemJoin");
			this.toolStripMenuItemJoin.DisplayStyle = ToolStripItemDisplayStyle.Text;
			this.toolStripMenuItemJoin.DropDownItems.AddRange(new ToolStripItem[] 
			{
				this.mIMain,
				this.mIArchive
			});
			this.toolStripMenuItemJoin.Name = "toolStripMenuItemJoin";
			this.toolStripMenuItemJoin.DropDownOpening += toolStripButtonJoin_DropDownOpening;
			this.toolStripMenuItemJoin.Click += toolStripButtonJoin_Click;
			// 
			// menuStrip1
			// 
			this.menuStrip1.Name = "menuStrip1";
			this.menuStrip1.TabIndex = 5;
			//this.menuStrip1.Size = new Size(656, 24);
			this.menuStrip1.RenderMode = ToolStripRenderMode.Professional;
			this.menuStrip1.Renderer = 
				new ToolStripProfessionalRenderer(new NoGradientProfessionalColors(Color.Empty));
			this.menuStrip1.BackColor = Color.White;
			this.menuStrip1.ShowItemToolTips = true;
			this.menuStrip1.ImageList = this.toolStripImageList;
			this.menuStrip1.Items.AddRange(new ToolStripItem[] 
			{
				this.toolStripMenuItemDoc,
				this.toolStripMenuItemTiffAnnotations,
				this.toolStripMenuItemJoin
			});
			// 
			// toolStripButtonSetMarkerAnnotation
			// 
			this.toolStripButtonSetMarkerTiffAnnotation.Name = "markerButton";
			this.toolStripButtonSetMarkerTiffAnnotation.ToolTipText = resources.GetString("setMarkerTiffAnnotation");
			this.toolStripButtonSetMarkerTiffAnnotation.ImageIndex = 27;
			// 
			// toolStripButtonSetFrameAnnotation
			// 
			this.toolStripButtonSetFrameTiffAnnotation.Name = "toolStripButtonSetFrameTiffAnnotation";
			this.toolStripButtonSetFrameTiffAnnotation.ToolTipText = 
				resources.GetString("setFrameTiffAnnotation");
			this.toolStripButtonSetFrameTiffAnnotation.ImageIndex = 28;
			// 
			// toolStripButtonSetSimpleTextAnnotation
			// 
			this.toolStripButtonSetSimpleTextTiffAnnotation.Name = "toolStripButtonSetSimpleTextTiffAnnotation";
			this.toolStripButtonSetSimpleTextTiffAnnotation.ToolTipText = 
				resources.GetString("setSimpleTextTiffAnnotation");
			this.toolStripButtonSetSimpleTextTiffAnnotation.ImageIndex = 29;
			// 
			// toolStripButtonSetTextWithBackgroundAnnotation
			// 
			this.toolStripButtonSetTextWithBackgroundTiffAnnotation.Name = "toolStripButtonSetTextWithBackgroundTiffAnnotation";
			this.toolStripButtonSetTextWithBackgroundTiffAnnotation.ToolTipText = 
				resources.GetString("setTextWithBackgroundTiffAnnotation");
			this.toolStripButtonSetTextWithBackgroundTiffAnnotation.ImageIndex = 30;
			// 
			// toolStripButtonStamp
			// 
			this.toolStripButtonStamp.Name = "toolStripButtonStamp";
			this.toolStripButtonStamp.ToolTipText = resources.GetString("setStamp");
			this.toolStripButtonStamp.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonStamp.ImageIndex = 46;
			this.toolStripButtonStamp.Size = new Size(23, 20);
			// 
			// toolStripButtonDSP
			// 
			this.toolStripButtonDSP.Name = "toolStripButtonDSP";
			this.toolStripButtonDSP.ToolTipText = resources.GetString("setDSP");
			this.toolStripButtonDSP.DisplayStyle = ToolStripItemDisplayStyle.Image;
			this.toolStripButtonDSP.ImageIndex = 47;
			this.toolStripButtonDSP.ImageTransparentColor = Color.Magenta;
			this.toolStripButtonDSP.Size = new Size(23, 20);
			//
			// annotationBar
			//
			this.tiffAnnotationBar.Name = "tiffAnnotationBar";
			this.tiffAnnotationBar.LayoutStyle = ToolStripLayoutStyle.Flow;
			this.tiffAnnotationBar.RenderMode = ToolStripRenderMode.Professional;
			this.tiffAnnotationBar.BackColor = SystemColors.Control;
			this.tiffAnnotationBar.Margin = new Padding(0, 5, 0, 0);
			this.tiffAnnotationBar.TabIndex = 0;
			this.tiffAnnotationBar.ImageList = this.toolbarImageList;
			this.tiffAnnotationBar.Items.AddRange(
			[
				this.toolStripButtonSetMarkerTiffAnnotation,
				this.toolStripButtonSetFrameTiffAnnotation,
				this.toolStripButtonSetSimpleTextTiffAnnotation,
				this.toolStripButtonSetTextWithBackgroundTiffAnnotation,
				this.toolStripButtonStamp,
				this.toolStripButtonDSP,
			]);

			this.toolStripMenuItemShowNoteBar.Text = resources.GetString("showTiffAnnotationBar");
			this.toolStripMenuItemShowNoteBar.Click += MenuShowNoteBar_Click;
			// 
			// toolStripMenuItemSetMarkerAnnotation
			// 
			this.toolStripMenuItemSetMarkerTiffAnnotation.Text = resources.GetString("setMarkerTiffAnnotation");
			// 
			// toolStripMenuItemSetFrameAnnotation
			// 
			this.toolStripMenuItemSetFrameTiffAnnotation.Text = 
				resources.GetString("setFrameTiffAnnotation");
			// 
			// toolStripMenuItemSetSimpleTextAnnotation
			// 
			this.toolStripMenuItemSetSimpleTextTiffAnnotation.Text = 
				resources.GetString("setSimpleTextTiffAnnotation");
			// 
			// toolStripMenuItemSetTextWithBackgroundAnnotation
			// 
			this.toolStripMenuItemSetTextWithBackgroundTiffAnnotation.Text = 
				resources.GetString("setTextWithBackgroundTiffAnnotation");
			//
			// toolStripMenuItemSetStamp
			// 
			this.toolStripMenuItemSetStamp.Text = resources.GetString("setStamp");
			// 
			// toolStripMenuItemSetDSP
			// 
			this.toolStripMenuItemSetDSP.Text = resources.GetString("setDSP");
			// 
			// toolStripMenuItemHideAllAnnotations
			// 
			this.toolStripMenuItemHideAllTiffAnnotations.Text = 
				resources.GetString("hideAllTiffAnnotations");
			// 
			// toolStripMenuItemShowCurrentUserAnnotationsOnly
			// 
			this.toolStripMenuItemShowCurrentUserTiffAnnotationsOnly.Text = 
				resources.GetString("showCurrentUserTiffAnnotationsOnly");
			// 
			// toolStripMenuItemShowAllAnnotations
			// 
			this.toolStripMenuItemShowAllTiffAnnotations.Text = 
				resources.GetString("showAllTiffAnnotations");
			//
			// toolStripMenuItemAnnotations
			//
			this.toolStripMenuItemTiffAnnotations.Text = resources.GetString("tiffAnnotationsMenuTitle");
			this.toolStripMenuItemTiffAnnotations.DropDownItems.AddRange(
			[
				this.toolStripMenuItemShowNoteBar,
				new ToolStripSeparator(),
				this.toolStripMenuItemSetMarkerTiffAnnotation,
				this.toolStripMenuItemSetFrameTiffAnnotation,
				this.toolStripMenuItemSetSimpleTextTiffAnnotation,
				this.toolStripMenuItemSetTextWithBackgroundTiffAnnotation,
				new ToolStripSeparator(),
				this.toolStripMenuItemSetStamp,
				this.toolStripMenuItemSetDSP,
				new ToolStripSeparator(),
				this.toolStripMenuItemHideAllTiffAnnotations,
				this.toolStripMenuItemShowCurrentUserTiffAnnotationsOnly,
				this.toolStripMenuItemShowAllTiffAnnotations,
				this.toolStripTiffAnnotationMemuSeparator
			]);
			// 
			// toolStripMenuItemDoc
			// 
			resources.ApplyResources(this.toolStripMenuItemDoc, "toolStripMenuItemDoc");
			this.toolStripMenuItemDoc.DropDownItems.AddRange(new ToolStripItem[] 
			{
				this.toolStripMenuItemNewDocEform,
				this.toolStripMenuItemScanDocImage,
				this.toolStripMenuItemAddImage,
				this.toolStripMenuItemLinkEform,
				this.toolStripSeparator10,
				this.toolStripMenuItemSave,
				this.toolStripMenuItemSavePart,
				this.toolStripMenuItemSaveSelected,
				this.toolStripMenuItemSaveStamp,
				this.toolStripSeparator11,
				this.toolStripMenuItemAddEform,
				this.toolStripSeparator12,
				this.toolStripMenuItemAddToWork,
				this.toolStripMenuItemEditPlaces,
				this.toolStripMenuItemEndWork,
				this.toolStripSeparator13,
				this.toolStripMenuItemEditDesc,
				this.toolStripMenuItemSpam,
				this.toolStripSeparator14,
				this.toolStripMenuItemProperties,
				this.toolStripMenuItemCopyDocumentId,
				this.toolStripMenuItemCopyDocumentName,
				this.toolStripMenuItemCopyDocumentLink,
				this.toolStripSeparator15,
				this.toolStripMenuItemGotoPerson,
				this.toolStripSeparator16,
				this.menuItemSendEmailOfDocMenu,
				this.menuItemSaveToDiskOfDocMenu,
				this.toolStripSeparator17,
				this.toolStripMenuItemDocPartDelete,
				this.toolStripMenuItemDelFrom,
				this.toolStripMenuItemDelFromSearch
			});
			this.toolStripMenuItemDoc.Name = "toolStripMenuItemDoc";
			this.toolStripMenuItemDoc.DropDownOpening += toolStripMenuItemDoc_DropDownOpening;
			// 
			// toolStripMenuItemSave
			// 
			resources.ApplyResources(this.toolStripMenuItemSave, "toolStripMenuItemSave");
			this.toolStripMenuItemSave.Name = "toolStripMenuItemSave";
			this.toolStripMenuItemSave.Click += toolStripButtonSave_Click;
			// 
			// toolStripMenuItemSavePart
			// 
			resources.ApplyResources(this.toolStripMenuItemSavePart, "toolStripMenuItemSavePart");
			this.toolStripMenuItemSavePart.Name = "toolStripMenuItemSavePart";
			// 
			// toolStripMenuItemSaveSelected
			// 
			resources.ApplyResources(this.toolStripMenuItemSaveSelected, "toolStripMenuItemSaveSelected");
			this.toolStripMenuItemSaveSelected.Name = "toolStripMenuItemSaveSelected";
			// 
			// toolStripMenuItemSaveStamp
			// 
			resources.ApplyResources(this.toolStripMenuItemSaveStamp, "toolStripMenuItemSaveStamp");
			this.toolStripMenuItemSaveStamp.Name = "toolStripMenuItemSaveStamp";
			this.toolStripMenuItemSaveStamp.Enabled = DocumentEnvironment.IsDomainAdmin();
			this.toolStripMenuItemSaveStamp.Click += toolStripMenuItemSaveStamp_Click;
			// 
			// toolStripSeparator11
			// 
			resources.ApplyResources(this.toolStripSeparator11, "toolStripSeparator11");
			this.toolStripSeparator11.Name = "toolStripSeparator11";
			// 
			// toolStripMenuItemAddEform
			// 
			resources.ApplyResources(this.toolStripMenuItemAddEform, "toolStripMenuItemAddEform");
			this.toolStripMenuItemAddEform.Name = "toolStripMenuItemAddEform";
			this.toolStripMenuItemAddEform.Click += toolStripMenuItemAddEform_Click;
			// 
			// toolStripSeparator12
			// 
			resources.ApplyResources(this.toolStripSeparator12, "toolStripSeparator12");
			this.toolStripSeparator12.Name = "toolStripSeparator12";
			// 
			// toolStripMenuItemAddToWork
			// 
			resources.ApplyResources(this.toolStripMenuItemAddToWork, "toolStripMenuItemAddToWork");
			this.toolStripMenuItemAddToWork.Name = "toolStripMenuItemAddToWork";
			this.toolStripMenuItemAddToWork.Click += toolStripMenuItemAddToWork_Click;
			// 
			// toolStripMenuItemEditPlaces
			// 
			resources.ApplyResources(this.toolStripMenuItemEditPlaces, "toolStripMenuItemEditPlaces");
			this.toolStripMenuItemEditPlaces.Name = "toolStripMenuItemEditPlaces";
			this.toolStripMenuItemEditPlaces.Click += toolStripMenuItemAddToWork_Click;
			// 
			// toolStripMenuItemEndWork
			// 
			resources.ApplyResources(this.toolStripMenuItemEndWork, "toolStripMenuItemEndWork");
			this.toolStripMenuItemEndWork.Name = "toolStripMenuItemEndWork";
			this.toolStripMenuItemEndWork.Click += toolStripMenuItemEndWork_Click;
			// 
			// toolStripSeparator13
			// 
			resources.ApplyResources(this.toolStripSeparator13, "toolStripSeparator13");
			this.toolStripSeparator13.Name = "toolStripSeparator13";
			// 
			// toolStripMenuItemEditDesc
			// 
			resources.ApplyResources(this.toolStripMenuItemEditDesc, "toolStripMenuItemEditDesc");
			this.toolStripMenuItemEditDesc.Name = "toolStripMenuItemEditDesc";
			this.toolStripMenuItemEditDesc.Click += toolStripMenuItemEditDesc_Click;
			// 
			// toolStripMenuItemSpam
			// 
			resources.ApplyResources(this.toolStripMenuItemSpam, "toolStripMenuItemSpam");
			this.toolStripMenuItemSpam.Name = "toolStripMenuItemSpam";
			this.toolStripMenuItemSpam.Click += toolStripMenuItemSpam_Click;
			// 
			// toolStripSeparator14
			// 
			resources.ApplyResources(this.toolStripSeparator14, "toolStripSeparator14");
			this.toolStripSeparator14.Name = "toolStripSeparator14";
			// 
			// toolStripMenuItemProperties
			// 
			resources.ApplyResources(this.toolStripMenuItemProperties, "toolStripMenuItemProperties");
			this.toolStripMenuItemProperties.Name = "toolStripMenuItemProperties";
			this.toolStripMenuItemProperties.Click += toolStripButtonProperty_Click;
			// 
			// toolStripMenuItemProperties
			// 
			resources.ApplyResources(this.toolStripMenuItemProperties, "toolStripMenuItemProperties");
			this.toolStripMenuItemProperties.Name = "toolStripMenuItemProperties";
			this.toolStripMenuItemProperties.Click += toolStripButtonProperty_Click;
			// 
			// toolStripMenuItemCopyDocumentId
			// 
			this.toolStripMenuItemCopyDocumentId.Name = "toolStripMenuItemCopyDocumentId";
			this.toolStripMenuItemCopyDocumentId.Text = AppEnvironment.StringResources.GetString("CopyDocumentId");
			this.toolStripMenuItemCopyDocumentId.Visible = documentModelCurrent is not null && documentModelCurrent.IsDBDocument;
			this.toolStripMenuItemCopyDocumentId.Click += (o, e) => 
				Clipboard.SetText($"{documentModelCurrent?.DocumentID}");
			// 
			// toolStripMenuItemCopyDocumentName
			// 
			this.toolStripMenuItemCopyDocumentName.Name = "toolStripMenuItemCopyDocumentName";
			this.toolStripMenuItemCopyDocumentName.Text = AppEnvironment.StringResources.GetString("CopyDocumentName");
			this.toolStripMenuItemCopyDocumentName.Visible = documentModelCurrent is not null && documentModelCurrent.IsDBDocument;
			this.toolStripMenuItemCopyDocumentName.Click += (o, e) =>
				Clipboard.SetText(documentModelCurrent?.DocumentName);
			// 
			// toolStripMenuItemCopyDocumentName
			// 
			this.toolStripMenuItemCopyDocumentLink.Name = "toolStripMenuItemCopyDocumentLink";
			this.toolStripMenuItemCopyDocumentLink.Text = AppEnvironment.StringResources.GetString("CopyDocumentLink");
			this.toolStripMenuItemCopyDocumentLink.Visible = documentModelCurrent is not null && documentModelCurrent.IsDBDocument;
			this.toolStripMenuItemCopyDocumentLink.Click += CopyDocumentLinkToClipboard;
			// 
			// toolStripSeparator15
			// 
			resources.ApplyResources(this.toolStripSeparator15, "toolStripSeparator15");
			this.toolStripSeparator15.Name = "toolStripSeparator15";
			// 
			// toolStripMenuItemGotoPerson
			// 
			resources.ApplyResources(this.toolStripMenuItemGotoPerson, "toolStripMenuItemGotoPerson");
			this.toolStripMenuItemGotoPerson.Name = "toolStripMenuItemGotoPerson";
			// 
			// toolStripSeparator16
			// 
			resources.ApplyResources(this.toolStripSeparator16, "toolStripSeparator16");
			this.toolStripSeparator16.Name = "toolStripSeparator16";
			//
			// menuItemSendEmailOfDocMenu
			//
			this.menuItemSendEmailOfDocMenu.Text = resources.GetString("SendDocumentsByEmail");
			this.menuItemSendEmailOfDocMenu.Click += EmailDocument;
			//
			// menuItemSaveToDiskOfDocMenu
			//
			this.menuItemSaveToDiskOfDocMenu.Text = resources.GetString("SaveDocumentsToDisk");
			this.menuItemSaveToDiskOfDocMenu.Click += SaveToDiskDocument;
			// 
			// toolStripSeparator17
			// 
			resources.ApplyResources(this.toolStripSeparator17, "toolStripSeparator16");
			this.toolStripSeparator17.Name = "toolStripSeparator17";
			// 
			// toolStripMenuItemDocPartDelete
			// 
			resources.ApplyResources(this.toolStripMenuItemDocPartDelete, "toolStripMenuItemDocPartDelete");
			this.toolStripMenuItemDocPartDelete.Name = "toolStripMenuItemDocPartDelete";
			this.toolStripMenuItemDocPartDelete.Click += toolStripMenuItemDocPartDelete_Click;
			// 
			// toolStripMenuItemDelFrom
			// 
			resources.ApplyResources(this.toolStripMenuItemDelFrom, "toolStripMenuItemDelFrom");
			this.toolStripMenuItemDelFrom.Name = "toolStripMenuItemDelFrom";
			this.toolStripMenuItemDelFrom.Click += toolStripMenuItemDelFrom_Click;
			// 
			// toolStripMenuItemDelFromSearch
			// 
			resources.ApplyResources(this.toolStripMenuItemDelFromSearch, "toolStripMenuItemDelFromSearch");
			this.toolStripMenuItemDelFromSearch.Name = "toolStripMenuItemDelFromSearch";
			this.toolStripMenuItemDelFromSearch.Click += toolStripMenuItemDelFromSearch_Click;
			// 
			// flowLayoutPanelTools
			// 
			this.flowLayoutPanelTools.Name = "flowLayoutPanelTools";
			this.flowLayoutPanelTools.AutoSize = true;
			this.flowLayoutPanelTools.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			this.flowLayoutPanelTools.Dock = DockStyle.Top;
			this.flowLayoutPanelTools.TabIndex = 10;
			this.flowLayoutPanelTools.Controls.Add(this.toolStrip);
			this.docControl.DocControlImageEditor.SetFlowLayoutPanelViewToolsOut(flowLayoutPanelTools);
			this.flowLayoutPanelTools.Controls.Add(this.tiffAnnotationBar);
			// 
			// tableLayoutPanel1
			// 
			resources.ApplyResources(this.tableLayoutPanel1, "tableLayoutPanel1");
			this.tableLayoutPanel1.Controls.Add(this.flowLayoutPanelTools, 0, 0);
			this.tableLayoutPanel1.Controls.Add(this.opinionControl, 1, 0);
			this.tableLayoutPanel1.Name = "tableLayoutPanel1";
			// 
			// opinionControl
			// 
			resources.ApplyResources(this.opinionControl, "opinionControl");
			this.opinionControl.ConnectionString = null;
			this.opinionControl.Name = "opinionControl";
			// 
			// SubFormDialog
			// 
			resources.ApplyResources(this, "$this");
			this.Controls.Add(this.panelDoc);
			this.Controls.Add(this.toolStripContainer1);
			this.Controls.Add(this.statusBar);
			this.Controls.Add(this.tableLayoutPanel1);
			this.Controls.Add(this.menuStrip1);
			this.DoubleBuffered = true;
			this.MainMenuStrip = this.menuStrip1;
			this.Name = "SubFormDialog";
			this.Activated += SubFormDialog_Activated;
			this.Closing += SubFormDialog_Closing;
			this.KeyDown += SubFormDialog_KeyDown;
			this.toolStripContainer1.ResumeLayout(false);
			this.toolStripContainer1.PerformLayout();
			this.panelDoc.ResumeLayout(false);
			((ISupportInitialize)this.splitContainer).EndInit();
			this.splitContainer.ResumeLayout(false);
			this.toolStrip.ResumeLayout(false);
			this.toolStrip.PerformLayout();
			((ISupportInitialize)this.statusBarPanelName).EndInit();
			((ISupportInitialize)this.statusBarPanelCount).EndInit();
			((ISupportInitialize)this.statusBarPanelPage).EndInit();
			((ISupportInitialize)this.statusBarPanelProtected).EndInit();
			((ISupportInitialize)this.statusBarPanelDSP).EndInit();
			this.menuStrip1.ResumeLayout(false);
			this.menuStrip1.PerformLayout();
			this.tableLayoutPanel1.ResumeLayout(false);
			this.tableLayoutPanel1.PerformLayout();
			this.ResumeLayout(false);
			this.PerformLayout();
			this.FormClosing += SubFormDialog_FormClosing;
			this.KeyPreview = true;
			this.Text = Regex.Replace(documentModelCurrent?.DocumentName ?? "", @"[\n\r]", " ");
			this.Disposed += SubFormDialog_Disposed;
			this.ResizeEnd += SubFormDialog_ResizeEnd;
			this.Load += (o, e) => 
			{
				AdjustPanelToolsHeightWithEditorPanelViewToolsHeight();
				UpdateNavigation();//панель иконок, потом настроить 
				StatusBar_UpdatePage();//нижняя панель, потом настроить 
				RefreshStatusBar(null, null);//перемещение вправо нижник панелек
			};
		}
		#endregion

		#region Accessors
		public DocControl DocControl => docControl;
		#endregion

		#region ImgEdit
		private void UpdateNavigation()
		{
			if (Disposing || IsDisposed)
			{
				return;
			}

			try
			{
				bool canPrint = SendRight.HasFlag(SendRight.CanPrint);
				bool canEmail = SendRight.HasFlag(SendRight.CanEmail);
				bool canSaveToDisk = SendRight.HasFlag(SendRight.CanDownload);
				bool sendEnabled = canEmail || canSaveToDisk;

				bool imageDisplayed = docControl.ImageDisplayed;

				if (toolStrip.InvokeRequired)
				{
					toolStrip.Invoke((MethodInvoker)(() => 
					{
						toolStripButtonPrint.Enabled = canPrint;
						toolStripButtonSendDocumentFromArchive.Enabled = sendEnabled;
						menuItemSendEmailOfDocMenu.Visible = canEmail;
						menuItemSaveToDiskOfDocMenu.Visible = canSaveToDisk;
						toolStripSeparator17.Visible = canEmail || canSaveToDisk;
					}));
				}
				else
				{
					toolStripButtonPrint.Enabled = canPrint;
					toolStripButtonSendDocumentFromArchive.Enabled = sendEnabled;
					menuItemSendEmailOfDocMenu.Visible = canEmail;
					menuItemSaveToDiskOfDocMenu.Visible = canSaveToDisk;
					toolStripSeparator17.Visible = canEmail || canSaveToDisk;
				}

				if (imageDisplayed)
				{
					int page = docControl.Page;
					bool thereisnext = page != docControl.PageCount;
					bool isnotsigned = IsNotSigned;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void docControl_ImageSigned(object sender, EventArgs e)
		{
			UpdateNavigation();
			StatusBar_UpdatePage(); 
		}

		#endregion

		#region StatusBar

		private void StatusBar_UpdatePage()
		{
			try
			{
				if (statusBarPanelName != null && context != null && context.Mode == Misc.ContextMode.SystemFolder)
				{
					string sbpNameText = statusBarPanelName.Text;
					if (docControl.DocumentID > 0 && docControl.DmiImageID == 0)
						sbpNameText = Lib.Win.Document.DocumentEnvironment.StringResources.GetString("eform");
					else if (!string.IsNullOrEmpty(docControl.FileName))
						sbpNameText = string.Concat(Lib.Win.Document.DocumentEnvironment.StringResources.GetString("Image"), " ",
													docControl.GetImageType());

					if (statusBar.InvokeRequired)
						statusBar.Invoke((MethodInvoker)(() => statusBarPanelName.Text = sbpNameText));
					else
						statusBarPanelName.Text = sbpNameText;
				}

				var pageName = AppEnvironment.StringResources.GetString("Page");
				var pagesName = AppEnvironment.StringResources.GetString("Pages");
				var fromName = AppEnvironment.StringResources.GetString("From");

				string sbppageText = docControl.ImageDisplayed ? 
					$"{pageName}{docControl.Page}{fromName}{docControl.PageCount}" :
					string.Empty;

				string sbppageToolTip =
					string.IsNullOrEmpty(statusBarPanelPage.Text) || docControl.PageCount <= 0 || docControl.Page <= 0 ?
					string.Empty :
					string.Format(pagesName, docControl.Page, docControl.PageCount);

				if (statusBar.InvokeRequired)
				{
					statusBar.Invoke(() => 
					{ 
						statusBarPanelPage.Text = sbppageText; 
						statusBarPanelDSP.Text = !docControl.IsSignInternal ? "" : "ДСП";
						statusBarPanelPage.ToolTipText = sbppageToolTip;
					});
				}
				else
				{
					statusBarPanelPage.Text = sbppageText;
					statusBarPanelDSP.Text = !docControl.IsSignInternal ? "" : "ДСП";
					statusBarPanelPage.ToolTipText = sbppageToolTip;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void RefreshStatusBar(object sender, EventArgs args)
		{
			if (statusBar.Width <= 0)
				return;
			try
			{
				// 0 - doc info
				StatusBarPanel panel = statusBar.Panels[0];
				panel.Width = statusBar.Width - statusBar.Panels[1].Width - statusBar.Panels[2].Width - statusBar.Panels[3].Width - statusBar.Panels[4].Width - 20;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#endregion

		#region SubFormDialogEvent
		private void SubFormDialog_FormClosing(object sender, FormClosingEventArgs e)
		{
			try
			{
				documentModelCurrent?.SubstructForm();
				documentModelCurrent.MessageReceivedEvent -= GotDocumentChangeSafeThread;
				SaveFormState();

				// removing docID from global list
				AppEnvironment.RemoveOpenDoc(DocumentID);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SaveFormState()
		{
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(SaveFormState));
				return;
			}
			if (!Visible || WindowState == FormWindowState.Minimized)
				return;
			try
			{
				if (subLayout != null)
				{
					if (WindowState == FormWindowState.Maximized)
						subLayout.OptionForced<string>("Maximized").Value = true.ToString();
					else
					{
						subLayout.OptionForced<int>("Width").Value = Width;
						subLayout.OptionForced<int>("Heigth").Value = Height;
						subLayout.OptionForced<string>("Maximized").Value = false.ToString();
					}

					if (docControl != null)
					{
						subLayout.OptionForced<int>("SplitterY").Value = docControl.SplitterPlace.X;
						subLayout.OptionForced<int>("SplitterX").Value = docControl.SplitterPlace.Y;
						subLayout.OptionForced<string>("ShowWebPanel").Value = docControl.ShowWebPanel.ToString();
					}
					if (infoGrid != null)
					{
						switch (showMessageState)
						{
							case 1:
								subLayout.OptionForced<int>("InfoGridWidth").Value = infoGrid.Width;
								break;
							case 2:
								subLayout.OptionForced<int>("InfoGridHeight").Value = infoGrid.Height;
								break;
						}
					}
					if (splitContainer != null)
					{
						switch (showMessageState)
						{
							case 1:
								subLayout.OptionForced<int>("SplitterDistanceWidth").Value = splitContainer.SplitterDistance;
								break;
							case 2:
								subLayout.OptionForced<int>("SplitterDistanceHeight").Value = splitContainer.SplitterDistance;
								break;
						}
					}
					subLayout.Save();
				}
				if (AppEnvironment.General != null)
				{
					AppEnvironment.General.OptionForced<int>("ShowInSubWindow").Value = showMessageState;
					AppEnvironment.General.OptionForced<string>("ShowInSubWindowPushed").Value = showPushed.ToString();
					AppEnvironment.General.Save();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SubFormDialog_Activated(object sender, EventArgs e)
		{
			try
			{
				if (DocumentID > 0)
					RefreshLinks();
				toolStripButtonSave.ImageIndex = (DocumentID > 0) ? 21 : 17;
				toolStripButtonSave.ToolTipText = (DocumentID > 0) ? AppEnvironment.StringResources.GetString("DocGrid.Styles.DBDocsStyle.Message5")
													  : (new ResourceManager(typeof(SubFormDialog))).GetString("toolStripButtonSave.ToolTipText");

				toolStripButtonLinks.Enabled = docControl.HasDocLinks;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void ReloadDoc(int docID)
		{
			try
			{
				KeyValuePair<string, Lib.Win.Document.Objects.TmpFile> tf;
				if (!string.IsNullOrEmpty(FileName) && Lib.Win.Document.DocumentEnvironment.TmpFilesContains(FileName))
				{
					tf = Lib.Win.Document.DocumentEnvironment.GetTmpFilePair(FileName);
					if (tf.Value != null && tf.Value.Window != null && tf.Value.Window.Equals(this))
					{
						tf.Value.OnModified -= new EventHandler(tf_OnModified);
						tf.Value.Modified = false;
						tf.Value.LinkCnt--;
						tf.Value.Window = null;
					}
				}

				AppEnvironment.AddOpenDoc(DocumentID, this);

				var docRepresentation = new DocDisplay(AppEnvironment.GetDataRowFromDocId(DocumentID))
					.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);

				Text = Regex.Replace(docRepresentation, @"[\n\r]", " ");

				docControl.SetDocumentID(DocumentID, SendRight);
				toolStrip.Visible = true;

				if (DocumentID > 0)
				{
					toolStripButtonSave.ImageIndex = 21;
					toolStripButtonSave.ToolTipText =
						AppEnvironment.StringResources.GetString("DocGrid.Styles.DBDocsStyle.Message5");
				}
				else
				{
					toolStripButtonSave.ImageIndex = 17;
					toolStripButtonSave.ToolTipText =
						(new ResourceManager(typeof(SubFormDialog))).GetString("toolStripButtonSave.ToolTipText");
				}

				UpdateNavigation();
				StatusBar_UpdatePage();
				statusBarPanelCount.Text = docControl.ImageCount.ToString();
				toolStripButtonSendDocumentFromArchive.Enabled = SendRight.HasFlag(SendRight.CanEmail) || SendRight.HasFlag(SendRight.CanDownload); //Environment.CanOnlyEmailOnlyToNotEmployeesTheDoc(currentDocID) && docControl.CanSendOut;
				RefreshLinks();
				toolStripButtonLinks.Enabled = docControl.HasDocLinks;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		void tf_OnModified(object sender, EventArgs e)
		{
			//docControl.LoadFile(fileName, currentSendRight, docControl.Page);
		}
		#endregion

		#region User Work
		public string DocPathString
		{
			get; set;
		}

		public void AddEForm()
		{
			docControl.CreateEForm(false, DocumentID);
		}

		#endregion

		#region Variant List
		public void Save()
		{
			try
			{
				if (DocumentID > 0)
				{
					var dialog = new Dialogs.MoveDocDialog(new[] { DocumentID }, EmployeeCurrent.ID);
					dialog.Show();
				}
				else
				{
					docControl.TestImage(Lib.Win.Document.DocumentEnvironment.ActionBefore.Save);
					if (AppEnvironment.IsConnected)
						docControl.SaveNew(AddDBDocDialog.TypeSave.SaveAll, context.Mode == ContextMode.Scaner);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		#region CommandManager
		private void InitializeCommandManager(object sender, DoWorkEventArgs e)
		{
			try
			{
				// SavePart
				if (toolStripButtonSavePart != null && !subCmdManager.Commands.Contains("SavePart"))
				{
					subCmdManager.Commands.Add(new CommandManagement.Command(
												   "SavePart",
												   On_SavePart,
												   UpdateCommand_SavePart));

					subCmdManager.Commands["SavePart"].CommandInstances.Add(new Object[]
										{
										    toolStripButtonSavePart,
										    toolStripMenuItemSavePart
										});
				}

				// SendMessage
				if (toolStripButtonSendMessage != null && !subCmdManager.Commands.Contains("SendMessage"))
				{
					subCmdManager.Commands.Add(new CommandManagement.Command(
												   "SendMessage",
												   On_SendMessage,
												   UpdateCommand_SendMessage));

					subCmdManager.Commands["SendMessage"].CommandInstances.Add(new Object[] { toolStripButtonSendMessage });
				}

				// ShowWeb
				if (toolStripButtonWeb != null)
				{
					subCmdManager.Commands.Add(new CommandManagement.Command(
												   "ShowWeb",
												   On_ShowWeb,
												   UpdateCommand_ShowWeb));

					subCmdManager.Commands["ShowWeb"].CommandInstances.Add(new Object[] { toolStripButtonWeb });
				}

				if (toolStripSplitButtonMessage != null)
				{
					subCmdManager.Commands.Add(new CommandManagement.Command(
												   "ShowMessage",
												   On_ShowMessage,
												   UpdateCommand_ShowMessage));

					subCmdManager.Commands["ShowMessage"].CommandInstances.Add(new Object[] { toolStripSplitButtonMessage });
				}

				if (toolStripButtonPrint != null)
				{
					subCmdManager.Commands.Add(new CommandManagement.Command(
												   "Print",
												   On_Print,
												   UpdateCommand_Print));

					subCmdManager.Commands["Print"].CommandInstances.Add(new Object[]
									     {
										 toolStripButtonPrint,
										 toolStripMenuItemPrintImage,
									     });
				}

				// SaveSelected
				subCmdManager.Commands.Add(new CommandManagement.Command(
											   "SaveSelected",
											   On_SaveSelected,
											   UpdateCommand_SaveSelected));

				subCmdManager.Commands["SaveSelected"].CommandInstances.Add(new Object[]
										{
										    toolStripMenuItemSaveSelected,
										    toolStripButtonSaveSelected
										});

				subCmdManager.Commands.Add(new CommandManagement.Command(
											   "PrintDoc",
											   On_PrintDoc,
											   UpdateCommand_PrintDoc));

				subCmdManager.Commands["PrintDoc"].CommandInstances.Add(new Object[] { toolStripMenuItemPrintDoc });


				subCmdManager.Commands.Add(new CommandManagement.Command(
											   "DocLink",
											   On_DocLink,
											   UpdateCommand_DocLink));

				subCmdManager.Commands["DocLink"].CommandInstances.Add(new Object[] { mIArchive });

				// Select Highlighter
				subCmdManager.Commands.Add(new CommandManagement.Command("SetMarkerTiffAnnotation", On_SetMarkerTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				subCmdManager.Commands["SetMarkerTiffAnnotation"].CommandInstances.Add(new Object[] { toolStripMenuItemSetMarkerTiffAnnotation, toolStripButtonSetMarkerTiffAnnotation });

				// Select Rectangle
				subCmdManager.Commands.Add(new CommandManagement.Command("SetFrameTiffAnnotation", On_SetFrameTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				subCmdManager.Commands["SetFrameTiffAnnotation"].CommandInstances.Add(new Object[] { toolStripMenuItemSetFrameTiffAnnotation, toolStripButtonSetFrameTiffAnnotation });

				// Select Text
				subCmdManager.Commands.Add(new CommandManagement.Command("SetSimpleTextTiffAnnotation", On_SetSimpleTextTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				subCmdManager.Commands["SetSimpleTextTiffAnnotation"].CommandInstances.Add(new Object[] { toolStripMenuItemSetSimpleTextTiffAnnotation, toolStripButtonSetSimpleTextTiffAnnotation });

				// Select Note
				subCmdManager.Commands.Add(new CommandManagement.Command("SetTextWithBackgroundTiffAnnotation", On_SetTextWithBackgroundTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				subCmdManager.Commands["SetTextWithBackgroundTiffAnnotation"].CommandInstances.Add(new Object[] { toolStripMenuItemSetTextWithBackgroundTiffAnnotation, toolStripButtonSetTextWithBackgroundTiffAnnotation });

				// Show All Annotation Group
				subCmdManager.Commands.Add(new CommandManagement.Command("ShowAllTiffAnnotations", On_ShowAllTiffAnnotations, null));
				subCmdManager.Commands["ShowAllTiffAnnotations"].CommandInstances.Add(new Object[] { toolStripMenuItemShowAllTiffAnnotations });

				// Hide All Annotation Group
				subCmdManager.Commands.Add(new CommandManagement.Command("HideAllTiffAnnotations", On_HideAllTiffAnnotations, null));
				subCmdManager.Commands["HideAllTiffAnnotations"].CommandInstances.Add(new Object[] { toolStripMenuItemHideAllTiffAnnotations });

				// Show Only  Self Annotation Group
				subCmdManager.Commands.Add(new CommandManagement.Command("ShowCurrentUserTiffAnnotationsOnly", On_ShowCurrentUserTiffAnnotationsOnly, null));
				subCmdManager.Commands["ShowCurrentUserTiffAnnotationsOnly"].CommandInstances.Add(new Object[] { toolStripMenuItemShowCurrentUserTiffAnnotationsOnly });

				// Select ImageStamp
				subCmdManager.Commands.Add(new CommandManagement.Command("SetStamp", On_SetStamp, UpdateCommand_SetStamp));
				subCmdManager.Commands["SetStamp"].CommandInstances.Add(new Object[] { toolStripMenuItemSetStamp, toolStripButtonStamp });

				// Select StampDSP
				subCmdManager.Commands.Add(new CommandManagement.Command("SetDSP",On_SetDSP, UpdateCommand_SetDSP));
				subCmdManager.Commands["SetDSP"].CommandInstances.Add(new Object[] { toolStripMenuItemSetDSP, toolStripButtonDSP });
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		#region Commands
		public void On_DocLink(CommandManagement.Command cmd)
		{
			var searchDialog = new XmlSearchForm(DocumentID);
			searchDialog.DialogEvent += SearchDialog_DialogEvent;
			searchDialog.Show();
		}

		public void UpdateCommand_DocLink(CommandManagement.Command cmd)
		{
			cmd.Enabled = DocumentID > 0;
		}

		public void On_ShowWeb(CommandManagement.Command cmd)
		{
			bool push = !docControl.ShowWebPanel;
			docControl.ShowWebPanel = push;
			subLayout.OptionForced<string>("ShowWebPanel").Value = push.ToString();
		}

		public void UpdateCommand_ShowWeb(CommandManagement.Command cmd)
		{
			cmd.Enabled = DocumentID > 0;
			toolStripButtonWeb.Checked = docControl.HasData;
		}

		// Send message
		public void On_SendMessage(CommandManagement.Command cmd)
		{
			var sendMessageDialog = new SendMessageDialog(DocumentID);
			sendMessageDialog.DialogEvent += sendMessageDialog_DialogEvent;
			sendMessageDialog.Show();
		}

		public void UpdateCommand_SendMessage(CommandManagement.Command cmd)
		{
			cmd.Enabled = DocumentID > 0;
		}

		// Save part
		public void On_SavePart(CommandManagement.Command cmd)
		{
			if (CanSavePart())
			{
				docControl.SaveNew(AddDBDocDialog.TypeSave.SavePart);
			}
		}

		private bool CanSavePart()
		{
			var res =
				AppEnvironment.IsConnected &&
				docControl.DocControlImageEditor is not null &&
				docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im &&
				(im.IsSelectedMultiple && im.PagesNOTSelectedMultiple.Count > 0 ||
				!im.IsSelectedMultiple && im.PagesChosenCount > 1) &&
				true;

			return res;
		}

		public void UpdateCommand_SavePart(CommandManagement.Command cmd)
		{
			cmd.Enabled = CanSavePart() && !docControl.IsSigned;
		}

		// print
		public void On_Print(CommandManagement.Command cmd)
		{
			if (docControl.CanPrint)
				if (docControl.ImageDisplayed && !(docControl.IsDBDocument && !docControl.IsDBImage))
					docControl.PrintDocumentImage();
				else
					docControl.PrintEForm();
		}

		public void UpdateCommand_Print(CommandManagement.Command cmd)
		{
			if (!Disposing && !stop)
				cmd.Enabled = SendRight.HasFlag(SendRight.CanPrint) && docControl.CanPrint;
		}

		public void UpdateCommand_PrintImage(CommandManagement.Command cmd)
		{
			if (!Disposing && !stop)
			{
				cmd.Enabled =
					SendRight.HasFlag(SendRight.CanPrint) && 
					docControl.ImageDisplayed && 
					!(docControl.IsDBDocument && !docControl.IsDBImage); //docControl.ImageDisplayed && !(docControl.DocumentID > 0 && (docControl.ImageID == 0))
			}
		}

		//print document
		public void On_PrintDoc(CommandManagement.Command cmd)
		{
			if ((docControl.DocumentID > 0) && (docControl.CanPrint || docControl.ImageCount > 1))
				docControl.PrintDocument();
		}

		public void UpdateCommand_PrintDoc(CommandManagement.Command cmd)
		{
			if (!Disposing && !stop)
				cmd.Enabled = DocumentID > 0 && SendRight.HasFlag(SendRight.CanPrint); //(docControl.DocumentID > 0) && (docControl.CanPrint || docControl.ImageCount > 1);
		}

		public void On_ShowMessage(CommandManagement.Command cmd)
		{
			if (showMessageState == 0)
			{
				Dialogs.MessageShowDialog form = new Dialogs.MessageShowDialog(DocumentID, RectangleToScreen(toolStripSplitButtonMessage.Bounds));
				form.Show();
			}
			else
			{
				if (infoGrid != null)
				{
					showPushed = !showPushed;
					AppEnvironment.General.Option("ShowInSubWindowPushed").Value = showPushed.ToString();
					AppEnvironment.General.Option("ShowInSubWindowPushed").Save();
					if (showMessageState == 1)
						splitContainer.Panel1Collapsed = !showPushed;
					else
						if (showMessageState == 2)
						splitContainer.Panel2Collapsed = !showPushed;
				}
				else
					LoadMessage();
			}
		}

		public void UpdateCommand_ShowMessage(CommandManagement.Command cmd)
		{
			cmd.Enabled = DocumentID > 0;
			toolStripSplitButtonMessage.Checked = (infoGrid != null && showPushed);
			ToolStripMenuItemNewWindow.Checked = showMessageState == 0;
			ToolStripMenuItemLeft.Checked = showMessageState == 1;
			ToolStripMenuItemBottom.Checked = showMessageState == 2;
		}

		// SaveSelected
		public void On_SaveSelected(CommandManagement.Command cmd)
		{
			if (docControl.RectDrawn())
			{
				docControl.SaveNew(AddDBDocDialog.TypeSave.SaveSelected);
			}
		}

		public void UpdateCommand_SaveSelected(CommandManagement.Command cmd)
		{
			cmd.Enabled = docControl.RectDrawn() && !docControl.IsSigned;
		}

		private void On_SetStamp(CommandManagement.Command cmd)
		{
			try
			{
				toolStripButtonStamp.Checked = true;

				var dlg = new SelectStampDialog(docControl.DmiImageID);

				dlg.ResultEvent += (o, e) =>
				{
					if (e.Result == DialogResult.OK && dlg.TryGetPreparedStamp(out StampCollection sc))
					{
						docControl.DocControlImageEditor.PromptToSetStamp(sc);
					}
					else
					{
						toolStripButtonStamp.Checked = false;
					}
				};

				dlg.StartPosition = FormStartPosition.CenterParent;
				dlg.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_SetStamp(CommandManagement.Command cmd)
		{
			cmd.Enabled = DocumentID > 0 && docControl.ImageDisplayed;
		}

		private void On_SetDSP(CommandManagement.Command cmd)
		{
			try
			{
				toolStripButtonDSP.Checked = true;
				var stampCollection = new StampCollection(0, 101,(Image)DocumentEnvironment.GetDSP().Clone(), null);
				docControl.DocControlImageEditor.PromptToSetStamp(stampCollection);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_SetDSP(CommandManagement.Command cmd)
		{
			cmd.Enabled = DocumentID > 0 && docControl.ImageDisplayed && !docControl.IsSignInternal;
		}
		#endregion

		#region tiff annotations
		private void MenuShowNoteBar_Click(object sender, EventArgs e)
		{
			toolStripMenuItemShowNoteBar.Checked = !toolStripMenuItemShowNoteBar.Checked;
			IOption opt = AppEnvironment.Layout.Option("ShowNoteBar");
			opt.Value = toolStripMenuItemShowNoteBar.Checked.ToString();
		}

		private void ShowNoteBar(object sender, OptionEventArgs e)
		{
			bool val = Convert.ToBoolean(e.Value);
			toolStripMenuItemShowNoteBar.Checked = val;
			var canShow = docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im && im.ImageFileFormatChosen == ImageFileFormat.Tiff;
			tiffAnnotationBar.Visible = val && canShow;
		}

		private void On_SetMarkerTiffAnnotation(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.Marker);

		private void On_SetFrameTiffAnnotation(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.Frame);

		private void On_SetSimpleTextTiffAnnotation(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.SimpleText);

		private void On_SetTextWithBackgroundTiffAnnotation(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.TextWithBackground);

		private bool CanSetTiffAnnotation() =>
			IsNotSignedIncludingDSP &&
			docControl.DocControlImageEditor.PageModelCurrent is PageModel pm &&
			//!(pm.RectangleSelectionInner.Width == 0 || pm.RectangleSelectionInner.Height == 0) &&
			true;

		private void UpdateCommand_SetTiffAnnotation(CommandManagement.Command cmd) =>
			cmd.Enabled = CanSetTiffAnnotation() &&
			docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im &&
			im.ImageFileFormatChosen == ImageFileFormat.Tiff;

		#region Annotation Show
		private void On_HideAllTiffAnnotations(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.HideAll;
			toolStripMenuItemHideAllTiffAnnotations.Checked = true;
			toolStripMenuItemShowCurrentUserTiffAnnotationsOnly.Checked = false;
			toolStripMenuItemShowAllTiffAnnotations.Checked = false;

			foreach (var mi in GetTiffAnnotationOiGroupMenuItems())
			{
				mi.Checked = false;
			}
		}

		private void On_ShowCurrentUserTiffAnnotationsOnly(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowCurrentUserOnly;
			toolStripMenuItemHideAllTiffAnnotations.Checked = false;
			toolStripMenuItemShowCurrentUserTiffAnnotationsOnly.Checked = true;
			toolStripMenuItemShowAllTiffAnnotations.Checked = false;

			foreach (var mi in GetTiffAnnotationOiGroupMenuItems())
			{
				mi.Checked = mi.Tag is OiGroupTag ogt && ogt.OiGroup == DocumentEnvironment.CurEmp.ShortName;
			}
		}

		private void On_ShowAllTiffAnnotations(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowAll;
			toolStripMenuItemHideAllTiffAnnotations.Checked = false;
			toolStripMenuItemShowCurrentUserTiffAnnotationsOnly.Checked = false;
			toolStripMenuItemShowAllTiffAnnotations.Checked = true;

			foreach (var mi in GetTiffAnnotationOiGroupMenuItems())
			{
				mi.Checked = true;
			}
		}

		private void On_ShowSelectedTiffAnnotations(HashSet<string> selectedOiGroups)
		{
			foreach (var mi in GetTiffAnnotationOiGroupMenuItems())
			{
				mi.Checked = selectedOiGroups.Contains((mi.Tag as OiGroupTag).OiGroup);
			}
		}

		private void TiffAnnotationOiGroupMenuItemClick(object sender, EventArgs e)
		{
			if (sender is ToolStripMenuItem mi && mi.Tag is OiGroupTag)
			{
				mi.Checked = !mi.Checked;

				var oiGroupsMenu = GetTiffAnnotationOiGroupMenuItems()
					.Where(x => x.Checked)
					.Select(x => (x.Tag as OiGroupTag).OiGroup)
					.ToHashSet();

				docControl.DocControlImageEditor.TiffAnnotationOiGroupsForView = oiGroupsMenu;
				toolStripMenuItemHideAllTiffAnnotations.Checked = false;
				toolStripMenuItemShowCurrentUserTiffAnnotationsOnly.Checked = false;
				toolStripMenuItemShowAllTiffAnnotations.Checked = false;
				docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowGroup;
			}
		}

		private IEnumerable<ToolStripMenuItem> GetTiffAnnotationOiGroupMenuItems()
		{
			var items = new ToolStripItem[toolStripMenuItemTiffAnnotations.DropDownItems.Count];
			toolStripMenuItemTiffAnnotations.DropDownItems.CopyTo(items, 0);
			return items.Where(x => x is ToolStripMenuItem && x.Tag is OiGroupTag).Cast<ToolStripMenuItem>();
		}

		private void AdjustPageOiTags(object o = null, ChangePageModelEventArgs e = null)
		{
			if (Disposing || IsDisposed)
			{
				return;
			}

			this.SafeThreadInvoke(() =>
			{
				var oiGroupsEditorPage = docControl.DocControlImageEditor.TiffAnnotationOiGroupsCurrentPage;
				ToolStripMenuItem[] items = [.. GetTiffAnnotationOiGroupMenuItems()];

				foreach (var item in items)
				{
					if (item.Tag is OiGroupTag ogt)
					{
						ogt.IsFromCurrentPage = oiGroupsEditorPage.Contains(ogt.OiGroup);
						item.Text = ogt.Text;
					}
				}
			});
		}

		private void BuildTiffAnnotationOiGroupMenuItems(object _, TiffAnnotationEventArgs e)
		{
			if (Disposing || IsDisposed || e.ModificationType == ModificationType.Edit)
			{
				return;
			}

			this.SafeThreadInvoke(() =>
			{
				try
				{
					var oiGroupsEditorFull = docControl.DocControlImageEditor.TiffAnnotationOiGroupsFull;
					ToolStripMenuItem[] items = [.. GetTiffAnnotationOiGroupMenuItems()];
					var oiGroupsMenu = items.Select(x => (x.Tag as OiGroupTag).OiGroup).ToHashSet();

					if (oiGroupsMenu.Except(oiGroupsEditorFull) is IEnumerable<string> rest && rest.Any())
					{
						foreach (var oig in rest)
						{
							toolStripMenuItemTiffAnnotations.DropDownItems.Remove(items.FirstOrDefault(x => x.Tag is OiGroupTag ogt && ogt.OiGroup == oig));
						}
					}

					if (oiGroupsEditorFull.Except(oiGroupsMenu) is IEnumerable<string> extra && extra.Any())
					{
						foreach (var oig in extra)
						{
							var oiGroup = string.IsNullOrEmpty(oig) ?
								AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.textShow.Message1") :
								oig;

							var oiTag = new OiGroupTag() { OiGroup = oiGroup, };

							var mi = new ToolStripMenuItem(oiTag.Text) { Tag = oiTag };

							if (oiGroup == DocumentEnvironment.CurEmp.ShortName)
							{
								mi.Checked = true;
							}

							mi.Click += (o, e) =>
							{
								mi.Checked = !mi.Checked;

								var oiGroupsMenu = GetTiffAnnotationOiGroupMenuItems()
									.Where(x => x.Checked)
									.Select(x => (x.Tag as OiGroupTag).OiGroup)
									.ToHashSet();

								docControl.DocControlImageEditor.TiffAnnotationOiGroupsForView = oiGroupsMenu;
								toolStripMenuItemHideAllTiffAnnotations.Checked = false;
								toolStripMenuItemShowCurrentUserTiffAnnotationsOnly.Checked = false;
								toolStripMenuItemShowAllTiffAnnotations.Checked = false;
								docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowGroup;
							};

							toolStripTiffAnnotationMemuSeparator.Visible = true;
							toolStripMenuItemTiffAnnotations.DropDownItems.Add(mi);
						}
					}

					AdjustPageOiTags();

					switch (docControl.DocControlImageEditor.FilteringTiffAnnotations)
					{
						case FilteringTiffAnnotationsType.HideAll:
							On_HideAllTiffAnnotations(null);
							break;
						case FilteringTiffAnnotationsType.ShowAll:
							On_ShowAllTiffAnnotations(null);
							break;
						case FilteringTiffAnnotationsType.ShowCurrentUserOnly:
							On_ShowCurrentUserTiffAnnotationsOnly(null);
							break;
						default://FilteringTiffAnnotationsType.ShowGroup
							On_ShowSelectedTiffAnnotations(docControl.DocControlImageEditor.TiffAnnotationOiGroupsForView);
							break;
					}
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
			});
		}
		#endregion
		#endregion

		#region editor
		private void AfterChangeCurrentImageModel(object _, ChangeImageModelEventArgs e)
		{
			if (Disposing || IsDisposed)
			{
				return;
			}

			this.SafeThreadInvoke(() =>
			{
				var hasUndosRedos = e.ImageModel is ImageModel im && (im.Undos.Any() || im.Redos.Any());

				docControl.DocControlImageEditor.ButtonUndo.Visible = hasUndosRedos;
				docControl.DocControlImageEditor.ButtonRedo.Visible = hasUndosRedos;

				var showViewPanels = docControl.DocControlImageEditor.ImageModelCurrent is not null;
				var canShowTiffAnnotationBar = Convert.ToBoolean(AppEnvironment.Layout.LoadStringOption("ShowNoteBar", $"{tiffAnnotationBar.Visible}"));
				var isTiff = showViewPanels && docControl.DocControlImageEditor.ImageModelCurrent.ImageFileFormatChosen == ImageFileFormat.Tiff;

				docControl.DocControlImageEditor.FlowLayoutPanelViewTools.Visible = showViewPanels;
				tiffAnnotationBar.Visible = showViewPanels && canShowTiffAnnotationBar && isTiff;

				toolStripMenuItemShowNoteBar.Enabled = isTiff;
				toolStripMenuItemSetMarkerTiffAnnotation.Enabled = isTiff;
				toolStripMenuItemSetFrameTiffAnnotation.Enabled = isTiff;
				toolStripMenuItemSetSimpleTextTiffAnnotation.Enabled = isTiff;
				toolStripMenuItemSetTextWithBackgroundTiffAnnotation.Enabled = isTiff;
				toolStripMenuItemHideAllTiffAnnotations.Enabled = isTiff;
				toolStripMenuItemShowCurrentUserTiffAnnotationsOnly.Enabled = isTiff;
				toolStripMenuItemShowAllTiffAnnotations.Enabled = isTiff;
			});
		}

		private void RegisterNewUndoObject(object _, RegisterUndoObjectEventArgs e)
		{
			if (Disposing || IsDisposed)
			{
				return;
			}

			this.SafeThreadInvoke(() =>
			{
				docControl.DocControlImageEditor.ButtonUndo.Visible = true;
				docControl.DocControlImageEditor.ButtonRedo.Visible = true;
			});
		}

		private void ReleaseStumpButtons(object _ = null, SetStampEventArgs __ = null)
		{
			this.SafeThreadInvoke(() =>
			{
				toolStripButtonDSP.Checked = false;
				toolStripButtonStamp.Checked = false;
			});
		}

		protected override bool ProcessDialogKey(Keys keyData)
		{
			if (keyData == Keys.Escape && ModifierKeys == Keys.None && docControl.DocControlImageEditor.IsSettingStamp)
			{
				docControl.DocControlImageEditor.StopSettingStamp();
				ReleaseStumpButtons();

				return true; // Клавиша обработана, не передаём дальше
			}

			return base.ProcessDialogKey(keyData);
		}

		private void SaveShowThumbnailsOption(object _, EventArgs __)
		{
			IOption sppopt = AppEnvironment.Layout.Option("ShowPagesPanel");
			sppopt.Value = docControl.DocControlImageEditor.IsButtonShowThumbnailsOn.ToString();
		}
		#endregion

		private void LoadMenuImages()
		{
			try
			{
				toolStripMenuItemSave.Image = toolStripImageList.Images[17];
				toolStripMenuItemSavePart.Image = toolStripImageList.Images[20];
				toolStripMenuItemSaveSelected.Image = toolStripImageList.Images[24];
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void ExpandOnClick(object _, EventArgs __)
		{
			if (!toolStripButtonSendDocumentFromArchive.DropDownButtonPressed)
			{
				if (!toolStripButtonSendDocumentFromArchive.ButtonPressed)
				{
					toolStripButtonSendDocumentFromArchive.HideDropDown();
				}
				else
				{
					toolStripButtonSendDocumentFromArchive.ShowDropDown();
				}
			}
		}

		public void RefreshMessage()
		{
			if (Disposing || IsDisposed)
				return;
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(RefreshMessage));
				return;
			}

			if (DocumentID > 0 && infoGrid != null && infoGrid.Visible)
				infoGrid.LoadInfo(DocumentID);
		}

		private void docControl_VarListIndexChange(object sender, EventArgs e)
		{
			OnVarListIndexChanged();
		}

		private void OnVarListIndexChanged()
		{
			if (Disposing || IsDisposed)
				return;
			try
			{
				StatusBar_UpdatePage();
				UpdateNavigation();
				bool sendEnabled = SendRight.HasFlag(SendRight.CanEmail) || SendRight.HasFlag(SendRight.CanDownload); //Environment.CanOnlyEmailOnlyToNotEmployeesTheDoc(currentDocID) && (imgID > 0) && docControl.CanSendOut;
				toolStripButtonSendDocumentFromArchive.Enabled = sendEnabled;
				bool canPrint = SendRight.HasFlag(SendRight.CanPrint); //docControl.CanPrint && docControl.CanSendOut;
				toolStripButtonPrint.Enabled = canPrint;
				statusBarPanelDSP.Text = !docControl.IsSignInternal ? "" : "ДСП";
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void docControl_PageChanged(object sender, EventArgs e)
		{
			OnPageChanged();
		}

		private void OnPageChanged()
		{
			if (Disposing || IsDisposed)
				return;
			try
			{
				string pagenumtext = docControl.Page.ToString();

				StatusBar_UpdatePage();
				UpdateNavigation();

				bool canprint = docControl.CanPrint;
				bool sendEnabled = (docControl.DmiImageID > 0) && docControl.CanSendOut; //Environment.CanOnlyEmailOnlyToNotEmployeesTheDoc(currentDocID) && (imgID > 0) && docControl.CanSendOut;
				if (toolStrip.InvokeRequired)
					toolStrip.Invoke((MethodInvoker)(() => { toolStripButtonPrint.Enabled = canprint; toolStripButtonSendDocumentFromArchive.Enabled = sendEnabled; }));
				else
				{
					toolStripButtonSendDocumentFromArchive.Enabled = sendEnabled;
					toolStripButtonPrint.Enabled = canprint;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toPerson_Click(object sender, EventArgs e)
		{
			var item = sender as ToolStripDropDownItem;
			if (item == null)
				return;
			try
			{
				int personID = (int)item.Tag;
				MainFormDialog.nextPersonID = personID;
				AppEnvironment.CmdManager.Commands["SelectPersonFolder"].Execute();
				Close();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#region Link
		private void RefreshLinks()
		{
			try
			{
				if (docControl.InvokeRequired)
					docControl.BeginInvoke((MethodInvoker)(docControl.RefreshLinks));
				else
					docControl.RefreshLinks();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toolStripButtonJoin_DropDownOpening(object sender, EventArgs e)
		{
			try
			{
				if (mIMain.DropDownItems.Count > 0)
				{
					mIMain.DropDownItems.Clear();
					Console.WriteLine("{0}: mIMain.MenuItems cleared", DateTime.Now.ToString("HH:mm:ss fff"));
				}
				if (DocumentID != Program.MainFormDialog.DocumentID && !AppEnvironment.OpenDocsContains(Program.MainFormDialog.DocumentID))
				{
					if (!AppEnvironment.DocLinksData.HasExistsDocLink(Program.MainFormDialog.DocumentID, DocumentID))
					{
						ToolStripMenuItem item = new ToolStripMenuItem
						{
							Visible = true,
							Tag = Program.MainFormDialog.DocumentID,
							Text = new DocDisplay(AppEnvironment.GetDataRowFromDocId(Program.MainFormDialog.DocumentID))
								.MakeRepresentation(DocDisplay.RepresentationType.Стандартный)
						};

						item.Click += item_Click;
						Console.WriteLine("{0}: TINC", DateTime.Now.ToString("HH:mm:ss fff"));
						mIMain.DropDownItems.Add(item);
					}
				}
				foreach (ToolStripMenuItem item in 
					from t in AppEnvironment.OpenDocs 
					where t.Key != DocumentID && !AppEnvironment.DocLinksData.HasExistsDocLink(t.Key, DocumentID) 
					select new ToolStripMenuItem
					{
						Visible = true,
						Tag = t.Key,
						Text = new DocDisplay(AppEnvironment.GetDataRowFromDocId(t.Key))
							.MakeRepresentation(DocDisplay.RepresentationType.Стандартный)
					})
				{
					item.Click += item_Click;
					Console.WriteLine("{0}: TramPamPam", DateTime.Now.ToString("HH:mm:ss fff"));
					mIMain.DropDownItems.Add(item);
				}

				if (!mIMain.Enabled == (mIMain.DropDownItems.Count > 0))
					mIMain.Enabled = (mIMain.DropDownItems.Count > 0);
				Console.WriteLine("{0}: mIMain.MenuItems.Count = {1}", DateTime.Now.ToString("HH:mm:ss fff"), mIMain.DropDownItems.Count);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SearchDialog_DialogEvent(object source, DialogEventArgs e)
		{
			var dialog = e.Dialog as XmlSearchForm;
			if (dialog == null || dialog.DialogResult != DialogResult.OK)
				return;
			try
			{
				if (AppEnvironment.DocData.FoundDocsCount() > 0) // есть найденные документы
				{
					// select doc
					var uniDialog = new SelectDocUniversalDialog(
						AppEnvironment.DocData.GetFoundDocsIDQuery(EmployeeCurrent.ID),
						dialog.DocID, dialog.GetXML(), true);

					uniDialog.DialogEvent += SelectDocUniversalDialog_ForLink_DialogEvent;
					uniDialog.Show();
				}
				else
				{
					if (MessageBox.Show(
						AppEnvironment.StringResources.GetString("Search.NotFound.Message1") +
							System.Environment.NewLine + System.Environment.NewLine +
							AppEnvironment.StringResources.GetString("Search.NotFound.Message2"),
						AppEnvironment.StringResources.GetString("Search.NotFound.Title"),
						MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
						MessageBoxDefaultButton.Button1) == DialogResult.Yes)
					{
						var searchDialog = new XmlSearchForm(dialog.GetXML()) { DocID = dialog.DocID };
						searchDialog.DialogEvent += SearchDialog_DialogEvent;
						searchDialog.Show();
					}
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SelectDocUniversalDialog_ForLink_DialogEvent(object source, DialogEventArgs e)
		{
			var dialog = e.Dialog as SelectDocUniversalDialog;
			if (dialog == null)
				return;
			try
			{
				if (dialog.DialogResult == DialogResult.OK)
				{
					// make link
					int firstID = dialog.CurDocID;
					if (dialog.DocIDs != null && dialog.DocIDs[0] != -1)
					{
						foreach (int secondID in dialog.DocIDs)
							if (firstID > 0 && secondID > 0)
							{
								var linkDialog = new LinkTypeDialog(firstID, secondID);
								linkDialog.DialogEvent += LinkTypeDialog_DialogEvent;
								linkDialog.Show();
							}
					}
					else
					{
						int secondID = dialog.DocID;
						if (firstID > 0 && secondID > 0)
						{
							var linkDialog = new LinkTypeDialog(firstID, secondID);
							linkDialog.DialogEvent += LinkTypeDialog_DialogEvent;
							linkDialog.Show();
						}
					}
				}
				else
				{
					var searchDialog = new XmlSearchForm(dialog.XML) { DocID = dialog.CurDocID };
					searchDialog.DialogEvent += SearchDialog_DialogEvent;
					searchDialog.Show();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void LinkTypeDialog_DialogEvent(object source, DialogEventArgs e)
		{
			var dialog = e.Dialog as LinkTypeDialog;
			if (dialog == null || dialog.DialogResult != DialogResult.OK)
				return;
			try
			{
				int parentID = dialog.OneID;
				int childID = dialog.TwoID;

				if (!dialog.Basic)
				{
					parentID = dialog.TwoID;
					childID = dialog.OneID;
				}

				if (AppEnvironment.CheckLinkDoc(parentID, childID))
				{
					AppEnvironment.DocLinksData.AddDocLink(parentID, childID);
					AppEnvironment.CmdManager.Commands["RefreshLinks"].Execute();
					RefreshLinks();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void item_Click(object sender, EventArgs e)
		{
			var item = sender as ToolStripMenuItem;
			if (item == null)
				return;
			try
			{
				var sID = (int)item.Tag;
				if (sID > 0)
				{
					var dialog = new LinkTypeDialog(DocumentID, sID);
					dialog.DialogEvent += LinkTypeDialog_DialogEvent;
					dialog.Show();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		private void GoToMain()
		{
			try
			{
				MainFormDialog.returnContext = context != null && context.Emp != null && (context.ID > 0 || context.Mode == Misc.ContextMode.Found) ? context : null;

				if (docControl.DmiImageID > -2)
				{
					MainFormDialog.returnFileName = FileName ?? string.Empty;
					MainFormDialog.returnID = DocumentID;
					MainFormDialog.returnPath = DocPathString;
				}
				else
				{
					docControl.TestImage();

					MainFormDialog.returnFileName = FileName ?? string.Empty;
					MainFormDialog.returnID = 0;

					if (tf != null)
						MainFormDialog.returnFileName = tf.originalName;
				}

				AppEnvironment.CmdManager.Commands["Return"].Execute();

				// Передача параметров главной форме
				if (Program.MainFormDialog != null)
				{
					var parameters = new Common.ViewParameters
					{
						ImageId = docControl.DmiImageID,
						Page = docControl.Page,
						ActualImageHorizontalScrollValue = docControl.ActualImageHorisontalScrollValue,
						ActualImageVerticalScrollValue = docControl.ActualImageVerticalScrollValue,
						ScrollPositionX = docControl.ScrollPositionX,
						ScrollPositionY = docControl.ScrollPositionY
					};

					Program.MainFormDialog.OnNavigate(parameters);
				}

				Close();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void docControl_DocChanged(object sender, DocumentSavedEventArgs e)
		{
			this.SafeThreadInvoke(() =>
			{
				try
				{
					if (sender is Lib.Win.Document.Controls.SignDocumentPanel)
						foreach (int empID in AppEnvironment.EmpData.GetCurrentEmployeeIDs())
							AppEnvironment.WorkDocData.MarkAsRead(empID, DocumentID);

					if (e.DocID > 0 && DocumentID == 0 && FileName == null)
						ReloadDoc(e.DocID);

					bool create = e.CreateEForm;
					bool createSlave = e.CreateSlaveEForm;

					if (create)
					{
						string url = string.Empty;
						int docTypeID = AppEnvironment.DocData.GetDocIntField(AppEnvironment.DocData.DocTypeIDField, e.DocID, -1);
						if (docTypeID > -1)
							url = AppEnvironment.DocTypeData.GetField(AppEnvironment.DocTypeData.URLField, docTypeID).ToString();
						if (string.IsNullOrEmpty(url))
							url = Lib.Win.Document.DocumentEnvironment.SettingsURLString;
						if (!string.IsNullOrEmpty(url))
						{
							url = url.IndexOf("id=") > 0 ? url.Replace("id=", "id=" + e.DocID.ToString()) : (url + ((url.IndexOf("?") > 0) ? "&" : "?") + "id=" + e.DocID.ToString());
							Lib.Win.Document.DocumentEnvironment.IEOpenOnURL(url);
						}
					}

					if (createSlave)
					{
						string url = string.Empty;
						int contID = AppEnvironment.DocTypeData.GetSlaveType(e.DocID);
						if (contID > 0)
							url = AppEnvironment.URLsData.GetField(AppEnvironment.URLsData.NameField, (int)Lib.Win.Data.DALC.Documents.URLsDALC.URLsCode.CreateSlaveUrl).ToString();
						if (!string.IsNullOrEmpty(url))
						{
							url = url.IndexOf("id=") > 0 ? url.Replace("id=", "docid=" + e.DocID.ToString()) : (url + ((url.IndexOf("?") > 0) ? "&" : "?") + "docid=" + e.DocID.ToString()) + "&contractid=" + contID.ToString();
							Lib.Win.Document.DocumentEnvironment.IEOpenOnURL(url);
						}
					}
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
			});
		}

		private void docComponent_DocumentSaved(object sender, DocumentSavedEventArgs e)
		{
			try
			{
				if (!Lib.Win.Document.DocumentEnvironment.DocIsPrintedFromUDC(FileName) || e.DocID < 1 || e.ImageID < 0)
					return;
				ReloadDoc(DocumentID);
				AppEnvironment.AddOpenDoc(DocumentID, this);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void ml_DialogEvent(object source, DialogEventArgs e)
		{
			try
			{
				if (e.Dialog.DialogResult != DialogResult.Abort)
					return;
				Dialogs.MenuList dialog = e.Dialog as Dialogs.MenuList;
				if (dialog != null)
				{
					AppEnvironment.UserSettings.NeedSave = true;
					Program.MainFormDialog.folders.AddDocumentNode(dialog.DocumentID, true, null, true);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SubFormDialog_KeyDown(object sender, KeyEventArgs e)
		{
			if (keyLocker.Contains(e.KeyData))
				return;
			keyLocker.Add(e.KeyData);
			try
			{
				switch (e.KeyData)
				{
					case Keys.F5:
						docControl.DocControlImageEditor.LoadEmptyAsync();
						docControl.SetDocumentModelAsCurrent(null);
						docControl.ResetLastSelectedVariantListItem();

						if (documentModelCurrent.IsDBDocument)
						{
							documentModelCurrent?.Tune();

							var isPrivate = Convert.ToInt32(AppEnvironment.DocData.GetField(AppEnvironment.DocData.ProtectedField, DocumentID)) is int i && i == 1;
							statusBarPanelProtected.Text = isPrivate ? (AppEnvironment.CurCultureInfo.TwoLetterISOLanguageName.Equals("ru") ? "Секретно" : "Private") : "";

							toolStripButtonSendDocumentFromArchive.Enabled = SendRight.HasFlag(SendRight.CanEmail) || SendRight.HasFlag(SendRight.CanDownload);
							toolStripButtonPrint.Enabled = SendRight.HasFlag(SendRight.CanPrint);
							statusBarPanelCount.Text = docControl.ImageCount.ToString();

							RefreshLinks();
						}
						else if (documentModelCurrent.IsFile)
						{
							TuneSubFormWithFile();
						}
						else if (documentModelCurrent.IsFileBytes)
						{
							TuneSubFormWithFileBytes();
						}

						docControl.SafeThreadInvoke(() => docControl.SetDocumentModelAsCurrent(documentModelCurrent));
						break;
					case Keys.P | Keys.Control:
						subCmdManager.Commands["Print"].ExecuteIfEnabled();
						break;
					case Keys.F1:
						AppEnvironment.CmdManager.Commands["Help"].Execute();
						break;
					case Keys.F2:
						Save();
						break;
					case Keys.F7:
						subCmdManager.Commands["SendMessage"].ExecuteIfEnabled();
						break;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
				keyLocker.Remove(e.KeyData);
			}
		}

		private bool IsNotSigned =>
			DocumentID < 1 || !docControl.IsSigned;

		private bool IsNotSignedIncludingDSP =>
			DocumentID < 1 || !docControl.IsSignedIncludingDSP;

		private void sendMessageDialog_DialogEvent(object source, DialogEventArgs e)
		{
			try
			{
				if (e.Dialog.DialogResult == DialogResult.OK)
				{
					RefreshMessage();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void GotDocumentChangeSafeThread(object o, MessageReceivedEventArgs<string> e)
		{
			if (this.InvokeRequired)
			{
				Invoke(() => GotDocumentChangeSafeThread(o, e));
				return;
			}

			var receivedString = e.Message;

			try
			{
#if AdvancedLogging
                Lib.Log.Logger.EnterMethod(this, "SubFormDialog GotDocumentChange  rStr = " + receivedString);
#endif
				int docID = 0;
				bool eform = false;
				bool document = false;
				bool trans = false;
				bool links = false;
				bool document1C = false;
				bool sign = false;

				Match m = Regex.Match(receivedString, @"^(?<ID>\d+)(?<codes>[deltps]{0,6})$", RegexOptions.IgnoreCase);
				if (m.Success)
				{
					docID = int.Parse(m.Groups["ID"].Value);
					if (m.Groups["codes"].Value.Length > 0)
					{
						string codes = m.Groups["codes"].Value.ToLower();
						document = codes.IndexOf("d") > -1;
						eform = codes.IndexOf("e") > -1;
						trans = codes.IndexOf("t") > -1;
						links = codes.IndexOf("l") > -1;
						document1C = codes.IndexOf("p") > -1;
						sign = codes.IndexOf("s") > -1;
					}
				}

				if (docID <= 0)
				{
					return;
				}

				if (eform && AppEnvironment.UnSubscribeData.CheckIt(docControl.Subscribe))
				{
					return;
				}

				if (docID != DocumentID)
				{
					return;
				}

				if (!AppEnvironment.DocData.IsDocAvailable(docID))
				{
					Close();
					return;
				}

				if (document || eform || document1C)
				{
					var id = docControl.DmiImageID;
					var cp = docControl.DmiCapturedPage;

					documentModelCurrent.Tune();//в кеше документ-моделей обновляем компоненты документа с данным docID

					//выделяем тот же item с той же страницей
					if (
						id > 0 &&
						documentModelCurrent.ItemsForView.FirstOrDefault(x => x.ID == id) is DocumentModelItem dmisNew)
					{
						dmisNew.IsSelected = true;

						if (dmisNew.PagesAmount > cp)
						{
							dmisNew.CapturedPage = cp;
						}
					}

					if (DocumentName != null)
					{
						Text = Regex.Replace(DocumentName, @"[\n\r]", " ");
					}

					docControl.RefreshDoc();
				}

				if (trans)
				{
					docControl.ReloadTran(false);
				}

				if (document || eform || links)
				{
					if (docControl.ShowWebPanel || docControl.DmiImageID == 0)
					{
						docControl.RefreshEForm();
					}
				}

				if (document1C)
				{
					docControl.ChangeImageIC();
				}

				if (links)
				{
					// достаем связи
					RefreshLinks();
				}

				if (sign)
				{
					docControl.RefreshSigns();
					this.documentModelCurrent.SetSendRight(DocumentEnvironment.DocData.GetSendRightForDBDocument(docID));
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, "message: " + receivedString + " wasn't processed too well on SubForm");
			}
			finally
			{
				while (ignoreDocChanges.Contains(receivedString))
					ignoreDocChanges.Remove(receivedString);

#if AdvancedLogging
                Lib.Log.Logger.LeaveMethod(this, "SubFormDialog GotDocumentChange  rStr = " + receivedString);
#endif
			}
		}

		private void SubFormDialog_Closing(object sender, CancelEventArgs e)
		{
			if (!docControl.PromptToSaveCurrentImage())//если диалог выбора сохранения несохранённого документа был отменён
			{
				e.Cancel = true;
				return;
			}

			stop = true;

			KeyValuePair<string, Lib.Win.Document.Objects.TmpFile> tf;

			if (!string.IsNullOrEmpty(FileName) && DocumentEnvironment.TmpFilesContains(FileName))
			{
				tf = Lib.Win.Document.DocumentEnvironment.GetTmpFilePair(FileName);
				if (tf.Value != null && tf.Value.Window != null && tf.Value.Window.Equals(this))
				{
					tf.Value.OnModified -= new EventHandler(tf_OnModified);
					tf.Value.LinkCnt--;
					if (File.Exists(tf.Value.TmpFullName) && (tf.Value.LinkCnt <= 0 || (tf.Value.LinkCnt == 1 && tf.Value.IsInMain)))
					{
						stop = false;
						e.Cancel = true;
						tf.Value.LinkCnt++;
						tf.Value.OnModified += new EventHandler(tf_OnModified);
					}
					else
					{
						tf.Value.Window = null;
					}
				}
			}

			docControl.Dispose();
		}

		internal void SaveFile()
		{
			if (Disposing || IsDisposed)
				return;
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(SaveFile));
				return;
			}
			try
			{
				if (docControl.ImageDisplayed && docControl.Modified)
					if (File.Exists(docControl.FileName))
						docControl.TestImage();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void ShowProperties()
		{
			if (Disposing || IsDisposed)
				return;
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(ShowProperties));
				return;
			}
			try
			{
				if (DocumentID > 0)
				{
					PropertiesDialogs.PropertiesDBDocDialog dialog = null;
					if (AppEnvironment.OpenDocPropsContains(DocumentID))
					{
						dialog = AppEnvironment.OpenDocProps.First(x => x.Key == DocumentID).Value as PropertiesDialogs.PropertiesDBDocDialog;
						dialog.Activate();
					}
					else
					{
						dialog = new PropertiesDialogs.PropertiesDBDocDialog(documentModelCurrent);
						dialog.DialogEvent += PropertiesDBDocDialog_DialogEvent;
						AppEnvironment.AddOpenDocProps(DocumentID, dialog);
					}
					dialog.Show();
					return;
				}
				switch (context.Mode)
				{
					case Misc.ContextMode.FaxIn:
						int faxInID =
							AppEnvironment.FaxData.GetFaxIDFromFileName(Path.GetFileNameWithoutExtension(FileName));
						if (faxInID > 0)
						{
							PropertiesDialogs.PropertiesFaxDialog faxInDialog = new PropertiesDialogs.PropertiesFaxDialog();
							PropertiesDialogs.FaxFillClass.FaxInFillClass(faxInDialog, faxInID);
							faxInDialog.Show();
						}
						break;
					case Misc.ContextMode.FaxOut:
						int faxOutID = AppEnvironment.FaxData.GetFaxIDFromFileName(Path.GetFileNameWithoutExtension(FileName));
						if (faxOutID > 0)
						{
							DataRow dr = AppEnvironment.FaxOutData.GetFaxOut(faxOutID);
							try
							{
								int status = (short)dr[AppEnvironment.FaxOutData.StatusField];

								switch (status)
								{
									case 0:
										PropertiesDialogs.PropertiesFaxDialog faxOutDialog = new PropertiesDialogs.PropertiesFaxDialog();
										PropertiesDialogs.FaxFillClass.Fax0utFillClass(faxOutDialog, faxOutID, dr);
										faxOutDialog.Show();
										break;
									case -1:
										MainFormDialog.ErrorMessage(
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message1") +
											dr[AppEnvironment.FaxOutData.RecvAddressField] +
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message2") +
											dr[AppEnvironment.FaxOutData.RecipField] + "'" + System.Environment.NewLine +
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message3") +
										status + ")",
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Title1"));
										break;
									case -2:
										MainFormDialog.ErrorMessage(
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message1") +
											dr[AppEnvironment.FaxOutData.RecvAddressField] +
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message2") +
											dr[AppEnvironment.FaxOutData.RecipField] + "'" + System.Environment.NewLine +
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message4") + status + ")",
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Title1"));
										break;
								}
							}
							catch (Exception ex)
							{
								Lib.Win.Data.Env.WriteToLog(ex);
								MainFormDialog.ErrorMessage(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message5"), "On_DocProperties()");
							}
						}
						break;
					case Misc.ContextMode.Scaner:
						Lib.Win.Document.PropertiesDialogs.PropertiesImageDialog sDialog = new Lib.Win.Document.PropertiesDialogs.PropertiesImageDialog(docControl.ImageModelCurrent, true);
						sDialog.Show();

						break;
					case Misc.ContextMode.SystemFolder:
						docControl.ShowProperties(true);
						break;
					case Misc.ContextMode.None:
						docControl.ShowProperties(false);
						break;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void PropertiesDBDocDialog_DialogEvent(object source, DialogEventArgs e)
		{
			try
			{
				var dial = e.Dialog as PropertiesDialogs.PropertiesDBDocDialog;
				if (dial != null)
				{
					dial.DialogEvent -= PropertiesDBDocDialog_DialogEvent;
					AppEnvironment.RemoveOpenDocProps(dial.DocID);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toolStripMenuItemAddToWork_Click(object sender, EventArgs e)
		{
			if (DocumentID <= 0)
				return;
			try
			{
				if (!AppEnvironment.WorkDocData.IsInWork(DocumentID, EmployeeCurrent.ID))
				{
					FolderSelectDialog dialog = new FolderSelectDialog(new[] { DocumentID }, EmployeeCurrent.ID);
					dialog.Show();
				}
				else
				{
					MoveDocDialog dialog = new MoveDocDialog(new[] { DocumentID }, EmployeeCurrent.ID);
					dialog.Show();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void mf_DialogEvent(object source, DialogEventArgs e)
		{
			if (e.Dialog.DialogResult != DialogResult.Yes)
				return;

			int personID = AppEnvironment.DocDataData.GetDocIntField(AppEnvironment.DocDataData.SecondPersonIDNameField, DocumentID, -1);
			if (personID > -1)
			{
				var pd = new PersonContactDialog(personID, "");
				pd.Show();
			}
		}

		private void SubFormDialog_Disposed(object sender, EventArgs e)
		{
			Disposed -= SubFormDialog_Disposed;

			if (AppEnvironment.Layout.Option("ShowNoteBar") is IOption opt)
			{
				opt.ValueChanged -= ShowNoteBar;
			}

			if (AppEnvironment.OpenDocsContains(DocumentID))
				AppEnvironment.RemoveOpenDoc(DocumentID);

			if (docControl != null)
				docControl.WatchOnFile = false;
		}

		private void subDialog_docControl_LoadComplete(object sender, EventArgs e)
		{
			this.SafeThreadInvoke(() =>
			{
				docControl.LoadComplete -= subDialog_docControl_LoadComplete;
				try
				{
					BringToFront();
					Lib.Win.Document.Objects.TmpFile tf = Lib.Win.Document.DocumentEnvironment.GetTmpFile(this.FileName);
					if (tf != null)
					{
						tf.Window = this;
						tf.DocString = DocumentName;
						this.Text = DocumentName;
						tf.CurAct = Lib.Win.Document.DocumentEnvironment.ActionBefore.Save;
					}
					if (Tag is int[])
					{
						int docID = ((int[])Tag)[0];
						if (docID > 0)
						{
							MessageForm mf = new MessageForm(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.AnalyzeArgsFileName.Message1") +
									DocumentName,
									AppEnvironment.StringResources.GetString("Confirmation"), MessageBoxButtons.YesNo)
							{
								ShowInTaskbar = false
							};
							mf.DialogEvent += save_DialogEvent;
							mf.Show(this);
							return;
						}
					}

					System.Timers.Timer tr = new System.Timers.Timer(300);
					tr.AutoReset = false;
					tr.Elapsed += new ElapsedEventHandler(tr_Elapsed);
					tr.Start();
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
			});
		}

		private void tr_Elapsed(object sender, ElapsedEventArgs e)
		{
			System.Timers.Timer tr = sender as System.Timers.Timer;
			if (tr != null)
			{
				tr.Stop();
				tr.Elapsed -= tr_Elapsed;
				tr.Dispose();
				tr = null;
			}
			if (this.InvokeRequired)
				this.BeginInvoke((MethodInvoker)(Save));
			else
				Save();
		}

		private void save_DialogEvent(object source, DialogEventArgs e)
		{
			try
			{
				var form = source as Form;
				if (form != null)
				{
					if (form.DialogResult == DialogResult.Yes)
					{
						int docID = ((int[])Tag)[0];
						ServerInfo server = Lib.Win.Document.DocumentEnvironment.GetRandomLocalServer();
						var extension = DocumentEnvironment.DocImageData.GetStandardExtensionName(docControl.ImageModelCurrent.ImageFileFormatChosen);
						string fileName = AppEnvironment.GenerateFileName(extension);
						string path = server.Path + "\\TEMP\\" + fileName;
						if (File.Exists(path))
							File.Delete(path);
						DateTime creationTime = File.GetCreationTimeUtc(docControl.FileName);
						File.Move(docControl.FileName, path);
						int imgID = 0;
						AppEnvironment.DocImageData.DocImageInsert(server.ID, fileName, ref imgID, ref docID, 0, "",
							DateTime.MinValue, "", "", false, creationTime, 0, true, extension,((int[])Tag)[1]);
						AppEnvironment.General.Option("DocID").Value = docID;
					}
					form.Owner = null;
				}
				Close();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		internal void SetSave()
		{
			docControl.LoadComplete += subDialog_docControl_LoadComplete;
		}

		private void SetMessageState(int newState)
		{
			try
			{
				showMessageState = newState;
				showPushed = true;
				LoadMessage();
				AppEnvironment.General.Option("ShowInSubWindow").Value = showMessageState;
				AppEnvironment.General.Option("ShowInSubWindowPushed").Value = showPushed.ToString();
				AppEnvironment.General.Save();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#region Pages Panel
		private void ShowPagesPanel(object sender, OptionEventArgs e)
		{
			if (InvokeRequired)
			{
				Invoke(() => ShowPagesPanel(sender, e));
				return;
			}

			if (docControl is not null && docControl.DocControlImageEditor is not null)
			{
				bool val = Convert.ToBoolean(e.Value);
				docControl.DocControlImageEditor.IsButtonShowThumbnailsOn = val;
			}
		}
		#endregion

		#region ToolStripEvent
		private void toolStripMenuItemToMain_Click(object sender, EventArgs e)
		{
			GoToMain();
		}

		private void toolStripMenuItemBottom_Click(object sender, EventArgs e)
		{
			SetMessageState(2);
		}

		private void toolStripMenuItemLeft_Click(object sender, EventArgs e)
		{
			SetMessageState(1);
		}

		private void toolStripMenuItemNewWindow_Click(object sender, EventArgs e)
		{
			showMessageState = 0;
			LoadMessage();
			AppEnvironment.General.Option("ShowInSubWindow").Value = showMessageState;
			AppEnvironment.General.Save();
		}

		private void toolStripButtonSave_Click(object sender, EventArgs e)
		{
			Save();
		}

		private void toolStripButtonJoin_Click(object sender, EventArgs e)
		{
			linkContextMenu.Show(toolStrip, new Point(toolStripMenuItemJoin.Bounds.Left, toolStripMenuItemJoin.Bounds.Bottom));
		}

		private void toolStripButtonLinks_Click(object sender, EventArgs e)
		{
			try
			{
				Rectangle rec = toolStrip.RectangleToScreen(toolStripButtonLinks.Bounds);
				Console.WriteLine("{0}: {1}", DateTime.Now.ToString("HH:mm:ss fff"), rec);
				Dialogs.MenuList ml = new Dialogs.MenuList(DocumentID, rec, AppEnvironment.ZoomString);
				ml.DialogEvent += ml_DialogEvent;
				ml.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void CopyDocumentLinkToClipboard(object _, EventArgs __)
		{
			if (documentModelCurrent is not null && documentModelCurrent.IsDBDocument)
			{
				var dob = new DataObject();
				var url = LinkAndProtocolHolder.MakeUrl(documentModelCurrent.DocumentID);
				dob.SetText(url);
				var linkName = documentModelCurrent.DocumentName;
				var content = DocumentEnvironment.MakeAllLinksAsOneHtml(linkName, url);
				dob.SetText(content, TextDataFormat.Html);
				Clipboard.SetDataObject(dob);
			}
		}

		public void SendDocumentOut(SendType sendType)
		{
			try
			{
				var dc = new DocumentsCollection(documentModelCurrent);
				SendDocumentsFromArchiveDialog sendDocumentsOutDialog = new SendDocumentsFromArchiveDialog(sendType, dc);

				if (sendDocumentsOutDialog is SendDocumentsFromArchiveDialog sd)
				{
					sd.NotifyOfImagesToSendSaveParameters += (o, e) =>
						new ImageToSendSaveParametersDialog(e, EmployeeCurrent.ID);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void EmailDocument(object _, EventArgs __) => SendDocumentOut(SendType.Email);

		public void SaveToDiskDocument(object _, EventArgs __) => SendDocumentOut(SendType.Disk);

		private void toolStripButtonProperty_Click(object sender, EventArgs e)
		{
			ShowProperties();
		}

		private void toolStripMenuItemSaveStamp_Click(object sender, EventArgs e)
		{
			Dialogs.StampEditDialog dlg = new Dialogs.StampEditDialog { StampImage = docControl.GetSelectedRectImage() };
			dlg.Show();
		}

		private void toolStripMenuItemDoc_DropDownOpening(object sender, EventArgs e)
		{
			try
			{
				bool docSelected = DocumentID > 0;
				bool docVisible = docControl.ImageDisplayed;
				int docTypeID = -1;

				toolStripMenuItemLinkEform.Visible = docVisible;

				toolStripMenuItemLinkEform.DropDownItems.Clear();
				if (docVisible)
				{
					docTypeID = AppEnvironment.DocData.GetDocIntField(AppEnvironment.DocData.DocTypeIDField, DocumentID, -1);
					DataRow dr;
					using (DataTable typesTable = AppEnvironment.DocTypeLinkData.GetLinkedTypes(docTypeID))

						for (int j = 0; j < typesTable.Rows.Count; j++)
						{
							dr = typesTable.Rows[j];
							ToolStripMenuItem it = new ToolStripMenuItem();
							it.Text = dr[AppEnvironment.DocTypeLinkData.NameField] + ((DBNull.Value.Equals(dr[AppEnvironment.FieldData.NameField])
										  ? "" : ("(" + AppEnvironment.StringResources.GetString("OnField") + " " + dr[AppEnvironment.FieldData.NameField]) + ")"));
							it.Tag = dr;
							it.Click += linkEFormItem_Click;
							toolStripMenuItemLinkEform.DropDownItems.Add(it);
						}

				}

				toolStripMenuItemSave.Visible = docVisible && !docSelected;
				toolStripMenuItemSavePart.Visible = docVisible && docControl.PageCount > 0
					&& subCmdManager.Commands["SavePart"].Enabled;

				toolStripMenuItemSaveSelected.Visible = docControl.RectDrawn();
				toolStripMenuItemSaveStamp.Visible = toolStripMenuItemSaveStamp.Enabled && docControl.RectDrawn();
				toolStripSeparator11.Visible = toolStripMenuItemSave.Available || toolStripMenuItemSavePart.Available ||
											   toolStripMenuItemSaveSelected.Available;

				toolStripMenuItemAddEform.Visible = docSelected;
				toolStripSeparator12.Visible = toolStripMenuItemAddEform.Available;
				toolStripMenuItemScanDocImage.Visible = docSelected;
				toolStripMenuItemAddImage.Visible = docSelected;
				toolStripSeparator10.Visible = toolStripMenuItemNewDocEform.Available ||
											   toolStripMenuItemScanDocImage.Available || toolStripMenuItemAddImage.Available;

				bool inWork = docSelected && AppEnvironment.WorkDocData.IsInWork(DocumentID, AppEnvironment.CurEmp.ID);

				toolStripMenuItemAddToWork.Visible = docSelected && !inWork;
				toolStripMenuItemEditPlaces.Visible = inWork;
				toolStripMenuItemEndWork.Visible = inWork;
				toolStripSeparator13.Visible = toolStripMenuItemAddToWork.Available || toolStripMenuItemEditPlaces.Available || toolStripMenuItemEndWork.Available;

				toolStripMenuItemEditDesc.Visible = docVisible && context != null && context.Mode == Misc.ContextMode.FaxIn;
				toolStripMenuItemSpam.Visible = docVisible && context != null && context.Mode == Misc.ContextMode.FaxIn;
				toolStripSeparator14.Visible = toolStripMenuItemEditDesc.Available || toolStripMenuItemSpam.Available;

				toolStripMenuItemProperties.Visible = docVisible;
				toolStripSeparator15.Visible = toolStripMenuItemProperties.Available;

				toolStripMenuItemGotoPerson.Visible = docSelected;
				toolStripSeparator16.Visible = toolStripMenuItemGotoPerson.Available;

				toolStripMenuItemDelFrom.Visible = docSelected;
				toolStripMenuItemDelFromSearch.Visible = docSelected && context != null && context.Mode == Misc.ContextMode.Found;
				toolStripMenuItemDocPartDelete.Visible = docVisible && docSelected || (context != null && context.Mode == Misc.ContextMode.Scaner);

				if (docSelected)
				{
					toolStripMenuItemAddEform.Enabled = (!AppEnvironment.DocDataData.IsDataPresent(DocumentID) &&
						 AppEnvironment.DocTypeData.GetDocBoolField(AppEnvironment.DocTypeData.FormPresentField,
									 docTypeID));
					toolStripMenuItemDelFrom.Enabled = AppEnvironment.EmpData.IsDocDeleter() ||
													   !AppEnvironment.DocImageData.DocHasImages(DocumentID, true);
					toolStripMenuItemDocPartDelete.Enabled = docControl.PageCount > 0 && AppEnvironment.EmpData.IsDocDeleter();
				}

				if (context != null && context.Mode == Misc.ContextMode.FaxIn)
				{
					toolStripMenuItemSpam.Checked =
						AppEnvironment.FaxInData.GetDocBoolField(AppEnvironment.FaxInData.SpamField,
															  AppEnvironment.FaxInData.GetFaxIDFromFileName(FileName));
				}

				if (context != null && context.Mode == Misc.ContextMode.FaxOut)
				{
					toolStripMenuItemSave.Enabled =
						!AppEnvironment.FaxOutData.FaxHasDocImage(
							AppEnvironment.FaxOutData.GetFaxIDFromFileName(Path.GetFileNameWithoutExtension(FileName)));
					// no image id set
					toolStripMenuItemSavePart.Enabled = (toolStripMenuItemSave.Enabled && docControl.PageCount > 1);
				}

				if (context != null && context.Mode == Misc.ContextMode.Scaner)
				{
					toolStripMenuItemDocPartDelete.Enabled = docControl.PageCount > 1;
				}

				toolStripMenuItemGotoPerson.DropDownItems.Clear();
				if (DocumentID > 0)
				{
					// есть ли в группировке лица?
					if (AppEnvironment.UserSettings.GroupOrder.Contains(FolderTree.FolderNodes.PathNodes.CatalogNodes.CatalogNode.PersonInitial))
					{
						using (DataTable personTable = AppEnvironment.DocData.GetDocPersonsLite(DocumentID, false))
						using (DataTableReader dr = personTable.CreateDataReader())
						{
							while (dr.Read())
							{
								int personID = (int)dr[AppEnvironment.PersonData.IDField];
								if (AppEnvironment.UserSettings.PersonID != personID || personTable.Rows.Count == 1)
								{
									ToolStripMenuItem item = new ToolStripMenuItem
									{
										Tag = personID,
										Text = dr[AppEnvironment.PersonData.NameField] as string ??
														   AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.menuDoc_Popup.Message1")
									};

									item.Click += toPerson_Click;
									toolStripMenuItemGotoPerson.DropDownItems.Add(item);
								}
							}
							dr.Close();
							dr.Dispose();
							personTable.Dispose();
						}
					}
				}
				toolStripMenuItemGotoPerson.Enabled = toolStripMenuItemGotoPerson.DropDownItems.Count > 0;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toolStripMenuItemNewDocEform_Click(object sender, EventArgs e)
		{
			try
			{
				var dialog = new SelectTypeDialog(0, true, null, AppEnvironment.PreviosTypeID, AppEnvironment.PreviosDirection, false);
				dialog.DialogEvent += SelectTypeDialog_DialogEvent;
				dialog.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SelectTypeDialog_DialogEvent(object source, DialogEventArgs e)
		{
			try
			{
				var dialog = e.Dialog as SelectTypeDialog;
				if (dialog == null || dialog.DialogResult != DialogResult.OK)
					return;

				AppEnvironment.PreviosTypeID = dialog.TypeID;
				AppEnvironment.PreviosDirection = dialog.Out;
				string url = AppEnvironment.DocTypeData.GetField(AppEnvironment.DocTypeData.URLField, AppEnvironment.PreviosTypeID).ToString();
				if (string.IsNullOrEmpty(url))
					throw new Exception("Нет формы создания документа");
				string paramStr = "";
				if (Lib.Win.Document.DocumentEnvironment.PersonID > 0)
					paramStr = "&currentperson=" + Lib.Win.Document.DocumentEnvironment.PersonID.ToString();
				if (AppEnvironment.PreviosDirection.Equals(SelectTypeDialog.Direction.Out))
					paramStr += "&docDir=out";
				else if (AppEnvironment.PreviosDirection.Equals(SelectTypeDialog.Direction.In))
					paramStr += "&docDir=in";

				if (paramStr.Length > 0)
				{
					url += (url.IndexOf("?") > 0) ? "&" : "?";
					url += paramStr.TrimStart('&');
				}
				Lib.Win.Document.DocumentEnvironment.IEOpenOnURL(url);
			}
			catch (Exception ex)
			{
				ErrorShower.OnShowError(this, ex.Message, "");
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toolStripMenuItemScanDocImage_Click(object sender, EventArgs e)
		{
			docControl.ScanNewCurrentDoc();
		}

		private void toolStripMenuItemAddImage_Click(object sender, EventArgs e)
		{
			var dialog = new NewImageAddDialog(documentModelCurrent);
			dialog?.Show();
		}

		private void toolStripMenuItemAddEform_Click(object sender, EventArgs e)
		{
			AddEForm();
		}

		private void toolStripMenuItemSpam_Click(object sender, EventArgs e)
		{
			int curFaxID = AppEnvironment.FaxInData.GetFaxIDFromFileName(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(FileName)));
			AppEnvironment.FaxData.MarkSpam(curFaxID, !toolStripMenuItemSpam.Checked);
		}

		private void toolStripMenuItemEditDesc_Click(object sender, EventArgs e)
		{
			try
			{
				int curFaxID = AppEnvironment.FaxInData.GetFaxIDFromFileName(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(FileName)));
				if (curFaxID > 0)
				{
					string descr =
						AppEnvironment.FaxInData.GetField(AppEnvironment.FaxInData.DescriptionField, curFaxID) as string ??
						string.Empty;
					EnterStringDialog dialog = new EnterStringDialog(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_FaxDescr.Message1"),
							AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_FaxDescr.Title1"), descr,
							true, curFaxID);
					dialog.DialogEvent += FaxDescrDialog_DialogEvent;
					dialog.Show();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void FaxDescrDialog_DialogEvent(object source, DialogEventArgs e)
		{
			try
			{
				var dialog = e.Dialog as EnterStringDialog;
				if (dialog == null || dialog.DialogResult != DialogResult.OK)
					return;
				if (!(dialog.Data is int))
					return;
				var id = (int)dialog.Data;
				if (AppEnvironment.FaxInData.SetField(
					AppEnvironment.FaxInData.DescriptionField, SqlDbType.NVarChar, id, dialog.Input))
					AppEnvironment.RefreshDocs();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toolStripMenuItemDocPartDelete_Click(object sender, EventArgs e)
		{
			docControl.TestImage();
			docControl.DeletePart();
		}

		private void toolStripMenuItemDelFrom_Click(object sender, EventArgs e)
		{
			try
			{
				MessageForm dialog = new MessageForm(
						AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message1")
						+ DocumentName +
						AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message2") + System.Environment.NewLine +
						AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message3") + System.Environment.NewLine + System.Environment.NewLine +
						AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message4"),
						AppEnvironment.StringResources.GetString("Confirmation"), MessageBoxButtons.YesNo,
						MessageBoxDefaultButton.Button2)
				{
					Tag = DocumentID
				};
				dialog.DialogEvent += DeleteDocMessageForm_DialogEvent;
				dialog.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void DeleteDocMessageForm_DialogEvent(object source, DialogEventArgs e)
		{
			try
			{
				var dialog = e.Dialog as MessageForm;
				if (dialog == null || dialog.DialogResult != DialogResult.Yes)
					return;

				var docId = (int)dialog.Tag;

				// 28960 Запрет повторного вызова sp_DeleteDoc
				IDocumentRepository documentRepository = new DocumentRepository();
				if (documentRepository.DeleteDoc(-1, docId, true))
					AppEnvironment.RefreshDocs();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toolStripMenuItemDelFromSearch_Click(object sender, EventArgs e)
		{
			if (AppEnvironment.DocData.DeleteFromFound(DocumentID, AppEnvironment.CurEmp.ID))
				AppEnvironment.RefreshDocs();
		}

		private void toolStripMenuItemEndWork_Click(object sender, EventArgs e)
		{
			if (DocumentID <= 0)
				return;
			if (context == null)
				return;
			try
			{
				bool success = true;
				bool readAfterRemove = false;

				if (AppEnvironment.UserSettings.DeleteConfirm)
				{
					bool dontShowDialogAgain = false;
					if (MessageBoxScrollable.Show(AppEnvironment.StringResources.GetString("Confirmation"),
												  AppEnvironment.StringResources.GetString("RemoveMessageOnEndWork"),
												  DocumentName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, this,
												  out dontShowDialogAgain, out AppEnvironment.UserSettings.NeedSave)
						== DialogResult.Yes)
					{
						if (AppEnvironment.UserSettings.NeedSave)
						{
							AppEnvironment.UserSettings.DeleteConfirm = !dontShowDialogAgain;
							AppEnvironment.UserSettings.Save();
						}
					}
					else
					{
						AppEnvironment.UserSettings.NeedSave = false;
						return;
					}
				}

				switch (AppEnvironment.UserSettings.ReadMessageOnEndWork)
				{
					case 0:
						readAfterRemove = true;
						break;
					case 1:
						readAfterRemove = false;
						break;
					case 2:
						bool dontShowDialogAgain = false;
						switch (
							MessageBoxScrollable.Show(AppEnvironment.StringResources.GetString("Confirmation"),
							AppEnvironment.StringResources.GetString("ShouldReadMessageOnEndWork"),
							DocumentName,
							MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, this,
							out dontShowDialogAgain, out AppEnvironment.UserSettings.NeedSave)
							)
						{
							case DialogResult.Yes:
								readAfterRemove = true;
								if (dontShowDialogAgain)
									AppEnvironment.UserSettings.ReadMessageOnEndWork = 0;
								break;
							case DialogResult.No:
								readAfterRemove = false;
								if (dontShowDialogAgain)
									AppEnvironment.UserSettings.ReadMessageOnEndWork = 1;
								break;
							case DialogResult.Cancel:
								AppEnvironment.UserSettings.NeedSave = false;
								return;
						}

						if (AppEnvironment.UserSettings.NeedSave)
							AppEnvironment.UserSettings.Save();
						break;
				}

				success = AppEnvironment.WorkDocData.RemoveDocFromWork(DocumentID, EmployeeCurrent.ID);
				if (success && readAfterRemove)
					success = AppEnvironment.WorkDocData.MarkAsRead(EmployeeCurrent.ID, DocumentID);
				if (success)
				{// Всё прошло хорошо
					AppEnvironment.UndoredoStack.Add("RemoveDocFromWork", AppEnvironment.StringResources.GetString("RemoveDocFromWork"),
							string.Format(AppEnvironment.StringResources.GetString("UndoRemoveDocFromWork"), DocumentName),
							string.Format(AppEnvironment.StringResources.GetString("RedoRemoveDocFromWork"), DocumentName),
							null, new object[] { DocumentID, (context.WorkOrSharedFolderMode() ? context.ID : 0), EmployeeCurrent.ID }, EmployeeCurrent.ID);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		private void SubFormDialog_ResizeEnd(object sender, EventArgs e)
		{
			SaveFormState();
			RefreshStatusBar(sender, e);
		}

		private void docControl_LoadComplete(object sender, EventArgs e)
		{
			UpdateNavigation();
			// Востанавливаю позицию скролинга
			if (_parameters != null)
			{
				docControl.ScrollPositionX = -(int)(_parameters.ActualImageHorizontalScrollValue * docControl.ActualImageHoriszontalScrollMaxValue);
				docControl.ScrollPositionY = -(int)(_parameters.ActualImageVerticalScrollValue * docControl.ActualImageVerticalScrollMaxValue);
			}
		}

		private void linkEFormItem_Click(object sender, EventArgs e)
		{
			try
			{
				ToolStripMenuItem item = sender as ToolStripMenuItem;
				if (item == null)
					return;
				DataRow dr = item.Tag as DataRow;
				if (dr == null)
					return;
				int typeID = (int)dr[AppEnvironment.DocTypeLinkData.ChildTypeIDFeild];
				var fieldID = (int)dr[AppEnvironment.DocLinksData.SubFieldIDField];
				int docID = DocumentID;
				string searchString = "SELECT " + AppEnvironment.DocData.IDField + " FROM " +
									  AppEnvironment.DocData.TableName + " T0 " +
									  "WHERE (EXISTS (SELECT * FROM " + AppEnvironment.DocLinksData.TableName +
									  " TI WHERE TI." + AppEnvironment.DocLinksData.ParentDocIDField + "=" +
									  docID.ToString() +
									  " AND TI." + AppEnvironment.DocLinksData.ChildDocIDField + "=T0." +
									  AppEnvironment.DocData.IDField + " AND TI." +
									  AppEnvironment.DocLinksData.SubFieldIDField + " = " + fieldID.ToString() + "))" +
									  "AND (T0." + AppEnvironment.DocData.DocTypeIDField + " = " + typeID.ToString() +
									  ")";

				DataTable dt = AppEnvironment.DocData.GetDocsByIDQuery(searchString, AppEnvironment.CurCultureInfo.Name);
				if (dt != null && dt.Rows.Count > 0)
				{
					Dialogs.ConfirmTypeDialog dialog = new Dialogs.ConfirmTypeDialog
					{
						TypeID = typeID,
						DocID = docID,
						FieldID = fieldID,
						TypeString = item.Text,
						SearchString = searchString
					};
					dialog.DialogEvent += ConfirmTypeDialog_DialogEvent;
					dialog.Show();
				}
				else
				{
					CreateNewDoc(typeID, docID, fieldID);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void CreateNewDoc(int typeID, int docID, int fieldID)
		{
			string url = AppEnvironment.DocTypeData.GetField(AppEnvironment.DocTypeData.URLField, typeID).ToString();
			string paramStr = ((Lib.Win.Document.DocumentEnvironment.PersonID > 0) ? ("&currentperson=" + Lib.Win.Document.DocumentEnvironment.PersonID.ToString()) : "") + ((docID > 0) ? "&docID=" + docID.ToString() + ((fieldID > 0) ? "&fieldID=" + fieldID.ToString() : "") : "");
			if (string.IsNullOrEmpty(url))
			{
				Kesco.Lib.Win.MessageForm.Show("Нет формы создания документа");
				return;
			}
			if (paramStr.Length > 0)
			{
				url += (url.IndexOf("?") > 0) ? "&" : "?";
				url += paramStr.TrimStart('&');
			}
			Lib.Win.Document.DocumentEnvironment.IEOpenOnURL(url);
		}

		private void ConfirmTypeDialog_DialogEvent(object source, Kesco.Lib.Win.DialogEventArgs e)
		{
			Dialogs.ConfirmTypeDialog dialog = e.Dialog as Dialogs.ConfirmTypeDialog;
			if (dialog == null)
				return;
			if (dialog.DialogResult == DialogResult.Yes)
				CreateNewDoc(dialog.TypeID, dialog.DocID, dialog.FieldID);
		}
	}
}