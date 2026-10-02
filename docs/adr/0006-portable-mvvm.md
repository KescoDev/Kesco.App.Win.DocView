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

Первоначально выбран перенос обязанностей с сохранением проверенных нейтральных
контрактов; один rename не исправляет WPF policy. После этого пользователь
03.10.2026 потребовал также согласовать названия файлов и типов с MVVM.
34 модели состояния получают суффикс ViewModel, включая partial-файлы;
NotificationCoordinator остаётся владельцем фоновой очереди, ArchiveInteractionService
— orchestration без собственного observable состояния. Все references, тесты и
документация обновляются вместе; SQL/IPC-контракты и бизнес-поведение от rename
не меняются. Новый UI toolkit/MVVM пакет для neutral bindings/queues не нужен.

Последствия: shell/editor/preview commands и source zero-results retry можно
тестировать без UI. UI adapter передаёт физические lifetime facts/результаты
подтверждения, не права. Обработчик selection/scroll/lifetime допустим как адаптер;
запрос БД или бизнес-решение в нём недопустимы. SQL/provider boundaries и отсутствие
XAML остаются. Замена WPF ещё потребует новых Views/dispatch/image/browser adapters;
Windows integrations не становятся кроссплатформенными автоматически.

Проверка и текущий scope: [MVVM-аудит](../audits/mvvm-intermediate.md),
MvvmTests, ArchitectureTests и supervised GUI; производственная parity, Avalonia
runtime и Windows-интеграции на другой ОС этим решением не объявляются проверенными.
