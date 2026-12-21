using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using JinxyMac.Core;
using JinxyMac.Engine;

namespace JinxyMac;

/// <summary>
/// The crossbow switcher: out, one shot, sword back, on a schedule.
/// </summary>
/// <remarks>
/// It used to be left to whichever of the clicker's clicks happened to land
/// while the crossbow was out. It makes that click itself now, once the swap has
/// had time to be seen, with the clicker held off until the sword is back — so
/// one swap is one shot at any click speed.
///
/// <para>Like the kit macros, this is never on at launch: it plays part of the
/// game for you.</para>
/// </remarks>
public partial class MainWindow
{
    private CrossbowSwitcher? _crossbow;

    private void WireCrossbow()
    {
        if (EmbeddedPicture("crossbow.png") is { } picture) CrossbowImage.Source = picture;

        CrossbowEnabled.IsCheckedChanged += (_, _) =>
        {
            if (_loading) return;
            RefreshCrossbow();
        };

        CrossbowClicksToggle.IsCheckedChanged += (_, _) =>
        {
            if (_loading) return;

            _settings.CrossbowClicks = CrossbowClicksToggle.IsChecked == true;
            _settings.Save();

            RefreshCrossbow();
        };

        foreach (RadioButton choice in CrossbowModePanel.Children.OfType<RadioButton>())
        {
            choice.IsCheckedChanged += (sender, _) =>
            {
                if (_loading) return;
                if (sender is not RadioButton { IsChecked: true, Tag: string tag }) return;

                _settings.CrossbowHold = tag == "hold";
                _settings.Save();

                RefreshCrossbow();
            };
        }

        // Committed on Enter or on leaving the box, the same convention the rest
        // of the app uses — not on every keystroke, which would restart the
        // switcher mid-type and fight over the field being edited.
        foreach (TextBox box in new[]
                 { CrossbowSlotBox, CrossbowSwordBox, CrossbowOutBox, CrossbowSwordMsBox })
        {
            box.LostFocus += (_, _) => CommitCrossbow();

            box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;

                CommitCrossbow();
                e.Handled = true;
            };
        }

        CrossbowBestButton.Click += (_, _) =>
        {
            CrossbowOutBox.Text = CrossbowSwitcher.BestBowMs.ToString();
            CrossbowSwordMsBox.Text = CrossbowSwitcher.BestSwordMs.ToString();

            CommitCrossbow();
        };

        Bind(CrossbowHotkeyButton, "the crossbow", (code, name) =>
        {
            _settings.CrossbowHotkeyCode = code;
            _settings.CrossbowHotkeyName = name;
        });

        ClearCrossbowHotkeyButton.Click += (_, _) =>
        {
            _settings.CrossbowHotkeyCode = HotkeyBinding.Unbound.Code;
            _settings.CrossbowHotkeyName = HotkeyBinding.Unbound.Name;
            _settings.Save();

            CrossbowHotkeyButton.Content = HotkeyBinding.Unbound.Name;

            RefreshCrossbow();
        };
    }

    /// <summary>Puts the remembered settings back on the card.</summary>
    private void LoadCrossbow(AppSettings s)
    {
        CrossbowSlotBox.Text = s.CrossbowSlot;
        CrossbowSwordBox.Text = s.CrossbowSwordSlot;
        CrossbowOutBox.Text = s.CrossbowOutMs.ToString();
        CrossbowSwordMsBox.Text = s.CrossbowSwordMs.ToString();
        CrossbowClicksToggle.IsChecked = s.CrossbowClicks;
        CrossbowHotkeyButton.Content = s.CrossbowHotkeyName;

        // Never on at launch. This plays part of the game for you, so it only
        // ever runs because somebody switched it on this time.
        CrossbowEnabled.IsChecked = false;

        RefreshCrossbow();
    }

    /// <summary>Reads what was typed, keeps it, and restarts if it is running.</summary>
    private void CommitCrossbow()
    {
        _settings.CrossbowSlot = Slot(CrossbowSlotBox.Text, _settings.CrossbowSlot);
        _settings.CrossbowSwordSlot = Slot(CrossbowSwordBox.Text, _settings.CrossbowSwordSlot);

        _settings.CrossbowOutMs = Milliseconds(CrossbowOutBox.Text, _settings.CrossbowOutMs, 5, 500);
        _settings.CrossbowSwordMs = Milliseconds(CrossbowSwordMsBox.Text, _settings.CrossbowSwordMs, 50, 5000);

        _settings.Save();

        // Put back tidied, so what is stored and what is shown cannot disagree.
        CrossbowSlotBox.Text = _settings.CrossbowSlot;
        CrossbowSwordBox.Text = _settings.CrossbowSwordSlot;
        CrossbowOutBox.Text = _settings.CrossbowOutMs.ToString();
        CrossbowSwordMsBox.Text = _settings.CrossbowSwordMs.ToString();

        RefreshCrossbow();
    }

    /// <summary>One hotbar key, or what was there before.</summary>
    private static string Slot(string? typed, string before) =>
        AutoKits.ReadKey(typed) is { } key ? key.ToString() : before;

    private static int Milliseconds(string? typed, int before, int least, int most) =>
        int.TryParse(typed?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ms)
            ? Math.Clamp(ms, least, most)
            : before;

    /// <summary>The hotkey pressed, from the watcher.</summary>
    private void CrossbowHotkeyPressed()
    {
        // In hold mode the key is the gate rather than a switch, so a press does
        // not latch anything: the run is already armed and simply unpauses while
        // the key is down. Toggling as well would fight the gate.
        if (_settings.CrossbowHold) return;

        CrossbowEnabled.IsChecked = CrossbowEnabled.IsChecked != true;
    }

    /// <summary>Starts, stops or restarts it to match the card.</summary>
    private void RefreshCrossbow()
    {
        StopCrossbow();

        if (CrossbowEnabled.IsChecked != true)
        {
            CrossbowStatus.Text = "Off.";
            return;
        }

        int bow = KeyCodes.For(_settings.CrossbowSlot.FirstOrDefault()) ?? 0;
        int sword = KeyCodes.For(_settings.CrossbowSwordSlot.FirstOrDefault()) ?? 0;

        if (bow == 0 || sword == 0)
        {
            CrossbowStatus.Text = "Those slots are not keys this can press. Use a letter or a digit.";
            CrossbowEnabled.IsChecked = false;
            return;
        }

        bool hold = _settings.CrossbowHold;
        int hotkey = _settings.CrossbowHotkeyCode;

        if (hold && hotkey < 0)
        {
            CrossbowStatus.Text = "Hold needs a hotkey to hold. Set one, or switch to Toggle.";
            CrossbowEnabled.IsChecked = false;
            return;
        }

        StartChatWatch();

        _crossbow = new CrossbowSwitcher(
            bow, sword, _settings.CrossbowOutMs, _settings.CrossbowSwordMs,
            shoots: () => true,
            waits: () =>
                IsTypingInGame()
                || !RobloxInFront()
                || (hold && !KeyHeld(hotkey)),
            gate: _clicker.InputGate,
            key: (code, down) => { if (down) _keys.KeyDown(code); else _keys.KeyUp(code); },
            button: down =>
            {
                if (down) _engine.MouseDown(ClickButton.Left);
                else _engine.MouseUp(ClickButton.Left);
            });

        // The clicker alongside it, if that was asked for. The switcher holds the
        // same gate the clicker takes for each click, so neither lands in the
        // middle of the other.
        if (_settings.CrossbowClicks && !_clicker.IsRunning) _clicker.Start();

        CrossbowStatus.Text = hold
            ? $"Armed. Hold {_settings.CrossbowHotkeyName} to fire."
            : "Running. One shot every "
              + $"{(_settings.CrossbowOutMs + CrossbowSwitcher.ShotMs + _settings.CrossbowSwordMs) / 1000.0:0.00}s.";
    }

    /// <summary>
    /// Stops it, which always puts the sword back.
    /// </summary>
    /// <remarks>
    /// Disposing waits for the run to finish its current swap, and that swap's
    /// own cleanup is what releases the button and the key — so there is no path
    /// out of here that leaves the crossbow in hand.
    /// </remarks>
    private void StopCrossbow()
    {
        _crossbow?.Dispose();
        _crossbow = null;

        StopChatWatch();
    }

    /// <summary>One embedded picture, for the card.</summary>
    private static Bitmap? EmbeddedPicture(string name)
    {
        try
        {
            using Stream? file = typeof(MainWindow).Assembly.GetManifestResourceStream(name);

            return file == null ? null : new Bitmap(file);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
