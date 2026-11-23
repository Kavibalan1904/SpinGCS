using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SpinGCS.Application.Services;
using Xunit;

namespace SpinGCS.Application.Tests;

public class HostingTests
{
    [Fact]
    public void ServiceCollection_ResolvesCoreServices()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IAppSessionService, AppSessionService>();

        // Act
        var provider = services.BuildServiceProvider();
        var session = provider.GetService<IAppSessionService>();

        // Assert
        session.Should().NotBeNull();
        session!.IsAuthenticated.Should().BeTrue();
        session.CurrentUser.Should().NotBeNull();
        session.CurrentUser!.Name.Should().Be("Administrator");
    }
}
