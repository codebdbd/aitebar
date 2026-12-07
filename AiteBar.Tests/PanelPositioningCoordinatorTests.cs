using System;
using System.Windows;
using AiteBar;
using Xunit;

namespace AiteBar.Tests;

public sealed class PanelPositioningCoordinatorTests
{
    [Fact]
    public void ResolveScreen_ReturnsPrimaryWhenListEmptyAndIndexOutOfRange()
    {
        var primary = System.Windows.Forms.Screen.PrimaryScreen;
        var resolved = PanelPositioningCoordinator.ResolveScreen([], primary, monitorIndex: 3, monitorDeviceName: "NON_EXISTENT");
        Assert.Equal(primary, resolved);
    }

    [Theory]
    [InlineData(DockEdge.Top)]
    [InlineData(DockEdge.Bottom)]
    [InlineData(DockEdge.Left)]
    [InlineData(DockEdge.Right)]
    public void CalculateDockCoordinatesForMetrics_GuardsZeroDimensionsAcrossAllEdges(DockEdge edge)
    {
        var workArea = new Rect(0, 0, 1920, 1040);
        var bounds = new Rect(0, 0, 1920, 1080);

        (double x, double y) = PanelPositioningCoordinator.CalculateDockCoordinatesForMetrics(
            edge,
            workArea,
            bounds,
            width: 0,
            height: 0,
            hide: false);

        (double expectedX, double expectedY) = PanelPositionHelper.GetDockCoordinates(
            edge,
            workArea,
            bounds,
            PanelPositioningCoordinator.FallbackPanelWidth,
            PanelPositioningCoordinator.FallbackPanelHeight,
            Constants.TopPanelVisibleOffset,
            hide: false);

        Assert.Equal(expectedX, x);
        Assert.Equal(expectedY, y);
    }
}
