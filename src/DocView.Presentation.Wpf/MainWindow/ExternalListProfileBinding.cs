using System.ComponentModel;
using System.IO;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Владеет асинхронными загрузкой и сохранением локального профиля и пассивными подписками таблицы без действий над документами и SQL.</summary>
internal sealed class ExternalListProfileBinding(IExternalListProfileStore? store, LegacyWorkspaceContext context, ILogger? logger = null) : IAsyncDisposable
{
    private readonly ILogger log = logger ?? NullLogger.Instance;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<ExternalListProfile> pending = Channel.CreateBounded<ExternalListProfile>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly List<(DataGridColumn Column, DependencyPropertyDescriptor Descriptor)> subscriptions = [];
    private DataGrid? grid;
    private string[] keys = [];
    private Task? initialization, consumer, disposal;
    private bool closed, applying;
    internal Task InitializeAsync(DataGrid view, string[] fields)
    {
        if (closed) return Task.CompletedTask;
        return initialization ??= InitializeCoreAsync(view, fields);
    }
    private async Task InitializeCoreAsync(DataGrid view, string[] fields)
    {
        grid = view; keys = fields;
        var defaults = view.Columns.Select(column => (Column: column, column.Width, column.DisplayIndex, column.Visibility)).ToArray();
        bool repairFields = false;
        if (fields.Length != view.Columns.Count) throw new InvalidOperationException("External column identity mismatch.");
        try
        {
            var profile = store is null ? null : await store.ReadAsync(context, lifetime.Token);
            if (closed) return;
            if (profile is not null)
            {
                profile.Validate();
                if (profile.Columns.Count != keys.Length || !profile.Columns.Select(column => column.Key).ToHashSet().SetEquals(keys)) throw new InvalidDataException("External profile fields changed.");
                applying = true;
                foreach (var column in profile.Columns.OrderBy(column => column.Position))
                {
                    var target = view.Columns[Array.IndexOf(keys, column.Key)];
                    target.Width = column.Width; target.DisplayIndex = column.Position; target.Visibility = column.Visible ? Visibility.Visible : Visibility.Collapsed;
                }
                applying = false;
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
        catch (InvalidDataException error) { applying = false; repairFields = true; log.LogWarning(error, "External {Context} profile reset to current file columns", context); }
        catch (Exception error) { applying = false; try { log.LogWarning(error, "External {Context} profile load failed", context); } catch { } }
        if (closed) return;
        consumer = store is null ? Task.CompletedTask : SaveAsync();
        if (repairFields) Capture();
        view.ColumnReordered += Reordered;
        foreach (var column in view.Columns)
        {
            foreach (var property in new[] { DataGridColumn.WidthProperty, DataGridColumn.VisibilityProperty })
            {
                var descriptor = DependencyPropertyDescriptor.FromProperty(property, typeof(DataGridColumn));
                descriptor.AddValueChanged(column, ColumnChanged); subscriptions.Add((column, descriptor));
            }
        }
        DocumentColumnHeaderMenu60.Install(view, column => column.SortMemberPath == "FullPath", Capture, () =>
        {
            applying = true;
            try
            {
                foreach (var value in defaults.OrderBy(value => value.DisplayIndex))
                { value.Column.Width = value.Width; value.Column.DisplayIndex = value.DisplayIndex; value.Column.Visibility = value.Visibility; }
            }
            finally { applying = false; }
            Capture();
        }, () => !closed);
    }
    private void Reordered(object? sender, DataGridColumnEventArgs args) => Capture();
    private void ColumnChanged(object? sender, EventArgs args) => Capture();
    private void Capture()
    {
        if (closed || applying || grid is null) return;
        var columns = grid.Columns.Select((column, index) => new ExternalListColumn(keys[index], column.DisplayIndex,
            Math.Clamp(column.Width.IsAbsolute ? column.Width.Value : double.IsFinite(column.ActualWidth) && column.ActualWidth > 0 ? column.ActualWidth : 120, 35, 2000), column.Visibility == Visibility.Visible)).ToArray();
        var profile = new ExternalListProfile(context, columns); profile.Validate(); pending.Writer.TryWrite(profile);
    }
    private async Task SaveAsync()
    {
        try
        {
            await foreach (var profile in pending.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                try { await store!.WriteAsync(profile, lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { break; }
                catch (Exception error) { try { log.LogWarning(error, "External {Context} profile save failed", context); } catch { } }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        closed = true; pending.Writer.TryComplete(); lifetime.CancelAfter(TimeSpan.FromSeconds(6));
        if (initialization is not null) await initialization;
        if (consumer is not null) await consumer;
        if (grid is not null) grid.ColumnReordered -= Reordered;
        foreach (var (column, descriptor) in subscriptions) descriptor.RemoveValueChanged(column, ColumnChanged);
        lifetime.Dispose();
    }
}
