namespace DocView.Application;

/// <summary>Sanitized persistence failure observed by list controllers; a failed write may require reconciliation, never implicit retry.</summary>
public sealed class MailingListException(string operationId) : Exception("Операция со списком рассылки не подтверждена. Код: " + operationId);
