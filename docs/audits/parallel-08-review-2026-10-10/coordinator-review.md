# Проверка пакетов А/Б 08 — 10.10.2026

**Решение: SCOPED_REVIEW_COMPLETE / CORRECTION_REQUIRED_BEFORE_MERGE.** Слияние продукта пока не выполнено. Найден один блокирующий дефект захвата копирования; два стыка интеграции отдельно от него. Это source review и проверка опубликованных свидетельств, не самостоятельный Windows/WPF/SQL прогон координатора.

## Точные версии и проверка истории

| Пакет | Report head | Проверенный агентом product / tree | Изменения |
| --- | --- | --- | --- |
| А | ac1acd247854fa75be8f740339f79db654916c59 | 3ad7ba0b04369a6c948814b2b443cabecfc2754e / 851e8c728368a71c18ad72d4bff69a7385d840a0 | 46 файлов, 28 product |
| Б | ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376 | fcff87e529323bc4e3c7b342a165053275b32054 / 3ad8ef4e1ccf13b096ea2bbdd4fc61d8bb5c212e | 77 файлов, 18 product |

Общая база 46a1f9ee7e34dffcf3b737a18e1a20b6d3e35cd8. Обе ветки на два коммита впереди неё, report commits меняют только документацию. Product trees совпали с отчётами. Полные рекурсивные деревья сверены с compare: 46/77 изменений, **0 пересечений**. Legacy, submodule refs, protected DocumentEditingHostService.cs и общие coordination-файлы агентами не изменены. Отсутствие текстовых пересечений не заменяет сборку объединённого дерева.

## C08-R1 — P1, зафиксировать исходную версию копирования до ожидания

**SOURCE_CONFIRMED; не runtime-reproduced координатором. Владелец исправления Б, потребитель А.**

[MainWindow.NativeCommands.cs](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ac1acd247854fa75be8f740339f79db654916c59/src/DocView.Presentation.Wpf/MainWindow/MainWindow.NativeCommands.cs) — OpenNativeCopyAsync запоминает Graph.Revision/SelectedPages, блокирует видимые owned windows, проверяет их после prompt и вызывает factory.
[NativeDocumentSaveDesktop.cs](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376/src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.cs) — ShowCopyAsync передаёт изменяемый editor; ShowOwnedAsync сначала ожидает ReadActorAsync и access.ReadAsync, затем вызывает CaptureArchiveSave.
[DocumentEditorViewModel.ArchiveSave.cs](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ac1acd247854fa75be8f740339f79db654916c59/src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.ArchiveSave.cs) — CaptureArchiveSave захватывает текущую опубликованную версию, не знает версию, подтверждённую перед входом.

Если уже выполняющееся изменение общего draft завершится во время этих SQL-await и его публикация успеет попасть в view, новый capture и последующая проверка preparation согласованно примут **более новую** версию. Отключение IsEnabled блокирует новые пользовательские клики, но не отменяет ранее начатые операции/подписки. Последующая revision-проверка защищает уже новый capture, а не первоначальный выбор. Возможен тихий перенос изменённых страниц в новую архивную rendition. А честно указал этот остаток в handoff; это обязательство exact capture, а не необязательное усиление.

Исправление: immutable key/revision/выбранные stable page IDs синхронно при входе ShowCopyAsync до первого await; после fresh authority непосредственно при capture — совпадение с исходным snapshot либо явный отказ без подготовки/записи. Сохранить штатную revision-проверку sole consumer. Предпочтительно сохранить сигнатуру, чтобы обе ветки собирались независимо. Не менять protected host и не вводить глобальную блокировку. Нужен один детерминированный regression с задержанным чтением и изменением shared draft, плюс неизменённый all/selected copy и cancel.

## C08-I1 — P2, ожидаемый стык: факсовый справочник не подключён к main

[NativeFaxDesktop optional ports](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376/src/DocView.Presentation.Wpf/DocumentSave/NativeFaxDesktop.cs) готовы; [Program А](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ac1acd247854fa75be8f740339f79db654916c59/src/DocView.Presentation.Wpf/Program.cs) ещё не передаёт recipients/language. По умолчанию recipients=null, поэтому read-only contact choice недоступен через основной маршрут. Б это явно обозначил IMPLEMENTED_NOT_WIRED; нарушение владения ему не вменяется.

После объединения: А подключает independently resolved diagnosed DS_person; optional DS_user только с доказанным terminal-client/workstation identity. Не включать telephony/sendPorts/simulator/native fax sending. Проверить actual main → fax → recipient, отмену, недоступный DS_person без потери Save/mail, drain и отсутствие внешней отправки. Это **функциональная интеграция**, не merge-only regression; не включать её в узкую проверку merge.

## C08-I2 — P2, переводы факсового UI переданы, но не импортированы

[Точная таблица RU→EN/ET](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376/docs/handoffs/agent-b-native-contracts-fax/fax-recipient-captions.json) опубликована Б. Отсутствующие ключи сейчас законно возвращаются по-русски; его GUI checks сравнивают результат с тем же fallback, поэтому не доказывают полноценные EN/ET подписи. А может импортировать таблицу в свой UiTextCatalog сейчас без исходников Б и без moving refs. Actual окна после объединения проверить отдельно.

## Что подтверждено в рамках пакетов

- А: actual main/context команды удаления/merge/copy, imageless form printing composition, exact GUID recovery, единый confirmed MessageOnEndSign source. В отчёте 103 focused tests passed; 74 desktop assertion entries (68 разных названий, повторяются общие шаги) и 39 reserve entries. Не выдаём 74 за 74 уникальных сценария. Final build заявлен 0 warnings/errors; тестовые warnings перечислены отдельно. Private TRX/receipts даны хешами; координатор их локальные оригиналы не читал.
- Б: read-only DS_person reader/chooser, повторная проверка contact/actor/dial destination, Unknown/no-redial, восстановление Aborted без повторной операции. Опубликованный TRX проверен: **80 разных тестов, все Passed**, без failed/skipped. GUI JSON:17 checks, его WPF SHA совпадает с report. Supervisor сообщает exited для двух own процессов, возврат mutex и отсутствие shared lock. Это свидетельство агента, не живая инспекция стенда координатором.
- В Б остаётся прежний CS4014 из общей базы; А исправил соответствующий notification route. Общий build ещё не выполнен.
- Перезапись: новое исследование прослеживает SQL COMMIT → WSC Copy/Delete/Copy → последующие metadata/replication/UDP. ADR0007 не ослаблен. Ordinary/printed previous/remainder остаются DECISION_REQUIRED; не объявлять отсутствие этой возможности неожиданным дефектом пакета.
- HTML renderer, реальные report/device/fax/EWS endpoints, обычный доменный оператор, SQL2008R2 и новая публикация остаются USER_DEFERRED/отдельными решениями. Общую production/B20 приёмку не заявляем.

## Дальнейшие действия

1. Б — [B-COPY-08-R1](../../tasks/agent-b-copy-capture-r1-2026-10-10.md), исправить C08-R1 в своей текущей ветке.
2. А — [A-DESKTOP-08-R1](../../tasks/agent-a-desktop-r1-2026-10-10.md), импортировать C08-I2 в своей текущей ветке и сохранить готовый план C08-I1. Program под отсутствующие типы Б пока не менять.
3. Координатор проверяет точные corrective heads; затем объединяет без потери истории и назначает **только** причинную merge-проверку объединённого продукта. После неё C08-I1 выполняется отдельным функциональным заданием по прежнему порядку пользователя.
4. Новые задания короткие, без искусственного восьмичасового растягивания. Процессы агентов координатор не запускал.

[Отчёт А](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ac1acd247854fa75be8f740339f79db654916c59/docs/audits/agent-a-desktop-integration-2026-10-10/report.md) · [Отчёт Б](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376/docs/audits/agent-b-native-contracts-fax-2026-10-10/report.md)
