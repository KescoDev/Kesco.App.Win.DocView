# Merge59 — проверка координатора, 13.10.2026

Пользователь: «Агенты, отписались. Проверь и выполни merge». Объединён текущий результат; это не подтверждение полной приёмки всех сценариев.

## Точные исходники
- Integration до merge: fd760120c6afad7bb652ffc37ae04d957e84e9d0.
- А: 89bee1fa361458502ca10bb87f744473226e5587; product 74d3647a16b7968b9847ab2d31a83d45998a0549.
- Б: a194dd4ab8367ed02e3bcf00b613a179958d6b00; product/helper 3defaaf0641be5bfa39a0ee0b4e964d7275087fc.
- Merge: 2ac7beeeff43f581cb62dff66932e09aca1ecd42; product tree f0becc48452440f1ef5f83ae746a1247fc085cad.
- Три родителя: integration, А, Б. История обеих веток сохранена; force/reset не применялись.

## Разрешение пересечений
130 изменённых путей относительно integration. Четыре пересечения:
1. PreviewViewModel.cs: snapshot lifecycle и page rotation А; latest-request state А, адаптированный из handoff Б; восстановлен finally с диагностикой завершения/отмены/устаревшего результата Б.
2. PreviewViewModel.Content.cs: snapshot preparation, revision-aware per-page state А; latest variant intent Б сохранён; сохранён requested key в rejection diagnostic.
3. PreviewViewModel.Commands.cs: версия Б, функционально совпадающая с А; актуальный комментарий доступности intent.
4. Ui59NavigationTests.cs: версия Б; отличие от А — конечный перевод строки.
B lane содержит точный A handoff cancellation reentrancy (228b846). Общий product tree проверен по blob IDs; protected host metadata неизменна: abf9a00dd0f61be53ee2f8530d805368d6b83e76. Его содержимое не читалось.

## Что подтверждено и чем
Координатор проверил отчёты, evidence JSON, source diff, общий контракт WPF/Core и разрешение пересечений. Windows build/test/GUI координатор не запускал.
- А сообщил 47/47 в Managed и Native; расширенный Managed после handoff patch 123/123. Реальные SQL adapters с recording executor: 5 initial read batches, 0 дополнительных на холодные страницы/поворот/zoom/focus; это синтетический executor, не live SQL Profiler.
- Б сообщил 146 passed; strict-origin 10 passed; actual WPF probe содержит 26 successful checks на синтетическом archive, 96 DPI. Native browser fixture: 2 stream подключения, 12 сообщений, 2 действия, 5 link intents, 0 unintended external navigations, POST остаётся внутри формы.
- Старые ошибки origin tests изменены под существующую opt-in origin policy; production policy этим diff не менялась. Strict-origin отдельно проверен агентом.
- Эти прогоны относятся к описанным в agent reports snapshots. Финальный combined merge ещё не собран и не прогнан. Отдельные счётчики не складывать в «все combined tests passed».

## Незакрытые замечания
**R59-01 — отмена первого потребителя и shared display preparation.** В DocumentContentCatalog.Display59.cs подготовка связывает caller token с lifetime shared entry, а cancelled entry остаётся в dictionary до явного invalidation. Аналогичный паттерн есть в DocumentPreview.Display59.cs. PreviewViewModel допускает новую страницу после получения metadata, до окончания первого display preparation. Статический путь указывает на риск: новый intent отменяет первый render, общий snapshot остаётся cancelled, возврат к изображению требует refresh. Runtime-воспроизведение этого случая координатор не выполнял. Приоритетное задание А: детерминированный regression и минимальное исправление ownership cancellation, без SQL retry на page/focus.
**R59-02 — итоговая combined сборка/регрессии.** Проверить точный merge и сохранность обоих handoffs; незакрытый gate.
**R59-03 — исходное исчезновение production SignalR формы.** Б прямо пишет NOT_ESTABLISHED для первопричины 0x8013150A. Fixture streaming PASS не закрывает инцидент. Нужен новый реальный лог с добавленной fatal diagnostic.
**R59-04 — production acceptance.** Живой SQL trace точной последовательности пользователя, реальные UNC scanner roots, DPI вне 96, все secondary GUI grids, реальный default browser launch ещё не подтверждены. Не объявлять parity/PASS.

Merge разрешён как интеграция текущих результатов по команде пользователя; не как выпуск полностью принятой сборки. А проверяет integration без GUI и исправляет R59-01/R59-02 в этой же ветке. Б ожидает результата, не продолжает старую product ветку. Отдельное утверждение/новый лог нужны для закрытия production evidence, не для обычной проверки исходников.
