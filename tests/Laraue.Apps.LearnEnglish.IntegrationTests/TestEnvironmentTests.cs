using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// Guards <see cref="TestEnvironment"/>: test hosts must not watch their config files, or the suite runs out of
/// inotify instances on Linux.
/// </summary>
public class TestEnvironmentTests
{
    [Fact]
    public void TestHost_ShouldNotReloadJsonConfig_WhenFilesChange()
    {
        var builder = WebApplication.CreateBuilder();

        var jsonSources = ((IConfigurationBuilder)builder.Configuration).Sources
            .OfType<JsonConfigurationSource>()
            .ToList();

        Assert.NotEmpty(jsonSources);
        Assert.All(jsonSources, source => Assert.False(source.ReloadOnChange, source.Path));
    }
}
