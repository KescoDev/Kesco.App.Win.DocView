namespace DocView.Application;

/// <summary>Безопасная ошибка сохранения для контроллеров списков; неуспешная запись может требовать сверки, но не неявного повтора.</summary>
public sealed class MailingListException(string operationId) : Exception("Операция со списком рассылки не подтверждена. Код: " + operationId);
