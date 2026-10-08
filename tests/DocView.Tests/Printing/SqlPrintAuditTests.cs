using DocView.Persistence.SqlServer;
using DocView.Tests.Mail;

namespace DocView.Tests.Printing;

public sealed class SqlPrintAuditTests
{
    [Fact]
    public async Task SingleImagePrintWritesExactlyOriginalFourColumnsWithoutEmployeeOrTime()
    {
        var database = new CapturingDatabase(); var audit = new SqlPrintBusinessAudit(database);
        Assert.Equal(1, await audit.CreateAsync(456, "SYNTHETIC", "SIMULATOR", "Synthetic reason", default));
        var call = Assert.Single(database.Writes);
        Assert.Contains("INSERT logPrint(КодИзображенияДокумента,СетевоеИмяКомпьютера,Принтер,ПричинаПечати)", call.Sql);
        Assert.DoesNotContain("КодСотрудника", call.Sql); Assert.DoesNotContain("ВремяПечати", call.Sql);
        Assert.Equal(456, SqlBusinessAuditTests.Parameter(call.Parameters, "ImageId")); Assert.Empty(database.Reads);
    }
}
