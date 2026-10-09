# Configuration example; edit REQUIRED values before dot-sourcing in the operator's launch shell.
# Process environment only. No password, connection string, registry, endpoint or schema installation.
$testSqlServer='<REQUIRED:test SQL DNS host or instance>'
$testOrigins='<REQUIRED:allowed HTTPS origins separated by semicolon>'
if($testSqlServer.StartsWith('<REQUIRED:') -or $testOrigins.StartsWith('<REQUIRED:')){throw 'Fill test-domain inputs before applying this example.'}
$env:DOCVIEW_SQL_SERVER=$testSqlServer
$env:DOCVIEW_SQL_AUTH='Windows'
$env:DOCVIEW_WEB_ALLOWED_ORIGINS=$testOrigins
$env:DOCVIEW_FULL_PAGE_CACHE_ENABLED='false'
$env:DOCVIEW_EWS_ENABLED='0'
$env:DOCVIEW_NATIVE_PRINT_ENABLED='0'
$env:DOCVIEW_NATIVE_UDC_ENABLED='0'
$env:DOCVIEW_WIA_CAPTURE_ENABLED='0'
# Optional existing contracts: DOCVIEW_ACCOUNTING_SQL_SERVER + DOCVIEW_ACCOUNTING_SQL_DATABASE,
# DOCVIEW_WEB_FORM_FALLBACK, DOCVIEW_WEB_FORM_ENGINES, DOCVIEW_WEB_SELECTION_PORT,
# DOCVIEW_WEB_EMPLOYEE_SELECTOR, DOCVIEW_WEB_PERSON_SELECTOR,
# DOCVIEW_NOTIFICATION_LOCAL_IPV4 + DOCVIEW_NOTIFICATION_SERVER_IPV4,
# DOCVIEW_INCOMING_ROOT, DOCVIEW_NATIVE_PRINTER, DOCVIEW_FAX_IN_FOLDER_ID, DOCVIEW_FAX_OUT_FOLDER_ID.
# Supply real fixture-only integration values later; this example sends and changes nothing.
