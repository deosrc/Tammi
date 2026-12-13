namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// Which of an integration repository's clone URLs a clone uses.
/// </summary>
public enum CloneProtocol
{
    /// <summary>
    /// The SSH URL, e.g. <c>git@github.com:acme/api.git</c>. It's the default.
    /// </summary>
    Ssh,

    /// <summary>
    /// The HTTPS URL, e.g. <c>https://github.com/acme/api.git</c>.
    /// </summary>
    Https,
}
