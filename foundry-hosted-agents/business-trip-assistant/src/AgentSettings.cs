internal sealed record AgentSettings(Uri ProjectEndpoint, string ModelDeployment)
{
    public static AgentSettings FromEnvironment()
    {
        var endpoint = Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT");
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("FOUNDRY_PROJECT_ENDPOINT must be an absolute HTTPS project endpoint.");
        }

        var model = Environment.GetEnvironmentVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME");
        if (string.IsNullOrWhiteSpace(model))
        {
            throw new InvalidOperationException("AZURE_AI_MODEL_DEPLOYMENT_NAME must be set to a model deployment name.");
        }

        return new AgentSettings(uri, model);
    }
}
