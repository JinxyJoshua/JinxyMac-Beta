using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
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
    private sealed record KitCard(AutoKitInfo Kit, CheckBox Switch, TextBlock State);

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

    private Control KitCardFor(AutoKitInfo kit)
    {
        var state = new TextBlock
        {
            Text = "Off",
            FontSize = 12,
            Foreground = Themed("TextMuted", Colors.Gray),
            Margin = new Avalonia.Thickness(0, 4, 0, 0)
        };

        var toggle = new CheckBox { VerticalAlignment = VerticalAlignment.Center };

        toggle.IsCheckedChanged += (_, _) => KitSwitched(kit, toggle);

        var name = new TextBlock
        {
            Text = kit.Name,
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Foreground = Themed("TextBright", Colors.White)
        };

        var role = new TextBlock
        {
            Text = $"{kit.Role}  ·  {kit.Ability}  ·  {kit.Key}",
            FontSize = 11,
            FontWeight = FontWeight.Medium,
            Foreground = Accent(),
            Margin = new Avalonia.Thickness(0, 3, 0, 0)
        };

        var about = new TextBlock
        {
            Text = kit.About,
            FontSize = 12,
            Foreground = Themed("TextMuted", Colors.Gray),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 520,
            Margin = new Avalonia.Thickness(0, 6, 0, 0)
        };

        var words = new StackPanel { Margin = new Avalonia.Thickness(0, 0, 44, 0) };
        words.Children.Add(name);
        words.Children.Add(role);
        words.Children.Add(about);
        words.Children.Add(state);

        var row = new Grid();
        row.Children.Add(words);

        toggle.HorizontalAlignment = HorizontalAlignment.Right;
        toggle.VerticalAlignment = VerticalAlignment.Top;
        row.Children.Add(toggle);

        var card = new Border { Padding = new Avalonia.Thickness(16, 14, 16, 14), Child = row };
        card.Classes.Add("card");

        _kitCards.Add(new KitCard(kit, toggle, state));

        return card;
    }

    // ---- switching one on and off ----

    private void KitSwitched(AutoKitInfo kit, CheckBox box)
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
                code => MacHotkeyWatcher.IsDown(code) && RobloxInFront());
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
            () => MacHotkeyWatcher.IsDown(KeyCodeFor(kit)) && RobloxInFront(),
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
            () => MacHotkeyWatcher.IsDown(KeyCodes.Slash) && RobloxInFront(),
            () => MacHotkeyWatcher.IsDown(KeyCodes.Return)
                  || MacHotkeyWatcher.IsDown(KeyCodes.Escape)
                  || MacHotkeyWatcher.IsDown(KeyCodes.LeftMouse));

    private void StopChatWatch()
    {
        if (_autoKit != null || _kitButtons.Count > 0) return;

        _chat?.Dispose();
        _chat = null;
    }

    private static bool RobloxInFront() => GameWindow.IsFront(MacCapture.Windows());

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
