# B13 — review нового документа без подмены DataAccess

Logic-срез 05.10.2026. Часть [save assignment](document-save-assignment.md).
Прочитан полный `AddDBDocDialog.buttonOK_Click` (baseEdit и actual save),
`dateBlock_Leave`, `PersonDALC.CheckPersons/CheckPersonsCountry`, DocType constants.
Не использовать B11 edit snapshot с вымышленным DocumentId=0: нового объекта ещё нет.

## Сохраняемые правила и границы

1. Исходный input неизменен. Review создаёт отдельный candidate: custom name по
   checkbox и Trim, number пустой при NoNumber иначе Trim, description Trim.
   Type/protection/date берутся из captured input. Default protection устанавливает
   отдельный type-selection/template flow, а не скрытый overwrite при review.
2. Текущий тип должен существовать; native limits100/50/500 и SQL datetime>=1753
   не расширять. Invalid draft/empty persons блокируются. Persons <=1024,
   положительные уникальные IDs. `CheckPersons` означает **существование хотя бы
   одного** выбранного лица в current view; не превращать его в all-person query.
   Отсутствие любых видимых лиц не авторизует save; DIV-121 сохраняет input и
   требует исправления. Это не proof, что все лица разрешены сервером.
3. Missing custom name при type.HasCustomName, missing date, future date,
   letter-only number, single person кроме паспорта2167 и source country mismatch
   создают отдельные confirmations. MissingNumber требует явного NoNumber и нового
   review: confirmation сама не меняет immutable candidate. Cancel/close/No не
   становятся подтверждением по DIV-121. Unicode digit check эквивалентен `\d`.
4. Country fact сохраняет **результат оригинального** TOP1 `CheckPersonsCountry`
   и source type mapping2283/2070/2071/2284; не заменять его вычислением страны
   по UI captions, переводом, all-person predicate или новой SQL sorting.
5. Original Similar call: `GetSimilarDocs(type, number, date, personsCsv,0,-1)`.
   Существующий адаптер DIV-074 отличается от original contract, что допустимо
   по текущему уточнению (read-only, без новых column writes); этот source-based
   creation срез пока не объявляет его своим original query. Separate
   Similar selection и его точный native query adapter ещё pending. Этот review
   не очищает «Найденные», не выполняет Similar/SQL и не выбирает existing target.
6. Application reader возвращает creation-only current facts по captured actor/
   draft, без фиктивного persisted snapshot. Backend provider должен сохранять
   выбранный documented provider contract и исходный состав column writes. До появления
   proven provider нельзя считать факт успешно проверенным.
7. Read/review/recheck — finite30s,1 active+16 waiting, cancellation включая queue,
   общий typed logging только operation/outcome/issue/timing. Recheck принимает
   только тот же input/facts/candidate и явные required confirmations; changed
   facts/ошибка оставляют review незаписанным. IO/SQL mutations отсутствуют.
   Это preflight, не final authorization/CAS/server-file capability.
8. Добавить явный unavailable native boundary для current stand: original master/
   native и atomic replacement не доказаны. Admission отказывает **до** preparation/
   staging/EXEC; ошибочный direct dispatch отвечает proven no effects, потому что
   этот adapter вообще не выполняет side effects. Probe/finalization unavailable,
   никаких успешных фиктивных IDs или fallback в simulator.

## Приёмка в общей B13 test phase

Original input сохранён, candidate trims/defaults, все prompts/cancel/renewed
NoNumber, passport/other type, Unicode numbers, malformed persons и any-vs-all fact,
changed type/country/rights между review/recheck, queue/cancel/deadline/redaction.
Unavailable native boundary не обращается к SQL и не создаёт файлы даже при direct
dispatch. Перед native composition дополнить actual type/template/Similar/source/
destination admission; этот срез сам по себе не завершает import/save workflow.
