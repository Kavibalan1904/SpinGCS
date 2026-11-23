using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SpinGCS.Application.Services;
using Xunit;

namespace SpinGCS.Integration.Tests;

public class Phase0SmokeIntegrationTests
{
    [Fact]
    public void ServiceContainer_RegistersAndResolvesAllCoreServices()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IAppSessionService, AppSessionService>();
        var provider = services.BuildServiceProvider();

        // Act
        var session = provider.GetService<IAppSessionService>();

        // Assert
        session.Should().NotBeNull();
        session!.IsAuthenticated.Should().BeTrue();
    }
}
