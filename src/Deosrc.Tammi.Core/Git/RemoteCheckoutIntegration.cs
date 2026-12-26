namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// What to do with an existing local branch's difference from its remote-tracking branch when checking that out.
/// </summary>
public enum RemoteCheckoutIntegration
{
    /// <summary>Check out the local branch as it is.</summary>
    None,

    /// <summary>Fast-forward the local branch, or merge the remote branch into it if that isn't possible.</summary>
    Merge,

    /// <summary>Rebase the local branch onto the remote branch.</summary>
    Rebase,
}
