# Координатор: повторное review А65 — GUI и TIFF plan

25.10.2026. Проверенный HEAD: `b6df926f65bec22a8189b5b7946f146646453010`; product fix: `5c19b69e944692e1cddad1132269944ff54ad688`. Диапазон после предыдущего review `7a346fc330ea59b3413569754ba35fdad9595623`: одна product-правка меню, validation helpers, receipts и TIFF plan.

Проверены product diff, контекст Local/ShowSelectionAsync/ShowOwnedAsync, новые GUI receipts, основные hook/verifier пути и TIFF plan. Координатор самостоятельно Windows build/GUI/SQL не запускал. Protected host не читался/не изменялся; в diff отсутствует. Никаких merge/публикации дистрибутива не выполнялось: изменения уже в rewrite.

## Итог

**C65-01 принят в опубликованном hybrid GUI scope; C65-04 принят.** Новые доказательства закрывают ранее отсутствовавшие входы Scanner/ExternalFolder/DiskPdf/SavePart. Исправление SavePart timeout корректно для этой команды, но обнаружено такое же незакрытое поведение SaveFragment (C65-05 ниже). C65-02 — содержательный план, а не готовая поддержка TIFF. C65-03 — исходный PDF-инцидент остаётся OPEN. Полная А65 и переход к массовой А66 пока не приняты.

## Что подтверждено новыми receipts

- Scanner: root CUA прошёл узел/папку/файл/SaveAsNew и Accept; native doc37321/image442, fresh14, обычное Work reopen. Writer normal exit этого конкретного запуска НЕ подтверждён: остановлен собственный процесс; receipt честно сохраняет ограничение.
- ExternalFolder: настоящий OS picker и обычная команда, native doc37322/image443, fresh14, Work reopen и Menu.Exit0.
- Disk PDF: Main F2 без initial source, OS picker, предварительная коррекция и final Save; native doc37323/image444, fresh12, совпадение исходного PDF побайтово, обычный reopen и Menu.Exit0. Это успех данного файла/маршрута, не установление причины старого инцидента.
- SavePart: настоящий menu→page chooser→first save→remainder decision→target confirmation. Doc37324/image445 содержит выбранную page2+90; исходный doc37321/image442 содержит страницы1,3. Оба Completed; first result retained; живой исходный draft сохранён и переведён в Conflict. Fresh23 и ordinary reopen обоих результатов, Menu.Exit0.
- После product fix форма SavePart ждала149.719с до submit и осталась работоспособной; затем обе записи завершились. До исправления истечение двухминутного outer deadline наблюдалось до RPC.
- Source/image442 теперь имеет2страницы; прежний Scanner receipt3pages исторический, его старый verifier нельзя запускать против текущего изменённого результата.

Hook работает в обычной композиции Program.Main; заполняет поля и читает состояния. Navigation/Accept/save/remainder decisions заявлены как root CUA и не вызываются рассмотренными helper-путями. Fresh verifiers проверяют реальные SQL/journal/canonical results, а не только UI flags. Это hybrid GUI, не доказательство ручного ввода всех реквизитов/Tab/focus/визуальной legacy parity.

## C65-05 — P2: у «Сохранить выделенный фрагмент» остался тот же двухминутный таймаут

Подтверждено статической трассировкой текущего кода, отдельного runtime-воспроизведения координатор не выполнял.

- `src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Menus.cs`: ViewAction по умолчанию finiteAction=true. SavePart теперь явно false; **Editor.Menu.SaveFragment** по-прежнему использует default true.
- `DocumentEditorSurface.cs::Local` создаёт CTS на2минуты и передаёт linked token всему action.
- SaveFragment ожидает `nativeSelectionSave`, как и SavePart.
- `NativeDocumentSaveDesktop.cs::ShowSelectionAsync` связывает этот token с entryCancellation; ShowOwnedAsync передаёт его archive chooser и ShowNewDocumentDialogAsync; окна ожидаются через OwnedWindowRequest.ObserveAsync.

Следовательно, время пользователя в archive/requisites/review по SaveFragment всё ещё ограничено2минутами. При истечении token отменяется форма/поток; после возможного dispatch отмена не доказывает отсутствие записи. Это существующий дефект, оставшийся рядом с правильной узкой правкой SavePart, а не новая регрессия, внесённая finiteAction:false.

**Исправить в текущем А65:** для SaveFragment отделить интерактивный lifetime от IO deadlines по тому же принципу. Проверить остальные Local/ViewAction, ожидающие пользовательские диалоги (stamp/annotation/import), и исправлять только подтверждённые аналогичные места, не снимая ограничения со всех действий глобально. Сохранить owner cancellation/drain, finite discovery/SQL/worker deadlines и one-dispatch/recovery.

Приёмка: реальный SaveFragment с ожиданием >120с в форме до submit, затем корректный native save→reopen выбранного фрагмента; отдельный Cancel/закрытие owner сохраняет source/draft и не даёт скрытого submit. Для остальных подтверждённых dialog routes достаточно целевой проверки lifetime без реальной печати/сканирования/писем. При Unknown не повторять запись.

## C65-02 — оценка TIFF plan

План предметный и правильно отделяет full copy, selected output, transform и неполный preview. Приоритет первых доработок: диагностика полноты raster → единая zero-DPI semantics → typed self-contained metadata и q0 subset. Палитра/declared ranges/неполное декодирование не должны обходиться ради процента PASS. Четыре zero-DPI cases одновременно имеют missing ColorMap: устранение ложного mismatch само по себе не сделает их корректными для преобразования.

YCbCr orientation route — допустимый кандидат для контролируемого proof, **не принятая замена физического поворота для всех операций**. До включения в обычный writer доказать исходные orientation+rotation/flip composition, raw/normalized dimensions, DPI, compressed bytes, actual Native+independent+legacy consumer compatibility. Слои/штампы и неподдержанные records не терять; crop/overlays/непредставимые transforms не переводить молча в RGB/re-encode. Если gate не проходит, сохранить точный отказ и представить альтернативу.

Gray-JPEG normalization требует полного доказанного decode выбранных strips и независимого сравнения, как записано в плане. Irreversible recovery/подстановка белых областей/выдуманной palette этим review не разрешены.

**На этом HEAD TIFF support не расширена.** Старые23/61/1 — прежний selected-page+90 private-output прогон, не новая статистика и не процент отказов простого архивного copy. Не закрывать C65-02 одним PLAN ONLY; следующий технический этап — адресные реализации и before/after evidence по плану, с отдельной границей orientation/interoperability.

## Дальше

Закрыть C65-05 в А65 и продолжить первые TIFF compatibility пункты с targeted tests/evidence. Полный corpus без причины повторять не требуется. C65-03 не блокирует независимые исправления: сообщённые недостающие данные сохранить явно, не объявляя исторический инцидент устранённым. После следующего product/evidence checkpoint — coordinator review.

Native/cacheOFF/RAM lifetime/SQL0+120, protected host, paused факсы и отсутствие production writes/дистрибутива сохраняются. Это review текущей работы, не разрешение на дополнительные серверные изменения.
