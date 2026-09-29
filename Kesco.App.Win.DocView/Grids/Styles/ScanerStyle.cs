using System;
using System.Windows.Forms;

using Kesco.Lib.Win.Document;

namespace Kesco.App.Win.DocView.Grids.Styles
{
	/// <summary>
	/// Стиль для отображения списка сканов
	/// </summary>
	public class ScanerStyle : Style
	{
		private static ScanerStyle instance;

		#region Constructor & Instance

		protected ScanerStyle(DocGrid grid) : base(grid)
		{
			idField = keyField = AppEnvironment.ScanReader.FullNameField;
			FriendlyName = AppEnvironment.StringResources.GetString("Scaner");
		}

		public static Style Instance(DocGrid grid)
		{
			return instance ?? (instance = new ScanerStyle(grid));
		}

		#endregion

		#region Columns

		public override int GetColumnWidth(string colName)
		{
			if (colName == AppEnvironment.ScanReader.DateField)
				return 100;
			if (colName == AppEnvironment.ScanReader.ChangedDateField)
				return 100;
			if (colName == AppEnvironment.ScanReader.DescrField)
				return 220;

			return base.GetColumnWidth(colName);
		}

		public override string GetColumnHeaderName(string colName)
		{
			if (colName == AppEnvironment.ScanReader.DateField)
				return AppEnvironment.StringResources.GetString("LocalDate");

			if (colName == AppEnvironment.ScanReader.ChangedDateField)
				return AppEnvironment.StringResources.GetString("ChangeDate");
			if (colName == AppEnvironment.ScanReader.DescrField)
				return AppEnvironment.StringResources.GetString("Description");

			return base.GetColumnHeaderName(colName);
		}

		public override bool IsColumnSystem(string column)
		{
			return base.IsColumnSystem(column) || (column != AppEnvironment.ScanReader.DateField && column != AppEnvironment.ScanReader.ChangedDateField && column != AppEnvironment.ScanReader.DescrField);
		}

		public override ContextMenu BuildContextMenu()
		{
			var contextMenu = new ContextMenu();
			if (grid.IsSingle)
			{

				contextMenu.MenuItems.AddRange(new[] { saveItem, savePartItem, saveSelectedItem, separator.CloneMenu(), openInNewWindowItem, separator.CloneMenu(), refreshItem, separator.CloneMenu(), propertiesItem });

				if (grid.MainForm != null)
				{
					savePartItem.Enabled = (grid.MainForm.docControl.PageCount > 1);
					saveSelectedItem.Enabled = grid.MainForm.docControl.RectDrawn();
				}
			}
			else if (grid.IsMultiple)
				contextMenu.MenuItems.Add(openInNewWindowItem);
			else
				contextMenu.MenuItems.AddRange(new[] { refreshItem });

			return contextMenu;
		}

		#endregion

		public override bool IsScaner()
		{
			return true;
		}

		public override bool IsShownInSettings()
		{
			return true;
		}

		#region CurDocString

		public override string MakeDocString(int row)
		{
			string s = "";
			object obj;

			// doc type
			s = AppEnvironment.StringResources.GetString("ScanedDoc").ToLower();

			// date
			obj = grid.GetValue(row, AppEnvironment.ScanReader.DateField);
			if (obj is DateTime)
			{
				DateTime date = (DateTime)obj;
				s = TextProcessor.StuffSpace(s) + AppEnvironment.StringResources.GetString("Of") + date.ToString("dd.MM.yyyy");
			}

			// description
			obj = grid.GetValue(row, AppEnvironment.ScanReader.DescrField);
			if (obj is string)
			{
				string val = (string)obj;
				if (val.Length > 0)
					s = TextProcessor.StuffSpace(s) + "(" + val + ")";
			}

			return s;
		}

		public override string DocStringToSave()
		{
			// doc type
			string s = AppEnvironment.StringResources.GetString("ScanedDoc");

			// date
			object obj = grid.GetCurValue(AppEnvironment.ScanReader.DateField);
			if (obj is DateTime)
			{
				DateTime date = (DateTime)obj;
				s = TextProcessor.StuffSpace(s) + date.ToString("dd.MM.yyyy");
			}

			// description
			obj = grid.GetCurValue(AppEnvironment.ScanReader.DescrField);
			if (obj is string)
			{
				string val = (string)obj;
				if (val.Length > 0)
					s = TextProcessor.StuffNewLine(s) + AppEnvironment.StringResources.GetString("Description") + ": " + val;
			}

			return s;
		}

		#endregion

		internal static bool HasInstance()
		{
			return instance != null;
		}

		internal static void DropInstance()
		{
			if (instance != null)
				instance = null;
		}
	}
}