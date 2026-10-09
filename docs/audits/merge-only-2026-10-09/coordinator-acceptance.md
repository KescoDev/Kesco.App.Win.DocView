# MERGE-ONLY-06 — ACCEPTED_SCOPED / PASS_MERGE_ONLY

Дата review: 09.10.2026. Проверены report.md/json по integration c9216346cbc3eadf10dcf9668b7d5bcf858753ff, complete=true, remaining_merge_defects=0. Это приёмка merge seams и разрешение независимой разработки, не production/B19/B20/full UI acceptance.

Принятый product: **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree **03bedd15f022cb20de4cea73b64061bd11fa49fb**. Исходный merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c** принят как PASS_MERGE_ONLY, remaining_merge_defects=0. Общая база создания обеих веток/current integration до активации: **c9216346cbc3eadf10dcf9668b7d5bcf858753ff**, tree **7d536f6a89fd9115121acabd70deded137ace9d9** (добавлены отчёт и isolated proof, product после d67a844 не менялся).

## Основания

- Git API подтвердил исходный merge/tree и всех трёх родителей: 4bfef4d3d5a0f8f8bb136e915141a2c0652a7784, d5cf8710482b5416dfc022d40d8faaf78312af61, 5d115962ac465dcf778cb209b0969ec5a839ffdd. Merge corrections отсутствуют, поэтому causal fix/parent comparison не требуется; существующие M09E/BGA gaps не переименованы в merge defects.
- Собственный новый прогон А: managed WPF build 0 warnings/errors; 84 focused + 3 disjoint shell tests PASS; actual WPF smoke 25 assertions PASS, own windows=0. Сверен source proof: main constructor language/context send, Work/Catalog/child authority, prefs/loaded/initial barriers, child cancellation/drain и root close.
- Бинарный WPF SHA256 9A66200A45B602DAD5F1A1308CBF9E2073D682A9F5BFE34E3D7ED33790A46FB2. Первая неудача proof compile — TEST_HARNESS, selection label — TEST_SELECTION; исправлены, не скрыты и не объявлены product defects.
- По каждому final invocation А сообщает normal exit, whole owned process tree proven, pipes drained, mutex returned; no forced/foreign cleanup/shared admission. Wrapper source использует unique Local mutex, finite supervisor и private TEMP.
- Последующее product изменение d67a844b023218a6bd9d3d7fd74603d61facc746: только apphost naming metadata в WPF csproj; launcher/UIA/docs переименованы. Агент указывает отдельное поручение пользователя на DocView.exe. Проверен diff; дополнительный build и actual renamed main 6 checks PASS, прежние managed DLL bytes сохранены. Apphost SHA256 E4F7788286CB993C8B88FC15947CB357A7C6C54DA232E2CA83FED963A18F0C05. Новая публикация не тестировалась и USER_DEFERRED.
- Compare d67a844b023218a6bd9d3d7fd74603d61facc746..c9216346cbc3eadf10dcf9668b7d5bcf858753ff: только report.md/json и четыре isolated proof files; новых product edits нет. Эти proof sources просмотрены. Coordinator changes — только задания/приёмка/координация.

## Пределы

Координатор выполнил Git/source/report review, не запускал Windows/WPF, не видел частные raw receipts/PNG и не пересобирал binaries. Runtime evidence принадлежит А и exact SHA из отчёта; старые чужие receipts не перенесены. Публикация, реальные внешние endpoints/домен, native DPI150/200 и full product acceptance остаются открытыми. В А8 отдельно отмечена разница historical executable admission между WindowDriver и Invoke-DocViewUiScenario; это rename/package backlog, не merge regression.

## Переход

Активировать A-RUNTIME-SETTINGS-07 и B-NATIVE-FORMS-07 от одной базы c9216346cbc3eadf10dcf9668b7d5bcf858753ff. Полные независимые scopes сохранены; revision30 исключительного владения, раздельные progress/DIV proposals и exact handoffs. Старые refs не удалять. Завершение создания/readback фиксируется в coordination-state.transition; после этого условное наблюдение отключается.
