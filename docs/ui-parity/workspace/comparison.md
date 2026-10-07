# B-UI-03 — сравнение общей композиции

[CSV](comparison.csv) — 20 названных состояний и точная capture attribution.
18 пар имеют одинаковый native client/DPI96/scenario. Две manual-profile пары
проверяют persist/reopen внутри каждого прогона, но не являются matched visual
сравнением между разными drag. [Evidence manifest](../evidence/b-ui-03-workspace-20261006/manifest.json)
перечисляет 42 реально просмотренных PNG. Base — новый transferred B tree,
не старый снимок B-UI-01 и не запущенный legacy. Review acceptance остаётся у
координатора.

| Область | До / после | Остаток и владелец |
| --- | --- | --- |
| Главное окно: меню, дерево, список, статус | Основа А уже содержит компактное меню/toolbar, left25%, реальные fitted/manual размеры. Normal/minimum/maximized/empty/selected сохранены | MainWindow дополнительная правка не нужна. Исторические S04/cold reads остаются у А; текущий native drag PASS не доказывает их root cause |
| Embedded viewer | Existing icons А уже заменили длинные Previous/Next labels. B разделил группы отступами6 и сделал «Копия» плоской. Current page2 сохраняется; availability в 15 normal matched states не изменилась | Source main toolbar переносит viewer buttons в общую верхнюю flowLayoutPanelTools (MainFormDialog.Designer1815–1822). Текущий viewer toolbar остаётся под variants. **BUI-W01, координатор/А:** нужен готовый toolbar placement/ownership contract; самостоятельное reparenting смешанных View меняет input/host lifetime |
| Viewer navigation | Command order/IDs/native input unchanged; pending render buttons остаются disabled | Source page combobox20 и меньший набор glyphs не идентичны текущему readonly number/Go/First/Last. **BUI-W02, координатор:** review доступного current contract, B не удалял поддержанные команды |
| Варианты и миниатюры | Длинный synthetic caption прокручивается horizontally; real thumbnails toggle и child viewer работают. Font11 особенно уплотнил child viewer | Source DocControl имеет верхнюю строку variants/signatures; current variants36 DIP +scroll. **BUI-W03, координатор/А:** готовая source-like композиция variants/signatures; ThumbnailLane/DocumentWindow outside B49, их ownership не присвоен B |
| Сообщения list/side/bottom/hidden | Capped80 DIP left sender теперь получает максимум половину узкой строки; header underline/bold unread, recipients/body readonly, scrolling/recycling/paging unchanged. Все шесть финальных max/min positions viewed | Очень длинные слова отправителя ещё переносятся по буквам в узкой side pane; truncation не скрывает body. Source employee80 без этой адаптации. **BUI-W04, координатор:** review этой bounded visual адаптации. Min safety64 сохранён, source smaller geometry не возвращён |
| Цвет сообщений | Ни bindings, ни facts не добавлялись | InfoStyle.FormatColor зависит от ImageTime/current employee/read context, отсутствующего в ready visual contract. **BUI-W05, А:** передать готовые display facts/contract либо подтвердить existing bold-only replacement; не вычислять business semantics в UI |
| Подписи collapsed/expanded | Белая рамка, action buttons23, без fixed80/100 widths. Native434×321: actions в одном ряду, image viewport сохраняет positive height. Real rows2, reads1, writes0 | Source SignDocumentPanel находится в верхней правой половине DocControl и использует LinkLabel. Current bottom expander/grid retained. **BUI-W03, координатор/А:** supported composition contract; B не менял lazy activation, row capability bindings или действия |
| Audit/date/user links | Existing converter/bindings unchanged | US-local fixture date и отсутствие source карточек: **BUI-M01, А**, owner backlog из B-UI-02, без новых handlers/URL |
| Ручной профиль | Actual native+80 drag, persist and reopen PASS обоих full runs | Different fractions .28975/.28556. Только within-run regression, не paired legacy geometry; captured snapshots явно REGRESSION_ONLY |

Normal application screenshots содержат seeded demo documents/messages, а
viewer edges — отдельный finite host реальных View с public simulation/ports.
Host не является normal SQL application: collapsed не читал подписи, expanded
прочитал2 audit rows один раз; mutation ports запрещены, capabilities сохранены.
Actual readonly SQL launch был остановлен неизменным guard Allowed0.
Host captions/names длинные, employee180 находится внутри существующего лимита200.

Два сохранённых rejected40% minimum-message PNG показывают промежуточный
неудачный выбор ширины. Окончательные шесть message pictures взяты из62d0aed;
остальные normal after — изwhole7291a63, потому что только message column ratio
после него изменился. Edges/busy after —62d0aed. Перенос receipt между source
SHA не выполнялся. CSV availability comparison охватывает общий записанный
набор control IDs normal application; host receipts содержат реальные predicates,
но автоматический cross-host availability diff не заявляется.

Legacy C#/designer/resx исследованы readonly как SOURCE_REFERENCE_ONLY. Runtime
matched legacy и higher native DPI ещё нужны для полного визуального acceptance.
Снимки не увеличивались и не редактировались. Бизнес-пути unsupported scan/print/
export/save/B14/browser не изображены декоративными кнопками и не активированы.
