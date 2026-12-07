using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows;
using Screen = System.Windows.Forms.Screen;

namespace AiteBar;

[SupportedOSPlatform("windows6.1")]
internal sealed class PanelPositioningCoordinator
{
    public const double FallbackPanelWidth = 200;
    public const double FallbackPanelHeight = 50;

    public static Screen? GetTargetScreen(int monitorIndex, string? monitorDeviceName = null) =>
        ResolveScreen(Screen.AllScreens, Screen.PrimaryScreen, monitorIndex, monitorDeviceName);

    internal static Screen? ResolveScreen(
        IReadOnlyList<Screen> screens,
        Screen? primaryScreen,
        int monitorIndex,
        string? monitorDeviceName = null)
    {
        if (!string.IsNullOrWhiteSpace(monitorDeviceName))
        {
            Screen? byDeviceName = screens.FirstOrDefault(screen =>
                string.Equals(screen.DeviceName, monitorDeviceName, StringComparison.OrdinalIgnoreCase));
            if (byDeviceName is not null)
            {
                return byDeviceName;
            }
        }

        return (monitorIndex >= 0 && monitorIndex < screens.Count)
            ? screens[monitorIndex]
            : primaryScreen;
    }

    public (Rect WorkArea, Rect Bounds) GetTargetScreenMetrics(
        int monitorIndex,
        string? monitorDeviceName,
        double cachedDpi)
    {
        Screen? screen = GetTargetScreen(monitorIndex, monitorDeviceName);
        Screen? primary = Screen.PrimaryScreen;

        Rectangle drawingWorkArea = screen?.WorkingArea
            ?? primary?.WorkingArea
            ?? new Rectangle(0, 0, (int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight);
        Rectangle drawingBounds = screen?.Bounds
            ?? primary?.Bounds
            ?? new Rectangle(0, 0, (int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight);

        bool isFromSystemParameters = screen == null && primary == null;
        double dpi = isFromSystemParameters
            ? 1.0
            : TaskbarGeometryHelper.GetMonitorDpiScale(screen, cachedDpi);

        return (
            new Rect(
                TaskbarGeometryHelper.PixelsToDips(drawingWorkArea.Left, dpi),
                TaskbarGeometryHelper.PixelsToDips(drawingWorkArea.Top, dpi),
                TaskbarGeometryHelper.PixelsToDips(drawingWorkArea.Width, dpi),
                TaskbarGeometryHelper.PixelsToDips(drawingWorkArea.Height, dpi)),
            new Rect(
                TaskbarGeometryHelper.PixelsToDips(drawingBounds.Left, dpi),
                TaskbarGeometryHelper.PixelsToDips(drawingBounds.Top, dpi),
                TaskbarGeometryHelper.PixelsToDips(drawingBounds.Width, dpi),
                TaskbarGeometryHelper.PixelsToDips(drawingBounds.Height, dpi)));
    }

    public (double X, double Y) CalculateDockCoordinates(
        AppSettings settings,
        double width,
        double height,
        bool hide,
        double cachedDpi,
        double topPanelVisibleOffset = Constants.TopPanelVisibleOffset)
    {
        ArgumentNullException.ThrowIfNull(settings);

        (Rect workArea, Rect bounds) = GetTargetScreenMetrics(settings.MonitorIndex, settings.MonitorDeviceName, cachedDpi);
        return CalculateDockCoordinatesForMetrics(
            settings.Edge,
            workArea,
            bounds,
            width,
            height,
            hide,
            topPanelVisibleOffset);
    }

    internal static (double X, double Y) CalculateDockCoordinatesForMetrics(
        DockEdge edge,
        Rect workArea,
        Rect bounds,
        double width,
        double height,
        bool hide,
        double topPanelVisibleOffset = Constants.TopPanelVisibleOffset)
    {
        double safeWidth = width > 0 ? width : FallbackPanelWidth;
        double safeHeight = height > 0 ? height : FallbackPanelHeight;

        return PanelPositionHelper.GetDockCoordinates(
            edge,
            workArea,
            bounds,
            safeWidth,
            safeHeight,
            topPanelVisibleOffset,
            hide);
    }
}
