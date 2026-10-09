using DocView.DataAccess;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;

namespace DocView.Tests;

public sealed class LegacyDatabaseConfigurationTests
{
    private const string RegistryValue = "Server=registry.example;Database=reg;Integrated Security=true;Encrypt=true;TrustServerCertificate=false";
    private const string EnvironmentValue = "Server=env.example;Database=env;User Id=test;Password=synthetic-secret;Encrypt=false;Connect Timeout=11;Application Name=custom";
    [Theory]
    [InlineData(LegacyDatabaseRole.Users,"DS_user")]
    [InlineData(LegacyDatabaseRole.Documents,"DS_doc")]
    [InlineData(LegacyDatabaseRole.Persons,"DS_person")]
    [InlineData(LegacyDatabaseRole.Accounting,"DS_buh")]
    public void ExactLegacyKeysUseRegistryWithoutReadingEnvironment(LegacyDatabaseRole role, string key)
    {
        var port = new Sources(); port.Registry[key] = RegistryValue; port.Environment[key] = EnvironmentValue;
        var value = LegacyDatabaseConnections.Resolve(role, port);
        Assert.Equal(key, value.Key); Assert.Equal(DatabaseConfigurationSource.HKCU, value.Source);
        Assert.Empty(port.EnvironmentReads); Assert.Equal("registry.example", new SqlConnectionStringBuilder(value.RequiredValue()).DataSource);
        Assert.DoesNotContain(RegistryValue, value.ToString());
    }
    [Fact]
    public void MissingKeysIndependentlyUseEnvironmentAndDoNotDeriveAnyOtherConnection()
    {
        var port = new Sources(); port.Registry["DS_doc"] = RegistryValue; port.Environment["DS_person"] = EnvironmentValue;
        var values = LegacyDatabaseConnections.Resolve(port);
        Assert.Equal(DatabaseConfigurationSource.HKCU, values[LegacyDatabaseRole.Documents].Source);
        Assert.Equal(DatabaseConfigurationSource.Environment, values[LegacyDatabaseRole.Persons].Source);
        Assert.Equal(DatabaseConfigurationSource.Missing, values[LegacyDatabaseRole.Users].Source);
        Assert.Equal(DatabaseConfigurationSource.Missing, values[LegacyDatabaseRole.Accounting].Source);
        var person = new SqlConnectionStringBuilder(values[LegacyDatabaseRole.Persons].RequiredValue());
        Assert.False(person.IntegratedSecurity); Assert.Equal("custom", person.ApplicationName); Assert.Equal(11, person.ConnectTimeout);
        Assert.Equal("synthetic-secret", person.Password); Assert.Equal("env", person.InitialCatalog);
        Assert.DoesNotContain("synthetic-secret", values[LegacyDatabaseRole.Persons].ToString());
        Assert.Equal("Missing", Assert.Throws<DatabaseConfigurationException>(() => values[LegacyDatabaseRole.Users].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance)).Code);
    }
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Password=synthetic-secret")]
    [InlineData("Server=example;Database=test;Invalid=synthetic-secret")]
    public void ExistingInvalidRegistryNeverFallsBackOrLeaksParserInput(string invalid)
    {
        var port = new Sources(); port.Registry["DS_doc"] = invalid; port.Environment["DS_doc"] = EnvironmentValue;
        var error = Assert.Throws<DatabaseConfigurationException>(() => LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents, port));
        Assert.Empty(port.EnvironmentReads); Assert.Null(error.InnerException); Assert.DoesNotContain("synthetic-secret", error.ToString());
    }
    [Fact]
    public void RegistryTypeAndAccessFailuresDoNotBecomeAbsence()
    {
        var port = new Sources(); port.Registry["DS_doc"] = 7;
        Assert.Equal("RegistryTypeInvalid", Assert.Throws<DatabaseConfigurationException>(() => LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents, port)).Code);
        port.Failure = new UnauthorizedAccessException("synthetic-secret");
        Assert.Equal("RegistryAccessFailed", Assert.Throws<DatabaseConfigurationException>(() => LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents, port)).Code);
        Assert.Empty(port.EnvironmentReads);
    }
    [Fact]
    public void AliasesAreIgnoredAndFactoryUsesOnlyItsOwnRoleWithoutConnecting()
    {
        var port = new Sources(); port.Environment["DOCVIEW_SQL_SERVER"] = "localhost"; port.Environment["DS_DOC"] = EnvironmentValue;
        Assert.False(LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents, port).Configured);
        foreach (var role in Enum.GetValues<LegacyDatabaseRole>()) port.Environment[LegacyDatabaseConnections.KeyFor(role)] = $"Server={role}.example;Database={role};Integrated Security=true;Command Timeout=19";
        var values = LegacyDatabaseConnections.Resolve(port);
        foreach (var role in Enum.GetValues<LegacyDatabaseRole>())
        {
            var executor = values[role].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance);
            var field = typeof(SqlDatabaseExecutor).GetField("connectionString", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var builder = new SqlConnectionStringBuilder((string)field.GetValue(executor)!);
            Assert.Equal(role.ToString(), builder.InitialCatalog); Assert.Equal(role+".example", builder.DataSource);
            Assert.Equal("DocView", builder.ApplicationName);
            Assert.True(builder.TrustServerCertificate);
            var wsid = typeof(SqlDatabaseExecutor).GetField("resolveLegacyWorkstation", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            Assert.Equal(role == LegacyDatabaseRole.Documents, (bool)wsid.GetValue(executor)!);
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitCertificateTrustOverridesDefaultWithoutChangingOtherOptions(bool trust)
    {
        var port = new Sources();
        port.Registry["DS_doc"] = RegistryValue + ";TrustServerCertificate=" + trust;
        var builder = new SqlConnectionStringBuilder(LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents,port).RequiredValue());
        Assert.Equal(trust,builder.TrustServerCertificate);
        Assert.Equal(new SqlConnectionStringBuilder(RegistryValue).Encrypt,builder.Encrypt);
        Assert.True(builder.IntegratedSecurity); Assert.Equal("registry.example",builder.DataSource);
    }
    [Theory]
    [InlineData(RegistryValueKind.String)]
    [InlineData(RegistryValueKind.ExpandString)]
    public void ActualWindowsRegistryAcceptsBothStringKindsWithStandardExpansion(RegistryValueKind kind)
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = @"SOFTWARE\DocView.Tests\" + Guid.NewGuid().ToString("N");
        try
        {
            using (var root=Registry.CurrentUser.CreateSubKey(path))
                root.SetValue("DS_doc","Server=fixture.example;Database=fixture;Integrated Security=true;Application Name=%SystemRoot%",kind);
            var source=new LegacyDatabaseConnections.CurrentUserSource(path);
            var value=LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents,source);
            var builder=new SqlConnectionStringBuilder(value.RequiredValue());
            Assert.Equal(DatabaseConfigurationSource.HKCU,value.Source);
            Assert.Equal(kind==RegistryValueKind.String ? "%SystemRoot%" : Environment.ExpandEnvironmentVariables("%SystemRoot%"),builder.ApplicationName);
            Assert.True(builder.TrustServerCertificate);
            using (var root=Registry.CurrentUser.OpenSubKey(path,writable:true)!) root.SetValue("DS_doc",42,RegistryValueKind.DWord);
            Assert.Equal("RegistryTypeInvalid",Assert.Throws<DatabaseConfigurationException>(()=>LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents,source)).Code);
        }
        finally {Registry.CurrentUser.DeleteSubKeyTree(path,throwOnMissingSubKey:false);}
    }
    private sealed class Sources : ILegacyDatabaseConfigurationSource
    {
        internal Dictionary<string,object?> Registry { get; } = new(StringComparer.Ordinal);
        internal Dictionary<string,string> Environment { get; } = new(StringComparer.Ordinal);
        internal List<string> EnvironmentReads { get; } = [];
        internal Exception? Failure;
        public (bool Exists,object? Value) ReadRegistry(string key)
        { if (Failure is not null) throw Failure; return (Registry.TryGetValue(key,out var value),value); }
        public string? ReadEnvironment(string key) { EnvironmentReads.Add(key); return Environment.GetValueOrDefault(key); }
    }
}
