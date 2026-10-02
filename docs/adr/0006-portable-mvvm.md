# ADR 0006: переносимый MVVM

02.10.2026, принято по прямому требованию пользователя. Заменяет прежнюю
формулировку MVC для современного проекта; не меняет бизнес-правила legacy.

Контекст: Core уже содержит observable state, typed scopes, detached drafts,
очереди и cancellation. Но часть command availability/input/retry orchestration
оставалась в WPF. Требуется возможность заменить UI на Avalonia с повторным
использованием этой логики, а не только Domain/Application.

Решение: MVVM во всём presentation слое, plain net10.0 в Core. Переносимые
ViewModels владеют state, validation, commands, permission-derived availability
и orchestration. WPF Views строят C# visual trees, связывают state/commands,
переводят framework events и владеют своими окнами/images/browser visuals.
Стандартный BCL ICommand из System.ObjectModel переносим; AsyncUiCommand владеет
одной наблюдаемой Task, explicit CanExecuteChanged, error/cancel/drain и общим
ILogger. CommandManager/Dispatcher в Core запрещены.

Рассмотрены массовое переименование Controllers/переписывание рабочих очередей
и перенос обязанностей с сохранением уже проверенных нейтральных контрактов.
Выбран второй вариант: имя не определяет паттерн; observable Controllers являются
ViewModels по ответственности, остальные координаторы — сервисами за ними.
Массовое переименование не исправило бы WPF policy, зато увеличило бы риск
регрессии и изменения истории/документации без бизнес-пользы. Новый UI toolkit/MVVM
пакет не нужен для имеющихся neutral bindings/queues.

Последствия: shell/editor/preview commands и source zero-results retry можно
тестировать без UI. UI adapter передаёт физические lifetime facts/результаты
подтверждения, не права. Обработчик selection/scroll/lifetime допустим как адаптер;
запрос БД или бизнес-решение в нём недопустимы. SQL/provider boundaries и отсутствие
XAML остаются. Замена WPF ещё потребует новых Views/dispatch/image/browser adapters;
Windows integrations не становятся кроссплатформенными автоматически.

Проверка и текущий scope: [MVVM-аудит](../audits/mvvm-intermediate.md),
MvvmTests, ArchitectureTests и supervised GUI; производственная parity, Avalonia
runtime и Windows-интеграции на другой ОС этим решением не объявляются проверенными.
