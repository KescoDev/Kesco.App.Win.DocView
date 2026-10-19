using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное немодальное уведомление, однократно подключаемое к реальной сборке приложения и освобождаемое при завершении.</summary>
public sealed class SqlErrorNotificationPresenter : IDisposable
{
    private readonly Window owner;
    private readonly ISqlDiagnosticNotifications source;
    private readonly Func<string> locale;
    private readonly object gate = new();
    private readonly Queue<AdmittedSqlDiagnostic> pending = new();
    private DispatcherOperation? delivery;
    private Window? notification;
    private TextBlock? message;
    private bool disposed;
    /// <summary>Переполнение ограниченной ожидающей очереди интерфейса, независимо наблюдаемое сборкой зависимостей.</summary>
    public long DroppedCount { get; private set; }
    /// <summary>Создаётся в Dispatcher владельца; получает только допущенные защищённые снимки.</summary>
    public SqlErrorNotificationPresenter(Window owner, ISqlDiagnosticNotifications source, Func<string>? locale = null)
    {
        owner.Dispatcher.VerifyAccess(); this.owner = owner; this.source = source; this.locale = locale ?? (() => "RU");
        source.Notification += Receive; owner.Closed += OwnerClosed; owner.IsVisibleChanged += OwnerVisibilityChanged;
    }
    private void Receive(AdmittedSqlDiagnostic value)
    {
        lock (gate)
        {
            if (disposed) return;
            if (pending.Count >= 64) { DroppedCount++; return; }
            pending.Enqueue(value);
            delivery ??= owner.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Deliver));
        }
    }
    private void Deliver()
    {
        owner.Dispatcher.VerifyAccess();
        lock (gate)
        {
            delivery = null;
            if (disposed || !owner.IsVisible) return;
            while (pending.TryDequeue(out var value)) Show(value);
        }
    }
    private void Show(AdmittedSqlDiagnostic value)
    {
        string language = locale().ToUpperInvariant(); var item = value.Diagnostic;
        string heading = (language, item.Kind) switch
        {
            ("EN", SqlDiagnosticKind.Connection) => "Could not connect to the database",
            ("EN", SqlDiagnosticKind.Timeout) => "Database operation timed out",
            ("EN", _) => "Database command failed",
            ("ET", SqlDiagnosticKind.Connection) => "Andmebaasiga ühendamine ebaõnnestus",
            ("ET", SqlDiagnosticKind.Timeout) => "Andmebaasi toimingu ajalõpp",
            ("ET", _) => "Andmebaasi käsu viga",
            (_, SqlDiagnosticKind.Connection) => "Не удалось подключиться к базе данных",
            (_, SqlDiagnosticKind.Timeout) => "Истекло время ожидания операции с базой данных",
            _ => "Ошибка выполнения команды базы данных"
        };
        if (notification is null)
        {
            message = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12) };
            AutomationProperties.SetAutomationId(message, "SqlErrors.Message");
            var close = new Button { Content = language == "EN" ? "Close" : language == "ET" ? "Sulge" : "Закрыть", MinWidth = 90, Margin = new Thickness(12) };
            AutomationProperties.SetAutomationId(close, "SqlErrors.Close");
            var layout = new StackPanel(); layout.Children.Add(new ScrollViewer { Content = message, MaxHeight = 240, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); layout.Children.Add(close);
            notification = new Window { Owner = owner, Width = 520, SizeToContent = SizeToContent.Height, Content = layout,
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, MaxHeight = 400 };
            AutomationProperties.SetAutomationId(notification, "SqlErrors.Window");
            close.Click += (_, _) => notification?.Close();
            notification.Closed += (_, _) => { notification = null; message = null; };
            notification.Show();
        }
        notification.Title = heading;
        message!.Text = $"{heading}\n{item.DatabaseKey} • {item.Operation} • {item.Number}/{item.State}/{item.Severity}\n{item.Reason}";
        AutomationProperties.SetName(message, message.Text);
    }
    private void OwnerClosed(object? sender, EventArgs args) => Dispose();
    private void OwnerVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        lock (gate)
            if (!disposed && owner.IsVisible && pending.Count != 0)
                delivery ??= owner.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Deliver));
    }
    /// <summary>Dispatcher владельца отменяет ожидающие операции и закрывает только собственное уведомление.</summary>
    public void Dispose()
    {
        owner.Dispatcher.VerifyAccess();
        lock (gate)
        {
            if (disposed) return; disposed = true; source.Notification -= Receive; owner.Closed -= OwnerClosed; owner.IsVisibleChanged -= OwnerVisibilityChanged;
            delivery?.Abort(); delivery = null; pending.Clear(); notification?.Close(); notification = null; message = null;
        }
    }
}
