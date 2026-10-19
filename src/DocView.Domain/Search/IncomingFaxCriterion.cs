namespace DocView.Domain;

/// <summary>Требует разрешённое изображение документа, связанное с зарегистрированным входящим факсом.</summary>
/// <remarks>Restores legacy Image.Получено under DIV-021. Reception direction is required;
/// transmission status is deliberately unrestricted. This is not an outgoing distribution
/// event, a physical-file check or an instruction to receive a fax.</remarks>
public sealed class IncomingFaxCriterion : DocumentCriterion { }
