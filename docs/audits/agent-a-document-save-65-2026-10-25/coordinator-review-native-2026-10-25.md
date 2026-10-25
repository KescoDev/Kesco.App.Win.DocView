# Координатор: review А65 после native-прогонов

25.10.2026. Проверены report/receipts и ключевые product changes диапазона `89c1e43063298b703f52fe8b1096078bc8b23190..ed988ea3842322601fc317b174be824ab8f7cab4`; product HEAD `35dab9e4a660690ef2eafad7c3e62f6d12396d8f`. Это статический review кода, validation helpers и опубликованных квитанций. Координатор самостоятельно Windows build/GUI/SQL-прогоны не выполнял. Protected host не читался; в списке изменённых файлов диапазона его нет.

## Решение

Существенный native scope подтверждён опубликованными свидетельствами: прежнее «только SimulatorArchive» больше не соответствует состоянию. В просмотренных ключевых изменениях новых конкретных блокирующих регрессий не установлено. **Полная приёмка А65 пока не дана**: пользовательские входы и ограничения output support ниже остаются открытыми. А65 ACTIVE, А66 не объявляется разблокированным. Ветка уже codex/docview-rewrite; отдельный merge не требуется.

## Подтверждено в указанном scope

- Реальный SQL/master/registered COM/file pipeline на выделенном стенде после разрешённых OLE/WSC действий. Проверка адаптеров в Native65Runtime и отдельных verifier не обнаружила подмены native записи simulator.
- Создание PDF: doc37318/image429; отдельный fresh-process verifier14 и ordinary main/Ctrl+W reopen. Первый writer cleanup timeout не скрыт; это не общий PASS lifetime того запуска.
- Ordinary replacement: actual GUI и durable result, позднее TIFF image434 main/Ctrl+W regression: оба окна обновили три миниатюры без F5/переоткрытия, выбранная страница child сохранена, separate verifier11. Исторический Main thumbnail FAIL исправлен, historical timeout не стёрт.
- Printed replacement: 430→431, один RPC; после journal structural-equality fix выполнены reconciliation/finalization и separate verifier10, без replay image write. Synthetic UDC callback admission, не проверка реального printer/spooler.
- Local dirty → existing doc: unconditional CapabilityUnavailable удалён; ShowRenditionAsync получает owned initial source и revision guard. Actual WPF/public entry создал image432, writer10/fresh5; source/dirty preserved.
- Remainder: две отдельные native операции. Поздний live-owner receipt имеет writer84/fresh33, ровно два image RPC суммарно, первый результат сохранён, исходный owner удержал graph и стал StickyConflict после замены. **ActualWpfCommands=false**, поэтому это подтверждение backend/public-owner, не menu/UI gate.
- TIFF/PNG creation и five valid small-corpus saves имеют native/fresh receipts. Исторические hashes image429/434 относятся к моменту конкретной операции и не должны проверяться против позже изменённого файла.
- Native non-atomic capability явно отделена от AtomicReplacementAvailable. Проверены свежие main/signature/printed inventory guards, DispatchIntent binding, physical confirmation, one-dispatch/recovery, сохранение staging при transient editor-completion failure, checkpoint без потери поздних edits, shared RAM invalidation и borrowed thumbnail admission.
- Palette guard не выдаёт private rewritten TIFF без обязательного полного ColorMap; existing passthrough/preview не объявлены repaired. Есть targeted Native/Managed и actual postfix evidence.

## Замечания и незакрытая приёмка

### C65-01. GUI entry coverage — закончить в текущем А65

Файл из configured scanner directory не проверяет выбор узла «Сканер» и передачу выделенного файла через штатную команду. In-process public method/реальные controls не доказывают доступность всей команды из обычного главного окна.

Нужны законченные пользовательские маршруты:
1. Сканер → выбор папки/файла → сохранение → native result → обычный reopen.
2. Внешняя папка → выбор файла → сохранение → native result → обычный reopen.
3. Обычное меню SavePart с живым исходным редактором → первый результат → явное решение по остатку → второй результат/ошибка → состояние обеих форм/черновика, без повтора первого save.
4. Для исходного PDF-пути отдельно различить обычный выбор PDF с диска и уже проверенный local-editor public entry.

Использовать собственные файлы на уже разрешённом стенде. Повторять весь corpus ради этих маршрутов не требуется. Проверить owner/focus/cancel/busy и отсутствие повторной записи; реальные сканер/печать не нужны.

### C65-02. Output compatibility — существенный функциональный остаток

В первоначальном private-output прогоне selected last page +90°: 23 fidelity PASS /61 preparation refusals /1 unavailable oracle из85. Это **не** статистика отказов простого просмотра или неизменённого whole-file copy. После palette fix отдельный case055 стал безопасным отказом, пять missing-palette cases и positive control проверены адресно; старую агрегированную квитанцию не выдавать за новый полный85 прогон.

Классификация61: 24 TIFF metadata whitelist (включая530/531/532), 6 TIFF sample profiles,23 invalid declared chunks,4 zero-DPI/normalization,1 mislabeled gray/RGB,3 PDF interactive/signed/encrypted gates. По части файлов причина основана на metadata predicate с representative actual stack; это честно обозначено и не заменяет индивидуальный runtime diagnosis. Файлы с несколькими проблемами могут после устранения первого отказа проявить следующий.

В ClassicTiffOutputSource.ReadDirectory действительно проверяется жёсткий SelfContainedTags; названные530/531/532 в whitelist отсутствуют. Поэтому все отказы нельзя списать на повреждённые пользовательские файлы. Требуется следующий предметный план расширения поддерживаемых TIFF-профилей с независимой проверкой выходного файла/пикселей/метаданных и слоёв. Простое удаление guards или объявление любого показанного кадра полноценным lossless источником неприемлемо.

Для invalid strips/missing ColorMap отличать:
- побайтовое сохранение оригинала;
- безопасное преобразование при полном достоверном декодировании;
- явно неполный восстановленный кадр/невозможность достоверного вывода.

В read probe не фиксировался HasMissingRasterBlocks; 85 Loaded/575 pages не доказывает целостность всех исходников. При следующей адресной проверке это поле и warning/recovery факты нужно включить в evidence. Новую политику необратимого восстановления/растрирования вместо lossless не включать молча.

### C65-03. Исходный PDF-инцидент — локализация не завершена

Другие PDF реально сохраняются. Связи исторического пользовательского отказа с конкретным исправлением пока нет. Агент уже сообщил недостающие исходник/точный вход/команду/время/ошибку. Не требовать закрытый оригинал как условие завершения независимых C65-01 и TIFF работ; сохранить инцидент OPEN. Три corpus PDF имеют собственные editing restrictions; без совпадения исходного файла/маршрута не приписывать им старый инцидент. Проверенный byte-identical passthrough двух PDF отдельно от запрещённого q90 edit.

### C65-04. Согласованность итогового отчёта

Строка SavePart в верхней native-таблице ещё говорит об owner-restart gap, тогда как нижний раздел и r65-live-owner-remainder-receipt.json его закрывают для backend/public-owner. Свести текущий статус: live-owner native PASS, actual UI menu NOT_RUN. Хронологию и старые FAIL receipts сохранить отдельно. Результаты разных product pins и пересекающиеся test counts не суммировать.

## Рекомендуемый порядок

Сначала закрыть C65-01 и актуализировать отчёт C65-04. По C65-02 подготовить конкретные правки для реально поддерживаемых TIFF profiles с fidelity oracle и отдельной политикой повреждённых исходников; не останавливаться на классификации как доказательстве полного legacy parity. C65-03 остаётся внешним запросом данных и не блокирует независимую работу. Затем повторный coordinator review готовности А65 и перехода к А66.

Постоянные требования Native/cacheOFF/RAM lifetime/SQL0+120, protected host и paused факсы сохраняются. Новых разрешений на серверные изменения/production/публикацию это заключение не добавляет.
