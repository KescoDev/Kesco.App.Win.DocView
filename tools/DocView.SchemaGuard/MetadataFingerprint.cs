using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

namespace DocView.SchemaGuard;

/// <summary>A versioned, reviewable fingerprint of catalog definitions, never table rows or identity counters.</summary>
public sealed record CatalogFingerprint(int Version, IReadOnlyList<CatalogSection> Sections);

/// <summary>One stable metadata category; a mismatch directs the developer to the separate full comparison.</summary>
public sealed record CatalogSection(string Database, int Category, int Rows, string Hash);

/// <summary>Fast build gate: reads catalog metadata in one round trip per database and hashes ordered, typed values.</summary>
/// <remarks>
/// Dedicated SQL Server 2022 stand tooling, not a production provider. Uses no DDL, temp tables or application data.
/// Each call owns/disposes one Windows-authenticated connection/reader. No retries or baseline updates.
/// Captures definitions and constraint/index/trigger state; ignores row counts, auto statistics, object timestamps,
/// current identity values and security principals. The 2008 R2 runtime target does not apply to these stand catalogs.
/// </remarks>
public static class MetadataFingerprint
{
    /// <summary>Returns stable SHA-256 sections after checking metadata visibility; caller owns the resulting immutable values.</summary>
    public static CatalogFingerprint Read()
    {
        var sections = new List<CatalogSection>();
        using var connection = new SqlConnection("Server=localhost;Database=master;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=2;ConnectRetryCount=0;Application Name=DocView.SchemaGuard");
        connection.Open();
        foreach (string database in new[] { "Документы", "Справочники", "Инвентаризация" })
        {
            connection.ChangeDatabase(database);
            using var command = connection.CreateCommand();
            command.CommandText = CatalogSql;
            command.CommandTimeout = 3;
            using var reader = command.ExecuteReader();
            int category = 0;
            do
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                int rows = 0;
                while (reader.Read())
                {
                    rows++;
                    for (int i = 0; i < reader.FieldCount; i++) Append(hash, reader.GetValue(i));
                    hash.AppendData([255]);
                }
                sections.Add(new(database, category++, rows, Convert.ToHexString(hash.GetHashAndReset())));
            } while (reader.NextResult());
        }
        return new(1, sections);
    }

    /// <summary>Compares all sections by identity and digest; missing/extra categories also fail closed.</summary>
    public static IReadOnlyList<string> Compare(CatalogFingerprint expected, CatalogFingerprint actual)
    {
        if (expected.Version != 1 || actual.Version != 1) return ["Unsupported catalog fingerprint version."];
        var left = expected.Sections.ToDictionary(x => (x.Database, x.Category));
        var right = actual.Sections.ToDictionary(x => (x.Database, x.Category));
        return left.Keys.Union(right.Keys).Where(key => left.GetValueOrDefault(key) != right.GetValueOrDefault(key))
            .Select(key => $"{key.Database}, catalog category {key.Category}").ToArray();
    }

    private static void Append(IncrementalHash hash, object value)
    {
        byte[] data = value switch
        {
            DBNull => [0],
            byte[] bytes => bytes,
            IFormattable formatted => Encoding.UTF8.GetBytes(formatted.ToString(null, CultureInfo.InvariantCulture)),
            _ => Encoding.UTF8.GetBytes(value.ToString()!)
        };
        hash.AppendData(Encoding.UTF8.GetBytes(value.GetType().FullName!));
        hash.AppendData([0]);
        hash.AppendData(BitConverter.GetBytes(data.Length));
        hash.AppendData(data);
    }

    // Ordered categories deliberately exclude dynamic data/statistics. Definitions remain inside the hash process.
    internal const string CatalogSql = """
        SET NOCOUNT ON;
        IF HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION') <> 1
            RAISERROR('Metadata visibility required',16,1);
        SELECT collation_name,compatibility_level FROM sys.databases WHERE name=DB_NAME();
        SELECT s.name,o.name,o.type,OBJECT_SCHEMA_NAME(o.parent_object_id),OBJECT_NAME(o.parent_object_id)
        FROM sys.objects o JOIN sys.schemas s ON s.schema_id=o.schema_id
        WHERE o.is_ms_shipped=0 AND o.type<>'IT' ORDER BY s.name,o.name,o.type;
        SELECT OBJECT_SCHEMA_NAME(c.object_id),OBJECT_NAME(c.object_id),c.column_id,c.name,
            SCHEMA_NAME(ct.schema_id),TYPE_NAME(c.user_type_id),c.max_length,c.precision,c.scale,c.collation_name,
            c.is_nullable,c.is_ansi_padded,c.is_rowguidcol,c.is_identity,c.is_computed,c.is_filestream,c.is_sparse,c.is_column_set,
            c.generated_always_type,c.encryption_type,c.is_hidden,cc.definition,cc.is_persisted,
            ic.seed_value,ic.increment_value,ic.is_not_for_replication
        FROM sys.columns c JOIN sys.objects o ON o.object_id=c.object_id
        JOIN sys.types ct ON ct.user_type_id=c.user_type_id
        LEFT JOIN sys.computed_columns cc ON cc.object_id=c.object_id AND cc.column_id=c.column_id
        LEFT JOIN sys.identity_columns ic ON ic.object_id=c.object_id AND ic.column_id=c.column_id
        WHERE o.is_ms_shipped=0 AND o.type<>'IT' ORDER BY OBJECT_SCHEMA_NAME(c.object_id),OBJECT_NAME(c.object_id),c.column_id;
        SELECT OBJECT_SCHEMA_NAME(m.object_id),OBJECT_NAME(m.object_id),m.definition,m.uses_ansi_nulls,m.uses_quoted_identifier,
            m.is_schema_bound,m.uses_database_collation,m.is_recompiled,m.null_on_null_input,m.execute_as_principal_id,m.uses_native_compilation
        FROM sys.sql_modules m JOIN sys.objects o ON o.object_id=m.object_id WHERE o.is_ms_shipped=0
        ORDER BY OBJECT_SCHEMA_NAME(m.object_id),OBJECT_NAME(m.object_id);
        SELECT OBJECT_SCHEMA_NAME(parent_object_id),OBJECT_NAME(parent_object_id),name,parent_column_id,definition,
            is_disabled,is_not_trusted,is_not_for_replication FROM sys.check_constraints ORDER BY object_id;
        SELECT OBJECT_SCHEMA_NAME(parent_object_id),OBJECT_NAME(parent_object_id),name,parent_column_id,definition
        FROM sys.default_constraints ORDER BY object_id;
        SELECT OBJECT_SCHEMA_NAME(f.parent_object_id),OBJECT_NAME(f.parent_object_id),f.name,
            OBJECT_SCHEMA_NAME(f.referenced_object_id),OBJECT_NAME(f.referenced_object_id),f.delete_referential_action,f.update_referential_action,
            f.is_disabled,f.is_not_trusted,f.is_not_for_replication,c.constraint_column_id,c.parent_column_id,c.referenced_column_id
        FROM sys.foreign_keys f JOIN sys.foreign_key_columns c ON c.constraint_object_id=f.object_id ORDER BY f.object_id,c.constraint_column_id;
        SELECT OBJECT_SCHEMA_NAME(i.object_id),OBJECT_NAME(i.object_id),i.name,i.type,i.is_unique,i.is_primary_key,i.is_unique_constraint,
            i.fill_factor,i.is_padded,i.is_disabled,i.is_hypothetical,i.ignore_dup_key,i.allow_row_locks,i.allow_page_locks,i.filter_definition,
            i.optimize_for_sequential_key,d.name,c.index_column_id,c.column_id,c.key_ordinal,c.partition_ordinal,c.is_descending_key,c.is_included_column
        FROM sys.indexes i JOIN sys.objects o ON o.object_id=i.object_id LEFT JOIN sys.data_spaces d ON d.data_space_id=i.data_space_id
        LEFT JOIN sys.index_columns c ON c.object_id=i.object_id AND c.index_id=i.index_id
        WHERE o.is_ms_shipped=0 AND o.type<>'IT' ORDER BY i.object_id,i.index_id,c.index_column_id;
        SELECT OBJECT_SCHEMA_NAME(t.object_id),t.name,t.parent_class,t.is_disabled,t.is_not_for_replication,e.type,
            OBJECTPROPERTY(t.object_id,'ExecIsFirstInsertTrigger'),OBJECTPROPERTY(t.object_id,'ExecIsLastInsertTrigger'),
            OBJECTPROPERTY(t.object_id,'ExecIsFirstUpdateTrigger'),OBJECTPROPERTY(t.object_id,'ExecIsLastUpdateTrigger'),
            OBJECTPROPERTY(t.object_id,'ExecIsFirstDeleteTrigger'),OBJECTPROPERTY(t.object_id,'ExecIsLastDeleteTrigger')
        FROM sys.triggers t LEFT JOIN sys.trigger_events e ON e.object_id=t.object_id WHERE t.is_ms_shipped=0 ORDER BY t.object_id,e.type;
        SELECT OBJECT_SCHEMA_NAME(p.object_id),OBJECT_NAME(p.object_id),p.parameter_id,p.name,SCHEMA_NAME(pt.schema_id),TYPE_NAME(p.user_type_id),
            p.max_length,p.precision,p.scale,p.is_output,p.is_cursor_ref,p.has_default_value,p.default_value,p.is_xml_document,p.is_readonly
        FROM sys.parameters p JOIN sys.objects o ON o.object_id=p.object_id JOIN sys.types pt ON pt.user_type_id=p.user_type_id
        WHERE o.is_ms_shipped=0 ORDER BY p.object_id,p.parameter_id;
        SELECT SCHEMA_NAME(t.schema_id),t.name,t.system_type_id,t.max_length,t.precision,t.scale,t.collation_name,t.is_nullable,t.is_assembly_type,t.is_table_type
        FROM sys.types t WHERE t.is_user_defined=1 ORDER BY t.schema_id,t.name;
        SELECT class,major_id,minor_id,name,CONVERT(nvarchar(max),value),SQL_VARIANT_PROPERTY(value,'BaseType')
        FROM sys.extended_properties ORDER BY class,major_id,minor_id,name;
        SELECT OBJECT_SCHEMA_NAME(t.object_id),t.name,t.lob_data_space_id,t.filestream_data_space_id,t.lock_escalation,t.is_memory_optimized,
            t.durability,t.temporal_type,t.is_filetable,p.index_id,p.partition_number,p.data_compression
        FROM sys.tables t JOIN sys.partitions p ON p.object_id=t.object_id WHERE t.is_ms_shipped=0 ORDER BY t.object_id,p.index_id,p.partition_number;
        SELECT a.name,a.clr_name,a.permission_set,f.file_id,f.name,f.content
        FROM sys.assemblies a LEFT JOIN sys.assembly_files f ON f.assembly_id=a.assembly_id WHERE a.is_user_defined=1 ORDER BY a.name,f.file_id;
        SELECT SCHEMA_NAME(schema_id),name,base_object_name FROM sys.synonyms ORDER BY schema_id,name;
        SELECT OBJECT_SCHEMA_NAME(s.object_id),OBJECT_NAME(s.object_id),s.name,s.no_recompute,s.user_created,s.has_filter,s.filter_definition,
            c.stats_column_id,c.column_id FROM sys.stats s JOIN sys.stats_columns c ON c.object_id=s.object_id AND c.stats_id=s.stats_id
        JOIN sys.objects o ON o.object_id=s.object_id WHERE s.auto_created=0 AND o.is_ms_shipped=0 AND o.type<>'IT' ORDER BY s.object_id,s.stats_id,c.stats_column_id;
        """;
}
