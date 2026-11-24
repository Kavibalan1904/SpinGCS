using FluentAssertions;
using SpinGCS.Domain.Common;
using Xunit;

namespace SpinGCS.Application.Tests;

public class TimeZoneHelperTests
{
    [Fact]
    public void IstZone_HasExpectedFiveAndHalfHourOffset()
    {
        var offset = TimeZoneHelper.IstOffset;
        offset.Should().Be(TimeSpan.FromHours(5.5));
        TimeZoneHelper.IstZone.BaseUtcOffset.Should().Be(TimeSpan.FromHours(5.5));
    }

    [Fact]
    public void ToIst_ConvertsUtcToExpectedIstTime()
    {
        // 2026-11-24 07:00:00 UTC -> 2026-11-24 12:30:00 IST
        var utc = new DateTime(2026, 11, 24, 7, 0, 0, DateTimeKind.Utc);
        var ist = TimeZoneHelper.ToIst(utc);

        ist.Year.Should().Be(2026);
        ist.Month.Should().Be(11);
        ist.Day.Should().Be(24);
        ist.Hour.Should().Be(12);
        ist.Minute.Should().Be(30);
        ist.Second.Should().Be(0);
    }

    [Fact]
    public void FormatIstWithZone_AppendsIstSuffix()
    {
        var utc = new DateTime(2026, 11, 24, 8, 45, 0, DateTimeKind.Utc);
        string formatted = TimeZoneHelper.FormatIstWithZone(utc);

        formatted.Should().Be("2026-11-24 14:15:00 IST");
    }
}
