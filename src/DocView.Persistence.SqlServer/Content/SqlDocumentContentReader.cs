using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Полный каталог содержимого и места копий только для чтения через зафиксированный источник и прежние представления документов и изображений.</summary>
/// <remarks>Used by B10 content controllers, separately from SqlStandImageCatalog's established main-preview port.
/// Does not execute local discovery/replication procedures. Local machine matching is an explicit stand policy;
/// remaining copies use their configured network root. SQL uses features available in SQL2008R2, not runtime-verified there.
/// DataAccess owns every connection/reader; methods may overlap and caller owns their cancellable tasks.</remarks>
public sealed partial class SqlDocumentContentReader(IDatabaseExecutor database,string machineName):IDocumentContentReader,IArchiveLocationProvider,IElectronicFormReader,IDocumentPageRotationReader,IDocumentImageRotationReader
{
    /// <inheritdoc />
    public async Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context,int documentId,CancellationToken token)
    {
        var values=new Dictionary<string,object?>{["DocumentId"]=documentId};var (prelude,filter)=DocumentReadSql.For(context,values);
        var rows=await Query<ContentRow>("Content.Catalog",prelude+$$"""
            SELECT TOP (1025) d.КодДокумента AS DocumentId,
            d.КодИзображенияДокументаОсновного AS MainImageId,
            CAST (CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументыДанные data
                    WHERE data.КодДокумента = d.КодДокумента) THEN 1
                ELSE 0
                END AS bit) AS HasElectronicData,
            {{ImageProjection}},
            0 AS Rotation
            FROM dbo.vwДокументы d
            LEFT
            JOIN dbo.vwИзображенияДокументов i ON i.КодДокумента = d.КодДокумента
            LEFT
            JOIN dbo.vwПечатныеФормы form ON form.КодПечатнойФормы = i.КодПечатнойФормы
            WHERE d.КодДокумента = @DocumentId
            AND ({{filter}})
            ORDER BY i.Сохранено DESC,
            i.КодИзображенияДокумента DESC;
            """,values,token).ConfigureAwait(false);
        if(rows.Count==0)return null;
        var first=rows[0];
        if(rows.Any(x=>x.DocumentId!=documentId||x.MainImageId!=first.MainImageId||x.HasElectronicData!=first.HasElectronicData))
            throw new InvalidDataException("Inconsistent content snapshot.");
        var result=new DocumentContentSnapshot(documentId,first.MainImageId,first.HasElectronicData,
            rows.Where(x=>x.ImageId is not null).Select(x=>x.Metadata()).ToArray());
        DocumentContentCatalog.Validate(result,documentId);return result;
    }

    /// <inheritdoc />
    public async Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context,int documentId,CancellationToken token)
    {
        var values=new Dictionary<string,object?>{["DocumentId"]=documentId};var (prelude,filter)=DocumentReadSql.For(context,values);
        var rows=await Query<ElectronicFormMetadata>("Content.ElectronicForm",prelude+$$"""
            SELECT TOP (2) d.КодДокумента AS DocumentId,
            d.КодТипаДокумента AS TypeId,
            CAST (CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументыДанные data
                    WHERE data.КодДокумента = d.КодДокумента) THEN 1
                ELSE 0
                END AS bit) AS HasElectronicData,
            CAST (CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.vwИзображенияДокументов image
                    WHERE image.КодДокумента = d.КодДокумента) THEN 1
                ELSE 0
                END AS bit) AS HasImages,
            type.URL AS UrlTemplate
            FROM dbo.vwДокументы d
            INNER
            JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента = d.КодТипаДокумента
            WHERE d.КодДокумента = @DocumentId
            AND ({{filter}});
            """,values,token).ConfigureAwait(false);
        if(rows.Count>1||rows.Any(x=>x.DocumentId!=documentId))throw new InvalidDataException("Invalid electronic form scope.");
        return rows.SingleOrDefault();
    }

    /// <inheritdoc />
    public async Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context,int documentId,int imageId,int pageIndex,CancellationToken token)
    {
        if(pageIndex<0||imageId<=0||documentId<=0)throw new ArgumentOutOfRangeException(nameof(imageId));
        var values=new Dictionary<string,object?>{["DocumentId"]=documentId,["ImageId"]=imageId,["PageNumber"]=checked(pageIndex+1)};
        var (prelude,filter)=DocumentReadSql.For(context,values);
        var rows=await Query<ContentRow>("Content.ImagePage",prelude+$$"""
            SELECT TOP (2) d.КодДокумента AS DocumentId,
            d.КодИзображенияДокументаОсновного AS MainImageId,
            CAST (0 AS bit) AS HasElectronicData,
            {{ImageProjection}},
            ISNULL (rotation.УголПоворота, 0) AS Rotation
            FROM dbo.vwДокументы d
            INNER
            JOIN dbo.vwИзображенияДокументов i ON i.КодДокумента = d.КодДокумента
            LEFT
            JOIN dbo.vwПечатныеФормы form ON form.КодПечатнойФормы = i.КодПечатнойФормы
            LEFT
            JOIN dbo.vwИзображенияДокументовСтраницы rotation ON rotation.КодИзображенияДокумента = i.КодИзображенияДокумента
            AND rotation.НомерСтраницы = @PageNumber
            WHERE d.КодДокумента = @DocumentId
            AND i.КодИзображенияДокумента = @ImageId
            AND ({{filter}});
            """,values,token).ConfigureAwait(false);
        if(rows.Count==0)return null;
        if(rows.Count!=1||rows[0].DocumentId!=documentId||rows[0].ImageId!=imageId||rows[0].Rotation is not(0 or 90 or 180 or 270))
            throw new InvalidDataException("Invalid image page metadata.");
        return new(rows[0].Metadata(),rows[0].Rotation/90);
    }

    /// <inheritdoc />
    async Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context,int documentId,int imageId,CancellationToken token)
    {
        var values=new Dictionary<string,object?>{["DocumentId"]=documentId,["ImageId"]=imageId,["MachineName"]=machineName};
        var (prelude,filter)=DocumentReadSql.For(context,values);
        var rows=await Query<CopyRow>("Content.Copies",prelude+$$"""
            SELECT TOP (17) i.КодИзображенияДокумента AS ImageId,
            a.КодАрхиваИзображений AS ArchiveId,
            a.АрхивИзображений AS Name,
            CASE WHEN a.Сервер = @MachineName THEN a.ЛокальныйПуть
            ELSE a.СетевойПуть
            END AS Root,
            CAST (CASE WHEN a.Сервер = @MachineName THEN 1
                ELSE 0
                END AS bit) AS IsLocal
            FROM dbo.vwДокументы d
            INNER
            JOIN dbo.vwИзображенияДокументов i ON i.КодДокумента = d.КодДокумента
            LEFT
            JOIN dbo.АрхивыИзображений_ИзображенияДокументов copy ON copy.КодИзображенияДокумента = i.КодИзображенияДокумента
            LEFT
            JOIN dbo.АрхивыИзображений a ON a.КодАрхиваИзображений = copy.КодАрхиваИзображений
            WHERE d.КодДокумента = @DocumentId
            AND i.КодИзображенияДокумента = @ImageId
            AND ({{filter}})
            ORDER BY IsLocal DESC,
            a.АрхивИзображений,
            a.КодАрхиваИзображений;
            """,values,token).ConfigureAwait(false);
        if(rows.Count==0)return null;
        if(rows.Count>DocumentContentCatalog.MaximumCopies||rows.Any(x=>x.ImageId!=imageId))throw new InvalidDataException("Invalid image copy scope.");
        return rows.Where(x=>x.ArchiveId is not null).Select(x=>new ArchiveImageLocation(x.ArchiveId!.Value,
            x.Name??throw new InvalidDataException("Missing archive name."),x.Root??throw new InvalidDataException("Missing archive root."),x.IsLocal)).ToArray();
    }

    private const string ImageProjection="""
        i.КодИзображенияДокумента AS ImageId,i.Сохранено AS SavedAt,i.Сохранил AS SavedBy,
        i.Изменено AS ModifiedAt,i.Изменил AS ModifiedBy,i.КодХранилища AS OriginalStorageId,
        i.ИзмененоХранилище AS StorageModifiedAt,i.ИзменилХранилище AS StorageModifiedBy,
        RTRIM(i.ТипИзображения) AS Format,i.Страниц AS Pages,CONVERT(bigint,i.Размер) AS Bytes,
        i.КодПечатнойФормы AS PrintedFormId,ISNULL(form.ПечатнаяФорма,'') AS PrintedFormName
        """;

    private async Task<IReadOnlyList<T>> Query<T>(string operation,string sql,object values,CancellationToken token)
    {try{return await database.QueryAsync<T>(operation,sql,values,token).ConfigureAwait(false);}
        catch(DatabaseFailureException error){throw new ArchiveAccessException(error.OperationId.ToString(),error.Kind==DatabaseFailureKind.Timeout);}}

    private sealed record CopyRow(int ImageId,int? ArchiveId,string? Name,string? Root,bool IsLocal);
    private sealed record ContentRow(int DocumentId,int? MainImageId,bool HasElectronicData,int? ImageId,
        DateTime? SavedAt,int? SavedBy,DateTime? ModifiedAt,int? ModifiedBy,int? OriginalStorageId,
        DateTime? StorageModifiedAt,int? StorageModifiedBy,string? Format,int? Pages,long? Bytes,
        int? PrintedFormId,string PrintedFormName,int Rotation=0)
    {
        internal DocumentImageMetadata Metadata()=>new(ImageId??throw new InvalidDataException("Missing image identity."),DocumentId,
            SavedAt??throw new InvalidDataException("Missing saved timestamp."),SavedBy??0,ModifiedAt??default,ModifiedBy??0,
            OriginalStorageId??-1,StorageModifiedAt??default,StorageModifiedBy??0,Format?.ToUpperInvariant()??"",Pages??-1,Bytes??-1,
            PrintedFormId,PrintedFormName);
    }
}
