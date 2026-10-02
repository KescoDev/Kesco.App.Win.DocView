# B10.02/B10.03 — содержимое, копии, viewport и отдельные окна

Обязательное дополнение [migration-agent-plan](../migration-agent-plan.md#15-b10--полный-просмотр-варианты-копии-и-thumbnails).
Статус 03.10.2026: логика, source composition, tests/GUI и measurements выполнены
на локальном стенде; production gates явно открыты. Baseline cda8bc4. B10.01 worker/preview
сохраняется; full editor/signature writes относятся к B11/B12/B13.
Текущие реализованные ports и обязательные gaps:
[implementation progress и границы приёмки](document-content-progress.md).

## Проверенные исходные пути

1. DocumentModelBase.ItemsForView/ImagesForView/HasData и DocumentModel.MainImage
   различают данные, несколько изображений и main pointer. DocumentModel.AddForm/
   SubstructForm считает view consumers; FileSystemWatcher/UDP обновляет модель.
2. DocumentEnvironment.TuneDocumentModel → PutImageItemsToDocumentModel читает
   DocData main pointer и GetDocImages. Images ordered Сохранено DESC, ID DESC.
   Update хранит pages/size/format/printed ID/audit, mark-and-sweep удаляет исчезнувшие
   items. IsSelected=isMain может сбросить выбранную старую версию при refresh.
3. PutDataItemToDocumentModel → DocDataDALC.IsDataPresent читает existence в
   vwДокументыДанные, не изображение и не URL; HasDocLinks отдельно. Put1SItems
   зависит от типа, лиц, accounting connection и sent flags; это B18 integration,
   нельзя выдумывать accounting variant из самого наличия поля в документе.
4. DocControl.BuildVariantListItems: selected identity → main → Data → first.
   RecalcIconPlace группирует обычные images перед printed, Data перед accounting.
   В каждой image группе сохраняется исходный create-date/ID order. VariantListItem
   AdjustImageType различает main/original(storage ID != 0)/printed combinations;
   printed caption читается по КодПечатнойФормы. Original здесь означает хранилище
   бумажного оригинала, не доказательство формата TIFF или editable исходника.
5. DocControl.variant selection → PromptToSaveCurrentImage → cancel/reselect или
   ImageEditor.LoadImageModelUsingCacheAsync; Data → ShowHTMLDoc; IC/Scala → отдельный
   exportBrowser URL. Dirty guard проектируется теперь, активные writes — B12/B13.
   Portable IContentTransitionGuard получает captured origin/ID/from/to/revision,
   owner awaits одну latest transition до удаления старых pixels; Cancel/stale
   не заменяет variant. B10 policy read-only. B12 обязан подключить real editor
   save/discard/cancel и guard document navigation/owner close до вызова Clear;
   external revoke очищает опубликованные pixels немедленно, detached edits
   сохраняет/разрешает editor owner отдельно, без обхода авторизации.
6. DocumentEnvironment.GetFileNameFromData: configured local servers, metadata
   format, ID-derived directory/file; сначала random copy, затем remaining local.
   Нет загрузки произвольного filename из UI. ReloadDBImageFile при отсутствии
   local membership запускает DocImageCopy. Renderer/текущий ProcessPageRenderer
   уже поддерживает MissingFile fallback; прочие decode failures не маскируются.
7. DocControl.ShowHTMLDoc: type URL или SettingsURL, добавляет document ID/docview
   subscription и NoSign при предусмотренном layout. Сохранять смысл параметров
   через typed URI adapter, не глобальный string.Replace и не arbitrary URL.
   Полноценные form validation/save/callbacks исследуются вместе с B11/B13;
   preview страницы не считается полной реализацией формы.

Файлы legacy: Kesco.Lib.Win.Document/{DocumentEnvironment.cs,Components/
DocumentModel*.cs,Controls/DocControl.cs,Controls/DocViewImageEditor.cs,
Items/VarListItem/VarListItem.cs,Items/VarListItem/VariantType.cs}; DALC/Documents/
{DocImageDALC,DocDataDALC,PrintDataDALC}; отдельный DocumentImageEditor.ImageModel.
Устаревший App.Win.DocView.Items.VariantListItem с пятью enum значениями не является
актуальной моделью Lib.Win.Document.DocControl: не использовать его как полный контракт.

## SQL контракт и опасные side effects

- vwИзображенияДокументов и vwДокументыДанные ограничены vwКодыДокументов.
  Дополнительно требуется точный Work/Catalog/Found/DocumentNode/Shared read context.
- ИзображенияДокументов: ID/document/savedBy/savedAt/storage/storageAudit,
  format char(3), nullable printed-form ID, pages/size и modifiedBy/modifiedAt.
  Список не загружает file bytes, page rotations или logs для каждого variant.
- vwИзображенияДокументовСтраницы хранит one-based page rotation 0/90/180/270.
  Перечитывать только требуемую страницу, различать stored/view rotation.
- АрхивыИзображений + copy memberships дают local/network roots; проверять exact
  document/image before enumeration и вновь перед render/copy. LocalHost match
  не доказывает production IP locality; отдельная явно обозначенная stand policy.
- sp_АрхивыИзображенияДокумента проверяет authorized image, вызывает sp_GetIP и
  сортирует local desc/archive name. sp_АрхивыИзображенийЛокальные вызывает
  master.sp_GetIP И sp_ЗапускПредварительнойРепликации: это не read-only discovery.
- sp_ИзображенияДокументов_Copy проверяет local destination, cheapest relation;
  @Wait=0 ставит очередь; @Wait=1 может вызвать master.sp_FileSize/sp_CopyDocImage
  или WAITFOR каждые 3 секунды, затем fallback queue. >1000000 bytes уходит в queue.
  Missing master/native dependencies не воспроизводить new client polling.
  Разделить location read и explicit copy request; production side effects только
  через отдельный capability-enabled adapter, stand simulator — явный.
- Imported schema/columns/views/procs/triggers остаются неизменными. Проверки
  зависимостей — on-demand capability read, не full/column schema self-test в build.

## Порядок реализации всей логики

1. Domain: typed image/electronic/accounting identities, immutable image metadata
   revision, ordered content snapshot, default-selection policy, diagnostics.
   Отсутствие main pointer не скрывает другие изображения; форма не получает
   fictitious image ID. Original-storage/printed/main — независимые признаки.
2. Application: DocumentContentCatalog/use case через neutral reader; guarded
   exact-image page metadata, IArchiveLocationProvider и IArchiveCopyRequester
   отдельными ports. Bounded catalog 1024 entries, copies 16, finite deadlines,
   caller ownership/observed failures, no retry uncertain copy requests.
   Null unavailable отличается от empty authorized content и missing physical copy.
3. SQL: parameterized read-only catalog через DataAccess и DocumentReadSql для
   всех контекстов. Guarded copies/rotation reads не заменяют vw guards. Separate
   production copy adapter проверяет prerequisite capability до side effects;
   disabled/unavailable capability явно сообщается, не вызывает unknown master procs.
4. Infrastructure: ID-derived paths, local/network policy, bounded worker failover
   и file identity/size/format checks. Не загружать весь файл для заголовка/размера.
   Missing/corrupt/AccessDenied различаются. Existing main-preview port сохраняется;
   exact-image path не должен незаметно возвращать текущий main вместо выбранного.
5. Simulation: several versions/printed/data/no-main/missing/alternate-copy,
   external revoke/update, event completion/fault/cancel copy requester. Codec corpus
   используется для реального renderer, не для fake production discovery.
6. Application session registry: shared document lifetime с bounded consumers,
   independently cancellable view leases и отдельным viewport каждого окна.
   Не раздавать shared worker ownership одной View; последнее release дренирует
   ресурсы. Контексты авторизации не объединяются только по document ID.
7. Portable MVVM: content selection/refresh + exact-image preview, stale-generation
   rejection, per-view variant/page/zoom/scroll/rotation restoration. On external
   change сохранить доступный identity; удалённый/отозванный variant очищает pixels
   и выбирается явный fallback по source priority. Нет implicit read marks/writes.
8. Viewport scheduler: visible thumbnails first, bounded queue/concurrency,
   small explicit prefetch, cancellation offscreen и byte-budget LRU cache.
   Cache key включает document/image revision/page/rotation/resolution; revoke
   очищает published pixels. Scroll не создаёт 200 decoder tasks/visuals сразу.
9. WPF C# layout: variant strip над правым content surface, thumbnail lane рядом
   с image viewer, source toolbar/menu/page selector; separate owned document window
   для linked document, independent viewport. Existing tree/left DocGrid 25% intact.
   Virtualization, keyboard commands, busy/error/capability states обязательны.
   Отдельные окна: MainFormDialog.On_NewWindow → AppEnvironment.NewWindow →
   SubFormDialog, DocControl в splitContainer рядом с InfoGrid. Legacy OpenDocs
   повторно активирует child только по document ID; по DIV-065 новый window owner
   различает точный read context + ID, максимум семь children, единый renderer
   registry сохраняет своё ограничение live/retiring sessions. Linked leaf opening
   перечитывает visible root, target и current direct relation в DocumentNodeContext;
   current row/search opening сохраняет исходный точный контекст. Ctrl+W/new-window
   action, source variant strip/page toolbar и independent viewport обязательны.
   Main notification queue обновляет children; close дренирует их до registry.
   Также включить read-only nested picker в эту же очередь (DIV-066): exact anchor
   и linked target revalidation, сохранение viewport, очистка при revoke, scoped
   local file observer и owned registration. Общий максимум семь child/picker
   views, 14 дополнительных source/target IDs + два main source/target, 17 registration sockets
   вместе с employee. Subscriber не даёт доступ и не меняет Found/selection.
10. Browser adapter **CefSharp/CEF выбран пользователем 02.10.2026**: отдельная
    WPF assembly, без WinForms/XAML; bounded browser/environment lifetime, navigation
    allowlist/cancel/error, no arbitrary local file or executable scheme, portable
    electronic-form contracts. Distribution/Chromium servicing/notices описать.
    Пользователь повторно оставил CefSharp после сравнения с Microsoft WebView2.
    Реализовать owned browser host и native WPF HwndHost согласно
    [ADR 0004](../adr/0004-chromium-adapter.md): конечные startup/command/shutdown
    deadlines, bounded IPC и job, отсутствие DB credentials в окружении host.
    Это изоляция сбоев, не Chromium sandbox. Не включать production URLs автоматически.
    Production URLs deferred: HTML simulator только для wire contract, не replacement
    production form и не доказательство полного form-save workflow.
11. Desktop HTTP listener по [протоколу](../integrations/desktop-web-selection.md):
    loopback/session capability/exact origin, bounded JSON/session count/callback
    queue, authorized IDs, idempotent completion, finite expiry/shutdown.
    Application валидирует IDs; listener не исполняет SQL/deskop commands.
    Требование пользователя 02.10.2026: поддержать оба канала возврата — HTTP для
    внешнего/встроенного браузера и CefSharp JS message → private stdio host → тот
    же Application broker для встроенного. Обычная web page не получает stdio.
    Native adapter проверяет actual main-frame origin, capability, bounded IDs;
    обе реализации имеют одинаковые terminal/permission/idempotency contracts.
    Owner close/edited draft invalidates session; capture tokens/page data не логируются.
12. Вся логика выше → приведение визуала к legacy → tests/simulator GUI →
    debug/validation/local commit → следующий этап. Не считать
    миграцию B10 завершённой после одного metadata port или установленного NuGet.
    Browser и bridge допускают отдельный reviewable increment с явным статусом
    pending общей приёмки, но не незаметное исключение их из B10.

## Обязательная приёмка после всей логики

Unit/service: image ordering/selection/revision, form-only/no-main/integrity,
receipt/context bounds, cancellation/deadline, two leases/last release, late frame,
visible/offscreen scheduling/cache eviction и bytes plateau, denied copy/callback.
SQL rollback-only original triggers: every read origin включая shared revocation,
non-main/printed forms, hidden document/image, stored rotation, duplicate/missing
copy metadata; prerequisite absence не запускает replication.
Renderer: corrupt/missing/alternate root, format/header/size mismatch, page range,
child crash/restart/cancel, source not rewritten, actual native/process cleanup.
Browser/HTTP contracts: allowed/denied navigation, result/cancel/expiry/wrong origin/
token/version/oversize/duplicate/conflict/late result, shutdown при открытой странице.
Supervised GUI: main/non-main/printed/Data selection → viewport thumbnails → two
windows → independent pages → revoke/switch → close while decode/HTTP/browser child
pending; unexpected web state bounded failure. Source composition + inspected
checkpoints достаточно при текущем ~80% visual target; no measured percent claim.
Performance отдельным corpus 116737622 bytes/200 pages: cold page/thumbnail latency,
parent+worker memory plateau, handles, cancellation; budgets после measurements.
Production IP/native replication, real EForm/selector URLs/accounting/SQL2008R2,
signature/annotation fidelity и deployment runtime — отдельные явно открытые gates.
