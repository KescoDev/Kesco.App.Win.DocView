using System.ComponentModel;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Собственное окно выбора обратного вызова с отменой прежней порции и окончательной повторной проверкой источника.</summary>
public sealed class LegacyLaunchChoiceViewModel(Func<int,CancellationToken,Task<LegacyLaunchChoicePage>> read,
    Func<LegacyLaunchCandidate,CancellationToken,Task<bool>> revalidate,bool allowNew,bool allowElectronicForm) : INotifyPropertyChanged,IAsyncDisposable
{
    private readonly LatestOperation page=new(),acceptance=new();
    private long revision;
    private bool closed;
    /// <summary>Только текущая явная порция.</summary>
    public IReadOnlyList<LegacyLaunchCandidate> Items{get;private set;}=[];
    /// <summary>Начало порции с отсчётом от нуля.</summary>
    public int Offset{get;private set;}
    /// <summary>Опережающая проверка поставщика.</summary>
    public bool HasMore{get;private set;}
    /// <summary>Выполняется одна из собственных операций.</summary>
    public bool IsBusy{get;private set;}
    /// <summary>Исходный выбор New в CheckSimilar; не создание документа.</summary>
    public bool AllowNew=>allowNew;
    /// <summary>Идентификатор текущей порции, выбранный пользователем.</summary>
    public int? SelectedId{get;private set;}
    /// <summary>Видимое безопасное статическое состояние.</summary>
    public string Status{get;private set;}="";
    /// <summary>Исходная проверка ReturnEform и принадлежность текущей собственной порции.</summary>
    public bool CanAccept=>!closed&&!IsBusy&&Items.Any(x=>x.DocumentId==SelectedId &&(allowElectronicForm||!x.HasElectronicForm));
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Заменяет одну порцию, делая недействительными все прежние выделения и принятия.</summary>
    public Task LoadAsync(int offset,CancellationToken token=default)
    {
        if(closed||offset<0||offset%100!=0)return Task.CompletedTask;
        revision++;acceptance.Cancel();SelectedId=null;Items=[];HasMore=false;Status="Загрузка документов…";Changed();
        return page.RunAsync(ct=>read(offset,ct),result=>
        {
            if(result.Items.Count>100||result.Items.Any(x=>x.DocumentId<=0)||result.Items.Select(x=>x.DocumentId).Distinct().Count()!=result.Items.Count)
                throw new InvalidDataException("Invalid callback choice page.");
            Items=result.Items;Offset=offset;HasMore=result.HasMore;Status=Items.Count==0?"Документы не найдены.":"";Changed();
        },_=>{Status="Не удалось прочитать документы. Повторите загрузку.";Changed();},busy=>{IsBusy=busy;Changed();},token);
    }
    /// <summary>Не выбирает чужой или внестраничный идентификатор и не сохраняет прежнее ожидающее принятие.</summary>
    public void Select(int? id)
    {revision++;acceptance.Cancel();SelectedId=!closed&&!IsBusy&&Items.Any(x=>x.DocumentId==id)?id:null;Changed();}
    /// <summary>Одно явное принятие; отзыв прав или смена текущей порции не возвращают устаревший идентификатор обратного вызова.</summary>
    public async Task<int?> AcceptAsync(CancellationToken token=default)
    {
        if(!CanAccept)return null;
        var candidate=Items.Single(x=>x.DocumentId==SelectedId);long expected=revision;bool valid=false;
        await acceptance.RunAsync(ct=>revalidate(candidate,ct),result=>{if(expected==revision)valid=result;},
            _=>{Status="Не удалось подтвердить выбор документа.";Changed();},busy=>{IsBusy=busy;Changed();},token);
        if(closed||token.IsCancellationRequested||expected!=revision||!valid)return null;
        return candidate.DocumentId;
    }
    private void Changed(){if(!closed)PropertyChanged?.Invoke(this,new(null));}
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {if(closed)return;closed=true;revision++;page.Cancel();acceptance.Cancel();await Task.WhenAll(page.DisposeAsync().AsTask(),acceptance.DisposeAsync().AsTask());PropertyChanged=null;}
}
