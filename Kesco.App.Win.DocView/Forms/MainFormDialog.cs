using Kesco.App.Win.DocView.Dialogs;
using Kesco.App.Win.DocView.Extensions;
using Kesco.App.Win.DocView.FolderTree.FolderNodes;
using Kesco.App.Win.DocView.FolderTree.FolderNodes.PathNodes.CatalogNodes;
using Kesco.App.Win.DocView.FolderTree.FolderNodes.WorkNodes;
using Kesco.App.Win.DocView.Grids.Styles;
using Kesco.App.Win.DocView.Misc;
using Kesco.Lib.Win;
using Kesco.Lib.Win.ExtraLog;
using Kesco.Lib.Win.Data.DALC.Documents;
using Kesco.Lib.Win.Data.DALC.Documents.Search;
using Kesco.Lib.Win.Data.Repository;
using Kesco.Lib.Win.Data.Temp.Objects;
using Kesco.Lib.Win.Document;
using Kesco.Lib.Win.Document.Classes;
using Kesco.Lib.Win.Document.Components;
using Kesco.Lib.Win.Document.Controls;
using Kesco.Lib.Win.Document.Dialogs;
using Kesco.Lib.Win.Document.DragDropper;
using Kesco.Lib.Win.Document.EWSMail;
using Kesco.Lib.Win.Document.Items.VarListItem;
using Kesco.Lib.Win.Document.Search;
using Kesco.Lib.Win.Document.Select;
using Kesco.Lib.Win.DocumentImageEditor;
using Kesco.Lib.Win.DocumentImageEditor.Models;
using Kesco.Lib.Win.Error;
using Kesco.Lib.Win.Options;
using Kesco.Lib.Win.Receive;

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using System.Windows.Forms;
using System.Xml;

using static Kesco.Lib.Win.DocumentImageEditor.DocumentImageEditorControl;
using Kesco.Lib.Log;

namespace Kesco.App.Win.DocView.Forms
{
	/// <summary>
	/// Основная форма приложения
	/// </summary>
	public partial class MainFormDialog : Kesco.Lib.Win.FreeDialog
	{
		public MainFormDialog()
		{
			Thread.CurrentThread.CurrentUICulture = AppEnvironment.CurCultureInfo;
			InitializeComponent();
			InitializeTranlation();

			try
			{
				toolBar.ImageScalingSize = new Size((int)(toolBar.ImageScalingSize.Width * Lib.Win.Document.DocumentEnvironment.Dpi / 96), (int)(toolBar.ImageScalingSize.Height * Lib.Win.Document.DocumentEnvironment.Dpi / 96));
				KeyPreview = true;
				keyLocker = new SynchronizedCollection<Keys>();
				showDocsAndMessages = AppEnvironment.General.LoadIntOption("ShowDocAndMessage", 0);

				// setting person word where needed
				menuGotoPerson.Text += AppEnvironment.PersonWord.GetForm(Cases.R, false, false);

				// Init Command Manager
				Slave.DoWork(InitializeCommandManager, null);

				// setting status bar refresh
				statusBarPanelDoc.Text = string.Empty;

				Kesco.Lib.Win.Data.Settings.DS_document = AppEnvironment.ConnectionStringDocument;
				Kesco.Lib.Win.Data.Settings.DS_person = AppEnvironment.ConnectionStringPersons;

				if (!AppEnvironment.IsConnected)
					ErrorMessage(
						AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.MainFormDialog.Error1"),
						AppEnvironment.StringResources.GetString("Error"));

				if (!AppEnvironment.IsConnectedBuh)
					ErrorMessage(
						AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.MainFormDialog.Error2"),
						AppEnvironment.StringResources.GetString("Error"));

				DocumentEnvironment.NewWindow += DocControl_NewWindow;
				DocumentEnvironment.NeedRefresh += new EventHandler(docControl_NeedRefresh);

				// filename, path, page, scrollpositionx, scrollpositiony
				AppEnvironment.General.LoadStringOption("FileName", string.Empty);
				AppEnvironment.General.LoadStringOption("Path", string.Empty);
				AppEnvironment.General.LoadStringOption("ContextMode", Misc.ContextMode.WorkFolder.ToString());

				AppEnvironment.General.LoadIntOption("Page", 0);
				AppEnvironment.General.LoadIntOption("ScrollPositionX", 0);
				AppEnvironment.General.LoadIntOption("ScrollPositionY", 0);

				AppEnvironment.General.LoadIntOption("DocID", 0);
				AppEnvironment.General.LoadIntOption("ImageID", -1);

				// Величина максимальной задержки получения сообщения(макс. время хранения принятого сообщения в буфере сообщений), сек
				// Для изменения значения прописать значение в реестре
				int messageMaxDelayInterval = AppEnvironment.General.LoadIntOption("MessagesRefreshTimeout", 2000);

				// Проверка на диапазон значений. От 1000 милисек до 60000 милисек
				if (messageMaxDelayInterval >= 1000 && messageMaxDelayInterval <= 60000)
					gotMessageTimeout = messageMaxDelayInterval;

				switch (docControl.GetDisplayScaleAlgorithm())
				{
					case InterpolationMode.Low:
						menuScale1.Checked = true;
						break;

					case InterpolationMode.High:
						menuScale2.Checked = true;
						break;

					case InterpolationMode.NearestNeighbor:
						menuScale3.Checked = true;
						break;
				}

				// инициализация датагрида
				docGrid.Init(AppEnvironment.Layout, this);

				// инициализация инфогрида
				infoGrid.Init(AppEnvironment.Layout, this);
				SetInfoPlace();

				// Максимальное число результатов поиска
				maxSearchResults = AppEnvironment.General.LoadIntOption("MaxSearchResults", maxSearchResults);

				// таймер статусбара
				statusBarTimer = new System.Windows.Forms.Timer();
				statusBarTimer.Tick += StatusBarTimerProcessor;

				statusBarTimer.Interval =
					(int)Convert.ToUInt32((DateTime.Today.AddDays(1) - DateTime.Now.AddMinutes(1)).TotalMilliseconds);

				statusBarTimer.Start();

				//обновление статуса 
				if (statusBar != null)
					statusBar.Panels[3].Text = DateTime.Now.ToString("dd.MM.yyyy");

				if (Convert.ToBoolean(AppEnvironment.General.LoadStringOption("CatchScan", false.ToString())))
				{
					KeyboardLLHookProcedure = KeyboardLLHookProc;
					int t = 0;
					while (Lib.Win.HookClass.hHook == 0 && t < 3)
					{
						Lib.Win.HookClass.hHook = Lib.Win.HookClass.SetWindowsHookEx(Lib.Win.HookClass.WH_KEYBOARD_LL, KeyboardLLHookProcedure,
									 Marshal.GetHINSTANCE(Assembly.GetExecutingAssembly().GetModules()[0]), 0);
						t++;
					}
				}

				DocControlComponent.DocumentSaved += docComponent_DocumentSaved;
				DocControlComponent.FaxInContactCreated += Lib.Win.Document.Controls.DocControl.docComponent_FaxInContactCreated;
				docControl.NeedRefreshGrid += docControl_NeedRefreshGrid;
				docGrid.SendRightsHolder.HasBeenUpdated += UpdateSendDocumentsUI;
				docControl.VarListIndexChange += UpdateSendDocumentsUI;

				ConsoleLogger.SetupConsole("ConsoleLogger.txt", "DumpLogger.txt");
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void InitializeTranlation()
		{
			this.menuLinkEform.Text = AppEnvironment.StringResources.GetString("DocGrid.Styles.DBDocsStyle.Message2") + "...";
		}

		#region Variables & Constants
		private readonly CompactDictionaryWithPriority<DocumentIdentifier, DocumentModel> documentModelsCache = 
			new CompactDictionaryWithPriority<DocumentIdentifier, DocumentModel>(1);
		private bool firstAnalizing = true;

		private string fileName;
		private string path;

		private DocumentsCollection documentCollectionCurrent = null;
		public DocumentsCollection DocumentCollectionCurrent => documentCollectionCurrent;
		private DocumentModel documentModelCurrent = null;
		public DocumentModel DocumentModelCurrent => documentModelCurrent;
		public int DocumentID => documentModelCurrent is null ? 0 : documentModelCurrent.DocumentID;

		#region selection cancelling
		private bool canCheck = true;
		private bool newSelectionJustHasBeenCancelled = false;//индикатор отмены смены строки грида при несохранённом изображении документа
		private int lastGrigRowIndex = -1;//сохранённый номер строки грида для текущего документа
		private Node lastSelectedNode = null;
		private readonly System.Windows.Forms.Timer reselectedLastGridRowTimer = new System.Windows.Forms.Timer() { Interval = 300 };//таймер запуска возврата на документ с несохранённым изображением
		#endregion

		internal static int curImageID = -1;
		internal static int curFaxID;
		private string curDocString;
		private bool zoomIsBeingUpdated;

		private Lib.Win.HookProc KeyboardLLHookProcedure;

		private volatile SynchronizedCollection<Keys> keyLocker;

		private System.Timers.Timer timer;
		private bool buttonPush;
		private StringBuilder pushedButton = new StringBuilder();

		private volatile int showDocsAndMessages;
		private volatile int showMessageState;                                                                  // положение infoGrid'а 0- между docGrid и folders, 1 - слева от docConrol, 2 - под DocControl

		public const int MinZoom = 2;                                                                           // минимальный масштаб в %
		public const int MaxZoom = 6500;                                                                        // максимальный масштаб в %
		public string zoom = string.Empty;

		public static bool toTray;                                                                              // Сверуть в трей

		public enum SFIndex                                                                                                     // индексы "особенных" папок
		{
			Faxes = -2,
			None = -1,
			CatalogScan
		}

		public enum ButtonCheck
		{
			No,
			MoveImg,
			SelectAnn,
			SelectingPart,
			Marker,
			Rectangle,
			Text,
			Note,
			ImageStamp
		}

		private ButtonCheck bCheck = ButtonCheck.No;


		internal static int nextPersonID;

		internal static int maxSearchResults = 500;                             // максимальное кол-во результатов поиска

		internal static Receive docChangedReceiver;     // получатель сообщений	об изменении документа
		internal static Receive messageReceiver;                                // получатели сообщений о сообщениях по документу
		internal static Receive faxInReceiver;          // получатели сообщений о входящих факсах

		private System.Windows.Forms.Timer readTimer;                   // таймер прочтения
		private System.Windows.Forms.Timer statusBarTimer;              // таймер для обновления статусбара

		private const int afterLoadTimeout = 300; // таймаут загузки изображения документа
		private System.Timers.Timer afterLoadTimer;

		private const int documentChangeTimeout = 3000;
		private System.Timers.Timer documentChangeTimer;

		private const int documentSelectedTimeout = 700;
		private System.Timers.Timer documentSelectedTimer;

		private int gotMessageTimeout = 2000; // таймаут при получении сообщения
		private System.Timers.Timer gotMessageTimer;
		private BackgroundWorker docMessageMarker; // фоновый проставитель статуса Прочитано / НеПрочитано выделенных для документов

		private System.Windows.Forms.Timer folderUpdateTimer;

		private const int gotFaxTimeout = 2000; // таймаут при получении факсов
		private System.Timers.Timer gotFaxTimer;
		private BackgroundWorker gotFaxProcessor;

		internal static string returnFileName;                                  // имя файла возврата
		internal static int returnID;                                                   // id документа возврата (0 если нет)
		internal static bool returnForce;                                               // Принудительная загрузка документа из внешнего архива
		internal static string returnPath;                                              // путь для документа возврата (null если отсутствует)
		internal static Context returnContext;                  // контекст возврата

		// настройки пользователя

		internal static int templateDocTypeID = -1;                             // шаблонный тип документа
		internal static DateTime templateDocDate = DateTime.MinValue; // шаблонная дата документа
		internal static int[] templatePersonIDs;                        // шаблонные коды лиц

		internal static string personParamStr = "clid=4&return=1";                              // параметры URL'а выбора лиц
		internal static string userParamStr = "clid=3&return=1&UserOur=true&UserAccountDisabled=0";     // параметры URL'а выбора сотрудника
		internal static string userMultipleParamStr = "clid=3&return=2&UserOur=true&UserAccountDisabled=0";     // параметры URL'а выбора сотрудников (множественный)

		internal static Dialogs.ChangesDialog changesDialog;

		public delegate void RestoreDelegate();

		internal static bool stateLoaded;

		private FormWindowState lastGoodState = FormWindowState.Normal;

		private FileInfo oldFileInfo;

		bool openDocWin;

		private MailingListManageDialog mlmDialog;

		int eformID;
		int documentIDfromMessage;
		int transID;
		int linksID;
		int document1СID;
		int signID;

		private SynchronizedCollection<string> _ignoreDocChanges = new SynchronizedCollection<string>();
		private SynchronizedCollection<string> _gotFax = new SynchronizedCollection<string>();
		private SynchronizedCollection<object[]> _markDocMessagesArgs = new SynchronizedCollection<object[]>();
		private static readonly object _gotUpdatedDocsCodeLock = new object();
		private static int _gotUpdatedDocsCode = 0;

		#endregion

		#region Accessors

		public Context curContext
		{
			get
			{
				return folders.GetContext() ?? new Context(Misc.ContextMode.None);
			}
		}

		public int curEmpID
		{
			get
			{
				try
				{
					if (curContext.Emp != null)
						return curContext.Emp.ID;
					var workNode = folders.SelectedNode as FolderTree.FolderNodes.WorkNodes.WorkNode;
					if (workNode != null && workNode.Emp != null)
						return workNode.Emp.ID;
					return AppEnvironment.CurEmp.ID;
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
				return -1;
			}
		}

		#endregion

		#region Instance...

		public void RestoreWindow(string argStr, IntPtr wndHandle)
		{
			GetFromTray();

			if (string.IsNullOrEmpty(argStr))
				return;

			CursorSleep();

			string[] args = Regex.Split(argStr, System.Environment.NewLine);
			if (!Program.TryExitCheck(args))
				ExitApp();

			CursorWake();
		}

		#endregion

		#region TiffAnnotation Select Tool

		private void On_SetMarkerTiffAnnotation(CommandManagement.Command cmd)=>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.Marker);

		private void On_SetFrameTiffAnnotation(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.Frame);

		private void On_SetSimpleTextTiffAnnotation(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.SimpleText);

		private void On_SetTextWithBackgroundTiffAnnotation(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.SetTiffAnnotationOnFragment(EditorAnnotationType.TextWithBackground);

		private void On_SetStamp(CommandManagement.Command cmd)
		{
			try
			{
				buttonSetStamp.Checked = true;

				var dlg = new SelectStampDialog(docControl.DmiImageID);

				dlg.ResultEvent += (o, e) =>
				{
					if (e.Result == DialogResult.OK && dlg.TryGetPreparedStamp(out StampCollection sc))
					{
						docControl.DocControlImageEditor.PromptToSetStamp(sc);
					}
					else
					{
						buttonSetStamp.Checked = false;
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

		private void On_SetDSP(CommandManagement.Command cmd)
		{
			try
			{
				buttonSetDSP.Checked = true;
				var stampCollection = new StampCollection(0, 101, (Image)DocumentEnvironment.GetDSP().Clone(), null);
				docControl.DocControlImageEditor.PromptToSetStamp(stampCollection);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		#region Annotation Show
		private void On_HideAllTiffAnnotations(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.HideAll;
			mIHideAllTiffAnnotations.Checked = true;
			mIShowCurrentUserTiffAnnotationsOnly.Checked = false;
			mIShowAllTiffAnnotations.Checked = false;

			foreach (var item in GetTiffAnnotationOiGroupMenuItems())
			{
				item.Checked = false;
			}
		}

		private void On_ShowCurrentUserTiffAnnotationsOnly(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowCurrentUserOnly;
			mIHideAllTiffAnnotations.Checked = false;
			mIShowCurrentUserTiffAnnotationsOnly.Checked = true;
			mIShowAllTiffAnnotations.Checked = false;

			foreach (var item in GetTiffAnnotationOiGroupMenuItems())
			{
				item.Checked = item.Tag is OiGroupTag ogt && ogt.OiGroup == DocumentEnvironment.CurEmp.ShortName;
			}
		}

		private void On_ShowAllTiffAnnotations(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowAll;
			mIHideAllTiffAnnotations.Checked = false;
			mIShowCurrentUserTiffAnnotationsOnly.Checked = false;
			mIShowAllTiffAnnotations.Checked = true;

			foreach (var item in GetTiffAnnotationOiGroupMenuItems())
			{
				item.Checked = true;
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
			if (sender is MenuItem mi && mi.Tag is OiGroupTag)
			{
				mi.Checked = !mi.Checked;

				var oiGroupsMenu = GetTiffAnnotationOiGroupMenuItems()
					.Where(x => x.Checked)
					.Select(x => (x.Tag as OiGroupTag).OiGroup)
					.ToHashSet();

				docControl.DocControlImageEditor.TiffAnnotationOiGroupsForView = oiGroupsMenu;
				mIHideAllTiffAnnotations.Checked = false;
				mIShowCurrentUserTiffAnnotationsOnly.Checked = false;
				mIShowAllTiffAnnotations.Checked = false;
				docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowGroup;
			}
		}

		private IEnumerable<MenuItem> GetTiffAnnotationOiGroupMenuItems()
		{
			var items = new MenuItem[mINotes.MenuItems.Count];
			mINotes.MenuItems.CopyTo(items, 0);
			return items.Where(x => x.Tag is OiGroupTag);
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
				MenuItem[] items = [.. GetTiffAnnotationOiGroupMenuItems()];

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
			if (Disposing || IsDisposed || e.ModificationType == Lib.Win.DocumentImageEditor.ModificationType.Edit)
			{
				return;
			}

			this.SafeThreadInvoke(() =>
			{
				try
				{
					var oiGroupsEditorFull = docControl.DocControlImageEditor.TiffAnnotationOiGroupsFull;
					MenuItem[] items = [.. GetTiffAnnotationOiGroupMenuItems()];
					var oiGroupsMenu = items.Select(x => (x.Tag as OiGroupTag).OiGroup).ToHashSet();

					if (oiGroupsMenu.Except(oiGroupsEditorFull) is IEnumerable<string> rest && rest.Any())
					{
						foreach (var oig in rest)
						{
							mINotes.MenuItems.Remove(items.FirstOrDefault(x => x.Tag is OiGroupTag ogt && ogt.OiGroup == oig));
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

							var mi = new MenuItem(oiTag.Text) { Tag = oiTag };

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
								mIHideAllTiffAnnotations.Checked = false;
								mIShowCurrentUserTiffAnnotationsOnly.Checked = false;
								mIShowAllTiffAnnotations.Checked = false;
								docControl.DocControlImageEditor.FilteringTiffAnnotations = FilteringTiffAnnotationsType.ShowGroup;
							};

							mISeparator.Visible = true;
							mINotes.MenuItems.Add(mi);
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

		#region Args, Analyze Args

		/// <summary>
		/// Анализ аргументов запуска приложения
		/// </summary>
		/// <param name="argsString"></param>
		/// <returns></returns>
		private bool AnalyzeArgsFileName(string argsString)
		{
			if (Disposing || IsDisposed)
				return false;

			string argPath = string.Empty;
			try
			{
				if (File.Exists(argsString))
				{
					var fileInfo = new FileInfo(argsString);
					if (Lib.Win.Document.DocumentEnvironment.DocIsPrintedFromUDC(fileInfo.FullName))
					{
						return DocIsPrintedFromUDCHandler(fileInfo);
					}
					if(fileInfo.Length > 12)
					{
						var lp = ImageToSendLogParameters.FetchMarkAndGetImageToSendLogParameters(fileInfo);

						if (DocIsSaved(lp, out int docId))
						{
							Lib.Win.MessageForm mf = new Lib.Win.MessageForm(
								AppEnvironment.StringResources.GetString("MainFormDialog.SavedImage.Message_1"),
								AppEnvironment.StringResources.GetString("Confirmation"),
								MessageBoxButtons.YesNo);

							mf.Tag = new Tuple<int, int, string>(docId, lp.ImageId, fileInfo.FullName);
							mf.DialogEvent += SavedImage_DialogEvent;
							mf.Show();

							return false;
						}
					}

					AppEnvironment.General.Option("FileName").Value = fileInfo.FullName;

					if (fileInfo.Directory != null)
						argPath = fileInfo.Directory.FullName;
					Console.WriteLine("{0}: {1}", DateTime.Now.ToString("HH:mm:ss fff"), argPath);
				}
				else if (Directory.Exists(argsString))
				{
					var dirInfo = new DirectoryInfo(argsString);
					argPath = Path.Combine(dirInfo.Parent == null ? "" : dirInfo.Parent.FullName, dirInfo.Name);
					
					if (!string.IsNullOrEmpty(Lib.Win.Document.DocumentEnvironment.PrinterPath) && Lib.Win.Document.DocumentEnvironment.PrinterPath.Equals(argPath, StringComparison.CurrentCultureIgnoreCase))
					{
						argPath = "";
						return false;
					}
				}

				if (argPath.Length > 0)
				{
					AppEnvironment.General.Option("Path").Value = argPath;
					AppEnvironment.General.Option("ContextMode").Value = ParsePath(argPath).ToString();
				}
				return true;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
				return false;
			}
		}

		/// <summary>
		/// Обработчик печати архивом документов. Если внешнее приложение отправило на печать в принтер "Архив документов"
		/// </summary>
		/// <param name="fileInfo"></param>
		/// <returns></returns>
		private bool DocIsPrintedFromUDCHandler(FileInfo fileInfo)
		{
			if (Lib.Win.Document.Checkers.TestPrinter.CheckPrinterProfileAsync())
			{
				var r = new Regex(@"^#(?<image>\d+)(\(\d+\))?(#(?<type>\d+))?(\(\d+\))?\.tif$");
				Match m = r.Match(fileInfo.Name);
				
				if (m.Success)
				{
					if (!int.TryParse(m.Groups["image"].Value, out int docId) || !AppEnvironment.DocData.IsDocAvailable(docId))
					{
						docId = 0;
					}
					if (string.IsNullOrEmpty(m.Groups["type"].Value) || !int.TryParse(m.Groups["type"].Value, out int typeId))
					{
						typeId = 0;
					}

					ServerInfo server = DocumentEnvironment.GetRandomLocalServer();
					var im = new ImageModel(fileInfo.Name);
					int count = im.PagesAllCount;
					var extension = DocumentEnvironment.DocImageData.GetStandardExtensionName(im.ImageFileFormatOrigin);
					string fileName = AppEnvironment.GenerateFileName(extension);
					string path = server.Path + "\\TEMP\\" + fileName;

					if (File.Exists(path))
					{
						File.Delete(path);
					}

					DateTime creationTime = fileInfo.CreationTimeUtc;
					File.Move(fileInfo.FullName, path);
					int imgID = 0;

					AppEnvironment.DocImageData.DocImageInsert(
						server.ID, fileName, ref imgID, ref docId, 0, "",
						DateTime.MinValue, "", "", false, creationTime, 0,
						false, typeId, extension, count);

					if (docControl.DocumentID == docId)
					{
						docControl.RefreshDoc();
					}
					else
					{
						int dialIndex = -1;
						for (int i = 0; i < AppEnvironment.OpenDocs.Count && dialIndex == -1; i++)
							if (AppEnvironment.OpenDocs[i].Key == docId)
								dialIndex = i;

						if (dialIndex > -1)
						{
							var dial = AppEnvironment.OpenDocs[dialIndex].Value as SubFormDialog;
							if (dial != null)
							{
								dial.DocControl.RefreshDoc();
								if (dial.WindowState == FormWindowState.Minimized)
									dial.WindowState = FormWindowState.Normal;
								dial.Show();
								dial.BringToFront();
							}
						}
						else
						{
							returnID = docId;
							AppEnvironment.CmdManager.Commands["Return"].Execute();
						}
					}

					return false;
				}
				else
				{
					this.SafeThreadInvoke(() =>
					{
						Lib.Win.Document.DocumentEnvironment.AddTmpFile(
							"", fileInfo.FullName, Lib.Win.Document.DocumentEnvironment.IsPdf(fileInfo.FullName));

						var docInitParams = new DocumentInitParameters(
							DocumentSource.FreeFolder,
							AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.AnalyzeArgsFileName.Title1"))
						{
							SendRight = SendRight.CanPrint,
							FileName = fileInfo.FullName,
						};

						var dm = new DocumentModel(docInitParams);

						var subDialog = new SubFormDialog(dm, new Context(Misc.ContextMode.None));
						subDialog.Tag = Lib.Win.Document.DocumentEnvironment.GetPrinterDocParams(fileInfo.FullName);
						subDialog.SetSave();
						subDialog.Show();
					});
				}
			}
			else
			{
				AppEnvironment.ReprintArgs = Lib.Win.Document.DocumentEnvironment.GetPrinterDocParams(fileInfo.FullName) ?? new object[] { fileInfo.FullName };
				Slave.DeleteFile(fileInfo.FullName);
				AppEnvironment.CmdManager.Commands["Reprint"].Execute();
			}
			return false;
		}

		private bool DocIsSaved(ImageToSendLogParameters logP, out int docId)
		{
			docId = 0;

			if (logP is null || logP.ImageId < 1)
			{
				return false;
			}

			docId = AppEnvironment.DocImageData.GetDocIntField(AppEnvironment.DocImageData.DocIDField, logP.ImageId);

			if (docId < 1)
			{
				return false;
			}

			return true;
		}

		private void SavedImage_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			var tag = e.Dialog.Tag as Tuple<int, int, string>;
			if (e.Dialog.DialogResult == DialogResult.Yes)
			{
				MainFormDialog.returnID = tag.Item1;
				AppEnvironment.General.Option("ImageID").Value = tag.Item2;
				MainFormDialog.returnForce = true;
				MainFormDialog.returnContext = null;
				AppEnvironment.CmdManager.Commands["Return"].Execute();
			}
			else
			{
				AppEnvironment.General.Option("FileName").Value = tag.Item3;
				var argPath = Path.GetDirectoryName(tag.Item3);
				AppEnvironment.General.Option("Path").Value = argPath;
				AppEnvironment.General.Option("ContextMode").Value = ParsePath(argPath).ToString();
				LoadFolders();
			}
		}

		private Misc.ContextMode ParsePath(string argPath)
		{
			try
			{
				if (Lib.Win.Document.DocumentEnvironment.IsConnectedDocs &&
					Lib.Win.Document.DocumentEnvironment.GetServers().Any(t => argPath.StartsWith(t.Path, StringComparison.OrdinalIgnoreCase)))
					return Misc.ContextMode.Catalog;

				SFIndex matchedIndex = SFIndex.None;

				if (Lib.Win.Document.DocumentEnvironment.IsConnectedDocs &&
					Lib.Win.Document.DocumentEnvironment.GetServers().Any(t => !string.IsNullOrEmpty(t.ScanPath) && argPath.StartsWith(t.ScanPath, StringComparison.OrdinalIgnoreCase))) // special folder scan
				{
					matchedIndex = SFIndex.CatalogScan;
				}

				if (Lib.Win.Document.DocumentEnvironment.IsConnectedDocs &&
					Lib.Win.Document.DocumentEnvironment.GetServers().Any(t => !string.IsNullOrEmpty(t.FaxPath) && argPath.StartsWith(t.FaxPath, StringComparison.OrdinalIgnoreCase))) // special folder fax
				{
					matchedIndex = SFIndex.Faxes;
				}


				switch (matchedIndex)
				{
					case SFIndex.CatalogScan:
						return Misc.ContextMode.Scaner;

					case SFIndex.Faxes:
						return Misc.ContextMode.FaxIn;          // переделать
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			return Misc.ContextMode.SystemFolder;
		}

		#endregion

		#region Color & Scale
		private void menuScale1_Click(object sender, EventArgs e)
		{
			menuScale1.Checked = docControl.SetDisplayScaleAlgorithm(InterpolationMode.Low);
			menuScale2.Checked = false;
			menuScale3.Checked = false;
		}

		private void menuScale2_Click(object sender, EventArgs e)
		{
			menuScale1.Checked = false;
			menuScale2.Checked = docControl.SetDisplayScaleAlgorithm(InterpolationMode.High);
			menuScale3.Checked = false;
		}

		private void menuScale3_Click(object sender, EventArgs e)
		{
			menuScale1.Checked = false;
			menuScale2.Checked = false;
			menuScale3.Checked = docControl.SetDisplayScaleAlgorithm(InterpolationMode.NearestNeighbor);
		}
		#endregion

		#region DocImageDesign
		private void menuDocImageAdditionalIcons_Click(object sender, EventArgs e)
		{
			menuDocImageAdditionalIcons.Checked = !menuDocImageAdditionalIcons.Checked;
			docControl.ShowDocImageAdditionalIcons(menuDocImageAdditionalIcons.Checked);

			//записываем новое значение параметра
			Lib.Win.Document.DocumentEnvironment.Layout.OptionForced<int>("ShowAdditionalIcons").Value = menuDocImageAdditionalIcons.Checked ? 1 : 0;
			Lib.Win.Document.DocumentEnvironment.Layout.Option("ShowAdditionalIcons").Save();

			foreach (var pair in AppEnvironment.OpenDocs)
			{
				if (pair.Value is SubFormDialog sfd)
				{
					sfd.DocControl.ShowDocImageAdditionalIcons(menuDocImageAdditionalIcons.Checked);
				}
			}
		}

		private void menuDocImageUseConversations_Click(object sender, EventArgs e) //менюшка включения бесед. пока не используем
		{
			menuDocImageUseConversations.Checked = !menuDocImageUseConversations.Checked;
			docControl.UseDocImageConversations(menuDocImageUseConversations.Checked);

			//записываем новое значение параметра
			Lib.Win.Document.DocumentEnvironment.Layout.OptionForced<int>("UseConversations").Value = menuDocImageUseConversations.Checked ? 1 : 0;
			Lib.Win.Document.DocumentEnvironment.Layout.Option("UseConversations").Save();

			foreach (var pair in AppEnvironment.OpenDocs)
			{
				if (pair.Value is SubFormDialog sfd)
				{
					sfd.DocControl.UseDocImageConversations(menuDocImageUseConversations.Checked);
				}
			}
		}
		#endregion

		#region CommandManager
		private void InitializeCommandManager(object sender, DoWorkEventArgs e)
		{
			try
			{
				var cl = AppEnvironment.CmdManager.Commands;

				// Show web panel
				if (showWebPanelButton != null)
				{
					cl.Add(new CommandManagement.Command("ShowWeb", On_ShowWeb, UpdateCommand_ShowWeb));
					cl["ShowWeb"].CommandInstances.Add(new Object[] { menuShowWebPanel, showWebPanelButton });
				}

				//show info
				if (tBBShowMessage != null)
				{
					cl.Add(new CommandManagement.Command("ShowMessage", On_ShowMessage, UpdateCommand_ShowMessage));
					cl["ShowMessage"].CommandInstances.Add(new Object[] { menuShowMessage, tBBShowMessage });
				}

				// Save
				cl.Add(new CommandManagement.Command("Save", On_Save, UpdateCommand_Save));
				cl["Save"].CommandInstances.Add(new Object[] { menuSave, saveButton });

				// Print
				if (printButton != null)
				{
					cl.Add(new CommandManagement.Command("Print", On_Print, null)); //UpdateCommand_Print));
					cl["Print"].CommandInstances.Add([menuPrintImage, printButton]);
				}

				// Print document
				cl.Add(new CommandManagement.Command("PrintDoc", On_PrintDoc, null));//, UpdateCommand_PrintDoc));
				cl["PrintDoc"].CommandInstances.Add(menuPrintDoc);

				//// Print Folder
				//cl.Add(new CommandManagement.Command("PrintFolder", On_PrintFolder, null));// UpdateCommand_PrintFolder));
				//cl["PrintFolder"].CommandInstances.Add(new Object[] { menuPrintFolder });

				// Open Folder
				if (openFolderButton != null)
				{
					cl.Add(new CommandManagement.Command("OpenFolder", On_OpenFolder, null));
					cl["OpenFolder"].CommandInstances.Add([menuOpenFolder, openFolderButton]);
				}

				// Zoom
				cl.Add(new CommandManagement.Command("Zoom", On_Zoom, UpdateCommand_Zoom));
				cl["Zoom"].CommandInstances.Add([menuZoomChose]);

				// ZoomIn
				cl.Add(new CommandManagement.Command("ZoomIn", On_ZoomIn, UpdateCommand_ZoomIn));
				cl["ZoomIn"].CommandInstances.Add(menuZoomIn);

				// ZoomOut
				cl.Add(new CommandManagement.Command("ZoomOut", On_ZoomOut, UpdateCommand_ZoomOut));
				cl["ZoomOut"].CommandInstances.Add(menuZoomOut);

				// Selection
				cl.Add(new CommandManagement.Command("Selection", On_Selection, UpdateCommand_Selection));
				cl["Selection"].CommandInstances.Add(menuSelection);

				// ZoomSelection
				cl.Add(new CommandManagement.Command("ZoomSelection", On_ZoomSelection, UpdateCommand_ZoomSelection));
				cl["ZoomSelection"].CommandInstances.Add(menuZoomSelection);

				// SaveSelected
				cl.Add(new CommandManagement.Command("SaveSelected", On_SaveSelected, UpdateCommand_SaveSelected));
				cl["SaveSelected"].CommandInstances.Add([menuItemSaveSelected, saveSelectedButton]);

				// SaveSelectedAsStamp
				cl.Add(new CommandManagement.Command("SaveSelectedAsStamp", On_SaveSelectedAsStamp, UpdateCommand_SaveSelectedAsStamp));
				cl["SaveSelectedAsStamp"].CommandInstances.Add(menuItemSaveSelectedAsStamp);

				// ColumnsSettings
				cl.Add(new CommandManagement.Command("Columns", On_Columns, UpdateCommand_Columns));
				cl["Columns"].CommandInstances.Add(mIColumns);

				// ResetColumnsSettings
				cl.Add(new CommandManagement.Command("ResetColumns", On_ResetColumns, null));

				// PageBack
				cl.Add(new CommandManagement.Command("PageBack", On_PageBack, UpdateCommand_PageBack));
				cl["PageBack"].CommandInstances.Add(menuPageBack);

				// PageForward
				cl.Add(new CommandManagement.Command("PageForward", On_PageForward, UpdateCommand_PageForward));
				cl["PageForward"].CommandInstances.Add(menuPageForward);

				// RotateCW
				cl.Add(new CommandManagement.Command("RotateCW", On_RotateCW, UpdateCommand_Rotate));
				cl["RotateCW"].CommandInstances.Add(menuRotateCW);

				// RotateCCW
				cl.Add(new CommandManagement.Command("RotateCCW", On_RotateCCW, UpdateCommand_Rotate));
				cl["RotateCCW"].CommandInstances.Add(menuRotateCCW);

				// Refresh
				cl.Add(new CommandManagement.Command("Refresh", On_Refresh, null));
				cl["Refresh"].CommandInstances.Add([menuRefresh, refreshButton]);

				// Refresh Docs
				cl.Add(new CommandManagement.Command("RefreshDocs", On_RefreshDocs, null));

				// Refresh Work Folders
				cl.Add(new CommandManagement.Command("RefreshWorkFolders", On_RefreshWorkFolders, null));

				// SendMessage
				if (sendMessageButton != null && !cl.Contains("SendMessage"))
				{
					cl.Add(new CommandManagement.Command("SendMessage", On_SendMessage, UpdateCommand_SendMessage));
					cl["SendMessage"].CommandInstances.Add([menuSendMessage, sendMessageButton]);
				}

				// SendMessage
				cl.Add(new CommandManagement.Command("RefreshInfo", On_RefreshInfo, UpdateCommand_RefreshInfo));

				// SendEmail
				cl.Add(new CommandManagement.Command("SendEmail", EmailDocuments, null));
				cl["SendEmail"].CommandInstances.Add([
					menuItemSendEmailOfMenuSend,
					menuItemSendEmailOfDocMenu,
					menuItemSendEmailOfSendDocumentsOutButton,
					buttonSendDocumentsFromArchiveJustEmail]);

				// SaveToFile
				cl.Add(new CommandManagement.Command("SaveToDisk", SaveToDiskDocuments, null));
				cl["SaveToDisk"].CommandInstances.Add([
					menuItemSaveToDiskOfMenuSend,
					menuItemSaveToDiskOfDocMenu,
					menuItemSaveToDiskOfSendDocumentsOutButton,
					buttonSendDocumentsFromArchiveJustSaveToDisk]);

				// Doc Properties
				cl.Add(new CommandManagement.Command("DocProperties", On_DocProperties, UpdateCommand_DocProperties));
				cl["DocProperties"].CommandInstances.Add(new Object[] { menuDocPropertes, propertiesButton });

				// DB Doc Properties
				cl.Add(new CommandManagement.Command("DocProperties_DBDoc", On_DocProperties_DBDoc_Or_SaveToDB, null));

				// Save to DB
				cl.Add(new CommandManagement.Command("SaveToDB", On_DocProperties_DBDoc_Or_SaveToDB, null));

				// Search
				cl.Add(new CommandManagement.Command("Search", On_Search, UpdateCommand_Search));
				cl["Search"].CommandInstances.Add(new Object[] { menuSearch, buttonSearch });

				// Search
				cl.Add(new CommandManagement.Command("FindID", On_FindID, UpdateCommand_FindID));
				cl["FindID"].CommandInstances.Add(new Object[] { menuFindID });

				// Settings Messages
				cl.Add(new CommandManagement.Command("SettingsMessages", On_SettingsMessages, null));
				cl["SettingsMessages"].CommandInstances.Add(new Object[] { menuSettingsMessages });

				// Settings Faxes
				cl.Add(new CommandManagement.Command("SettingsFaxes", On_SettingsFaxes, null));
				cl["SettingsFaxes"].CommandInstances.Add(new Object[] { menuSettingsFaxes });

				// Settings Mailing Lists
				cl.Add(new CommandManagement.Command("SettingsMailingLists", On_SettingsMailingLists, null));
				cl["SettingsMailingLists"].CommandInstances.Add(new Object[] { menuSettingsMailingLists });

				// Settings documents load
				cl.Add(new CommandManagement.Command("SettingsDocumentLoad", On_SettingsDocumentLoad, null));
				cl["SettingsDocumentLoad"].CommandInstances.Add(new Object[] { menuSettingsShow });

				// Settings Group Order
				cl.Add(new CommandManagement.Command("SettingsGroupOrder", On_SettingsGroupOrder, UpdateCommand_SettingsGroupOrder));
				cl["SettingsGroupOrder"].CommandInstances.Add(new Object[] { menuSettingsGroupOrder, settingsGroupOrderButton });

				// Mark Read Messages
				cl.Add(new CommandManagement.Command("MarkReadMessages", On_MarkReadMessages, null));

				// Select Highlighter
				cl.Add(new CommandManagement.Command("SetMarkerTiffAnnotation", On_SetMarkerTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				cl["SetMarkerTiffAnnotation"].CommandInstances.Add(new Object[] { mISetMarkerTiffAnnotation, buttonSetMarkerTiffAnnotation });

				// Select Rectangle
				cl.Add(new CommandManagement.Command("SetFrameTiffAnnotation", On_SetFrameTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				cl["SetFrameTiffAnnotation"].CommandInstances.Add(new Object[] { mISetFrameTiffAnnotation, buttonSetFrameTiffAnnotation });

				// Select Text
				cl.Add(new CommandManagement.Command("SetSimpleTextTiffAnnotation", On_SetSimpleTextTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				cl["SetSimpleTextTiffAnnotation"].CommandInstances.Add(new Object[] { mISetSimpleTextTiffAnnotation, buttonSetSimpleTextTiffAnnotation });

				// Select Note
				cl.Add(new CommandManagement.Command("SetTextWithBackgroundTiffAnnotation", On_SetTextWithBackgroundTiffAnnotation, UpdateCommand_SetTiffAnnotation));
				cl["SetTextWithBackgroundTiffAnnotation"].CommandInstances.Add(new Object[] { mISetTextWithBackgroundTiffAnnotation, buttonSetTextWithBackgroundTiffAnnotation });

				// Show All Annotation Group
				cl.Add(new CommandManagement.Command("ShowAllTiffAnnotations", On_ShowAllTiffAnnotations, UpdateCommand_ShowAllTiffAnnotations));
				cl["ShowAllTiffAnnotations"].CommandInstances.Add(new Object[] { mIShowAllTiffAnnotations });

				// Hide All Annotation Group
				cl.Add(new CommandManagement.Command("HideAllTiffAnnotations", On_HideAllTiffAnnotations, UpdateCommand_HideAllTiffAnnotations));
				cl["HideAllTiffAnnotations"].CommandInstances.Add(new Object[] { mIHideAllTiffAnnotations });

				// Show Only  Self Annotation Group
				cl.Add(new CommandManagement.Command("ShowCurrentUserTiffAnnotationsOnly", On_ShowCurrentUserTiffAnnotationsOnly, UpdateCommand_ShowCurrentUserTiffAnnotationsOnly));
				cl["ShowCurrentUserTiffAnnotationsOnly"].CommandInstances.Add(new Object[] { mIShowCurrentUserTiffAnnotationsOnly });

				// Select ImageStamp
				cl.Add(new CommandManagement.Command("SetStamp", On_SetStamp, UpdateCommand_SetStamp));
				cl["SetStamp"].CommandInstances.Add(new Object[] { mISetStamp, buttonSetStamp });

				// Select StampDSP
				cl.Add(new CommandManagement.Command("SetDSP", On_SetDSP, UpdateCommand_SetDSP));
				cl["SetDSP"].CommandInstances.Add(new Object[] { miSetDSP, buttonSetDSP });

				// Select Links
				cl.Add(new CommandManagement.Command("Links", On_Links, UpdateCommand_Links));
				cl["Links"].CommandInstances.Add(new Object[] { linksButton });

				// GotoCatalog
				cl.Add(new CommandManagement.Command("GotoCatalog", On_GotoCatalog, UpdateCommand_GotoCatalog));
				cl["GotoCatalog"].CommandInstances.Add(new Object[] { menuGotoCatalog, gotoFoloderButton });

				// GotoFound
				cl.Add(new CommandManagement.Command("GotoFind", On_GotoFound, UpdateCommand_GotoFound));
				cl["GotoFind"].CommandInstances.Add(menuGotoFind);

				// GotoWorkFolder
				cl.Add(new CommandManagement.Command("GotoWorkFolder", On_GotoWorkFolder, UpdateCommand_GotoWorkFolder));
				cl["GotoWorkFolder"].CommandInstances.Add(new Object[] { menuGotoWorkFolder, gotoWorkFolderButton });

				// GotoScaner
				cl.Add(new CommandManagement.Command("GotoScaner", On_GotoScaner, UpdateCommand_GotoScaner));
				cl["GotoScaner"].CommandInstances.Add(new Object[] { menuGotoScaner, gotoScanerButton });

				// GotoFaxIn
				cl.Add(new CommandManagement.Command("GotoFaxIn", On_GotoFaxIn, UpdateCommand_GotoFaxIn));
				cl["GotoFaxIn"].CommandInstances.Add(new Object[] { menuGotoFaxIn, gotoFaxInButton });
				cl.Add(new CommandManagement.Command("NewWindow", On_NewWindow, UpdateCommand_NewWindow));
				cl["NewWindow"].CommandInstances.Add(new Object[] { menuNewWindow, windowButton });
				cl.Add(new CommandManagement.Command("Return", On_Return, null));
				cl.Add(new CommandManagement.Command("Reprint", On_Reprint, null));

				// Settings Filter
				cl.Add(new CommandManagement.Command("SettingsFilter", On_SettingsFilter, UpdateCommand_SettingsFilter));
				cl["SettingsFilter"].CommandInstances.Add(new Object[] { menuSettingsFilter, settingsFilterButton });
				cl.Add(new CommandManagement.Command("SettingsFolder", On_SettingsFolder, UpdateCommand_SettingsFolder));
				cl["SettingsFolder"].CommandInstances.Add(menuItemFolders);

				// SavePart
				if (savePartButton != null && !cl.Contains("SavePart"))
				{
					cl.Add(new CommandManagement.Command("SavePart", On_SavePart, UpdateCommand_SavePart));
					cl["SavePart"].CommandInstances.Add(new Object[] { menuSavePart, savePartButton });
				}

				// PageMoveForward
				cl.Add(new CommandManagement.Command("PageMoveForward", On_PageMoveForward, UpdateCommand_PageMoveForward));
				cl["PageMoveForward"].CommandInstances.Add(new Object[] { menuPageMoveForward });

				// PageMoveBack
				cl.Add(new CommandManagement.Command("PageMoveBack", On_PageMoveBack, UpdateCommand_PageMoveBack));
				cl["PageMoveBack"].CommandInstances.Add(new Object[] { menuPageMoveBack });

				// Fax Description Edit
				cl.Add(new CommandManagement.Command("FaxDescriptionEdit", On_FaxDescr, UpdateCommand_FaxDescr));
				cl["FaxDescriptionEdit"].CommandInstances.Add(new Object[] { menuFaxDescr });

				// Fax To Spam
				cl.Add(new CommandManagement.Command("FaxToSpam", On_FaxToSpam, UpdateCommand_FaxToSpam));
				cl["FaxToSpam"].CommandInstances.Add(new Object[] { menuSpam });

				// Link Doc
				cl.Add(new CommandManagement.Command("LinkDoc", On_LinkDoc, UpdateCommand_LinkDoc));
				cl["LinkDoc"].CommandInstances.Add(new Object[] { menuLinkDoc });

				// Refresh Links
				cl.Add(new CommandManagement.Command("RefreshLinks", On_RefreshLinks, null));

				// AddDocData
				cl.Add(new CommandManagement.Command("AddDocData", On_AddDocData, null));
				cl["AddDocData"].CommandInstances.Add(new Object[] { menuAddDocData });

				// Select Person Folder
				cl.Add(new CommandManagement.Command("SelectPersonFolder", On_SelectPersonFolder, null));

				// Add EForm To Doc
				cl.Add(new CommandManagement.Command("AddEForm", On_AddEForm, UpdateCommand_AddEForm));
				cl["AddEForm"].CommandInstances.Add(new Object[] { menuAddEForm });

				// Delete Doc
				cl.Add(new CommandManagement.Command("DeleteDoc", On_DeleteDoc, null));
				cl["DeleteDoc"].CommandInstances.Add(new Object[] { menuDelete });

				//ScanCurrentDocument
				cl.Add(new CommandManagement.Command("ScanCurrentDocument", On_ScanCurrentDocument, UpdateCommand_ScanCurrentDocument));
				cl["ScanCurrentDocument"].CommandInstances.Add(new Object[] { menuScanCurrentDoc });

				//AddImageCurrentDoc
				cl.Add(new CommandManagement.Command("AddImageCurrentDoc", On_AddImageCurrentDoc, UpdateCommand_AddImageCurrentDoc));
				cl["AddImageCurrentDoc"].CommandInstances.Add(new Object[] { menuAddImageCurrentDoc });

				// Add To Work
				cl.Add(new CommandManagement.Command("AddToWork", On_AddToWork, UpdateCommand_AddToWork));
				cl["AddToWork"].CommandInstances.Add(new Object[] { menuAddToWork });

				// Work Places
				cl.Add(new CommandManagement.Command("WorkPlaces", On_WorkPlaces, UpdateCommand_WorkPlaces));
				cl["WorkPlaces"].CommandInstances.Add(new Object[] { menuWorkPlaces });

				// End Work
				cl.Add(new CommandManagement.Command("EndWork", On_EndWork, UpdateCommand_EndWork));
				cl["EndWork"].CommandInstances.Add(new Object[] { menuEndWork });

				// Delete From Found
				cl.Add(new CommandManagement.Command("DeleteFromFound", On_DeleteFromFound, UpdateCommand_DeleteFromFound));
				cl["DeleteFromFound"].CommandInstances.Add(new Object[] { menuDeleteFromFound });

				// Save
				cl.Add(new CommandManagement.Command("Exit", On_Exit, null));

				// Settings Scaner
				cl.Add(new CommandManagement.Command("SettingsScaner", On_SettingsScaner, null));
				cl["SettingsScaner"].CommandInstances.Add(new Object[] { menuSettingsScaner });

				// Help
				cl.Add(new CommandManagement.Command("Help", On_Help, null));
				cl["Help"].CommandInstances.Add(new Object[] { menuHelp });

				//Delete part of scan document
				cl.Add(new CommandManagement.Command("DeletePart", On_DeletePart, UpdateCommand_DeletePart));
				cl["DeletePart"].CommandInstances.Add(new Object[] { menuDeletePart });

				// undo command
				cl.Add(new CommandManagement.Command("Undo", On_Undo, UpdateCommand_Undo));
				cl["Undo"].CommandInstances.Add(new Object[] { undoButton });

				// redo command
				cl.Add(new CommandManagement.Command("Redo", On_Redo, UpdateCommand_Redo));
				cl["Redo"].CommandInstances.Add(new Object[] { redoButton });
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		#region Commands
		// Show web panel
		public void On_ShowWeb(CommandManagement.Command cmd)
		{
			bool push = !docControl.ShowWebPanel;
			docControl.ShowWebPanel = push;
			AppEnvironment.Layout.Option("ShowWebPanel").Value = push.ToString();
		}

		public void UpdateCommand_ShowWeb(CommandManagement.Command cmd)
		{
			showWebPanelButton.Checked = docControl.HasData;
		}

		public void On_ShowMessage(CommandManagement.Command cmd)
		{
			bool visible = !infoGrid.Visible;
			infoGrid.Visible = visible;
			switch (showMessageState)
			{
				case 0:
					splitContainerList.Panel1Collapsed = !visible;
					break;
				case 1:
					splitContainerGrids.Panel2Collapsed = !visible;
					break;
				case 2:
					splitContainerDoc.Panel2Collapsed = !visible;
					break;
			}
		}

		public void UpdateCommand_ShowMessage(CommandManagement.Command cmd)
		{
			tBBShowMessage.Checked = infoGrid.Visible;
			TS_menuItemBetween.Checked = menuItemBetween.Checked = showMessageState == 0;
			TS_menuItemLeft.Checked = menuItemLeft.Checked = showMessageState == 1;
			TS_menuItemUnder.Checked = menuItemUnder.Checked = showMessageState == 2;
		}

		/// <summary>
		/// Обработка печати
		/// </summary>
		/// <param name="cmd"></param>
		public void On_Print(CommandManagement.Command cmd)
		{
			try
			{
				if (docGrid.IsMultiple)
				{
					return;
				}
				if (docControl.ImageDisplayed && !(docControl.DocumentID > 0 && docControl.DmiImageID == 0))
				{
					docControl.PrintDocumentImage();
				}
				else if (docControl.CanPrint)
				{
					docControl.PrintEForm();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void On_PrintDoc(CommandManagement.Command cmd)
		{
			try
			{
				if (docControl.IsDBDocument && (docControl.CanPrint || docControl.IsDBImage))
				{
					docControl.PrintDocument();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_PrintDoc(CommandManagement.Command cmd)
		{
			cmd.Enabled = docGrid.IsSingle && docControl.IsDBDocument && (docControl.CanPrint || docControl.IsDBImage);
		}

		// OpenFolder
		public void On_OpenFolder(CommandManagement.Command cmd)
		{
			var dialog = new Dialogs.FolderDialog();
			dialog.ShowDialog();
			if (!string.IsNullOrEmpty(dialog.Path))
				folders.AddSystemFolder(dialog.Path, null);
		}

		// Zoom
		public void On_Zoom(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.ComboBoxDrawSizeType.Focus();
			docControl.DocControlImageEditor.ComboBoxDrawSizeType.DroppedDown = true;
		}

		public void UpdateCommand_Zoom(CommandManagement.Command cmd) => 
			cmd.Enabled = IsDisplayedSingle() && docControl.ImageDisplayed;

		// ZoomIn
		public void On_ZoomIn(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.ZoomIn();
			docControl.DocControlImageEditor.ZoomIn();
		}

		public void UpdateCommand_ZoomIn(CommandManagement.Command cmd) =>
			cmd.Enabled = IsDisplayedSingle() && docControl.ImageDisplayed;

		// ZoomOut
		public void On_ZoomOut(CommandManagement.Command cmd)
		{
			docControl.DocControlImageEditor.ZoomOut();
			docControl.DocControlImageEditor.ZoomOut();
		}

		public void UpdateCommand_ZoomOut(CommandManagement.Command cmd) =>
			cmd.Enabled = IsDisplayedSingle() && docControl.ImageDisplayed;

		// Selection
		public void On_Selection(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.IsButtonSelectFragmentOn = !docControl.DocControlImageEditor.IsButtonSelectFragmentOn;

		public void UpdateCommand_Selection(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsDisplayedSingle() && docControl.ImageDisplayed;
			cmd.Checked = docControl.DocControlImageEditor.IsButtonSelectFragmentOn;
		}

		// ZoomSelection
		public void On_ZoomSelection(CommandManagement.Command cmd) => docControl.DocControlImageEditor.FitToSelection();

		public void UpdateCommand_ZoomSelection(CommandManagement.Command cmd) => cmd.Enabled = 
			IsDisplayedSingle() && 
			docControl.ImageDisplayed && 
			docControl.DocControlImageEditor.IsButtonSelectFragmentOn;

		public void On_Save(CommandManagement.Command cmd)
		{
			if (docGrid.IsSingle && documentModelCurrent is not null)
			{
				if (documentModelCurrent.IsFile)
				{
					docControl.SaveNew(AddDBDocDialog.TypeSave.SaveAll, docGrid.IsScaner());
				}
				else if (docControl.DocumentModelItemCurrent is not null && docControl.DocControlImageEditor.ImageModelCurrent.HasBeenModified)
				{
					var messageText =
						$"{DocumentEnvironment.StringResources.GetString("DocControl_image_NeedSave_Message1")} " +
						$"({documentModelCurrent.DocumentName})?";

					var controlText = DocumentEnvironment.StringResources.GetString("Save1");

					var mf = new MessageForm(messageText, controlText, MessageBoxButtons.YesNo);

					if (mf.ShowDialog(FindForm()) == DialogResult.Yes)
					{
						try
						{
							docControl.DocControlImageEditor
								.SaveChangesOfImageModelIfItIsDBDocument(
								docControl.DocControlImageEditor.ImageModelCurrent,
								docControl.DocumentModelItemCurrent, docControl.CanSaveVirtualRotation());
						}
						catch (Exception ex)
						{
							var errorText =
								$"{DocumentEnvironment.StringResources.GetString("DocControl_Page_Error1")}:{Environment.NewLine}" +
								$"{Environment.NewLine}" +
								$"{ex.Message}";

							var errorTitle = DocumentEnvironment.StringResources.GetString("FileNotSaved");

							Kesco.Lib.Win.Data.Env.WriteToLog(ex);
							ErrorShower.OnShowError(this, errorText, errorTitle);
						}
					}
				}
			}
		}

		public void UpdateCommand_Save(CommandManagement.Command cmd)
		{
			cmd.Enabled =
				docGrid.IsSingle &&
				documentModelCurrent is not null &&
				docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im &&
				//!docControl.DocControlImageEditor.ImageModelCurrent.IsSelectedMultiple &&
				(documentModelCurrent.IsFile ||
				docControl.DocumentModelItemCurrent is not null &&
				!docControl.IsSigned &&
				im.HasBeenModified);
		}

		// SavePart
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
				!docGrid.IsFaxesIn() &&
				IsDisplayedSingle() &&
				!docControl.IsSigned &&
				docControl.DocControlImageEditor is not null &&
				docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im &&
				(im.IsSelectedMultiple && im.PagesNOTSelectedMultiple.Count > 0 ||
				!im.IsSelectedMultiple && im.PagesChosenCount > 1) &&
				true;

			return res;
		}

		public void UpdateCommand_SavePart(CommandManagement.Command cmd)
		{
			cmd.Enabled = CanSavePart();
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

		// SaveSelectedAsStamp
		public void On_SaveSelectedAsStamp(CommandManagement.Command cmd)
		{
			Dialogs.StampEditDialog dlg = new Dialogs.StampEditDialog { StampImage = docControl.GetSelectedRectImage() };
			dlg.Show();
		}

		public void UpdateCommand_SaveSelectedAsStamp(CommandManagement.Command cmd)
		{
			cmd.Enabled = docControl.RectDrawn();
		}

		/// <summary>
		/// Команда вызова диалога настройки колонок
		/// </summary>
		public void On_Columns(CommandManagement.Command cmd)
		{
			if (docGrid.Style != null)
			{
				docGrid.Style.Save();
				Settings.SettingsColumnsDialog dialog = new Settings.SettingsColumnsDialog(docGrid.Style, docGrid.OptionFolder, docGrid.Style);
				dialog.FormClosed += SettingsColumnsDialog_FormClosed;
				dialog.Show();
			}
		}

		/// <summary>
		/// Команда вызова процедуры сброса всех колонок
		/// </summary>
		public void On_ResetColumns(CommandManagement.Command cmd)
		{
			try
			{
				CursorSleep();
				FolderCollection savedStyles = docGrid.OptionFolder.GetSavedFolders();
				foreach (var savedStyle in savedStyles)
					docGrid.OptionFolder.Delete(savedStyle.Name);
				docGrid.OptionFolder.Clear();
				Style.ResetStyles();

				docGrid.Style.Reset = true;
				docGrid.Style = null;
				folders.SelectedNode.LoadDocs(docGrid, false, 0, null);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
				CursorWake();
			}
		}

		private void SettingsColumnsDialog_FormClosed(object sender, FormClosedEventArgs e)
		{
			if (e.CloseReason == CloseReason.UserClosing && ((Settings.SettingsColumnsDialog)sender).DialogResult == DialogResult.Retry)
			{
				AppEnvironment.CmdManager.Commands["ResetColumns"].Execute();
			}
		}

		private void RecursiveNodeLoadDocs(Node node)
		{
			for (int i = 0; i < node.Nodes.Count && docGrid.Style is Grids.Styles.FormattedStyles.DBDocsStyles.DBDocsStyle && !docGrid.Style.WasInited; i++)
				if (node.Nodes[i] is Node)
				{
					var subNode = (Node)node.Nodes[i];
					subNode.LoadDocs(docGrid, false, 0);
					if (!docGrid.Style.WasInited)
					{
						subNode.LoadSubNodes();
						RecursiveNodeLoadDocs(subNode);
					}
				}
		}

		public void UpdateCommand_Columns(CommandManagement.Command cmd)
		{
			cmd.Enabled = (docGrid != null && docGrid.Style != null);
		}

		// PageBack
		private void On_PageBack(CommandManagement.Command cmd) => docControl.DocControlImageEditor.PageBack();

		private void UpdateCommand_PageBack(CommandManagement.Command cmd) =>
			cmd.Enabled = IsDisplayedSingle() && (docControl.Page > 1);

		// PageForward
		private void On_PageForward(CommandManagement.Command cmd) => docControl.DocControlImageEditor.PageForward();

		private void UpdateCommand_PageForward(CommandManagement.Command cmd) =>
			cmd.Enabled = IsDisplayedSingle() && (docControl.Page < docControl.PageCount);

		// RotateCW
		private void On_RotateCW(CommandManagement.Command cmd) => docControl.DocControlImageEditor.RotateR();

		private void UpdateCommand_Rotate(CommandManagement.Command cmd) =>
			cmd.Enabled = IsDisplayedSingle() && docControl.DocControlImageEditor.PageModelCurrent is not null;

		// RotateCCW
		private void On_RotateCCW(CommandManagement.Command cmd) => docControl.DocControlImageEditor.RotateL();

		// Refresh
		public void On_Refresh(CommandManagement.Command cmd)
		{
			cmd.Enabled = false;
			try
			{
				CursorSleep();
				Lib.Win.Options.Folder root = new Lib.Win.Options.Root();
				if (!AppEnvironment.IsConnected)
				{
					AppEnvironment.ConnectionStringDocument = root.OptionForced<string>("DS_doc").Value as string;
					AppEnvironment.ConnectionStringPersons = root.OptionForced<string>("DS_person").Value as string;
					AppEnvironment.UserSettings.Load();
					Lib.Win.Document.DocumentEnvironment.PersonID = AppEnvironment.UserSettings.PersonID;
					Kesco.Lib.Win.Data.Repository.DocumentRepository.Init(AppEnvironment.ConnectionStringDocument);
				}
				if (!AppEnvironment.IsConnectedBuh)
					AppEnvironment.ConnectionStringAccounting = root.OptionForced<string>("DS_buh").Value as string;

				docControl.ResetLastSelectedVariantListItem();

				//очищаем все кэши
				docControl.DocControlImageEditor.LoadEmptyAsync();
				docControl.DocControlImageEditor.FlushCache();
				documentModelsCache.Clear((x, y) => y.SubstructForm());

				Lib.Win.Document.DocumentEnvironment.ResetTypes();
				RefreshFolders();

				// кнопка отправки факсов/почты
				SetSendAndSaveMenuAndButtonsStatus();

				if (AppEnvironment.IsConnected && folders.SelectedNode != null && !((Node)folders.SelectedNode).IsDocument())
					docGrid.SelectByID(DocumentID);

				DocControl.RefreshValidFoldersAndExchangeSubscription();

				docGrid.SendRightsHolder.Clear(docGrid.IsDiskImages(), true);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
				ErrorMessage(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_Refresh.Message1") + "\n" + ex.Message);
			}
			finally
			{
				CursorWake();
				cmd.Enabled = true;
			}
		}

		// Refresh Docs
		public void On_RefreshDocs(CommandManagement.Command cmd)
		{
			try
			{
				cmd.Enabled = false;
				RefreshDocsSafeThread();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
				cmd.Enabled = true;
			}
		}

		public void On_RefreshWorkFolders(CommandManagement.Command cmd)
		{
			try
			{
				cmd.Enabled = false;
				RefreshWorkFolders();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
				cmd.Enabled = true;
			}
		}

		// SendMessage
		public void On_SendMessage(CommandManagement.Command cmd)
		{
			try
			{
				var isSelectSingle = IsSelectedSingle();

				if (docGrid.IsDBDocs() && docGrid.SelectedRowsCount > 0)
				{
					if (!isSelectSingle && !docGrid.IsMultiple_100)
					{
						ErrorMessage(AppEnvironment.CurCultureInfo.Name.Equals("ru") ? $"Выделено слишком много документов - {docGrid.SelectedRowsCount}!\nОтправить сообщение можно не более чем по 100 документам за один раз." : "Too many rows have been selected!", AppEnvironment.StringResources.GetString("Warning"));
						return;
					}

					int[] docIDs = isSelectSingle ? new[] { DocumentID } : docGrid.GetCurIDs();
					if (docIDs[0] <= 0)
						return;

					if (docGrid.IsDBDocs() && IsNotRead())
						AppEnvironment.CmdManager.Commands["MarkReadMessages"].Execute();
					if (docGrid.IsWorkFolder())
					{
						Context context = curContext;
						if (context != null && context.Emp != null)
							SendMessage(docIDs, context.Emp.ID, context.ID);
					}
					else
						SendMessage(docIDs);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_SendMessage(CommandManagement.Command cmd)
		{
			cmd.Enabled = (docGrid.IsDBDocs() && (docGrid.SelectedRowsCount > 0));
		}

		public void On_RefreshInfo(CommandManagement.Command cmd)
		{
			RefreshInfo(true);
		}

		public void UpdateCommand_RefreshInfo(CommandManagement.Command cmd)
		{
			cmd.Enabled = (DocumentID > 0);
		}

		// Send Email
		public void EmailDocuments(CommandManagement.Command cmd)
		{
			try
			{
				SendDocumentsOut(SendType.Email);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
				ErrorMessage(ex.Message);
			}
		}

		// Save to file
		public void SaveToDiskDocuments(CommandManagement.Command cmd)
		{
			try
			{
				SendDocumentsOut(SendType.Disk);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
				ErrorMessage(ex.Message);
			}
		}

		// SendOut
		public void UpdateSendDocumentsUI(object o, EventArgs e)
		{
			bool emailEnabled = false;
			bool saveToDiscEnabled = false;
			bool printEnabled = false;
			bool isDBDoc = docGrid.IsDBDocs();

			if (docGrid.SelectedRowsCount > 0)
			{
				if (isDBDoc)
				{
					emailEnabled = docGrid.SendRightsHolder.MinDBDocsSendRight.HasFlag(SendRight.CanEmail);
					saveToDiscEnabled = docGrid.SendRightsHolder.MinDBDocsSendRight.HasFlag(SendRight.CanDownload);
					printEnabled = docGrid.SendRightsHolder.MinDBDocsSendRight.HasFlag(SendRight.CanPrint);
				}
				else if (docGrid.IsDiskImages())
				{
					emailEnabled = true;
					saveToDiscEnabled = true;
					printEnabled = true;
				}
				else// if (docGrid.IsScaner())
				{
					emailEnabled = docGrid.SendRightsHolder.FilesSendRight.HasFlag(SendRight.CanEmail);
					saveToDiscEnabled = docGrid.SendRightsHolder.FilesSendRight.HasFlag(SendRight.CanDownload);
					printEnabled = docGrid.SendRightsHolder.FilesSendRight.HasFlag(SendRight.CanPrint);
				}
			}

			menuItemSendEmailOfMenuSend.Visible = emailEnabled;
			menuItemSendEmailOfDocMenu.Visible = emailEnabled;
			menuItemSendEmailOfSendDocumentsOutButton.Visible = emailEnabled && saveToDiscEnabled;
			buttonSendDocumentsFromArchiveJustEmail.Visible = emailEnabled && !saveToDiscEnabled;

			menuItemSaveToDiskOfMenuSend.Visible = saveToDiscEnabled;
			menuItemSaveToDiskOfDocMenu.Visible = saveToDiscEnabled;
			menuItemSaveToDiskOfSendDocumentsOutButton.Visible = emailEnabled && saveToDiscEnabled;
			buttonSendDocumentsFromArchiveJustSaveToDisk.Visible = !emailEnabled && saveToDiscEnabled;

			buttonSendDocumentsFromArchive.Visible = emailEnabled && saveToDiscEnabled;

			printButton.Visible = docGrid.IsSingle && (docControl.CanPrint || docControl.IsDBImage) && printEnabled;
			menuPrintImage.Visible = docGrid.IsSingle && (docControl.CanPrint || docControl.IsDBImage) && printEnabled;
			menuPrintDoc.Visible = docGrid.IsSingle && isDBDoc && printEnabled;

			menuItemPrintSeparator.Visible = menuPrintFolder.Visible || menuPrintDoc.Visible || menuPrintImage.Visible;
			//menuPrintAll.Visible = docGrid.IsSingle && printEnabled;
		}

		// Document Properties
		public void On_DocProperties(CommandManagement.Command cmd)
		{
			try
			{
				if (docGrid.IsDBDocs())
					AppEnvironment.CmdManager.Commands["DocProperties_DBDoc"].Execute();
				else
					switch (curContext.Mode)
					{
						case Misc.ContextMode.Document:
							AppEnvironment.CmdManager.Commands["DocProperties_DBDoc"].Execute();
							break;

						case Misc.ContextMode.FaxOut:
							var faxOutID = (int)docGrid.GetCurValue(AppEnvironment.FaxData.IDField);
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
									default:
										ErrorMessage(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message1") +
											dr[AppEnvironment.FaxOutData.RecvAddressField] +
											AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message2") +
											dr[AppEnvironment.FaxOutData.RecipField] + "'" + System.Environment.NewLine + "'" +
											((AppEnvironment.CurCultureInfo.TwoLetterISOLanguageName == "ru") ? AppEnvironment.FaxErrorMessageData.GetField(AppEnvironment.FaxErrorMessageData.NameField, status)
												 : AppEnvironment.FaxErrorMessageData.GetField(AppEnvironment.FaxErrorMessageData.NameFieldEng, status)) + "'(" + status + ")",
											AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Title1"));
										break;
								}
							}
							catch (Exception ex)
							{
								Lib.Win.Data.Env.WriteToLog(ex);
								ErrorMessage(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DocProperties.Message5"), "On_DocProperties()");
							}
							break;

						case Misc.ContextMode.FaxIn:
							if (!string.IsNullOrEmpty(fileName))
							{
								int faxInID = (int)docGrid.GetCurValue(AppEnvironment.FaxData.IDField);
								if (faxInID > 0)
								{
									PropertiesDialogs.PropertiesFaxDialog faxInDialog = new PropertiesDialogs.PropertiesFaxDialog();
									PropertiesDialogs.FaxFillClass.FaxInFillClass(faxInDialog, faxInID);
									faxInDialog.Show();
								}
							}
							break;

						case Misc.ContextMode.Scaner:
							if (!string.IsNullOrEmpty(fileName))
							{
								string fullFileName =
									docGrid.GetValue(docGrid.CurrentRowIndex, AppEnvironment.ImageReader.FullNameField).
										ToString();
								Lib.Win.Document.PropertiesDialogs.PropertiesImageDialog sDialog = new Lib.Win.Document.PropertiesDialogs.PropertiesImageDialog(docControl.ImageModelCurrent, true);
								sDialog.DialogEvent += PropertiesScanDialog_DialogEvent;
								sDialog.Show();
							}
							break;

						default:
							if (!string.IsNullOrEmpty(fileName))
								docControl.ShowProperties(true);
							break;
					}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void PropertiesScanDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			try
			{
				Focus();
				if (e.Dialog.DialogResult == DialogResult.OK)
					AppEnvironment.RefreshDocs();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_DocProperties(CommandManagement.Command cmd)
		{
			Node node = folders.SelectedNode;
			cmd.Enabled = (node != null && IsSelectedSingle() &&
				(!string.IsNullOrEmpty(fileName) || DocumentID > 0));
		}

		// DB Document Properties or Saving to DB
		public void On_DocProperties_DBDoc_Or_SaveToDB(CommandManagement.Command cmd)
		{
			try
			{
				if (DocumentID == 0)
				{
					docControl.Save();////////////// пока ничего не делает
				}
				else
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
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void PropertiesDBDocDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			try
			{
				var dial = e.Dialog as PropertiesDialogs.PropertiesDBDocDialog;
				if (dial != null)
				{
					dial.DialogEvent -= PropertiesDBDocDialog_DialogEvent;
					AppEnvironment.RemoveOpenDocProps(dial.DocID);
				}
				if (e.Dialog.DialogResult == DialogResult.OK)
				{
					if (docGrid.IsWorkFolder())
						RefreshDocsSafeThread();
					else
						UpdateWorkContext();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		// Search
		public void On_Search(CommandManagement.Command cmd)
		{
			docControl.TestImage(Lib.Win.Document.DocumentEnvironment.ActionBefore.None);
			
			try
			{
				var dialog = new XmlSearchForm(0, SearchOptionsDialog.EnabledFeatures.All);
				dialog.DialogEvent += SearchDialog_DialogEvent;
				dialog.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		// FindID
		public void On_FindID(CommandManagement.Command cmd)
		{
			try
			{
				var doc = new XmlDocument();
				XmlElement elOptions = doc.CreateElement("Options");
				XmlElement elOption = doc.CreateElement("Option");
				elOption.SetAttribute("name", "КодДокумента");
				elOption.SetAttribute("open", "true");
				elOptions.AppendChild(elOption);
				var dialog = new XmlSearchForm(elOptions.OuterXml, SearchOptionsDialog.EnabledFeatures.All);
				dialog.DialogEvent += SearchDialog_DialogEvent;
				dialog.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void AskForAdditionalImageIcons()
		{
			var messageText3 = "Включить доп иконки?";
			var messageCaption3 = "Вы ищете доки вне офиса";

			if (MessageBox.Show(this, messageText3, messageCaption3, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
			{
				menuDocImageAdditionalIcons_Click(null, null);
			}
		}

		public void SearchDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			try
			{
				var dialog = e.Dialog as SearchOptionsDialog;
				if (dialog != null)
				{
					if (!menuDocImageAdditionalIcons.Checked && dialog.CheckSpreadOptionsResult)
					{
						AskForAdditionalImageIcons();
					}

					switch (dialog.DialogResult)
					{
						case DialogResult.OK:
							CursorSleep();
							AppEnvironment.SearchXml = dialog.GetXML();
							if (folders.SelectedNode != folders.FoundNode)
								folders.SelectedNode = folders.FoundNode; // не выбран - выбираем
							if (AppEnvironment.DocData.FoundDocsCount() > 0) // есть найденные документы
							{
								folders.SelectedNode.LoadDocs(docGrid, true, 0); // выбран - обновляем
							}
							else
							{
								var ynDialog =
									new Lib.Win.MessageForm(AppEnvironment.StringResources.GetString("Search.NotFound.Message1")
													+ System.Environment.NewLine + System.Environment.NewLine +
													AppEnvironment.StringResources.GetString("Search.NotFound.Message2"),
													AppEnvironment.StringResources.GetString("Search.NotFound.Title"),
													MessageBoxButtons.YesNo)
									{
										Tag = AppEnvironment.SearchXml
									};
								ynDialog.DialogEvent += NotFoundDialog_DialogEvent;
								ynDialog.Show();
							}
							CursorWake();
							break;
						case DialogResult.Yes:
							{
								CursorSleep();
								int id = dialog.GetID();
								if (id > 0)
								{
									RefreshFolders();
									folders.SelectFoundFolder(id, folders.FoundNode, 0);
								}
								CursorWake();
							}
							break;
					}

				}

			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void NotFoundDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			var dialog = e.Dialog as Lib.Win.MessageForm;
			if (dialog != null && dialog.DialogResult == DialogResult.Yes)
			{
				var searchDialog = new XmlSearchForm(dialog.Tag as string, SearchOptionsDialog.EnabledFeatures.All);
				searchDialog.DialogEvent += SearchDialog_DialogEvent;
				searchDialog.Show();
			}
		}

		public void UpdateCommand_Search(CommandManagement.Command cmd)
		{
			cmd.Enabled = AppEnvironment.IsConnected;
		}

		public void UpdateCommand_FindID(CommandManagement.Command cmd)
		{
			cmd.Enabled = AppEnvironment.IsConnected;
		}

		public void UpdateCommand_SettingsGroupOrder(CommandManagement.Command cmd)
		{
			cmd.Enabled = AppEnvironment.IsConnected;
		}

		// Settings Messages
		public void On_SettingsMessages(CommandManagement.Command cmd)
		{
			Settings.SettingsMessagesAndConfirmsDialog dialog = new Settings.SettingsMessagesAndConfirmsDialog();
			dialog.DialogEvent += SettingsMessagesAndConfirmsDialog_DialogEvent;
			dialog.Show();
		}

		private void SettingsMessagesAndConfirmsDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			switch (e.Dialog.DialogResult)
			{
				case DialogResult.OK:
					AppEnvironment.UserSettings.Save();
					break;
				case DialogResult.Yes:
					{
						AppEnvironment.UserSettings.Save();
						var mf = new Lib.Win.MessageForm(AppEnvironment.StringResources.GetString("SettingsMessagesAndConfirmsDialog.buttonOk_Click.Message4"), AppEnvironment.StringResources.GetString("Warning"), MessageBoxButtons.YesNo);
						mf.DialogEvent += mf_DialogEvent;
						mf.Show();
					}
					break;
				case DialogResult.Retry:
					AppEnvironment.UserSettings.Save();
					RefreshFolders();
					break;
			}
		}

		// Settings Faxes
		public void On_SettingsFaxes(CommandManagement.Command cmd)
		{
			Settings.SettingsFaxesDisplayDialog dialog = new Settings.SettingsFaxesDisplayDialog();
			dialog.DialogEvent += SettingsFaxesDisplayDialog_DialogEvent;
			dialog.Show();
		}

		private void SettingsFaxesDisplayDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e == null || e.Dialog == null || e.Dialog.DialogResult != DialogResult.OK)
				return;
			try
			{
				if (docGrid.IsFaxes())
				{
					string column = AppEnvironment.FaxData.SavedField;
					// updating faxes in column style
					Style style = Style.CreateFaxesInStyle(docGrid);
					style.Grid.Columns[column].Visible = !AppEnvironment.UserSettings.FaxesInUnsavedOnly;

					// updating faxes out column style
					style = Style.CreateFaxesOutStyle(docGrid);
					style.Grid.Columns[column].Visible = !AppEnvironment.UserSettings.FaxesOutUnsavedOnly;
				}
				AppEnvironment.UserSettings.Save();
				if (docGrid.IsFaxes())
					RefreshDocsSafeThread();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		// Settings Mailing Lists
		public void On_SettingsMailingLists(CommandManagement.Command cmd)
		{
			ShowMailingList();
		}

		private void ShowMailingList()
		{
			if (mlmDialog == null)
			{
				mlmDialog = new MailingListManageDialog();
				mlmDialog.FormClosed += mlmDialog_FormClosed;
				mlmDialog.Show();
			}
			else
			{
				mlmDialog.Activate();
			}
		}

		void mlmDialog_FormClosed(object sender, FormClosedEventArgs e)
		{
			mlmDialog.FormClosed -= mlmDialog_FormClosed;
			mlmDialog = null;
		}

		public void On_SettingsDocumentLoad(CommandManagement.Command cmd)
		{
			Settings.SettingsDocumentLoadDialog dialog = new Settings.SettingsDocumentLoadDialog();
			dialog.DialogEvent += settingsDocumentLoadDialog_DialogEvent;
			dialog.Show();
		}

		// Settings Group Order
		public void On_SettingsGroupOrder(CommandManagement.Command cmd)
		{
			Settings.SettingsGroupOrderDialog dialog = new Settings.SettingsGroupOrderDialog();
			dialog.DialogEvent += SettingsDialog_DialogEvent;
			dialog.Show();
		}

		private void SettingsDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult == DialogResult.OK)
			{
				AppEnvironment.UserSettings.Save();
				RefreshFolders();
			}
		}

		// Mark Read Messages
		public void On_MarkReadMessages(CommandManagement.Command cmd)
		{
			if (!docGrid.IsFine)
				return;

			docGrid.Cursor = Cursors.AppStarting;
			try
			{
				bool isNotRead = IsNotRead();

				switch (curContext.Mode)
				{
					case Misc.ContextMode.FaxIn:
						if ((docGrid.IsSingle &&
							 AppEnvironment.FaxData.SetField(AppEnvironment.FaxData.ReadField, SqlDbType.Bit, curFaxID, isNotRead)) ||
							(docGrid.IsMultiple && AppEnvironment.FaxData.SetField(AppEnvironment.FaxData.ReadField, SqlDbType.Bit,
														  string.Join(",", docGrid.GetCurIDs().Select(id => id.ToString()).ToArray()), isNotRead)))

							docGrid.SetSelectedValues(AppEnvironment.FaxData.ReadField, isNotRead);

						folders.UpdateFaxStatus();
						return;
					case Misc.ContextMode.Catalog:
					case Misc.ContextMode.WorkFolder:
					case Misc.ContextMode.SharedWorkFolder:
					case Misc.ContextMode.Found:
					case Misc.ContextMode.Document:
						if (docMessageMarker == null)
						{
							docMessageMarker = new BackgroundWorker();
							docMessageMarker.DoWork += docMessageMarker_DoWork;
						}

						int[] docIDs = IsSelectedSingle() ? new[] { DocumentID } : docGrid.GetCurIDs();
						if (docIDs[0] <= 0)
							return;

						string[] docStrings = docGrid.MakeCurDocsRepresentations();

						_markDocMessagesArgs.Add(new object[] { docIDs, docStrings, isNotRead });

						if (!docMessageMarker.IsBusy)
							docMessageMarker.RunWorkerAsync();
						return;
				}

			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
				docGrid.Cursor = Cursors.Default;
			}
		}

		private void docMessageMarker_DoWork(object sender, DoWorkEventArgs e)
		{
			while (_markDocMessagesArgs.Count > 0)
			{
				int[] docIDs = (int[])_markDocMessagesArgs[0][0];
				string[] docStrings = (string[])_markDocMessagesArgs[0][1];
				bool isNotRead = (bool)_markDocMessagesArgs[0][2];

				_markDocMessagesArgs.RemoveAt(0);

				foreach (int empID in AppEnvironment.EmpData.GetCurrentEmployeeIDs())
				{
					for (int i = 0; i < docIDs.Length; i++)
					{
						int minMessID;
						int maxMessID;
						if (AppEnvironment.WorkDocData.GetDocMessagesIDs(empID, docIDs[i], isNotRead, out minMessID, out maxMessID) &&
							AppEnvironment.WorkDocData.MarkAsRead(empID, (isNotRead ? minMessID : maxMessID), maxMessID, isNotRead))
						{
							if (isNotRead)
								AppEnvironment.UndoredoStack.Add(
									"MarkDocAsRead",
									AppEnvironment.StringResources.GetString("MarkDocAsRead"),
									string.Concat(AppEnvironment.StringResources.GetString("UndoMarkDocAsRead"), docStrings[i]),
									string.Concat(AppEnvironment.StringResources.GetString("RedoMarkDocAsRead"), docStrings[i]),
									null, new object[] { empID, minMessID, maxMessID }, empID);
							else
								AppEnvironment.UndoredoStack.Add(
									"MarkDocAsNotRead",
									AppEnvironment.StringResources.GetString("MarkDocAsNotRead"),
									string.Concat(AppEnvironment.StringResources.GetString("UndoMarkDocAsNotRead"), docStrings[i]),
									string.Concat(AppEnvironment.StringResources.GetString("RedoMarkDocAsNotRead"), docStrings[i]),
									null, new object[] { empID, minMessID, maxMessID }, empID);
						}
					}
					if (docIDs.Length == 1 && isNotRead)
						AppEnvironment.RemoveMessageWindow(docIDs[0], empID, true);
				}
			}
		}

		private bool CanSetTiffAnnotation() =>
			IsDisplayedSingle() &&
			IsNotSignedIncludingDSP &&
			docControl.DocControlImageEditor.PageModelCurrent is PageModel pm &&
			docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im &&
			im.ImageFileFormatChosen == ImageFileFormat.Tiff &&
			//!(pm.RectangleSelectionInner.Width == 0 || pm.RectangleSelectionInner.Height == 0) &&
			true;

		private void UpdateCommand_SetTiffAnnotation(CommandManagement.Command cmd) =>
			cmd.Enabled = CanSetTiffAnnotation();

		private void UpdateCommand_SetStamp(CommandManagement.Command cmd) =>
			cmd.Enabled = IsDisplayedSingle() && DocumentID > 0;

		private void UpdateCommand_SetDSP(CommandManagement.Command cmd) =>
			cmd.Enabled = IsDisplayedSingle() && DocumentID > 0 && !docControl.IsSignInternal;

		private void UpdateCommand_HideAllTiffAnnotations(CommandManagement.Command cmd) => cmd.Enabled =
			IsDisplayedSingle() &&
			docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im &&
			im.ImageFileFormatChosen == ImageFileFormat.Tiff;
		// && (docControl.AnnotationGroupCount > 0);

		private void UpdateCommand_ShowAllTiffAnnotations(CommandManagement.Command cmd) => cmd.Enabled = 
			IsDisplayedSingle() && 
			docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im && 
			im.ImageFileFormatChosen == ImageFileFormat.Tiff;
		// && (docControl.AnnotationGroupCount > 0);

		private void UpdateCommand_ShowCurrentUserTiffAnnotationsOnly(CommandManagement.Command cmd) => cmd.Enabled =
			IsDisplayedSingle() &&
			docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im &&
			im.ImageFileFormatChosen == ImageFileFormat.Tiff;
		// && (docControl.AnnotationGroupCount > 0);

		public void On_Links(CommandManagement.Command cmd)
		{
			try
			{
				Rectangle rec = RectangleToScreen(linksButton.Bounds);
				Console.WriteLine("{0}: {1}", DateTime.Now.ToString("HH:mm:ss fff"), rec);
				Dialogs.MenuList ml = new Dialogs.MenuList(DocumentID, rec, "");// zoomCombo.Text);
				ml.DialogEvent += ml_DialogEvent;
				ml.Owner = this;
				ml.Show();

			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_Links(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && (DocumentID > 0) && docControl.HasDocLinks;
		}

		public void On_Return(CommandManagement.Command cmd)
		{
			if (Disposing || IsDisposed)
				return;

			if (InvokeRequired)
			{
				BeginInvoke(new CommandManagement.Command.ExecuteHandler(On_Return), cmd);
				return;
			}
			// достаем окно из трея
			if (!toTray)
				GetFromTray();

			if (returnContext != null && ChoosePathAndDoc(returnContext, returnID, returnFileName))
				return;
			if (returnID > 0)
			{
				if (string.IsNullOrEmpty(returnPath))
				{
					SelectWorkOrDBDoc(returnID);
				}
				else
					SelectDBDoc(returnID, returnPath);
			}
			else
			{
				try
				{
					if (AnalyzeArgsFileName(returnFileName))
						LoadFolders();
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
			}
		}

		public void On_Reprint(CommandManagement.Command cmd)
		{
			if (InvokeRequired)
			{
				BeginInvoke(new CommandManagement.Command.ExecuteHandler(On_Reprint), cmd);
				return;
			}
			float ver = 0;
			object[] args = null;
			var details = new StringBuilder();
			try
			{
				details.Append(" Printer name: " + Lib.Win.Document.DocumentEnvironment.PrinterName);
				ver = Lib.Win.Document.DocumentEnvironment.PrinterVersionAsync;
				details.Append(", Driver version: " + ver.ToString());
				if (AppEnvironment.ReprintArgs != null)
				{
					if (AppEnvironment.ReprintArgs.Length > 2)
					{
						args = AppEnvironment.ReprintArgs;
						details.Append(", imageID: " + args[0] + ", fName: " + args[1] + ", isPDFMode: " + args[2] + ", startPage: " + args[3] + ", endPage: " + args[4] + ", countPage: " + args[5] + ", docName: " + args[6]);
					}
					else
					{
						details.Append(", filename: " + AppEnvironment.ReprintArgs[0]);
					}
					AppEnvironment.ReprintArgs = null;
				}
			}
			catch (Exception ex)
			{
			}

			if (ver < (float)6.1)
			{
				Lib.Win.Data.Env.WriteExtExToLog("Driver version is incorrect", "UDC printer driver is too old!" + details,
					Assembly.GetExecutingAssembly().GetName(), MethodBase.GetCurrentMethod());

				MessageBox.Show(AppEnvironment.StringResources.GetString("VerifyUDCPrinter.ImpossibleToSave"),
							AppEnvironment.StringResources.GetString("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
			else
			{
				AppEnvironment.SetPrinterProfileAsync();

				if (args != null)
				{
					#region повторный вызов диалога печати. временно убрано
					//DocPrintDialog dialog = new DocPrintDialog(PrintContentMode.Image, 0, (int)args[0], args[1].ToString(), args[6].ToString());
					//dialog.DialogEvent += AppEnvironment.PrintOnOk;
					//dialog.Show();
					#endregion
				}
				else
				{
					ErrorMessage(AppEnvironment.StringResources.GetString("VerifyUDCPrinter.SendDocToPrinterAgain"));
				}
			}
		}

		// GotoCatalog
		public void On_GotoCatalog(CommandManagement.Command cmd)
		{
			folders.SelectedNode = folders.CatalogNode;
		}

		public void UpdateCommand_GotoCatalog(CommandManagement.Command cmd)
		{
			bool enabled = (folders.CatalogNode != null);

			if (folders.SelectedNode != null)
				enabled = enabled && !folders.SelectedNode.IsCatalog();

			cmd.Enabled = enabled;
		}

		// GotoFound
		public void On_GotoFound(CommandManagement.Command cmd)
		{
			folders.SelectedNode = folders.FoundNode;
		}

		public void UpdateCommand_GotoFound(CommandManagement.Command cmd)
		{
			cmd.Enabled = (
				folders.FoundNode != null &&
				folders.SelectedNode != folders.FoundNode);
		}

		// GotoWorkFolder
		public void On_GotoWorkFolder(CommandManagement.Command cmd)
		{
			folders.SelectedNode = folders.WorkFolderNode;
		}

		public void UpdateCommand_GotoWorkFolder(CommandManagement.Command cmd)
		{
			bool enabled = (folders.WorkFolderNode != null);

			if (folders.SelectedNode != null)
				enabled = enabled && !folders.SelectedNode.IsWorkFolder();

			cmd.Enabled = enabled;
		}

		// GotoScaner
		public void On_GotoScaner(CommandManagement.Command cmd)
		{
			folders.SelectedNode = folders.ScanerNode;
		}

		public void UpdateCommand_GotoScaner(CommandManagement.Command cmd)
		{
			bool enabled = (folders.ScanerNode != null);

			if (folders.SelectedNode != null)
				enabled = enabled && !folders.SelectedNode.IsScaner();

			cmd.Enabled = enabled;
		}

		// GotoFaxIn
		public void On_GotoFaxIn(CommandManagement.Command cmd)
		{
			folders.SelectedNode = folders.FaxInNode;
		}

		public void UpdateCommand_GotoFaxIn(CommandManagement.Command cmd)
		{
			cmd.Enabled = (
				folders.FaxInNode != null &&
				folders.SelectedNode != folders.FaxInNode);
		}

		public void On_NewWindow(CommandManagement.Command cmd)
		{
			docControl.TestImage(Lib.Win.Document.DocumentEnvironment.ActionBefore.None);
			CursorSleep();
			Context context = curContext;

			if (context == null)
			{
				return;
			}

			AppEnvironment.SaveActiveForm();

			if (docGrid.IsDBDocs())
			{
				var node = folders.SelectedNode as FolderTree.FolderNodes.PathNodes.PathNode;

				var parameters = new Common.ViewParameters
				{
					ActualImageHorizontalScrollValue = docControl.ActualImageHorisontalScrollValue,
					ActualImageVerticalScrollValue = docControl.ActualImageVerticalScrollValue,
					ScrollPositionX = docControl.ScrollPositionX,
					ScrollPositionY = docControl.ScrollPositionY
				};

				if (IsSelectedSingle() && DocumentID > 0)
				{
					AppEnvironment.NewWindow(documentModelCurrent, parameters, context);
				}
				else
				{
					var isSelectSingle = IsSelectedSingle();
					if (!isSelectSingle && !docGrid.IsMultiple_10)
					{
						ErrorMessage(AppEnvironment.CurCultureInfo.Name.Equals("ru") ? $"Выделено слишком много документов - {docGrid.SelectedRows.Count}!\nОткрыть в отдельном окне возможно не более 10 документов." : "Too many rows have been selected!");
					}
					else
					{
						var dc = GetCurrentDocumentCollection();

						foreach (var dm in dc.Documents)
						{
							dm.Tune();
							AppEnvironment.NewWindow(dm, null, context);
						}
					}
				}
			}
			else
			{
				if (IsSelectedSingle())// && curDocID > 0)
				{
					AppEnvironment.NewWindow( documentModelCurrent, null, context);
				}
				else
				{
					var dc = GetCurrentDocumentCollection();

					foreach (var dm in dc.Documents)
					{
						dm.Tune();
						AppEnvironment.NewWindow(dm, null, context);
					}
				}
			}

			CursorWake();
		}

		public void UpdateCommand_NewWindow(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() || docGrid.IsMultiple;
		}

		// Settings Filter
		public void On_SettingsFilter(CommandManagement.Command cmd)
		{
			Settings.SettingsDateFiltersDialog dialog = new Settings.SettingsDateFiltersDialog();
			dialog.DialogEvent += SettingsDialog_DialogEvent;
			dialog.Show();
		}

		public void UpdateCommand_SettingsFilter(CommandManagement.Command cmd)
		{
			ToolStripButton button = settingsFilterButton;
			if (button == null)
				return;
			bool push = AppEnvironment.IsConnected && (AppEnvironment.UserSettings.FilterArchiveDate +
						 AppEnvironment.UserSettings.FilterDocDate > 0);
			if (push != button.Checked)
				button.Checked = push;
		}

		public void On_SettingsFolder(CommandManagement.Command cmd)
		{
			Settings.SettingsAdditionDialog dialog = new Settings.SettingsAdditionDialog();
			dialog.StartPosition = FormStartPosition.CenterParent;
			dialog.DialogEvent += SettingsDialog_DialogEvent;
			dialog.Show();
		}

		public void UpdateCommand_SettingsFolder(CommandManagement.Command cmd)
		{
		}

		// PageMoveForward
		private void On_PageMoveForward(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.ShiftCurrentPage(false);

		private void UpdateCommand_PageMoveForward(CommandManagement.Command cmd)
		{
			if (docControl.ImageDisplayed)
				cmd.Enabled = (IsDisplayedSingle() && (docControl.Page < docControl.PageCount)) && IsNotSignedIncludingDSP;
		}

		// PageMoveBack
		private void On_PageMoveBack(CommandManagement.Command cmd) =>
			docControl.DocControlImageEditor.ShiftCurrentPage(true);

		public void UpdateCommand_PageMoveBack(CommandManagement.Command cmd)
		{
			if (docControl.ImageDisplayed)
				cmd.Enabled = (IsDisplayedSingle() && (docControl.Page > 1)) && IsNotSignedIncludingDSP;
		}

		// Fax Description Edit
		public void On_FaxDescr(CommandManagement.Command cmd)
		{
			if (curFaxID <= 0)
				return;

			string descr = docGrid.GetCurValue(AppEnvironment.FaxInData.DescriptionField) as string ?? string.Empty;
			var dialog =
				new EnterStringDialog(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_FaxDescr.Message1"), AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_FaxDescr.Title1"), descr, true, curFaxID);
			dialog.DialogEvent += FaxDescrDialog_DialogEvent;
			dialog.Show();
		}

		private void FaxDescrDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			var dialog = e.Dialog as EnterStringDialog;
			if (dialog == null || dialog.DialogResult != DialogResult.OK)
				return;
			if (dialog.Data is int)
			{
				var id = (int)dialog.Data;
				if (AppEnvironment.FaxInData.SetField(
					AppEnvironment.FaxInData.DescriptionField, SqlDbType.NVarChar, id, dialog.Input))
					AppEnvironment.RefreshDocs();
			}
		}

		public void UpdateCommand_FaxDescr(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsFaxesIn();
		}

		// Fax To Spam
		public void On_FaxToSpam(CommandManagement.Command cmd)
		{
			AppEnvironment.FaxData.MarkSpam(curFaxID, !docGrid.IsSpam());
		}

		public void UpdateCommand_FaxToSpam(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsFaxesIn();
		}

		// Link Doc
		public void On_LinkDoc(CommandManagement.Command cmd)
		{
			LinkDoc(DocumentID);
		}

		/// <summary>
		/// Связать документ
		/// </summary>
		/// <param name="docId"></param>
		private void LinkDoc(int docID)
		{
			try
			{
				var dialog = new XmlSearchForm(docID, true);
				dialog.DialogEvent += SearchAndLink_DialogEvent;
				dialog.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		/// <summary>
		/// Обработчик события DialogEvent диалога поиска и создания связи
		/// </summary>
		/// <param name="source"></param>
		/// <param name="e"></param>
		private void SearchAndLink_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult != DialogResult.OK)
				return;

			var dialog = e.Dialog as XmlSearchForm;
			if (dialog == null)
				return;
			dialog.DialogEvent -= SearchAndLink_DialogEvent;
			try
			{
				string xmlString = dialog.GetXML();
				string sqlString = SearchOptionsHandler.GetSQL(xmlString);
				if (AppEnvironment.DocData.GetDocCount("(" + sqlString + ") SearchAndLink_DialogEvent") > 0)
				{
					var uniDialog = new SelectDocUniversalDialog(AppEnvironment.DocData.GetFoundDocsIDQuery(sqlString, false), dialog.DocID, xmlString, true);
					uniDialog.ResultEvent += uniDialog_ResultEvent;
					uniDialog.Show();
				}
				else
				{
					var ynDialog = new Lib.Win.MessageForm(AppEnvironment.StringResources.GetString("Search.NotFound.Message1") + System.Environment.NewLine + System.Environment.NewLine +
					   AppEnvironment.StringResources.GetString("Search.NotFound.Message2"),
					   AppEnvironment.StringResources.GetString("Search.NotFound.Title"),
					   MessageBoxButtons.YesNo, dialog.DocID)
					{
						Tag = xmlString
					};

					ynDialog.DialogEvent += SearchAndLinkNotFoundDialog_DialogEvent;
					ynDialog.Show();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		/// <summary>
		/// Обработчик события DialogEvent Да Нет диалога функционала поиска и создания связи
		/// </summary>
		/// <param name="source"></param>
		/// <param name="e"></param>
		private void SearchAndLinkNotFoundDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			try
			{
				var dialog = e.Dialog as Lib.Win.MessageForm;

				if (dialog != null)
				{
					dialog.DialogEvent -= SearchAndLinkNotFoundDialog_DialogEvent;
					if (dialog.DialogResult == DialogResult.Yes)
					{
						var searchDialog = new XmlSearchForm(dialog.DocID, true, dialog.Tag as string);
						searchDialog.DialogEvent += SearchAndLink_DialogEvent;
						searchDialog.Show();
					}
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SearchAndSelect_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult != DialogResult.OK)
				return;
			var dialog = e.Dialog as XmlSearchForm;
			if (dialog == null)
				return;
			if (AppEnvironment.DocData.FoundDocsCount() > 0)                                   // есть найденные документы
			{
				// select doc
				var uniDialog = new SelectDocUniversalDialog(AppEnvironment.DocData.GetFoundDocsIDQuery(AppEnvironment.CurEmp.ID), dialog.DocID, dialog.GetXML(), true);
				uniDialog.ResultEvent += uniDialog_ResultEvent;
				uniDialog.Show();
			}
			else
			{
				if (folders.SelectedNode == folders.FoundNode)
					AppEnvironment.RefreshDocs();                                      // выбран - обновляем

				var ynDialog = new Lib.Win.MessageForm(AppEnvironment.StringResources.GetString("Search.NotFound.Message1")
											   + System.Environment.NewLine + System.Environment.NewLine +
											   AppEnvironment.StringResources.GetString("Search.NotFound.Message2"),
											   AppEnvironment.StringResources.GetString("Search.NotFound.Title"),
											   MessageBoxButtons.YesNo, dialog.DocID)
				{
					Tag = dialog.GetXML()
				};
				ynDialog.DialogEvent += SearchAndSelect_NotFoundDialog_DialogEvent;
				ynDialog.Show();
			}
		}

		private void SearchAndSelect_NotFoundDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			var dialog = e.Dialog as Lib.Win.MessageForm;
			if (dialog != null && dialog.DialogResult == DialogResult.Yes)
			{
				var searchDialog = new XmlSearchForm(dialog.Tag as string) { DocID = dialog.DocID };
				searchDialog.DialogEvent += SearchAndSelect_DialogEvent;
				searchDialog.Show();
			}
		}

		private void PerMessageForm_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			var form = e.Dialog as Lib.Win.MessageForm;
			if (form != null && form.DialogResult == DialogResult.Yes)
			{
				AppEnvironment.UserSettings.PersonID = (int)form.Tag;
				AppEnvironment.UserSettings.Save();
				Lib.Win.Document.DocumentEnvironment.PersonID = AppEnvironment.UserSettings.PersonID;
				AppEnvironment.CompanyName = null;
				AppEnvironment.CmdManager.Commands["Refresh"].Execute();
				RealSelectDBDoc(form.DocID, path, false);
			}
			else
				RealSelectDBDoc(0, path, false);
		}

		private void LinkTypeDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			try
			{
				var dialog = e.Dialog as LinkTypeDialog;
				if (dialog != null && dialog.DialogResult == DialogResult.OK)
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
						AppEnvironment.UndoredoStack.Add("AddLink", AppEnvironment.StringResources.GetString("AddLink"),
							string.Format(AppEnvironment.StringResources.GetString("UndoAddLink"),
							dialog.DocumentOneText, dialog.DocumentTwoText), string.Format(AppEnvironment.StringResources.GetString("RedoAddLink"),
							dialog.DocumentOneText, dialog.DocumentTwoText), UndoRedoCommands.AddLink,
							new object[] { parentID, childID }, (curContext.Emp != null ? curContext.Emp.ID : AppEnvironment.CurEmp.ID));
						RefreshLinks();
					}
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_LinkDoc(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsDBDocs();
		}

		// Refresh Links
		public void On_RefreshLinks(CommandManagement.Command cmd)
		{
			RefreshLinks();
		}

		// AddDocData
		public void On_AddDocData(CommandManagement.Command cmd)
		{
			var dialog = new SelectTypeDialog(0, true, null, AppEnvironment.PreviosTypeID, AppEnvironment.PreviosDirection, false);
			dialog.DialogEvent += SelectTypeDialog_DialogEvent;
			dialog.Show();
		}

		private void SelectTypeDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			try
			{
				var dialog = e.Dialog as SelectTypeDialog;
				if (dialog == null || dialog.DialogResult != DialogResult.OK)
					return;

				AppEnvironment.PreviosTypeID = dialog.TypeID;
				AppEnvironment.PreviosDirection = dialog.Out;
				string url =
					AppEnvironment.DocTypeData.GetField(AppEnvironment.DocTypeData.URLField, AppEnvironment.PreviosTypeID).ToString
						();
				string paramStr = ((Lib.Win.Document.DocumentEnvironment.PersonID > 0)
									   ? ("&currentperson=" + Lib.Win.Document.DocumentEnvironment.PersonID.ToString())
									   : "") +
								  (AppEnvironment.PreviosDirection.Equals(SelectTypeDialog.Direction.Out)
									   ? "&docDir=out"
									   : (AppEnvironment.PreviosDirection.Equals(SelectTypeDialog.Direction.In)
											  ? "&docDir=in"
											  : ""));
				if (string.IsNullOrEmpty(url))
					throw new Exception("Нет формы создания документа");

				if (paramStr.Length > 0)
				{
					url += url.Contains("?") ? "&" : "?";
					url += paramStr.TrimStart("&".ToCharArray());
				}
				Lib.Win.Document.DocumentEnvironment.IEOpenOnURL(url);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
				ErrorShower.OnShowError(this, ex.Message, string.Empty);
			}
		}

		// AddEForm
		public void On_AddEForm(CommandManagement.Command cmd)
		{
			docControl.CreateEForm(false, DocumentID);
		}

		public void UpdateCommand_AddEForm(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsDBDocs();
		}

		// Select Person Folder
		public void On_SelectPersonFolder(CommandManagement.Command cmd)
		{
			if (DocumentID > 0)
				SelectDBDocAtPersonFolder(DocumentID, nextPersonID);
		}

		public void UpdateCommand_SelectPersonFolder(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsDBDocs();
		}

		/// <summary>
		/// Список форм удаления документа
		/// </summary>
		private readonly List<Lib.Win.MessageForm> _deleteDocForms = new List<Lib.Win.MessageForm>();

		// DeleteDoc
		public void On_DeleteDoc(CommandManagement.Command cmd)
		{
			// Предотворащение появления двух диалогов удаления документа по одному документу
			foreach (var form in _deleteDocForms)
			{
				if (form.IsDisposed && form.Disposing)
					continue;

				if (form.Tag is int)
				{
					var docId = (int)form.Tag;

					if (docId == DocumentID)
					{
						form.BringToFront();
						return;
					}
				}
			}
			Lib.Win.MessageForm dialog = new Lib.Win.MessageForm(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message1")
								     + curDocString +
								     AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message2") + System.Environment.NewLine +
								     AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message3") + System.Environment.NewLine + System.Environment.NewLine +
								     AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.On_DeleteDoc.Message4"),
								     AppEnvironment.StringResources.GetString("Confirmation"), MessageBoxButtons.YesNo,
								     MessageBoxDefaultButton.Button2)
			{
				Tag = DocumentID
			};
			dialog.DialogEvent += DeleteDocMessageForm_DialogEvent;

			// Подписка на закрытие
			dialog.Closed += OnClosedDeleteDocumentForm;
			// Добавляем диалог в список диалогов
			_deleteDocForms.Add(dialog);
			dialog.Show();
		}

		// ScanCurrentDocument
		public void On_AddImageCurrentDoc(CommandManagement.Command cmd)
		{
			var dialog = new NewImageAddDialog(documentModelCurrent);
			dialog?.Show();
		}

		public void UpdateCommand_AddImageCurrentDoc(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsDBDocs();
		}

		public void On_ScanCurrentDocument(CommandManagement.Command cmd)
		{
			docControl.ScanNewCurrentDoc();

		}

		public void UpdateCommand_ScanCurrentDocument(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsDBDocs();
		}

		private void DeleteDocMessageForm_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			var dialog = e.Dialog as Lib.Win.MessageForm;
			if (dialog == null || dialog.DialogResult != DialogResult.Yes)
				return;
			try
			{
				int docID = (int)dialog.Tag;

				// 28960 Запрет повторного вызова sp_DeleteDoc
				IDocumentRepository documentRepository = new DocumentRepository();
				if (documentRepository.DeleteDoc(-1, docID, true))
				{
					int rowIndex = docID == DocumentID ? docGrid.CurrentRowIndex : -1;
					docGrid.DeleteRowConditional(docID);
					UpdateWorkContext();
					if (rowIndex > -1)
						docGrid.SelectRow(rowIndex);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		// AddToWork
		public void On_AddToWork(CommandManagement.Command cmd)
		{
			int[] ids = IsSelectedSingle() ? new[] { DocumentID } : docGrid.GetCurIDs();
			if (ids[0] == -1)
				return;

			if (readTimer != null && readTimer.Enabled)
				readTimer.Stop();

			Dialogs.FolderSelectDialog dialog = new FolderSelectDialog(ids, curEmpID);
			dialog.DialogEvent += FolderSelectDialog_DialogEvent;
			dialog.Show();
		}

		private void FolderSelectDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult != DialogResult.OK)
				return;
			try
			{
				RefreshWorkFolders();
				docGrid.UpdateIsInWorkStatus();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_AddToWork(CommandManagement.Command cmd)
		{
			cmd.Enabled = (docGrid.IsSingle || docGrid.IsMultiple) && docGrid.IsDBDocs() && !docGrid.IsInWork();
		}

		// WorkPlaces
		public void On_WorkPlaces(CommandManagement.Command cmd)
		{
			int[] ids = IsSelectedSingle() ? new[] { DocumentID } : docGrid.GetCurIDs();
			if (ids[0] == -1)
				return;

			if (readTimer != null && readTimer.Enabled)
				readTimer.Stop();

			Dialogs.MoveDocDialog dialog = new Dialogs.MoveDocDialog(ids, curEmpID);
			dialog.DialogEvent += MoveDocDialog_DialogEvent;
			dialog.Show();
		}

		private void MoveDocDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult != DialogResult.OK)
				return;
			try
			{
				int index = docGrid.SelectedRowsMinIndex;
				int oldCount = docGrid.Rows.Count;

				RefreshWorkFolders();

				docGrid.SelectRow(index);
				docGrid.UpdateIsInWorkStatus();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_WorkPlaces(CommandManagement.Command cmd)
		{
			cmd.Enabled = (IsSelectedSingle() || docGrid.IsMultiple) && docGrid.IsDBDocs();
		}

		// EndWork
		public void On_EndWork(CommandManagement.Command cmd)
		{
			Console.WriteLine("{0}: On_EndWork", DateTime.Now.ToString("HH:mm:ss fff"));
			if (!docGrid.IsFine || !docGrid.IsInWork() || docGrid.SelectedRows.Count <= 0)
				return;
			if (readTimer != null)
				readTimer.Stop();

			Context context = curContext;
			if (context == null)
				return;

			if (docGrid.IsDBDocs())
			{
				StopDocChangeReceiver();
				SaveFile();
			}
			bool isNotRead = IsNotRead();
			bool readAfterRemove = false;
			int[] docIDs = IsSelectedSingle() ? new[] { DocumentID } : docGrid.GetCurIDs();
			if (docIDs[0] <= 0)
				return;
			string[] docStrings = docGrid.MakeCurDocsRepresentations();

			if (AppEnvironment.UserSettings.DeleteConfirm)
			{
				bool dontShowDialogAgain = false;
				switch (
					Lib.Win.MessageBoxScrollable.Show(AppEnvironment.StringResources.GetString("Confirmation"),
											  AppEnvironment.StringResources.GetString("RemoveMessageOnEndWork"),
											  docStrings,
											  MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, this,
											  out dontShowDialogAgain, out AppEnvironment.UserSettings.NeedSave)
					)
				{
					case DialogResult.Yes:
						if (AppEnvironment.UserSettings.NeedSave)
						{
							AppEnvironment.UserSettings.DeleteConfirm = !dontShowDialogAgain;
							AppEnvironment.UserSettings.Save();
						}
						break;
					default:
						AppEnvironment.UserSettings.NeedSave = false;
						return;
				}
			}
			if (isNotRead)
			{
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
							Lib.Win.MessageBoxScrollable.Show(AppEnvironment.StringResources.GetString("Confirmation"),
													  AppEnvironment.StringResources.GetString("ShouldReadMessageOnEndWork"),
													  docGrid.MakeCurDocsRepresentationForNotRead(),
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
			}

			Slave.DoWork(workEnder_DoWork, new object[] { docIDs, docStrings, context, readAfterRemove });
			int rowIndex = docGrid.SelectedRowsMinIndex;
			switch (context.Mode)
			{
				case Misc.ContextMode.Found:
					var fnode = folders.SelectedNode as FoundNode;
					if (fnode != null && fnode.XML != null)
						if (SearchOptionsHandler.HasOption(fnode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Document.ВРаботе)) ||
							(SearchOptionsHandler.HasOption(fnode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Message.Incoming.Incoming_Read))))
						{
							docGrid.DeleteSelectedRows();
							if (!docGrid.SelectRow(rowIndex))
								ClearAll();
						}
					break;
				case Misc.ContextMode.WorkFolder:
					docGrid.DeleteSelectedRows();
					if (!docGrid.SelectRow(rowIndex))
						ClearAll();
					break;
			}
		}

		private void workEnder_DoWork(object sender, DoWorkEventArgs e)
		{
			int[] docIDs = (int[])((object[])e.Argument)[0];
			string[] docStrings = (string[])((object[])e.Argument)[1];
			Context context = (Context)((object[])e.Argument)[2];
			bool readAfterRemove = (bool)((object[])e.Argument)[3];

			Employee emp = context.Emp ?? AppEnvironment.CurEmp;

			bool success = AppEnvironment.WorkDocData.RemoveDocFromWork(docIDs, emp.ID);

			if (success && readAfterRemove)
				foreach (int id in docIDs)
				{
					int minMessID;
					int maxMessID;
					if (AppEnvironment.WorkDocData.GetDocMessagesIDs(emp.ID, id, true, out minMessID, out maxMessID))
						AppEnvironment.WorkDocData.MarkAsRead(emp.ID, minMessID, maxMessID, true);
				}

			if (success)
			{// Всё прошло хорошо
				for (int i = 0; i < docIDs.Length; i++)
				{
					AppEnvironment.UndoredoStack.Add(
						"RemoveDocFromWork", AppEnvironment.StringResources.GetString("RemoveDocFromWork"),
						string.Format(AppEnvironment.StringResources.GetString("UndoRemoveDocFromWork"), docStrings[i]),
						string.Format(AppEnvironment.StringResources.GetString("RedoRemoveDocFromWork"), docStrings[i]),
						null, new object[] { docIDs[i], (context.WorkOrSharedFolderMode() ? context.ID : 0), emp.ID }, emp.ID);
				}
			}
			else
			{// Что-то наебнулось в процессе

				// Заявка 27393
				// Работаем в backgraund процессе.
				// Нужен маршалинг в UI поток
				BeginInvoke((MethodInvoker)RefreshDocsSafeThread);
			}
		}

		public void UpdateCommand_EndWork(CommandManagement.Command cmd)
		{
			cmd.Enabled = (docGrid.IsSingle || docGrid.IsMultiple) && docGrid.IsInWork();
		}

		// DeleteFromFound
		public void On_DeleteFromFound(CommandManagement.Command cmd)
		{
			if (AppEnvironment.DocData.DeleteFromFound(DocumentID, AppEnvironment.CurEmp.ID))
				AppEnvironment.RefreshDocs();
		}

		public void UpdateCommand_DeleteFromFound(CommandManagement.Command cmd)
		{
			cmd.Enabled = IsSelectedSingle() && docGrid.IsFound();
		}

		public void On_Exit(CommandManagement.Command cmd)
		{
			ExitApp();
		}

		// Settings Scaner
		public void On_SettingsScaner(CommandManagement.Command cmd)
		{
			docControl.SelectScanner();//пока пусто
		}

		// Help
		public void On_Help(CommandManagement.Command cmd)
		{
			if (changesDialog == null)
			{
				changesDialog = new Dialogs.ChangesDialog();
				changesDialog.Show();
			}
			else
			{
				changesDialog.WindowState = FormWindowState.Normal;
				changesDialog.BringToFront();
			}
		}

		public void On_DeletePart(CommandManagement.Command cmd)
		{
			try
			{
				docControl.TestImage(Lib.Win.Document.DocumentEnvironment.ActionBefore.None);
				docControl.DeletePart();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void UpdateCommand_DeletePart(CommandManagement.Command cmd)
		{
			cmd.Enabled = false;//IsDisplayedSingle() && docGrid.IsScaner() && (docControl.PageCount > 1);
		}

		public void On_Undo(CommandManagement.Command cmd)
		{
			AppEnvironment.UndoredoStack.Undo(1);
		}

		public void UpdateCommand_Undo(CommandManagement.Command cmd)
		{
			bool enabled = AppEnvironment.UndoredoStack.UndoItems.Count > 0;
			cmd.Enabled = enabled;
			undoButton.ToolTipText = enabled ? AppEnvironment.UndoredoStack.UndoText : string.Empty;
		}

		public void On_Redo(CommandManagement.Command cmd)
		{
			AppEnvironment.UndoredoStack.Redo(1);
		}

		public void UpdateCommand_Redo(CommandManagement.Command cmd)
		{
			bool enabled = AppEnvironment.UndoredoStack.RedoItems.Count > 0;
			cmd.Enabled = enabled;
			redoButton.ToolTipText = enabled ? AppEnvironment.UndoredoStack.RedoText : string.Empty;
		}

		#endregion

		#region DocGrid
		private void docGrid_KeyDown(object sender, KeyEventArgs e)
		{
			if (!docGrid.IsFine)
				return;

			if (!keyLocker.Contains(e.KeyData))
			{
				keyLocker.Add(e.KeyData);
				try
				{
					switch (e.KeyData)
					{
						case Keys.Space:
							if (!IsNotRead())
								break;
							if (docGrid.IsSingle)
							{
								if (readTimer != null && readTimer.Enabled)
									ReadTimerProcessor(null, EventArgs.Empty);
								else
									AppEnvironment.CmdManager.Commands["MarkReadMessages"].Execute();
							}
							else if (docGrid.IsMultiple && docGrid.IsInWork())
							{
								if (readTimer != null && readTimer.Enabled)
									readTimer.Stop();

								AppEnvironment.CmdManager.Commands["MarkReadMessages"].Execute();
							}

							break;
						case Keys.Control | Keys.A:
							ClearInfo();
							ClearDoc();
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
		}

		private void docGrid_CurrentCellChanged(object sender, EventArgs e)
		{
			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "docGrid_CurrentCellChanged");
#endif
				if (newSelectionJustHasBeenCancelled)
				{
					return;
				}

				StatusBar_UpdateDocCount();

				if (docGrid.IsDBDocs())//перенесено снизу
				{
					var documents = docGrid.GetSelectedValues(AppEnvironment.DocData.IDField);
					var docs = documents is null ? new List<int>() : documents.Cast<int>();
					docGrid.SendRightsHolder.SoftUpdateDBDocsSendRights(docs);
				}

				var dc = GetCurrentDocumentCollection();

				if (
					(dc.Documents.Count == 1 && 
					dc.Documents[0] is DocumentModel dm && 
					dm != documentModelCurrent) 
					|| 
					docGrid.RepeatedSelectSingleRowByMouse)
				{
					AnalyzeCurrentCell();
				}
				else if (docGrid.SelectedRows.Count != 1 && curContext.Mode != Misc.ContextMode.Document)
				{
					if (docGrid.IsDBDocs())
					{
						StopDocChangeReceiver();
						SaveFile();
					}

					ClearDoc();
					curFaxID = 0;
					fileName = string.Empty;
					ClearInfo();
				}

				docGrid.UpdateIsInWorkStatus();
			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "docGrid_CurrentCellChanged");
#endif
			}
		}

		void docGrid_DataSourceChanged(object sender, EventArgs e)
		{
			if (!(docGrid.DataSource is DataView) || ((DataView)docGrid.DataSource).Table.Rows.Count != 0)
				return;
			if (curContext.Mode == Misc.ContextMode.Document)
				return;
			try
			{
				if (docGrid.IsDBDocs())
					StopDocChangeReceiver();

				ClearDoc();
				curFaxID = 0;
				fileName = string.Empty;
				ClearInfo();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void UpdateWorkContext()
		{
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(UpdateWorkContext));
				return;
			}
			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "UpdateWorkContext()");
#endif

#if AdvancedLogging
				using (Lib.Log.Logger.DurationMetter("UpdateWorkContext folders.UpdateWorkFolderStatus();"))
#endif
				folders.UpdateWorkFolderStatus();

				StatusBar_UpdateDocCount();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "UpdateWorkContext()");
#endif
			}
		}

		/// <summary>
		/// Обновление статуса рабочих папок, панели статуса(кол-во д-в). Асинхронно.
		/// </summary>
		private void BeginUpdateWorkContextAsync(bool refresh)
		{
#if AdvancedLogging
			Lib.Log.Logger.Message( "BeginUpdateWorkContextAsync()");
#endif

			Task.Factory.StartNew(UpdateWorkContextAsync, refresh);
		}

		private void UpdateWorkContextAsync(object param)
		{
			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "UpdateWorkContextAsync(object param)");
#endif
				bool refresh = (bool)param;
#if AdvancedLogging
				using(Lib.Log.Logger.DurationMetter("UpdateWorkContext folders.UpdateWorkFolderStatus();"))
#endif
				folders.UpdateWorkFolderStatus(true, refresh);

				BeginInvoke((MethodInvoker)(StatusBar_UpdateDocCount));
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "UpdateWorkContextAsync(object param)");
#endif
			}
		}

		public void RowDeleteTest()
		{
			if (InvokeRequired)
				BeginInvoke((MethodInvoker)(RowDeleteTest));
			else
			{
				var ren = new Random(100000);
				int id = ren.Next(100);
				docGrid.DeleteRowConditional(id);
			}
		}

		internal void AnalyzeCurrentCell()
		{
			Console.WriteLine("{0}: AnalyzeCurrentCell", DateTime.Now.ToString("HH:mm:ss fff"));

			docControl.CannotPromptToSave = false;

			if (!docGrid.IsFine || docGrid.SelectedRows.Count != 1 && !docGrid.RepeatedSelectSingleRowByMouse)
			{
				if (docGrid.Rows.Count == 0 || docGrid.SelectedRows.Count > 1 || docGrid.SelectedRows.Count == 0)
				{
					ClearInfo();
					ClearDoc();
				}
				return;
			}

			// мы уже тут
			if (docGrid.IsDBDocs() && DocumentID == docGrid.GetCurID())
				return;
			if (docGrid.IsFaxes() && curFaxID == docGrid.GetCurID())
				return;
			if (docGrid.IsScaner() && fileName == docGrid.KeyObject as string)
				return;
			if (docGrid.IsDiskImages() && fileName == docGrid.KeyObject as string)
				return;

			// выключить таймер пост-загрузки
			if (afterLoadTimer != null && afterLoadTimer.Enabled)
			{
				afterLoadTimer.Stop();
			}

			// выключить таймер получения сообщения по документу
			if (documentChangeTimer != null && documentChangeTimer.Enabled)
			{
				documentChangeTimer.Stop();
			}

			if (docGrid.IsFaxesIn() && !0.Equals(Convert.ToInt32(docGrid.GetCurValue(AppEnvironment.FaxData.StatusField))))
			{
				if (AppEnvironment.UserSettings.ReadTimeout > 0 && IsNotRead())
				{
					if (readTimer == null)
					{
						readTimer = new System.Windows.Forms.Timer();
						readTimer.Tick += ReadTimerProcessor;
					}

					readTimer.Interval = AppEnvironment.UserSettings.ReadTimeout;
					readTimer.Start();
				}
				return;
			}

			// выключить таймер прочтения
			if (readTimer != null && readTimer.Enabled)
			{
				readTimer.Stop();
			}

			if (documentSelectedTimer == null)
			{
				documentSelectedTimer = new System.Timers.Timer(documentSelectedTimeout);
				documentSelectedTimer.Elapsed += documentSelectedTimerProcessor;
			}

			documentSelectedTimer.Stop();
			documentSelectedTimer.Start();
		}

		private void documentSelectedTimerProcessor(object sender, ElapsedEventArgs e)
		{
			Console.WriteLine("{0}: documentSelectedTimerProcessor", DateTime.Now.ToString("HH:mm:ss fff"));
			documentSelectedTimer.Stop();

			if (Disposing || IsDisposed)
			{
				return;
			}

			InvokeIfRequired(RealAnalyzeCurrentCell);
		}

		private void afterLoadTimerProcessor(object sender, EventArgs e)
		{
			Console.WriteLine("{0}: afterLoadTimerProcessor", DateTime.Now.ToString("HH:mm:ss fff"));
			afterLoadTimer.Stop();
			InvokeIfRequired((MethodInvoker)(AfterLoadCell));
		}

		private void AfterLoadCell()
		{
			Console.WriteLine("{0}: AfterLoadCell", DateTime.Now.ToString("HH:mm:ss fff"));
			if (showDocsAndMessages != 1 && !AppEnvironment.LoadMessageFirst)
			{
				RefreshInfo();
			}
			StatusBar_UpdatePage();
		}

		private void docControl_LoadComplete(object sender, EventArgs e)
		{
			docControl.LoadComplete -= docControl_LoadComplete;
			AfterLoadCell();
		}

		private void docControl_SetScroll_LoadComplete(object sender, EventArgs e)
		{
			docControl.PageChanged -= docControl_SetScroll_LoadComplete;

			RestoreScrollPositionFromOption(true);
		}

		private void ReloadCurrentDoc()
		{
			try
			{
				if (documentChangeTimer != null)
				{
					documentChangeTimer.Stop();
					documentChangeTimer.Dispose();
					documentChangeTimer = null;
				}

				documentChangeTimer = new System.Timers.Timer(documentChangeTimeout) { AutoReset = false };
				documentChangeTimer.Elapsed += documentChangeTimer_Elapsed;
				documentChangeTimer.Start();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		/// <summary>
		/// выделяет строку грида документа, на который нужно вернуться, если не было сделано сохранение
		/// </summary>
		void ReselectLastSelectedDocGridRow(object _, EventArgs __)
		{
			reselectedLastGridRowTimer.Stop();

			if (docGrid.RowCount > lastGrigRowIndex)
			{
				docGrid.ClearSelection(-1, lastGrigRowIndex, true);
			}
		}

		/// <summary>
		/// при уходе с текущей строки грида проверяется, были ли изменения в изображении документа, и если да, вызывается диалог сохранения. 
		/// при отмене диалога инициируется возврат на документ с несохранённым изображением
		/// </summary>
		/// <param name="_"></param>
		/// <param name="e">аргумент события изменения состояния строки грида</param>
		private void CheckDocumentChangesOnDataGridSelectedRowsChanged(object _, DataGridViewRowStateChangedEventArgs e)
		{
			if (!docGrid.RepeatedSelectSingleRowByMouse && canCheck && e.Row != null && e.StateChanged == DataGridViewElementStates.Selected && !e.Row.Selected)//строка непуста и её состояние сменилось на "не выделена"
			{
				var checkChangesTask = new Task(() => this.SafeThreadInvoke(() =>
				{
					var canProcess = false;

					foreach (DataGridViewColumn c in docGrid.Columns)
					{
						if (c.Name == AppEnvironment.DocData.IDField)
						{
							canProcess = true;
							break;
						}
					}

					if (!canProcess)
					{
						newSelectionJustHasBeenCancelled = false;
						return;
					}

					var idSelected = 
						e.Row.Index < 0 || e.Row.Index > docGrid.RowCount ? 
						0 : 
						(int)docGrid.Rows[e.Row.Index].Cells[AppEnvironment.DocData.IDField].Value;//id документа в гриде
					
					var idCurrent = documentModelCurrent is null ? 0 : documentModelCurrent.DocumentID;//id текущего документа в редакторе

					if (idCurrent != 0 && idSelected == idCurrent)//если это событие по текущему документу
					{
						if (!docControl.PromptToSaveCurrentImage())//если диалог выбора сохранения отменён или закрыт
						{
							if (!newSelectionJustHasBeenCancelled)
							{
								lastGrigRowIndex = e.Row.Index;//запоминаем строку грида несохранённого документа
							}

							newSelectionJustHasBeenCancelled = true;
							reselectedLastGridRowTimer.Start();//возращаемся на несохранённый документ
						}
						else
						{
							newSelectionJustHasBeenCancelled = false;
						}
					}
				}));

				var waitTask = docControl.WaitImageModelHasBeenUpdatedTask;

				if (waitTask is not null && !waitTask.IsCanceled && !waitTask.IsFaulted && !waitTask.IsCompleted)
				{
					waitTask.ContinueWith(_ => checkChangesTask.RunSynchronously());//если уже запущена задача сохранения
				}
				else
				{
					checkChangesTask.RunSynchronously();
				}
			}
		}

		/// <summary>
		/// проверяет, может ли папка содержать документы
		/// </summary>
		/// <param name="node"></param>
		/// <returns></returns>
		private static bool NodeCanContainDBDocuments(Node node) =>
			node is CatalogNode || node is WorkNode || node is DocumentNode;

		/// <summary>
		/// при уходе с текущей папки проверяется, были ли изменения в изображении документа, и если да, вызывается диалог сохранения. 
		/// при отмене диалога инициируется отмена ухода с текущей папки
		/// </summary>
		/// <param name="_"></param>
		/// <param name="e">аргумент события отмены смены папки</param>
		private void CheckDocumentChangesOnFolderChanged(object _, TreeViewCancelEventArgs e)
		{
			var checkChangesTask = new Task(() => this.SafeThreadInvoke(() => 
			{
				if (lastSelectedNode is Node n && NodeCanContainDBDocuments(n) && !docControl.PromptToSaveCurrentImage())//если диалог выбора сохранения несохранённого документа был отменён
				{
					e.Cancel = true;
					canCheck = false;
				}
				else
				{
					canCheck = true;
				}
			}));

			var waitTask = docControl.WaitImageModelHasBeenUpdatedTask;

			if (waitTask is not null && !waitTask.IsCanceled && !waitTask.IsFaulted && !waitTask.IsCompleted)
			{
				waitTask.ContinueWith(_ => checkChangesTask.RunSynchronously());//если уже запущена задача сохранения
			}
			else
			{
				checkChangesTask.RunSynchronously();
			}
		}

		/// <summary>
		/// настраивает компоненты модели документа, кладёт модель в кэш подписывает её на сообщения базы данных
		/// </summary>
		/// <param name="dm"></param>
		/// <param name="di"></param>
		private void TuneAndRegisterAndSubscribeDocumentModel(DocumentModel dm, DocumentIdentifier di)
		{
			dm.Tune();//настроили компоненты
			dm.StartDataBaseDocumentReceiverAsync(AppEnvironment.ConnectionStringDocument, AppEnvironment.SubscribeTable);//запустили ресивер
			dm.AddForm();//увеличили число форм
			documentModelsCache.SetItem(di, dm, true, x => x.SubstructForm());//добавили в кэш и сообщили, что делать при автоматическом удалении из кэша
		}

		/// <summary>
		/// обработка перехода на новую строку грида после срабатывания таймера
		/// </summary>
		private void RealAnalyzeCurrentCell()
		{
			documentCollectionCurrent = GetCurrentDocumentCollection();

			if (documentCollectionCurrent is null || documentCollectionCurrent.Documents.Count != 1 || documentCollectionCurrent.Documents[0] is null)
			{
				if (docGrid.IsFine && !docGrid.IsDBDocs() && docGrid.SelectedCells.Count > 0)
				{
					docGrid.SendRightsHolder.ResetFilesSendRights(docGrid.IsDiskImages());
				}

				return;
			}
			Console.WriteLine("{0}: RealAnalyzeCurrentCell", DateTime.Now.ToString("HH:mm:ss fff"));

			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "RealAnalyzeCurrentCell()");
#endif

				var spliterPlace = docControl.SplitterPlace;

				var lastDocumentModel = docControl.DocumentModelCurrent;
				var newDi = new DocumentIdentifier(documentCollectionCurrent.Documents[0]);

				if (!documentModelsCache.GetItemByKey(newDi, out documentModelCurrent))
				{
					documentModelCurrent = documentCollectionCurrent.Documents[0];
					TuneAndRegisterAndSubscribeDocumentModel(documentModelCurrent, newDi);
					documentModelCurrent.MessageReceivedEvent += GotDocumentChangeSafeThread;
					documentModelCurrent.PropertyChanged += (o, e) => //обработка изменения файла в кэшах документ-моделей и имидж-моделей редактора
					{
						if (
							o is DocumentModel documentModel &&
							documentModel.IsFile &&
							e.PropertyName == nameof(DocumentModel.FileChanges) &&
							new DocumentIdentifier(documentModel) is DocumentIdentifier di &&
							documentModelsCache.GetItemByKey(di, out DocumentModel dm) &&
							true)
						{
							if (dm == documentModelCurrent && dm.FileChanges.Count > 0 && dm.FileChanges.Last().ChangeType == WatcherChangeTypes.Changed)//текущий документ
							{
								if (dm.FileName == documentModelCurrent.FileName)
								{
									docControl.DocControlImageEditor.ReloadImageModelAsync();
								}
							}
							else if (dm.FormCount <= 1)//нет других форм, в которых он открыт
							{
								dm.SubstructForm();
								documentModelsCache.RemoveKey(di, null);//если открыт в какой-то форме, то там и обновится. если не открыт, то обновится только, если он понадобится
								docControl.DocControlImageEditor.RemoveImageModelFromCache(new ImageIdentifier(dm));
							}
						}
					};
				}

				if (documentModelCurrent.FileHasBeenDeleted)
				{
					documentModelCurrent.SubstructForm();
					documentModelsCache.RemoveKey(newDi, null);
					docControl.DocControlImageEditor.RemoveImageModelFromCache(new ImageIdentifier(documentModelCurrent));
					documentModelCurrent = null;
				}

				if (docGrid.IsDBDocs())
				{
					if (!documentModelCurrent.IsDBDocument)
					{
						throw new Exception(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.RealAnalyzeCurrentCell.Message1"));
					}

					Cursor = Cursors.WaitCursor;

					var res = AppEnvironment.DocData.GetField(AppEnvironment.DocData.ProtectedField, DocumentID);
					statusBarPanelSecure.Text = 1.Equals(Convert.ToInt32(res)) ? (AppEnvironment.CurCultureInfo.TwoLetterISOLanguageName.Equals("ru") ? "Секретно" : "Private") : "";

					if (showDocsAndMessages != 1 && AppEnvironment.LoadMessageFirst)
					{
						RefreshInfo();
					}

					if (showDocsAndMessages != 2)
					{
						if (docControl.DocumentID != DocumentID)
						{
							// Оптимизация. При переходе с документа на документ, обновляю подписку, а не пересоздаю Receiver
							Console.WriteLine("{0}: UpdateOrCreateDocChangeReceiver start", DateTime.Now.ToString("HH:mm:ss fff"));
							UpdateOrCreateDocChangeReceiver(DocumentID);
							Console.WriteLine("{0}: UpdateOrCreateDocChangeReceiver end", DateTime.Now.ToString("HH:mm:ss fff"));

							var page = 0;

							if (firstAnalizing)
							{
								var imgID = AppEnvironment.General.LoadIntOption("ImageID", -1);
								page = (int)AppEnvironment.General.Option("Page").Value;

								if (documentModelCurrent.HasItems)
								{
									var selectedImage = documentModelCurrent.ItemsForView.FirstOrDefault(x => x.ID == imgID);
									if (!(selectedImage is null))
									{
										selectedImage.IsSelected = true;
										selectedImage.CapturedPage = page - 1;
									}
								}

								docControl.ScrollPositionX = (int)AppEnvironment.General.Option("ScrollPositionX").Value;
								docControl.ScrollPositionY = (int)AppEnvironment.General.Option("ScrollPositionY").Value;

								firstAnalizing = false;
							}

							docControl.SetDocumentModelAsCurrent(documentModelCurrent);
						}
						else
						{
							Console.WriteLine("{0}: ImgID = {1}", DateTime.Now.ToString("HH:mm:ss fff"), curImageID);
							// При быстром переходе на иной документ и обратно документ нужно показать.

							if (curImageID > 0)
							{
								int curpage = docControl.Page;
								docControl.SetImageID(curImageID);/////////////////////////////////////
								if (docControl.ShowWebPanel)
									docControl.RefreshEForm();
							}
							else
							{
								docControl.RefreshEForm();
							}
							docControl.ReloadTran(true);
							docControl.RefreshSigns();
						}
					}

					fileName = curImageID > 0 ? docControl.FileName : string.Empty;

					bCheck = ButtonCheck.MoveImg;
					//UpdateZoom();
					Console.WriteLine("{0}: RealAnalyzeCurrentCell start timers", DateTime.Now.ToString("HH:mm:ss fff"));
					// work folder timer
					if (AppEnvironment.UserSettings.ReadTimeout > 0 && IsNotRead())
					{
						if (readTimer == null)
						{
							readTimer = new System.Windows.Forms.Timer();
							readTimer.Tick += ReadTimerProcessor;
						}

						readTimer.Interval = AppEnvironment.UserSettings.ReadTimeout;
						readTimer.Start();
					}

					// пост-загрузка
					if (docGrid.IsDBDocs() && !(docGrid.GetCurValue(AppEnvironment.DocData.MainImageIDField) is int))
					{
						if (afterLoadTimer == null)
						{
							afterLoadTimer = new System.Timers.Timer();
							afterLoadTimer.Elapsed += afterLoadTimerProcessor;
						}
						else
						{
							afterLoadTimer.Stop();
						}
						afterLoadTimer.Interval = afterLoadTimeout;
						afterLoadTimer.Start();
					}
					else
					{
						if (docControl.CompliteLoading)
							AfterLoadCell();
						else
						{
							docControl.LoadComplete += docControl_LoadComplete;
							docControl.PageChanged += docControl_SetScroll_LoadComplete;
							if (docControl.CompliteLoading)
								AfterLoadCell();
						}
					}
				}
				else
				{
					Cursor = Cursors.WaitCursor;

					docGrid.SendRightsHolder.ResetFilesSendRights(docGrid.IsDiskImages());

					if (docGrid.IsFaxes())
					{
						FolderTree.FolderNodes.FaxNodes.FaxNode node = folders.SelectedNode as FolderTree.FolderNodes.FaxNodes.FaxNode;
						fileName = Path.Combine(node.FaxPath, (string)docGrid.GetCurValue(AppEnvironment.FaxData.FileNameField));
						curFaxID = docGrid.GetCurID();

						// fax in timer
						if (docGrid.IsFaxesIn() && (AppEnvironment.UserSettings.ReadTimeout > 0) &&
							!docGrid.GetBoolValue(docGrid.CurrentRowIndex, AppEnvironment.FaxInData.ReadField))
						{
							if (readTimer == null)
							{
								readTimer = new System.Windows.Forms.Timer();
								readTimer.Tick += ReadTimerProcessor;
							}

							readTimer.Interval = AppEnvironment.UserSettings.ReadTimeout;
							readTimer.Start();
						}
					}
					else if (docGrid.IsScaner())
						fileName = ((string)docGrid.GetCurValue(AppEnvironment.ScanReader.FullNameField));
					else if (docGrid.IsDiskImages())
						fileName = ((string)docGrid.GetCurValue(AppEnvironment.ImageReader.FullNameField));

					curImageID = -1;

					#region showfile
					try
					{
						Console.WriteLine("{0}: ShowFile start", DateTime.Now.ToString("HH:mm:ss fff"));
						AppEnvironment.SaveActiveForm();
						SaveFile();

						var fileName = documentModelCurrent.FileNameCurrent;

						if (File.Exists(fileName) || Directory.Exists(Path.GetDirectoryName(fileName) ?? string.Empty) || docGrid.IsFaxes())
						{
							bool update = true;
							docControl.DocControlImageEditor.FlowLayoutPanelViewTools.Visible = true;
							string oldFileName = lastDocumentModel?.FileNameCurrent;

							if (oldFileName == fileName && oldFileInfo != null && File.Exists(fileName))
							{
								var fileInfo = new FileInfo(fileName);

								if (fileInfo.LastWriteTime == oldFileInfo.LastWriteTime && !docControl.Modified)
								{
									update = false;
								}
							}

							if (update)
							{
								if (firstAnalizing)
								{
									documentModelCurrent.CapturedFilePage = (int)AppEnvironment.General.Option("Page").Value;
									firstAnalizing = false;
								}

								docControl.SetDocumentModelAsCurrent(documentModelCurrent);//вместо docControl.LoadFile

								if (docGrid.IsFaxesIn())
									docControl.CreateFaxInComponent(curFaxID);
								else if (docGrid.IsFaxesOut())
									docControl.CreateFaxOutComponent(curFaxID);
								else
								{
									docControl.NeedToRefresh -= docControl_NeedToRefresh;
									docControl.WatchOnFile = !docControl.IsDBDocument;
									docControl.NeedToRefresh += docControl_NeedToRefresh;
								}

								oldFileInfo = File.Exists(fileName) ? new FileInfo(fileName) : null;
							}
						}
						else
						{
							ClearDoc();
						}

						StatusBar_UpdatePage();
						AppEnvironment.RestoreActiveForm();
						Console.WriteLine("{0}: ShowFile end", DateTime.Now.ToString("HH:mm:ss fff"));
					}
					catch (Exception ex)
					{
						Lib.Win.Data.Env.WriteToLog(ex, string.Format("Filename: {0}", fileName));
					}
					#endregion
				}

				if (spliterPlace.X > -1 && spliterPlace.Y > -1)
				{
					if (curImageID > 0 && docControl.DmiImageID > 0 && docControl.PageCount > 0 && spliterPlace != docControl.SplitterPlace)
						docControl.SplitterPlace = spliterPlace;
					else
					{
						AppEnvironment.Layout.Option("SplitterX").Value = spliterPlace.X;
						AppEnvironment.Layout.Option("SplitterY").Value = spliterPlace.Y;
					}
				}
				curDocString = docGrid.MakeCurDocString();

				StatusBar_UpdateDoc(docControl.IsReadonly);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
				ErrorMessage(ex.Message);
			}
			finally
			{
				Cursor = Cursors.Default;

				if ((!docGrid.Focused || !docGrid.CurrentRowSelected) && this == ActiveForm)
					docGrid.Select();

				Console.WriteLine("{0}: RealAnalyzeCell released DocGrid", DateTime.Now.ToString("HH:mm:ss fff"));

#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "RealAnalyzeCurrentCell()");
#endif
			}
		}

		internal static void AnalyzeTmpFile(KeyValuePair<string, Lib.Win.Document.Objects.TmpFile> tf, ref bool revert)
		{
			try
			{
				AddDBDocDialog sad = Lib.Win.Document.DocumentEnvironment.DocToSave[tf.Value.TmpFullName] as AddDBDocDialog;
				SavePartDialog spd = Lib.Win.Document.Controls.DocControl.GetSavePartDialog(tf.Value.TmpFullName);
				if (spd != null && spd.Delete)
					spd = null;

				DocPrintDialog pd = Lib.Win.Document.DocumentEnvironment.DocToPrint[tf.Value.TmpFullName] as DocPrintDialog;

				revert = false;

				if (sad != null)
				{
					if (new Lib.Win.MessageForm(
							string.Format(
								AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning4") + " " +
								AppEnvironment.StringResources.GetString("DocControl.TmpFileSaveWarning") +
								"{1}" + AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning2") +
								(tf.Value.Modified
									 ? "{1}" + AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning3")
									 : ""),
								tf.Key, System.Environment.NewLine), "", MessageBoxButtons.YesNo).ShowDialog() ==
						DialogResult.Yes)
						revert = true;
					else
						sad.Close();
				}

				if (spd != null && !revert)
				{
					if (new Lib.Win.MessageForm(
							string.Format(
								AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning4") + " " +
								AppEnvironment.StringResources.GetString("DocControl.TmpFileSavePartWarning") +
								"{1}" + AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning2") +
								(tf.Value.Modified
									 ? "{1}" + AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning3")
									 : ""),
								tf.Key, System.Environment.NewLine), "", MessageBoxButtons.YesNo).ShowDialog() ==
						DialogResult.Yes)
						revert = true;
					else
						spd.Close();
				}

				if (pd != null && !revert)
				{
					if (new Lib.Win.MessageForm(
							string.Format(
								AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning4") + " " +
								AppEnvironment.StringResources.GetString("DocControl.TmpFilePrintWarning") +
								"{1}" + AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning2") +
								(tf.Value.Modified
									 ? "{1}" + AppEnvironment.StringResources.GetString("DocControl.TmpFileWarning3")
									 : ""),
								tf.Key, System.Environment.NewLine), "", MessageBoxButtons.YesNo).ShowDialog() ==
						DialogResult.Yes)
						revert = true;
					else
						pd.Close();
				}

				if (revert)
				{
					if (pd != null)
					{
						pd.BringToFront();
						pd.Activate();
					}
					if (sad != null)
					{
						sad.BringToFront();
						sad.Activate();
					}
					if (spd != null)
					{
						spd.BringToFront();
						spd.Activate();
					}
				}
				else
				{
					tf.Value.LinkCnt--;
					if (tf.Value.LinkCnt <= 0)
						Lib.Win.Document.DocumentEnvironment.RemoveTmpFile(tf.Key);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#endregion

		#region Exit
		public const int SC_CLOSE = 0xF060;
		public const int WM_SYSCOMMAND = 0x0112;
		public bool _closeClick;

		protected override void WndProc(ref Message m)
		{
			try
			{
				if (m.Msg == WM_SYSCOMMAND && m.WParam != null && (int)m.WParam == SC_CLOSE)
					_closeClick = true;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, m.ToString());
			}
			base.WndProc(ref m);
		}

		private void ExitApp(bool withCheck = false)
		{
			if (withCheck)
			{
				if (Lib.Win.Document.DocumentEnvironment.TmpFiles.Count > 0)
				{
					SaveFile();
					foreach (KeyValuePair<string, Lib.Win.Document.Objects.TmpFile> kv in Lib.Win.Document.DocumentEnvironment.TmpFiles)
					{
						if (kv.Value.Window != null)
						{
							SubFormDialog sfd = kv.Value.Window as SubFormDialog;
							if (sfd != null && sfd.DocControl != null)
								sfd.SaveFile();
						}
					}
				}

				if (Lib.Win.Document.DocumentEnvironment.TmpFiles.Count(x => x.Value.Modified || (x.Value.Window == null && x.Value.LinkCnt > 1) || (x.Value.Window != null && x.Value.LinkCnt > 2)) > 0)
				{
					if (new Lib.Win.MessageForm(string.Format(AppEnvironment.StringResources.GetString("TmpFilesOnCloseWarning"), System.Environment.NewLine), "", MessageBoxButtons.YesNo).ShowDialog(this) == DialogResult.Yes)
						return;
				}
				try
				{
					for (int i = 0; i < Lib.Win.Document.DocumentEnvironment.TmpFiles.Count; i++)
					{
						if (Lib.Win.Document.DocumentEnvironment.TmpFiles[i].Value.Window != null)
						{
							SubFormDialog sfd = Lib.Win.Document.DocumentEnvironment.TmpFiles[i].Value.Window as SubFormDialog;
							if (sfd != null && sfd.DocControl != null)
								sfd.DocControl.WatchOnFile = false;
						}
						else if (Lib.Win.Document.DocumentEnvironment.TmpFiles[i].Value.IsInMain && docControl != null)
							docControl.WatchOnFile = false;

						Slave.DeleteFile(Lib.Win.Document.DocumentEnvironment.TmpFiles[i].Value.TmpFullName);
					}
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
			}

			ExitForm();
			if (notifyIcon != null)
				notifyIcon.Visible = false;
			if (Program.InstanceHandler != null)
				Program.InstanceHandler.RaiseMutex(Program.MutexName);// "DocView.EXE");
			Application.Exit();
		}

		private void ExitForm()
		{
			notifyIcon.Visible = true;
			SaveState();
			if (faxInReceiver != null)
			{
				faxInReceiver.Exit();
				faxInReceiver.Dispose();
			}
			if (messageReceiver != null)
			{
				messageReceiver.Exit();
				messageReceiver.Dispose();
			}
		}

		#endregion

		#region File
		private void SaveFile(Lib.Win.Document.DocumentEnvironment.ActionBefore act = Lib.Win.Document.DocumentEnvironment.ActionBefore.LeaveFile)
		{
			if (docControl != null && docControl.ImageDisplayed && docControl.Modified)
				if (File.Exists(docControl.FileName))
				{
					docControl.TestImage(act);
				}
		}

		private void ClearDoc()
		{
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(ClearDoc));
				return;
			}

			SaveFile();

			try
			{
				fileName = string.Empty;
				curDocString = string.Empty;
				curFaxID = 0;
				documentModelCurrent = null;
				docControl.SetDocumentModelAsCurrent(null);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}

			if (mISeparator != null && mISeparator.Visible)
			{
				for (int i = mINotes.MenuItems.Count - 1; i >= 0; i--)
				{
					if (mINotes.MenuItems[i].Tag is OiGroupTag)
					{
						mINotes.MenuItems.RemoveAt(i);
					}
				}

				mISeparator.Visible = false;
			}

			statusBarPanelDoc.Text = string.Empty;
			statusBarPanelSecure.Text = string.Empty;
			statusBarPanelDSP.Text = string.Empty;
			statusBarPanelPage.Text = string.Empty;
			statusBarPanelPage.ToolTipText = string.Empty;

			Text = AppEnvironment.StringResources.GetString("ArchiveDocs") + AppEnvironment.CompanyName;
		}

		private void ClearAll()
		{
			try
			{
				if (docChangedReceiver != null)
				{
					docChangedReceiver.Exit();
					docChangedReceiver.Received -= receiver_Received;
					docChangedReceiver = null;
				}

				curImageID = -1;

				ClearDoc();

				bCheck = ButtonCheck.No;

				RefreshInfo(true);

				curFaxID = 0;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#endregion

		#region Folders
		private void CheckReadyToDragDrop(DragEventArgs e)
		{
			if (folders is null)
			{
				return;
			}

			var wn = folders.WorkFolderNode;

			if (wn is null)
			{
				folders.DragDropState = null;
				return;
			}

			if (
				wn.Emp is Employee emp &&//есть поле сотрудника
				e.Data?.GetData(typeof(DocumentsCollection)) is DocumentsCollection documents &&//есть данные необходимого типа
				documents.Documents.Any())//данные непустые
			{
				if (folders.DragDropState is null || folders.DragDropState.DocumentsCollection != documents)//проверяем, чтобы создавать объект только по необходимости, а не каждый раз
				{
					folders.DragDropState = new FoldersDragDropState()
					{
						DocumentsCollection = documents,
						Employee = emp,
					};
				}

				var ptc = folders.PointToClient(new Point(e.X, e.Y));
				var isWorkFolderMouseOver = wn.Bounds.Contains(ptc);//мышь над папкой "в работе"

				folders.DragDropState.CanDrop = isWorkFolderMouseOver;
			}
		}

		private void WorkFolderDragOver(object o, DragEventArgs e)
		{
			CheckReadyToDragDrop(e);

			if(
				!(folders is null) && 
				!(folders.DragDropState is null) && 
				folders.DragDropState.CanDrop)
			{
				e.Effect = DragDropEffects.All;
			}
			else
			{
				e.Effect = DragDropEffects.None;
			}
		}

		private void WorkFolderDragDrop(object o, DragEventArgs e)
		{
			if (
				!(folders is null) &&
				!(folders.DragDropState is null) &&
				folders.DragDropState.CanDrop)
			{
				var docs = folders.DragDropState.DocumentsCollection.GetDocIDs().ToArray();
				var empId = folders.DragDropState.Employee.ID;

				new FolderSelectDialog(docs, empId);
			}
		}

		private void folders_AfterSelect(object sender, TreeViewEventArgs e)
		{
			if (folderUpdateTimer != null)
			{
				folderUpdateTimer.Tick -= new EventHandler(folderUpdateTimer_Tick);
				folderUpdateTimer.Stop();
				folderUpdateTimer.Dispose();
				folderUpdateTimer = null;
			}
			Context oldContext = null;

			if (folders.PreviousSelectedNode != null)
				oldContext = folders.PreviousSelectedNode.BuildContext();
			
			CursorSleep();

			Node node = (Node)e.Node;
			docControl.TestImage();
			Context nodeContext = node.BuildContext();
			lastSelectedNode = node;

			docControl.DocControlImageEditor.FlowLayoutPanelViewTools.Visible = false;
			tiffAnnotationBar.Visible = false;

			if (node.IsDocument())
			{
				if (DocumentID != nodeContext.ID)
				{
					ClearAll();
				}

				docGrid.CurrentCell = null;
				
				if (docControl.DocumentID != DocumentID)
				{
					var sr = AppEnvironment.DocData.GetSendRightForDBDocument(DocumentID);
					docControl.SetDocumentID(DocumentID, sr);/////////////////////////////////////
				}
				else
					documentIDfromMessage = -DocumentID;
				curDocString = node.Text;
				Text = curDocString;
				fileName = curImageID > 0 ? docControl.FileName : string.Empty;

				bCheck = ButtonCheck.MoveImg;

				AfterLoadCell();
				ReloadCurrentDoc();
			}
			else
			{
				#region права на печать всё из папки
				SendRight currentFolderSendRight;

				if (node.IsWork())
				{
					DataTable dt = AppEnvironment.DocData.GetWorkFolderDocs(
						AppEnvironment.CurCultureInfo.Name, 
						AppEnvironment.UserSettings.PersonID, 
						curEmpID, 
						node.ID, 
						docGrid.Source.Token);

					var docIDs = new List<int>();
					
					foreach (DataRow dr in dt.Rows)
					{
						docIDs.Add((int)dr[AppEnvironment.DocData.IDField]);
					}
				}
				else if (node.IsScaner())
				{
					currentFolderSendRight = AppEnvironment.DocData.GetSendRightForUnsavedDocument();
				}
				else
				{
					currentFolderSendRight = SendRight.CanAll;
				}

				menuPrintFolder.Visible = false;//currentFolderSendRight.HasFlag(SendRight.CanPrint);
				#endregion

				if (!nodeContext.AtHome(oldContext))
					ClearAll();
			}

			Console.WriteLine("{0}: Node selected. Loading docs", DateTime.Now.ToString("HH:mm:ss fff"));
			if (folders.SelectedNode == node)
			{
				folders.Cursor = Cursors.AppStarting;
				docGrid.Cursor = Cursors.WaitCursor;

				node.LoadDocs(docGrid, true, node.IsDocument() ? -1 : node.CurID, null);
				InvokeIfRequired(() =>
					{
						if (AppEnvironment.UserSettings.FolderUpdateTime > 0 && node.IsFound() && node.ID != 0)
						{
							folderUpdateTimer = new System.Windows.Forms.Timer();
							folderUpdateTimer.Enabled = true;
							folderUpdateTimer.Interval = AppEnvironment.UserSettings.FolderUpdateTime * 60000;
							folderUpdateTimer.Tick += new EventHandler(folderUpdateTimer_Tick);
							folderUpdateTimer.Start();
						}

						CursorWake();
					});

				Console.WriteLine("{0}: Docs loaded", DateTime.Now.ToString("HH:mm:ss fff"));
			}
		}

		void folderUpdateTimer_Tick(object sender, EventArgs e)
		{
			InvokeIfRequired(() =>
			{
				Node node = folders.SelectedNode as Node;
				if (node != null && node.IsFound() && node.ID > 0)
				{
					node.LoadDocs(docGrid, false, DocumentID);
					if (folderUpdateTimer != null)
						folderUpdateTimer.Enabled = true;
				}
				else
				{
					var tim = sender as System.Windows.Forms.Timer;
					if (tim != null)
					{
						tim.Tick -= new EventHandler(folderUpdateTimer_Tick);
						tim.Stop();
						tim.Dispose();
					}
					if (folderUpdateTimer != null)
					{
						if (folderUpdateTimer != tim)
						{
							folderUpdateTimer.Tick -= new EventHandler(folderUpdateTimer_Tick);
							folderUpdateTimer.Stop();
							folderUpdateTimer.Dispose();
						}
						folderUpdateTimer = null;
					}
				}
			});
		}

		private void InitFolders()
		{
			if (Disposing || IsDisposed)
				return;
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(InitFolders));
				return;
			}

			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "InitFolders()");
#endif

				folders.SelectedNode = null;
				statusBarPanelArchive.Text = AppEnvironment.CompanyName;

				if (folders.Nodes.Count > 0)
					folders.Nodes.Clear();

				// добавить специальные папки 
				if (AppEnvironment.IsConnected)
				{
					try
					{
						folders.CreateWorkFolderRoot();
						string ids = string.Join(",", AppEnvironment.UserSettings.LinkDocIDs.Cast<int>().Select(id => id.ToString()).ToArray());

						if (!string.IsNullOrEmpty(ids))
						{
							using (DataTable dt = AppEnvironment.DocData.GetLinkDocs(ids))
							{
								foreach (DataRow dr in dt.Rows)
								{
									var docRepresentation = new DocDisplay(dr)
										.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);

									folders.AddDocumentNode((int)dr[AppEnvironment.DocData.IDField], false, docRepresentation, 1.Equals(dr["Связи"]));
								}

								dt.Dispose();
							}
						}

#if AdvancedLogging
					using (Lib.Log.Logger.DurationMetter("InitFolders folders.CreateFoundRoot();"))
#endif
						folders.CreateFoundRoot();

						folders.CreateCatalogRoot();
					}
					catch (Exception ex)
					{
						Lib.Win.Data.Env.WriteToLog(ex);
						ErrorShower.OnShowError(this, ex.Message, AppEnvironment.StringResources.GetString("Error"));
					}

					if (Lib.Win.Document.DocumentEnvironment.GetServers().Any(x => !string.IsNullOrEmpty(x.FaxPath)))
					{
						// факсы входящие
						folders.CreateFaxInRoot();

						menuGotoFaxIn.Visible = (folders.FaxInNode != null);

						// факсы отправленные
						folders.CreateFaxOutRoot();
					}

					// сканер
					if (Lib.Win.Document.DocumentEnvironment.GetServers().Any(x => !string.IsNullOrEmpty(x.ScanPath)))
						folders.CreateScanerRoot();
				}

				// убираем болд
				folders.RemoveBold();

			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "InitFolders()");
#endif
			}
		}

		private void LoadFolders()
		{
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(LoadFolders));
				return;
			}

			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "LoadFolders()");
#endif
				Task.Factory.StartNew(new Action(AppEnvironment.ReloadReadData));
				Console.WriteLine("{0}: Init folders", DateTime.Now.ToString("HH:mm:ss fff"));
				InitFolders();
				Console.WriteLine("{0}: Init finished", DateTime.Now.ToString("HH:mm:ss fff"));

				string path = AppEnvironment.General.Option("Path").Value as string;

				try
				{
					if (!path.StartsWith("|"))
					{
						this.path = Directory.Exists(path) ? path : string.Empty;
					}
				}
				catch
				{
					this.path = string.Empty;
				}
				
//				curDocID = 0;
				int loadedDocID = (int)AppEnvironment.General.Option("DocID").Value;
				string loadedFileName = AppEnvironment.General.Option("FileName").Value as string;
				int workFolderID = AppEnvironment.General.LoadIntOption("WorkFolderID", 0);
				int empID = 0;

				if (AppEnvironment.CurEmp != null)
				{
					empID = AppEnvironment.General.LoadIntOption("EmpID", AppEnvironment.CurEmp.ID);
				}

				Console.WriteLine("{0}: Registry loaded", DateTime.Now.ToString("HH:mm:ss fff"));

				if (!openDocWin)
				{
					string contextModeStr = AppEnvironment.General.Option("ContextMode").Value as string;
					var emp = new Employee(empID, AppEnvironment.EmpData);
					Context context = Context.BuildContext(contextModeStr, path, workFolderID, emp);
					Console.WriteLine("{0}: Choosing doc and path", DateTime.Now.ToString("HH:mm:ss fff"));
					ChoosePathAndDoc(context, loadedDocID, loadedFileName);
				}
				else
				{
					var sendRight = AppEnvironment.DocData.GetSendRightForDBDocument(loadedDocID);
					Console.WriteLine("{0}: Opening in new window", DateTime.Now.ToString("HH:mm:ss fff"));

					AppEnvironment.NewWindow(documentModelCurrent, null, new Context(Misc.ContextMode.Document));
				}

				Console.WriteLine("{0}: Updating Work Folders", DateTime.Now.ToString("HH:mm:ss fff"));

				folders.UpdateFaxStatus();

				Console.WriteLine("{0}: Folders Loaded", DateTime.Now.ToString("HH:mm:ss fff"));

			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "LoadFolders()");
#endif
			}
		}

		private bool ChoosePathAndDoc(Context context, int loadedDocID, string loadedFileName)
		{
			if (context == null)
				return false;

			bool docSoft = (loadedDocID == DocumentID && loadedDocID > 0);
			bool fileSoft = string.Equals(fileName, loadedFileName, StringComparison.InvariantCultureIgnoreCase);
			bool result = false;

			switch (context.Mode)
			{
				case Misc.ContextMode.Catalog:
					if (folders.CatalogNode != null)
					{
						Console.WriteLine("{0}: Choosing catalog doc", DateTime.Now.ToString("HH:mm:ss fff"));
						if (loadedDocID > 0)
							result = SelectDBDoc(loadedDocID, context.Path, docSoft);
						else
							folders.SelectCatalogNode(AppEnvironment.DocData.GetFullPath(context.Path), loadedDocID);
					}
					break;

				case Misc.ContextMode.Scaner:
					if (folders.ScanerNode != null)
					{
						Console.WriteLine("{0}: Choosing scan", DateTime.Now.ToString("HH:mm:ss fff"));
						folders.SelectScanerFolder(context.Path, folders.ScanerNode, loadedFileName);
						result = true;
					}
					break;

				case Misc.ContextMode.FaxIn:
					if (folders.FaxInNode != null)
					{
						Console.WriteLine("{0}: Choosing fax in", DateTime.Now.ToString("HH:mm:ss fff"));
						FileInfo fi = new FileInfo(loadedFileName);
						folders.SelectFaxIn(context.ID);
						result = docGrid.SelectConditional(AppEnvironment.FaxData.FileNameField, fi.Name, fileSoft);
					}
					break;

				case Misc.ContextMode.FaxOut:
					if (folders.FaxOutNode != null)
					{
						Console.WriteLine("{0}: Choosing fax out", DateTime.Now.ToString("HH:mm:ss fff"));
						FileInfo fi = new FileInfo(loadedFileName);
						folders.SelectFaxOut(context.ID);
						result = docGrid.SelectConditional(AppEnvironment.FaxData.FileNameField, fi.Name, fileSoft);
					}
					break;

				case Misc.ContextMode.SystemFolder:
					if (context.Path.Length > 0 && Directory.Exists(context.Path))
					{
						Console.WriteLine("{0}: Choosing disk file", DateTime.Now.ToString("HH:mm:ss fff"));
						folders.AddSystemFolder(context.Path, loadedFileName);
						result = true;//docGrid.SelectConditional(Environment.ImageReader.FullNameField, loadedFileName, fileSoft);
					}
					break;

				case Misc.ContextMode.WorkFolder:
					if (folders.WorkFolderNode != null)
					{
						try
						{
							Console.WriteLine("{0}: choosing work folder {1}", DateTime.Now.ToLongTimeString(), context.ID);
							result = folders.SelectWorkFolder(context.ID, context.Emp, loadedDocID);

							if (result && loadedDocID > 0)
							{
								Console.WriteLine("{0}: choosing document in work folder {1}", DateTime.Now.ToLongTimeString(), loadedDocID);
								result = docGrid.SelectConditional(AppEnvironment.DocData.IDField, loadedDocID, docSoft);
							}
						}
						catch (Exception ex)
						{
							Lib.Win.Data.Env.WriteToLog(ex, "Рабочая папка" + System.Environment.NewLine + System.Environment.NewLine + "loadedDocID: " + loadedDocID);
						}
					}
					break;

				case Misc.ContextMode.SharedWorkFolder:
					if (folders.SharedWorkFolderNode != null)
					{
						try
						{
							Console.WriteLine("{0}: Choosing shared work folder {1}", DateTime.Now.ToString("HH:mm:ss fff"), context.ID);
							folders.SelectSharedWorkFolder(context.ID, folders.SharedWorkFolderNode, loadedDocID);
						}
						catch (Exception ex)
						{
							Lib.Win.Data.Env.WriteToLog(ex, "Общая папка" + System.Environment.NewLine + System.Environment.NewLine + "loadedDocID: " + loadedDocID.ToString());
						}
					}
					break;

				case Misc.ContextMode.Found:
					if (folders.FoundNode != null)
					{
						Console.WriteLine("{0}: Choosing found doc", DateTime.Now.ToString("HH:mm:ss fff"));
						folders.SelectFoundFolder(context.ID, folders.FoundNodes(context.Emp.ID) ?? folders.FoundNode, loadedDocID);
						result = true;
					}
					break;
				case Misc.ContextMode.Document:
					if (AppEnvironment.UserSettings.LinkDocIDs.Count > 0)
					{
						Console.WriteLine("{0}: Choosing document", DateTime.Now.ToString("HH:mm:ss fff"));
						result = folders.SelectDocumentNode(context.ID, (context.ID == loadedDocID) ? -1 : loadedDocID) != null;
					}

					break;
			}

			return result;
		}

		private void RefreshMessageReceivers(object sender, DoWorkEventArgs e)
		{
			try
			{

				if (AppEnvironment.IsConnected && AppEnvironment.CurEmp != null)
				{
					if (Kesco.Lib.Win.Data.Settings.DS_document != AppEnvironment.ConnectionStringDocument)
						Kesco.Lib.Win.Data.Settings.DS_document = AppEnvironment.ConnectionStringDocument;
					if (Kesco.Lib.Win.Data.Settings.DS_person != AppEnvironment.ConnectionStringPersons)
						Kesco.Lib.Win.Data.Settings.DS_person = AppEnvironment.ConnectionStringPersons;
					// получатели сообщений по документам
					if (messageReceiver != null)
					{ // это надёжней чем UpdateSQL
						messageReceiver.Exit();
						messageReceiver.Received -= receiver_Received;
						messageReceiver.Dispose();
						messageReceiver = null;
					}
					messageReceiver = CreateReceiver(11, AppEnvironment.CurEmp.ID);
					if (messageReceiver != null)
					{
						messageReceiver.Received += receiver_Received;
						messageReceiver.Start();
					}
					// получатели факсов
					if (AppEnvironment.IsFaxReceiver())
					{
						if (faxInReceiver == null)
						{
							faxInReceiver = CreateReceiver(12, AppEnvironment.CurEmp.ID);
							if (faxInReceiver != null)
							{
								faxInReceiver.Received += receiver_Received;
								faxInReceiver.Start();
							}
						}
						else
							faxInReceiver.UpdateSql();
					}
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private Lib.Win.Receive.Receive CreateReceiver(int condition, int empID)
		{
			return AppEnvironment.IsConnected ? new Lib.Win.Receive.Receive(Lib.Win.Document.DocumentEnvironment.ConnectionStringDocument,
				AppEnvironment.SubscribeTable, condition, empID, 3) : null;
		}

		private void RefreshFolders()
		{
			if (Disposing || IsDisposed)
				return;
			CursorSleep();
			try
			{
				Context lastContext = curContext;
				int lastDocID = DocumentID;
				string lastFileName = fileName;

				if (docGrid.Style != null)
					docGrid.Style.Save();
				docGrid.SetSilent();
				docGrid.DataSource = null;

				ClearInfo();

				Slave.DoWork(RefreshMessageReceivers, null);

				Lib.Win.Document.DocumentEnvironment.RefreshServers();

				InitFolders();

				folders.UpdateFaxStatus();
				UpdateWorkContext();

				if (!ChoosePathAndDoc(lastContext, lastDocID, lastFileName))
					ClearAll();

				RefreshLinks();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			CursorWake();
		}

		private void RefreshWorkFolders()
		{
			try
			{
				if (folders.WorkFolderNode != null)
				{
					if (folders.SelectedNode != null && folders.SelectedNode.IsWorkFolder())
						RefreshDocsSafeThread();
					else
						UpdateWorkContext();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void RefreshDocsSafeThread()
		{
			RefreshDocs(0);
		}

		private void RefreshDocs(int curID)
		{
			if (InvokeRequired)
			{
				Invoke(() => RefreshDocs(curID));
				return;
			}

			if (IsDisposed || Disposing)
				return;

			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "RefreshDocs()");
#endif

				if (!docGrid.IsMultiple)
				{
					if (folders is null || folders.SelectedNode is null || folders.SelectedNode.IsDocument() && docGrid.SelectedRows.Count < 1)
						return;

					int rowIndex = docGrid.CurrentRowIndex;
					if (curID < 1)
						curID = docGrid.GetCurID();

#if AdvancedLogging
					using (Lib.Log.Logger.DurationMetter("RefreshDocs folders.SelectedNode.LoadDocs(docGrid, false)"))
#endif
					if (curID > 0 || !string.IsNullOrEmpty(fileName))
					{
						folders.SelectedNode.LoadDocs(docGrid, false, curID, fileName);

					}
					else if (curID > 0 && docGrid.IsFaxes())
					{
						folders.SelectedNode.LoadDocs(docGrid, false, curID);
						docGrid.SelectByID(curID);
					}
					else
					{
						folders.SelectedNode.LoadDocs(docGrid, false, 0);
					}
				}
				else if (docGrid.IsMultiple)
				{
					ClearInfo();
					folders.SelectedNode.LoadDocs(docGrid, false, 0);
				}

#if AdvancedLogging
				using (Lib.Log.Logger.DurationMetter("RefreshDocs UpdateWorkContext();"))
#endif
				UpdateWorkContext();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "RefreshDocs()");
#endif
			}
		}

		private void SelectDBDocAtPersonFolder(int docID, int personID)
		{
			SelectDBDoc(docID, FolderTree.FolderNodes.PathNodes.CatalogNodes.CatalogNode.CatalogPathInitial + FolderTree.FolderNodes.PathNodes.CatalogNodes.CatalogNode.WrapPersonID(personID));
		}

		#endregion

		#region Info

		private void SetInfoPlace()
		{
			if (AppEnvironment.General == null)
				return;

			int testParam = AppEnvironment.General.LoadIntOption("ShowInMainWindow", showMessageState);
			bool showMess = infoGrid.Visible;
			if (showMessageState != testParam)
			{
				showMessageState = testParam;

				switch (showMessageState)
				{
					case 0:
						if (splitContainerDoc.Panel2.Contains(infoGrid))
						{
							splitContainerDoc.Panel2.Controls.Remove(infoGrid);
							splitContainerDoc.Panel2Collapsed = true;
						}
						if (splitContainerGrids.Panel2.Contains(infoGrid))
						{
							splitContainerGrids.Panel2.Controls.Remove(infoGrid);
							splitContainerGrids.Panel2Collapsed = true;
						}
						if (!splitContainerList.Panel1.Contains(infoGrid))
							splitContainerList.Panel1.Controls.Add(infoGrid);
						splitContainerTree.Panel2MinSize = 2 * splitContainerTree.Panel1MinSize;
						splitContainerList.Panel1Collapsed = !showMess;
						break;
					case 1:
						if (splitContainerList.Panel1.Contains(infoGrid))
						{
							splitContainerList.Panel1.Controls.Remove(infoGrid);
							splitContainerList.Panel1Collapsed = true;
							splitContainerTree.Panel2MinSize = splitContainerTree.Panel1MinSize;
						}
						if (splitContainerDoc.Panel2.Contains(infoGrid))
						{
							splitContainerDoc.Panel2.Controls.Remove(infoGrid);
							splitContainerDoc.Panel2Collapsed = true;
						}
						if (!splitContainerGrids.Panel2.Contains(infoGrid))
							splitContainerGrids.Panel2.Controls.Add(infoGrid);
						splitContainerGrids.Panel2Collapsed = !showMess;
						break;
					case 2:
						if (splitContainerList.Panel1.Contains(infoGrid))
						{
							splitContainerList.Panel1.Controls.Remove(infoGrid);
							splitContainerList.Panel1Collapsed = true;
							splitContainerTree.Panel2MinSize = splitContainerTree.Panel1MinSize;
						}
						if (splitContainerGrids.Panel2.Contains(infoGrid))
						{
							splitContainerGrids.Panel2.Controls.Remove(infoGrid);
							splitContainerGrids.Panel2Collapsed = true;
						}
						if (!splitContainerDoc.Panel2.Contains(infoGrid))
							splitContainerDoc.Panel2.Controls.Add(infoGrid);
						splitContainerDoc.Panel2Collapsed = !showMess;
						break;
				}
			}
		}

		private void ReadTimerProcessor(object sender, EventArgs e)
		{
			readTimer.Stop();
			if (docGrid.IsSingle && IsNotRead())
				AppEnvironment.CmdManager.Commands["MarkReadMessages"].Execute();
		}

		protected override void OnActivated(EventArgs e)
		{
			using (Lib.Log.Logger.DurationMetter("MainFormDialoge OnActivated"))
				base.OnActivated(e);
		}

		private void RefreshInfo(bool forced = false)
		{
			Console.WriteLine("{0}: RefreshInfo", DateTime.Now.ToString("HH:mm:ss fff"));
			if ((DocumentID > 0 && DocumentID != infoGrid.DocID) || forced)
			{
				InvokeIfRequired((MethodInvoker)(() => infoGrid.LoadInfo(DocumentID)));
			}
		}

		private void ClearInfo()
		{
			Console.WriteLine("{0}: ClearInfo", DateTime.Now.ToString("HH:mm:ss fff"));
			InvokeIfRequired((MethodInvoker)(() => infoGrid.LoadInfo(0)));
		}

		#endregion

		#region Links

		private void RefreshLinks()
		{
			if (Disposing || IsDisposed)
				return;
			try
			{
				if (InvokeRequired)
					BeginInvoke((MethodInvoker)(docControl.RefreshLinks));
				else
					docControl.RefreshLinks();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#endregion

		#region Layout

		private void splitContainerTree_ClientSizeChanged(object sender, EventArgs e)
		{
			try
			{
				if (splitContainerTree.Height < splitContainerTree.SplitterDistance + splitContainerTree.Panel2MinSize)
					if (splitContainerTree.SplitterDistance > splitContainerTree.Panel1MinSize)
					{
						if (splitContainerTree.Height - splitContainerTree.Panel2MinSize >
							splitContainerTree.Panel1MinSize)
							splitContainerTree.SplitterDistance = splitContainerTree.Height -
																  splitContainerTree.Panel2MinSize;
						else if (splitContainerTree.Height > splitContainerTree.Panel1MinSize)
							splitContainerTree.SplitterDistance = splitContainerTree.Panel1MinSize;
					}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void splitContainerList_ClientSizeChanged(object sender, EventArgs e)
		{
			try
			{
				if (!splitContainerList.Panel1Collapsed &&
					splitContainerList.Height < splitContainerList.SplitterDistance + splitContainerList.Panel2MinSize)
					if (splitContainerList.SplitterDistance > splitContainerList.Panel1MinSize)
					{
						if (splitContainerList.Height - splitContainerList.Panel2MinSize >
							splitContainerList.Panel1MinSize)
							splitContainerList.SplitterDistance = splitContainerList.Height -
																  splitContainerList.Panel2MinSize;
						else if (splitContainerList.Height > splitContainerList.Panel1MinSize)
							splitContainerList.SplitterDistance = splitContainerList.Panel1MinSize;
					}
				if (splitContainerList.Panel1.ClientSize.Height == splitContainerList.Panel1MinSize)
				{// чтобы обновился docGrid
					splitContainerList.SplitterDistance++;
				}
				if (splitContainerList.Panel2.ClientSize.Height == splitContainerList.Panel2MinSize)
				{
					splitContainerList.SplitterDistance--;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void splitContainerMain_ClientSizeChanged(object sender, EventArgs e)
		{
			try
			{
				if (splitContainerMain.Width < splitContainerMain.SplitterDistance + splitContainerMain.Panel2MinSize)
					if (splitContainerMain.SplitterDistance > splitContainerMain.Panel1MinSize)
					{
						if (splitContainerMain.Width - splitContainerMain.Panel2MinSize >
							splitContainerMain.Panel1MinSize)
							splitContainerMain.SplitterDistance = splitContainerMain.Width -
																  splitContainerMain.Panel2MinSize;
						else if (splitContainerMain.Width > splitContainerMain.Panel1MinSize)
							splitContainerMain.SplitterDistance = splitContainerMain.Panel1MinSize;
					}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void splitContainerGrids_ClientSizeChanged(object sender, EventArgs e)
		{
			try
			{
				if (!splitContainerGrids.Panel2Collapsed &&
					splitContainerGrids.Width < splitContainerGrids.SplitterDistance + splitContainerGrids.Panel2MinSize)
					if (splitContainerGrids.SplitterDistance > splitContainerGrids.Panel1MinSize)
					{
						if (splitContainerGrids.Width - splitContainerGrids.Panel2MinSize >
							splitContainerGrids.Panel1MinSize)
							splitContainerGrids.SplitterDistance = splitContainerGrids.Width -
																   splitContainerGrids.Panel2MinSize;
						else if (splitContainerGrids.Width > splitContainerGrids.Panel1MinSize)
							splitContainerGrids.SplitterDistance = splitContainerGrids.Panel1MinSize;
					}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void splitContainerDoc_ClientSizeChanged(object sender, EventArgs e)
		{
			try
			{
				if (!splitContainerDoc.Panel2Collapsed &&
					splitContainerDoc.Height < splitContainerDoc.SplitterDistance + splitContainerDoc.Panel2MinSize)
					if (splitContainerDoc.SplitterDistance > splitContainerDoc.Panel1MinSize)
					{
						if (splitContainerDoc.Height - splitContainerDoc.Panel2MinSize > splitContainerDoc.Panel1MinSize)
							splitContainerDoc.SplitterDistance = splitContainerDoc.Height -
																 splitContainerDoc.Panel2MinSize;
						else if (splitContainerDoc.Height > splitContainerDoc.Panel1MinSize)
							splitContainerDoc.SplitterDistance = splitContainerDoc.Panel1MinSize;

					}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		#endregion

		#region SendSave
		private void SetSendAndSaveMenuAndButtonsStatus()
		{
			menuItemSendEmailOfSendDocumentsOutButton.Visible = false;
			menuItemSendEmailOfSendDocumentsOutButton.Enabled = true;
			menuItemSendEmailOfMenuSend.Visible = false;
			menuItemSendEmailOfMenuSend.Enabled = true;

			menuItemSaveToDiskOfSendDocumentsOutButton.Visible = false;
			menuItemSaveToDiskOfSendDocumentsOutButton.Enabled = true;
			menuItemSaveToDiskOfMenuSend.Visible = false;
			menuItemSaveToDiskOfMenuSend.Enabled = true;

			buttonSendDocumentsFromArchive.Visible = false;
			buttonSendDocumentsFromArchive.Enabled = true;
			buttonSendDocumentsFromArchiveJustEmail.Visible = false;
			buttonSendDocumentsFromArchiveJustSaveToDisk.Visible = false;
		}

		private void ExpandOnClick(object _, EventArgs __)
		{
			if (!buttonSendDocumentsFromArchive.DropDownButtonPressed)
			{
				if (!buttonSendDocumentsFromArchive.ButtonPressed)
				{
					buttonSendDocumentsFromArchive.HideDropDown();
				}
				else
				{
					buttonSendDocumentsFromArchive.ShowDropDown();
				}
			}
		}

		#endregion

		#region MainFormDialog
		public void docComponent_DocumentSaved(object sender, DocumentSavedEventArgs e)
		{
			try
			{
				if (docControl != null)
					docControl.OnDocSaved(sender, e);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void MainFormDialog_Load(object sender, EventArgs e)
		{
			if (Program.splash != null)
			{
				Program.splash.Close();
				Program.splash = null;
			}
			ClearAll();
			try
			{
				////костыль, который предотвращает зависание, которое лечится щелчком по иконке в трее
				//ThreadReanimator.Start(
				//	this, 
				//	()=> 
				//	{
				//		var message = "!!!!! the main thread has been blocked";
				//		Console.WriteLine($"{DateTime.Now:HH:mm:ss fff}: {message}");
				//		Logger.WriteEx(new Exception(message)); 
				//	});

				bCheck = ButtonCheck.MoveImg;

				// установка имени пользователя
				docControl.EmpName = AppEnvironment.UserName;

				// получатели сообщений
				Slave.DoWork(RefreshMessageReceivers, null);
				SetSendAndSaveMenuAndButtonsStatus();
				menuItemSaveSelectedAsStamp.Visible = Lib.Win.Document.DocumentEnvironment.IsDomainAdmin();
				Lib.Win.Options.Folder root = new Lib.Win.Options.Root();

				// отображение панели страниц
				if (!toTray)
				{
					AppEnvironment.Layout.LoadStringOption("ShowPagesPanel", $"{true}", ShowPagesPanel);
					this.docControl.DocControlImageEditor.ButtonShowThumbnailsClicked += SaveShowThumbnailsOption;
					docControl.ShowWebPanel = Convert.ToBoolean(AppEnvironment.Layout.LoadStringOption("ShowWebPanel", docControl.ShowWebPanel.ToString()));
				}

				//настройка высоты панели инструментов
				AdjustPanelToolsHeightWithEditorPanelViewToolsHeight();

				// отображение панели заметок
				tiffAnnotationBar.Visible = false;
				AppEnvironment.Layout.LoadStringOption("ShowNoteBar", $"{tiffAnnotationBar.Visible}", ShowNoteBar);

				// координата X окна
				int left = AppEnvironment.Layout.LoadIntOption("WindowX", Left);

				// координата Y окна
				int top = AppEnvironment.Layout.LoadIntOption("WindowY", Top);

				// высота окна
				Height = AppEnvironment.Layout.LoadIntOption("WindowHeight", Height);

				// ширина окна
				Width = AppEnvironment.Layout.LoadIntOption("WindowWidth", Width);

				Screen sr = Screen.AllScreens.FirstOrDefault(x => x.Bounds.Contains(left, top));
				if(sr != null)
				{
					Top = top;
					Left = left;
				}

				// полный экран или нет
				bool maximized = (WindowState == FormWindowState.Maximized);
				object optValue = AppEnvironment.Layout.LoadStringOption("FullScreen", maximized.ToString());
				lastGoodState = Convert.ToBoolean(optValue) ? FormWindowState.Maximized : FormWindowState.Normal;

				if (WindowState != FormWindowState.Minimized)
					Lib.Win.Document.DocumentEnvironment.FormRectangle = this.Bounds;
				if (!toTray)
					WindowState = lastGoodState;


				optValue = AppEnvironment.Layout.LoadStringOption("InfoGridVisible", infoGrid.Visible.ToString());
				infoGrid.Visible = Convert.ToBoolean(optValue);

				AppEnvironment.LoadMessageFirst = Convert.ToBoolean(AppEnvironment.Layout.LoadStringOption("LoadMessageFirst", false.ToString()));

				AppEnvironment.PersonMessage = Convert.ToBoolean(AppEnvironment.General.LoadStringOption("PersonMessage", true.ToString()));

				// высота дерева папок
				splitContainerTree.SplitterDistance = AppEnvironment.Layout.LoadIntOption("FoldersHeight", splitContainerTree.SplitterDistance);

				// высота информационного блока
				splitContainerList.SplitterDistance = AppEnvironment.Layout.LoadIntOption("DocGridHeight", splitContainerList.SplitterDistance);

				// ширина левой панели
				splitContainerMain.SplitterDistance = AppEnvironment.Layout.LoadIntOption("LeftPanelWidth", splitContainerMain.SplitterDistance);

				// ширина отображения панели сообщений в режиме слева от дерева
				splitContainerGrids.SplitterDistance = AppEnvironment.Layout.LoadIntOption("InfoGridWidth", splitContainerGrids.SplitterDistance);

				// ширина отображения панели сообщений в режиме под документом
				splitContainerDoc.SplitterDistance = AppEnvironment.Layout.LoadIntOption("InfoGridHeight", splitContainerDoc.SplitterDistance);

				int spltx = AppEnvironment.Layout.LoadIntOption("SplitterX", docControl.SplitterPlace.X);
				int splty = AppEnvironment.Layout.LoadIntOption("SplitterY", docControl.SplitterPlace.Y);
				if (spltx < 32)
					spltx = 32;
				if (splty < 32)
					splty = 32;
				docControl.SplitterPlace = new Point(spltx, splty);

				// загружаем настройки пользователя
				if (AppEnvironment.IsConnected)
				{
					AppEnvironment.UserSettings.Load();
					Lib.Win.Document.DocumentEnvironment.PersonID = AppEnvironment.UserSettings.PersonID;
				}

				statusBarPanelArchive.Text = AppEnvironment.CompanyName;
				Text += " " + statusBarPanelArchive.Text;

				string argStr = Program.BuildArgsString(Program._arguments);//сбор аргументов в строку с разделителем "пробел" и заменой адреса на короткий

				HideForm.AnalyzeArgs(argStr);
				if (!toTray)
					LoadFolders();
				else
					InitFolders();

				SendMessageDialog.MessageSend += SendMessageDialog_MessageSend;

				stateLoaded = true;
				if (toTray)
					Hide();
				else if (AppEnvironment.IsConnected && AppEnvironment.UserSettings.ShowNews)
				{
					changesDialog = new Dialogs.ChangesDialog { Changes = true, Owner = this };
					changesDialog.Show();
				}

				menuSettingsLanguage.Enabled = AppEnvironment.IsConnected;

				Console.WriteLine("{0}: Form Loaded", DateTime.Now.ToString("HH:mm:ss fff"));
				SendMessageDialog.NeedSendWindow += SendMessageDialog_NeedSendWindow;
				System.Timers.Timer udcTimer = new System.Timers.Timer(2000);
				udcTimer.AutoReset = false;
				udcTimer.Elapsed += new ElapsedEventHandler(udcTimer_Elapsed);
				udcTimer.Start();
				int workerThreads = 0;
				int avalibleThreads = 0;
				ThreadPool.GetMaxThreads(out workerThreads, out avalibleThreads);
				if (workerThreads < 20)
					Lib.Win.Data.Env.WriteToLog("Малое число доступных потоков - " + workerThreads.ToString());
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		void udcTimer_Elapsed(object sender, ElapsedEventArgs e)
		{
			Console.WriteLine("{0}: udcTimer_Elapsed", DateTime.Now.ToString("HH:mm:ss fff"));
			System.Timers.Timer udcTimer = sender as System.Timers.Timer;

			if (udcTimer != null)
			{
				udcTimer.Stop();
				udcTimer.Elapsed -= udcTimer_Elapsed;
				udcTimer.Dispose();
				udcTimer = null;
			}

			if (this.InvokeRequired)
			{
				this.BeginInvoke(
					new Action(delegate ()
					{
						if (Lib.Win.Document.Checkers.TestPrinter.CheckPrinterExists())
						{
							string path = Lib.Win.Document.DocumentEnvironment.PrinterPath;
						}
					})
				);
			}
			else if (Lib.Win.Document.Checkers.TestPrinter.CheckPrinterExists())
			{
				string path = Lib.Win.Document.DocumentEnvironment.PrinterPath;
			}

			// отключаем звук в браузере
			try
			{
				Microsoft.Win32.Registry.CurrentUser.CreateSubKey("SOFTWARE\\Microsoft\\Internet Explorer\\Main\\FeatureControl\\FEATURE_DISABLE_NAVIGATION_SOUNDS")
					.SetValue(Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName), 1, Microsoft.Win32.RegistryValueKind.DWord);
			}
			catch
			{
			}
		}

		private void SaveState()
		{
			if (!stateLoaded)
				return;
			if (InvokeRequired)
			{
				this.Invoke((MethodInvoker)(SaveState));
				return;
			}
			try
			{
				SaveFile();

				// сохраняем стили датагрида
				docGrid.Style.Save();

				// сохраняем стили инфогрида
				infoGrid.Style.Save();

				//сохраняем внешний вид окна
				SaveFormState();

				// настройки файла
				AppEnvironment.General.OptionForced<string>("FileName").Value = fileName ?? "";
				AppEnvironment.General.OptionForced<int>("DocID").Value = DocumentID;
				AppEnvironment.General.OptionForced<int>("ImageID").Value = curImageID;
				Context context = folders.GetContext();

				if (context != null)
				{
					AppEnvironment.General.OptionForced<string>("ContextMode").Value = context.Mode.ToString();
					// forced temporary?
					AppEnvironment.General.OptionForced<string>("Path").Value = context.Path;
					AppEnvironment.General.OptionForced<int>("WorkFolderID").Value = context.ID;
					if (context.Emp != null)
						AppEnvironment.General.OptionForced<int>("EmpID").Value = context.Emp.ID;
				}

				try
				{
					if (docControl.ImageDisplayed)
					{
						AppEnvironment.General.OptionForced<int>("Page").Value = docControl.Page;
						AppEnvironment.General.OptionForced<int>("ScrollPositionX").Value = docControl.ScrollPositionX;
						AppEnvironment.General.OptionForced<int>("ScrollPositionY").Value = docControl.ScrollPositionY;
					}
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}

				AppEnvironment.Settings.Save();

				// сохраняем настройки пользователя
				if (AppEnvironment.IsConnected && AppEnvironment.UserSettings.NeedSave)
					AppEnvironment.UserSettings.Save();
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
				this.Invoke((MethodInvoker)(SaveFormState));
				return;
			}
			if (WindowState == FormWindowState.Minimized || !Visible || docControl == null || !docControl.CompliteLoading)
				return;
			try
			{
				// сохраняем полный или не полный экран
				bool maximized = (WindowState == FormWindowState.Maximized);
				if (AppEnvironment.Layout != null)
				{
					AppEnvironment.Layout.OptionForced<string>("FullScreen").Value = maximized.ToString();

					// сохраняем видимость сообщений
					AppEnvironment.Layout.OptionForced<string>("InfoGridVisible").Value = infoGrid.Visible.ToString();

					//// сохраняем масштаб
					//AppEnvironment.Layout.OptionForced<string>("Zoom").Value = zoomCombo.Text;

					//сохраняем порядок загрузки документа
					AppEnvironment.Layout.OptionForced<string>("LoadMessageFirst").Value = AppEnvironment.LoadMessageFirst.ToString();

					AppEnvironment.Layout.OptionForced<int>("SplitterX").Value = docControl.SplitterPlace.X;

					AppEnvironment.Layout.OptionForced<int>("SplitterY").Value = docControl.SplitterPlace.Y;

					// высота дерева папок
					AppEnvironment.Layout.OptionForced<int>("FoldersHeight").Value = splitContainerTree.SplitterDistance;

					// высота информационного блока
					AppEnvironment.Layout.OptionForced<int>("DocGridHeight").Value = splitContainerList.SplitterDistance;

					// ширина левой панели
					AppEnvironment.Layout.OptionForced<int>("LeftPanelWidth").Value = splitContainerMain.SplitterDistance;

					// ширина отображения панели сообщений в режиме слева от дерева
					AppEnvironment.Layout.OptionForced<int>("InfoGridWidth").Value = splitContainerGrids.SplitterDistance;

					// ширина отображения панели сообщений в режиме под документом
					AppEnvironment.Layout.OptionForced<int>("InfoGridHeight").Value = splitContainerDoc.SplitterDistance;

					AppEnvironment.Layout.Save();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void MainFormDialog_LocationChanged(object sender, EventArgs e)
		{
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(() => MainFormDialog_LocationChanged(sender, e)));
				return;
			}
			try
			{
				bool normal = (WindowState == FormWindowState.Normal);

				if(normal && AppEnvironment.Layout != null)
				{
					if(!(AppEnvironment.Layout.Option("WindowX") == null))
						// координаты окна : X
						AppEnvironment.Layout.Option("WindowX").Value = Left;

					if(!(AppEnvironment.Layout.Option("WindowY") == null))
						// координаты окна : Y
						AppEnvironment.Layout.Option("WindowY").Value = Top;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			SaveFormState();
		}

		private void MainFormDialog_SizeChanged(object sender, EventArgs e)
		{
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(() => MainFormDialog_SizeChanged(sender, e)));
				return;
			}
			try
			{
				if (WindowState != FormWindowState.Minimized)
					lastGoodState = WindowState;

				bool normal = (WindowState == FormWindowState.Normal);

				if (normal && AppEnvironment.Layout != null)
				{
					if (AppEnvironment.Layout.Option("WindowWidth") == null)
						Width = AppEnvironment.Layout.LoadIntOption("WindowWidth", Width);
					else
						AppEnvironment.Layout.Option("WindowWidth").Value = Width;

					if (AppEnvironment.Layout.Option("WindowHeight") == null)
						// размер окна : Y
						Height = AppEnvironment.Layout.LoadIntOption("WindowHeight", Height);
					else
						AppEnvironment.Layout.Option("WindowHeight").Value = Height;
					if (WindowState != FormWindowState.Minimized)
						Lib.Win.Document.DocumentEnvironment.FormRectangle = this.Bounds;
				}
				RefreshStatusBar();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			SaveFormState();
		}

		private void MainFormDialog_KeyDown(object sender, KeyEventArgs e)
		{
			if (keyLocker.Contains(e.KeyData))
			{
				return;
			}

			if (//чтобы не срабатывали обработанные в редакторе горячие клавиши
				docControl is not null &&
				docControl.Visible &&
				docControl.Enabled &&
				docControl.DocControlImageEditor.Visible &&
				docControl.DocControlImageEditor.Enabled &&
				docControl.DocControlImageEditor.ImageModelCurrent is not null &&
				docControl.DocControlImageEditor.ActionByKeys.ContainsKey(e.KeyData))
			{
				return;
			}

			keyLocker.Add(e.KeyData);
			try
			{
				switch (e.KeyData)
				{
					//case Keys.Subtract: //обрабатывается в редакторе
					//	AppEnvironment.CmdManager.Commands["ZoomOut"]?.ExecuteIfEnabled();
					//	break;

					//case Keys.Add: //обрабатывается в редакторе
					//	AppEnvironment.CmdManager.Commands["ZoomIn"]?.ExecuteIfEnabled();
					//	break;

					case Keys.Right | Keys.Control:
						AppEnvironment.CmdManager.Commands["VariantNext"]?.ExecuteIfEnabled();
						break;

					case Keys.Left | Keys.Control:
						AppEnvironment.CmdManager.Commands["VariantPrevious"]?.ExecuteIfEnabled();
						break;

					case Keys.F1:
						AppEnvironment.CmdManager.Commands["Help"]?.Execute();
						break;

					case Keys.F12:
						AppEnvironment.CmdManager.Commands["OpenFolder"]?.Execute();
						break;

					case Keys.Right | Keys.Alt:
						if (docGrid.IsDBDocs())
						{
							if (AppEnvironment.UserSettings.GroupOrder.Contains(FolderTree.FolderNodes.PathNodes.CatalogNodes.CatalogNode.PersonInitial))
							{
								var regex = new Regex(FolderTree.FolderNodes.PathNodes.CatalogNodes.CatalogNode.PersonInitial + @":(?<person>\d+)");
								Match m = regex.Match(folders.GetContext().Path);

								if (m.Success)
								{
									try
									{
										int curPersonID = Int32.Parse(m.Groups["person"].Value);
										int index = -1;

										using (DataTable personTable = AppEnvironment.DocData.GetDocPersonsLite(DocumentID, false))
										{
											int personCount = personTable.Rows.Count;

											for (int i = 0; i < personCount; i++)
											{
												DataRow row = personTable.Rows[i];
												var personID = (int)row[AppEnvironment.PersonData.IDField];
												if (personID == curPersonID)
												{
													index = i;
													break;
												}
											}

											if (index != -1)
											{
												index = (index + 1) % personCount;

												DataRow row = personTable.Rows[index];
												var personID = (int)row[AppEnvironment.PersonData.IDField];

												SelectDBDocAtPersonFolder(DocumentID, personID);
											}
											else
												ErrorMessage(
													AppEnvironment.StringResources.GetString(
														"MainForm.MainFormDialog.MainFormDialog_KeyDown.Message1") +
													System.Environment.NewLine +
													AppEnvironment.StringResources.GetString(
														"MainForm.MainFormDialog.MainFormDialog_KeyDown.Message2") +
													curPersonID,
													AppEnvironment.StringResources.GetString("Error"));

											personTable.Dispose();
										}
									}
									catch (Exception ex)
									{
										Lib.Win.Data.Env.WriteToLog(ex);
									}
								}
							}
						}
						break;

					case Keys.Z | Keys.Control:
						AppEnvironment.UndoredoStack.Undo(1);
						break;
#if (DEBUG)

					case Keys.F10:
						ShowMailingList();
						break;
#endif
					case Keys.F11:
						var style = docGrid.Style;
						if (style != null && style.IsShownInSettings())
						{
							style.Save();
							Settings.SettingsColumnsDialog dialog = new Settings.SettingsColumnsDialog(style, docGrid.OptionFolder, style);
							dialog.FormClosed += SettingsColumnsDialog_FormClosed;
							dialog.Show();
						}
						break;

					case Keys.Space:
						e.Handled = false;
						break;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, string.Format("KeyData {0}", e.KeyData));
			}
			finally
			{
				keyLocker.Remove(e.KeyData);
			}
		}

		private void MainFormDialog_KeyUp(object sender, KeyEventArgs e)
		{
			if (keyLocker.Contains(e.KeyData))
				return;
			keyLocker.Add(e.KeyData);
			try
			{
				if (bCheck == ButtonCheck.No || bCheck == ButtonCheck.MoveImg || bCheck == ButtonCheck.SelectAnn ||
					bCheck == ButtonCheck.ImageStamp)
				{
					switch (e.KeyData)
					{
						case Keys.Left:
							AppEnvironment.CmdManager.Commands["PageBack"]?.ExecuteIfEnabled();
							break;

						case Keys.Right:
							AppEnvironment.CmdManager.Commands["PageForward"]?.ExecuteIfEnabled();
							break;

						case Keys.Escape:
							AppEnvironment.CmdManager.Commands["View"]?.ExecuteIfEnabled();
							break;
					}
				}
				docControl.Invalidate();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, string.Format("KeyData {0}", e.KeyData));
			}
			finally
			{
				keyLocker.Remove(e.KeyData);
			}
		}

		#endregion

		#region MainMenu

		void menuSettingsLinkShow_Click(object sender, EventArgs e)
		{
			Settings.SettingsLinkShowDialog sd = new Settings.SettingsLinkShowDialog();
			sd.ShowDialog();
		}

		private void Update_MenuLinkOpenDoc()
		{
			menuLinkOpenDoc.MenuItems.Clear();

			foreach (KeyValuePair<int, Form> t in AppEnvironment.OpenDocs.Where(t => t.Key != DocumentID && !AppEnvironment.DocLinksData.HasExistsDocLink(t.Key, DocumentID)))
			{
				var docRepresentation = new DocDisplay(AppEnvironment.GetDataRowFromDocId(t.Key))
					.MakeRepresentation(DocDisplay.RepresentationType.ПолныйСкодомИописанием);

				var item = new MenuItem { Text = docRepresentation };
				item.Click += LinkOpenDoc_Click;
				menuLinkOpenDoc.MenuItems.Add(item);
			}

			menuLinkOpenDoc.Enabled = (menuLinkOpenDoc.MenuItems.Count > 0);
		}

		private void menuNewLink_Popup(object sender, EventArgs e)
		{
			if (docGrid.IsSingle && DocumentID > 0)
				Update_MenuLinkOpenDoc();
			else
			{
				menuLinkOpenDoc.MenuItems.Clear();
				menuLinkOpenDoc.Enabled = false;
			}
		}

		private void menuDoc_Popup(object sender, EventArgs e)
		{
			if (Disposing || IsDisposed)
				return;
			try
			{
				bool docSelected = IsSelectedSingle();

				menuSave.Visible = true;//docSelected && !docGrid.IsDBDocs();
				menuSavePart.Visible = docSelected;
				menuSeparator1.Visible = menuSave.Visible || menuSavePart.Visible;

				menuAddEForm.Visible = docSelected && docGrid.IsDBDocs();
				menuSeparator2.Visible = menuAddEForm.Visible;
				menuScanCurrentDoc.Visible = docSelected && docGrid.IsDBDocs();
				menuAddImageCurrentDoc.Visible = docSelected && docGrid.IsDBDocs();
				menuLinkEform.Visible = docSelected && docGrid.IsDBDocs();
				menuLinkEform.MenuItems.Clear();
				bool inWork = docGrid.IsInWork();

				menuAddToWork.Visible = docSelected && docGrid.IsDBDocs() && !inWork;
				menuWorkPlaces.Visible = docSelected && docGrid.IsDBDocs() && inWork;
				menuEndWork.Visible = docSelected && docGrid.IsDBDocs() && inWork;
				menuSeparator3.Visible = menuAddToWork.Visible || menuWorkPlaces.Visible || menuEndWork.Visible;

				menuFaxDescr.Visible = docSelected && docGrid.IsFaxesIn();
				menuSpam.Visible = docSelected && docGrid.IsFaxesIn();
				menuSeparator4.Visible = menuFaxDescr.Visible || menuSpam.Visible;

				menuDocPropertes.Visible = docSelected;
				menuSeparator5.Visible = menuDocPropertes.Visible;

				menuGotoPerson.Visible = docSelected && docGrid.IsDBDocs();
				menuNewWindow.Visible = docSelected;
				menuSeparator6.Visible = menuGotoPerson.Visible || menuNewWindow.Visible;

				menuDelete.Visible = docSelected && docGrid.IsDBDocs();
				menuDeleteFromFound.Visible = docSelected && docGrid.IsFound();
				menuDeletePart.Visible = docSelected && (docGrid.IsScaner() || docGrid.IsDBDocs());

				menuSeparator7.Visible = menuDelete.Visible || menuDeleteFromFound.Visible || menuDeletePart.Visible;
				menuSeparator8.Visible = menuItemSaveToDiskOfDocMenu.Visible || menuItemSendEmailOfDocMenu.Visible;

				if (docSelected && docGrid.CurrentCell != null)
				{
					if (docGrid.IsDBDocs())
					{
						// Заявка 27393
						// FIX ошибки nullReferenceException
						int docTypeID = -1;
						var obj = docGrid.GetCurValue(AppEnvironment.DocData.DocTypeIDField);
						if (obj is int)
							docTypeID = (int)obj;

						menuAddEForm.Enabled = !AppEnvironment.DocDataData.IsDataPresent(DocumentID) &&
											   AppEnvironment.DocTypeData.GetDocBoolField(
												   AppEnvironment.DocTypeData.FormPresentField, docTypeID);

						menuDelete.Enabled = AppEnvironment.EmpData.IsDocDeleter() ||
											 !AppEnvironment.DocImageData.DocHasImages(DocumentID, true);
						menuDeletePart.Enabled = IsDisplayedSingle() && (docControl.PageCount > 0) &&
												 AppEnvironment.EmpData.IsDocDeleter();
						DataRow dr;
						using (DataTable typesTable = AppEnvironment.DocTypeLinkData.GetLinkedTypes(docTypeID))
							for (int j = 0; j < typesTable.Rows.Count; j++)
							{
								dr = typesTable.Rows[j];
								Items.IDMenuItem it = new Items.IDMenuItem((int)dr[AppEnvironment.DocTypeLinkData.ChildTypeIDFeild]);
								it.Text = dr[AppEnvironment.DocTypeLinkData.NameField] +
									   ((DBNull.Value.Equals(typesTable.Rows[j][AppEnvironment.FieldData.NameField]) ? ""
											 : ("(" + AppEnvironment.StringResources.GetString("OnField") + " " +
											   dr[AppEnvironment.FieldData.NameField]) + ")"));
								it.Tag = typesTable.Rows[j];
								it.Click += linkEFormItem_Click;
								menuLinkEform.MenuItems.Add(it);
							}


						menuLinkEform.Enabled = (menuLinkEform.MenuItems.Count > 0);
					}

					if (docGrid.IsFaxesIn())
						menuSpam.Checked = docGrid.GetBoolValue(AppEnvironment.FaxInData.SpamField);

					if (docGrid.IsFaxesOut())
					{
						menuSave.Enabled = !AppEnvironment.FaxOutData.FaxHasDocImage(curFaxID); // no image id set
						menuSavePart.Enabled = (menuSave.Enabled && docControl.PageCount > 1);
					}

					if (docGrid.IsScaner())
						menuDeletePart.Enabled = IsDisplayedSingle() && (docControl.PageCount > 1);
				}

				if (menuGotoPerson.Visible)
				{
					// goto person
					menuGotoPerson.MenuItems.Clear();

					// есть ли в группировке лица?
					if (AppEnvironment.UserSettings.GroupOrder.Contains(FolderTree.FolderNodes.PathNodes.CatalogNodes.CatalogNode.PersonInitial))
					{
						using (DataTable personTable = AppEnvironment.DocData.GetDocPersonsLite(DocumentID, false))
						using (DataTableReader dr = personTable.CreateDataReader())
						{
							while (dr.Read())
							{
								var personID = (int)dr[AppEnvironment.PersonData.IDField];
								if (AppEnvironment.UserSettings.PersonID != personID || personTable.Rows.Count == 1)
								{
									var item = new Items.IDMenuItem(personID)
									{
										Text = dr[AppEnvironment.PersonData.NameField] as
														   string ??
														   AppEnvironment.StringResources.GetString(
														   "MainForm.MainFormDialog.menuDoc_Popup.Message1")
									};

									item.Click += toPerson_Click;
									menuGotoPerson.MenuItems.Add(item);
								}
							}
							dr.Close();
							dr.Dispose();
							personTable.Dispose();
						}
					}

					menuGotoPerson.Enabled = (menuGotoPerson.MenuItems.Count > 0);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void toPerson_Click(object sender, EventArgs e)
		{
			var item = sender as Items.IDMenuItem;
			if (item != null)
			{
				nextPersonID = item.ID;
				AppEnvironment.CmdManager.Commands["SelectPersonFolder"].Execute();
			}
		}

		#endregion

		#region Notify

		private void notifyIcon_MouseUp(object sender, MouseEventArgs e)
		{
			if (!Visible)
				notifyIcon.ContextMenu = notifyMenu;
		}

		private void mIClose_Click(object sender, EventArgs e)
		{
			ExitApp(true);
		}

		private void mIShowWindow_Click(object sender, EventArgs e)
		{
			GetFromTray();
		}

		public void GetFromTray()
		{
			if (Disposing || IsDisposed)
				return;
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker)(GetFromTray));
				return;
			}
			try
			{
				Console.WriteLine("{0}: GetFromTray", DateTime.Now.ToString("HH:mm:ss fff"));
				if (!Visible)
				{
					Show();
					ShowInTaskbar = true;
					if (WindowState == FormWindowState.Minimized)
						WindowState = lastGoodState;
					BringToFront();
					if (toTray)
					{
						LoadFolders();

						docControl.ShowWebPanel =
							AppEnvironment.Layout.LoadStringOption("ShowWebPanel", docControl.ShowWebPanel.ToString()).
								Equals(true.ToString());
						if (AppEnvironment.UserSettings.ShowNews)
						{
							changesDialog = new Dialogs.ChangesDialog();
							changesDialog.Show();
						}
						toTray = false;
					}
				}
				else
				{
					Show();
					ShowInTaskbar = true;
					WindowState = lastGoodState;
					int lwprid = 0;
					Kesco.Lib.Win.Document.Win32.User32.GetWindowThreadProcessId(Handle, ref lwprid);
					if (lwprid > 0)
					{
						Kesco.Lib.Win.Document.Win32.User32.AllowSetForegroundWindow(lwprid);
						Kesco.Lib.Win.Document.Win32.User32.SetForegroundWindow(Handle);
					}
					BringToFront();
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void notifyMenu_Popup(object sender, EventArgs e)
		{
			mIShowWindow.Enabled = !Visible;
		}

		#endregion
		#region Pages Panel
		private void menuShowPagesPanel_Click(object sender, EventArgs e)
		{
			menuShowPagesPanel.Checked = !menuShowPagesPanel.Checked;
			IOption opt = AppEnvironment.Layout.Option("ShowPagesPanel");
			opt.Value = menuShowPagesPanel.Checked.ToString();
		}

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
				menuShowPagesPanel.Checked = val;
			}
		}

		#endregion

		#region Recievers

		private bool receiver_Received(string rStr, int parameter)
		{
			if (Disposing || IsDisposed)
				return true;
			try
			{
				Console.WriteLine("{0}: Received : {1} with param: {2}", DateTime.Now.ToString("HH:mm:ss fff"), rStr, parameter);
				string[] receivedMessage = string.IsNullOrEmpty(rStr) ? null : rStr.Split('|');

				if (receivedMessage == null || receivedMessage.Length <= 1)
				{
					Lib.Win.Data.Env.WriteToLog(string.Format("Didn't deconstruct the message: {0} with parameter: {1}", rStr, parameter));
					return true;
				}

#if AdvancedLogging
				Lib.Log.Logger.Message("MainFormDialog receiver_Received  rStr = " + rStr);
#endif

				switch (receivedMessage[0])
				{
					case "11": // new message on document or folder
						BeginInvoke((MethodInvoker)(() => GotMessage(receivedMessage)));
						break;
					case "12": // new fax incoming
						BeginInvoke((MethodInvoker)(() => GotFax(receivedMessage[1])));
						break;
					case "14":
						break;
					default:
						Lib.Win.Data.Env.WriteExtExToLog("receiver error", string.Format("Didn't understand the message: {0} with parameter: {1}", rStr, parameter),
									   Assembly.GetExecutingAssembly().GetName(), MethodBase.GetCurrentMethod());
						return true;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(string.Format("Error on recieve the message: {0} with parameter: {1}", rStr, parameter));
			}

			return true;
		}

		private void gotMessageTimerProcessor(object sender, EventArgs e)
		{
			if (Disposing || IsDisposed)
				return;

#if AdvancedLogging
			Lib.Log.Logger.Message("MainFormDialog rgotMessageTimerProcessor");
#endif

			if (gotMessageTimer == null)
			{
				gotMessageTimer = new System.Timers.Timer { Interval = gotMessageTimeout };
				gotMessageTimer.AutoReset = false;
				gotMessageTimer.Elapsed += gotMessageTimerProcessor;
			}
			else
				gotMessageTimer.Stop();

			AppEnvironment.SaveActiveForm();

			int code = 0;
			lock (_gotUpdatedDocsCodeLock)
			{
				code = _gotUpdatedDocsCode;
				_gotUpdatedDocsCode = 0;
			}

			try
			{
				if (this.InvokeRequired)
					this.BeginInvoke((MethodInvoker)(delegate
					{
						MessageWork(code);
					}));
				else
					MessageWork(code);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
				AppEnvironment.RestoreActiveForm();
				AppEnvironment.ShowHiddenMessageWindows();
			}
		}

		private void MessageWork(int code)
		{
			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "MessageWork code=" + code);
#endif

				switch (code)
				{
					case 0:
						return;
					case 1:
#if AdvancedLogging
						using (Lib.Log.Logger.DurationMetter("AnalyzeCurrentCell()"))
#endif
						AnalyzeCurrentCell();

						BeginUpdateWorkContextAsync(false);
						break;
					case 2:
						if (folders.SelectedNode is FolderTree.FolderNodes.WorkNodes.WorkFolderNode)
#if AdvancedLogging
							using (Lib.Log.Logger.DurationMetter("RefreshDocs()"))
#endif
							RefreshDocsSafeThread();
						else
						{
							var fNode = folders.SelectedNode as FoundNode;
							if (fNode != null && fNode.XML != null &&
								(SearchOptionsHandler.HasOption(fNode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Document.ВРаботе)) ||
								 SearchOptionsHandler.HasOption(fNode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Message.Incoming.Incoming_Unread))))
#if AdvancedLogging
								using (Lib.Log.Logger.DurationMetter("RefreshDocs()"))
#endif
								RefreshDocsSafeThread();
							else
								BeginUpdateWorkContextAsync(true);
						}
						break;
					case 3:
						AppEnvironment.Refresh();
						break;
				}
			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "MessageWork code=" + code);
#endif
			}
		}

		public void GotMessage(string[] receivedString)
		{
			if (receivedString == null)
				return;

#if AdvancedLogging
			var m = string.Empty;

			if (receivedString.Length > 0)
			{
				foreach (var s in receivedString)
					m += s + "|";
			}

			Lib.Log.Logger.Message("MainFormDialog GotMessage receivedString= " + m);
#endif

			int empID;
			int folderID;
			int docID;

			if (gotMessageTimer == null)
			{
				gotMessageTimer = new System.Timers.Timer(gotMessageTimeout);
				gotMessageTimer.AutoReset = false;
				gotMessageTimer.Elapsed += gotMessageTimerProcessor;
			}
			gotMessageTimer.Stop();

			int code = _gotUpdatedDocsCode;
			//0 - ничего не делать
			//1 - обновить счётчики папок в работе
			//2 - перезагрузить текущий список документов
			//3 - перестроить всё дерево и обновить список документов
			try
			{
				switch (receivedString[0])
				{
					case "11":
						switch (receivedString.Length)
						{
							case 2:
								if (receivedString[0].Equals("11") && receivedString[1].Equals("0"))
									code = Math.Max(code, 2);
								else
									Lib.Win.Data.Env.WriteToLog(string.Join("|", receivedString));
								break;
							case 4:
								if (!int.TryParse(receivedString[1], out empID))
									return;
								if (!int.TryParse(receivedString[3], out docID))
									return;

								if (docID > 0)
								{
									GotMessage(new string[] { "11", receivedString[1], receivedString[2], receivedString[3], "r", "0" });

									if (AppEnvironment.UserSettings.NotifyMessage)
									{
										// создать окошко с сообщением
										Thread.CurrentThread.CurrentUICulture = AppEnvironment.CurCultureInfo;
										DataRow row = AppEnvironment.DocData.GetDocProperties(docID, AppEnvironment.CurCultureInfo.TwoLetterISOLanguageName);

										string empName = empID == AppEnvironment.CurEmp.ID ? string.Empty : string.Format("({0})", AppEnvironment.EmpData.GetEmployee(empID, false));

										var docRepresentation = new DocDisplay(row)
											.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);

										Lib.Win.MessageForm mf = new Lib.Win.MessageForm(
											AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.GotMessage.Message1") +
											System.Environment.NewLine +
											docRepresentation +
											System.Environment.NewLine +
											System.Environment.NewLine +
											AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.GotMessage.Message2"),
											AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.GotMessage.Title1") +
											empName,
											MessageBoxButtons.YesNo, docID, empID);

										mf.DialogEvent += MessageForm_DialogEvent;

										if (AppEnvironment.AddMessageWindow(mf))
											mf.Hide();
									}
								}

								break;
							default:
								if (!int.TryParse(receivedString[1], out empID))
									return;
								if (!int.TryParse(receivedString[2], out folderID))
									return;
								if (!int.TryParse(receivedString[3], out docID))
									return;

								var fNode = folders.SelectedNode as FoundNode;
								var wNode = folders.SelectedNode as FolderTree.FolderNodes.WorkNodes.WorkFolderNode;
								int rowIndex;

								switch (receivedString[4])
								{
									case "r": //прочитали документ
										int isRead;
										if (!int.TryParse(receivedString[5], out isRead))
											return;

										bool isread = Convert.ToBoolean(isRead);
										bool needToSet = false;
										rowIndex = docGrid.GetIndexConditional(AppEnvironment.DocData.IDField, docID);

										if (fNode != null && fNode.Emp.ID == empID)
										{
											if (!string.IsNullOrEmpty(fNode.XML) &&
												((!isread && SearchOptionsHandler.HasOption(fNode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Message.Incoming.Incoming_Read))) ||
												 (isread && SearchOptionsHandler.HasOption(fNode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Message.Incoming.Incoming_Unread))))
												)
											{ // мы в найденных, документ не соответствует критериям поиска, надо его удалить из списка
												if (rowIndex > -1)
												{
													docGrid.DeleteRow(rowIndex);
												}
											}
											else if (!string.IsNullOrEmpty(fNode.XML) && !isread && SearchOptionsHandler.HasOption(fNode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Message.Incoming.Incoming_Unread)))
											{// мы в найденных, документ соответствует критериям поиска, надо его добавить в список или обновить
												if (rowIndex == -1)
													code = Math.Max(code, 2);
												else
													needToSet = true;
											}
											else if (rowIndex > -1)
												needToSet = true;
										}
										else if (docGrid.IsDBDocs() && rowIndex > -1 && curEmpID == empID)
											needToSet = true;

										if (needToSet)
										{// мы просматриваем документы, документ есть в списке, его читал текущий пользователь
											docGrid.SetValue(rowIndex, AppEnvironment.WorkDocData.ReadField, isread);
											if (docGrid.Columns.Contains(AppEnvironment.DocData.MessageField))
												code = Math.Max(code, 1);
											if (docID == DocumentID && infoGrid.DocID != 0)
												RefreshInfo(true);

											code = Math.Max(code, 1);
										}

										foreach (KeyValuePair<int, Form> t in AppEnvironment.OpenDocs.Where(t => docID == t.Key).ToList())
											(t.Value as SubFormDialog).RefreshMessage();
										break;
									case "-d": //удалили документ из работы
										if ((fNode != null && fNode.Emp.ID == empID && !string.IsNullOrEmpty(fNode.XML) &&
											 SearchOptionsHandler.HasOption(fNode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Document.ВРаботе))) ||
											(wNode != null && wNode.Emp.ID == empID && wNode.ID == folderID))
										{
											if (docID < 0)
												docID = 0 - docID;
											rowIndex = docGrid.GetIndexConditional(AppEnvironment.DocData.IDField, docID);
											if (rowIndex > -1)
											{
												bool res = docGrid.IsSingle && docGrid.SelectedRows[0].Index == rowIndex;
												docGrid.DeleteRow(rowIndex);
												if (res)
													docGrid.SelectRow(rowIndex);
											}
										}
										code = Math.Max(code, 1);
										ThreadPool.QueueUserWorkItem(new WaitCallback((object x) =>
										{
											object[] objs = x as object[];
											if (objs != null && objs.Length > 2)
											{
												int fID = (int)objs[0];
												int len = (int)objs[1];
												int eID = (int)objs[2];
												bool read = (bool)objs[3];
												if (!read || !AppEnvironment.UpdateWorkFolderData(fID, eID, -1, -1))
													AppEnvironment.ReloadReadData();
											}
										}), new object[] { folderID, receivedString[4].Length - 1, empID, receivedString.Length < 6 || !string.IsNullOrEmpty(receivedString[5]) && receivedString[5] == "r" && !string.IsNullOrEmpty(receivedString[6]) && "0".Equals(receivedString[6]) });

										break;
									case "d": //изменили или добавили документ в работе
									case "+d":
										if (wNode != null && wNode.Emp.ID == empID && wNode.ID == folderID)
											code = Math.Max(code, 2);
										else if (fNode != null && fNode.Emp.ID == empID && !string.IsNullOrEmpty(fNode.XML) && SearchOptionsHandler.HasOption(fNode.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Document.ВРаботе)))
											code = Math.Max(code, 2);
										else
											code = Math.Max(code, 1);

										ThreadPool.QueueUserWorkItem(new WaitCallback((object x) =>
									      {
										      object[] objs = x as object[];
										      if (objs != null && objs.Length > 2)
										      {
											      int fID = (int)objs[0];
											      int len = (int)objs[1];
											      int eID = (int)objs[2];
											      bool read = (bool)objs[3];
											      lock (this)
											      {
												      if (!read || !AppEnvironment.UpdateWorkFolderData(fID, eID, 1, len))
													      AppEnvironment.ReloadReadData();
											      }
										      }
									      }), new object[] { folderID, receivedString[4].Length - 1, empID, receivedString.Length > 6 && !string.IsNullOrEmpty(receivedString[5]) && receivedString[5] == "r" && !string.IsNullOrEmpty(receivedString[6]) && "0".Equals(receivedString[6]) });

										break;
									case "-f": //удалили папку в работе
										if (folderID < 0)
											folderID = 0 - folderID;
										if (folders.WorkFolderNode.ContainsByID(folderID, empID))
											folders.WorkFolderNode.RemoveByID(folderID, empID);
										break;
									case "f": //переименовали или добавили папку в работе
									case "+f":
										code = Math.Max(code, (folders.WorkFolderNode.ContainsByID(folderID, empID)
											|| folders.WorkFolderNode.AddExistingFolder(folderID, empID) != null) ? 1 : 3);
										// Если может найти или сам добавить папку, то только обновим счётчики
										break;
								}
								break;
						}
						break;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, string.Join("|", receivedString));
			}
			lock (_gotUpdatedDocsCodeLock)
			{
				_gotUpdatedDocsCode = Math.Max(code, _gotUpdatedDocsCode);
			}

			gotMessageTimer.Start();

#if AdvancedLogging
			Lib.Log.Logger.Message("MainFormDialog GotMessage leave receivedString= " + m);
#endif
		}

		private void GotDocumentChangeSafeThread(object o, MessageReceivedEventArgs<string> e)
		{
			if (InvokeRequired)
			{
				Invoke(() => GotDocumentChangeSafeThread(o, e));
				return;
			}

			string receivedString = e.Message;

			AppEnvironment.SaveActiveForm();

			int docID = 0;
			bool eform = false;
			bool document = false;
			bool trans = false;
			bool links = false;
			bool document1С = false;
			bool sign = false;

			try
			{
				Match m = Regex.Match(receivedString, @"^(?<ID>\d+)(?<codes>[deltps]{0,6})$", RegexOptions.IgnoreCase);
				
				if (m.Success)
				{
					docID = int.Parse(m.Groups["ID"].Value);
					if (m.Groups["codes"].Value.Length > 0)
					{
						string codes = m.Groups["codes"].Value.ToLower();
						document = codes.Contains("d");
						eform = codes.Contains("e");
						trans = codes.Contains("t");
						links = codes.Contains("l");
						document1С = codes.Contains("p");
						sign = codes.Contains("s");
					}
				}

				if (docID <= 0 || eform && AppEnvironment.UnSubscribeData.CheckIt(docControl.Subscribe))
				{
					return;
				}

				if (document || eform || document1С)
				{
					var docInitParams = new DocumentInitParameters(DocumentSource.DataBase, "")
					{
						DocumentID = docID,
					};

					var doc = new DocumentModel(docInitParams);
					var di = new DocumentIdentifier(doc);

					if (documentModelsCache.GetItemByKey(di, out DocumentModel dm))//если есть в кэше
					{
						if (dm is not null && dm == documentModelCurrent)//текущий документ
						{
							var id = docControl.DmiImageID;
							var cp = docControl.DmiCapturedPage;

							dm.Tune();//в кеше документ-моделей обновляем компоненты документа с данным docID

							//выделяем тот же item с той же страницей
							if (
								id > 0 && 
								dm.ItemsForView.FirstOrDefault(x => x.ID == id) is DocumentModelItem dmisNew)
							{
								dmisNew.IsSelected = true;

								if (dmisNew.PagesAmount > cp)
								{
									dmisNew.CapturedPage = cp;
								}
							}

							if (document)
							{
								if (!(documentIDfromMessage == docID || documentIDfromMessage == -docID))
								{
									RefreshDocs(0);

									if (docID == DocumentID)
									{
										docControl.RefreshDoc();
									}

									docControl.CannotPromptToSave = true;
									documentIDfromMessage = docID;
									ReloadCurrentDoc();
									docControl.CannotPromptToSave = false;
								}
								else
								{
									if (documentIDfromMessage == docID)
									{
										documentIDfromMessage = -docID;
									}
								}

								return;
							}

							if (docID != DocumentID)
							{
								return;
							}

							if (documentIDfromMessage == -DocumentID)
							{
								return;
							}

							int timgID = docControl.DmiImageID;

							if (showDocsAndMessages == 2)
							{
								return;
							}

							bool startTimer = false;

							if (eform)
							{
								if (eformID == docID || eformID == -docID)
								{
									eformID = -docID;
								}
								else
								{
									docControl.RefreshDoc();
									docControl.ChangeImageIC();
									eformID = docID;
									startTimer = true;
								}
							}

							if (trans)
							{
								if (transID == docID || transID == -docID)
								{
									transID = -docID;
								}
								else
								{
									docControl.ReloadTran(false);
									transID = docID;
									startTimer = true;
								}
							}

							if (document1С)
							{
								if (document1СID == docID || document1СID == -docID)
								{
									document1СID = -docID;
								}
								else
								{
									CheckSpent(DocumentID);
									docControl.ChangeImageIC();
									document1СID = docID;
									startTimer = true;
								}
							}

							if (links)
							{
								if (linksID == docID || linksID == -docID)
								{
									linksID = -docID;
								}
								else
								{
									if (docControl.ShowWebPanel || timgID == 0)
									{
										if (timgID == 0 && docControl.DmiImageID != 0)
										{
											docControl.SetImageID(timgID);
										}

										docControl.RefreshEForm();
									}

									// достаем связи
									RefreshLinks();
									linksID = docID;
									startTimer = true;
								}
							}

							if (startTimer)
							{
								ReloadCurrentDoc();
							}
						}
						else if (dm.FormCount <= 1)//нет других форм, в которых он открыт
						{
							docControl.DocControlImageEditor.RemoveImageModelFromCache(new ImageIdentifier(dm));
							dm.SubstructForm();
							documentModelsCache.RemoveKey(di, null);//если открыт в какой-то форме, то там и обновится. если не открыт, то обновится только, если он понадобится
						}
					}
				}

				if (sign)
				{
					docControl.RefreshSigns();
					this.documentModelCurrent.SetSendRight(DocumentEnvironment.DocData.GetSendRightForDBDocument(docID));
					docGrid.SendRightsHolder.ResetDBDocSendRight(docID);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, "message: " + receivedString + " wasn't processed too well on MainForm");
			}
			finally
			{
				AppEnvironment.RestoreActiveForm();
				while (_ignoreDocChanges.Contains(receivedString))
					_ignoreDocChanges.Remove(receivedString);
			}
		}

		private void StartDocChangeReceiver(int docID)
		{
			if (string.IsNullOrEmpty(AppEnvironment.ConnectionStringDocument) || string.IsNullOrEmpty(AppEnvironment.SubscribeTable))
				return;
			try
			{
				Console.WriteLine("{0}: new Receive {1}", DateTime.Now.ToString("HH:mm:ss fff"), docID);
				docChangedReceiver = new Receive(AppEnvironment.ConnectionStringDocument, AppEnvironment.SubscribeTable, 14, docID, 3);
				Console.WriteLine("{0}: ReservePort start {1}", DateTime.Now.ToString("HH:mm:ss fff"), docID);
				docChangedReceiver.ReservePort();
				Console.WriteLine("{0}: ReservePort end {1}", DateTime.Now.ToString("HH:mm:ss fff"), docID);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, "Не удалось установить подписку на изменения");
			}
		}

		private void StopDocChangeReceiver()
		{
			try
			{
				if (docChangedReceiver != null)
				{
					docChangedReceiver.Exit();
					docChangedReceiver.Received -= receiver_Received;
					docChangedReceiver.Dispose();
					docChangedReceiver = null;
				}
				_ignoreDocChanges.Clear();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, "Не удалось отменить подписку на изменения");
			}
		}

		/// <summary>
		/// Обновить или создать DocChangeReceiver
		/// </summary>
		private void UpdateOrCreateDocChangeReceiver(int docId)
		{
			if (docChangedReceiver == null)
			{
				Console.WriteLine("{0}: Create new receiver start {1}", DateTime.Now.ToString("HH:mm:ss fff"), docId);
				StartDocChangeReceiver(docId);
				Console.WriteLine("{0}: Create new receiver end {1}", DateTime.Now.ToString("HH:mm:ss fff"), docId);
			}
			else
			{
				Console.WriteLine("{0}: Update receiver start {1}", DateTime.Now.ToString("HH:mm:ss fff"), docId);
				var success = docChangedReceiver.Update(docId);
				Console.WriteLine("{0}: Update receiver end {1}", DateTime.Now.ToString("HH:mm:ss fff"), docId);

				// Что-то пошло не так, пересоздаю Receiver
				if (!success)
				{
					Console.WriteLine("{0}: !!!RECreate new receiver start {1}", DateTime.Now.ToString("HH:mm:ss fff"), docId);
					StartDocChangeReceiver(docId);
					Console.WriteLine("{0}: !!!RECreate new receiver end {1}", DateTime.Now.ToString("HH:mm:ss fff"), docId);
				}
			}
		}

		private void GotFax(string receivedString)
		{
			if (receivedString == null)
				return;

#if AdvancedLogging
			Lib.Log.Logger.Message("MainFormDialog GotFax ");
#endif

			if (_gotFax == null)
				_gotFax = new SynchronizedCollection<string>();
			_gotFax.Add(receivedString);
			ProcessFaxString();

#if AdvancedLogging
			Lib.Log.Logger.Message("MainFormDialog GotFax leave ");
#endif
		}

		private void gotFaxTimer_Tick(object sender, EventArgs e)
		{
			ProcessFaxString();
		}

		private void ProcessFaxString()
		{
			if (gotFaxTimer != null)
				gotFaxTimer.Stop();

			if (gotFaxProcessor == null)
			{
				gotFaxProcessor = new BackgroundWorker();
				gotFaxProcessor.DoWork += ProcessFaxes;
				gotFaxProcessor.RunWorkerCompleted += ProcessFaxesCompleted;
			}

			if (gotFaxProcessor.IsBusy)
			{
				if (gotFaxTimer == null)
				{
					gotFaxTimer = new System.Timers.Timer();
					gotFaxTimer.Elapsed += gotFaxTimer_Tick;
				}
				gotFaxTimer.Interval = gotFaxTimeout;
				gotFaxTimer.Start();
			}
			else
				gotFaxProcessor.RunWorkerAsync(folders.SelectedNode as FolderTree.FolderNodes.FaxNodes.FaxNode);
		}

		private void ProcessFaxes(object sender, DoWorkEventArgs e)
		{
			try
			{
				var node = e.Argument as FolderTree.FolderNodes.FaxNodes.FaxNode;
				if (node == null)
				{
					_gotFax.Clear();
					return;
				}

				bool needRefresh = false;
				while (_gotFax.Count > 0)
				{
					string faxStr = _gotFax[0];
					int id = 0;
					Match m = Regex.Match(faxStr, @"^(?<node>\d*)?(\|(?<fax>\d*))?(\|(?<code>\d*))?$");
					if (m.Success)
						id = int.Parse(m.Groups["node"].Value);

					Console.WriteLine("{0}: fax received: {1} full string: {2}", DateTime.Now.ToString("HH:mm:ss fff"), id, _gotFax[0]);
					if (id > 0)
					{
						if (node.ID == id)
							needRefresh = true;
					}
					while (_gotFax.Contains(faxStr))
						_gotFax.Remove(faxStr);
				}
				if (needRefresh)
					_gotFax.Clear();

				e.Result = needRefresh;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex, string.Format("Error while processing {0} fax message.", _gotFax[0]));
			}
		}

		private void ProcessFaxesCompleted(object sender, RunWorkerCompletedEventArgs e)
		{
			try
			{
				if (e.Result is bool && (bool)e.Result)
					if (InvokeRequired)
						BeginInvoke((MethodInvoker)(RefreshDocsSafeThread));
					else
						RefreshDocsSafeThread();
				else
					try
					{
						if (InvokeRequired)
							BeginInvoke((MethodInvoker)(folders.UpdateFaxStatus));
						else
							folders.UpdateFaxStatus();
					}
					catch (Exception ex)
					{
						Lib.Win.Data.Env.WriteToLog(ex);
					}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void docControl_NeedToRefresh(object source, EventArgs e)
		{
			if (InvokeRequired)
				BeginInvoke((MethodInvoker)(AppEnvironment.RefreshDocs));
			else
				AppEnvironment.RefreshDocs();
		}

		#endregion

		#region Select

		private void SelectWorkDoc(int docID, int wfID, Employee emp)
		{
			if (wfID != -1)
			{
				bool athome = false;
				if (folders.WorkFolderNode != null)
				{
					athome = folders.SelectWorkFolder(wfID, emp, docID);
				}

				if (docID == DocumentID)
					AppEnvironment.RefreshDocs();
				else
				{
					if (athome || !(bool)typeof(Control).GetProperty("IsLayoutSuspended", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(docGrid, null) && !docGrid.SelectConditional(AppEnvironment.DocData.IDField, docID, false))
					{
						RefreshDocs(docID);
					}
				}
			}
			else
				ErrorMessage(AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.SelectWorkDoc.Message1") + docID, AppEnvironment.StringResources.GetString("Error"));
		}

		private void SelectDBDoc(int docID, string path = FolderTree.FolderNodes.PathNodes.CatalogNodes.CatalogNode.CatalogPathInitial)
		{
			SelectDBDoc(docID, path, false);
		}

		private bool RealSelectDBDoc(int docID, string path, bool soft)
		{
			Console.WriteLine("{0}: Getting doc path", DateTime.Now.ToString("HH:mm:ss fff"));
			path = AppEnvironment.DocData.GetDocPath(docID, path);
			if (path != null)
			{
				Console.WriteLine("{0}: Selecting folder", DateTime.Now.ToString("HH:mm:ss fff"));
				folders.SelectCatalogNode(path, docID);
				Console.WriteLine("{0}: Selecting document", DateTime.Now.ToString("HH:mm:ss fff"));
				return true;
			}
			return false;
		}

		private bool SelectDBDoc(int docID, string path, bool soft)
		{
			if (folders.CatalogNode != null && docID > 0)
				try
				{
					if (AppEnvironment.UserSettings.PersonID > 0)
					{
						if (AppEnvironment.DocData.CheckDocAndCurrentPerson(docID, AppEnvironment.UserSettings.PersonID))
							return RealSelectDBDoc(docID, path, soft);
						int testPersonID = AppEnvironment.DocData.GetCurrentPersonFromDoc(docID);
						if (testPersonID > 0)
						{
							var dialog = new Lib.Win.MessageForm(
									AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.SelectDBDoc.Message1") +
									"\n" + AppEnvironment.PersonData.GetPerson(testPersonID) + "\n\n" +
									AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.SelectDBDoc.Message2"),
									AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.SelectDBDoc.Title1"),
									MessageBoxButtons.YesNo, docID);
							dialog.Tag = testPersonID;
							this.path = path;
							dialog.DialogEvent += PerMessageForm_DialogEvent;
							dialog.Show();
							return true;
						}
						using (DataTable personDT = AppEnvironment.PersonData.GetCurrentPersons())
						{
							for (int j = 0; personDT.Rows.Count > j; j++)
							{
								if (personDT.Rows[j].IsNull(AppEnvironment.PersonData.IDField))
								{
									var dialog = new Lib.Win.MessageForm(
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.SelectDBDoc.Message3") + "\n" +
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.SelectDBDoc.Message4"),
										AppEnvironment.StringResources.GetString("MainForm.MainFormDialog.SelectDBDoc.Title1"),
										MessageBoxButtons.YesNo, docID);
									dialog.Tag = 0;
									this.path = path;
									dialog.DialogEvent += PerMessageForm_DialogEvent;
									dialog.Show();
									return true;
								}
							}
						}
					}
					else
					{
						return RealSelectDBDoc(docID, path, soft);
					}
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
				}
			return false;
		}

		private void SelectWorkOrDBDoc(int docID, int empID = 0)
		{
			if (docID <= 0)
				return;
			try
			{
				object workFOlderID;
				Employee emp = AppEnvironment.CurEmp;
				if (empID > 0)
				{
					workFOlderID = AppEnvironment.WorkDocData.DocPresentInWorkFolders(docID, empID);
					emp = new Employee(empID, AppEnvironment.EmpData);
				}
				else
					workFOlderID = AppEnvironment.WorkDocData.DocPresentInWorkFolders(docID, emp.ID);

				if (workFOlderID != null)
				{
					if (folders.WorkFolderNode != null)
					{
						if (DBNull.Value.Equals(workFOlderID))
							SelectWorkDoc(docID, 0, emp);
						else
							SelectWorkDoc(docID, (int)workFOlderID, emp);
					}
				}
				else
					SelectDBDoc(docID);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private DocumentsCollection GetCurrentDocumentCollection()
		{
			DocumentsCollection dsc = null;

			try
			{
				if (docGrid.IsDBDocs())
				{
					var sendRights = docGrid.SendRightsHolder.GetDBDocsSendRights();
					dsc = new DocumentsCollection(sendRights, documentModelsCache);
				}
				else if (docGrid.IsFaxes())
				{
					docGrid.SendRightsHolder.ResetFilesSendRights(false);
					var sr = docGrid.SendRightsHolder.FilesSendRight;
					dsc = docGrid.MakeFileDocumentsCollection(AppEnvironment.FaxData.FileNameField, DocumentSource.FaxFolder, sr);
				}
				else if (docGrid.IsScaner())
				{
					docGrid.SendRightsHolder.ResetFilesSendRights(false);
					var sr = docGrid.SendRightsHolder.FilesSendRight;
					dsc = docGrid.MakeFileDocumentsCollection(AppEnvironment.ScanReader.FullNameField, DocumentSource.ScanFolder, sr);
				}
				else if (docGrid.IsDiskImages())
				{
					docGrid.SendRightsHolder.ResetFilesSendRights(true);
					var sr = docGrid.SendRightsHolder.FilesSendRight;
					dsc = docGrid.MakeFileDocumentsCollection(AppEnvironment.ImageReader.FullNameField, DocumentSource.ImageFolder, sr);
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}

			return dsc;
		}
		#endregion

		#region Out
		private void SendDocumentsOut(SendType sendType)
		{
			try
			{
				DocumentsCollection dsc = GetCurrentDocumentCollection();
				SendDocumentsFromArchiveDialog sendDocumentsOutDialog = null;

				if (!(dsc is null) && dsc.Any())
				{
					sendDocumentsOutDialog = new SendDocumentsFromArchiveDialog(sendType, dsc);
				}

				if (!(sendDocumentsOutDialog is null))
				{
					sendDocumentsOutDialog.NotifyOfImagesToSendSaveParameters += SaveParametersOfImagesToSend;
					sendDocumentsOutDialog.AskToOpenDocumentInSubForm += OpenDocumentInSubForm;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SaveParametersOfImagesToSend(object _, NotifyOfImagesToSendSaveParametersEventArgs e)
		{
			new ImageToSendSaveParametersDialog(e, curEmpID);
		}

		private void OpenDocumentInSubForm(object _, SelectDocumentEventArgs e)
		{
			if (e.DocID > 0)
			{
				var docRepresentation = new DocDisplay(AppEnvironment.GetDataRowFromDocId(e.DocID))
					.MakeRepresentation(DocDisplay.RepresentationType.ПолныйСкодомИописанием);

				var docInitParams = new DocumentInitParameters(DocumentSource.DataBase, docRepresentation)
				{
					SendRight = e.SendRight,
					DocumentID = e.DocID
				};

				var documentModel = new DocumentModel(docInitParams);
				var item = new DocumentModelItem(documentModel, e.ImageID, VariantType.Image);
				documentModel.AddItem(item);

				var newsfd = new SubFormDialog(documentModel, curContext);
				newsfd.Show();
				newsfd.BringToFront();
				newsfd.Activate();
			}
		}
		#endregion

		#region Scan
		private void ScanDoc()
		{
			AppEnvironment.CmdManager.Commands["GotoScaner"].Execute();
			if (documentSelectedTimer != null)
				documentSelectedTimer.Stop();
		}

		private void ScanNewDocumentHandler(object arg)
		{
			if (documentSelectedTimer != null)
				documentSelectedTimer.Stop();
			string fileNameTemp = arg.ToString();
			if (string.IsNullOrEmpty(fileNameTemp) || !File.Exists(fileNameTemp))
				return;
			Lib.Win.Document.DocumentEnvironment.AddTmpFile("", fileNameTemp, false);
			curDocString = AppEnvironment.StringResources.GetString("ScanedDoc");
		}

		#endregion

		#region StatusBar

		private void RefreshStatusBar()
		{
			// 0 - doc info
			if (statusBar.Width <= 0)
				return;
			try
			{
				StatusBarPanel panel = statusBarPanelDoc;
				int newWidth = statusBar.Width - statusBarPanelCount.Width - statusBarPanelArchive.Width -
							   statusBarPanelSecure.Width - statusBarPanelDSP.Width - statusBarPanelPage.Width -
							   statusBarPanelDate.Width - 20;

				if (newWidth > panel.MinWidth)
					panel.Width = newWidth;
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public void StatusBar_UpdateDocCount()
		{
			if (statusBar.Width <= 0)
				return;
			if (statusBar.Panels.Count < 2)
				return;

			// 1 - doc count
			try
			{
				StatusBarPanel panel = statusBarPanelCount;
				int count = docGrid.Rows.Count;
				int selectedCount = docGrid.SelectedRows.Count;

				panel.Text = count > 0 ? (selectedCount > 0 ? selectedCount.ToString() + "/" : string.Empty) + count.ToString() : string.Empty;
				panel.ToolTipText = AppEnvironment.StringResources.GetString("AllDocs") + count.ToString() + (selectedCount > 0 ? AppEnvironment.StringResources.GetString("SelectedDocs") + selectedCount.ToString() : "");
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void StatusBar_UpdatePage()
		{
			if (InvokeRequired)
			{
				Invoke(StatusBar_UpdatePage);
				return;
			}

			if (statusBar.Width <= 0)
				return;
			if (statusBar.Panels.Count < 3)
				return;

			// 2 - page
			try
			{
				var pageName = AppEnvironment.StringResources.GetString("Page");
				var pagesName = AppEnvironment.StringResources.GetString("Pages");
				var fromName = AppEnvironment.StringResources.GetString("From");

				statusBarPanelPage.Text = 
					docControl.ImageDisplayed && (!docControl.IsDBDocument || docControl.IsDBImage) && docControl.Page > 0 ? 
					$"{pageName}{docControl.Page}{fromName}{docControl.PageCount}" :
					string.Empty;

				statusBarPanelPage.ToolTipText = 
					string.IsNullOrEmpty(statusBarPanelPage.Text) || docControl.PageCount <= 0 || docControl.Page <= 0 ? 
					string.Empty : 
					string.Format(pagesName, docControl.Page,docControl.PageCount);

				statusBarPanelDSP.Text = !docControl.IsSignInternal ? "" : "ДСП";
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void StatusBar_UpdateDoc(bool isReadOnly = false)
		{
			if (statusBar.Width <= 0)
				return;
			if (statusBar.Panels.Count == 0)
				return;

			try
			{
				statusBarPanelDoc.Text = curDocString;
				if (string.IsNullOrEmpty(curDocString))
					Text = AppEnvironment.CompanyName;
				else
					Text = curDocString + (isReadOnly ? " (" + AppEnvironment.StringResources.GetString("ReadOnly").Trim().ToLower() + ")" : "");
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void StatusBarTimerProcessor(object sender, EventArgs e)
		{
			if (DateTime.Today.AddMinutes(1).Day != DateTime.Today.Day)
			{
				statusBarTimer.Interval = 500;
				return;
			}

			statusBarTimer.Interval = 86395000;
			if (statusBar != null)
				statusBar.Panels[3].Text = DateTime.Now.ToString("dd.MM.yyyy");
		}

		#endregion

		#region ToolBar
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

		private void toolBar_ButtonClick(object sender, ToolBarButtonClickEventArgs e)
		{
			ToolBarButton button = e.Button;
			var tag = (string)button.Tag;
			bool pushed = button.Pushed;

			IOption opt = AppEnvironment.Layout.Option(tag);

			switch (tag)
			{
				case "ShowPagesPanel":                                  // включение/выключение панели страниц
					if (opt != null)
						opt.Value = pushed.ToString();
					break;
			}
		}

		private void toolBar_ButtonDropDown(object sender, ToolBarButtonClickEventArgs e)
		{
			ToolBarButton button = e.Button;
			var tag = (string)button.Tag;
			bool pushed = button.Pushed;

			switch (tag)
			{
				case "Links":
					if (AppEnvironment.CmdManager.Commands.Contains("Links"))
						AppEnvironment.CmdManager.Commands["Links"].ExecuteIfEnabled();
					break;
				case "Undo":
					var pulb = new Kesco.Lib.Win.Document.Controls.PopUpListBox(RectangleToScreen(e.Button.Rectangle), "Отмена");
					int count = AppEnvironment.UndoredoStack.UndoItems.Count;
					var text = new Kesco.Lib.Win.Document.Controls.ToolTopItem[count];
					for (int i = 0; i < count; ++i)
					{
						UndoRedoElement element = AppEnvironment.UndoredoStack.UndoItems[i];
						text[count - 1 - i] = new Kesco.Lib.Win.Document.Controls.ToolTopItem(element.UndoString, element.UndoLongString);
					}
					pulb.DialogEvent += pulb_DialogEvent;
					pulb.Items.AddRange(text);
					pulb.Show();
					break;
				case "Redo":
					var redoPULB = new Kesco.Lib.Win.Document.Controls.PopUpListBox(RectangleToScreen(e.Button.Rectangle), "Возврат");
					count = AppEnvironment.UndoredoStack.RedoItems.Count;
					text = new Kesco.Lib.Win.Document.Controls.ToolTopItem[count];
					for (int i = 0; i < count; ++i)
					{
						UndoRedoElement element = AppEnvironment.UndoredoStack.RedoItems[i];
						text[count - 1 - i] = new Kesco.Lib.Win.Document.Controls.ToolTopItem(element.RedoString, element.RedoLongString);
					}
					redoPULB.DialogEvent += redoPULB_DialogEvent;
					redoPULB.Items.AddRange(text);
					redoPULB.Show();
					break;
			}
		}

		private void showPagesPanelButton_Click(object sender, EventArgs e)
		{
			try
			{
				var button = sender as ToolStripButton;
				if (button == null)
					return;
				IOption opt = AppEnvironment.Layout.Option((string)button.Tag);
				if (opt != null)
					opt.Value = button.Checked.ToString();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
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

				undoButton.Visible = !hasUndosRedos;
				redoButton.Visible = !hasUndosRedos;
				docControl.DocControlImageEditor.ButtonUndo.Visible = hasUndosRedos;
				docControl.DocControlImageEditor.ButtonRedo.Visible = hasUndosRedos;

				var showViewPanels = docControl.DocControlImageEditor.ImageModelCurrent is not null;
				var canShowTiffAnnotationBar = Convert.ToBoolean(AppEnvironment.Layout.LoadStringOption("ShowNoteBar", $"{tiffAnnotationBar.Visible}"));
				var isTiff = showViewPanels && docControl.DocControlImageEditor.ImageModelCurrent.ImageFileFormatChosen == ImageFileFormat.Tiff;

				docControl.DocControlImageEditor.FlowLayoutPanelViewTools.Visible = showViewPanels;
				tiffAnnotationBar.Visible = showViewPanels && canShowTiffAnnotationBar && isTiff;

				mIShowNoteBar.Enabled = isTiff;
				mISetFrameTiffAnnotation.Enabled = isTiff;
				mISetMarkerTiffAnnotation.Enabled = isTiff;
				mISetSimpleTextTiffAnnotation.Enabled = isTiff;
				mISetTextWithBackgroundTiffAnnotation.Enabled = isTiff;
				mIHideAllTiffAnnotations.Enabled = isTiff;
				mIShowAllTiffAnnotations.Enabled = isTiff;
				mIShowCurrentUserTiffAnnotationsOnly.Enabled = isTiff;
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
				undoButton.Visible = false;
				redoButton.Visible = false;
				docControl.DocControlImageEditor.ButtonUndo.Visible = true;
				docControl.DocControlImageEditor.ButtonRedo.Visible = true;
			});
		}

		private void ReleaseStumpButtons(object _ = null, SetStampEventArgs __ = null)
		{
			this.SafeThreadInvoke(() =>
			{
				buttonSetDSP.Checked = false;
				buttonSetStamp.Checked = false;
			});
		}

		private void SaveShowThumbnailsOption(object o, EventArgs e)
		{
			IOption opt = AppEnvironment.Layout.Option("ShowPagesPanel");
			opt.Value = docControl.DocControlImageEditor.IsButtonShowThumbnailsOn.ToString();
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
		#endregion

		#region Clicks
		private void MenuShowNoteBar_Click(object sender, EventArgs e)
		{
			mIShowNoteBar.Checked = !mIShowNoteBar.Checked;
			IOption opt = AppEnvironment.Layout.Option("ShowNoteBar");
			opt.Value = mIShowNoteBar.Checked.ToString();
		}

		private void ShowNoteBar(object sender, OptionEventArgs e)
		{
			bool val = Convert.ToBoolean(e.Value);
			mIShowNoteBar.Checked = val;
			var canShow = docControl.DocControlImageEditor.ImageModelCurrent is ImageModel im && im.ImageFileFormatChosen == ImageFileFormat.Tiff;
			tiffAnnotationBar.Visible = val && canShow;
		}

		private void menuScan_Click(object sender, EventArgs e)
		{
			ScanDoc();
		}

		private void LinkOpenDoc_Click(object sender, EventArgs e)
		{
			var item = sender as MenuItem;
			if (item == null)
				return;
			Match m = Regex.Match(item.Text, @"^\[(?<id>\d+)\]");
			if (m.Success)
			{
				var dialog = new LinkTypeDialog(DocumentID, Int32.Parse(m.Groups["id"].Value));
				dialog.DialogEvent += LinkTypeDialog_DialogEvent;
				dialog.Show();
			}
		}

		#endregion

		/// <summary>
		/// Возврат с SubFormDialog
		/// </summary>
		/// <param name="parameters"></param>
		internal void OnNavigate(Common.ViewParameters parameters)
		{
			// Востанавливаю позицию скролинга
			if (parameters != null && parameters.ImageId == docControl.DmiImageID)
			{
				docControl.ScrollPositionX = -(int)(parameters.ActualImageHorizontalScrollValue * docControl.ActualImageHoriszontalScrollMaxValue);
				docControl.ScrollPositionY = -(int)(parameters.ActualImageVerticalScrollValue * docControl.ActualImageVerticalScrollMaxValue);
			}
		}

		private void CursorSleep()
		{
			if (InvokeRequired)
				BeginInvoke((MethodInvoker)(CursorSleep));
			else
			{
				if (Cursor != Cursors.WaitCursor)
					Cursor = Cursors.WaitCursor;
			}
		}

		private void CursorWake()
		{
			if (InvokeRequired)
				BeginInvoke((MethodInvoker)(CursorWake));
			else
			{
				if (Cursor != Cursors.Default)
					Cursor = Cursors.Default;
			}
		}

		private bool IsSelectedSingle()
		{
			return docGrid.IsSingle && (docControl.ImageDisplayed || curImageID >= 0) || (docGrid.SelectedRows.Count == 0 && ((folders.SelectedNode is FolderTree.FolderNodes.PathNodes.CatalogNodes.DocumentNode && docControl.IsDBDocument) || (folders.SelectedNode is FolderTree.FolderNodes.PathNodes.ScanerNode && folders.SelectedNode.Level < 1 && !string.IsNullOrEmpty(docControl.FileName))));
		}

		private bool IsDisplayedSingle()
		{
			return IsSelectedSingle() && docControl.ImageDisplayed;
		}

		/// <summary>
		/// проверка на наличие подписей у текущего документа
		/// </summary>
		private bool IsNotSigned =>
			DocumentID < 1 || !docControl.IsSigned;

		/// <summary>
		/// проверка на наличие подписей у текущего документа (включая DSP)
		/// </summary>
		private bool IsNotSignedIncludingDSP =>
			DocumentID < 1 || !docControl.IsSignedIncludingDSP;

		/// <summary>
		/// Если хотя бы один из выделенных документов не прочитан, вернёт true
		/// </summary>
		public bool IsNotRead()
		{
			string field = null;
			if (docGrid.IsDBDocs())
				field = AppEnvironment.DocData.WorkDocReadField;
			else if (docGrid.IsFaxes())
				field = AppEnvironment.FaxData.ReadField;
			else
				return false;

			return !docGrid.GetSelectedBoolValuesSummary(field);
		}

		/// <summary>
		/// проверка документа на проведение в 1С
		/// </summary>
		/// <param name="docID">код проверяемого документа</param>
		private void CheckSpent(int docID)
		{
			int index = docGrid.GetIndex(docID);
			if (index > -1)
			{
				string str = AppEnvironment.BuhParamDocData.GetSentDocToIcString(docID, AppEnvironment.UserSettings.PersonID);
				docGrid.SetValue(index, AppEnvironment.DocData.SpentField, str);
			}
		}

		#region DocControl
		private void docControl_DocChanged(object sender, DocumentSavedEventArgs e)
		{
			this.SafeThreadInvoke(() =>
			{
				if (sender is Lib.Win.Document.Controls.SignDocumentPanel)
				{
					try
					{
						if (IsSelectedSingle())
						{
							if (e.GoToDoc)
								AppEnvironment.WorkDocData.RemoveDocFromWorkFolder(e.DocID, 0, curEmpID, true);

							if (IsNotRead())
							{
								if (readTimer != null && readTimer.Enabled)
									readTimer.Stop();
								foreach (int empID in AppEnvironment.EmpData.GetCurrentEmployeeIDs())
									if (!e.GoToDoc)
										AppEnvironment.WorkDocData.MarkAsRead(empID, e.DocID == 0 ? DocumentID : e.DocID);
							}
						}

						var node = folders.SelectedNode as FoundNode;
						if (node != null && node.XML != null)
							if (SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.EForm.Sign.Подписан)) ||
								SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.EForm.Sign.ПодписанМной)) ||
								SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.EForm.NoSign.НеПодписан)) ||
								SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.EForm.NoSign.НеПодписанМной)) ||
								SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Image.Sign.Подписан)) ||
								SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Image.Sign.ПодписанМной)) ||
								SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Image.NoSign.НеПодписан)) ||
								SearchOptionsHandler.HasOption(node.XML, typeof(Lib.Win.Data.DALC.Documents.Search.Image.NoSign.НеПодписанМной))
								)
							{
								if (DocumentID < 1)
								{
									ClearInfo();
								}
								RefreshDocsSafeThread();
							}
						return;
					}
					catch (Exception ex)
					{
						Lib.Win.Data.Env.WriteToLog(ex);
					}
				}

				try
				{
					int docID = e.DocID;
					bool goTo = e.GoToDoc;
					bool create = e.CreateEForm;
					bool createSlave = e.CreateSlaveEForm;
					AppEnvironment.SaveActiveForm();
					UpdateWorkContext();
					if (goTo)
						SelectWorkOrDBDoc(docID);
					else
						RefreshDocsSafeThread();
					AppEnvironment.RestoreActiveForm();
					if (create)
					{
						string url = string.Empty;
						int docTypeID = AppEnvironment.DocData.GetDocIntField(AppEnvironment.DocData.DocTypeIDField, docID, -1);
						if (docTypeID > -1)
						{
							url = AppEnvironment.DocTypeData.GetField(AppEnvironment.DocTypeData.URLField, docTypeID).ToString();
						}
						if (string.IsNullOrEmpty(url))
						{
							url = Lib.Win.Document.DocumentEnvironment.SettingsURLString;
						}

						url = url.IndexOf("id=") > 0 ? url.Replace("id=", "id=" + docID.ToString()) : (url + ((url.IndexOf("?") > 0) ? "&" : "?") + "id=" + docID.ToString());
						Lib.Win.Document.DocumentEnvironment.IEOpenOnURL(url);
					}

					if (createSlave)
					{
						string url = string.Empty;
						int contID = AppEnvironment.DocTypeData.GetSlaveType(docID);
						if (contID > 0)
							url = AppEnvironment.URLsData.GetField(AppEnvironment.URLsData.NameField, (int)Lib.Win.Data.DALC.Documents.URLsDALC.URLsCode.CreateSlaveUrl).ToString();

						if (!string.IsNullOrEmpty(url))
						{
							url = url.IndexOf("id=") > 0 ? url.Replace("id=", "docid=" + docID.ToString()) : (url + ((url.IndexOf("?") > 0) ? "&" : "?") + "docid=" + docID.ToString()) + "&contractid=" + contID.ToString();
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

		private void docControl_Load_PageChanged(object sender, EventArgs e)
		{
			docControl.PageChanged -= docControl_Load_PageChanged;

			RestoreScrollPositionFromOption();
		}

		/// <summary>
		/// Востановление скролинга из сохраненных в опциях значений
		/// </summary>
		/// <param name="resetOptions">Флаг сброса Options</param>
		private void RestoreScrollPositionFromOption(bool resetOptions = false)
		{
			// Проверка соответсвия сохраненных настроек и документа, изображения, страницы
			int docId = AppEnvironment.General.Option("DocID").GetValue<int>();

			if (docControl.DocumentID == docId)
			{
				int imageId = AppEnvironment.General.Option("ImageID").GetValue<int>();

				if (docControl.DmiImageID == imageId)
				{
					int page = AppEnvironment.General.Option("Page").GetValue<int>();

					if (docControl.Page == page)
					{
						docControl.ScrollPositionX = (int)AppEnvironment.General.Option("ScrollPositionX").Value;
						docControl.ScrollPositionY = (int)AppEnvironment.General.Option("ScrollPositionY").Value;

						if (resetOptions)
						{
							AppEnvironment.General.Option("Page").Value = 0;
							AppEnvironment.General.Option("ImageID").Value = -1;
						}
					}
				}
			}
		}

		private void docControl_PageChanged(object sender, EventArgs e)
		{
			infoGrid.ImageTime = docControl.ImageDate;
			if (showDocsAndMessages != 1 && AppEnvironment.LoadMessageFirst)
				RefreshInfo();
			StatusBar_UpdatePage();
		}

		private void docControl_KeyDown(object sender, KeyEventArgs e)
		{
			docGrid_KeyDown(sender, e);
		}

		private void DocControl_NewWindow(object sender, DocumentSavedEventArgs e)
		{
			if (InvokeRequired)
			{
				Invoke(() => DocControl_NewWindow(sender, e));
				return;
			}

			if (e.DocumentModel is DocumentModel dm)
			{
				var di = new DocumentIdentifier(dm);

				if (!documentModelsCache.GetItemByKey(di, out _))
				{
					TuneAndRegisterAndSubscribeDocumentModel(dm, di);
				}

				AppEnvironment.NewWindow(dm, null, new Context(Misc.ContextMode.Document));
			}
		}

		void docControl_NeedRefresh(object sender, EventArgs e)
		{
			Form fr = sender as Form;
			if (sender != null && sender == Program.MainFormDialog)
			{
				AppEnvironment.Refresh();
			}
		}

		public void docControl_LinkDoc(object sender, LinkDocEventArgs e)
		{
			LinkDoc(e.DocID);
		}

		private void docControl_FaxInSave(object sender, DocumentSavedEventArgs e)
		{
			try
			{
				int docID = e.DocID;
				int imageID = e.ImageID;
				bool goTo = e.GoToDoc;
				bool create = e.CreateEForm;

				AppEnvironment.SaveActiveForm();
				UpdateWorkContext();

				if (goTo)
				{
					SelectWorkOrDBDoc(docID);

					if (create && !docControl.ShowWebPanel)
						AppEnvironment.CmdManager.Commands["ShowWeb"].Execute();
				}
				else
				{
					int faxID = AppEnvironment.FaxInData.GetFaxID(imageID);
					if (faxID > 0)
						docGrid.DeleteRowConditional(AppEnvironment.FaxData.IDField, faxID);
					if (create)
					{
						string url = string.Empty;
						int docTypeID = AppEnvironment.DocData.GetDocIntField(AppEnvironment.DocData.DocTypeIDField, docID, -1);
						if (docTypeID > -1)
						{
							url = AppEnvironment.DocTypeData.GetField(AppEnvironment.DocTypeData.URLField, docTypeID).ToString();
						}
						if (string.IsNullOrEmpty(url))
						{
							url = Lib.Win.Document.DocumentEnvironment.SettingsURLString;
						}

						url = url.IndexOf("id=") > 0
								  ? url.Replace("id=", "id=" + docID.ToString())
								  : (url + ((url.IndexOf("?") > 0) ? "&" : "?") + "id=" + docID.ToString());
						Lib.Win.Document.DocumentEnvironment.IEOpenOnURL(url);
					}
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			AppEnvironment.RestoreActiveForm();
		}

		void docControl_NeedRefreshGrid(object sender, NogeIdEventArgs e)
		{
			GotFax(e.NodeID.ToString());
		}

		private void docControl_VarListIndexChange(object sender, EventArgs e)
		{
			try
			{
				curImageID = docControl.DmiImageID;
				if (curImageID > 0)
					fileName = docControl.FileName;
				infoGrid.ImageTime = docControl.ImageDate;
				if (showDocsAndMessages != 1)
					infoGrid.Invalidate();
				//StatusBar_UpdatePage();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		/// <summary>
		/// Обработчик закрытия формы удаления документа
		/// </summary>
		/// <param name="sender"></param>
		/// <param name="e"></param>
		private void OnClosedDeleteDocumentForm(object sender, EventArgs e)
		{
			var form = (Lib.Win.MessageForm)sender;
			// Отписка от закрытия
			form.Closed -= OnClosedDeleteDocumentForm;
			_deleteDocForms.Remove(form);
		}

		public int KeyboardLLHookProc(int nCode, IntPtr wParam, IntPtr lParam)
		{
			int retValue = 0;
			if (nCode < 0)
				return Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, nCode, wParam, lParam);

			var MyKeyStHookStruct = (Lib.Win.HookClass.LowLevelKeyboardStruct)Marshal.PtrToStructure(lParam, typeof(Lib.Win.HookClass.LowLevelKeyboardStruct));

			if (wParam.ToInt32() == 257 && MyKeyStHookStruct.scanCode == 52 && ((MyKeyStHookStruct.flags & 32) == 0))
			{
				Form form = ActiveForm;
				if (form != null)
				{
					Console.WriteLine("{0}: {1}", DateTime.Now.ToString("HH:mm:ss fff"), form.Name);
					if (form.Name == "OptionsDialog" || form.Name == "XmlSearchForm" || form.Name == "КодДокумента" || form.Name == "AddDBDocDialog")
					{
						buttonPush = false;
						return Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, nCode, wParam, lParam);
					}
				}
				buttonPush = true;
				if (timer == null)
				{
					timer = new System.Timers.Timer(50);
					timer.Elapsed += timer_Elapsed;
					timer.Enabled = true;
				}
				else
					timer.Interval = 50;
				timer.AutoReset = false;
				timer.Start();
				retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, -1, IntPtr.Zero, IntPtr.Zero);
			}
			else
			{
				if ((MyKeyStHookStruct.flags & 32) == 0 && wParam.ToInt32() == 257)
				{
					switch (MyKeyStHookStruct.scanCode)
					{
						case 11:
							if (buttonPush)
							{

								if (timer != null)
									timer.Interval = 50;
								pushedButton.Append("0");
								retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, -1, IntPtr.Zero, IntPtr.Zero);
							}
							else
								retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, 0, wParam, lParam);
							break;
						case 10:
						case 9:
						case 8:
						case 7:
						case 6:
						case 5:
						case 4:
						case 3:
						case 2:
							if (buttonPush)
							{
								if (timer != null)
									timer.Interval = 50;
								pushedButton.Append((MyKeyStHookStruct.scanCode - 1).ToString());
								retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, -1, IntPtr.Zero, IntPtr.Zero);
							}
							else
								retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, 0, wParam, lParam);
							break;
						case 28:
							if (buttonPush)
							{
								buttonPush = false;
								string idString = pushedButton.ToString();
								pushedButton.Remove(0, pushedButton.Length);
								if (AppEnvironment.UserSettings.GotoDocument)
								{
									var doc = new XmlDocument();
									XmlElement elOptions = doc.CreateElement("Options");
									XmlElement elOption = doc.CreateElement("Option");
									elOption.SetAttribute("name", "КодДокумента");
									elOption.SetAttribute("value", idString);
									elOptions.AppendChild(elOption);
									var dialog = new XmlSearchForm(elOptions.OuterXml, SearchOptionsDialog.EnabledFeatures.All);
									Kesco.Lib.Win.Document.Win32.User32.SetForegroundWindow(dialog.Handle);
									dialog.DialogEvent += SearchDialog_DialogEvent;
									dialog.Show();
									dialog.BringToFront();
									dialog.Activate();
								}
								else
								{
									AppEnvironment.DocData.SearchDocs("SELECT " + AppEnvironment.DocData.IDField + " FROM " + AppEnvironment.DocData.TableName + " WHERE " + AppEnvironment.DocData.IDField + " = " + idString, false, false, AppEnvironment.CurEmp.ID, 1);
									AppEnvironment.CmdManager.Commands["GotoFind"].ExecuteIfEnabled();
									docGrid.LoadFoundDocs(AppEnvironment.CurEmp, true, 0);
									docGrid.SelectRow(0);
								}

								retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, -1, IntPtr.Zero, IntPtr.Zero);
							}
							else
								retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, 0, wParam, lParam);
							break;
						case 0:
							retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, 0, wParam, lParam);
							break;
						default:
							if (buttonPush)
							{
								buttonPush = false;
								Console.WriteLine("{0}: scan {1} {2}", DateTime.Now.ToString("HH:mm:ss fff"), MyKeyStHookStruct.scanCode, pushedButton);
							}
							retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, 0, wParam, lParam);
							break;
					}
				}
				else
					retValue = Lib.Win.HookClass.CallNextHookEx(Lib.Win.HookClass.hHook, 0, wParam, lParam);
			}
			return retValue;
		}

		internal static void ErrorMessage(string message, string title)
		{
			ErrorShower.OnShowError(null, message, title);
		}

		internal static void ErrorMessage(string message)
		{
			ErrorShower.OnShowError(null, message, string.Empty);
		}

		private void MessageForm_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			var dialog = e.Dialog as Lib.Win.MessageForm;
			if (dialog == null || dialog.DocID == 0)
				return;
			try
			{
				if (dialog.DialogResult == DialogResult.Yes)
				{
					GetFromTray();
					if (dialog.DocID != DocumentID || dialog.EmpID != curEmpID)
						SelectWorkOrDBDoc(dialog.DocID, dialog.EmpID);
				}

				AppEnvironment.RemoveMessageWindow(dialog.DocID, dialog.EmpID, false);
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void ml_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult == DialogResult.Abort)
			{
				Dialogs.MenuList dialog = e.Dialog as Dialogs.MenuList;
				AppEnvironment.UserSettings.NeedSave = true;
				folders.SelectedNode = folders.AddDocumentNode(dialog.DocumentID, true, null, true);
			}
		}

		private void documentChangeTimer_Elapsed(object sender, ElapsedEventArgs e)
		{
			try
			{
				documentChangeTimer.Stop();
				if (docChangedReceiver != null)
				{
					docChangedReceiver.Received -= receiver_Received;
					docChangedReceiver.Received += receiver_Received;
					docChangedReceiver.Start(false);
				}
				else
				{
					ReloadCurrentDoc();
					return;
				}
				BeginInvoke((MethodInvoker)delegate
				{
					if (docGrid.IsDBDocs())
					{
						if (documentIDfromMessage != 0)
						{
							if (documentIDfromMessage < 0)
							{
								RefreshDocsSafeThread();
								if (documentIDfromMessage == -DocumentID)
									docControl.RefreshDoc();
							}
							eformID = 0;
							documentIDfromMessage = 0;
							transID = 0;
							linksID = 0;
							document1СID = 0;
							signID = 0;
							return;
						}

						if (showDocsAndMessages != 2 && DocumentID > 0)
						{
							int timgID = docControl.DmiImageID;
							if (eformID == -DocumentID)
							{
								docControl.RefreshDoc();
								docControl.ChangeImageIC();
							}
							if (transID == -DocumentID)
								docControl.ReloadTran(false);

							if (document1СID == -DocumentID)
							{
								CheckSpent(DocumentID);
								docControl.ChangeImageIC();
							}
							if (linksID == -DocumentID)
							{
								if (docControl.ShowWebPanel || timgID == 0)
								{
									if (timgID == 0 && docControl.DmiImageID != 0)
										docControl.SetImageID(timgID);
									docControl.RefreshEForm();
								}
								// достаем связи
								RefreshLinks();
							}

							if (signID == -DocumentID)
								docControl.RefreshSigns();
						}
						eformID = 0;
						transID = 0;
						linksID = 0;
						document1СID = 0;
						signID = 0;
					}
				});
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void settingsDocumentLoadDialog_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult == DialogResult.OK)
			{
				SetInfoPlace();
			}
		}

		#region Message Place

		private void menuItemBetween_Click(object sender, EventArgs e)
		{
			SetMessageState(0);
		}

		private void menuItemLeft_Click(object sender, EventArgs e)
		{
			SetMessageState(1);
		}

		private void menuItemUnder_Click(object sender, EventArgs e)
		{
			SetMessageState(2);
		}

		private void SetMessageState(int state)
		{
			AppEnvironment.General.Option("ShowInMainWindow").Value = state;
			AppEnvironment.General.Save();
			SetInfoPlace();
		}
		#endregion

		private void uniDialog_ResultEvent(object source, Lib.Win.DialogResultEvent e)
		{
			switch (e.Result)
			{
				case DialogResult.OK:
					if (e.Params.Length == 3 && e.Params[0] is int)
					{// make link
						if (e.Params[1] is int)
						{
							var firstID = (int)e.Params[0];
							var secondID = (int)e.Params[1];
							if (firstID > 0 && secondID > 0)
							{
								var linkDialog = new LinkTypeDialog(firstID, secondID);
								linkDialog.DialogEvent += LinkTypeDialog_DialogEvent;
								linkDialog.Show();
							}
						}
						else if (e.Params[1] is int[])
						{
							var firstID = (int)e.Params[0];
							var secondIDs = (int[])e.Params[1];
							foreach (int secondID in secondIDs)
								if (firstID > 0 && secondID > 0)
								{
									var linkDialog = new LinkTypeDialog(firstID, secondID);
									linkDialog.DialogEvent += LinkTypeDialog_DialogEvent;
									linkDialog.Show();
								}
						}
					}
					break;
				case DialogResult.Retry:
					if (e.Params.Length == 3 && e.Params[0] is int && e.Params[2] is string)
					{
						var searchDialog = new XmlSearchForm(e.Params[2].ToString()) { DocID = (int)e.Params[0] };
						searchDialog.DialogEvent += SearchAndSelect_DialogEvent;
						searchDialog.Show();
					}
					break;
			}
		}

		private void timer_Elapsed(object sender, ElapsedEventArgs e)
		{
			if (IsDisposed || Disposing)
				return;
			try
			{
				buttonPush = false;
				pushedButton.Remove(0, pushedButton.Length);

				if (timer != null)
				{
					timer.Stop();
					timer.Dispose();
					timer = null;
				}
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void menuSettingsLanguage_Click(object sender, EventArgs e)
		{
			Settings.SettingsLanguageDialog settings = new Settings.SettingsLanguageDialog();
			settings.DialogEvent += settings_DialogEvent;
			settings.Show();
		}

		private void settings_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult != DialogResult.OK)
				return;

			Program.docViewContext.MainForm = null;
			Program.MainFormDialog.Close();
			Program.MainFormDialog = new MainFormDialog();
			Program.MainFormDialog.Show();
			Program.docViewContext.MainForm = Program.MainFormDialog;
		}

		private void mf_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult != DialogResult.Yes)
				return;

			ExitApp();
			Thread.Sleep(2000);
			if (File.Exists(Application.StartupPath + "\\DocViewRun.exe"))
				Process.Start(Application.StartupPath + "\\DocViewRun.exe");
			else
				if (File.Exists(Path.GetPathRoot(Application.StartupPath) + "\\DocViewRun.exe"))
				Process.Start(Path.GetPathRoot(Application.StartupPath) + "\\DocViewRun.exe");
			else
				Process.Start(Application.ExecutablePath);
		}

		private void SendMessage(int[] docIDs)
		{
			SendMessage(docIDs, AppEnvironment.CurEmp.ID, 0);
		}

		private void SendMessage(int[] docIDs, int empID, int folderID)
		{
			try
			{
				var dialog = new SendMessageDialog(docIDs) { EmpID = empID, FolderID = folderID };

				Console.WriteLine("{0}: send message call", DateTime.Now.ToLongTimeString());

				dialog.Show();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		private void SendMessageDialog_NeedSendWindow(int[] ids, string forAllMessage, SynchronizedCollection<int> forAllRecipients, Hashtable personMessages)
		{
			if (InvokeRequired)
				BeginInvoke(new SendMessageDialog.SendDelegate(ShowErrorAndMessageWindow), new object[] { ids, forAllMessage, forAllRecipients, personMessages });
			else
				ShowErrorAndMessageWindow(ids, forAllMessage, forAllRecipients, personMessages);
		}

		private void ShowErrorAndMessageWindow(int[] ids, string forAllMessage, SynchronizedCollection<int> forAllRecipients, Hashtable personMessages)
		{
			var sd = new SendMessageDialog(ids);
			sd.Show();
			sd.AllText = forAllMessage;
			sd.AllUsers = forAllRecipients;
			sd.PersonSenders = personMessages;
		}

		private void SendMessageDialog_MessageSend(bool remove, int[] ids)
		{
			if (ids == null)
				return;

			MessageSend(remove, ids);
		}

		private void MessageSend(bool remove, int[] ids)
		{
			CursorSleep();
			AppEnvironment.SaveActiveForm();

			try
			{

				int rowIndex = docGrid.CurrentRowIndex;

				if (folders.SelectedNode is FolderTree.FolderNodes.WorkNodes.WorkNode)
				{
					if (ids.Length == 1 && !remove && AppEnvironment.UserSettings.GotoNext && rowIndex < docGrid.RowCount - 1 && ids[0].Equals(docGrid.GetValue(rowIndex, docGrid.Style.IdField)))
					{
						// Получаю DocId следующего документа
						object nextDocDocId = docGrid.GetValue(rowIndex + 1, docGrid.Style.IdField);

						// Обновляю данные
						RefreshDocsSafeThread();
						// После обновления
						// Список документов может изменится. 
						// Документы могут стать недоступными или появится новые документы, которых ранее не было 

						// Не понятно, который документ будет выбран, тк после обновления rowIndex может указвать на иной документ
						if (nextDocDocId == null)
							docGrid.SelectRow(rowIndex + 1);
						else
							docGrid.SelectByID((int)nextDocDocId); // Следующий документ может стать недоступным. В этом случае в гриде не будет Selected Row
					}
					else
						RefreshDocsSafeThread();

					// Не понятно, который документ будет выбран, тк после обновления rowIndex может указвать на иной документ
					if (docGrid.SelectedRows.Count == 0)//документ удалили из работы
						docGrid.SelectRow(rowIndex);
				}
				else
				{
					if (ids.Length > 0 && ids[0] == DocumentID && !remove && AppEnvironment.UserSettings.GotoNext && rowIndex < docGrid.RowCount - 1)
						docGrid.SelectRow(rowIndex + 1); // Список документов не обновлялся, rowIndex по прежнему указывает на выбранный документ, переходим на следующий документ

				}
				UpdateWorkContext();
				RefreshInfo(true);
				foreach (KeyValuePair<int, Form> t in ids.SelectMany(id => AppEnvironment.OpenDocs.Where(t => id == t.Key)))
					(t.Value as SubFormDialog).RefreshMessage();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
			finally
			{
				CursorWake();
				AppEnvironment.RestoreActiveForm();
			}
		}

		private void pulb_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult == DialogResult.OK)
			{
				var pulb = e.Dialog as Kesco.Lib.Win.Document.Controls.PopUpListBox;
				if (pulb != null && pulb.Items.Count > 0 && AppEnvironment.UndoredoStack.UndoItems.Count > 0)
					AppEnvironment.UndoredoStack.Undo(pulb.Count + 1);
			}
		}

		private void redoPULB_DialogEvent(object source, Lib.Win.DialogEventArgs e)
		{
			if (e.Dialog.DialogResult == DialogResult.OK)
			{
				var pulb = e.Dialog as Kesco.Lib.Win.Document.Controls.PopUpListBox;
				if (pulb != null && (pulb.Items.Count > 0 && AppEnvironment.UndoredoStack.RedoItems.Count > 0))
					AppEnvironment.UndoredoStack.Redo(pulb.Count + 1);
			}
		}

		private void docGrid_DoubleClick(object sender, EventArgs e)
		{
			var em = e as MouseEventArgs;
			int rowIndex = -1;
			if (em == null || (rowIndex = docGrid.HitTest(em.X, em.Y).RowIndex) == -1)
				return;
			System.Timers.Timer dctimer = new System.Timers.Timer(documentChangeTimeout);
			dctimer.Elapsed += new ElapsedEventHandler(dctimer_Elapsed);
			dctimer.AutoReset = false;
			dctimer.Enabled = true;
			dctimer.Start();
		}

		void dctimer_Elapsed(object sender, ElapsedEventArgs e)
		{
			System.Timers.Timer dctimer = sender as System.Timers.Timer;
			if (dctimer != null)
			{
				dctimer.Stop();
				dctimer.Dispose();
			}
			InvokeIfRequired((MethodInvoker)(() =>
				{
					if ((!docGrid.IsDBDocs() || docControl.CompliteLoading) && docGrid.IsSingle)
						AppEnvironment.CmdManager.Commands["DocProperties"].ExecuteIfEnabled();
				}));
		}

		private void MainFormDialog_FormClosing(object sender, FormClosingEventArgs e)
		{
			if (documentModelCurrent is not null)
			{
				documentModelCurrent.SubstructForm();
				documentModelCurrent.MessageReceivedEvent -= GotDocumentChangeSafeThread;
			}

			SaveFile();

			if (_closeClick)
			{
				e.Cancel = true;
				Hide();
				notifyIcon.Visible = true;
				_closeClick = false;
			}
		}

		#region UndoRedoLists

		private void undoButton_DropDownOpening(object sender, EventArgs e)
		{
			undoButton.DropDown.Items.Clear();
			foreach (UndoRedoElement element in AppEnvironment.UndoredoStack.UndoItems)
			{
				var item = new ToolStripMenuItem(element.UndoLongString);
				item.MouseEnter += undoItem_MouseEnter;
				undoButton.DropDown.Items.Insert(0, item);
			}
		}

		private void undoButton_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
		{
			AppEnvironment.UndoredoStack.Undo(undoButton.DropDown.Items.IndexOf(e.ClickedItem) + 1);
		}

		private void redoButton_DropDownOpening(object sender, EventArgs e)
		{
			redoButton.DropDown.Items.Clear();
			foreach (UndoRedoElement element in AppEnvironment.UndoredoStack.RedoItems)
			{
				var item = new ToolStripMenuItem(element.RedoLongString);
				item.MouseEnter += redoItem_MouseEnter;
				redoButton.DropDown.Items.Insert(0, item);
			}
		}

		private void redoButton_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
		{
			AppEnvironment.UndoredoStack.Redo(redoButton.DropDown.Items.IndexOf(e.ClickedItem) + 1);
		}

		private void undoItem_MouseEnter(object sender, EventArgs e)
		{
			UndoRedoItem_Select(undoButton.DropDown.Items, undoButton.DropDown.Items.IndexOf((ToolStripItem)sender));
		}

		private void redoItem_MouseEnter(object sender, EventArgs e)
		{
			UndoRedoItem_Select(redoButton.DropDown.Items, redoButton.DropDown.Items.IndexOf((ToolStripItem)sender));
		}

		private void UndoRedoItem_Select(ToolStripItemCollection Items, int currentItem)
		{
			for (int i = 0; i <= currentItem && i < Items.Count; i++)
			{
				Items[i].ForeColor = Color.FromKnownColor(KnownColor.HighlightText);
				Items[i].BackColor = Color.FromKnownColor(KnownColor.Highlight);
			}
			for (int i = currentItem + 1; i < Items.Count; i++)
			{
				Items[i].ForeColor = Color.FromKnownColor(KnownColor.ControlText);
				Items[i].BackColor = Color.FromKnownColor(KnownColor.Control);
			}
		}

		#endregion

		private void linkEFormItem_Click(object sender, EventArgs e)
		{
			if (sender is Items.IDMenuItem)
				try
				{
					var item = sender as Items.IDMenuItem;
					int typeID = item.ID;
					var fieldID = (int)(item.Tag as DataRow)[AppEnvironment.DocLinksData.SubFieldIDField];
					string searchString = "SELECT " + AppEnvironment.DocData.IDField + " FROM " +
										  AppEnvironment.DocData.TableName + " T0 " +
										  "WHERE (EXISTS (SELECT * FROM " + AppEnvironment.DocLinksData.TableName +
										  " TI WHERE TI." + AppEnvironment.DocLinksData.ParentDocIDField + "=" +
										  DocumentID.ToString() +
										  " AND TI." + AppEnvironment.DocLinksData.ChildDocIDField + "=T0." +
										  AppEnvironment.DocData.IDField + " AND TI." +
										  AppEnvironment.DocLinksData.SubFieldIDField + " = " + fieldID.ToString() + "))" +
										  "AND (T0." + AppEnvironment.DocData.DocTypeIDField + " = " + typeID.ToString() +
										  ")";

					using (DataTable dt = AppEnvironment.DocData.GetDocsByIDQuery(searchString, AppEnvironment.CurCultureInfo.Name))
						if (dt != null && dt.Rows.Count > 0)
						{
							Dialogs.ConfirmTypeDialog dialog = new Dialogs.ConfirmTypeDialog
							{
								TypeID = typeID,
								DocID = DocumentID,
								FieldID = fieldID,
								TypeString = item.Text,
								SearchString = searchString
							};
							dialog.DialogEvent += ConfirmTypeDialog_DialogEvent;
							dialog.Show();
						}
						else
						{
							CreateNewDoc(typeID, DocumentID, fieldID);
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
			if (e.Dialog is Dialogs.ConfirmTypeDialog)
			{
				Dialogs.ConfirmTypeDialog dialog = e.Dialog as Dialogs.ConfirmTypeDialog;
				if (dialog.DialogResult == DialogResult.Yes)
					CreateNewDoc(dialog.TypeID, dialog.DocID, dialog.FieldID);
			}
		}

		// Запоминаем отображение окна настроек печати
		private void menuPrintSettings_Click(object sender, EventArgs e)
		{
			menuPrintSettings.Checked = !menuPrintSettings.Checked;
			docControl.AlwaysShow = menuPrintSettings.Checked;
		}

		// приходится проверять каждый раз
		private void menuItem8_Popup(object sender, EventArgs e)
		{
			menuPrintSettings.Checked = docControl.AlwaysShow;
		}
	}
}