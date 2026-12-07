using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Deosrc.Tammi.Core.Agents;
using Deosrc.Tammi.Core.Tests.Platform.Pty;
using Deosrc.Tammi.Core.Tests.Settings;
using Deosrc.Tammi.Core.Workspaces;
using Microsoft.Extensions.Time.Testing;

namespace Deosrc.Tammi.Core.Tests.Agents;

public sealed class WorkspaceAgentInterruptionTests : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tammi-tests-");
    private readonly RecordingPtyService _pty = new();
    private readonly AgentHookServer _server = new();
    private readonly HttpClient _client = new();
    private readonly WorkspaceAgents _agents;
    private readonly Workspace _workspace;

    public WorkspaceAgentInterruptionTests()
    {
        _agents = new WorkspaceAgents(
            new AgentLauncher(_pty, _server), new InMemorySettingsStore(new()), new FakeTimeProvider());
        _workspace = new Workspace
        {
            Id = Workspace.NewId(),
            Name = "one",
            Folder = _root.FullName,
            Repositories = [],
        };
        Directory.CreateDirectory(_workspace.MetadataFolder);
    }

    public async ValueTask DisposeAsync()
    {
        await _agents.DisposeAsync();
        await _server.DisposeAsync();
        _client.Dispose();
        _root.Delete(recursive: true);
    }

    [Theory]
    [InlineData("UserPromptSubmit")]
    [InlineData("PermissionRequest")]
    public async Task ResumeAsync_AfterClosingTheAgentPartWayThroughItsWork_IsInterrupted(string lastEvent)
    {
        var agent = await StartAsync();
        Assert.False(agent.Interrupted);
        await SendAsync(lastEvent);
        await WaitForRecordedAsync(unfinished: true);
        await _agents.CloseAsync(agent);

        var resumed = await ResumeAsync();

        Assert.True(resumed.Interrupted);
        Assert.True((await SessionAsync()).Unfinished);
    }

    [Fact]
    public async Task ResumeAsync_AfterTheAgentFinishedItsTurn_IsNotInterrupted()
    {
        var agent = await StartAsync();
        await SendAsync("UserPromptSubmit");
        await WaitForRecordedAsync(unfinished: true);
        await SendAsync("Stop");
        await WaitForRecordedAsync(unfinished: false);
        await _agents.CloseAsync(agent);

        Assert.False((await ResumeAsync()).Interrupted);
    }

    [Fact]
    public async Task Interrupted_WhenTheResumedAgentIsOnlyIdle_StaysForTheNextResume()
    {
        var resumed = await ResumeInterruptedAsync();

        await SendAsync("Stop");

        Assert.True(resumed.Interrupted);
        await _agents.CloseAsync(resumed);
        Assert.True((await ResumeAsync()).Interrupted);
    }

    [Fact]
    public async Task Interrupted_WhenTheAgentStartsWorking_IsCleared()
    {
        var resumed = await ResumeInterruptedAsync();

        await SendAsync("UserPromptSubmit");

        Assert.False(resumed.Interrupted);
        await SendAsync("Stop");
        await WaitForRecordedAsync(unfinished: false);
    }

    [Fact]
    public async Task DismissInterruptionAsync_ClearsIt_AlsoForTheNextResume()
    {
        var resumed = await ResumeInterruptedAsync();
        var changed = new List<string>();
        _agents.Changed += changed.Add;

        await _agents.DismissInterruptionAsync(_workspace, resumed);

        Assert.False(resumed.Interrupted);
        Assert.NotEmpty(changed);
        Assert.False((await SessionAsync()).Unfinished);
        await _agents.CloseAsync(resumed);
        Assert.False((await ResumeAsync()).Interrupted);
    }

    private Task<WorkspaceAgent> StartAsync() => _agents.StartAsync(_workspace, AgentDefinition.ClaudeCode);

    private async Task<WorkspaceAgent> ResumeAsync() => await _agents.ResumeAsync(_workspace, await SessionAsync());

    private async Task<WorkspaceAgent> ResumeInterruptedAsync()
    {
        var agent = await StartAsync();
        await SendAsync("UserPromptSubmit");
        await WaitForRecordedAsync(unfinished: true);
        await _agents.CloseAsync(agent);
        return await ResumeAsync();
    }

    private async Task<AgentSession> SessionAsync() => Assert.Single(
        await _agents.SessionsOf(_workspace).ListAsync(TestContext.Current.CancellationToken));

    // State changes are recorded in the background.
    private async Task WaitForRecordedAsync(bool unfinished)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while ((await SessionAsync()).Unfinished != unfinished)
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    // Posts a hook event as the last agent started would. It has been handled once the response arrives.
    private async Task SendAsync(string eventName)
    {
        var request = _pty.Requests[^1].Request;
        using var settings = JsonDocument.Parse(request.Arguments[1]);
        var url = settings.RootElement.GetProperty("hooks").GetProperty("Stop")[0]
            .GetProperty("hooks")[0].GetProperty("url").GetString();
        using var message = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { hook_event_name = eventName }), Encoding.UTF8, "application/json"),
        };
        message.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", request.Environment[AgentHookEndpoint.TokenVariable]);
        using var response = await _client.SendAsync(message, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
