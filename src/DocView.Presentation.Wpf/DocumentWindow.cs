using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Owned standalone document View replacing SubFormDialog's content region with the same reusable C# surface.</summary>
/// <remarks>Owner deduplicates by exact context/ID and closes all children before the shared registry.
/// Each child owns a fresh portable controller/viewport and an optional local file observer; database services and
/// renderer registry are borrowed. Main's notification queue serializes external refresh, no additional timer.
/// Closing cancels/drains loaded work, browser, thumbnails and lease before actual HWND closure. Full InfoGrid
/// message composition/source polish is tracked separately; this window does not claim stage GUI acceptance.</remarks>
internal sealed class DocumentWindow:Window
{
    private readonly DocumentWindowController controller;
    private readonly DocumentContentSurface surface;
    private readonly TextBlock caption=new(){Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
    private readonly SelectedImageFileObserver? files;
    private readonly TaskCompletionSource completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ILogger logger;
    private Task initial=Task.CompletedTask;
    private bool closing,allowClose;
    internal DocumentSessionKey SessionKey=>new(controller.Context,controller.DocumentId);
    internal DocumentWindow(DocumentWindowController controller,ElectronicFormNavigationService? forms,WebFormConfiguration? configuration,
        ILogger logger,SelectedImageFileObserver? files=null)
    {
        this.controller=controller;this.logger=logger;this.files=files;
        Title=$"Документ {controller.DocumentId}";Width=1000;Height=700;MinWidth=600;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this,"Document.Window");AutomationProperties.SetAutomationId(caption,"Document.Caption");
        var root=new DockPanel();var toolbar=new StackPanel{Orientation=Orientation.Horizontal};
        var refresh=new Button{Content="Обновить (F5)",Margin=new Thickness(3)};AutomationProperties.SetAutomationId(refresh,"Document.Refresh");
        refresh.Click+=async(_,_)=>{if(!closing)await controller.RefreshAsync();};toolbar.Children.Add(refresh);DockPanel.SetDock(toolbar,Dock.Top);root.Children.Add(toolbar);
        DockPanel.SetDock(caption,Dock.Top);root.Children.Add(caption);
        surface=new(controller.Preview,logger,forms,configuration?.AllowedOrigins,configuration?.Fallback);root.Children.Add(surface);Content=root;
        controller.PropertyChanged+=Changed;controller.Preview.PropertyChanged+=Changed;
        Loaded+=async(_,_)=>{if(!closing){initial=controller.RefreshAsync();await initial;}};
        PreviewKeyDown+=async(_,args)=>{if(args.Key==Key.F5&&!closing){args.Handled=true;await controller.RefreshAsync();}};
        Closing+=OnClosing;Closed+=(_,_)=>completion.TrySetResult();Update();
    }
    internal Task RefreshAsync(CancellationToken token)=>closing?Task.CompletedTask:controller.RefreshAsync(token);
    private void Changed(object? sender,PropertyChangedEventArgs args){if(!closing)Update();}
    private void Update()
    {
        caption.Text=controller.Status.Length>0?controller.Status:controller.Details?.Title??"Загрузка документа…";
        files?.Select(controller.Preview.ContentContext,controller.Preview.SelectedImage);
    }
    internal async Task CloseOwnedAsync(){if(!closing)Close();await completion.Task;}
    private async void OnClosing(object? sender,CancelEventArgs args)
    {
        if(allowClose)return;args.Cancel=true;if(closing)return;closing=true;IsEnabled=false;
        var failures=new List<Exception>();
        try
        {
            if(files is not null)try{await files.DisposeAsync();}catch(Exception error){failures.Add(error);}
            try{await surface.DisposeAsync();}catch(Exception error){failures.Add(error);}
            try{await controller.DisposeAsync();}catch(Exception error){failures.Add(error);}
            try{await initial;}catch(Exception error){failures.Add(error);}
        }
        finally
        {
            controller.PropertyChanged-=Changed;controller.Preview.PropertyChanged-=Changed;
            if(failures.Count>0)
            {logger.LogWarning("Document window cleanup failed in {Count} owned operations",failures.Count);completion.TrySetException(new AggregateException(failures));}
            allowClose=true;Close();
        }
    }
}
