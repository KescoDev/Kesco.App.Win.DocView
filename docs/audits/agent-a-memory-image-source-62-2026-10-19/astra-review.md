# Независимое ревью A62

По прямому указанию пользователя код передан субагенту `/root/a62_review`, модель **gpt-6-astra**, reasoning **high**. Ревью исходников выполнялось независимо, read-only, без запуска GUI/SQL/тестов и без чтения protected host. Runtime evidence получал основной агент.

## Замечания и исправления

В последовательных раундах устранены:

- Синхронное открытие SMB в родителе: изолированный source reader, deadline и admission slots.
- Сохранение всех просмотренных изображений до закрытия документа: per-image consumer leases.
- Обход BigTIFF guard на memory route: общий codec guard.
- Повторная загрузка структуры PDF: bounded read-only parsed document с request-bound custom callback.
- Старый PDF diagnostics validator: принимает нулевое число document opens при reuse.
- Промежуточное освобождение consumer при выборе того же variant: retain до release.
- Преждевременный возврат бюджета при неподтверждённом exit reader: quarantine до exit.
- Частично созданный mapping/finalizer: безопасный cleanup без double unmap.
- Индексация TIFF через codec ReadDirectory, разбирающая повреждённые посторонние страницы: индекс сырых IFD links.
- Преждевременное освобождение decoder borrow: deferred release до подтверждённого exit.
- Старый worker мог получить реальный архивный путь: virtual path и обязательное generation acknowledgement.

После этих исправлений reviewer не нашёл новых P0/P1/P2 в основном source pipeline (`dfe30815`).

## Дополнительная гонка первого кадра

В baseline PDF1000 Ctrl+W наблюдался Cancelled первого render без нового generation. Reviewer установил воспроизводимый путь: второй initial `DocumentWindowViewModel.RefreshAsync` отменяет первый, затем same-context `Preview.SelectContextAsync` возвращает CompletedTask при отсутствующем кадре. Код существовал и до A62; ускорение не доказывало его исправление. Точный внешний инициатор второго refresh первоначальным trace не установлен.

Исправление возобновляет rendition из подготовленного display session. Второе ревью обнаружило соседнюю фазу: отмена после catalog adoption, но до выбора variant. Добавлена ветка выбора из принятого snapshot с сохранением electronic-data preference. Дополнительно исправлен Nullable unwrap.

Два регрессионных теста управляемо вызывают второй refresh в каждой фазе и проверяют кадр, готовность окна и отсутствие повторной стоимости catalog admission относительно обычной загрузки. Основной агент получил **58 Native PASS и 58 Managed PASS** в соответствующем focused прогоне. Reviewer самостоятельно тесты не запускал.

Финальное заключение Astra по актуальным исходникам: **«замечаний P0/P1/P2 больше нет»**. Это source review в указанном объёме, не полная доменная/GUI/legacy приёмка. Открытые эксплуатационные ограничения перечислены в report.md.
