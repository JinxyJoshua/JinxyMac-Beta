using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using JinxyMac.Core;

namespace JinxyMac.Engine;

/// <summary>
/// Photographs the Roblox window on macOS.
/// </summary>
/// <remarks>
/// As thin as it will go. Which window to photograph, which part of it to look
/// at and how much the screen scales are all in <see cref="GameWindow"/>, where
/// they can be checked without a Mac; this is only the calls that cannot be.
/// Every failure here looks the same from the outside — nothing is recognised —
/// so the less of the thinking that lives in the untestable part, the better.
///
/// <para>Uses the window list and <c>CGWindowListCreateImage</c> rather than
/// ScreenCaptureKit. ScreenCaptureKit is the newer way and the one Apple would
/// prefer, but it is an asynchronous Objective-C API that is painful to drive
/// from here, and this app still supports macOS 10.15, which predates it
/// entirely. This is deprecated on macOS 14 and up but still works.</para>
///
/// <para>It needs the <b>Screen Recording</b> permission. Without it the capture
/// does not fail — it returns a picture of the desktop wallpaper with every
/// window missing, which is its own kind of trap: the feature looks like it is
/// working and simply never recognises anything.</para>
/// </remarks>
public static class MacCapture
{
    public static bool Available => OperatingSystem.IsMacOS();

    /// <summary>Every ordinary window on screen, as macOS lists them.</summary>
    public static IReadOnlyList<WindowRecord> Windows()
    {
        var found = new List<WindowRecord>();
        if (!Available) return found;

        nint list = 0;

        try
        {
            list = CGWindowListCopyWindowInfo(OnScreenOnly | ExcludeDesktop, 0);
            if (list == 0) return found;

            long count = CFArrayGetCount(list);

            for (long i = 0; i < count; i++)
            {
                nint window = CFArrayGetValueAtIndex(list, i);
                if (window == 0) continue;

                string owner = StringOf(window, "kCGWindowOwnerName");
                if (owner.Length == 0) continue;

                int number = (int)NumberOf(window, "kCGWindowNumber");
                int layer = (int)NumberOf(window, "kCGWindowLayer");

                if (!Bounds(window, out int x, out int y, out int width, out int height)) continue;

                found.Add(new WindowRecord(owner, number, layer, x, y, width, height));
            }
        }
        catch (Exception)
        {
            // Whatever went wrong, nothing is listed. The caller reads that as
            // the game not being there, which is the safe answer: a kit that
            // does not fire is far better than one that takes the app down.
        }
        finally
        {
            if (list != 0) CFRelease(list);
        }

        return found;
    }

    /// <summary>
    /// The game's window as pixels, or null when it is not open.
    /// </summary>
    /// <returns>
    /// The picture in blue-green-red-alpha order, its size in real pixels, and
    /// how wide the window is in points — which is what the scale is worked out
    /// from.
    /// </returns>
    public static (byte[] Pixels, int Width, int Height, int PointsWide)? Take()
    {
        if (!Available) return null;
        if (GameWindow.Pick(Windows()) is not { } game) return null;

        nint image = 0;
        nint data = 0;

        try
        {
            // CGRectNull asks for the window's own bounds. IgnoreFraming leaves
            // out the shadow, which would otherwise be counted as part of the
            // picture and shift everything in it.
            image = CGWindowListCreateImage(
                RectNull, IncludingWindow, (uint)game.Number, BoundsIgnoreFraming);

            if (image == 0) return null;

            int width = (int)CGImageGetWidth(image);
            int height = (int)CGImageGetHeight(image);
            int stride = (int)CGImageGetBytesPerRow(image);

            if (width <= 0 || height <= 0) return null;

            nint provider = CGImageGetDataProvider(image);
            if (provider == 0) return null;

            data = CGDataProviderCopyData(provider);
            if (data == 0) return null;

            nint bytes = CFDataGetBytePtr(data);
            if (bytes == 0) return null;

            // Copied row by row rather than in one go: the rows are padded to a
            // stride that is not always the width, and reading it as though it
            // were leaves the picture sheared — which still looks like a picture
            // and matches nothing.
            var pixels = new byte[width * height * 4];

            for (int y = 0; y < height; y++)
                Marshal.Copy(bytes + y * stride, pixels, y * width * 4, width * 4);

            return (pixels, width, height, game.Width);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (data != 0) CFRelease(data);
            if (image != 0) CGImageRelease(image);
        }
    }

    // ---- reading one window's entry out of the list ----

    private static bool Bounds(nint window, out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;

        nint bounds = ValueOf(window, "kCGWindowBounds");
        if (bounds == 0) return false;

        x = (int)NumberOf(bounds, "X");
        y = (int)NumberOf(bounds, "Y");
        width = (int)NumberOf(bounds, "Width");
        height = (int)NumberOf(bounds, "Height");

        return width > 0 && height > 0;
    }

    private static nint ValueOf(nint dictionary, string key)
    {
        nint name = CFStringCreateWithCString(0, key, Utf8);

        try
        {
            return name == 0 ? 0 : CFDictionaryGetValue(dictionary, name);
        }
        finally
        {
            if (name != 0) CFRelease(name);
        }
    }

    private static double NumberOf(nint dictionary, string key)
    {
        nint value = ValueOf(dictionary, key);

        return value != 0 && CFNumberGetValue(value, DoubleType, out double number) ? number : 0;
    }

    private static string StringOf(nint dictionary, string key)
    {
        nint value = ValueOf(dictionary, key);
        if (value == 0) return "";

        // The fast path hands back a pointer into the string's own storage when
        // it happens to be UTF-8 already; otherwise it has to be converted.
        nint direct = CFStringGetCStringPtr(value, Utf8);
        if (direct != 0) return Marshal.PtrToStringUTF8(direct) ?? "";

        long length = CFStringGetLength(value);
        if (length <= 0) return "";

        // Four bytes a character is the most UTF-8 needs, plus the terminator.
        var buffer = new byte[length * 4 + 1];

        if (!CFStringGetCString(value, buffer, buffer.Length, Utf8)) return "";

        // Decoded from the managed array itself rather than from its address.
        //
        // This used to take the address with UnsafeAddrOfPinnedArrayElement and
        // read it as a C string — on an array that was never pinned. The
        // collector is free to move it between the call returning and the read,
        // and dereferencing the old address is a segmentation fault, which ends
        // the process outright: there is no managed exception, so the catch
        // around the look cannot help. It ran for every window in the list on
        // every poll, which is why switching a button kit on quit the app
        // within a second or two rather than failing.
        int end = Array.IndexOf(buffer, (byte)0);

        return Encoding.UTF8.GetString(buffer, 0, end < 0 ? buffer.Length : end);
    }

    // ---- the calls themselves ----

    private const uint OnScreenOnly = 1, ExcludeDesktop = 16, IncludingWindow = 8;
    private const uint BoundsIgnoreFraming = 1;
    private const uint Utf8 = 0x08000100;
    private const int DoubleType = 13;   // kCFNumberDoubleType

    /// <summary>CGRectNull, which asks for the window's own bounds.</summary>
    private static readonly CGRect RectNull = new()
    {
        X = double.PositiveInfinity, Y = double.PositiveInfinity, Width = 0, Height = 0
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct CGRect
    {
        public double X, Y, Width, Height;
    }

    private const string CoreGraphics =
        "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private const string CoreFoundation =
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(CoreGraphics)]
    private static extern nint CGWindowListCopyWindowInfo(uint option, uint relativeTo);

    [DllImport(CoreGraphics)]
    private static extern nint CGWindowListCreateImage(
        CGRect bounds, uint option, uint window, uint imageOption);

    [DllImport(CoreGraphics)] private static extern nuint CGImageGetWidth(nint image);
    [DllImport(CoreGraphics)] private static extern nuint CGImageGetHeight(nint image);
    [DllImport(CoreGraphics)] private static extern nuint CGImageGetBytesPerRow(nint image);
    [DllImport(CoreGraphics)] private static extern nint CGImageGetDataProvider(nint image);
    [DllImport(CoreGraphics)] private static extern void CGImageRelease(nint image);
    [DllImport(CoreGraphics)] private static extern nint CGDataProviderCopyData(nint provider);

    [DllImport(CoreFoundation)] private static extern long CFArrayGetCount(nint array);
    [DllImport(CoreFoundation)] private static extern nint CFArrayGetValueAtIndex(nint array, long at);
    [DllImport(CoreFoundation)] private static extern nint CFDictionaryGetValue(nint dictionary, nint key);
    [DllImport(CoreFoundation)] private static extern nint CFDataGetBytePtr(nint data);
    [DllImport(CoreFoundation)] private static extern void CFRelease(nint thing);
    [DllImport(CoreFoundation)] private static extern long CFStringGetLength(nint text);
    [DllImport(CoreFoundation)] private static extern nint CFStringGetCStringPtr(nint text, uint encoding);

    [DllImport(CoreFoundation)]
    private static extern bool CFStringGetCString(nint text, byte[] into, long size, uint encoding);

    [DllImport(CoreFoundation)]
    private static extern nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [DllImport(CoreFoundation)]
    private static extern bool CFNumberGetValue(nint number, int type, out double value);
}
