using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Reusable C# document visual: source variant strip above navigation, thumbnail lane beside the image/browser.</summary>
/// <remarks>Main and separate document windows borrow their independent preview/controller and own this surface.
/// Views forward actions to portable MVC controllers, copy only displayed frames into frozen WPF images and retain
/// normalized window-local scroll. No SQL, file decode or form-save rule occurs here. Programmatic virtualization
/// applies to variants and pages; form/browser resources are created only on explicit electronic selection.
/// Close drains thumbnails/forms and detaches events before the owning window disposes its preview lease.</remarks>
internal sealed class DocumentContentSurface:DockPanel,IAsyncDisposable
{
    private readonly PreviewViewModel preview;
    private readonly ILogger logger;
    private readonly ListBox variants=new(){Height=36,BorderThickness=new Thickness(0),SelectionMode=SelectionMode.Single};
    private readonly Image page=new(){Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top};
    private readonly ScrollViewer scroll;
    private readonly TextBlock status=new(){Padding=new Thickness(4),TextWrapping=TextWrapping.Wrap};
    private readonly TextBox number=new(){Width=48,MaxLength=10,VerticalContentAlignment=VerticalAlignment.Center};
    private readonly List<Button> commands=[];
    private readonly ThumbnailLane thumbnails;
    private readonly Grid imageArea=new();
    private readonly ContentControl web=new();
    private readonly Button? requestCopy;
    private readonly ElectronicFormController? electronic;
    private PageFrame? displayed;
    private IReadOnlyList<DocumentContentVariant>? displayedVariants;
    private DispatcherOperation? restoreScroll;
    private bool updating,closing,capturingScroll;
    private Task? disposal;

    internal DocumentContentSurface(PreviewViewModel preview,ILogger logger,ElectronicFormNavigationService? forms=null,
        IReadOnlySet<string>? origins=null,Uri? fallback=null,bool mainWindow=false)
    {
        this.preview=preview;this.logger=logger;Background=SystemColors.ControlBrush;Margin=new Thickness(2);
        AutomationProperties.SetAutomationId(this,"Preview.Surface");AutomationProperties.SetAutomationId(variants,"Preview.Variants");
        variants.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);
        variants.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(variants,true);VirtualizingPanel.SetVirtualizationMode(variants,VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(variants,new VirtualizationCacheLength(0));
        var factory=new FrameworkElementFactory(typeof(VirtualizingStackPanel));factory.SetValue(VirtualizingStackPanel.OrientationProperty,Orientation.Horizontal);
        variants.ItemsPanel=new ItemsPanelTemplate(factory);variants.DisplayMemberPath=nameof(VariantCaption.Caption);
        var variantStyle=new Style(typeof(ListBoxItem));variantStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,new System.Windows.Data.Binding(nameof(VariantCaption.AutomationId))));
        variants.ItemContainerStyle=variantStyle;
        variants.SelectionChanged+=async(_,_)=>
        {
            if(updating||closing||variants.SelectedItem is not VariantCaption selected)return;
            CaptureScroll();await RunAsync(()=>preview.SelectVariantAsync(selected.Variant.Key));
        };
        SetDock(variants,Dock.Top);Children.Add(variants);
        var toolbar=new WrapPanel{Margin=new Thickness(0,2,0,2)};
        Button Add(string caption,string id,Func<Task> action)
        {
            var button=new Button{Content=CommandContent(caption,id),ToolTip=caption,Padding=new Thickness(5,2,5,2),Margin=new Thickness(0,0,2,0)};
            AutomationProperties.SetAutomationId(button,id);AutomationProperties.SetName(button,caption);
            button.Click+=async(_,_)=>await RunAsync(action);commands.Add(button);toolbar.Children.Add(button);return button;
        }
        Add("Первая страница","Preview.First",()=>preview.GoToBoundaryAsync(false));
        Add("Предыдущая страница","Preview.Previous",()=>preview.ChangePageAsync(-1));
        AutomationProperties.SetAutomationId(number,"Preview.PageNumber");AutomationProperties.SetName(number,"Номер страницы");toolbar.Children.Add(number);
        number.PreviewKeyDown+=async(_,args)=>{if(args.Key==Key.Enter){args.Handled=true;await RunAsync(()=>preview.GoToPageAsync(number.Text));}};
        Add("Перейти","Preview.Go",()=>preview.GoToPageAsync(number.Text));
        Add("Следующая страница","Preview.Next",()=>preview.ChangePageAsync(1));
        Add("Последняя страница","Preview.Last",()=>preview.GoToBoundaryAsync(true));
        Add("Повернуть","Preview.Rotate",preview.RotateAsync);Add("−","Preview.ZoomOut",()=>preview.ZoomAsync(-1));Add("+","Preview.ZoomIn",()=>preview.ZoomAsync(1));
        if(preview.CanRequestCopy)
        {
            requestCopy=new(){Content="Запросить копию",Margin=new Thickness(2),ToolTip="Явный запрос копии в настроенный архив; ожидание по событиям."};
            AutomationProperties.SetAutomationId(requestCopy,"Preview.RequestCopy");toolbar.Children.Add(requestCopy);
            requestCopy.Click+=async(_,_)=>await RunAsync(()=>preview.RequestArchiveCopyAsync());
        }
        SetDock(toolbar,Dock.Top);Children.Add(toolbar);
        AutomationProperties.SetAutomationId(status,"Preview.Status");SetDock(status,Dock.Bottom);Children.Add(status);
        imageArea.ColumnDefinitions.Add(new(){Width=new GridLength(124)});imageArea.ColumnDefinitions.Add(new(){Width=new GridLength(5)});
        imageArea.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        thumbnails=new(preview,logger);imageArea.Children.Add(thumbnails);
        var splitter=new GridSplitter{Width=5,HorizontalAlignment=HorizontalAlignment.Stretch,ResizeDirection=GridResizeDirection.Columns,
            ResizeBehavior=GridResizeBehavior.PreviousAndNext,ShowsPreview=true,Background=SystemColors.ControlDarkBrush};
        Grid.SetColumn(splitter,1);imageArea.Children.Add(splitter);
        scroll=new(){Content=page,Background=Brushes.WhiteSmoke,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        AutomationProperties.SetAutomationId(page,"Preview.Page");AutomationProperties.SetAutomationId(scroll,"Preview.ImageViewport");
        scroll.ScrollChanged+=(_,args)=>{if(capturingScroll&&(args.HorizontalChange!=0||args.VerticalChange!=0))CaptureScroll();};
        scroll.SizeChanged+=(_,_)=>UpdateWidth();Grid.SetColumn(scroll,2);imageArea.Children.Add(scroll);
        var body=new Grid();body.Children.Add(imageArea);body.Children.Add(web);Children.Add(body);
        if(forms is not null&&origins is not null)
        {
            var display=new ElectronicFormDisplay(web,Path.Combine(AppContext.BaseDirectory,"BrowserHost","DocView.Browser.Host.exe"),origins,logger);
            electronic=new(preview,forms,display,async action=>await(await Dispatcher.InvokeAsync(action)),origins,fallback,mainWindow,logger);
            electronic.PropertyChanged+=Changed;
        }
        preview.PropertyChanged+=Changed;Render();
    }
    private static object CommandContent(string caption,string id)
    {
        var icon=CommandIcons.Create(id);if(icon is null)return caption;
        var panel=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(icon);
        panel.Children.Add(new TextBlock{Text=caption,VerticalAlignment=VerticalAlignment.Center});return panel;
    }
    private void Changed(object? sender,PropertyChangedEventArgs args){if(!closing)Render();}
    /// <summary>Renders already-authorized state only; catalog/variant changes never construct all page visuals.</summary>
    internal void Render()
    {
        if(closing)return;Dispatcher.VerifyAccess();updating=true;
        try
        {
            if(!ReferenceEquals(displayedVariants,preview.Variants))
            {displayedVariants=preview.Variants;variants.ItemsSource=displayedVariants.Select(x=>new VariantCaption(x)).ToArray();}
            variants.SelectedItem=variants.Items.Cast<VariantCaption>().FirstOrDefault(x=>x.Variant.Key==preview.SelectedVariant);
            variants.IsEnabled=!preview.IsContentBusy&&!preview.IsTransitionBusy;
            bool isWeb=preview.SelectedVariant is {Kind:ContentVariantKind.ElectronicData}&&!preview.IsContentBusy;
            web.Visibility=isWeb?Visibility.Visible:Visibility.Collapsed;imageArea.Visibility=isWeb?Visibility.Collapsed:Visibility.Visible;
            status.Text=string.Join(" · ",new[]{preview.ContentStatus,preview.CopyStatus,isWeb?(electronic?.Status??"Браузерный адаптер недоступен."):preview.Status}.Where(x=>!string.IsNullOrWhiteSpace(x)));
            if(requestCopy is not null)requestCopy.IsEnabled=!preview.IsCopyBusy&&!preview.IsContentBusy&&!preview.IsTransitionBusy&&preview.SelectedImage is not null;
            var frame=preview.Frame;bool ready=!preview.IsBusy&&!preview.IsContentBusy&&!preview.IsTransitionBusy&&frame is not null;
            foreach(var command in commands)command.IsEnabled=ready;number.IsEnabled=ready;
            commands[0].IsEnabled=commands[1].IsEnabled=ready&&preview.PageIndex>0;
            commands[3].IsEnabled=commands[4].IsEnabled=ready&&preview.PageIndex+1<frame!.PageCount;
            commands[6].IsEnabled=ready&&preview.Resolution>800;commands[7].IsEnabled=ready&&preview.Resolution<3200;
            if(!ReferenceEquals(displayed,frame))
            {
                restoreScroll?.Abort();capturingScroll=false;displayed=frame;
                if(frame is null)page.Source=null;
                else
                {
                    number.Text=(preview.PageIndex+1).ToString(CultureInfo.InvariantCulture);
                    var bitmap=BitmapSource.Create(frame.Width,frame.Height,96,96,PixelFormats.Bgra32,null,frame.Pixels,frame.Width*4);
                    bitmap.Freeze();page.Source=bitmap;UpdateWidth();var target=preview.ScrollPosition;
                    // One owned deferred layout action per displayed frame; superseded frames abort it before applying.
                    restoreScroll=Dispatcher.InvokeAsync(()=>
                    {
                        if(closing||!ReferenceEquals(displayed,frame))return;
                        scroll.ScrollToHorizontalOffset(target.Horizontal*scroll.ScrollableWidth);
                        scroll.ScrollToVerticalOffset(target.Vertical*scroll.ScrollableHeight);capturingScroll=true;
                    },DispatcherPriority.Background);
                }
            }
            UpdateWidth();thumbnails.Update();
        }
        finally{updating=false;}
    }
    private static string Caption(DocumentContentVariant variant)
    {
        if(variant.Image is not {} image)return "Электронная форма";
        return string.Join(" · ",new[]{variant.IsMain?"Основное":"Версия",image.IsPrinted?image.PrintedFormName:"",
            image.HasOriginal?"оригинал":"",image.Format,image.SavedAt.ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture)}.Where(x=>x.Length>0));
    }
    private void CaptureScroll()
    {
        if(!capturingScroll||preview.Frame is null)return;
        preview.CaptureScroll(new(scroll.ScrollableWidth>0?Math.Clamp(scroll.HorizontalOffset/scroll.ScrollableWidth,0,1):0,
            scroll.ScrollableHeight>0?Math.Clamp(scroll.VerticalOffset/scroll.ScrollableHeight,0,1):0));
    }
    private void UpdateWidth(){if(preview.Frame is {} frame)page.Width=Math.Min(frame.Width,Math.Max(100,scroll.ActualWidth-24))*preview.Resolution/1600d;}
    private async Task RunAsync(Func<Task> action)
    {
        if(closing)return;
        try{await action();}catch(Exception error){logger.LogWarning("Document surface action failed: {ExceptionType}",error.GetType().Name);status.Text="Не удалось выполнить действие просмотра.";}
    }
    /// <summary>Stops input, browser and thumbnail producers; owner then releases its portable preview/session lease.</summary>
    public ValueTask DisposeAsync()
    {
        Dispatcher.VerifyAccess();if(disposal is not null)return new(disposal);
        closing=true;IsEnabled=false;restoreScroll?.Abort();preview.PropertyChanged-=Changed;
        if(electronic is not null)electronic.PropertyChanged-=Changed;
        return new(disposal=CloseAsync());
    }
    private async Task CloseAsync(){try{if(electronic is not null)await electronic.DisposeAsync();}finally{await thumbnails.DisposeAsync();page.Source=null;variants.ItemsSource=null;}}
    /// <summary>Cheap bounded metadata wrapper; caption formatting occurs only when a realized item requests it.</summary>
    private sealed record VariantCaption(DocumentContentVariant Variant)
    {public string Caption=>DocumentContentSurface.Caption(Variant);public string AutomationId=>$"Preview.Variant.{Variant.Key.Kind}.{Variant.Key.Value}";}
}
