using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Наблюдаемый жизненный цикл собственных представлений подтверждения и правки папки; все вызовы принадлежат контексту представления.</summary>
/// <remarks>One operation owns its write task. Dispose cancels and drains it; the folder controller then reconciles state.</remarks>
public interface IFolderOperation : INotifyPropertyChanged, IAsyncDisposable
{
    /// <summary>Выполняется одна запись; повторное подтверждение не запускает вторую.</summary>
    bool IsBusy { get; }
    /// <summary>Запись с неизвестным исходом или отказом требует свежей рабочей области перед следующей попыткой.</summary>
    bool RequiresRefresh { get; }
    /// <summary>Представление может закрыться, поскольку подтверждённая операция завершена.</summary>
    bool IsComplete { get; }
    /// <summary>Безопасное состояние в самом окне без исходных сообщений драйвера и частных данных.</summary>
    string Error { get; }
}
