using Bunit;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.UI.Workspaces;
using Microsoft.Extensions.DependencyInjection;

namespace Deosrc.Tammi.UI.Tests.Workspaces;

public sealed class MarkdownNoteTests : BunitContext
{
    private readonly RecordingLauncher _launcher = new();

    public MarkdownNoteTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IProcessLauncher>(_launcher);
    }

    [Fact]
    public void OpensOnlyWebAndMailLinks()
    {
        var note = Render<MarkdownNote>(p => p.Add(c => c.Markdown, "[site](https://example.com)"));

        note.Instance.OpenLink("https://example.com/");
        note.Instance.OpenLink("file:///etc/passwd");

        Assert.Equal(["https://example.com/"], _launcher.Opened);
    }

    private sealed class RecordingLauncher : ProcessLauncherBase
    {
        public List<string> Opened { get; } = [];

        public override string? FindExecutable(string name) => null;

        public override void Open(string target) => Opened.Add(target);
    }
}
