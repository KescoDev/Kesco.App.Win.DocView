# A66 — карта форм и границы source baseline

Update26.10: нижний исходный source-only статус — история. Legacy Search initial снят
при96/144DPI, реальные receipts — actual-gui-100-percent-2026-10-26.json и
actual-gui-150-percent-2026-10-26.json. WPF Search initial ctor/load/close выполнены,
но пары снимков сlegacy ещё нет. Disk initial helper собран/reviewed, NOT_RUN.
Archive startup effects — archive-startup-effects.json. ПолнаяA66 acceptance OPEN.


26.10.2026. **SOURCE_ONLY_NOT_RUNTIME_BASELINE**. Повторная проверка на `0318f908a7fea143f8514a9af14057b0c2aac493`; реальные client rectangles, шрифт после наследования, 100%/150% DPI и screenshot baseline здесь не измерены.

Legacy root: `C:\Dev\StandRecovery-2026-10-25\legacy-reference`, исходный application commit `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`. `C:\Dev\Transfer` отсутствует. Все 72 записи legacy-файлов в четырёх паспортах повторно совпали по SHA256 (это число записей, не уникальных файлов). Старые паспорта перед изменениями сохранены с хешами в `C:\Dev\StandRecovery-2026-10-25\a66-source-passports-resume-c82aa044ef3240739a410ad27d37fcbf`.

Найден существующий `Kesco.App.Win.DocView\bin\Debug\DocView.exe`, 1 380 352 bytes, FileVersion `0.8.9794.18392`, SHA256 `9F50671222BE5E041D0E6336084C477DC8893B9B6793F9ABFB4B86F17EFA9803`. Бинарник не запускался и не загружался в CLR. Соответствие бинарника конкретному source commit пока **NOT_ESTABLISHED**; наличие рядом исходников его не доказывает.

## Семантические соответствия

| Пилот | Настоящий legacy источник | Новый WPF источник | Source-паспорт и значимые поправки |
|---|---|---|---|
| Search | App `Forms/XmlSearchForm.cs`; библиотечный `Search/SearchOptionsDialog.cs`, base/ru/en/et resx; дочерние Номер/Лица/ТипДокументаSearchForm | `Search/SourceSearchWindow.cs`, SearchNumberWindow, SearchPersonsWindow, SearchSingleCatalogWindow; FoundSearchWindow.CriteriaEditor | base ClientSize560×446, MinimumSize528×456. base Search/Cancel75×23, TabIndex0/1; ru «Искать»/«Отмена». **Load меняет** Left кнопок и AcceptButton по EnabledFeatures, заголовок по XML; UserSettingsLoad902 восстанавливает Width/Height/Left/Top/SplitterY. Исходные Location216,8 и304,8 не являются runtime baseline. |
| ArchiveSave | `Dialogs/AddDBDocDialog.cs/.Designer.cs`, base/ru/en/et resx; CorrectImageBeforeSavingDialog; Components/SaveToArchiveComponent | DocumentSaveWindow +Layout/Directories, DocumentRenditionSaveWindow, DocumentSaveSourceReviewWindow | base ClientSize710×459; ru «Сохранение документа в архив». Designer buttonOK Location515,421 Size87×27 AnchorBottom|Right TabIndex14 TextOK. Это не доказательство конечного размера после layout/настроек/ветви нового изображения. |
| Email/Disk | **Одна** `Dialogs/SendDocumentsFromArchiveDialog.cs`, CreateEmailControl/CreateDownloadControl, общие SelectImagesControl/SendFromArchiveDialogImageEditor | `DocumentOutput/ImageOutputWindow.cs`, MailRichTextEditor, OutputEditorChrome +Surface.OutputChrome | Начальная Size800×600 (не ClientSize), Main table DockFill, tools FlowLayout AutoSize/DockFill. SendType меняет header/action control при общей рабочей области. Load восстанавливает WindowX/Y/Width/Height и SplitterDistance(default250); FormClosed сохраняет их. Проверять общую форму, не две независимые имитации. |

Полные Location/Size/Dock/Anchor/AutoSize/Padding/Margin/TabIndex и resource keys/expressions находятся в соответствующих `*-source-passport.json`. base/ru/en/et хранятся раздельно: effective resource fallback не вычислялся. Нет явного Font — **UNKNOWN inherited/runtime**, а не предполагаемый Microsoft Sans Serif/Segoe UI. Например CreateEmailControl.comboBoxFrom.Font наследуется от contactControl.Font; DocViewImageEditor.labelNoImageFile задаёт размер12 от текущего FontFamily. Color/icon resource payload не переиздаётся: сохраняются имена, типы и SHA исходного resx.

## Повторяемые компоненты и сознательное отличие

`Kesco.Lib.Win.Win/FreeDialog`, `DocViewImageEditor`, `DocumentImageEditorControl`, `HtmlEditorControl` повторяются между формами. Соответствия: ExperimentalVisualTheme, CommandIcons/editor-manifest, LegacyApplicationIcon, DocumentEditorSurface и OutputEditorChrome. DocumentImageEditorControl использует AutoScaleMode.Font; Undo.Margin дополняется8 справа, Redo наследует этот Margin. HTML диалог наследует ParentForm.Font. Эти зависимости измерять на реальном экземпляре.

Явное пользовательское отличие toolbar сохраняется: команды идут подряд слева в одной строке с overflow при узком окне. Не воспроизводить старый разрыв/две равные колонки ради сходства.

## Constructor/Load safety — отдельные настоящие формы

| Форма | Минимальные зависимости и ранние вызовы | Первый известный effectful путь / решение |
|---|---|---|
| SearchOptionsDialog | id0 + пустой/свой XML избегает LoadXML(id)→QueryData.GetRow; InitializeComponent создаёт реальные дочерние controls; Load397→StringResources, Options.Root(`DocView\\Layout\\Search`), tab_init, текущая identity. Нужен отдельный аудит child controls/static DocumentEnvironment перед исполнением. | SaveXML738–755 выполняет QueryData.Delete/Save; UserSettingsSave926 пишет пользовательские options. Кнопки поиска могут исполнять запросы. Самый узкий кандидат diagnostic fixture: id0, только layout, никаких Search/Save/SaveAs; отдельный registry/settings профиль, если будет согласован. Пока **NOT_EXECUTED/NOT_PROVEN_SAFE**. |
| AddDBDocDialog | InitializeComponent124; server??GetRandomLocalServer131; SettingsData.GetSettings151. Полный public ctor119 запускает SetAndStartPresaveTask(im), а imageID-ветвь читает DocImageData. Передача null server небезопасна из-за discovery. | DocImageInsert818/824, SetDocPersons846, SettingsData.SetSaveSettings901, file-update/delete1108/1111. Нельзя просто создать public ctor ради screenshot. Нужны явно выбранный собственный server/input, проверка presave/background и реальные read-only lookup зависимости. Без одобрения эффекты не исполнять. |
| SendDocumentsFromArchiveDialog | Конструктор98 создаёт SelectImagesControl, PersonSearchBlock, Email/Disk control, SetupHelp и **сам вызывает Show124**; публичный ctor лишь затем наполняет documents. Email ctor читает AllAllowedMailBoxes/MainAddress/EmpData.GetFullNameByEmail; Load HTML и layout имеют дополнительные зависимости. | Email send может менять основной proxy address (SubstituteEmailAddressAsMain), писать LogEmail и вызывать EWS/fax mark; Disk download пишет файлы и LogDownloadData. Даже constructor reflection — GUI запуск. Предпочесть сначала Disk, но только после safety handoff root; пустой документ не доказывает отсутствие child/static effects. |

`Program.Main` не использовать для обхода отсутствующих globals: он включает известную notification-registration DELETE/INSERT. Нельзя подменять реальные controls макетом и назвать это normal baseline. Реальные формы в изолированном host с явно ограниченными зависимостями — **DIAGNOSTIC_FORM_FIXTURE**, отдельная доказательная категория; исходный legacy source остаётся неизменным.

## Startup и следующий проверяемый шаг

Подробная сохранённая последовательность в [legacy-startup-diagnosis.md](legacy-startup-diagnosis.md). Установлен первичный наблюдённый SqlException Receive.Connectfor264 и вторичный logger MailMessage..ctor ArgumentException при пустой supportEmail/SMTP; первопричина **внутри SQL batch** не установлена (нет Number/message). Ранние WebBrowser.Refresh E_FAIL не остановили исполнение. Не включать почту, не повторять mutating Connectfor ради более красивого журнала.

Безопасные следующие шаги: проверить binary/source provenance и все транзитивные InitializeComponent/static зависимости; подготовить отдельный launcher/config copy с локальным exception capture **до** logger, не запускающий Program.Main/Receive; согласовать конкретный form fixture и desktop с root. Никакой registry/DB/config original правки в этом source pass не делалось. Для полноценного baseline по-прежнему нужны настоящий runtime, culture, physicalDPI100/150, client/control rectangles, effective fonts/resources, normal/min/wide состояния и lifecycle/keyboard проверки. До этого visual parity OPEN.

Машинная повторная проверка: [source-baseline-revalidation-2026-10-26.json](source-baseline-revalidation-2026-10-26.json). Старый newSourceHead0709 сохранён; `resumeValidation` явно отмечает две изменившиеся текущие WPF source записи (Surface и Surface.OutputChrome), без переноса старых утверждений на новый код. В этом проходе не запускались GUI, assembly execution, build или SQL.
## Search — уточнённый пустой real-form fixture

`search-safe-fixture-source-contract.json` содержит точные source pins и control-name→Found.* semantic map. `XmlSearchForm()`71–75 лишь вызывает настоящий base constructor и задаёт CenterScreen. Base id0 создаёт `<Options/>`, не читает QueryData. Настоящий Load вызывает GetGroups51–80: это восемь фиксированных ID0..7 с ResourceManager captions, не SQL. GetOptionsInGroup использует типы/OptionAttribute; SearchOption static ctor только перечисляет типы и атрибуты; OptionAttribute получает описание через ResourceManager. Пустой GetHTML не создаёт SearchOption instance. `SearchHTMLRepresentation` — обычный FlowLayoutPanel, **не WebBrowser**, и использует явный Font Verdana8 для summary.

По проверенному пустому пути не найдено SQL/Receive/почты; это не распространяется на Search/Save/SaveAs, непустые условия или catalog child forms. Реальная оставшаяся граница — registry layout load/save; ошибка UserSettingsLoad вызывает Data.Env.WriteToLog. Поэтому кандидат отдельного fixture должен сохранить реальные ctor/Load, не вызывать Program.Main/connection initialization, использовать пустой XML, локальный exception capture и согласованный settings профиль; никакие action buttons не исполнять. GUI ещё не запускался, безопасность обработчиков при разных состояниях и normal-app baseline этим не приняты.
## Profile isolation решение (compile-only)

Options.Root НЕ использует EntryAssembly/AppName: Root(name) жёстко строит `Software\Kesco\<name>`. OptionCollection.Add при отсутствии значения немедленно вызывает opt.Save. Поэтому прежний «загрузка layout» уже потенциально пишет shared HKCU, и запуск без изоляции не разрешён.

Подготовлен отдельный x86 .NET Framework harness `legacy-search-fixture/LegacySearchFixture.cs`; compile receipt `legacy-search-fixture-build-2026-10-26.json`. До загрузки legacy он создаёт уникальный **собственный** QA subtree и вызывает process-local `RegOverridePredefKey(HKCU, ownKey)`. Оригинальный профиль не копируется/не редактируется; ключ QA сохраняется для аудита. Источник семантики API: https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regoverridepredefkey . Это диагностическое отличие профиля, не normal app baseline и не доказательство source/binary equivalence.

Настоящий parameterless XmlSearchForm и Load не подменяются. Harness не вызывает Search/Save/SaveAs. Любое FirstChance exception после arming до загрузки legacy приводит к локальной диагностике и Exit78 до продолжения error/logger path; это **FAIL**, не визуальный PASS. Собственный60sTimer закрывает форму Cancel после работы message loop; root обязан использовать внешний90s owned-process supervisor для синхронного зависания. Закрытие/Dispose выполняются до восстановления HKCU mapping. Build не запускает exe, не создаёт registry keys и не исполняет SQL; runtime ещё NOT_RUN, source-review запрошен отдельно.
### Final compile-only v3 handoff

Актуальный frozen build — `legacy-search-fixture-build-v3-2026-10-26.json` и `legacy-search-fixture/README.md`; ранние receipts остаются историей. Добавлены46 предварительных dependency/config SHA checks, внешний own-process90s hard supervisor и exact original embeddedmanifest. Metadata-only Win32 resource extraction не выполняет assembly code. Original manifest не содержит активного dpiAware/dpiAwareness; source Program129–134 явно вызывает SetProcessDPIAware и не включает EnableVisualStyles. Fixture повторяет эти process-local source settings и frameworkstartupv4.7.2, но физические100/150 ещё NOT_MEASURED. Любой exception/timeout — incomplete/failed diagnostic. GUI и registry в этом compile-only проходе не запускались/не изменялись.

### Final v4 safety refinement

По рекомендации Astra HKCU override и owned key handle сохраняются до process exit, включая CLR shutdown: поздние finalizers не получают исходный профиль. Актуальный receipt — legacy-search-fixture-build-v4-2026-10-26.json; v3 остаётся compile-only историей. Visible diagnostic form компилируется winexe и root-supervisor запускает Normal (desktop coordination обязательна); никаких системных input/security изменений. Source и supervisor переданы на финальное code review, runtime NOT_RUN.


Astra final CODE ONLY review v4: exact C#5590B319…D7D186 / supervisor7AB48A9F…662AF8, no remaining P1/P2 in reviewed delta. Receipt legacy-search-fixture-review-v4-2026-10-26.json. Исполнения не было; runtime и normal-app baseline остаются отдельными OPEN gates.
