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

        // Seed default Part Program and Characteristics if none exist
        if (!await context.Parts.AnyAsync(ct))
        {
            var adminUser = await context.Users.FirstOrDefaultAsync(u => u.Role == UserRole.Admin, ct);
            int adminId = adminUser?.Id ?? 1;

            var part = new Part
            {
                Name = "Precision Shaft 25mm",
                Revision = "A",
                DrawingRef = "DWG-PS-001",
                Active = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Parts.AddAsync(part, ct);
            await context.SaveChangesAsync(ct);

            var channels = await context.Channels.OrderBy(c => c.InputIndex).ToListAsync(ct);
            int ch1Id = channels.Count > 0 ? channels[0].Id : 1;
            int ch2Id = channels.Count > 1 ? channels[1].Id : 2;

            var char1 = new Characteristic
            {
                PartId = part.Id,
                Name = "Shaft Outer Diameter",
                ChannelId = ch1Id,
                Nominal = 25.0000m,
                Usl = 25.0200m,
                Lsl = 24.9800m,
                WarningPercent = 80.0,
                SubgroupSize = 5,
                CreatedAtUtc = DateTime.UtcNow
            };

            var char2 = new Characteristic
            {
                PartId = part.Id,
                Name = "Bearing Seat Diameter",
                ChannelId = ch2Id,
                Nominal = 15.0000m,
                Usl = 15.0150m,
                Lsl = 14.9850m,
                WarningPercent = 80.0,
                SubgroupSize = 5,
                CreatedAtUtc = DateTime.UtcNow
            };

            await context.Characteristics.AddRangeAsync(char1, char2);
            await context.SaveChangesAsync(ct);

            // Seed valid active calibrations for all channels so measuring is immediately permitted
            if (!await context.Calibrations.AnyAsync(ct))
            {
                foreach (var ch in channels)
                {
                    var cal = new Calibration
                    {
                        ChannelId = ch.Id,
                        UserId = adminId,
                        Gain = 1.0,
                        Offset = 0.0,
                        ExpiresUtc = DateTime.UtcNow.AddYears(1),
                        IsActive = true,
                        TimestampUtc = DateTime.UtcNow,
                        PointsJson = "[]"
                    };
                    await context.Calibrations.AddAsync(cal, ct);
                }
                await context.SaveChangesAsync(ct);
            }
        }
    }
}
