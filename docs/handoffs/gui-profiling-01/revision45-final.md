# B-FULL-VALIDATION-45 — передача по остановке пользователя

Работа остановлена по прямому указанию пользователя: «всё, давай отписывайся. потом фиксить будем остатки». Результат **PARTIAL / HOLD**, задание целиком и merge acceptance не закрыты. Новые прогоны и исправления не запускаются. Product source агент Б не менял.

## Версии и выполненная работа

Проверялась immutable pair А: product **5639573d58c335d961a878338d76926d4627101d**, tree **e71d30ec2ead4b457ca1a5ffa3dcb9a0b1cf67f3**, formal handoff **c5b115e7**. Обе локальные поставки независимо проверены по inventory/hash/runtime identity. Актуальная доработка внешних инструментов Б — **4248549f5042fe094fa6861e536d73c6f773e6d6**; измеренная Full-серия использовала прежний неизменный runner **6d093347ff3cde1cc4266378c0c2b0ec133dbf79**, а не последующие диагностические изменения.

- Реальный main GUI: все шесть целевых TIFF→PDF случаев119/123/121/37314/37315/122 прошли на обоих backend. Для Managed первоначальные пять успешных случаев и исправленный mega-пилот сохранены раздельно; затем все экспорты прошли во всех трёх Full-попытках.
- Независимый readback проверяет исходные embedded samples, порядок/геометрию полос, physical page boxes и raw descriptive tags. Согласованный render/reference дал max channel delta0 в целевых экспортных случаях. Negative controls и исходные неуспешные попытки сохранены.
- Восемь целевых физических editor/preview-пилотов прошли. Исправлена доказанная проблема доставки координат runner: один ввод, ожидание устойчивого положения перед продолжением, без повторной отправки/компенсации до PASS. Исходная ошибка воспроизведена также на framework splitter. Во всех трёх Full-попытках физические проверки прошли; длительности включают измеренные ожидания ввода и intentional holds.
- Exact-source WPF PDF/text/marker/pan/latest-publication/Undo и menu stale-scope proofs выполнены в ранее заявленной ограниченной области.
- Дополнительно независимый displayed-WPF Wang proof прошёл с Managed и Native workers: вручную записанный TIFF и literal Wang/DIB; реально назначенный frozen BitmapSource706×1059; **616709 проверенных пикселей, 0 ошибок** на каждом backend. Проверены цветные области и белый transparency key, отсутствие изображения и перестановка цветов обнаруживаются. Это synthetic metadata/auth, без SQL и проверки физического compositor; не вся матрица Wang/шрифтов/преобразований. Первоначальный fixture отказал до загрузки из-за имени формата TIFF вместо контрактного TIF; это исправление fixture, не product. Tested host и его source-contract сохранены отдельно; финальная сборка с расширенными полями receipt завершилась, но после команды остановки повторно не запускалась.

## Full-серия и новый незакрытый случай

Исходные11 документов и incoming1000-page TIFF сохранены, cacheOFF. Серия Managed закончилась:

| Попытка | Результат | Полный маршрут, мс |
|---|---|---:|
| 1 | 280PASS | 851418.9995 |
| 2 | 280PASS | 859401.7228 |
| 3 | 278PASS / 2TIMEOUT | 915224.2590 |

**Трёх успешных Full-повторов нет; Full Native не запускался.** Успешного среднего всего маршрута и сравнения backend нет. CSV содержит исходные попытки и средние отдельных действий с явными outcome; успешные отдельные действия не означают успешную серию. Старые R44 failures и все новые первоначальные failures не перезаписаны.

Новый случай **B45-CLOSE-122**: в конце третьего длинного маршрута `Preview.Last` → один `WindowPattern.Close()` → ожидание уничтожения HWND истекло за31865.4741мс. Окно осталось enabled на странице2 из2; следующий IPC open вернул то же состояние вместо страницы1 и истёк за33105.227мс. Последующее штатное закрытие прошло за47.5099мс. Внутри двух ожиданий main WM_NULL ответил на288/300 проб без250мс timeout; максимумы2.3451/0.2806мс. Это **не доказательство блокировки Dispatcher/codec/SQL или зависшего cleanup**. Старый runner не записывал факт входа product в Closing, поэтому root cause пока не установлен.

Добавлен отдельный `CloseLifecycle` diagnostic с одной отправкой close, записью HWND/owner/starttime/возврата Invoke/последнего состояния и остановкой на первом сбое. На том же опубликованном Managed122 **30 последовательных close/reopen прошли**,64 ожидаемых шага,96731.71мс. Этот короткий PASS не закрывает сбой длинного порядка. Сборка вспомогательного Wang host пересекалась с частью диагностического цикла; это functional diagnosis, не сравнительный benchmark. Нужен дальнейший разбор доставки close/Closing lifecycle в длинном порядке; не повышать timeout и не повторять Close до зелёного результата.

Reproducer полного случая: исходный bundle6d093347, full route и policy из evidence, Managed product5639573d, порядок119,124,123,121,125,37314,37315,37316,37317,122,120. Сбой наблюдался только в третьей попытке; детерминированного короткого воспроизведения пока нет. Все raw logs остаются локально, публичные receipts/CSV — [FullManaged-6d09](../../audits/agent-b-gui-profiling-revision45-2026-10-11/FullManaged-6d09), короткий цикл — [CloseLifecycle-Managed122](../../audits/agent-b-gui-profiling-revision45-2026-10-11/CloseLifecycle-Managed122).

## Профиль и запрос координатору

CSV отсортированы по времени: `FullManaged-6d09/averages.csv`, `operation-means.csv`, `action-ui-response.csv`, `selected-tiff-request-timings.csv`. Полный локальный observed-calls.csv и coordinator-report.txt лежат в `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision45\Full-Managed-6d09\DocView-GuiProfile-be04325f0be640718fb9012c27e84007`. Raw duration/correlation не изменялись при последующем анализе.

Наиболее долгие успешные отдельные действия, среднее трёх наблюдений: megaTIFF37315 export+independent reopen **40870.55мс**, его четыре поворота с восстановлением **11414.01мс**; editor-open1000-page PDF37316 **9677.21мс**; thumbnail grid reflow/scroll/restore37316 **9526.32мс**,37314 **8258.87мс**,119 **7825.47мс**. Это составные действия с ожиданиями/проверкой, не время одного метода или доказанная длительность UI freeze. Mouse-сценарии примерно14–15с включают заданные holds и input-delivery waits.

Наблюдаемые средние суммы вызовов за попытку, включая cancellations/errors: PageDisplay.WorkerRoundtrip142878.64мс (613/607/610 вызовов); Content.SourcePage92965.49мс; Content.VisibleOverlays54046.09мс; Signature.Read46524.61мс (**5794/5812/5790 вызовов**). Вложенные/параллельные интервалы перекрываются, складывать их или вычитать для получения exclusive WPF CPU нельзя. Особенно прошу проверить корректность повторных Signature.Read, scheduling/reload thumbnails, актуальность очередей и отмену устаревших запросов по OperationId. Обязательные server-visible SQL reads/cacheOFF сохранять; не вводить cache ради замера.

Новый TIFF request CSV содержит2248 наблюдавшихся запросов:1660 с валидной измеренной суммой неперекрывающихся выбранных API внутри worker snapshot;588 — UNKNOWN_MISSING_AGGREGATE. Это включает I/O callbacks и инструментированный zlib, не чистое время libtiff и не доля всего GUI. У bounded32 detail capture могут быть dropped intervals при сохранной отдельно накопленной aggregate. Для каждого основного процесса финальный Event1090 сообщает0 dropped/0 write failures; malformed0. Полнота инструментирования всех методов проекта этим не доказана. Parser/arithmetic negative controls10/10 и malformed control прошли.

Координатору: проанализировать корректность реализации перечисленных долгих UI операций и B45-CLOSE-122 до назначения оптимизации. Для растяжения оставить тяжёлую работу после завершения жеста, проверять отмену Escape/последующий drag/selection/anchor и bounded latest-work; визуальное перемещение не должно ждать тяжёлого rebuild. Не считать задержки наблюдателя или составного oracle временем библиотеки.

## Остатки и поставка

1. Установить причину B45-CLOSE-122 и исправить у соответствующего владельца. Product принадлежит А; Б не сделал неподтверждённый product fix.
2. После причинного исправления/обоснования — закончить3 успешных сравнимых Full-повтора каждого backend. Native comparison пока OPEN.
3. Более широкие Wang retention/transforms, actual displayed fonts/layers и independent atomic-output fault matrix остаются ограниченными. A worker/Wang/cancel evidence c5b115e7/e2dba296 цитируется как evidence А, не подменяет B main/display acceptance.
4. Измеренный self-contained automation ZIP6d09 **FDBC57EC980B57305F1CFFDB8B64AB3046DF90238E572A766151C2D75E91E2BD** сохранён. Более поздние diagnostic/Wang/postprocessing source запушены; общий обновлённый ZIP с ними до остановки **не собран и не проверен**. Финальный frozen-executable builder path также не прошёл самостоятельную проверку; не заявлять эту поставку готовой.
5. Реальные SQL/SMB задержки домена, EWS/оборудование/факс/физический DPI остаются USER_DEFERRED. Локальная synthetic/source проверка их не закрывает.

Full279 и diagnostic62 исходных process receipts подтверждают завершение; для Wang сохранены owned job accounting и дополнительная проверка PID/starttime. Product/protected blob **abf9a00dd0f61be53ee2f8530d805368d6b83e76**, experiments, SQL/schema/cache и старые артефакты сохранены. Общая блокировка стенда отсутствует. **STAND_RELEASED** относится только к своим проверенным процессам. Merge/main/integration/А refs не изменялись.
