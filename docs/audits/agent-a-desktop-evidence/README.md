# A05-E1 — материалы только для ревью

**REVIEW-ONLY / EXCLUDE FROM FUTURE INTEGRATION AND MAIN.** Вся эта директория,
каждый PNG и каждый JSON предназначены только для review в ветке агента А.
При последующей интеграции исключить всю директорию. Это явная инструкция
для интегратора; Git сам не исключает файлы при merge.

Основание публикации: [A05-E1](../agent-a-desktop-review-2026-10-07.md).
Копируются только вручную просмотренные синтетические изображения из уже
сохранённых собственных прогонов А. PNG не редактировались: оригинал и копия
имеют одинаковый SHA-256. Нет скриншотов Б, рабочих документов, выгрузок SQL,
каталогов стенда, credentials, абсолютных пользовательских путей или полных логов.
Нет повторного запуска GUI, сборки продукта или полного набора тестов.

[Manifest](manifest.json) содержит источник, размер, SHA-256, состояние окна,
роль и разрешение каждого PNG. Значение PNG pHYs около 95.99 DPI — метаданные
файла; фактический DPI окна/монитора не был записан. Проверка другого DPI остаётся
открытой. [Receipts](receipts.json) содержит только выбранные безопасные поля
первичных результатов. [Provenance](provenance.json) разделяет commits продукта,
тестов, tools и отчётов, Git blob SHA-1/SHA-256 и реально сохранённые бинарные
hashes прежнего A03. [First failures](first-failures.json) сохраняет категории
первичных сбоев и пределы выводов без публикации сырых логов.

Hash каждого JSON bundle относится к каноническим Git blob bytes: UTF8 без BOM,
LF. При проверке Windows checkout с `core.autocrlf` сначала нормализовать переводы
строк; PNG hashes всегда относятся к исходным неизменённым байтам файла.

| Проверяемая область | Материал |
| --- | --- |
| Главное окно: верхняя полоса, combo, навигация | [A05 main](a05-main-band.png); [собственный A03 до изменений](a03-before-main.png) |
| Отдельное окно: собственная полоса и combo | [A05 child](a05-child-band.png) — только композиция; оговорка ниже |
| Варианты слева и реальные ленивые подписи справа | [A05 SQL main](a05-upper-signatures.png) |
| Минимальное дочернее окно, доступные действия подписей | [A05 SQL child](a05-child-minimum-actions.png) |
| Узкая панель и длинное синтетическое сообщение | [A05 messages](a05-narrow-messages.png) |
| Локальный формат дат из исходных реквизитов | [A05 properties](a05-properties-dates.png); [собственный A03 до изменений](a03-before-properties.png) |
| Карточка автора, внешний профиль недоступен | [A05 local card](a05-creator-card.png) |
| Реальный доверенный выбор назначения | [A04 target](a04-trusted-target.png) |
| Повторное открытие текущего сохранённого изображения | [A04 reopen](a04-save-current-reopen.png) |
| Восстановление точного результата удаления | [A04 recovery](a04-delete-recovery.png) |

Для A03/A05 shell используется одинаковое семейство синтетических данных и
maximized состояние, но разные страницы; это сравнение композиции, не matched
page-content/pixel acceptance. A03 properties снят при загрузке лиц: сопоставим
только audit-регион. Для новых selector/recovery/local-card окон before не было,
он не выдуман. Локальная карточка соответствует зарегистрированному DIV-138.

При просмотре сохранённого `a05-child-band.png` обнаружено: combo показывает 2,
видимый footer — 3, хотя предшествующая UIA-проверка Page2 прошла. Причина
не установлена: нельзя объявить это ни исправленным дефектом продукта, ни
доказанным артефактом PrintWindow. Изображение подтверждает только компоновку;
**OPEN_CAPTURE_INCONSISTENCY**, без заявления о согласованном painted page state.
Стабильная страница/причина требуют отдельной узкой диагностики по назначению
координатора. SQL child minimum показывает согласованные page1/изображение/footer.

Исторический wrapper A05 не доказывал безопасное освобождение стенда между
всеми cases. Старые независимые acquire/отсутствие процессов — моментальные
наблюдения, а не исправление A05-R1. [Новые 17 проверок guard](guard-regression.json)
выполняют реальные изменённые функции через изолированные ports/process doubles:
без mutex стенда, GUI, SQL, зависания или завершения настоящих процессов.
Они не переаттестуют исторические GUI-прогоны. Нормальные exit0 прежних наблюдённых
root/decoder instances приведены отдельно от этой оговорки.

Исходные бинарные fingerprints A04/A05 и точные незакоммиченные tool bytes каждого
GUI checkpoint не были записаны. Текущие пересобранные файлы не подменяют такие
receipts. В provenance стоят явные `NOT_CAPTURED_AT_ORIGINAL_RUN`; привязка A05
к продукту 0537ec5 и отсутствие src-diff до 8cfbfd1 установлены отдельно.
Финальные 26 тестов — повтор 26 новых instances из первого набора75, не новый
уникальный набор; A04 2169 results = 2143 distinct definitions/IDs +26 expansions.

Legacy: **SOURCE_REFERENCE_ONLY**, runtime/matched before/DPI acceptance нет.
Ссылки на реально проверенные baseline-источники:

- [MainFormDialog.Designer, группа команд](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Forms/MainFormDialog.Designer.cs#L1419).
- [DocControl, верхняя область вариантов/подписей](https://github.com/Postnn/Kesco.Lib.Win.Document/blob/cde65781b44a50b6abeef150baec2e23688e6cbd/Controls/DocControl.cs#L750).
- [DocumentImageEditorControl, page combo](https://github.com/Postnn/Kesco.Lib.Win.DocumentImageEditor/blob/8e6c4548e66ddbacf6d53a8b7fdf020c3d6f46a2/DocumentImageEditorControl.cs#L1003).
- [InfoStyle, правила цвета](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Grids/Styles/FormattedStyles/InfoStyle.cs#L62).
- Исторический Б: [pinned source review](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/3f5109fb3c42ecb6d04c7a6fde50ecf653518859/docs/audits/agent-b-workspace-review-2026-10-06.md). Его PNG не копируются.

Полная приёмка остаётся за координатором. Cold startup/transport, S04/F06,
native/master/browser, SQL2008R2, реальные production integrations и B13 gates
этим пакетом не закрываются.
