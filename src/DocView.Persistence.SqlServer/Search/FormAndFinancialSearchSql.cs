using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Формирует поиск форм, бухгалтерии и финансов через существующие разрешённые представления и прежние сопоставления полей.</summary>
/// <remarks>Only the found-search transaction calls this compiler. No connections are created here;
/// SQL2008R2-compatible EXISTS and fixed identifiers preserve provider isolation and parameterized values.</remarks>
internal static class FormAndFinancialSearchSql
{
    /// <summary>Возвращает одно условие с собственными значениями параметров; посторонний типизированный критерий вызывает исключение.</summary>
    internal static string Compile(DocumentCriterion criterion, string key, Dictionary<string, object?> parameters)
    {
        string People(IReadOnlyList<int> ids, string column)
        {
            parameters[key + "People"] = new XElement("ids", ids.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
            return $"{column} IN (SELECT p.n.value('.','int') FROM (SELECT CONVERT(xml,@{key}People) AS ids) a CROSS APPLY a.ids.nodes('/ids/id') p(n))";
        }
        string Date(DocumentDateCriterion date, string column)
        {
            var terms = new List<string>();
            if (date.Missing) terms.Add(column + " IS NULL");
            if (date.From is { } from) { parameters[key + "From"] = from; terms.Add($"{column}>=@{key}From"); }
            if (date.Until is { } until) { parameters[key + "Until"] = until; terms.Add($"{column}<@{key}Until"); }
            return string.Join(" AND ", terms);
        }
        switch (criterion)
        {
            case RecordedEditorCriterion editor:
                string actor = People(editor.Employees, editor.ElectronicForm ? "form.Изменил" : "d.Изменил");
                string employee = editor.RequireEmployeeRecord ? $" AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники staff WHERE staff.КодСотрудника={(editor.ElectronicForm ? "form" : "d")}.Изменил)" : "";
                return editor.ElectronicForm ? $"EXISTS(SELECT 1 FROM dbo.vwДокументыДанные form WHERE form.КодДокумента=d.КодДокумента AND {actor}{employee})" : $"({actor}{employee})";
            case FormAmountCriterion amount:
                var terms = new List<string>();
                if (amount.Minimum is { } minimum) { parameters[key + "Min"] = minimum; terms.Add($"form.Money1>=@{key}Min"); }
                if (amount.Maximum is { } maximum) { parameters[key + "Max"] = maximum; terms.Add($"form.Money1<=@{key}Max"); }
                return $"EXISTS(SELECT 1 FROM dbo.vwДокументыДанные form WHERE form.КодДокумента=d.КодДокумента AND {string.Join(" AND ", terms)})";
            case PaymentDateCriterion payment:
                return $"EXISTS(SELECT 1 FROM dbo.vwДокументыДокументыДанные form WHERE form.КодДокумента=d.КодДокумента AND form.КодТипаДокумента IN(SELECT КодТипаДокумента FROM dbo.ПоляДокументов WHERE ПолеДокумента=N'Дата оплаты' AND КолонкаТаблицы=N'Дата2') AND {Date(payment.Bounds, "form.Дата2")})";
            case ContractCuratorCriterion curator:
                string who = curator.Employees.Count == 0 ? "basis.КодСотрудника1 IS NOT NULL" : People(curator.Employees, "basis.КодСотрудника1");
                return $"EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов link JOIN dbo.vwДокументыДокументыДанные basis ON basis.КодДокумента=link.КодДокументаОснования WHERE link.КодДокументаВытекающего=d.КодДокумента AND basis.КодТипаДокумента IN(SELECT child.КодТипаДокумента FROM dbo.ТипыДокументов child JOIN dbo.ТипыДокументов parent ON child.L>=parent.L AND child.R<=parent.R WHERE parent.КодТипаДокумента=2039) AND {who})";
            case AccountingDocumentCriterion:
                return "EXISTS(SELECT 1 FROM dbo.ТипыДокументов type WHERE type.КодТипаДокумента=d.КодТипаДокумента AND (type.Бухгалтерский=1 OR type.БухгалтерскийСправочник>0))";
            case AccountingPostingCriterion posting:
                string accounting = "";
                if (posting.AccountingId is { } id) { parameters[key] = id; accounting = $" AND posting.КодБухгалтерии=@{key}"; }
                string Posted(string table) => $"EXISTS(SELECT 1 FROM dbo.{table} posting WHERE posting.КодДокумента=d.КодДокумента AND posting.ТипБазы=0{accounting})";
                return posting.Posted ? $"({Posted("БухПараметрыДокумента")} OR {Posted("БухПараметрыДоговоров")})"
                    : $"(NOT {Posted("БухПараметрыДокумента")} AND NOT {Posted("БухПараметрыДоговоров")})";
            case FinancialOperationCriterion operation:
                string role = operation.Role switch
                {
                    FinancialDocumentRole.Basis => "financial.КодДокументаОснования=d.КодДокумента",
                    FinancialDocumentRole.Confirmation => "financial.КодДокументаПодтверждения=d.КодДокумента",
                    _ => "(financial.КодДокументаОснования=d.КодДокумента OR financial.КодДокументаПодтверждения=d.КодДокумента)"
                };
                if (operation.TypeId is { } type) { parameters[key + "Type"] = type; role += $" AND financial.КодТипаТранзакции=@{key}Type"; }
                if (operation.Date is { } date) role += " AND " + Date(date, "financial.Дата");
                return $"{(operation.Exists ? "" : "NOT ")}EXISTS(SELECT 1 FROM dbo.vwТранзакции financial WHERE {role})";
            default: throw new ArgumentException("Unsupported form/financial criterion.", nameof(criterion));
        }
    }
}
