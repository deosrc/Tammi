namespace Deosrc.Tammi.UI.Components;

/// <summary>
/// The user renaming a tab of a <see cref="TabBar"/>.
/// </summary>
/// <param name="Item">The tab.</param>
/// <param name="Name">The name they gave it, or <c>null</c> or blank to remove the name they gave it before.</param>
public sealed record TabBarRename(TabBarItem Item, string? Name);
