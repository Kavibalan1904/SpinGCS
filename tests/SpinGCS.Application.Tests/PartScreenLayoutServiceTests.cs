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
}
