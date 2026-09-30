# DocView

Чистая реализация на C# / .NET 10 / WPF без XAML и WinForms. Сейчас созданы
границы слоёв и стартовое окно; функции архива ещё не перенесены.

Разработка: `C:\docView_migration\docView`, локальная ветка
`codex/docview-rewrite`. Эталон: `C:\docView_migration\docView_old`.
Промежуточные ветки не публикуются на GitHub.

```powershell
dotnet build '.\Архив документов.sln'
.\tools\Invoke-DocViewUi.ps1 -Action self-test
.\tools\Test-DocViewShell.ps1
```

Правила: [AGENTS.md](AGENTS.md). Анализ, архитектура, состояние стенда и отчёт
импорта: [docs/README.md](docs/README.md). Скриншоты, UI Automation, мышь и
клавиатура: [tools/README.md](tools/README.md).
