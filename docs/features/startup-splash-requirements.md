# Заставка запуска «Архив документов» — STARTUP-SPLASH-01

Прямое требование пользователя 09.10.2026 18:09 МСК: **при запуске DocView сразу показывать картинку Архива из legacy; как только приложение запустилось — скрывать её**. Обязательно для новой реализации и опубликованного приложения.

## Подтверждённый legacy источник

- [Forms/SplashForm.cs](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Forms/SplashForm.cs): borderless окно, картинка cabinet, подпись, центрирование, без отдельной кнопки taskbar. При error dialog временно снимается TopMost.
- [Forms/SplashForm.resx](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Forms/SplashForm.resx): исходный ресурс **cabinet.Image**, cabinet.Size 209×218, ClientSize 336×272; базовая подпись Archive of documents.
- [Forms/SplashForm.ru.resx](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Forms/SplashForm.ru.resx): подпись **Архив документов**; есть en/et resource variants.
- [Program.LaunchApp](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Program.cs): splash.Show перед TurnOnLogging/SetConnectionString/SetLanguage.
- [MainFormDialog_Load](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Forms/MainFormDialog.cs): Close+null заставки при загрузке главного окна, строки 5484–5490. Startup catch тоже закрывает заставку.

Переиспользовать исходное изображение, извлечённое из trusted legacy resource, с фиксированным source/hash. Не рисовать новую замену и не подменять картинку иконкой окна, spinner или текстовой заглушкой. Legacy файлы/ресурсы/submodules не менять. Перенести asset в resources новой WPF реализации; legacy WinForms/System.Drawing hosting и DoEvents не переносить.

## Поведение

1. Для обычного интерактивного старта **нового основного экземпляра DocView** показать заставку как первую видимую реакцию на запуск. Создать/present её до длительного чтения конфигурации, открытия SQL, загрузки workspace/пользовательских настроек и инициализации тяжёлых helpers. Не создавать splash только после этих операций.
2. Обеспечить реальную первую отрисовку и отзывчивый Dispatcher; одного вызова Show перед блокирующим SQL на UI thread недостаточно. Инициализация асинхронна и наблюдаема, без DoEvents/sync-over-async/BusyWait.
3. Сохранить узнаваемые изображение, подпись и композицию legacy; корректно масштабировать для DPI, центрировать в доступной рабочей области, не искажать пропорции и не оставлять за границей монитора. Не добавлять отдельную запись заставки в taskbar.
4. Скрыть и освободить заставку сразу при реальной готовности главного окна: оно показано/отрисовано и UI готов принимать действия либо показывать собственное empty/error/loading состояние. Не ждать загрузки всех lazy documents/страниц/thumbnail/внешних интеграций. Не закрывать по созданию object/window handle до показа главного окна.
5. **Никаких обязательных N секунд**, artificial sleep/minimum display interval или таймера, который выдаёт долгую/неудачную инициализацию за успешный запуск. На быстром запуске заставка может быть очень краткой.
6. На fatal startup failure, отмене или завершении убрать заставку и освободить owned resources, показать реальную ошибку по текущей политике. При recoverable SQL failure главное окно/error state может остаться рабочим; как только оно готово, splash тоже закрывается.
7. Заставка не перекрывает startup SQL-уведомления/ошибки и их кнопку закрытия. TopMost не должен мешать пользователю читать сообщение или работать в других приложениях. Не скрывать SQL error ради картинки. Совместить с LOG-SQL-NOTIFY-01.
8. Один владелец lifecycle; close/dispose идемпотентны при параллельных ready/error/shutdown, без оставшегося splash process/window, подписок/изображения после старта. Скрытие заставки не завершает приложение из-за WPF shutdown mode; ready/error paths проверяются отдельно.
9. В режиме второй process → forwarding существующему owner не создавать вторую заставку поверх уже запущенного приложения. Worker/headless helper/чистый IPC callback не запускать как обычный UI start. Legacy toTray исключение существует в source, но не является основанием отложить или отключить заставку обычного пользовательского запуска.
10. Заставка входит в Release/single-file/private-runtime комплект; resource доступен при произвольном cwd без доступа к legacy checkout/сети. Её показ не зависит от успешного registry/env/SQL доступа.

## Приёмка

- Первый paint заставки наблюдается до управляемой задержки startup init; после actual main window ready заставка закрыта без искусственного ожидания.
- Cold/fast/slow SQL startup, missing/invalid config, connection/command timeout, recoverable/fatal failure, отмена/закрытие до готовности. Closed/Dispose один раз, owned cleanup подтверждён.
- Реальная WPF проверка изображения/подписи и layout по legacy resource, native DPI в доступной среде; screenshot/geometry evidence вне Git. Не выдавать только constructor/unit probe за фактический показ.
- Два процесса/forwarding, независимые запуски, helpers/headless, многомониторный доступный сценарий; нет зависшей/topmost заставки и повторной main initialization.
- Actual published package без legacy folder и с другим cwd. Зафиксировать exact source/asset hash/build, последовательность SplashFirstPaint → MainReady → SplashClosed и первые ошибки.
- Только targeted tests/finite GUI, без full suite. Cache OFF/schema checks OFF и независимый owned invocation cleanup сохраняются.

## Исполнители

**А:** исходный asset/localized captions и новый WPF splash presenter, DPI/layout/lifecycle contract, inclusion в package и targeted UI/packaging tests. Это часть B19/B20.

**Б:** подключение presenter/lifecycle в shared Program/MainWindow startup и single-instance forwarding, реальные ready/error/cancel/shutdown события. Не делать второй splash и не изменять конкурентно presenter/resources А.

Согласовать typed handoff (show/first-paint, close/dispose, ready/error signal), сохранить уже сделанные локальные изменения. Новый common startup binding у Б по текущему ownership; новый presenter/resource у А. До готового exact handoff продолжать независимые части, moving ref не merge. В следующем отчёте обоим подтвердить STARTUP-SPLASH-01, implementing files/commit и фактический GUI/package результат либо оставшийся integration gate. Публикация требования не означает уже выполненную реализацию.
