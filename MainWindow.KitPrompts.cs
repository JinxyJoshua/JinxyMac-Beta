using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using JinxyMac.Core;

namespace JinxyMac;

/// <summary>
/// The pictures the kit macros look for, read out of the app itself.
/// </summary>
/// <remarks>
/// Loaded through Avalonia rather than WPF, which is the only part of this that
/// is not shared with the Windows build. The pictures themselves are the same
/// files, which matters: they are what every threshold in
/// <see cref="PromptPicture"/> was measured against, so swapping them for
/// re-captured Mac ones would quietly invalidate all of it.
///
/// <para>Each is read once and kept. Building a <see cref="PromptPicture"/> does
/// real work — it shrinks, finds the lettering and cuts the result into pieces —
/// and doing that again every time a kit is switched on would be noticeable.</para>
/// </remarks>
public partial class MainWindow
{
    private readonly Dictionary<string, PromptPicture?> _prompts = new(StringComparer.Ordinal);

    private KeyLetters? _keyLetters;

    /// <summary>The picture for a kit's prompt, or null if it cannot be read.</summary>
    /// <param name="name">
    /// The file's own name, as <c>AutoKits.WordToRead</c> spells it — "hannah",
    /// "pirate-davey" and so on.
    /// </param>
    private PromptPicture? Prompt(string name)
    {
        if (_prompts.TryGetValue(name, out PromptPicture? held)) return held;

        PromptPicture? built = null;

        if (Embedded($"prompt-{name}.png") is { } picture)
            built = new PromptPicture(picture, AutoKits.WordToRead(name));

        _prompts[name] = built;
        return built;
    }

    /// <summary>The sheet the button kits read their key off, or null.</summary>
    private KeyLetters? Letters()
    {
        if (_keyLetters != null) return _keyLetters;

        // The blue channel, matching the Windows build. On a white-on-black
        // sheet it agrees with the brightness picture, but the reader's numbers
        // were measured against this, so it is not worth quietly changing.
        if (Embedded("key-letters.png", blueOnly: true) is { } sheet)
            _keyLetters = new KeyLetters(sheet);

        return _keyLetters;
    }

    /// <summary>One embedded picture as the brightness image the matching uses.</summary>
    private static GrayImage? Embedded(string name, bool blueOnly = false)
    {
        try
        {
            using Stream? file = typeof(MainWindow).Assembly.GetManifestResourceStream(name);
            if (file == null) return null;

            using var picture = new Bitmap(file);

            int width = picture.PixelSize.Width, height = picture.PixelSize.Height;
            if (width <= 0 || height <= 0) return null;

            int stride = width * 4;
            var colour = new byte[stride * height];

            // Through a native buffer rather than by pinning, the same as
            // KitArtImage: it keeps this project from needing unsafe code for
            // one call.
            nint buffer = Marshal.AllocHGlobal(colour.Length);

            try
            {
                picture.CopyPixels(new PixelRect(0, 0, width, height), buffer, colour.Length, stride);
                Marshal.Copy(buffer, colour, 0, colour.Length);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }

            if (!blueOnly) return GamePicture.ToGray(colour, width, height);

            var blue = new byte[width * height];
            for (int i = 0; i < blue.Length; i++) blue[i] = colour[i * 4];

            return new GrayImage(width, height, blue);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            // A picture that will not read means that kit cannot be watched for.
            // The page says so rather than the kit quietly never firing, which
            // is the failure this whole feature is prone to.
            return null;
        }
    }
}
