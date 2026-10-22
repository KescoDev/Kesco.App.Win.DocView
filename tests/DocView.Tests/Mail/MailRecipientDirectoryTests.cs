using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Simulation;

namespace DocView.Tests.Mail;

public sealed class MailRecipientDirectoryTests
{
    [Fact]
    public async Task DirectoryUsesOriginalExternalEmailFunctionAndPreservesSubordinateAssociationOnlyOnExplicitRead()
    {
        var database = new CapturingDatabase { Rows = """
            [{"PersonId":11,"SubordinatePersonId":12,"Name":"Visible\r\nrecipient","Address":"chosen@example.invalid"}]
            """ };
        var directory = new SqlMailRecipientDirectory(database); Assert.Empty(database.Reads);
        var draft = MailWorkflowTests.Draft();
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var model = new DocView.Presentation.Core.MailComposeViewModel(new(owner,
            new SimulatedMailPreparation([.. draft.Attachments.Items.Select(x => x.CapturedFacts)], [1]),
            new SimulatedMailTransport(new SimulatedDeliveryEndpoint())), draft.ActorId, [draft.Sender], [], draft.Attachments)
        { To = "manual@example.invalid", Subject = "Explicit manual input" };
        Assert.True(model.ValidateInput()); Assert.Empty(database.Reads);
        var selected = Assert.Single(await directory.ReadAsync(draft.ActorId, 11, default));
        Assert.Equal(11, selected.PersonId); Assert.Equal(12, selected.SubordinatePersonId); Assert.Equal("Visible  recipient", selected.Name);
        var call = Assert.Single(database.Reads);
        SqlTokenAssert.Contains("Справочники.dbo.fn_ЛицаВнешниеEmail(@PersonId)", call.Sql);
        SqlTokenAssert.Contains("КодЛицаПолучателяПодчинённого AS SubordinatePersonId", call.Sql);
        Assert.Equal(11, SqlBusinessAuditTests.Parameter(call.Parameters, "PersonId"));
        Assert.Equal(draft.ActorId, SqlBusinessAuditTests.Parameter(call.Parameters, "ActorId")); Assert.Empty(database.Writes);
        model.AddRecipient(selected); Assert.Contains(selected.Address, model.To); Assert.Contains("manual@example.invalid", model.To);
        await model.DisposeAsync();
    }
}
