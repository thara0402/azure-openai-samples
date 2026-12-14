using Xunit;

public sealed class AgentSettingsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-url")]
    [InlineData("http://example.com")]
    public void RejectsInvalidProjectEndpoint(string? endpoint)
    {
        WithEnvironment(endpoint, "model", () =>
            Assert.Contains("FOUNDRY_PROJECT_ENDPOINT", Assert.Throws<InvalidOperationException>(AgentSettings.FromEnvironment).Message));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void RejectsMissingModel(string? model)
    {
        WithEnvironment("https://example.com/api/projects/test", model, () =>
            Assert.Contains("AZURE_AI_MODEL_DEPLOYMENT_NAME", Assert.Throws<InvalidOperationException>(AgentSettings.FromEnvironment).Message));
    }

    [Fact]
    public void ReadsValidSettings()
    {
        WithEnvironment("https://example.com/api/projects/test", "my-deployment", () =>
        {
            var settings = AgentSettings.FromEnvironment();
            Assert.Equal("https://example.com/api/projects/test", settings.ProjectEndpoint.AbsoluteUri);
            Assert.Equal("my-deployment", settings.ModelDeployment);
        });
    }

    private static void WithEnvironment(string? endpoint, string? model, Action action)
    {
        var previousEndpoint = Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT");
        var previousModel = Environment.GetEnvironmentVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME");
        try
        {
            Environment.SetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT", endpoint);
            Environment.SetEnvironmentVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME", model);
            action();
        }
        finally
        {
            Environment.SetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT", previousEndpoint);
            Environment.SetEnvironmentVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME", previousModel);
        }
    }
}
