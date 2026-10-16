using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Auren.Windows;

/// <summary>
/// Capacité 083 (vision écran et capture contrôlée). GDI classique
/// (BitBlt/PrintWindow, user32.dll + gdi32.dll) plutôt que l'API moderne
/// Windows.Graphics.Capture (WinRT) — décision prise le
/// 2026-10-16 : pas de GUID à deviner, pas d'indicateur de partage
/// d'écran à gérer, même esprit que le reste de ce projet (volume=089,
/// multi-session=096). Capture dans un buffer BGRA top-down brut puis
/// encode en BMP non compressé écrit à la main (<see cref="EncodeBmp"/>)
/// — aucune bibliothèque d'image, donc aucune dépendance NuGet.
///
/// "Contrôlée" au sens du manuel : jamais de capture en arrière-plan ou
/// périodique ici, seulement à la demande explicite d'un appelant déjà
/// autorisé par le Policy Engine (voir <see cref="WindowsNativeGateway"/>),
/// et jamais si le Secure Desktop est actif (vérifié par le gateway via
/// <see cref="DesktopStateInterop"/> avant d'appeler cette classe).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ScreenCaptureInterop
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height, IntPtr hdcSrc, int xSrc, int ySrc, uint rop);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint startScan, uint scanLines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const uint SrcCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;
    private const uint PwRenderFullContent = 0x00000002;

    /// <summary>
    /// Capture tout l'écran virtuel (toutes les sorties physiques réunies,
    /// pas seulement l'écran primaire) en un seul buffer BGRA top-down.
    /// </summary>
    public static (bool Success, int Left, int Top, int Width, int Height, byte[]? PixelsBgra, string? Error) CaptureVirtualScreen()
    {
        var left = GetSystemMetrics(SmXVirtualScreen);
        var top = GetSystemMetrics(SmYVirtualScreen);
        var width = GetSystemMetrics(SmCxVirtualScreen);
        var height = GetSystemMetrics(SmCyVirtualScreen);
        if (width <= 0 || height <= 0)
            return (false, left, top, width, height, null, "invalid_screen_metrics");

        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
            return (false, left, top, width, height, null, "GetDC_failed");

        var memDc = IntPtr.Zero;
        var bitmap = IntPtr.Zero;
        var oldObj = IntPtr.Zero;
        try
        {
            memDc = CreateCompatibleDC(screenDc);
            bitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (memDc == IntPtr.Zero || bitmap == IntPtr.Zero)
                return (false, left, top, width, height, null, "CreateCompatibleDC_or_bitmap_failed");

            oldObj = SelectObject(memDc, bitmap);

            if (!BitBlt(memDc, 0, 0, width, height, screenDc, left, top, SrcCopy | CaptureBlt))
                return (false, left, top, width, height, null, $"BitBlt_failed: {Marshal.GetLastWin32Error()}");

            var pixels = ExtractPixels(memDc, bitmap, width, height);
            return pixels is null
                ? (false, left, top, width, height, null, "GetDIBits_failed")
                : (true, left, top, width, height, pixels, null);
        }
        finally
        {
            if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>
    /// Capture le contenu d'une fenêtre précise via PrintWindow (pas
    /// BitBlt) — fonctionne même si la fenêtre est partiellement
    /// recouverte, et PW_RENDERFULLCONTENT gère correctement le contenu
    /// accéléré matériellement (DirectComposition) que BitBlt seul rate
    /// parfois sur une fenêtre.
    /// </summary>
    public static (bool Success, int Width, int Height, byte[]? PixelsBgra, string? Error) CaptureWindow(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
            return (false, 0, 0, null, "no_window_handle");

        if (!GetWindowRect(windowHandle, out var rect))
            return (false, 0, 0, null, "GetWindowRect_failed");

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
            return (false, width, height, null, "invalid_window_rect");

        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
            return (false, width, height, null, "GetDC_failed");

        var memDc = IntPtr.Zero;
        var bitmap = IntPtr.Zero;
        var oldObj = IntPtr.Zero;
        try
        {
            memDc = CreateCompatibleDC(screenDc);
            bitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (memDc == IntPtr.Zero || bitmap == IntPtr.Zero)
                return (false, width, height, null, "CreateCompatibleDC_or_bitmap_failed");

            oldObj = SelectObject(memDc, bitmap);

            if (!PrintWindow(windowHandle, memDc, PwRenderFullContent))
                return (false, width, height, null, $"PrintWindow_failed: {Marshal.GetLastWin32Error()}");

            var pixels = ExtractPixels(memDc, bitmap, width, height);
            return pixels is null
                ? (false, width, height, null, "GetDIBits_failed")
                : (true, width, height, pixels, null);
        }
        finally
        {
            if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static byte[]? ExtractPixels(IntPtr hdc, IntPtr hbmp, int width, int height)
    {
        var header = new BitmapInfoHeader
        {
            biSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            biWidth = width,
            biHeight = -height, // négatif = DIB top-down, même ordre que ce qu'EncodeBmp écrit ensuite
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0, // BI_RGB
        };

        var buffer = new byte[checked(width * height * 4)];
        const uint DibRgbColors = 0;
        var scanLines = GetDIBits(hdc, hbmp, 0, (uint)height, buffer, ref header, DibRgbColors);
        return scanLines == 0 ? null : buffer;
    }

}
