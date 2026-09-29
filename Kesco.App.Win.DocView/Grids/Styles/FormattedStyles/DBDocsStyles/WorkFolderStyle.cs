namespace Kesco.App.Win.DocView.Grids.Styles.FormattedStyles.DBDocsStyles
{
	public class WorkFolderStyle : DBDocsStyle
	{
		private static WorkFolderStyle instance;

		#region Constructor & Instance
		protected WorkFolderStyle(DocGrid grid)
		   : base(grid)
		{
			FriendlyName = AppEnvironment.StringResources.GetString("InWorkDoc");
		}


		public static new Style Instance(DocGrid grid)
		{
			return instance ?? (instance = new WorkFolderStyle(grid));
		}

		#endregion

		#region Columns

		public override int GetColumnWidth(string colName)
		{
			return colName == AppEnvironment.DocData.MessageField ? 119 : base.GetColumnWidth(colName);
		}

		public override string GetColumnHeaderName(string colName)
		{
			return colName == AppEnvironment.DocData.MessageField ? AppEnvironment.StringResources.GetString("Message") : base.GetColumnHeaderName(colName);
		}

		public override bool IsColumnSystem(string column)
		{
			bool baseIsSystem = false;

			if(colParams != null)
				try
				{
					baseIsSystem = colParams.IsColumnSystem(column);
				}
				catch
				{
					baseIsSystem = false;
				}

			return baseIsSystem || (column != AppEnvironment.DocData.IDField &&
				column != AppEnvironment.DocData.DocTypeField &&
				column != AppEnvironment.DocData.NameField &&
				column != AppEnvironment.DocData.DateField &&
				column != AppEnvironment.DocData.NumberField &&
				column != AppEnvironment.DocData.DescriptionField &&
				column != AppEnvironment.DocData.SpentField &&
				column != AppEnvironment.DocData.WorkDocReadField &&
				column != AppEnvironment.DocData.MessageField);
		}

		#endregion

		public override bool IsWorkFolder()
		{
			return true;
		}

		internal static new bool HasInstance()
		{
			return instance != null;
		}

		internal static new void DropInstance()
		{
			if(instance != null)
				instance = null;
		}
	}
}