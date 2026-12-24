using Xunit;

public sealed class AgentSettingsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void RejectsMissingToolboxName(string? toolbox)
    {
        WithEnvironment(toolbox, () =>
            Assert.Contains(
                "TOOLBOX_NAME",
                Assert.Throws<InvalidOperationException>(
                    AgentSettings.FromEnvironment).Message));
    }

    [Fact]
    public void ReadsAgentSettings()
    {
        WithEnvironment("fabric-data-agent-tools", () =>
        {
            var settings = AgentSettings.FromEnvironment();
            Assert.Equal(
                "https://example.com/api/projects/test",
                settings.ProjectEndpoint.AbsoluteUri);
            Assert.Equal("my-model", settings.ModelDeployment);
            Assert.Equal("fabric-data-agent-tools", settings.ToolboxName);
        });
    }

    private static void WithEnvironment(string? toolbox, Action action)
    {
        string[] names =
        [
            "FOUNDRY_PROJECT_ENDPOINT",
            "AZURE_AI_MODEL_DEPLOYMENT_NAME",
            "TOOLBOX_NAME"
        ];
        string?[] previous = names.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            Environment.SetEnvironmentVariable(
                names[0],
                "https://example.com/api/projects/test");
            Environment.SetEnvironmentVariable(names[1], "my-model");
            Environment.SetEnvironmentVariable(names[2], toolbox);
            action();
        }
        finally
        {
            for (var i = 0; i < names.Length; i++)
            {
                Environment.SetEnvironmentVariable(names[i], previous[i]);
            }
        }
    }
}
