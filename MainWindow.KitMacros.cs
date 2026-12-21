using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JinxyMac.Core;
using JinxyMac.Engine;

namespace JinxyMac;

/// <summary>
/// The Macro page: a card for each kit, and the watcher behind them.
/// </summary>
/// <remarks>
/// Which kits are on is deliberately never saved. This presses keys by itself
/// and can get an account banned, so it only ever runs because somebody switched
/// it on this time — closing Jinxy is always enough to stop all of it.
///
/// <para>Cards are built in code rather than from a template, for the same
/// reason as the scoreboard: this machine cannot run the app, and a binding path
/// that was wrong would fail silently on somebody else's Mac. Built this way the
/// compiler catches it.</para>
/// </remarks>
public partial class MainWindow
{
    private sealed record KitCard(AutoKitInfo Kit, ToggleSwitch Switch, TextBlock State);

    private readonly List<KitCard> _kitCards = new();
    private readonly MacGameView _view = new();
    private readonly Dictionary<string, ButtonPresser> _kitButtons = new();

    private AutoKitWatcher? _autoKit;
    private DispatcherTimer? _kitTimer;
    private ChatWatch? _chat;
    private CannonBreaker? _cannon;
    private SizeFinder? _buttonFinder;

    private const string CannonKit = "Pirate Davey";

    private static ButtonKit? ButtonOf(AutoKitInfo kit) => kit.Name switch
    {
        "Void Knight" => ButtonKit.VoidKnight,
        "Freiya" => ButtonKit.Freiya,
        _ => null
    };

    /// <summary>The file name a kit's built-in prompt is kept under.</summary>
    private static string PromptName(AutoKitInfo kit) =>
        kit.Name.ToLowerInvariant().Replace(' ', '-');

    /// <summary>
    /// This platform's code for the key a kit presses.
    /// </summary>
    /// <remarks>
    /// Translated rather than cast. The kits carry the letter printed on the
    /// key, and on Windows a letter's virtual-key code happens to equal its
    /// uppercase ASCII value — so casting it worked there by coincidence. macOS
    /// numbers the same keys completely differently (F is 3, not 70), so the
    /// cast would press something else entirely. See <see cref="KeyCodes"/>,
    /// which exists because of exactly this.
    /// </remarks>
    private static int KeyCodeFor(AutoKitInfo kit) => KeyCodes.For(kit.Key) ?? 0;

    private void WireKitMacros()
    {
        BuildKitCards();

        KitStopAllButton.Click += (_, _) =>
        {
            foreach (KitCard card in _kitCards) card.Switch.IsChecked = false;
        };

        KitPermissionButton.Click += (_, _) =>
        {
            if (MacPermissions.ScreenRecording() != Permission.Granted)
                MacPermissions.RequestScreenRecording();
            else
                Open("x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility");
        };
    }

    /// <summary>One card per kit, in the order they are listed.</summary>
    private void BuildKitCards()
    {
        KitMacroList.Children.Clear();
        _kitCards.Clear();

        foreach (AutoKitInfo kit in AutoKits.All)
            KitMacroList.Children.Add(KitCardFor(kit));
    }


    /// <summary>
    /// A mark for each role, in characters every Mac has.
    /// </summary>
    /// <remarks>
    /// The Windows build uses Segoe MDL2 icons, a font that does not exist on a
    /// Mac — those codepoints would come out as empty boxes. These are ordinary
    /// symbols instead, which is the only part of the card's look that could not
    /// come across as it was.
    /// </remarks>
    private static string GlyphFor(string role) => role switch
    {
        "MOVEMENT" => "\u27A4",   // arrow
        "FIGHTER" => "\u2694",    // crossed swords
        "ECONOMY" => "\u25C8",    // diamond
        _ => "\u2605"             // star
    };

    private Control KitCardFor(AutoKitInfo kit)
    {
        Color tint = Color.Parse(kit.Colour);
        var tinted = new SolidColorBrush(tint);

        var state = new TextBlock
        {
            Text = "Off",
            FontSize = 11,
            Foreground = Themed("TextMuted", Colors.Gray),
            Margin = new Thickness(0, 10, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };

        var toggle = new ToggleSwitch
        {
            OnContent = null,
            OffContent = null,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        toggle.IsCheckedChanged += (_, _) => KitSwitched(kit, toggle);

        var body = new StackPanel();

        body.Children.Add(KitCardHeader(kit, tinted));
        body.Children.Add(KitCardArt(kit));
        body.Children.Add(KitCardControls(kit, tinted, toggle));

        body.Children.Add(new TextBlock
        {
            Text = kit.About,
            FontSize = 12,
            Foreground = Themed("TextMuted", Colors.Gray),
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 12, 0, 0)
        });

        // Void Knight spends real resources, so what he is allowed to spend is
        // on his own card rather than buried in settings.
        if (kit.Name == "Void Knight") body.Children.Add(VoidOptions(tinted));

        body.Children.Add(state);

        var frame = new Grid();
        frame.Children.Add(body);

        foreach (Control corner in Corners(tinted)) frame.Children.Add(corner);

        var card = new Border
        {
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 12, 12),
            Child = frame
        };

        card.Classes.Add("card");

        _kitCards.Add(new KitCard(kit, toggle, state));

        return card;
    }

    /// <summary>The kit's name, and its role in the corner.</summary>
    private Control KitCardHeader(AutoKitInfo kit, IBrush tint)
    {
        var badge = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            BorderThickness = new Thickness(1),
            BorderBrush = tint,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = GlyphFor(kit.Role),
                FontSize = 12,
                Foreground = tint,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var role = new TextBlock
        {
            Text = kit.Role,
            FontSize = 10,
            FontWeight = FontWeight.Bold,
            Foreground = tint,
            VerticalAlignment = VerticalAlignment.Center
        };

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        right.Children.Add(role);
        right.Children.Add(badge);

        var header = new DockPanel { LastChildFill = false };

        DockPanel.SetDock(right, Dock.Right);
        header.Children.Add(right);

        header.Children.Add(new TextBlock
        {
            Text = kit.Name,
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = Themed("TextBright", Colors.White),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        return header;
    }

    /// <summary>The kit's picture, which is what makes the card recognisable.</summary>
    private Control KitCardArt(AutoKitInfo kit)
    {
        Bitmap? art = LoadKitImage(kit.Name);

        Control face = art != null
            ? new Image { Source = art, Stretch = Stretch.UniformToFill }
            : new TextBlock
            {
                Text = kit.Name,
                FontSize = 13,
                Foreground = Themed("TextMuted", Colors.Gray),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

        return new Border
        {
            Height = 148,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Margin = new Thickness(0, 12, 0, 0),
            Background = Themed("Sunken", Colors.Black),
            Child = face
        };
    }

    /// <summary>The key, the ability it fires, and the switch.</summary>
    private Control KitCardControls(AutoKitInfo kit, IBrush tint, ToggleSwitch toggle)
    {
        var key = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(5),
            Background = Themed("Control", Colors.DimGray),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = kit.Key.ToString(),
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Foreground = Themed("TextBright", Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var ability = new TextBlock
        {
            Text = kit.Ability,
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Foreground = tint,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        left.Children.Add(key);
        left.Children.Add(ability);

        var row = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 14, 0, 0) };

        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        row.Children.Add(left);

        return row;
    }

    /// <summary>What Void Knight is allowed to spend.</summary>
    private Control VoidOptions(IBrush tint)
    {
        var all = new StackPanel { Margin = new Thickness(0, 14, 0, 0), Spacing = 8 };

        all.Children.Add(VoidOption("Feed iron (first two levels)",
            _settings.VoidSpendsIron, on => _settings.VoidSpendsIron = on));

        all.Children.Add(VoidOption("Feed emeralds (last two levels)",
            _settings.VoidSpendsEmeralds, on => _settings.VoidSpendsEmeralds = on));

        return all;
    }

    private Control VoidOption(string label, bool on, Action<bool> set)
    {
        var toggle = new ToggleSwitch
        {
            IsChecked = on,
            OnContent = null,
            OffContent = null,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        toggle.IsCheckedChanged += (_, _) =>
        {
            set(toggle.IsChecked == true);
            _settings.Save();

            // Takes effect on the next switch-on rather than mid-run: changing
            // what he spends while he is feeding would be a surprise.
            foreach (KitCard card in _kitCards.Where(c => c.Kit.Name == "Void Knight"))
                if (card.Switch.IsChecked == true)
                {
                    card.Switch.IsChecked = false;
                    card.Switch.IsChecked = true;
                }
        };

        var row = new DockPanel { LastChildFill = false };

        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);

        row.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = Themed("TextMuted", Colors.Gray),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });

        return row;
    }

    /// <summary>
    /// The four corner marks that frame a card.
    /// </summary>
    /// <remarks>
    /// Drawn as four small borders with two sides each rather than as a picture,
    /// so they take the kit's own colour and stay sharp at any scale.
    /// </remarks>
    private static IEnumerable<Control> Corners(IBrush tint)
    {
        (HorizontalAlignment X, VerticalAlignment Y, Thickness Sides)[] corners =
        {
            (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(2, 2, 0, 0)),
            (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 2, 2, 0)),
            (HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(2, 0, 0, 2)),
            (HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, 2, 2))
        };

        foreach ((HorizontalAlignment x, VerticalAlignment y, Thickness sides) in corners)
            yield return new Border
            {
                Width = 16,
                Height = 16,
                HorizontalAlignment = x,
                VerticalAlignment = y,
                Margin = new Thickness(-6),
                BorderThickness = sides,
                BorderBrush = tint,
                IsHitTestVisible = false
            };
    }

    // ---- switching one on and off ----

    private void KitSwitched(AutoKitInfo kit, ToggleSwitch box)
    {
        if (box.IsChecked != true)
        {
            _autoKit?.Forget(kit.Name);

            if (kit.Name == CannonKit) StopCannon();
            StopKitButton(kit.Name);

            if (_kitCards.All(c => c.Switch.IsChecked != true)) StopKitMacros();
        }
        else if (ButtonOf(kit) is { } button)
        {
            StartChatWatch();
            StartKitButton(kit, button);
            StartKitTimer();
        }
        else if (Prompt(PromptName(kit)) is { } picture)
        {
            StartPromptKit(kit, picture);
            StartKitTimer();
        }
        else
        {
            // The picture could not be read, so this kit cannot be watched for.
            // Said plainly rather than left switched on and never firing, which
            // is the failure this whole feature is prone to.
            box.IsChecked = false;
            KitStatus.Text = $"{kit.Name}'s prompt picture could not be read, so it cannot be watched for.";
            return;
        }

        RefreshKitCards();
    }

    private void StartPromptKit(AutoKitInfo kit, PromptPicture picture)
    {
        if (_autoKit == null)
        {
            StartChatWatch();

            _autoKit = new AutoKitWatcher(
                _view.Look,
                (code, down) => { if (down) _keys.KeyDown(code); else _keys.KeyUp(code); },
                IsTypingInGame,
                new SizeFinder(_settings.KitPromptSize, () => _view.Scale, AutoKitWatcher.SizeStep),
                code => KeyHeld(code) && RobloxInFront());
        }

        _autoKit.Watch(kit.Name, picture, KeyCodeFor(kit),
            onlyWatch: kit.Name == CannonKit, kit.HoldMs);

        if (kit.Name == CannonKit) StartCannon(kit);
    }

    /// <summary>
    /// Davey is watched rather than pressed for: the player holds the launch key
    /// themselves, and Jinxy only does the click that breaks the cannon after it.
    /// </summary>
    private void StartCannon(AutoKitInfo kit)
    {
        _cannon?.Dispose();

        AutoKitWatcher watcher = _autoKit!;

        _cannon = new CannonBreaker(
            () => KeyHeld(KeyCodeFor(kit)) && RobloxInFront(),
            () => watcher.SeenAt(CannonKit),
            down =>
            {
                if (down) _engine.MouseDown(ClickButton.Left);
                else _engine.MouseUp(ClickButton.Left);
            })
        {
            AfterMs = _settings.CannonAfterMs,
            Clicks = _settings.CannonClicks
        };
    }

    private void StopCannon()
    {
        _cannon?.Dispose();
        _cannon = null;
    }

    private void StartKitButton(AutoKitInfo kit, ButtonKit button)
    {
        StopKitButton(kit.Name);

        if (Letters() is not { } letters)
        {
            KitStatus.Text = "The key sheet could not be read, so button kits cannot be watched for.";
            return;
        }

        _buttonFinder ??= new SizeFinder(
            _settings.KitButtonSize, () => _view.Scale, AnySizeButton.SizeStep);

        var reader = new AnySizeButton(letters, button, _buttonFinder);

        _kitButtons[kit.Name] = new ButtonPresser(
            () =>
            {
                if (_view.Abilities(reader.LookAsFarAs) is not { } p) return null;

                reader.Size.GameIs(_view.GameHeight);
                return reader.Read(p.Pixels, p.Width, p.Height);
            },
            (code, down) => { if (down) _keys.KeyDown(code); else _keys.KeyUp(code); },
            IsTypingInGame,
            KeyCodeFor(kit),
            _settings.VoidSpendsIron,
            _settings.VoidSpendsEmeralds);
    }

    private void StopKitButton(string kit)
    {
        if (_kitButtons.Remove(kit, out ButtonPresser? old)) old.Dispose();
    }

    // ---- chat, which nothing presses through ----

    private bool IsTypingInGame() => _chat?.IsOpen == true;

    private void StartChatWatch() =>
        _chat ??= new ChatWatch(
            () => KeyHeld(KeyCodes.Slash) && RobloxInFront(),
            () => KeyHeld(KeyCodes.Return)
                  || KeyHeld(KeyCodes.Escape)
                  || KeyHeld(KeyCodes.LeftMouse));

    private void StopChatWatch()
    {
        if (_autoKit != null || _kitButtons.Count > 0) return;

        _chat?.Dispose();
        _chat = null;
    }

    /// <summary>
    /// Whether a key or button is held, on a platform that can answer.
    /// </summary>
    /// <remarks>
    /// The reader behind this is a macOS call, and reaching it anywhere else
    /// throws rather than returning false — which would take the app down the
    /// moment somebody switched a kit on while running the build on Windows,
    /// as it is during development. Nothing is held on a platform that cannot
    /// be asked, which stops every kit without crashing any of them.
    /// </remarks>
    private static bool KeyHeld(int code) =>
        OperatingSystem.IsMacOS() && MacHotkeyWatcher.IsDown(code);

    private static bool _robloxFront;
    private static DateTime _frontCheckedAt = DateTime.MinValue;

    private static readonly TimeSpan FrontCheckEvery = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Whether Roblox is the window in front, asked no more often than it is
    /// worth asking.
    /// </summary>
    /// <remarks>
    /// Every caller of this used to walk the whole window list, and between the
    /// card refresh and the presser threads that was several full scans a
    /// second — each one allocating and reading a string per window on screen.
    /// Which window is in front does not change faster than this.
    /// </remarks>
    private static bool RobloxInFront()
    {
        DateTime now = DateTime.UtcNow;

        if (now - _frontCheckedAt < FrontCheckEvery) return _robloxFront;

        _robloxFront = GameWindow.IsFront(MacCapture.Windows());
        _frontCheckedAt = now;

        return _robloxFront;
    }

    // ---- keeping the page in step ----

    private void StartKitTimer()
    {
        _kitTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _kitTimer.Tick -= KitTick;
        _kitTimer.Tick += KitTick;
        _kitTimer.Start();
    }

    private void KitTick(object? sender, EventArgs e) => RefreshKitCards();

    /// <summary>
    /// Stops everything, which is also what closing the window does.
    /// </summary>
    private void StopKitMacros()
    {
        _kitTimer?.Stop();

        StopCannon();

        foreach (string kit in _kitButtons.Keys.ToList()) StopKitButton(kit);

        // What it learned about this screen is worth keeping even though which
        // kits were on is not: the size is a fact about the Mac, not a choice,
        // and relearning it costs a few seconds of missed prompts every launch.
        RememberKitSizes();

        _autoKit?.Dispose();
        _autoKit = null;

        StopChatWatch();
    }

    private void RememberKitSizes()
    {
        bool changed = false;

        if (_autoKit?.Size is { Sure: true } prompt
            && Math.Abs(prompt.NextToSystem - _settings.KitPromptSize) > 0.001)
        {
            _settings.KitPromptSize = prompt.NextToSystem;
            changed = true;
        }

        if (_buttonFinder is { Sure: true } button
            && Math.Abs(button.NextToSystem - _settings.KitButtonSize) > 0.001)
        {
            _settings.KitButtonSize = button.NextToSystem;
            changed = true;
        }

        if (changed) _settings.Save();
    }

    private void RefreshKitCards()
    {
        bool anyOn = _kitCards.Any(c => c.Switch.IsChecked == true);

        foreach (KitCard card in _kitCards)
            card.State.Text = StateOf(card);

        KitStopAllButton.IsEnabled = anyOn;

        ShowKitPermissions(anyOn);
    }

    private string StateOf(KitCard card)
    {
        if (card.Switch.IsChecked != true) return "Off";

        if (!RobloxInFront()) return "Waiting for Roblox to be in front";
        if (IsTypingInGame()) return "Paused while you are typing";

        if (ButtonOf(card.Kit) is not null)
            return _buttonFinder is { Sure: true }
                ? "Watching the button"
                : "Learning the screen";

        if (_autoKit is not { } watcher) return "Off";

        return watcher.Size.Sure
            ? $"Watching for {card.Kit.Ability.ToLowerInvariant()}"
            : "Learning the screen";
    }

    /// <summary>
    /// Says which permission is missing, because they fail differently.
    /// </summary>
    /// <remarks>
    /// Without Screen Recording the capture does not fail — it hands back the
    /// wallpaper with every window missing, so a kit looks switched on and
    /// simply never fires. Without Accessibility the looking works and the press
    /// does nothing. Both end as "it does not work", so the page says which.
    /// </remarks>
    private void ShowKitPermissions(bool anyOn)
    {
        bool canSee = MacPermissions.ScreenRecording() == Permission.Granted;
        bool canPress = MacPermissions.Accessibility() == Permission.Granted;

        KitPermissionNotice.IsVisible = anyOn && !(canSee && canPress);

        if (!KitPermissionNotice.IsVisible) return;

        KitPermissionText.Text = !canSee
            ? "macOS has not given Jinxy Screen Recording, so it cannot see the game. "
              + "It will not fail — it will simply never recognise anything."
            : "macOS has not given Jinxy Accessibility, so it can see the prompts but "
              + "cannot press anything.";

        KitPermissionButton.Content = !canSee ? "Allow screen recording" : "Open Accessibility";
    }
}
