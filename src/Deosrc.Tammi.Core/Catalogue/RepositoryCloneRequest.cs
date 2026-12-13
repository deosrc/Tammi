namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// What <see cref="RepositoryCloner.CloneAsync"/> clones, and where to.
/// </summary>
/// <param name="Url">The URL to clone from.</param>
/// <param name="ParentFolder">
/// The full path of the folder to clone into, e.g. a Monitored Folder. It's created if it doesn't exist.
/// </param>
/// <param name="FolderName">The clone's folder name, e.g. the repository's name. Surrounding spaces are removed.</param>
public sealed record RepositoryCloneRequest(string Url, string ParentFolder, string FolderName)
{
    /// <summary>
    /// The clone's full path, <c>&lt;parent folder&gt;/&lt;folder name&gt;</c>.
    /// </summary>
    public string Path => System.IO.Path.Combine(
        System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(ParentFolder.Trim())),
        FolderName.Trim());
}
