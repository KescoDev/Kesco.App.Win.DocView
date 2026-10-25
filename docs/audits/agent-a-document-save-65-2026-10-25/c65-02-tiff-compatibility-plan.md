# C65-02 — план расширения TIFF output compatibility

25.10.2026. **PLAN ONLY, на review.** Основание: [coordinator review, C65-02](coordinator-review-native-2026-10-25.md), задание/review `7a346fc3`. Реализация, сборки, GUI, SQL и повторный corpus run в этом поручении не выполнялись. А65 ACTIVE; А66 paused. Protected host не читался и не хешировался.

## Что требуется получить

Расширить существующий Native TIFF writer для конкретных доказанных профилей, сохранив typed admission, исходные compressed bytes/RAM lifetime, существующие coordinator/one-dispatch/recovery и SQL0 при page/focus. Не вводить второй save engine. Успех просмотра, побайтовое копирование оригинала, проверенная подготовка выбранной страницы и восстановление повреждённого изображения — разные результаты.

Исходная fixed-квитанция85: 23 verified preparations /61 refusals /1 unavailable independent oracle. Причины61: 24 TIFF metadata whitelist, 6 TIFF sample profiles, 23 invalid chunks, 4 zero-DPI, 1 mislabeled grayscale/RGB, 3 PDF editing guards. Это исходный снимок, а не результат после будущих исправлений; пересекающиеся причины и новые первые отказы учитывать отдельно. Palette guard `35dab9e4` уже закрывает выдачу rewritten palette TIFF без полного ColorMap; его не ослаблять. PDF interactive/signed/encrypted остаётся отдельным C65-03/output policy scope.

Доказательства: `C:\Dev\StandRecovery-2026-10-25\current-a65-corpus-run.txt` указывает run; внутри `native-refusal-tags/final-native-refusal-reason-map-anonymous.json` содержит61 cases с различением actual stack и metadata predicate. SHA этого снимка `528026DF054C517B56E1F0554C337A3E99C754D7086F8293B683549D4F88263E`. `native-refusal-proof` содержит q0/q1 actual worker replies и stack того же публичного writer. Диагностический PASS означает успешный сбор фактов, не успешное преобразование.

## Границы и решения по политике

| Вход/действие | Допустимый результат | Что запрещено подразумевать |
|---|---|---|
| Неизменённый whole file, включая пока неинтерпретируемые теги | Byte-identical original passthrough, SHA/bytes сохранены | Полная целостность raster/layers не доказана без соответствующей проверки |
| Полностью проверенные TIFF chunks и self-contained metadata, выбор страницы без изменения её samples | Новый контейнер с точным переносом выбранных compressed chunks/metadata | Нельзя терять неизвестные теги или использовать preview вместо source |
| Полный доказанный decode и представимый без потерь transform | Verified transformed output с независимым native oracle | Смена цветовой модели, chroma resampling, JPEG re-encode не становятся Preserve молча |
| Missing strips / короткий неполный decode / отсутствующий ColorMap | Явный отказ обычного transformed save; оригинал остаётся доступен | Белое заполнение/линейная palette preview не восстанавливают достоверные исходные данные |
| Пользователь отдельно выбирает восстановление/растрирование | Возможная будущая отдельная операция с явным описанием потерь | Сейчас не включать автоматический recovery export, replacement или снятие warning |

Предлагаемая базовая политика: расширять **Preserve** только при доказанном сохранении representation/content; необратимую RGB-конверсию или incomplete recovery оставить выключенными. Для поворотов обычного YCbCr предпочтителен узкий metadata-orientation маршрут, если отдельная проверка подтвердит совместимость потребителей. Если требуется обязательно physical TOPLEFT output, этот маршрут не включать: для непредставимых без resampling профилей оставить typed refusal до явно выбранной conversion policy. Это решение для coordinator review, не утверждение о готовой поддержке.

## Шаг0 — evidence и точность причин до изменения admission

Изменяемые позднее места:

- `src/DocView.Imaging.Contracts/Output/NativeOutputRefusal.cs`: использовать/уточнять bounded причины metadata, samples, physical geometry, retained layers; повреждённые declared ranges не маскировать как просто неподдерживаемый цвет.
- `src/DocView.Imaging.Worker/Output/NativeOutputHost.cs`: сохранить фактические error/refusal сведения на wire; не пересылать codec messages, paths или содержимое документа.
- `src/DocView.Infrastructure/EditingWorkerTransport/EditingWorkerTransport.cs` (`ReadPreparationAsync`) и `ProcessEditingArtifactProvider/ProcessEditingArtifactProvider.cs` (`RunPreparationAsync`): сохранить typed причину при human-facing отказе. `IntegrityViolation` должен означать действительное нарушение captured evidence, а не разницу нормализации одного и того же DPI.
- Validation: новый узкий режим существующих `tools/validation/unified-output-64/Probe/Program.Save65NativeRefusal.cs`, `Program.Save65NativeCorpus.cs` и `tools/validation/document-save-65/AdditionalPreparation/` — после отдельного ownership; текущие guard allowlists не расширять произвольным путём.

В следующий targeted proof включить для каждой проверяемой страницы: исходный SHA/bytes/IFD; выбранный оригинальный индекс; размеры raw/normalized, orientation, DPI/unit, bits/samples/photometric/compression/planar; границы и completeness chunks; `PageFrame.HasMissingRasterBlocks` **из actual frame**, `SourceGeometry`, warning/preview-recovery facts, codec outcome. Сохранять эти поля и у thumbnail/base frame, и у обычного page, если они оба участвуют. Нулевой/отсутствующий флаг не выдавать за полную проверку: отмечать `NotExamined`, если такой decode не выполнялся.

Существующие точки: `TiffPageDecoder.Render`/`BlockReader`, `TiffNativeSamples.Decode`, `TiffPreviewCompatibility.RecoverShortRgbStrip`, `PageReply`/`PageFrame` в `Imaging.Contracts/Rendering/PageProtocol.cs`. Проверить forwarding через worker и renderer, cache/rotation и UI warning, а не только логировать флаг внутри codec. Наблюдение viewport не должно запускать новый SQL или читать source с шары; proof использует уже admitted source и собственный bounded worker.

## Шаг1 — согласованная семантика zero DPI

Подтверждённый mismatch: `SourcePreparationDecoder.Resolution` считает0 неизвестной плотностью (`null`); `TiffNativeSamples.OpenSource` сравнивает raw0 с captured null и выбрасывает `FileMetadataMismatchException`; `TiffDocumentOutputWriter.Resolution` при reopen отвергает0. Это не изменение source bytes. Четыре реальные palette cases дополнительно не имеют ColorMap: устранение DPI mismatch не делает их пригодными для преобразования.

Минимальные предполагаемые файлы/functions:

1. `src/DocView.Imaging/Preparation/SourcePreparationDecoder.cs::Resolution` — действующий контракт принять за основу.
2. `src/DocView.Imaging/Tiff/TiffNativeSamples.cs::OpenSource` — одинаковая нормализация при повторном чтении sealed source.
3. `src/DocView.Imaging/Tiff/TiffDocumentOutputWriter.cs::Resolution`, `Reopen` — та же semantic comparison после закрытия output.
4. При необходимости один внутренний `TiffNativeDensity` в Imaging; он не угадывает72/96/300 DPI и не меняет исходный файл. NaN/invalid rational/отрицательная плотность не превращаются в unknown молча.

Passthrough сохраняет исходный0-tag побайтово. При physical output unknown остаётся unknown; сначала сохранить существующее поведение записи tag/absence, затем проверять его явно. `ResolutionUnit=1`, отсутствующая ось, zero и положительная другая ось — отдельные cases; при quarter-turn оси меняются один раз. Не расширять этим шагом TIFF→PDF physical-size policy.

Новые focused tests `tests/DocView.Tests/Editing/TiffZeroDensityTests.cs`: **валидные** gray/RGB/palette с полной таблицей и полными strips; q0 и выбранная страница+q90;0/0,0/300,300/0, absent/unitless; byte-identical source; exact normalized samples/geometry; fresh reopen; invalid rational negative/NaN safe refusal. Четыре corpus cases с missing ColorMap после исправления должны по-прежнему отказываться по palette причине, без ложного IntegrityViolation и без fabricated palette.

## Шаг2 — typed self-contained YCbCr metadata и выбор страницы без перекодирования

`ClassicTiffOutputSource.ReadDirectory` сейчас отказывает по530 раньше проверки samples. Добавлять номера в `SelfContainedTags` только вместе с typed validation и доказанным переносом значений:

| Tag | Проверяемая форма | Ограничение первого профиля |
|---|---|---|
|530 YCbCrSubSampling|SHORT, count2, bounded in-file values|H/V из1,2,4; V≤H; согласованность с codec/component layout|
|531 YCbCrPositioning|SHORT, count1|centered1 либо co-sited2; переносить явно, не подменять|
|532 ReferenceBlackWhite|RATIONAL, count6, ненулевые знаменатели|валидные пары, поддержанный coding range; custom profile не приравнивать к default|

Типы/смысл сверены по [TIFF6.0, разделы20–21, стр.86–94](https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf). При отсутствии полей различить разрешённый default и недостающую необходимую информацию; для Class Y532 нельзя незаметно брать общий RGB default.529 coefficients также влияют на цвет: default, явно поддержанные значения и неподдержанный custom coefficient profile должны быть различимы. Не расширять529/ICC/TransferFunction поддержку заодно без тестов.

Файлы: `ClassicTiffOutputSource.cs::ReadDirectory`, `TiffDocumentOutputWriter.cs::RawOutput.Page/TagEvidence/Reopen`, при необходимости новый внутренний typed `TiffYCbCrMetadata`. Сохранить byte order, ranges, duplicate/type/count/metadata budgets, chunk guards, old-JPEG6 и неизвестные offset graphs. 532 — массив значений, не разрешение следовать произвольным указателям. На этом шаге q90 samples ещё могут получать честный отказ; q0 выбранная страница из многостраничного TIFF должна копировать validated JPEG/Deflate chunks без re-encode.

Не вводить blanket divisibility check, отвергающий обычную нечётную logical height752×989 при JPEG edge padding. Отдельно доказать соответствие declared sampling/полных coded strips/полезных крайних пикселей правилам конкретного codec; неизвестную layout не угадывать по первому strip.

Новые `TiffYCbCrMetadataTests.cs`: правильные/неправильные type/count/rational/range; sampling1×1,2×1,2×2,4×2; позиционирование; non-default532 и529; overflow/duplicate/dangling offsets; четные/нечетные края и strip boundaries. Positive q0-subset00011555: один выходной IFD, тот же compressed-chunk hash и metadata, другой корректный контейнер. Несвязанные tags/layers не исчезают; staged отказ по ещё неподдержанным samples не объявляется полным закрытием24 cases.

## Шаг3 — поворот YCbCr без скрытой потери

Простое разрешение `Photometric=6` в `TiffNativeSamples` неверно: нынешний `CopyPixel` работает с отдельными samples существующих layout, а subsampled chroma имеет собственную сетку/позиционирование. Физический q90 меняет оси subsampling: например4×2 превращается в2×4, что не является тем же admitted TIFF profile. Обратная упаковка4×2 потребует resampling. Decode JPEG→RGB→JPEG добавит потери; этого маршрута не вводить.

**Предлагаемый первый маршрут:** validated raw-chunk copy с композицией TIFF orientation для full-page q90/q180/q270/flip, без crop, mono/gray conversion, external overlays и retained Wang/unknown layers. Encoded JPEG/YCbCr samples и530/531/532 остаются исходными; меняется только представимая geometry metadata. Наличие неподдержанных notes не означает разрешение удалить их. Не применять этот маршрут к повреждённым chunks.

Встраивание в существующий writer: узкий кандидат перед `TiffPhysicalPageEncoder.NeedsEncoding`; `TiffDocumentOutputWriter` выбирает текущий raw-copy producer с явно вычисленной output geometry. Предполагаемый небольшой внутренний `TiffMetadataGeometryPlan` должен вернуть результат D4-композиции исходного orientation и editor transform. `TiffPhysicalPageEncoder.OutputGeometry`, `TiffDocumentOutputWriter.Reopen` и ожидаемые `NativeEditingPage` должны согласованно описывать **реальный** raw extent/orientation и normalized extent/DPI. Не оставлять проверку Orientation1, когда файл реально имеет6; не подделывать receipt под физически повёрнутые samples.

Gate: отдельная совместимость с ordinary Native viewer, независимым reader и нужным legacy consumer. Если orientation output не удовлетворяет требуемому потребителю — не объявлять поддержку и не переключаться на RGB fallback. Physical YCbCr encoder/crop и явная verified RGB conversion идут следующим отдельным решением; для них нужны полные chroma-grid/profile contracts, а не дополнительный enum value в существующей unsigned sample ветви.

Новые `TiffYCbCrGeometryTests.cs`: исходные orientations1/3/6/8 и допустимые edit rotations/flips; compressed chunk identity; независимая композиция raw geometry, отдельный DPI X≠Y; page selection/order; negative crop/Burn/Keep-with-layers; перенос всех применимых metadata. Проверить два compression профиля отдельно: JPEG7 и корректный Deflate YCbCr, не считать preview-only normalization доказательством writer capability.

## Шаг4 — verified grayscale-JPEG normalization

Реальный00010383: JPEG7,8-bit,1 component/samples, contig, но Photometric=RGB2. `TiffPageDecoder` уже нормализует только свою временную decoder directory; `TiffNativeSamples` такого output contract не имеет.

Предложение: выделить строго доказанный read-only profile classifier, общий по фактам с preview, но без preview recovery. Проверить **каждый выбранный coded strip**, JPEG component count/precision/полную геометрию/декодирование; не выводить профиль только из TIFF header или первого/последнего strip. При совпадении virtual decoder directory становится grayscale; physical writer выдаёт корректные gray tags и lossless storage decoded8-bit samples. Оригинал неизменён. Claim: decoded grayscale sample fidelity, не identity исходного JPEG stream и не общая RGB-конверсия.

Точки: `TiffPageDecoder.cs` (существующий узкий condition), `TiffPreviewCompatibility.cs` (только выделение проверяемых общих фактов), `TiffNativeSamples.OpenSource`/constructor, `TiffPhysicalPageEncoder.AdmitSamples`, `TiffSampleLayout` и output tags в `TiffDocumentOutputWriter`. Preview-only helper целиком в writer не переносить. No auto JPEG quality change, no generic photometric override.

Новые `TiffGrayJpegCompatibilityTests.cs`: полный mono-JPEG с неверным RGB tag; независимый JPEG decoder/native sample oracle; неверные SOF components, sample count, bit depth, truncated strips и mixed layouts — safe refusal; complete gray positive с annotations отдельно. После input-level proof адресно повторить00010383.

## Шаг5 — damaged data, palette и layers

23 invalid declared ranges не считать целыми изображениями лишь потому, что viewport Loaded. Пример00006328: file518bytes,43 declared strips с offset0/bytes0; логические raster samples отсутствуют по объявленным ranges. Byte-identical copy допустим в собственном scope, восстановить содержание из белого preview невозможно. Out-of-EOF, checksum failure и short rows также должны отличаться от полностью декодированной совместимой упаковки.

Missing palette: отсутствие полного tag320 не компенсируется render fallback или сохранностью индексов. Нормализация DPI не восстанавливает цвета. Сохранять `ClassicTiffOutputSource.ReadDirectory` palette validation и `TiffPaletteAdmissionTests`; не принимать output, который один и тот же permissive decoder способен показать одинаково до и после.

Для полной verified conversion совместимого malformed container требуется отдельное доказательство всех source samples без missing/recovered blocks и без неоднозначного profile. Сначала classifier/report, затем отдельное policy decision. Recovery с белыми областями/синтетической palette остаётся явно incomplete и не участвует в обычном Preserve/replacement. Не добавлять consent flow, irreversible repair или auto-submit в рамках первых шагов.

Layers проходят независимым gate: `WangNativeOutput`, `TiffPhysicalPageEncoder.Validate`, `NativeOutputOverlays`, annotation inspector/renderer. Для Keep сверять ordinal/group/type/text/style, geometry и чужие opaque records; для поддержанного physical transform — независимые координаты и appearance. Burn только явный запрос с полным source/layers; Remove только существующее явное действие. Metadata-orientation shortcut сначала не поддерживает retained layers; неизвестное содержимое не исчезает. Alpha/ICC/TransferFunction/precision16bit не сводить к8-bit RGB под видом Preserve.

Новые focused negative tests: zero/missing/out-of-EOF strips, short decoded rows и bad checksum; правильные полные blank strips как positive control; missing/short ColorMap; многопричинный zero-DPI+missing-palette; предупреждение через IPC/cache/thumbnail/rotation. Использовать существующие `TiffCoverageTests`, `TiffDiagnosticForwardingTests`, `TiffPaletteAdmissionTests`, `EditingNativeWorkerTests` как базу, не дублировать весь corpus.

## Независимая проверка и критерии каждого этапа

1. RED — конкретный новый supported case падает до правки; существующие повреждённые/непредставимые cases остаются отказом. GREEN — узкие Native tests, затем Managed compatibility там, где это тот же контракт; без Full/soak.
2. Input/output отдельно инспектируются по IFD/chunks, bits/sample format, photometric, palette/profile/ICC, orientation, dimensions/DPI, page order и retained layers. Raw metadata-only route дополнительно требует одинаковых исходных compressed chunks. Перекодирование сравнивает полные исходные native samples, а не два preview одного codec.
3. Основной fidelity oracle — независимый reader/известные authored native samples и CPU transform; имеющийся WIC subprocess в `EditingNativeWorkerTests.IndependentWicReaderConfirmsOutputPageOrderCropRotationPixelsAndDensity` пригоден для second reader. Для JPEG учитывать, что разные decoder rounding не доказывает потерю: lossless encoded-copy проверять также bytes; при сомнении не вводить произвольный tolerance ради PASS. RGBA8 oracle отдельно от16-bit samples/encoded bit depth и tag fidelity.
4. Preview имеет `PageProtocol.MaxPixels=4_000_000`; это не native source/output размер. Native full-pixel proof до32Mpx тестового лимита отдельно, максимум два полных test buffers,2GiB owned-memory/180s; большие cases — bounded metadata/selected-page proof с честным NOT_RUN полного oracle. Product budgets этим не менять.
5. На адресных пользовательских inputs после private preparation — только затем одна разрешённая native archive operation на owned fixture, отдельный fresh-process ordinary read, exact operation/image IDs, canonical SHA/bytes/pages, selected-page geometry/pixels/layers. Не переигрывать уже Completed операции. При Unknown — сохранить evidence/recovery, не retry.
6. Lifecycle: source SHA до/после, dirty graph/revision без auto-checkpoint у creation/copy, hold/dispose после consumer drain, cancel и фактический worker exit, частичные private outputs под owned cleanup. Native/cacheOFF, SQL0 после admission и SQL120 сохранить.

Каждый итоговый case получает один из статусов: `OriginalBytesPreserved`, `VerifiedSelectedOutput`, `VerifiedTransformedOutput`, `ExplicitIncompletePreview`, `UnsupportedProfile`, `InvalidSourceEvidence`, `OracleUnavailable`, `NotRun`. Старые61 отказ не переименовывать в PASS; публиковать адресные before/after с product pin и выявленным следующим gate.

## Что согласовать перед реализацией

- Очередность: evidence/zero-DPI → typed metadata +q0 subset → lossless metadata-orientation q90 при выполненном interoperability gate → доказанная grayscale normalization. Crop/physical YCbCr и необратимый recovery — отдельное решение.
- Допустим ли TIFF orientation output для обычного dirty save в требуемых legacy consumers; до проверки не обещать q90 поддержку всех30 YCbCr cases.
- Приёмка потерь: по умолчанию никакой. Если нужна явная RGB/recovery операция, отдельно определить её UX, предупреждение, provenance и ограничения replacement; сам этот план её не включает.

Все перечисленные source paths — предложение будущего ownership, а не разрешение на параллельную правку shared files. Текущее изменение ограничено этим документом.
