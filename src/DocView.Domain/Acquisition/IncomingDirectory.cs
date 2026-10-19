using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Один непосредственный дочерний каталог без точки повторного анализа; не произвольная абсолютная цель навигации.</summary>
public sealed record IncomingDirectory(string Name);
/// <summary>Ограниченная страница каталогов с курсором имени, привязанным к источнику.</summary>
public sealed record IncomingDirectoryPage(ImmutableArray<IncomingDirectory> Items, string? Continuation);
