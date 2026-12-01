using Microsoft.EntityFrameworkCore;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(SpinGcsDbContext context, CancellationToken ct = default)
    {
        await context.Database.EnsureCreatedAsync(ct);

        // Ensure ScannerId column exists on existing SQLite databases
        if (context.Database.IsSqlite())
        {
            var conn = context.Database.GetDbConnection();
            bool needClose = conn.State != System.Data.ConnectionState.Open;
            if (needClose) await conn.OpenAsync(ct);
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA table_info('Batches');";
                bool hasScannerId = false;
                using (var reader = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await reader.ReadAsync(ct))
                    {
                        if (string.Equals(reader.GetString(1), "ScannerId", StringComparison.OrdinalIgnoreCase))
                        {
                            hasScannerId = true;
                            break;
                        }
                    }
                }
                if (!hasScannerId)
                {
                    using var alterCmd = conn.CreateCommand();
                    alterCmd.CommandText = "ALTER TABLE Batches ADD COLUMN ScannerId TEXT NOT NULL DEFAULT '';";
                    await alterCmd.ExecuteNonQueryAsync(ct);
                }

                // Ensure permission columns exist on Users table for existing SQLite databases
                var existingUserCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var userInfoCmd = conn.CreateCommand())
                {
                    userInfoCmd.CommandText = "PRAGMA table_info('Users');";
                    using var userReader = await userInfoCmd.ExecuteReaderAsync(ct);
                    while (await userReader.ReadAsync(ct))
                    {
                        existingUserCols.Add(userReader.GetString(1));
                    }
                }

                string[] permColumns =
                [
                    "CanCalibrate",
                    "CanManageParts",
                    "CanManageDevices",
                    "CanExportReports",
                    "CanViewAudit",
                    "CanManageSettings"
                ];

                bool addedAnyPermCol = false;
                foreach (string col in permColumns)
                {
                    if (!existingUserCols.Contains(col))
                    {
                        using var alterUserCmd = conn.CreateCommand();
                        alterUserCmd.CommandText = $"ALTER TABLE Users ADD COLUMN {col} INTEGER NOT NULL DEFAULT 0;";
                        await alterUserCmd.ExecuteNonQueryAsync(ct);
                        addedAnyPermCol = true;
                    }
                }

                if (addedAnyPermCol)
                {
                    using var grantAdminCmd = conn.CreateCommand();
                    grantAdminCmd.CommandText = $"UPDATE Users SET CanCalibrate = 0, CanManageParts = 1, CanManageDevices = 1, CanExportReports = 1, CanViewAudit = 1, CanManageSettings = 1 WHERE Role = {(int)UserRole.Admin} AND Name <> 'Developer';";
                    await grantAdminCmd.ExecuteNonQueryAsync(ct);
                }
            }
            finally
            {
                if (needClose) await conn.CloseAsync();
            }
        }

        // Seed default Admin user if none exists
        if (!await context.Users.AnyAsync(ct))
        {
            var hasher = new Security.Argon2idPasswordHasher();
            string initialAdminPassword = Environment.GetEnvironmentVariable("SPINGCS_ADMIN_PASSWORD") ?? "admin";
            var admin = new User
            {
                Name = "Administrator",
                Role = UserRole.Admin,
                PasswordHash = hasher.HashPassword(initialAdminPassword),
                IsActive = true,
                CanCalibrate = false,
                CanManageParts = true,
                CanManageDevices = true,
                CanExportReports = true,
                CanViewAudit = true,
                CanManageSettings = true,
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
                    DecimalPlaces = 3,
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

        // Ensure default Operator user exists (runs for both fresh and existing databases)
        if (!await context.Users.AnyAsync(u => u.Name == "Operator", ct))
        {
            var hasher = new Security.Argon2idPasswordHasher();
            string operatorPassword = Environment.GetEnvironmentVariable("SPINGCS_OPERATOR_PASSWORD") ?? "operator";
            var op = new User
            {
                Name = "Operator",
                Role = UserRole.Operator,
                PasswordHash = hasher.HashPassword(operatorPassword),
                IsActive = true,
                CanCalibrate = false,
                CanManageParts = false,
                CanManageDevices = false,
                CanExportReports = true,
                CanViewAudit = false,
                CanManageSettings = false,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Users.AddAsync(op, ct);
            await context.SaveChangesAsync(ct);
        }

        // Ensure Developer user exists (runs for both fresh and existing databases)
        if (!await context.Users.AnyAsync(u => u.Name == "Developer", ct))
        {
            var hasher = new Security.Argon2idPasswordHasher();
            string developerPassword = Environment.GetEnvironmentVariable("SPINGCS_DEVELOPER_PASSWORD") ?? "Dev@SpinGcs#2026!";
            var developer = new User
            {
                Name = "Developer",
                Role = UserRole.Admin,
                PasswordHash = hasher.HashPassword(developerPassword),
                IsActive = true,
                CanCalibrate = true,
                CanManageParts = true,
                CanManageDevices = true,
                CanExportReports = true,
                CanViewAudit = true,
                CanManageSettings = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Users.AddAsync(developer, ct);
            await context.SaveChangesAsync(ct);
        }

        // Seed default Part Programs and Characteristics if none exist
        if (!await context.Parts.AnyAsync(ct))
        {
            var adminUser = await context.Users.FirstOrDefaultAsync(u => u.Role == UserRole.Admin, ct);
            int adminId = adminUser?.Id ?? 1;

            var channels = await context.Channels.OrderBy(c => c.InputIndex).ToListAsync(ct);

            // 1. Primary Part Program: 8-Point Multi-Probe Turbine Shaft (All 8 channels simultaneously)
            var multiPart = new Part
            {
                Name = "8-Point Turbine Shaft (8 Probes)",
                Revision = "A",
                DrawingRef = "DWG-TS-008",
                Active = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Parts.AddAsync(multiPart, ct);
            await context.SaveChangesAsync(ct);

            var multiChars = new List<Characteristic>
            {
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 1",
                    ChannelId = channels.Count > 0 ? channels[0].Id : 1,
                    Nominal = 25.0000m,
                    Usl = 25.0200m,
                    Lsl = 24.9800m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 2",
                    ChannelId = channels.Count > 1 ? channels[1].Id : 2,
                    Nominal = 15.0000m,
                    Usl = 15.0150m,
                    Lsl = 14.9850m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 3",
                    ChannelId = channels.Count > 2 ? channels[2].Id : 3,
                    Nominal = 0.0000m,
                    Usl = 0.0100m,
                    Lsl = -0.0100m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 4",
                    ChannelId = channels.Count > 3 ? channels[3].Id : 4,
                    Nominal = 0.0000m,
                    Usl = 0.0100m,
                    Lsl = -0.0100m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 5",
                    ChannelId = channels.Count > 4 ? channels[4].Id : 5,
                    Nominal = 20.0000m,
                    Usl = 20.0150m,
                    Lsl = 19.9850m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 6",
                    ChannelId = channels.Count > 5 ? channels[5].Id : 6,
                    Nominal = 20.0000m,
                    Usl = 20.0150m,
                    Lsl = 19.9850m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 7",
                    ChannelId = channels.Count > 6 ? channels[6].Id : 7,
                    Nominal = 8.5000m,
                    Usl = 8.5200m,
                    Lsl = 8.4800m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new()
                {
                    PartId = multiPart.Id,
                    Name = "Dimension 8",
                    ChannelId = channels.Count > 7 ? channels[7].Id : 8,
                    Nominal = 0.0000m,
                    Usl = 0.0080m,
                    Lsl = -0.0080m,
                    WarningPercent = 80.0,
                    SubgroupSize = 5,
                    CreatedAtUtc = DateTime.UtcNow
                }
            };
            await context.Characteristics.AddRangeAsync(multiChars, ct);
            await context.SaveChangesAsync(ct);

            // 2. Secondary Part Program: Precision Shaft 25mm (Dual Probe)
            var dualPart = new Part
            {
                Name = "Precision Shaft 25mm (Dual Probe)",
                Revision = "A",
                DrawingRef = "DWG-PS-001",
                Active = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Parts.AddAsync(dualPart, ct);
            await context.SaveChangesAsync(ct);

            var char1 = new Characteristic
            {
                PartId = dualPart.Id,
                Name = "Dimension 1",
                ChannelId = channels.Count > 0 ? channels[0].Id : 1,
                Nominal = 25.0000m,
                Usl = 25.0200m,
                Lsl = 24.9800m,
                WarningPercent = 80.0,
                SubgroupSize = 5,
                CreatedAtUtc = DateTime.UtcNow
            };

            var char2 = new Characteristic
            {
                PartId = dualPart.Id,
                Name = "Dimension 2",
                ChannelId = channels.Count > 1 ? channels[1].Id : 2,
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

            // Ensure all simulator calibrations remain cleanly initialized at 0.0 offset
            var simCals = await context.Calibrations.ToListAsync(ct);
            foreach (var cal in simCals)
            {
                var ch = await context.Channels.FindAsync([cal.ChannelId], ct);
                if (ch != null)
                {
                    var dev = await context.Devices.FindAsync([ch.DeviceId], ct);
                    if (dev?.DriverId == "Simulator" && (cal.Offset != 0.0 || cal.Gain != 1.0))
                    {
                        cal.Offset = 0.0;
                        cal.Gain = 1.0;
                    }
                }
            }
            await context.SaveChangesAsync(ct);
        }
        else if (!await context.Parts.AnyAsync(p => p.Name.Contains("8-Point"), ct))
        {
            // Upgrade existing database: add 8-Point Turbine Shaft
            var channels = await context.Channels.OrderBy(c => c.InputIndex).ToListAsync(ct);
            var multiPart = new Part
            {
                Name = "8-Point Turbine Shaft (8 Probes)",
                Revision = "A",
                DrawingRef = "DWG-TS-008",
                Active = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            await context.Parts.AddAsync(multiPart, ct);
            await context.SaveChangesAsync(ct);

            var multiChars = new List<Characteristic>
            {
                new() { PartId = multiPart.Id, Name = "Dimension 1", ChannelId = channels.Count > 0 ? channels[0].Id : 1, Nominal = 25.0000m, Usl = 25.0200m, Lsl = 24.9800m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow },
                new() { PartId = multiPart.Id, Name = "Dimension 2", ChannelId = channels.Count > 1 ? channels[1].Id : 2, Nominal = 15.0000m, Usl = 15.0150m, Lsl = 14.9850m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow },
                new() { PartId = multiPart.Id, Name = "Dimension 3", ChannelId = channels.Count > 2 ? channels[2].Id : 3, Nominal = 0.0000m, Usl = 0.0100m, Lsl = -0.0100m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow },
                new() { PartId = multiPart.Id, Name = "Dimension 4", ChannelId = channels.Count > 3 ? channels[3].Id : 4, Nominal = 0.0000m, Usl = 0.0100m, Lsl = -0.0100m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow },
                new() { PartId = multiPart.Id, Name = "Dimension 5", ChannelId = channels.Count > 4 ? channels[4].Id : 5, Nominal = 20.0000m, Usl = 20.0150m, Lsl = 19.9850m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow },
                new() { PartId = multiPart.Id, Name = "Dimension 6", ChannelId = channels.Count > 5 ? channels[5].Id : 6, Nominal = 20.0000m, Usl = 20.0150m, Lsl = 19.9850m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow },
                new() { PartId = multiPart.Id, Name = "Dimension 7", ChannelId = channels.Count > 6 ? channels[6].Id : 7, Nominal = 8.5000m, Usl = 8.5200m, Lsl = 8.4800m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow },
                new() { PartId = multiPart.Id, Name = "Dimension 8", ChannelId = channels.Count > 7 ? channels[7].Id : 8, Nominal = 0.0000m, Usl = 0.0080m, Lsl = -0.0080m, WarningPercent = 80.0, SubgroupSize = 5, CreatedAtUtc = DateTime.UtcNow }
            };
            await context.Characteristics.AddRangeAsync(multiChars, ct);
            await context.SaveChangesAsync(ct);
        }

        // Standardize any legacy seeded dimension names in existing databases to "Dimension 1..8"
        var legacyMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DIM Ref 1: Shaft OD"] = "Dimension 1",
            ["DIM Ref 2: Bearing Seat"] = "Dimension 2",
            ["DIM Ref 3: Flange Runout 1"] = "Dimension 3",
            ["DIM Ref 4: Flange Runout 2"] = "Dimension 4",
            ["DIM Ref 5: Journal Dia A"] = "Dimension 5",
            ["DIM Ref 6: Journal Dia B"] = "Dimension 6",
            ["DIM Ref 7: Shoulder Step"] = "Dimension 7",
            ["ANGLE REF: Total Runout"] = "Dimension 8"
        };

        var legacyChars = await context.Characteristics
            .Where(c => legacyMap.Keys.Contains(c.Name))
            .ToListAsync(ct);

        if (legacyChars.Count > 0)
        {
            foreach (var c in legacyChars)
            {
                if (legacyMap.TryGetValue(c.Name, out var newName))
                {
                    c.Name = newName;
                }
            }
            await context.SaveChangesAsync(ct);
        }
    }
}
