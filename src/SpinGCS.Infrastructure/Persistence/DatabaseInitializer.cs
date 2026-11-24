using Microsoft.EntityFrameworkCore;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(SpinGcsDbContext context, CancellationToken ct = default)
    {
        await context.Database.EnsureCreatedAsync(ct);

        // Seed default Admin user if none exists
        if (!await context.Users.AnyAsync(ct))
        {
            var hasher = new Security.Argon2idPasswordHasher();
            var admin = new User
            {
                Name = "Administrator",
                Role = UserRole.Admin,
                PasswordHash = hasher.HashPassword("admin"),
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Users.AddAsync(admin, ct);

            // Seed default Simulator Device and Channels for immediate out-of-the-box operation
            var simDevice = new Device
            {
                Name = "Simulator Rig 1",
                DriverId = "Simulator",
                ConnectionJson = "{\"SampleRateHz\":50,\"ChannelCount\":8,\"Seed\":42}",
                Enabled = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Devices.AddAsync(simDevice, ct);
            await context.SaveChangesAsync(ct);

            for (int i = 0; i < 8; i++)
            {
                var ch = new Channel
                {
                    DeviceId = simDevice.Id,
                    Name = $"Probe {i + 1:D2}",
                    InputIndex = i,
                    Units = ChannelUnit.Mm,
                    DecimalPlaces = 4,
                    FilterType = FilterType.None,
                    FilterWindow = 5,
                    SampleRateHz = 50.0,
                    ReadingMode = ReadingMode.Instant,
                    CreatedAtUtc = DateTime.UtcNow
                };
                await context.Channels.AddAsync(ch, ct);
            }

            await context.SaveChangesAsync(ct);
        }
    }
}
