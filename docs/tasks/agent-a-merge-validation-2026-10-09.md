# MERGE-VAL-05 — проверка точного объединённого коммита

А ACTIVE. Задание от координатора после пользовательского поручения проверить и merge работы обоих агентов. Исходники уже объединены; это проверка затронутых мест на Windows, не полная приёмка B13–B18.

## Точный вход и рабочая область

- Source commit: `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`, source tree: `1a48d800df570f753b654fa7ac051e96fd6b88b5`.
- Integration: `codex/docview-rewrite`. Проверять именно SHA выше, не moving HEAD; поздние coordinator commits меняют только документацию.
- Рабочая/отчётная ветка А: `codex/agent-a-b15-b18-completion-2026-10-08`. Создать собственный detached worktree для source SHA; не reset/clean пользовательских файлов и не менять чужие worktrees.
- Product source, Guard, legacy, SQL/schema/config и серверные patterns read-only. Разрешены свои временные fixtures/harness и отчётные артефакты. Существующие source/helpers не исправлять молча при проверке: дефект зарегистрировать с воспроизведением и exact SHA.
- Прежний A-UI-UNIFY-02 завершён. Б завершил пакет и ожидает результат; общей блокировки стенда нет.

## Выполнить

1. Зафиксировать чистое source дерево, Windows/.NET/tool versions и SHA, затем affected Release build WPF/нужных helpers. Проверить совместимость constructors/factories/composition, затронутую объединением. Не повторять все316 tests или59-window matrix.
2. MailHistoryWindow: новый визуал/accessibility А вместе с optional releaseSource callback Б. Проверить открытие/закрытие реального окна, клавиатуру и читаемость, owned lifetime; callback освобождения вызывается ровно один раз в предусмотренном владельцем сценарии, включая повторное закрытие/cleanup. Использовать существующий focused lifetime harness либо изолированный probe без изменения продукта.
3. Полоса миниатюр: окно без image context, загрузка собственного image fixture, очистка/смена документа, пользовательский toggle, сохранение ширины, второе независимое окно. Без контекста lane и splitter скрыты; появление контекста уважает пользовательский выбор. Проверять действительный desktop, не только model assertions.
4. Несколько затронутых save/options и output/history окон: реальное открытие, layout, focus/default/cancel и корректное закрытие через актуальные factories. Для этой merge-проверки не требуются SQL/archive writes, реальные отправки/печать/телефония или повтор native destructive save сценариев. Если среда блокирует пункт, отдельно указать точный blocker и выполнить остальные доступные пункты.
5. Только необходимые focused tests на эти пересечения. Сохранить первые ошибки и точные команды; не скрывать их успешным повтором. Если найден product defect, завершить отчёт с BLOCKED/FAIL и передать координатору; не объявлять merge validated.

## Изоляция и ограничения

Уникальный invocation guard/mutex, собственные PID+starttime+SessionId/descendants/fixtures, finite supervisor и cleanup только своих процессов. Общая очередь/lock даже в одной сессии запрещена; старый общий Guard438ee53 не восстанавливать. Не трогать работающие процессы Б/пользователя. Cache OFF, schema checks OFF. Внешние EWS/devices/printers/UDC/fax остаются USER_DEFERRED до тестового домена. Не устанавливать/переустанавливать SQL/master/зависимости без отдельного основания.

## Результат

Опубликовать в своей ветке:
- `docs/audits/merge-validation-2026-10-09/agent-a-merged-validation.md`
- `docs/audits/merge-validation-2026-10-09/agent-a-merged-validation.json`

Указать source commit/tree, точные команды и результаты, runtime/binary fingerprints, реально открытые окна/проверенные переходы, PID/owned cleanup, первые ошибки, environment gates. Отделить actual native evidence от unit/source/probe. Source diff должен оставаться пустым. Новые screenshots/bundles не добавлять в integration; небольшие ссылки/метаданные в отчёте допустимы по действующим privacy правилам.

Обычный push только своей отчётной ветки без force; integration/main/ветку Б не менять. После handoff ждать review. Полный B13–B18, high-DPI, paired legacy, ordinary operator/ACL и внешние workflows этим заданием не закрываются.
