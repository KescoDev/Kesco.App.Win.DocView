using DocView.Domain;

namespace DocView.Application;

/// <summary>Необязательная навигация по папкам источника; список файлов и удерживаемое чтение остаются отдельными возможностями.</summary>
public interface IIncomingFolderBrowser
{
    /// <summary>Перечисляет одну ограниченную страницу непосредственных потомков без рекурсивного обхода файловой системы.</summary>
    ValueTask<IncomingDirectoryPage> ReadDirectoriesAsync(string? continuation, CancellationToken token);
}
