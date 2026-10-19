using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Строит исходные описания передачи сохранения изображения без выполнения SQL и выдачи реальных возможностей.</summary>
/// <remarks>Source references: DocImageDALC.DocImageInsert/DocImageFileUpdate and DALC.AddParam at legacy cda8bc4.
/// Used by the future capability-gated B13 provider after owned staging/admission. Keeps the unqualified procedure
/// name, parameter types, optional omissions and driver size inference. It does not normalize private values,
/// introduce a transaction or make scanner dates into SQL parameters. Copy/move/replication require their own
/// source-defined routes; this builder does not claim that they share the image-insert protocol.</remarks>
internal static partial class SqlArchiveImageProcedure
{
    /// <summary>Точное имя процедуры действующей оболочки; исходное определение схемы SQL неизменно.</summary>
    internal const string Name = "sp_ИзображенияДокументов_InsUpd";

    /// <summary>Фиксирует описания вставки и обновления файла защищённого промежуточного результата во владении, сохраняя все исходные пропуски.</summary>
    /// <remarks>No database call, source deletion, receipt or authorization is performed here. The physical basename
    /// must be resolved by trusted Infrastructure from the supplied opaque stage, never supplied by a UI textbox.</remarks>
    internal static ImmutableArray<DatabaseProcedureParameter> Build(DocumentSaveRequest request, DocumentSaveStage stage, string basename)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(stage);
        if (request.Source is PreparedRemainderDocumentSaveSource)
            throw new ArgumentException("A stand remainder cannot select the reduced native image RPC.");
        string format = ValidateOwnedStage(stage, basename);
        if (stage.ArchiveId != request.Intent.ArchiveId || stage.Artifact.Format != request.Selection.Format)
            throw new ArgumentException("Original save requires its captured archive/output format.");
        var intent = request.Intent;
        var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
        parameters.Add(new("@КодАрхиваИзображений", SqlDbType.Int, stage.ArchiveId));
        parameters.Add(new("@FileName", SqlDbType.VarChar, basename));
        if (intent.Mode == DocumentSaveMode.ReplaceImage)
        {
            // DocImageFileUpdate не имеет аргументов метаданных. Передача всех исходных значений вставки незаметно изменила бы его смысл.
            if (intent.MakeMain || intent.PrintedFormId is not null || intent.OriginalStorageId is not null)
                throw new ArgumentException("Original file replacement does not carry main/storage/printed changes.");
            parameters.Add(new("@ТипИзображения", SqlDbType.Char, format));
            parameters.Add(new("@Страниц", SqlDbType.Int, stage.Artifact.Pages));
            parameters.Add(new("@КодДокумента", SqlDbType.Int, intent.DocumentId!.Value, ParameterDirection.InputOutput));
            parameters.Add(new("@ОсновноеИзображение", SqlDbType.Bit, 0));
            parameters.Add(new("@КодИзображенияДокумента", SqlDbType.Int, intent.ImageId!.Value, ParameterDirection.InputOutput));
            return parameters.ToImmutable();
        }
        if (intent.Mode is not (DocumentSaveMode.NewDocument or DocumentSaveMode.NewImage or DocumentSaveMode.PrintedForm or DocumentSaveMode.CopyImage) ||
            intent.Mode == DocumentSaveMode.CopyImage && request.Source is not EditingDocumentSaveSource)
            throw new ArgumentException("This save route has no proven original insert matrix.");
        var values = intent.Properties.Values;
        parameters.Add(new("@КодДокумента", SqlDbType.Int, intent.DocumentId is { } documentId ? documentId : DBNull.Value,
            ParameterDirection.InputOutput));
        parameters.Add(new("@КодИзображенияДокумента", SqlDbType.Int, DBNull.Value, ParameterDirection.InputOutput));
        parameters.Add(new("@КодТипаДокумента", SqlDbType.Int, values.TypeId));
        parameters.Add(new("@НазваниеДокумента", SqlDbType.NVarChar, values.Name));
        if (values.Date is { } date) parameters.Add(new("@ДатаДокумента", SqlDbType.DateTime, date.ToDateTime(TimeOnly.MinValue)));
        // Оболочка передаёт NVarChar, хотя процедура объявляет varchar(50). Сохраняем исходное преобразование.
        parameters.Add(new("@НомерДокумента", SqlDbType.NVarChar, values.Number));
        parameters.Add(new("@Описание", SqlDbType.NVarChar, values.Description));
        parameters.Add(new("@Защищен", SqlDbType.TinyInt, values.Protected ? (byte)1 : (byte)0));
        if (intent.PrintedFormId is { } printed) parameters.Add(new("@КодПечатнойФормы", SqlDbType.Int, printed));
        if (intent.OriginalStorageId is { } storage) parameters.Add(new("@КодХранилища", SqlDbType.Int, storage));
        parameters.Add(new("@ОсновноеИзображение", SqlDbType.Bit, intent.MakeMain ? 1 : 0));
        parameters.Add(new("@ТипИзображения", SqlDbType.Char, format));
        parameters.Add(new("@Страниц", SqlDbType.Int, stage.Artifact.Pages));
        return parameters.ToImmutable();
    }

    /// <summary>Проверяет конечную структуру закрытого промежуточного результата и исходное расширение ~GUID без открытия файлов и разрешения SQL.</summary>
    private static string ValidateOwnedStage(DocumentSaveStage stage, string basename)
    {
        ArgumentNullException.ThrowIfNull(stage); stage.Artifact.Validate();
        string format = stage.Artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF";
        if (stage.Token == Guid.Empty || stage.ArchiveId <= 0 || basename is null || basename.Length != 41 ||
            basename[0] != '~' || basename[37] != '.' || !Guid.TryParseExact(basename.AsSpan(1, 36), "D", out var fileId) ||
            fileId == Guid.Empty || !basename.AsSpan(38).Equals(format, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Original save requires an exact owned stage basename.");
        return format;
    }

    /// <summary>Читает только фактические положительные результаты Int32, как прежняя оболочка, не выдумывая отсутствующие идентификаторы.</summary>
    /// <remarks>On a failed RPC these values may still be the original target inputs. They support reconciliation,
    /// not automatic finalization or a successful file-save receipt. No numeric/string conversion is permitted.</remarks>
    internal static DocumentSaveIdentities? ObserveIdentities(ImmutableArray<DatabaseParameterObservation> outputs)
    {
        if (outputs.IsDefault) throw new ArgumentException("Output observations are unavailable.", nameof(outputs));
        int? document = null, image = null; bool sawDocument = false, sawImage = false;
        foreach (var output in outputs)
        {
            if (output is null) throw new ArgumentException("Invalid output observation.", nameof(outputs));
            if (output.Name == "@КодДокумента")
            {
                if (sawDocument) throw new InvalidDataException("Duplicate identity observation.");
                sawDocument = true;
                if (output.Value is int id && id > 0) document = id;
            }
            if (output.Name == "@КодИзображенияДокумента")
            {
                if (sawImage) throw new InvalidDataException("Duplicate identity observation.");
                sawImage = true;
                if (output.Value is int id && id > 0) image = id;
            }
        }
        return document is { } doc && image is { } img ? new(doc, img) : null;
    }
}
