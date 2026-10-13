# B57-04 — точный UI handoff А

Б добавил `SignatureRefreshEventArgs57`, optional `refreshOverlay` в `DocumentSignaturePanelViewModel`, `DatabaseNotification.SignatureOverlay` и `PreviewViewModel.RefreshOverlaysAsync(scope, token)`.

Подтверждённые image-signature изменения нужно направить **в существующую root notification queue** как overlay-only invalidation. Не вызывать mutation повторно. Uncertain/failed попытки остаются обычной reconciliation, callback `refresh` совместим. Полный каталог/thumbnail preparation при снятии одного DB штампа не обновлять.

В `Program.cs`, в последнем аргументе `CreateSignaturePanel`, после существующего `openEmployee` delegate добавить named argument:

```csharp
refreshOverlay: scope => main!.PublishSignatureOverlay(scope)
```

В `MainWindow.Signatures.cs` добавить:

```csharp
internal void PublishSignatureOverlay(DocumentSignatureScope scope) =>
    notifications.Publish(new(DatabaseNotificationKind.Document, DocumentId: scope.DocumentId)
    { SignatureOverlay = scope });
```

В `MainWindow.Documents.cs`, **до** `editingResources.ReconcileAsync` и `copyEvents.Publish`, добавить ветку для чистого overlay-only batch:

```csharp
if (!batch.RequiresReconciliation && batch.Notifications.Count > 0 &&
    batch.Notifications.All(n => n.Kind == DatabaseNotificationKind.Document && n.SignatureOverlay is not null))
{
    var scopes = batch.Notifications.Select(n => n.SignatureOverlay!).DistinctBy(s => (s.DocumentId, s.ImageId)).ToArray();
    foreach (var scope in scopes)
    {
        token.ThrowIfCancellationRequested();
        if (model.Preview is { ContentContext: { } origin } preview &&
            preview.ContentDocumentId == scope.DocumentId && preview.SelectedImage?.ImageId == scope.ImageId)
            await preview.RefreshOverlaysAsync(scope with { Origin = origin }, token);
        foreach (var child in documentWindows.Values.ToArray())
            await child.RefreshOverlaysAsync(scope, token);
        // Для открытых picker previews применить такой же exact-document/image route
        // через принадлежащий А SearchDocumentPickerSurface. Не делать полный RefreshPreviewAsync.
    }
    return;
}
```

В `DocumentWindow.cs` добавить internal method, который применяет scope **текущего окна**, чтобы первоначальный origin mutation не служил авторизацией другого окна:

```csharp
internal Task<bool> RefreshOverlaysAsync(DocumentSignatureScope scope, CancellationToken token) =>
    closing ? Task.FromResult(false) : controller.Preview.RefreshOverlaysAsync(
        scope with { Origin = controller.Context }, token);
```

Смешанный batch с настоящей source/document invalidation всегда идёт прежним full route. Не фильтровать его до overlay-only. Для source IDs, отсутствующих в текущем preview, API возвращает false без IO. Для error после commit API показывает «Подпись изменена, обновление изображения не удалось»; это не повод повторить Remove. После успешного кадра `OverlayRevision` перезагружает активный signature snapshot в его существующем single consumer.

Чистые overlay события **не передавать** `copyEvents.Publish`/image source invalidation: файл не переписан, ревизия metadata прежняя. Они не должны сбрасывать sparse rotations/roots/base thumbnails или объявлять dirty draft внешне изменённым файлом. Protected editing host не читался и не изменялся. А проверить показ overlay в actual inline editor и конфликт активного dirty draft через существующую owner policy; обходить её нельзя.

Сейчас composition ещё передаёт прежний generic `PublishDocumentMutation`. Поэтому source/fixture API PASS не является завершённой UI интеграцией B57-04. После применения проверить actual displayed stamp disappearing, два окна, ROI/page/zoom/scroll, отсутствие thumbnail SQL/decode, смешанный batch и post-commit error. Root popup/wait ownership остаются у А. Остальной B57 пакет не ждёт этот handoff.
