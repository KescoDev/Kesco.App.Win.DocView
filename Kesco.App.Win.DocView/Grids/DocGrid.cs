using Kesco.Lib.Win.Data.Temp.Objects;
using Kesco.Lib.Win.Document;

using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Specialized;
using Kesco.Lib.Win.Document.DragDropper;
using Kesco.Lib.Win.Data.Business;
using System.Timers;
using System.Collections.Generic;
using System.Security.Policy;
using Kesco.Lib.Win.Document.Controls;
using Kesco.Lib.Win.Data.DALC.Documents;
using Kesco.Lib.Win.Document.Components;
using Kesco.App.Win.DocView.Forms;
using Kesco.Lib.Win.Document.Classes;

namespace Kesco.App.Win.DocView.Grids
{
	/// <summary>
	/// Список документов в виде DataGrid'а
	/// </summary>
	public class DocGrid : Grid
	{
		private bool isInWork;
		private bool isCtrl = false;
		private readonly SendRightsHolder sendRightsHolder = new(AppEnvironment.DocData);//класс для вычисления и хранения прав отправки
		public SendRightsHolder SendRightsHolder => sendRightsHolder;

		public bool RepeatedSelectSingleRowByMouse { get; private set; } = false;

		CancellationTokenSource source = new CancellationTokenSource();
		public CancellationTokenSource Source => source;
		Task<DataTable> task = null;

		public DocGrid()
		{
			MultiSelect = true;
			ShowCellToolTips = true;
			CellToolTipTextNeeded += DocGrid_CellToolTipTextNeeded;
			CellMouseUp += DocGrid_MouseUp;
			ColumnHeaderMouseClick += DocGridHeader_MouseClick;
			SizeChanged += DocGrid_SizeChanged;
			KeyUp += DocGrid_KeyUp;
			KeyDown += DocGrid_KeyDown;
		}

		public new void ClearSelection(int columnIndexException, int rowIndexException, bool selectExceptionElement)
		{
			base.ClearSelection(columnIndexException, rowIndexException, selectExceptionElement);
		}

		protected override void OnCellMouseDown(DataGridViewCellMouseEventArgs e)
		{
			RepeatedSelectSingleRowByMouse = false;

			if (
				e.Button == DragDropper.MouseToDrag &&
				SelectedRows.Count > 0 &&
				e.RowIndex >= 0 &&
				SelectedRows.Contains(Rows[e.RowIndex]) &&
				!isCtrl)//если нажали на выделение и не нажата клавиша Ctrl
			{
				#region dragdrop
				//DragDropper.PrestartDragDrop0(this, e);//запустили драгдроппер и блокировали изменение состава выделенной группы документов

				if (!IsFine)
				{
					return;
				}

				DocumentsCollection documents = null;

				if (IsDBDocs())
				{
					documents = new DocumentsCollection(DocumentSource.DataBase);
					var rights = sendRightsHolder.GetDBDocsSendRights();

					foreach (var kvp in rights)
					{
						//var doc = new DocumentModel("", kvp.Key);
						var docInitParams = new DocumentInitParameters(DocumentSource.DataBase, "")
						{
							SendRight = kvp.Value,
							DocumentID = kvp.Key,
						};

						var doc = new DocumentModel(docInitParams);
						documents.Documents.Add(doc);
					}
				}
				else 
				{
					var right = SendRightsHolder.FilesSendRight;

					if (
						IsDiskImages() &&
						Columns.Contains(AppEnvironment.ImageReader.FullNameField) &&
						Columns.Contains(AppEnvironment.ImageReader.NameField))
					{
						documents = new DocumentsCollection(DocumentSource.ImageFolder);
						right = SendRight.CanAll;

						foreach (DataGridViewRow row in SelectedRows)
						{
							var fileName = $"{row.Cells[AppEnvironment.ImageReader.FullNameField].Value}";
							var docName = GetValue(row.Index, AppEnvironment.ImageReader.NameField) as string ?? string.Empty;

							//var doc = new DocumentModel(DocumentSource.ImageFolder, docName, fileName){ SendRight = right };
							var docInitParams = new DocumentInitParameters(DocumentSource.ImageFolder, docName)
							{
								SendRight = right,
								FileName = fileName,
							};

							var doc = new DocumentModel(docInitParams);
							documents.Documents.Add(doc);
						}
					}
					else if (
						IsScaner() &&
						SelectedRows.Count > 0 &&
						Columns.Contains(AppEnvironment.ScanReader.FullNameField) &&
						Columns.Contains(AppEnvironment.ScanReader.DateField) &&
						Columns.Contains(AppEnvironment.ScanReader.DescrField))
					{
						documents = new DocumentsCollection(DocumentSource.ScanFolder);

						foreach (DataGridViewRow row in SelectedRows)
						{
							var fileName = $"{row.Cells[AppEnvironment.ScanReader.FullNameField].Value}";

							// doc type
							var docName = AppEnvironment.StringResources.GetString("ScanedDoc").ToLower();

							// date
							if (GetValue(row.Index, AppEnvironment.ScanReader.DateField) is DateTime date)
							{
								docName = $"{TextProcessor.StuffSpace(docName)}{AppEnvironment.StringResources.GetString("Of")}{date:dd.MM.yyyy}";
							}

							// description
							if (GetValue(row.Index, AppEnvironment.ScanReader.DescrField) is string val)
							{
								if (val.Length > 0)
								{
									docName = $"{TextProcessor.StuffSpace(docName)}({val})";
								}
							}

							//var doc = new DocumentModel(DocumentSource.ImageFolder, docName, fileName){SendRight = right	};
							var docInitParams = new DocumentInitParameters(DocumentSource.ImageFolder, docName)
							{
								SendRight = right,
								FileName = fileName,
							};

							var doc = new DocumentModel(docInitParams);
							documents.Documents.Add(doc);
						}
					}
				}

				if (!(documents is null) && documents.Documents.Any())
				{
					DragDropper.PrestartDragDrop(new DraggedData(this, documents));
				}

				//var ids = GetCurIDs();



				//if (ids.Length != 0 && ids[0] != -1)
				//{

				//	var dragDropCollections = new DragDropCollections();

				//	foreach (var docId in ids)
				//	{
				//		PutDocumentIntoCollections(dragDropCollections, docId);
				//	}

				//	var sendRights = Environment.DocData.GetSendRightsForDBDocuments(
				//		dragDropCollections.DocCollection.DocsWithImages.Keys, out _, out _);

				//	dragDropCollections.DocCollection.DocsWithSendRights = sendRights;//словарь с правами отправки документов

				//	return dragDropCollections;

				//}
				//else
				//{
				//	var collections = MakeCollectionsWithFilesFromDocGrid(dg);

				//	if (collections.FileRepresentationCollection.FileCollection.Any())
				//	{
				//		StartDragDrop(collections);
				//	}
				//}

				#endregion




				if (SelectedRows.Count == 1)
				{
					RepeatedSelectSingleRowByMouse = true;
				}
			}
			else
			{
				base.OnCellMouseDown(e);
			}
		}

		protected override void OnCellMouseUp(DataGridViewCellMouseEventArgs e)
		{
			if (DragDropper.IsDragdropping && e.Button == DragDropper.MouseToDrag)//если отжали кнопку мыши раньше, чем драгдроппер выполнил свою работу
			{
				DragDropper.CancelDragDrop(this, e);//сбросили драгдроппинг
				ClearSelection();//сбросили всё выделение документов
				Rows[e.RowIndex].Selected = true;//выделили документ, на который указали мышью
			}
			else
			{
				base.OnCellMouseUp(e);
			}
		}

		private void DocGrid_KeyUp(object sender, KeyEventArgs e)
		{
			//if((e.Shift && e.KeyCode == Keys.Insert) || (e.Control && e.KeyCode == Keys.V))
			//{
			//	DataObject dob = Clipboard.GetDataObject() as DataObject;
			//	if(dob.GetDataPresent("DocViewCopy"))
			//	{
			//		object obj = dob.GetData("DocViewCopy");
			//		int[] ids = ((object[])obj)[0] as int[];
			//		if(ids.Length > 0 && ids.Length < 4)
			//		{
			//			Environment.NewWindow(ids[0], Environment.ZoomString,(Context)((object[])obj)[1]);
			//		}
			//	}
			//	if(dob.GetDataPresent(DataFormats.Text))
			//	{
			//		string txt = dob.GetText();
			//		Regex.Match(txt, Environment.DocumentURLString);
			//	}
			//}

			isCtrl = e.Control;

			if (e.KeyCode == Keys.Apps)
			{
				int po_X = this.GetCellDisplayRectangle(CurrentColumnIndex, CurrentRowIndex, true).Left + this.Left;
				int po_Y = this.GetCellDisplayRectangle(CurrentColumnIndex, CurrentRowIndex, true).Top + this.Top;
				var point = new System.Drawing.Point(po_X, po_Y);
				Console.WriteLine("{0}: try to build ContextMenu", DateTime.Now.ToString("HH:mm:ss fff"));
				ContextMenu contextMenu = Style.BuildContextMenu();

				if (contextMenu != null && contextMenu.MenuItems.Count > 0)
				{
					contextMenu.Show(this, point);
				}
			}
		}

		private void DocGrid_KeyDown(object sender, KeyEventArgs e)
		{
			isCtrl = e.Control;
		}

		#region BackGroundLoad

		private DataTable loader_FoundDocs(object obj)
		{

			var empID = obj as Employee;

			source.Token.ThrowIfCancellationRequested();
			
#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid loader_FoundDocs empID= " + empID))
#endif
			{
				DataTable dt = AppEnvironment.DocData.GetFoundDocs(AppEnvironment.CurCultureInfo.Name, empID.ID, AppEnvironment.UserSettings.PersonID, source.Token);
				source.Token.ThrowIfCancellationRequested();
				return dt;
			}
		}

		private DataTable loader_QueryDocs(object obj)
		{
			var xml = (string)((object[ ])obj)[0];
			var empID = (int)((object[ ])obj)[1];
			CancellationToken ct = (CancellationToken)((object[ ])obj)[2];
			string sql = Lib.Win.Data.DALC.Documents.Search.SearchOptionsHandler.GetSQL(xml);
			ct.ThrowIfCancellationRequested();

#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid loader_QueryDocs empID= " + empID + " ;xml= " + xml))
#endif
			{
				DataTable dt = AppEnvironment.DocData.GetQueryDocs(sql, AppEnvironment.CurCultureInfo.TwoLetterISOLanguageName, empID, AppEnvironment.UserSettings.PersonID, ct);
				ct.ThrowIfCancellationRequested();
				return dt;
			}
		}

		private DataTable loader_WorkFolderDocs(object obj)
		{
			var id = (int)((object[ ])obj)[0];
			var emp = (Employee)((object[ ])obj)[1];
			CancellationToken ct = (CancellationToken)((object[ ])obj)[2];
			ct.ThrowIfCancellationRequested();
#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid loader_WorkFolderDocs id= " + id))
#endif
			{
				DataTable dt = AppEnvironment.DocData.GetWorkFolderDocs(AppEnvironment.CurCultureInfo.Name, AppEnvironment.UserSettings.PersonID, emp.ID, id, ct);
				ct.ThrowIfCancellationRequested();
				return dt;
			}
		}

		internal object GetClipboardShortName()
		{
			DataObject dob = new DataObject();

			if(IsDBDocs())
			{
				int[] ids = GetCurIDs();
				if(ids.Length == 1)
				{
					int rowIndex = SelectedRows[0].Index;
					string clipboardShortName = string.Empty;

					try
					{
						var docDisplay = GetDocDisplayFromRowIndex(rowIndex);
						clipboardShortName = docDisplay.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);
					}
					catch(Exception ex)
					{
						Lib.Win.Data.Env.WriteToLog(ex);
					}
					
					dob.SetText(clipboardShortName);
					dob.SetData("DocViewCopy", new object[] { ids, Program.MainFormDialog.curContext });
				}

				return dob;
			}

			else return null;
		}

		//private void loader_SharedWorkFolderDocs(object sender, DoWorkEventArgs e)
		//{
		//    loader.DoWork -= loader_SharedWorkFolderDocs;

		//    var id = (int)((object[ ])e.Argument)[0];
		//    var emp = (Employee)((object[ ])e.Argument)[1];

		//    if(loader.CancellationPending)
		//        return;

		//#if AdvancedLogging
		//	using(Lib.Log.Logger.DurationMetter("DocGrid loader_SharedWorkFolderDocs id= " + id))
		//#endif
		//    {
		//        DataTable dt = Environment.DocData.GetWorkFolderDocs(Environment.CurCultureInfo.Name, Environment.UserSettings.PersonID, emp.ID, id, out loader.Cmd);
		//        if(!loader.CancellationPending)
		//            e.Result = dt;
		//    }
		//}

		//private void loader_FullAccessFolderDocs(object sender, DoWorkEventArgs e)
		//{
		//    loader.DoWork -= loader_FullAccessFolderDocs;

		//    var id = (int)((object[ ])e.Argument)[0];
		//    var emp = (Employee)((object[ ])e.Argument)[1];

		//    if(loader.CancellationPending)
		//        return;

		//#if AdvancedLogging
		//			using (Lib.Log.Logger.DurationMetter("DocGrid loader_FullAccessFolderDocs id= " + id))
		//#endif
		//    {
		//        DataTable dt = Environment.DocData.GetWorkFolderDocs(Environment.CurCultureInfo.Name, Environment.UserSettings.PersonID, emp.ID, id, out loader.Cmd);
		//        if(!loader.CancellationPending)
		//            e.Result = dt;
		//    }
		//}

		private DataTable loader_DiskImages(object obj)
		{

			var path = (string)((object[])obj)[0];
			CancellationToken ct = (CancellationToken)((object[])obj)[1];
			var ir = new ImageRead.ImageReader(path);

			ct.ThrowIfCancellationRequested();

#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid loader_DiskImages path= " + path))
#endif
			{
				DataTable dt = ir.GetImages();
				ct.ThrowIfCancellationRequested();
				return dt;
			}
		}

		private DataTable loader_Scans(object obj)
		{
			var path = (string)((object[ ])obj)[0];
			CancellationToken ct = (CancellationToken)((object[ ])obj)[1];
			DateTime yesterday = DateTime.Today.Subtract(TimeSpan.FromDays(1));

			ct.ThrowIfCancellationRequested();

			var sr = new ImageRead.ScanReader(path);

			ct.ThrowIfCancellationRequested();

#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid loader_Scans path= " + path))
#endif
			{
				DataTable dt = sr.GetImages(yesterday);
				ct.ThrowIfCancellationRequested();
				return dt;
			}
		}

		private DataTable loader_CatalogDocs(object state)
		{
			string path = state.ToString();
			source.Token.ThrowIfCancellationRequested();

#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid loader_CatalogDocs Path = " + path))
#endif
			{
				DataTable dt = AppEnvironment.DocData.GetDocs(path, source.Token);
				source.Token.ThrowIfCancellationRequested();
				return dt;
			}
		}

		///<summary>
		///загрузка данных в грид
		///</summary>
		///<param name="sender"></param>
		///<param name="e"></param>
		private void loader_Load(Task<DataTable> ta)
		{
			if(task == ta)
				task = null;
			if(ta.Status != TaskStatus.RanToCompletion)
				return;
			DataTable dt = ta.Result as DataTable;
			if(dt == null)
				return;

			if (this.InvokeRequired)
			{
				this.Invoke((MethodInvoker)(() =>
				{
					if(Style.LoadData(dt))
						AutoWidth();
					else
						return;
				}));
			}
			else
			{
				if(Style.LoadData(dt))
					AutoWidth();
				else
					return;

			}

			if(this.InvokeRequired)
				Invoke((MethodInvoker)(ReturnCursorsToDefault));
			else
				ReturnCursorsToDefault();
		}

		/// <summary>
		/// перезагрезка данных в гриде
		/// </summary>
		/// <param name="sender"></param>
		/// <param name="e"></param>
		private void loader_Reload(Task<DataTable> ta)
		{
			if(task == ta)
				task = null;
			if(ta.Status != TaskStatus.RanToCompletion)
				return;
			var dt = ta.Result as DataTable;
			if(dt != null && Style != null)
			{
				if(this.InvokeRequired)
				{
					this.Invoke((MethodInvoker)(() =>
					{
						if(IsFine && Rows.Count > 0)
							Style.ReloadData(dt);
						else if(Style.LoadData(dt))
							AutoWidth();
					}));
				}
				else
				{
					if(IsFine && Rows.Count > 0)
						Style.ReloadData(dt);
					else if(Style.LoadData(dt))
						AutoWidth();
				}
			}
			ReturnCursorsToDefault();
		}

		/// <summary>
		/// Возвращает курсоры в основном окне в нормальное состояние
		/// </summary>
		private void ReturnCursorsToDefault()
		{
			if(this.InvokeRequired)
			{
				this.Invoke((MethodInvoker)ReturnCursorsToDefault);
				return;
			}
			if(MainForm != null)
			{
				MainForm.StatusBar_UpdateDocCount();
				MainForm.folders.Cursor = Cursors.Default;
				if(IsFaxesIn())
					MainForm.folders.UpdateFaxInStatus();
				if(IsFaxesOut())
					MainForm.folders.UpdateFaxOutStatus();
			}

			Cursor = Cursors.Default;
		}
		#endregion

		#region DocRepresentation
		private DocDisplay GetDocDisplayFromRowIndex(int rowIndex)
		{
			var docDisplay = new DocDisplay()
			{
				DocIdObject = GetValue(rowIndex, AppEnvironment.DocData.IDField),
				DocNameObject = GetValue(rowIndex, AppEnvironment.DocData.NameField),
				DocTypeObject = GetValue(rowIndex, AppEnvironment.DocData.DocTypeField),
				DocNumberObject = GetValue(rowIndex, AppEnvironment.DocData.NumberField),
				DocDateObject = GetValue(rowIndex, AppEnvironment.DocData.DateField),
				DocDescriptionObject = GetValue(rowIndex, AppEnvironment.DocData.DescriptionField),
			};

			return docDisplay;
		}

		public string MakeCurDocString()
		{
			return Style.MakeCurDocString();
		}

		public string[] MakeCurDocsString()
		{
			var s = new string[SelectedRows.Count];

			for (int i = 0; i < SelectedRows.Count; i++)
			{
				s[i] = Style.MakeDocString(SelectedRows[i].Index);
			}

			return s;
		}

		public DocumentsCollection MakeFileDocumentsCollection(string fieldName, DocumentSource source, SendRight? sendRight)
		{
			var res = new DocumentsCollection(source);

			foreach (DataGridViewRow row in SelectedRows)
			{
				var fileName = $"{row.Cells[fieldName].Value}";
				var docName = Style.MakeDocString(row.Index);
				res.AddDocumentAsFile(docName, fileName, sendRight);
			}

			return res;
		}

		public string MakeCurDocRepresentation()
		{
			var curDocDisplay = GetDocDisplayFromRowIndex(CurrentRowIndex);
			return curDocDisplay
				.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);
		}

		public string[ ] MakeCurDocsRepresentations()
		{
			var result = new string[SelectedRows.Count];

			for (int i = 0; i < SelectedRows.Count; i++)
			{
				var docDisplay = GetDocDisplayFromRowIndex(SelectedRows[i].Index);
				result[i] = docDisplay
					.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);
			}

			return result;
		}

		public string MakeCurDocsRepresentation()
		{
			var sb = new StringBuilder();

			for(int i = 0; i < SelectedRows.Count; i++)
			{
				var docRepresentation = GetDocDisplayFromRowIndex(SelectedRows[i].Index)
					.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);

				sb.Append(docRepresentation);
				sb.Append("\n");
			}

			return sb.ToString();
		}

		public string MakeCurDocsRepresentationForNotRead()
		{
			var sb = new StringBuilder();

			for(int i = 0; i < SelectedRows.Count; i++)
			{
				if(Columns.Contains(AppEnvironment.DocData.WorkDocReadField) &&
					(this[AppEnvironment.DocData.WorkDocReadField, SelectedRows[i].Index].Value.Equals(0) ||
					this[AppEnvironment.DocData.WorkDocReadField, SelectedRows[i].Index].Value.Equals(false)))
				{
					var docRepresentation = GetDocDisplayFromRowIndex(SelectedRows[i].Index)
						.MakeRepresentation(DocDisplay.RepresentationType.Стандартный);

					sb.Append(docRepresentation);
					sb.Append("\n");
				}
			}

			return sb.ToString();
		}
		#endregion

		#region Is
		public bool IsDBDocs()
		{
			return (Style != null && Style.IsDBDocs());
		}

		public bool IsWorkFolder()
		{
			return (Style != null && Style.IsWorkFolder());
		}

		public bool IsDBDocsFullAccess()
		{
			return (Style != null && Style.IsDBDocsFullAccess());
		}

		public bool IsFaxes()
		{
			return (Style != null && Style.IsFaxes());
		}

		public bool IsFaxesIn()
		{
			return (Style != null && Style.IsFaxesIn());
		}

		public bool IsFaxesOut()
		{
			return (Style != null && Style.IsFaxesOut());
		}

		public bool IsScaner()
		{
			return (Style != null && Style.IsScaner());
		}

		public bool IsDiskImages()
		{
			return (Style != null && Style.IsDiskImages());
		}

		public bool IsFound()
		{
			return (Style != null && Style.IsFound());
		}

		public override bool IsSpam()
		{
			if(!IsFaxes())
				return false;

			bool spam = true;
			for(int i = 0; (i < SelectedRows.Count) && spam; i++)
				spam = spam && GetBoolValue(SelectedRows[i].Index, AppEnvironment.FaxData.SpamField);

			return spam;
		}

		public override bool IsInWork()
		{
			return isInWork;
		}

		public void UpdateIsInWorkStatus()
		{
			if(!IsFine)
				return;

		
#if AdvancedLogging
			try
			{    
				Lib.Log.Logger.EnterMethod(this, "DocGrid UpdateIsInWorkStatus()");
#endif

				if(IsWorkFolder())
					isInWork = true;
				else if(IsDBDocs() && SelectedRows.Count > 0)
				{
					int empID = MainForm != null ? MainForm.curEmpID : AppEnvironment.CurEmp.ID;

					if(IsSingle)
						isInWork = AppEnvironment.WorkDocData.IsInWork(GetCurID(), empID);
					else if(IsMultiple)
						isInWork = AppEnvironment.WorkDocData.IsInWork(string.Join(",", GetCurIDs().Select(id => id.ToString()).ToArray()), empID);
				}
				else
					isInWork = false;
#if AdvancedLogging
			}
			finally
			{
				Lib.Log.Logger.LeaveMethod(this, "DocGrid UpdateIsInWorkStatus()");
			}
#endif
		}
		#endregion

		#region Load
		public void LoadCatalogDocs(string path, bool clean, int docID)
		{
#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadCatalogDocs path= " + path);
#endif

			CancelOperation();
			if(docID > -1)
				KeyObject = docID;

#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadCatalogDocs after waitWhileLoaderIsBusy(); path= " + path);
#endif

			//loader.DoWork += loader_CatalogDocs;
			//loader.RunWorkerCompleted += loader_Load;
			//loader.RunWorkerAsync(path);
			task = Task.Factory.StartNew<DataTable>(new Func<object, DataTable>(loader_CatalogDocs), path, source.Token);
			Task t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Load));

			Style = Styles.Style.CreateDBDocsStyle(this);
			if(clean)
				Style.ReloadData(null);
		}

		public void LoadFoundDocs(Employee emp, bool clean, int docID)
		{
#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadFoundDocs emp");
#endif

			CancelOperation();
			if(docID > 0)
				KeyObject = docID;

#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadFoundDocs after waitWhileLoaderIsBusy(); emp");
#endif
			task = Task.Factory.StartNew<DataTable>(new Func<object, DataTable>(loader_FoundDocs), emp, source.Token);
			Task t1 = null;


			if(Style != null && Style is Styles.FormattedStyles.DBDocsStyles.FoundStyle)
			{
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Reload));
			}
			else
			{
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Load)); //, TaskContinuationOptions.OnlyOnRanToCompletion
				Style = Styles.Style.CreateFoundStyle(this);
			}
			if(clean)
				Style.ReloadData(null);
		}

		public void LoadQueryDocs(string xml, Employee emp, bool clean, int docID)
		{
#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadQueryDocs xml= " + xml);
#endif

			CancelOperation();
			if(docID > 0)
				KeyObject = docID;

#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadQueryDocs after waitWhileLoaderIsBusy(); xml= " + xml);
#endif

			task = Task.Factory.StartNew<DataTable>(new Func<object, DataTable>(loader_QueryDocs), new object[ ] { xml, emp.ID, source.Token }, source.Token);
			Task t1 = null;


			if(Style != null && Style is Styles.FormattedStyles.DBDocsStyles.FoundQueryStyle)
			{
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Reload));
			}
			else
			{
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Load));
				Style = Styles.Style.CreateFoundQueryStyle(this);
			}
			if(clean)
				Style.ReloadData(null);
		}

		public void LoadWorkFolderDocs(int id, Employee emp, bool clean, int docID)
		{
#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadWorkFolderDocs id= " + id);
#endif

			CancelOperation();
			if(docID > 0)
				KeyObject = docID;
			bool reload = false;
#if AdvancedLogging
			Lib.Log.Logger.Message("DocGrid LoadWorkFolderDocs after waitWhileLoaderIsBusy(); id= " + id);
#endif
			task = Task.Factory.StartNew<DataTable>(new Func<object, DataTable>(loader_WorkFolderDocs), new object[ ] { id, emp, source.Token }, source.Token);
			Task t1 = null;
			if(Style != null && Style is Styles.FormattedStyles.DBDocsStyles.WorkFolderStyle)
			{
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Reload));
				reload = true;
			}
			else
			{
				if(docID == 0)
					DropKeys();
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Load));
				Style = Styles.Style.CreateWorkFolderStyle(this);
			}
			if(clean)
			{
				Style.ReloadData(null);
				if(reload && docID > 0)
					KeyObject = docID;
			}
		}

		public void LoadSharedWorkFolderDocs(int id, Employee emp, bool clean)
		{
//#if AdvancedLogging
			//Lib.Log.Logger.Message("DocGrid LoadSharedWorkFolderDocs id= " + id);
//#endif

			//CancelOperation();

//#if AdvancedLogging
			//Lib.Log.Logger.Message("DocGrid LoadSharedWorkFolderDocs after waitWhileLoaderIsBusy(); id= " + id);
//#endif

			//loader.DoWork += loader_SharedWorkFolderDocs;
			//if(Style != null && Style is Styles.FormattedStyles.DBDocsStyles.SharedWorkFolderStyle)
			//{
			//    loader.RunWorkerCompleted += loader_Reload;
			//    loader.RunWorkerAsync(new object[ ] { id, emp });
			//}
			//else
			//{
			//    loader.RunWorkerCompleted += loader_Load;
			//    loader.RunWorkerAsync(new object[ ] { id, emp });
			//    Style = Styles.Style.CreateSharedWorkFolderStyle(this);
			//}
			//if(clean)
			//    Style.ReloadData(null);
		}

		public void LoadFullAccessFolderDocs(int id, Employee emp, bool clean)
		{
//#if AdvancedLogging
//            Lib.Log.Logger.Message("DocGrid LoadFullAccessFolderDocs id= " + id);
//#endif

			//CancelOperation();

//#if AdvancedLogging
//            Lib.Log.Logger.Message("DocGrid LoadFullAccessFolderDocs after waitWhileLoaderIsBusy(); id= " + id);
//#endif

			//loader.DoWork += loader_FullAccessFolderDocs;
			//if(Style != null && Style is Styles.FormattedStyles.DBDocsStyles.FullAccessFolderStyle)
			//{
			//    loader.RunWorkerCompleted += loader_Reload;
			//    loader.RunWorkerAsync(new object[ ] { id, emp });
			//}
			//else
			//{
			//    loader.RunWorkerCompleted += loader_Load;
			//    loader.RunWorkerAsync(new object[ ] { id, emp });
			//    Style = Styles.Style.CreateFullAccessFolderStyle(this);
			//}
			//if(clean)
			//    Style.ReloadData(null);
		}

		public void LoadDiskImages(string path, bool clean)
		{
//#if AdvancedLogging
			//Lib.Log.Logger.Message("DocGrid LoadDiskImages path= " + path);
//#endif

			CancelOperation();

//#if AdvancedLogging
			//Lib.Log.Logger.Message("DocGrid LoadDiskImages after waitWhileLoaderIsBusy(); path= " + path);
//#endif

			task = Task.Factory.StartNew<DataTable>(new Func<object, DataTable>(loader_DiskImages), new object[ ] { path, source.Token }, source.Token);
			Task t1 = null;
			if(Style != null && Style is Styles.FormattedStyles.DiskImagesStyle)
			{
				//this.DataBindingComplete -= SelectDataGrid_DataBindingComplete;
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Reload));

			}
			else
			{
				t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Load));
				Style = Styles.Style.CreateDiskImagesStyle(this);
			}
			if(clean)
				Style.ReloadData(null);
			//loader.DoWork += loader_DiskImages;
			//if(Style != null && Style is Styles.FormattedStyles.DiskImagesStyle)
			//{
			//    loader.RunWorkerCompleted += loader_Reload;
			//    loader.RunWorkerAsync(path);
			//}
			//else
			//{
			//    loader.RunWorkerCompleted += loader_Load;
			//    loader.RunWorkerAsync(path);
			//    Style = Styles.Style.CreateDiskImagesStyle(this);
			//}
			//if(clean)
			//    Style.ReloadData(null);
		}

		public void LoadScans(string path, bool clean)
		{
			CancelOperation();

			task = Task.Factory.StartNew<DataTable>(new Func<object, DataTable>(loader_Scans), new object[ ] { path, source.Token }, source.Token);
			Task t1 = null;
			t1 = Task.Factory.ContinueWhenAny<DataTable>(new Task<DataTable>[ ] { task }, new Action<Task<DataTable>>(loader_Load));

			if(Style != null && Style is Styles.OuterScanerStyle)
				Style = Styles.Style.CreateOuterScanerStyle(this);
			else
				Style = Styles.Style.CreateScanerStyle(this);
			if(clean)
				Style.ReloadData(null);
		}

		public void LoadFaxesIn(int id)
		{
#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid LoadFaxesIn id= " + id))
#endif
			LoadStyle(Styles.Style.CreateFaxesInStyle(this), AppEnvironment.FaxInData.GetFolderFaxes(id, AppEnvironment.UserSettings.FaxesInUnsavedOnly));
		}

		public void LoadFaxesOut(int id)
		{
#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid LoadFaxesOut id= " + id))
#endif
			{
				DataTable dt = AppEnvironment.FaxOutData.GetFolderFaxes(id, AppEnvironment.UserSettings.FaxesOutUnsavedOnly);
				LoadStyle(Styles.Style.CreateFaxesOutStyle(this), dt);
			}
		}

		public void LoadDocuments(DataTable dt)
		{
			LoadStyle(Styles.Style.CreateDocumentStyle(this), dt);
		}

		private void LoadStyle(Styles.Style newStyle, DataTable dt)
		{
			CancelOperation();

			Style = newStyle;

#if AdvancedLogging
			using(Lib.Log.Logger.DurationMetter("DocGrid LoadStyle"))
#endif
			if(Style.LoadData(dt))
				AutoWidth();

			ReturnCursorsToDefault();
		}
		#endregion

		#region Mouse
		private bool hederClick = false;

		private void DocGrid_MouseUp(object sender, DataGridViewCellMouseEventArgs e)
		{
			if(hederClick)
			{
				hederClick = false;
				return;
			}

			if(!IsFine)
				return;

			if(e.Button != MouseButtons.Right)
				return;
			Console.WriteLine("{0}: try to build ContextMenu", DateTime.Now.ToString("HH:mm:ss fff"));
			ContextMenu contextMenu = Style.BuildContextMenu();
			if(contextMenu != null && contextMenu.MenuItems.Count > 0)
				contextMenu.Show(this, PointToClient(Cursor.Position));
		}

		private void DocGridHeader_MouseClick(object sender, DataGridViewCellMouseEventArgs e)
		{
			hederClick = true;
			if(!IsFine)
				return;

			if(e.Button != MouseButtons.Right)
				return;

			Console.WriteLine("{0}: try to build HeaderContextMenu", DateTime.Now.ToString("HH:mm:ss fff"));
			ContextMenu contextMenu = Style.BuildHeaderContextMenu(e.ColumnIndex);
			if(contextMenu != null && contextMenu.MenuItems.Count > 0)
				contextMenu.Show(this, PointToClient(Cursor.Position));
		}
		#endregion

		#region DeleteRows
		public void DeleteSelectedRows()
		{
			lock(this)
			{
				SuspendLayout();

				if(SelectedRows.Count == Rows.Count)
					for(int i = Rows.Count - 1; i > -1; i--)
						Rows.RemoveAt(i);
				else
					foreach(DataGridViewRow row in SelectedRows)
						Rows.Remove(row);

				ResumeLayout();
				Invalidate();
			}
		}

		public void DeleteRowConditional(object key)
		{
			lock(this)
			{
				int index = GetIndex(key);
				if(index != -1)
				{
					SuspendLayout();
					Rows.RemoveAt(index);
					ResumeLayout();
					Invalidate();
				}
			}
		}

		public void DeleteRowConditional(string field, object key)
		{
			lock(this)
			{
				int index = GetIndexConditional(field, key);
				if(index != -1)
				{
					SuspendLayout();
					Rows.RemoveAt(index);
					ResumeLayout();
					Invalidate();
				}
			}
		}

		public void DeleteRow(int rowIndex)
		{
			if(rowIndex < 0)
				return;
			if(InvokeRequired)
			{
				BeginInvoke(new Action<int>(DeleteRow), new object[ ] { rowIndex });
				return;
			}
			SuspendLayout();
			Rows.RemoveAt(rowIndex);
			ResumeLayout();
		}
		#endregion

		private void CancelOperation()
		{
			source.Cancel();
			source.Dispose();
			source = new CancellationTokenSource();
		}

		public bool SetValues(int[ ] IDs, string colName, object val)
		{
			if(SelectedRows.Count == 0 || !Columns.Contains(colName))
				return false;
			lock(this)
			{
				try
				{
					SuspendLayout();

					for(int i = 0; i < IDs.Length; i++)
						this[colName, GetIndex(IDs[i])].Value = val;

					return true;
				}
				catch
				{
					return false;
				}
				finally
				{
					ResumeLayout();
					Invalidate();
				}
			}
		}

		#region Misc
		public override DataObject GetClipboardContent() => GetClipboardContent(false);

		public DataObject GetClipboardContent(bool isUrl)
		{
			if(IsDBDocs())
			{
				DataObject dob = new DataObject();
				int[] ids = GetCurIDs();
				if(ids.Length > 1)
				{
					if(!isUrl)
					{
						dob.SetText(string.Join(",", ids.Select(x => x.ToString()).ToArray()));
						dob.SetData("DocViewCopy", new object[] { ids, Program.MainFormDialog.curContext });
					}
				}
				else if(ids.Length == 1)
				{
					int id = ids[0];
					if(!isUrl)
					dob.SetText(id.ToString());
					dob.SetData("DocViewCopy", new object[] { ids, Program.MainFormDialog.curContext });
					if(isUrl)
					{
						var url = LinkAndProtocolHolder.MakeUrl(id);//   Lib.Win.Document.Environment.MakeDocviewProtocolUrl(id);
						dob.SetText(url);
						var linkName = MakeCurDocString();
						var content = Lib.Win.Document.DocumentEnvironment.MakeAllLinksAsOneHtml(linkName, url);
						dob.SetText(content, TextDataFormat.Html);
					}
				}

				return dob;
			}

			else return null;
		}

		private void DocGrid_CellToolTipTextNeeded(object sender, DataGridViewCellToolTipTextNeededEventArgs e)
		{
			e.ToolTipText = string.Empty;

			if (!IsFine || Cursor != Cursors.Default)
			{
				return;
			}

			e.ToolTipText = GetDocDisplayFromRowIndex(e.RowIndex).MakeRepresentation(DocDisplay.RepresentationType.ПолныйСописанием);
		}

		public void AutoWidth()
		{
			if(!IsFine || Rows.Count == 0)
				return;
			try
			{
				const int minWidth = 70;
				const int boolMinWidth = 30;

				int targetWidth = ClientSize.Width - 4;

				if(VerticalScrollBar.Visible)
					targetWidth -= SystemInformation.VerticalScrollBarWidth;

				int runningWidthUsed = 0;

				int lastVisible = -1;
				try { lastVisible = Columns.GetLastColumn(DataGridViewElementStates.Visible, DataGridViewElementStates.None).Index; }
				catch { return; }
				if(lastVisible > -1)
				{
					for(int i = 0; i < lastVisible; i++)
						if(Columns[i].Visible)
							runningWidthUsed += Columns[i].Width;

					int plannedWidth = targetWidth - runningWidthUsed;
					if(Style.IsColumnBool(Columns[lastVisible].DataPropertyName))
					{
						if(plannedWidth < boolMinWidth)
							plannedWidth = boolMinWidth;
					}
					else
						if(plannedWidth < minWidth)
							plannedWidth = minWidth;

					Columns[lastVisible].Width = plannedWidth;
				}
				RestoreSelect();
			}
			catch(Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
		#endregion

		#region Select
		public override bool SelectConditional(string field, object key, bool soft)
		{
#if AdvancedLogging
			try
			{
				Lib.Log.Logger.EnterMethod(this, "DocGrid SelectConditional(string field, object key, bool soft)");
#endif
			return base.SelectConditional(field, key, soft);
#if AdvancedLogging
			}
			finally
			{
				Lib.Log.Logger.LeaveMethod(this, "DocGrid SelectConditional(string field, object key, bool soft)");

			}
#endif
		}

		private void CheckTask()
		{
			if(task != null)
			{
				task.Wait();
				Application.DoEvents();
			}
		}

		public override bool SelectRow(object key)
		{
#if AdvancedLogging
			try
			{
				Lib.Log.Logger.EnterMethod(this, "DocGrid SelectRow(object key)");
#endif
				return base.SelectRow(key);
#if AdvancedLogging
			}
			finally
			{
				Lib.Log.Logger.LeaveMethod(this, "DocGrid SelectRow(object key)");

			}
#endif
		}

		public override bool SelectRow(int row)
		{
			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "SelectRow(int row)");
#endif
				return base.SelectRow(row);
			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "SelectRow(int row)");
#endif
			}
		}

		public bool SelectByID(int id)
		{
			if(id <= 0)
				return false;

			try
			{
#if AdvancedLogging
				Lib.Log.Logger.EnterMethod(this, "SelectByID(int id)");
#endif
				return SelectConditional(IDField, id, true);
			}
			finally
			{
#if AdvancedLogging
				Lib.Log.Logger.LeaveMethod(this, "SelectByID(int id)");
#endif
			}
		}
		#endregion

		private void DocGrid_SizeChanged(object sender, EventArgs e)
		{
			StretchLastDisplayedColumn();
			Invalidate();
		}

		protected override void OnColumnWidthChanged(DataGridViewColumnEventArgs e)
		{
			base.OnColumnWidthChanged(e);
			Style.Save();
		}

		protected override void  MakeSortOrder(bool save = false)
		{
			base.MakeSortOrder(save);
			if(save)
				Style.SaveSortOrder();
		}


	}
}