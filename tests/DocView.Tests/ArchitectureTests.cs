using System.Reflection;
using System.Runtime.Versioning;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

/// <summary>Compiled dependency guards for reusable MVVM code; no concrete UI or database runtime is needed.</summary>
public sealed class ArchitectureTests
{
    [Theory]
    [InlineData(typeof(WorkFolderKey), new string[0])]
    [InlineData(typeof(ArchiveBrowser), new[] { "DocView.Domain", "DocView.Imaging.Contracts" })]
    [InlineData(typeof(ArchiveInteractionController), new[] { "DocView.Domain", "DocView.Application", "DocView.Imaging.Contracts" })]
    public void SharedLayersHaveOnlyApprovedProjectDependenciesAndNoPlatformFramework(Type anchor, string[] allowed)
    {
        var assembly = anchor.Assembly;
        Assert.Equal(".NETCoreApp,Version=v10.0", assembly.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName);
        Assert.Null(assembly.GetCustomAttribute<TargetPlatformAttribute>());
        foreach (var reference in assembly.GetReferencedAssemblies())
        {
            string name = reference.Name!;
            if (name.StartsWith("DocView.")) Assert.Contains(name, allowed);
            Assert.DoesNotContain(name, new[] { "PresentationCore", "PresentationFramework", "WindowsBase", "System.Windows.Forms", "System.Drawing.Common", "Microsoft.Data.SqlClient", "System.Data.SqlClient", "Dapper" });
            Assert.False(name.StartsWith("Avalonia", StringComparison.Ordinal));
        }
    }
    [Fact]
    public void MvvmCommandsUseThePortableBclContractWithoutAUiRequeryDependency()
    {
        Assert.True(typeof(System.Windows.Input.ICommand).IsAssignableFrom(typeof(AsyncUiCommand)));
        Assert.Equal("System.ObjectModel", typeof(System.Windows.Input.ICommand).Assembly.GetName().Name);
        var core = typeof(ArchiveShellViewModel).Assembly;
        Assert.DoesNotContain(core.GetReferencedAssemblies(), x => x.Name is "PresentationCore" or "PresentationFramework" or "WindowsBase");
        foreach (var type in new[] { typeof(ArchiveShellViewModel), typeof(FolderNameEditorViewModel), typeof(SharedFolderMembershipViewModel), typeof(PreviewViewModel) })
            Assert.True(typeof(System.ComponentModel.INotifyPropertyChanged).IsAssignableFrom(type));
    }
}
