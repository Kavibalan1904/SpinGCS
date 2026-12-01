using SpinGCS.Application.Parts;
using Xunit;

namespace SpinGCS.Application.Tests;

public class PartScreenLayoutServiceTests
{
    [Fact]
    public void GetLayout_WhenNotSet_ReturnsDefaultLayout()
    {
        var service = new PartScreenLayoutService();
        var layout = service.GetLayout(9999);

        Assert.NotNull(layout);
        Assert.Equal(8, layout.VerticalBarsCount);
        Assert.Equal(8, layout.HorizontalBarsCount);
        Assert.Equal(8, layout.NumericReadoutCount);
    }

    [Fact]
    public void SaveLayout_UpdatesLayoutAndFiresEvent()
    {
        var service = new PartScreenLayoutService();
        int eventFiredPartId = -1;
        PartScreenLayout? eventLayout = null;

        service.LayoutChanged += (id, l) =>
        {
            eventFiredPartId = id;
            eventLayout = l;
        };

        var newLayout = new PartScreenLayout
        {
            VerticalBarsCount = 4,
            HorizontalBarsCount = 3,
            NumericReadoutCount = 2
        };

        service.SaveLayout(42, newLayout);

        var retrieved = service.GetLayout(42);
        Assert.Equal(4, retrieved.VerticalBarsCount);
        Assert.Equal(3, retrieved.HorizontalBarsCount);
        Assert.Equal(2, retrieved.NumericReadoutCount);

        Assert.Equal(42, eventFiredPartId);
        Assert.NotNull(eventLayout);
        Assert.Equal(3, eventLayout.HorizontalBarsCount);
    }

    [Fact]
    public void SaveLayout_PreservesBackgroundImageAndProbeOverlays()
    {
        var service = new PartScreenLayoutService();
        var layout = new PartScreenLayout
        {
            VerticalBarsCount = 4,
            HorizontalBarsCount = 4,
            NumericReadoutCount = 4,
            BackgroundImagePath = @"C:\drawings\turbine_shaft.png",
            ProbeOverlays =
            [
                new ProbeOverlayItem
                {
                    CharacteristicId = 10,
                    VisualFormat = "Dial",
                    XPercent = 0.25,
                    YPercent = 0.60
                },
                new ProbeOverlayItem
                {
                    CharacteristicId = 11,
                    VisualFormat = "Horizontal",
                    XPercent = 0.70,
                    YPercent = 0.30
                }
            ]
        };

        service.SaveLayout(77, layout);
        var retrieved = service.GetLayout(77);

        Assert.Equal(@"C:\drawings\turbine_shaft.png", retrieved.BackgroundImagePath);
        Assert.Equal(2, retrieved.ProbeOverlays.Count);
        Assert.Equal("Dial", retrieved.ProbeOverlays[0].VisualFormat);
        Assert.Equal(0.25, retrieved.ProbeOverlays[0].XPercent);
        Assert.Equal(11, retrieved.ProbeOverlays[1].CharacteristicId);
    }
}
