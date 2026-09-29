using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Kesco.App.Win.DocView.Items;
using Kesco.Lib.Win.Document;

namespace Kesco.App.Win.DocView.Grids.Styles.FormattedStyles.FaxesStyles
{
    public class FaxesStyle : FormattedStyle
    {
        protected MenuItem toSpamItem;
        protected MenuItem toDBDocItem;
        protected MenuItem setPersonItem;
		protected string needMoreColorField;

		protected FaxesStyle(DocGrid grid) : base(grid)
		{
			idField = AppEnvironment.FaxData.IDField;
			keyField = AppEnvironment.FaxData.FileNameField;

			needColorField = AppEnvironment.FaxData.StatusField;
			needMoreColorField = AppEnvironment.FaxOutData.SpamField;
			needBoldField = AppEnvironment.FaxInData.ReadField;

			toSpamItem = new MenuItem();
			toDBDocItem = new MenuItem();
			setPersonItem = new MenuItem();

			// отправить в спам
			toSpamItem.Text = AppEnvironment.StringResources.GetString("Spam");
			toSpamItem.Click += toSpamItem_Click;

			// перейти к документу в архиве
			toDBDocItem.Text = AppEnvironment.StringResources.GetString("FaxPropertiButtonControl.Message1") + "...";

			// добавление лица факсу
			setPersonItem.Text = AppEnvironment.StringResources.GetString("AddPerson") + "...";
			setPersonItem.Click += setPersonItem_Click;
		}

        public override int GetColumnWidth(string colName)
        {
            if (colName == AppEnvironment.FaxData.DateField)
                return 100;

            if (colName == AppEnvironment.FaxData.SenderField)
                return 100;

            if (colName == AppEnvironment.FaxData.RecipField)
                return 100;

            if (colName == AppEnvironment.FaxData.DescriptionField)
                return 220;

            if (colName == AppEnvironment.FaxData.SavedField)
                return 80;

			if(colName == AppEnvironment.FaxData.ReadField)
				return 20;

            return base.GetColumnWidth(colName);
        }

        public override string GetColumnHeaderName(string colName)
        {
            if (colName == AppEnvironment.FaxData.DateField)
                return AppEnvironment.StringResources.GetString("Date");

            if (colName == AppEnvironment.FaxData.SenderField)
                return AppEnvironment.StringResources.GetString("Sender").Replace(":", string.Empty);

            if (colName == AppEnvironment.FaxData.RecipField)
                return AppEnvironment.StringResources.GetString("Reciever").Replace(":", string.Empty);

            if (colName == AppEnvironment.FaxData.DescriptionField)
                return AppEnvironment.StringResources.GetString("Description");

            if (colName == AppEnvironment.FaxData.SavedField)
                return AppEnvironment.StringResources.GetString("Saved");

            return base.GetColumnHeaderName(colName);
        }

        public override bool IsColumnSystem(string column)
        {
            return base.IsColumnSystem(column) || (column != AppEnvironment.FaxData.DateField && column != AppEnvironment.FaxData.SenderField && column != AppEnvironment.FaxData.RecipField && column != AppEnvironment.FaxData.DescriptionField);
        }

        public override bool IsColumnBool(string colName)
        {
            if (colName == AppEnvironment.FaxData.SavedField)
                return true;

            return false;
        }

        public override bool IsFaxes()
        {
            return true;
        }

		#region Context Menu

		protected virtual ContextMenu AddOwnMenu(ContextMenu menu)
		{
			toDBDocItem.MenuItems.Clear();

			var faxID = (int)grid.GetCurValue(AppEnvironment.FaxData.IDField);

			// есть ли у факса изображения, сохраненные в архив?
			List<int> ids = AppEnvironment.FaxData.GetFaxDBDocs(faxID);
			if (ids != null)
			{
                                foreach (var item in 
                                        from t in ids 
                                        where t >= 1 
                                        select new IDMenuItem(t) 
                                        {
                                                Text = new DocDisplay(AppEnvironment.GetDataRowFromDocId(t))
                                                        .MakeRepresentation(DocDisplay.RepresentationType.Стандартный)
                                        })
                                {
                                        item.Click += toDBDoc_Click;
                                        toDBDocItem.MenuItems.Add(item);
                                }
			}
			toDBDocItem.Enabled = (toDBDocItem.MenuItems.Count > 0);
			menu.MenuItems.Add(toDBDocItem);

			return menu;
		}

		private void toSpamItem_Click(object sender, EventArgs e)
        {
            AppEnvironment.CmdManager.Commands["FaxToSpam"].Execute();
        }

        private void toDBDoc_Click(object sender, EventArgs e)
        {
            if (!(sender is IDMenuItem))
                return;
            var item = sender as IDMenuItem;
            Forms.MainFormDialog.returnID = item.ID;
            AppEnvironment.CmdManager.Commands["Return"].Execute();
        }

        virtual internal void setPersonItem_Click(object sender, EventArgs e)
        {
        }

        virtual internal void createContactDialog_DialogEvent(object source, Kesco.Lib.Win.DialogEventArgs e)
        {
        }
        #endregion
    }
}