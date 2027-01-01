using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

public sealed class ApiKeyResolverTests
{
    private const string EnvName = "MVSEP_API_KEY";

    public ApiKeyResolverTests() => L.Language = AppLanguage.English;

    [Fact]
    public void Resolve_PrefersEnvironmentSecret_OverStoredSettingsKey()
    {
        var settings = new AppSettings { ApiKey = "stored-settings-key" };
        var resolved = ApiKeyResolver.Resolve(settings, name => name == EnvName ? "  secret-from-environment  " : null);

        Assert.True(resolved.IsFromSecret);
        Assert.Equal(ApiKeyOrigin.EnvironmentSecret, resolved.Origin);
        Assert.Equal("secret-from-environment", resolved.Value);
        Assert.DoesNotContain("secret-from-environment", resolved.ToString());
    }

    [Fact]
    public void Resolve_FallsBackToSettings_WhenSecretIsMissingOrWhitespace()
    {
        var settings = new AppSettings { ApiKey = " stored-settings-key " };

        var missing = ApiKeyResolver.Resolve(settings, _ => null);
        Assert.False(missing.IsFromSecret);
        Assert.Equal(ApiKeyOrigin.StoredSettings, missing.Origin);
        Assert.Equal("stored-settings-key", missing.Value);

        var blank = ApiKeyResolver.Resolve(settings, _ => "   ");
        Assert.False(blank.IsFromSecret);
        Assert.Equal(ApiKeyOrigin.StoredSettings, blank.Origin);
        Assert.Equal("stored-settings-key", blank.Value);
    }

    [Fact]
    public void Resolve_ReturnsNone_WhenNeitherSourceHasAKey()
    {
        var resolved = ApiKeyResolver.Resolve(new AppSettings { ApiKey = "  " }, _ => null);

        Assert.False(resolved.HasKey);
        Assert.False(resolved.IsFromSecret);
        Assert.Equal(ApiKeyOrigin.None, resolved.Origin);
        Assert.Equal("", resolved.Value);
    }

    [Fact]
    public void Resolve_ReadsTheMvsepApiKeyVariable_AndFallsBackWhenReadingThrows()
    {
        string? requested = null;
        var resolved = ApiKeyResolver.Resolve(new AppSettings { ApiKey = "stored-settings-key" }, name =>
        {
            requested = name;
            throw new InvalidOperationException("test");
        });

        Assert.Equal(EnvName, requested);
        Assert.False(resolved.IsFromSecret);
        Assert.Equal("stored-settings-key", resolved.Value);
    }
}
