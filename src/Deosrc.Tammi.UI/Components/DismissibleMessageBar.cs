using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Deosrc.Tammi.UI.Components;

/// <summary>
/// A <see cref="FluentMessageBar"/> that says when the user dismisses it. Fluent's own only hides itself, with no event,
/// so the message comes back when its parent next renders.
/// </summary>
public sealed class DismissibleMessageBar(LibraryConfiguration configuration) : FluentMessageBar(configuration)
{
    /// <summary>
    /// Called when the user dismisses the message. It should clear what the message is shown for: the bar doesn't hide
    /// itself.
    /// </summary>
    [Parameter]
    public EventCallback OnDismiss { get; set; }

    /// <inheritdoc />
    protected override Task DismissClickAsync() => OnDismiss.InvokeAsync();
}
