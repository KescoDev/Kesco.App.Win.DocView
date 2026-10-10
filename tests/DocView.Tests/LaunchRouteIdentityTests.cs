using DocView.Infrastructure;

namespace DocView.Tests;

public sealed class LaunchRouteIdentityTests
{
    [Fact]
    public void StandIsolationRequiresExplicitIdentityAndExactSyntheticMode()
    {
        string id = Guid.NewGuid().ToString("N");
        Assert.Null(StartupCommandLine.Parse(["--demo"]).SyntheticInvocation);
        var synthetic = StartupCommandLine.Parse(["--demo", "--synthetic-invocation", id]);
        Assert.Equal(Guid.ParseExact(id, "N"), synthetic.SyntheticInvocation);
        Assert.Equal(new[] { "--demo" }, synthetic.RemainingArguments);
        Assert.Equal("SyntheticModeRequired", Assert.Throws<StartupOptionException>(() =>
            StartupCommandLine.Parse(["--synthetic-invocation", id])).IssueCode);
        Assert.Equal("SyntheticModeRequired", Assert.Throws<StartupOptionException>(() =>
            StartupCommandLine.Parse(["--demo-arbitrary", "--synthetic-invocation", id])).IssueCode);
        Assert.Equal("SyntheticInvocationInvalid", Assert.Throws<StartupOptionException>(() =>
            StartupCommandLine.Parse(["--demo", "--synthetic-invocation", Guid.Empty.ToString("N")])).IssueCode);
    }

    [Fact]
    public void ProductionIdentityIsStableAndSeparatesRealUsersAndSessions()
    {
        string primary = LaunchRouteIdentity.Create("S-1-5-21-123", 2);
        Assert.Equal(primary, LaunchRouteIdentity.Create("S-1-5-21-123", 2));
        Assert.NotEqual(primary, LaunchRouteIdentity.Create("S-1-5-21-124", 2));
        Assert.NotEqual(primary, LaunchRouteIdentity.Create("S-1-5-21-123", 3));
        Assert.StartsWith("DocView.Launch.v2.", primary);
    }

    [Fact]
    public void ExplicitSyntheticNamespacesCannotJoinProductionOrAnotherInvocation()
    {
        var first = Guid.NewGuid();
        string route = LaunchRouteIdentity.Create("synthetic-owner", 2, first);
        Assert.Equal(route, LaunchRouteIdentity.Create("synthetic-owner", 2, first));
        Assert.NotEqual(route, LaunchRouteIdentity.Create("synthetic-owner", 2));
        Assert.NotEqual(route, LaunchRouteIdentity.Create("synthetic-owner", 2, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => LaunchRouteIdentity.Create("synthetic-owner", 2, Guid.Empty));
    }
}
