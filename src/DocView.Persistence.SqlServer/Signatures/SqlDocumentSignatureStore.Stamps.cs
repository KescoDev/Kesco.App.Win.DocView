using System.Runtime.InteropServices;
using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlDocumentSignatureStore
{
    /// <inheritdoc/>
    public Task<DocumentSignatureReceipt> AddStampAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent,
        DocumentStampWriteGuard guard, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(intent); ArgumentNullException.ThrowIfNull(guard);
        bool regular = intent.Kind == DocumentSignatureKind.Stamp;
        if (intent.Kind is not (DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal) ||
            !DocumentSignatureRules.CanAdd(expected, intent) || intent.EmployeeForId != expected.Properties.ActorId ||
            (guard.RestoreHistoricalGeometry ? intent.Geometry is not { Zoom: > 0 } : intent.Geometry is not { Zoom: 100, Rotation: 0 }) ||
            guard.StoredPageRotation is not (0 or 90 or 180 or 270) ||
            (regular ? guard.DefinitionBytes.Length is < 1 or > DocumentStampCatalogService.MaximumAppearanceBytes ||
                guard.DefinitionCaption is null || guard.DefinitionCaption.Length > 50 :
                !guard.DefinitionBytes.IsEmpty || guard.DefinitionCaption is not null))
            return Task.FromResult(new DocumentSignatureReceipt(DocumentSignatureOutcome.Denied));
        return Mutate(expected, intent, null, false, token, guard);
    }

    /// <summary>По возможности повторно использует полный неизменный массив вызывающей стороны; только срезы и особая память требуют ограниченной двоичной копии ADO.</summary>
    private static void AddStampGuardValues(Dictionary<string, object?> values, DocumentStampWriteGuard guard)
    {
        values["ExpectedPageRotation"] = guard.StoredPageRotation;
        values["RestoreHistoricalGeometry"] = guard.RestoreHistoricalGeometry;
        values["ExpectedStampLength"] = guard.DefinitionBytes.Length;
        values["ExpectedStampCaption"] = guard.DefinitionCaption;
        values["ExpectedStampBytes"] = MemoryMarshal.TryGetArray(guard.DefinitionBytes, out var segment) &&
            segment.Offset == 0 && segment.Array is { } array && segment.Count == array.Length ? array : guard.DefinitionBytes.ToArray();
    }

    /// <summary>Предварительная проверка оформления, страницы и прав чтением после полной проверки подписания и до исходного INSERT.</summary>
    /// <remarks>Binary length plus exact content supports image LOBs on SQL2008R2 without HASHBYTES's 8 KiB input
    /// limit or collation/padding ambiguity. Original triggers remain authoritative; this observation does not lock
    /// definition/rotation through insertion or turn the separate command into an atomic compare-and-swap.</remarks>
    private const string StampPlacementGuardSql = """
        IF @ImageId IS NULL
        OR @Kind NOT IN (100, 101)
        OR @EmployeeFor <> @PropertyActor
        OR @Zoom IS NULL
        OR @Zoom <= 0
        RETURN;
        IF @RestoreHistoricalGeometry = 0
        AND (@Zoom <> 100
            OR @Rotation <> 0)
        RETURN;
        DECLARE @StampPageCount int,
        @StampPageRotation int;
        SELECT @StampPageCount = Страниц
        FROM dbo.ИзображенияДокументов
        WHERE КодДокумента = @DocumentId
        AND КодИзображенияДокумента = @ImageId;
        IF @StampPageCount IS NULL
        OR @Page NOT BETWEEN 1
        AND @StampPageCount
        RETURN;
        SELECT @StampPageRotation = УголПоворота
        FROM dbo.ИзображенияДокументовСтраницы
        WHERE КодИзображенияДокумента = @ImageId
        AND НомерСтраницы = @Page;
        IF ISNULL (@StampPageRotation, 0) <> @ExpectedPageRotation
        BEGIN
            SELECT 1 AS Outcome;
            RETURN;
        END;
        IF @Kind = 101
        AND EXISTS (
            SELECT 1
            FROM dbo.ПодписиДокументов
            WHERE КодИзображенияДокумента = @ImageId
            AND ТипПодписи = 101)
        BEGIN
            SELECT 1 AS Outcome;
            RETURN;
        END;
        IF @Kind = 100
        BEGIN
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.Штампы
                WHERE КодШтампа = @StampId
                AND DATALENGTH (Изображение) = @ExpectedStampLength
                AND CONVERT (varbinary (max), Изображение) = @ExpectedStampBytes)
            BEGIN
                SELECT 1 AS Outcome;
                RETURN;
            END;
            DECLARE @StampChoices int,
            @StampAllowed int,
            @StampCaption nvarchar (50);
            SELECT @StampChoices = COUNT (*),
            @StampAllowed = MIN (CONVERT (int, МожноСтавить)),
            @StampCaption = MIN (Штамп)
            FROM dbo.fn_ПраваНаУстановкуШтампов (@ImageId)
            WHERE КодШтампа = @StampId;
            IF @StampChoices <> 1
            OR ISNULL (@StampAllowed, 0) <> 1
            RETURN;
            IF @StampCaption IS NULL
            OR DATALENGTH (@StampCaption) <> DATALENGTH (@ExpectedStampCaption)
            OR CONVERT (varbinary (max), @StampCaption) <> CONVERT (varbinary (max), @ExpectedStampCaption)
            BEGIN
                SELECT 1 AS Outcome;
                RETURN;
            END;
        END;
        """;
}
