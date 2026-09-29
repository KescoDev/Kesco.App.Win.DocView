using Kesco.Lib.Win.ExtraLog;

using System;
using System.Globalization;
using System.Runtime.Remoting.Metadata.W3cXsd2001;
using System.Security;
using System.Threading;
using System.Windows.Forms;

namespace Kesco.App.Win.DocView
{
	/// <summary>
	///   Start class
	/// </summary>
	public class Program
	{
		private static int depth = 0;//для отладки глубины вызовов DoEvents
		#region single instance vars
		public static Lib.Win.SingleInstance.SingleInstanceHandler InstanceHandler; // класс проверки на запуск архива
		internal const string MutexName = "DocView.EXE";//не менять! имя мьютекса для синхронизации
		internal const string HideFormText = "DocViewReciver";//не менять! идентификатор hideform для синхронизации
		#endregion

		public static ApplicationContext docViewContext;
		public static Forms.HideForm hide;
		internal static Forms.SplashForm splash;
		internal static Forms.MainFormDialog MainFormDialog;
		internal static string[] _arguments;

		/// <summary>
		///   The main entry point for the application.
		/// </summary>
		[STAThread]
		public static void Main(string[] arguments)
		{
			_arguments = arguments;

			try
			{
				if (!CheckSingleInstance())//проверка на единственность
				{
					return;
				}

				if(TryExitCheck(arguments))
				{
					LaunchApp(arguments);
				}
			}
			catch(SecurityException)
			{
				MessageBox.Show(@"This application must be run from a secure location, such as a local disk.");
			}
			catch(Exception ex)
			{
				Lib.Win.Data.Env.WriteToLog(ex);
				Forms.MainFormDialog.ErrorMessage(AppEnvironment.StringResources.GetString("Main.Error2") + "\n" + ex.Message);
			}
		}

		#region CheckSingleInstance
		private static bool CheckSingleInstance()
		{
			// Init and load options
			InstanceHandler = new Lib.Win.SingleInstance.SingleInstanceHandler();

			if (InstanceHandler.IsCreated(MutexName))// "DocView.EXE" -- имя мьютекса
			{
				string str1 = System.Environment.CommandLine;
				string text = " ";

				if (str1.StartsWith("\""))
				{
					text = str1.Substring(str1.IndexOf('"', 1) + 1).Trim();
				}
				else if (str1.IndexOf(' ') > 0)
				{
					text = str1.Substring(str1.IndexOf(' ')).Trim();
				}

				if (text.Length == 0)
				{
					text = " ";
				}

				try
				{
					IntPtr hWnd = Lib.Win.Document.Win32.User32.FindWindow(null, HideFormText);// "DocViewReciver" -- идентификатор HideForm

					if (hWnd != IntPtr.Zero)
					{
						int processID = 0;
						Lib.Win.Document.Win32.User32.GetWindowThreadProcessId(hWnd, ref processID);

						if (processID > 0)
						{
							Lib.Win.Document.Win32.User32.AllowSetForegroundWindow(processID);
							Lib.Win.Document.Win32.User32.SetForegroundWindow(hWnd);
						}

						int result = Forms.HideForm.SendMessage(hWnd, text);

						if (result < 1)
						{
							Forms.MainFormDialog.ErrorMessage(
								AppEnvironment.StringResources.GetString("Main.Message"),
								AppEnvironment.StringResources.GetString("Warning"));
						}
					}

					return false;
				}
				catch (Exception ex)
				{
					Lib.Win.Data.Env.WriteToLog(ex);
					Forms.MainFormDialog.ErrorMessage(ex.Message, AppEnvironment.StringResources.GetString("Main.Error1"));

					return false;
				}
			}

			return true;
		}
		#endregion

		#region Launch
		private static void LaunchApp(string[] arguments)
		{
			if (System.Environment.OSVersion.Version.Major > 5)
			{
				Lib.Win.Document.Win32.User32.SetProcessDPIAware();
			}

			//Application.EnableVisualStyles();
			hide = new Forms.HideForm();
			hide.Show();

			if (!Forms.MainFormDialog.toTray)
			{
				splash = new Forms.SplashForm();
				splash.Show();
			}

			//Application.DoEvents();
			ConsoleLogger.DoEventsConsoled("Program", "LaunchApp", ref depth);

			TurnOnLogging();
			SetConnectionString();
			SetLanguage();
#if (DEBUG)
			GuiConsole.CreateConsole();
#endif
			SetContextAndRunApp();
		}

		private static void TurnOnLogging()
		{
			bool switchOnLocalLogger = false;

			// Включение локального логирования по запуску приложения с аргументом либо флагу локального логирования
#if AdvancedLogging
					switchOnLocalLogger = true;
#else
			if (_arguments.Length > 0 && _arguments[0].ToLower() == "/logger")
			{
				switchOnLocalLogger = true;
			}
#endif

			// Init Environment
			AppEnvironment.Init(switchOnLocalLogger);
		}

		private static void SetConnectionString()
		{
			var root = new Lib.Win.Options.Root();

			Lib.Win.Document.DocumentEnvironment.ConnectionStringUser = root.OptionForced<string>("DS_user").Value as string;

			// init connection strings
			AppEnvironment.ConnectionStringDocument = root.OptionForced<string>("DS_doc").Value as string;
			AppEnvironment.ConnectionStringPersons = root.OptionForced<string>("DS_person").Value as string;
			AppEnvironment.ConnectionStringAccounting = root.OptionForced<string>("DS_buh").Value as string;

			// Инициализация репозитория
			if (AppEnvironment.IsConnected)
			{
				Kesco.Lib.Win.Data.Repository.DocumentRepository.Init(Lib.Win.Document.DocumentEnvironment.ConnectionStringDocument);
			}
		}

		private static void SetLanguage()
		{
			if (AppEnvironment.IsConnected)
			{
				string curLang = AppEnvironment.LangData.GetEmployeeLanguage();

				if (String.IsNullOrEmpty(curLang))
				{
					curLang = AppEnvironment.CurEmp.Language;
				}

				if (!String.IsNullOrEmpty(curLang))
				{
					CultureInfo testCulture = null;

					try
					{
						// попытка загрузки языка сотрудника
						testCulture = new CultureInfo(curLang);
					}
					catch
					{
						// провалилась
						testCulture = null;
					}

					AppEnvironment.CurCultureInfo = testCulture ?? CultureInfo.CurrentCulture;

					if (splash != null)
					{
						splash.ReloadUI();
					}
				}
			}
		}

		private static void SetContextAndRunApp()
		{
			try
			{
				MainFormDialog = new Forms.MainFormDialog();
				Console.WriteLine("{0}: Start", DateTime.Now.ToString("HH:mm:ss fff"));

				if (Forms.MainFormDialog.toTray)
				{
					MainFormDialog.WindowState = FormWindowState.Minimized;
					MainFormDialog.ShowInTaskbar = false;
				}

				docViewContext = new ApplicationContext(MainFormDialog);

				// Сохранение контекста
				Lib.Win.Document.DocumentEnvironment.UIThreadSynchronizationContext = SynchronizationContext.Current;
				Application.Run(docViewContext);
			}
			catch (Exception ex)
			{
				if (splash != null)
				{
					splash.Close();
					splash = null;
				}

				Lib.Win.Data.Env.WriteToLog(ex);
				Forms.MainFormDialog.ErrorMessage(ex.Message, AppEnvironment.StringResources.GetString("Main.Error1"));

				return;
			}
			finally
			{
				hide.Close();

				try
				{
					if (MainFormDialog != null)
					{
						MainFormDialog.notifyIcon.Visible = false;
					}
				}
				catch { }
			}
		}
		#endregion

		#region AnalyzeArgs
		public static bool TryExitCheck(string[] args)
		{
			if(args.Length > 0)
			{
				switch(args[0].ToLower())
				{
					case "/exit":
						return false;

					case "/tray":
						Forms.MainFormDialog.toTray = true;
						break;
				}
			}

			return true;
		}

		public static string BuildArgsString(string[] argsArray)//сбор аргументов в строку с разделителем "пробел" и заменой адреса на короткий
		{
			string argsString = "";

			if(argsArray.Length > 0)
			{
				argsString = argsArray[0];

				for(int i = 1; i < argsArray.Length; i++)
					argsString += " " + argsArray[i];

				argsString = Lib.Win.Document.TextProcessor.ReplaceKesco(argsString);
			}

			return argsString;
		}
		#endregion
	}
}