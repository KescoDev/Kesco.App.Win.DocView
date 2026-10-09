# Edit independent full DS_* values before dot-sourcing in the operator launch shell.
# HKCU SOFTWARE Kesco wins for each existing value; this example never writes registry or persistent environment.
$connections=@{
    DS_user='<REQUIRED:independent Users full connection string>'
    DS_doc='<REQUIRED:independent Documents full connection string>'
    DS_person='<REQUIRED:independent Persons full connection string>'
    DS_buh='<OPTIONAL:independent Accounting full connection string>'
}
$testOrigins='<REQUIRED:allowed HTTPS origins separated by semicolon>'
if(@($connections.Values | Where-Object { $_.StartsWith('<REQUIRED:') }).Count -or $testOrigins.StartsWith('<REQUIRED:')){throw 'Fill test-domain inputs before applying this example.'}
foreach($entry in $connections.GetEnumerator()){
    if(-not $entry.Value.StartsWith('<OPTIONAL:')){[Environment]::SetEnvironmentVariable($entry.Key,$entry.Value,[EnvironmentVariableTarget]::Process)}
}
$env:DOCVIEW_WEB_ALLOWED_ORIGINS=$testOrigins
$env:DOCVIEW_FULL_PAGE_CACHE_ENABLED='false'
$env:DOCVIEW_LOG_DISABLE_ANONYMIZATION='true'
$env:DOCVIEW_LOG_RETENTION_DAYS='3'
$env:DOCVIEW_SQL_SHOW_NOTIFICATIONS='true'
$env:DOCVIEW_EWS_ENABLED='0'
$env:DOCVIEW_NATIVE_PRINT_ENABLED='0'
$env:DOCVIEW_NATIVE_UDC_ENABLED='0'
$env:DOCVIEW_WIA_CAPTURE_ENABLED='0'
# Optional existing integration values (not additional invented DS_*):
# DOCVIEW_WEB_FORM_FALLBACK, DOCVIEW_WEB_FORM_ENGINES, DOCVIEW_WEB_SELECTION_PORT,
# DOCVIEW_WEB_EMPLOYEE_SELECTOR, DOCVIEW_WEB_PERSON_SELECTOR,
# DOCVIEW_NOTIFICATION_LOCAL_IPV4 + DOCVIEW_NOTIFICATION_SERVER_IPV4,
# DOCVIEW_INCOMING_ROOT, DOCVIEW_NATIVE_PRINTER, DOCVIEW_FAX_IN_FOLDER_ID, DOCVIEW_FAX_OUT_FOLDER_ID.
# Actual auth/TLS/catalog/provider options come from each DS_* value; never copy another database's value.
# Missing DS_buh disables only the optional accounting integration. Do not print $connections.
