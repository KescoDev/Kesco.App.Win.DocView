# Trace SQL59 — 13.10.2026

Файл пользователя `trace_sql.xml`, UTF-16 SQL Profiler XML. SHA256 `533a86a454ced148fe9c26bbd433561e6df6924588395b501fd10f6d2197a8b4`,296450bytes. Raw trace содержит реальные пользовательские данные и не сохраняется в Git.

Подтверждено47 completed calls приложения DocView (43 RPC:Completed +4 SQL:BatchCompleted), плюс Trace Pause. Два Event в Header — определения формата, не выполнения.

| Группа по времени МСК | Вызовы | Наблюдение |
|---|---:|---|
| 18:15:14–18:15:15 | 20 | Исходный фокус/документ: details/catalog/locations/rotations/signatures/stamps, дерево/counts/list и повторные details |
| 18:15:24 | 7 | Страница2: image-page×2, archives×1, full signature snapshot×2, stamp-page×2 |
| 18:16:41–18:16:42 | 13 | Страница3 и фокус: те же7 плюс6 обращений к дереву/counts/list/details |
| 18:16:53–18:16:54 | 7 | Страница4: те же7 |

UI-маркеров действий в XML нет; сопоставление групп шагам основано на последовательности пользователя и Page parameters. Отсутствие SQL при выборе первой миниатюры сообщено пользователем, trace не содержит самостоятельного UI-события этого клика. Duration/Reads присутствуют; сводка не подменяет end-to-end UI timing суммой длительностей параллельных запросов.

Повторные full signature snapshots собирают capability/property/persons/signature/content/financial projection для общих подписных операций. Их использование до/после композиции страницы было подтверждено исходниками предыдущего разбора. Image-page/archives вновь проверяют тот же image и пути. Это перенос загрузки данных в каждый page render.

Новое прямое правило пользователя: **snapshot при загрузке изображения; выбор миниатюры всегда0 SQL, включая первый показ новой большой страницы**. Оно заменяет прежние page-level revalidation правила для read/display. Write preflight и настоящие explicit change invalidations сохраняются. Фокус без реальных изменений не должен создавать эту повторную цепочку.

Поворот: source clue общий requestedRotation/quarterTurns и одна Rotation в VariantViewport. Требуется page-scoped state, подтверждение UI/контрактом A59-02; сам SQL trace не доказывает геометрию изображения.
