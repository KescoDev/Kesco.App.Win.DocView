using System;
using System.Data;
using System.Resources;
using Kesco.App.Win.DocView.PropertiesDialogs.FaxItem;
using Kesco.Lib.Win.Data.DALC;
using Kesco.Lib.Win.Data.Temp.Objects;
using Kesco.Lib.Win.Document;

namespace Kesco.App.Win.DocView.PropertiesDialogs
{
	public class FaxFillClass
	{
		public static void FaxInFillClass(PropertiesFaxDialog dialog, int faxID)
		{
			var resources = new ResourceManager(typeof (FaxFillClass));
			DataRow dr = AppEnvironment.FaxInData.GetFaxIn(faxID);
			if (dr == null)
				return;
			try
			{
				// наличие документа
				int imageID = 0;
				object obj = dr[AppEnvironment.FaxInData.DocImageIDField];
				if (obj != null && !obj.Equals(DBNull.Value))
					imageID = (int) obj;
				FaxPropertyControl fpc;
				if (imageID > 0)
				{
					fpc = new FaxPropertiButtonControl("", resources.GetString("FaxSaved"), 2);
					((FaxPropertiButtonControl) fpc).FaxID = faxID;
				}
				else
					fpc = new FaxPropertyControl("", resources.GetString("FaxNotSaved"));
				dialog.PutControl(fpc);

				// прочитан
				var read = (bool) dr[AppEnvironment.FaxInData.ReadField];
				fpc = new FaxPropertyControl(resources.GetString("Read.Title"),
											 read ? (resources.GetString("Yes")) : (resources.GetString("No")));
				dialog.PutControl(fpc);

				// описание
				fpc = new FaxPropertyControl(resources.GetString("Description"),
											 dr[AppEnvironment.FaxInData.DescriptionField].ToString());
				dialog.PutControl(fpc);

				// получен
				var date = (DateTime) dr[AppEnvironment.FaxInData.DateField];
				fpc = new FaxPropertyControl(resources.GetString("Date"), ObjectToString.Convert(date.ToLocalTime()));
				dialog.PutControl(fpc);

				// отправитель
				fpc = new FaxPropertyControl(resources.GetString("Sender"),
											 dr[AppEnvironment.FaxInData.SenderField].ToString());
				dialog.PutControl(fpc);

				// получатель
				fpc = new FaxPropertyControl(resources.GetString("Recip"),
											 dr[AppEnvironment.FaxInData.RecipField].ToString());
				dialog.PutControl(fpc);

				// CSID
				fpc = new FaxPropertyControl("CSID:", dr[AppEnvironment.FaxInData.CSIDField].ToString());
				dialog.PutControl(fpc);

				// АОН
				if (dr[AppEnvironment.FaxInData.CSIDField].ToString() == dr[AppEnvironment.FaxInData.SenderField].ToString() ||
					dr[AppEnvironment.FaxInData.SenderField].ToString() ==
					dr[AppEnvironment.FaxInData.SenderAddressField].ToString())
				{
					fpc = new FaxPropertiButtonControl(resources.GetString("SenderAddress"),
													   dr[AppEnvironment.FaxInData.SenderAddressField].ToString(), 1);
				}
				else
					fpc = new FaxPropertyControl(resources.GetString("SenderAddress"),
												 dr[AppEnvironment.FaxInData.SenderAddressField].ToString());
				dialog.PutControl(fpc);

				// Modem
				if (dr[AppEnvironment.FaxInData.ModemIDField].ToString().Length > 0)
				{
					fpc = new FaxPropertyControl(resources.GetString("ModemID"),
												 dr[AppEnvironment.FaxInData.ModemIDField].ToString());
					dialog.PutControl(fpc);
				}

				// скорость передачи
				string speed = dr[AppEnvironment.FaxInData.SpeedField].ToString();
				if (speed.Length > 0)
				{
					fpc = new FaxPropertyControl(resources.GetString("Speed"), speed + " " + resources.GetString("baud"));
					dialog.PutControl(fpc);
				}

				// время передачи
				string time = dr[AppEnvironment.FaxInData.DurationField].ToString();
				if (time.Length > 0)
				{
					fpc = new FaxPropertyControl(resources.GetString("Time"), time + " " + resources.GetString("Second"));
					dialog.PutControl(fpc);
				}

				// получено страниц
				if (dr[AppEnvironment.FaxInData.PageRecvCountField].ToString().Length > 0)
				{
					fpc = new FaxPropertyControl(resources.GetString("PageRecvCount"),
												 dr[AppEnvironment.FaxInData.PageRecvCountField].ToString());
					dialog.PutControl(fpc);
				}

				// изменил
				var empID = (int) dr[AppEnvironment.FaxInData.EditorField];
				var emp = new Employee(empID, AppEnvironment.EmpData);
				fpc = empID > 0
						  ? new FaxPropertyEdiorControl(resources.GetString("Editor"), emp.LongName, empID)
						  : new FaxPropertyControl(resources.GetString("Editor"), emp.LongName);
				dialog.PutControl(fpc);

				// изменено
				DateTime editDate = (DateTime) dr[AppEnvironment.FaxInData.EditedField] + LocalObject.GetTimeDiff();
				fpc = new FaxPropertyControl(resources.GetString("Edited"), editDate.ToString());
				dialog.PutControl(fpc);
				dialog.Text = resources.GetString("FaxInText");
				dialog.ResizeForm();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}

		public static void Fax0utFillClass(PropertiesFaxDialog dialog, int faxID, DataRow dr)
		{
			try
			{
				var resources = new ResourceManager(typeof (FaxFillClass));
				if (dr == null)
					return;

				// наличие документа
				int imageID = 0;
				object obj = dr[AppEnvironment.FaxOutData.DocImageIDField];
				if (obj != null && !obj.Equals(DBNull.Value))
					imageID = (int) obj;

				FaxPropertyControl fpc;

				if (imageID > 0)
				{
					fpc = new FaxPropertiButtonControl("", resources.GetString("FaxSaved"), 2);
					((FaxPropertiButtonControl) fpc).FaxID = faxID;
				}
				else
					fpc = new FaxPropertyControl("", resources.GetString("FaxNotSave"));
				dialog.PutControl(fpc);
				// описание
				fpc = new FaxPropertyControl(resources.GetString("Description"),
											 (string) dr[AppEnvironment.FaxOutData.DescriptionField]);
				dialog.PutControl(fpc);

				// отправлен
				var date = (DateTime) dr[AppEnvironment.FaxOutData.DateField];
				fpc = new FaxPropertyControl(resources.GetString("FaxOut"),
											 ObjectToString.Convert(date.ToLocalTime()));
				dialog.PutControl(fpc);

				// отправитель
				fpc = new FaxPropertyControl(resources.GetString("Sender"),
											 (string) dr[AppEnvironment.FaxOutData.SenderField]);
				dialog.PutControl(fpc);

				// получатель
				if (Equals(dr[AppEnvironment.FaxOutData.RecipField], dr[AppEnvironment.FaxOutData.RecvAddressField]))
					fpc = new FaxPropertiButtonControl(resources.GetString("Recip"),
													   (string) dr[AppEnvironment.FaxOutData.RecipField], 1);
				else
					fpc = new FaxPropertyControl(resources.GetString("Recip"),
												 (string) dr[AppEnvironment.FaxOutData.RecipField]);
				dialog.PutControl(fpc);

				// телефон получателя
				fpc = new FaxPropertyControl(resources.GetString("RecvAddress"),
											 (string) dr[AppEnvironment.FaxOutData.RecvAddressField]);
				dialog.PutControl(fpc);

				// CSID
				fpc = new FaxPropertyControl("CSID:", (string) dr[AppEnvironment.FaxOutData.CSIDField]);
				dialog.PutControl(fpc);

				// Modem
				fpc = new FaxPropertyControl(resources.GetString("ModemID"),
											 dr[AppEnvironment.FaxOutData.ModemIDField].ToString());
				dialog.PutControl(fpc);

				// скорость передачи
				string speed = dr[AppEnvironment.FaxOutData.SpeedField].ToString();
				fpc = new FaxPropertyControl(resources.GetString("Speed"),
											 speed + ((speed.Length > 0) ? " " + resources.GetString("baud") : ""));
				dialog.PutControl(fpc);

				// время передачи
				string duration = dr[AppEnvironment.FaxOutData.DurationField].ToString();
				fpc = new FaxPropertyControl(resources.GetString("Time"),
											 duration +
											 ((duration.Length > 0) ? " " + resources.GetString("Second") : ""));
				dialog.PutControl(fpc);

				// отправлено страниц
				fpc = new FaxPropertyControl(resources.GetString("PageSentCount"),
											 dr[AppEnvironment.FaxOutData.PageSentCountField].ToString());
				dialog.PutControl(fpc);

				// изменил
				var empID = (int) dr[AppEnvironment.FaxInData.EditorField];
				var emp = new Employee(empID, AppEnvironment.EmpData);
				fpc = empID > 0
						  ? new FaxPropertyEdiorControl(resources.GetString("Editor"), emp.LongName, empID)
						  : new FaxPropertyControl(resources.GetString("Editor"), emp.LongName);
				dialog.PutControl(fpc);

				// изменено
				DateTime editDate = (DateTime) dr[AppEnvironment.FaxInData.EditedField] + LocalObject.GetTimeDiff();
				fpc = new FaxPropertyControl(resources.GetString("Edited"), editDate.ToString());
				dialog.PutControl(fpc);
				dialog.Text = resources.GetString("FaxOutText");
				dialog.ResizeForm();
			}
			catch (Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
			}
		}
	}
}