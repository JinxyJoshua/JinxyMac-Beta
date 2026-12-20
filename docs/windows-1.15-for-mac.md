# Windows Jinxy 1.15.0 to 1.15.4: what to bring to the Mac version

Written 2026-12-20. The Mac app (JinxyMac) is on 1.3.3. Windows went from 1.14.0 to 1.15.4 between
2026-12-17 and 2026-12-19. This lists everything that changed, in the order to do it, with what the
Mac side needs to watch out for.

Windows source: `C:\Users\Joshua\_dev\Joshua\MyBlinkStyleClicker\MyBlinkStyleClicker` (branch
`pro-key-system`). The file names below are in that folder. Read the Windows file before writing the
Mac one: the comments explain why each number is what it is.

**Rules that carry over**

- Do not copy code from Blur AutoClicker, Lyre or Fleasion. They are GPL, and Jinxy's Plus could not stay locked.
- Do not read or change Roblox's memory, inject anything, or get between Roblox and its downloads.
- Anything that plays part of the game for the player shows a ban warning, and starts switched off
  every time the app opens.
- "Plus" is the paid tier in everything a user sees.

---

## 1. Clicking

### 1.1 The click engine sends the speed that was set (1.15.0, changed in 1.15.2 and 1.15.4)

- The loop sends the rate on the slider, and the readout shows what really goes out.
- Up to 125 CPS every click is single and evenly spaced. Each press and each gap is at least 4 ms
  (`ClickBurst.ShortestMs`), so the game sees both halves.
- Above 125 CPS clicks go out in pairs, and above 500 CPS in threes. The average speed never
  changes to fit the grouping.
- At least 1 ms, or a tenth of each turn, is kept with the button up, so 100% duty can't become one endless press.
- **Fast pairs** (1.15.4, Clicker > Precision, off by default): pairs from 50 CPS up, for people who
  think it lands better. `ClickBurst.PairsWhenAskedFromCps = 50`.
- Files: `ClickBurst.cs` and `ClickBurst.Tests.cs` are plain C# with no Windows calls, so they can be copied as they are.

### 1.2 HitFix is off by default (1.15.0)

- It held everyone near 33 CPS. It was switched off once for existing users, and turning it back on sticks.
- Nobody has tested whether this lands more hits in BedWars.

### 1.3 Steadier timing (1.15.4)

- `PreciseWait.cs` sleeps on a high-resolution timer until about 0.5 ms before the click, then
  spins. Measured on Windows: clicks went from about 0.47 ms off to about 0.1 ms. At 190 CPS the
  real rate went from 176 to 188.
- **Mac:** the Windows file uses a Windows waitable timer. Rebuild the same idea with
  `mach_wait_until` (or a `nanosleep` and a short spin) on a high-priority thread. Keep the tests:
  never early, a median under 0.5 ms late, and stopping promptly when cancelled.

### 1.4 Hold mode with other keys (1.15.4)

- Shake, building and click-and-switch keys each start a run of their own. In Hold mode they had
  been waiting for the main click key too, so they did nothing.
- `ClickGate.cs` is the whole rule: open when not in Hold mode, or the key is held, or the run was
  started by another key. A run started by the crossbow pauses while Jinxy itself is in front.
- `ClickGate.cs` and its tests are plain C#, so they can be copied.

---

## 2. Macro page (was Auto Kit, then Automation)

**Warning on the page, the cards and the site: "You can get banned for using this." Nothing on it
stays on between launches.**

### 2.1 Nine kits work with nothing to teach (1.15.1 to 1.15.3)

| Kit | What it does |
|---|---|
| Pirate Davey | the player holds X, Jinxy does the click that breaks the cannon right after launch |
| Hannah | taps F when "Blood For Blood" shows |
| Evelynn | taps for "Teleport", and leaves the item shop alone |
| Grim Reaper | taps for "Consume" |
| Beekeeper Beatrix | short hold (250 ms) for "Bee / Pick Up" |
| Metal Detector | holds about 1.3 s for "Collect" |
| Star Collector Stella | taps for "\<kind\> Star / Collect" |
| Void Knight | button kit: feeds him when his round button is pink, iron and emeralds each switchable |
| Freiya | button kit: fires her frost when the button turns gold |

- Prompt kits compare the screen with built-in pictures (`Assets/Prompts/*.png`). Each picture only
  looks at the key, and at the one word that tells that kit apart (`AutoKits.WordToRead`).
- The item shop is never pressed for. "Leave alone" lets a player add other prompts to ignore.
- Nothing is pressed while chat is open. `ChatWatch` and `ChatGuard` watch for `/`, then Enter,
  Escape or a click.
- **Button kits:** Void Knight and Freiya read the key off the small black badge on the button
  (`KeyLetters.cs`), so a changed key is followed, and they put it on the card.
- **Davey's timer** (`CannonBreaker.cs`): the launch goes off after a 400 ms hold, then it clicks
  after the "Click after" time. That was 50 ms and is 30 ms since 1.15.4, because he wanted more room.
  Much under 30 risks breaking the cannon before the launch. The time can be changed on the card, and so can the clicks (1 to 5).
- "Teach my own" was removed on purpose. Eldertree was removed on purpose.
- Files: `AutoKit.cs`, `AbilityButton.cs`, `KeyLetters.cs`, `CannonBreaker.cs`, `MainWindow.AutoKit.cs`,
  `Assets/Prompts/`, `Assets/key-letters.png`. The matching itself is plain C#.

### 2.2 Screen size: the reason it only worked on Joshua's PC (1.15.4) - most important for Mac

The pictures came from a 1920x1080 screen at 100% scaling. A picture only 3% off stops matching.
At 125% or 150% it found nothing (0 of 5 frames). **Every Retina Mac draws at 2x, so the Mac needs this from day one.**

- `PictureSize.cs`, `SizeFinder`:
  - Starts at the size the OS says. On Mac that's the window's backing scale.
  - It then tries other sizes until a prompt is recognised: the likely ones (100%, 125%, 150%, 175%,
    200%, 133%, 75%, 83%, 71%, and the game's height divided by 1080) alternate with a 4% sweep from 0.6x to 3x.
  - It saves what it found relative to the OS scaling (`PromptSize` and `ButtonSize` in settings),
    so a scaling change is followed.
  - The card says **LEARNING SCREEN** until it knows.
- **Every kit fine-tunes its own size.** At 175% the game drew Hannah's prompt at 170%, because it
  rounds text to whole sizes. It matched 0.69 at 175% and 0.91 at 170%. A near miss (0.6 or more) is
  looked at again up to 6% bigger and smaller (`AutoKitWatcher.LookAgain`), and the size that worked is remembered.
- **Look at the whole game when prompts are bigger.** Normally only the middle 60% by 71% is
  looked at, to save time. At 175% Davey's "Launch Self" fell below that, so it was seen only one
  look in eight. Above 1.1x the whole game is always used, shrunk first so it costs no more.
- **Button kits:** the search area grows with the size (`GamePicture.AbilityPlace`). The button sits
  310 px left of the middle and 229 px up from the bottom at 1x, and at 150% it had gone past the top of the old area.
- **Thresholds:**
  - 0.80 to press.
  - 0.77 on a resized screen, because resizing costs real prompts up to 0.05. Recordings showed no wrong presses at this.
  - 0.72 for Davey, as the player holds the key anyway.
  - Nothing that wasn't a kit prompt ever scored over 0.70.
- **Pressing the kit's own key with nothing recognised** sends the last picture to a background
  thread to try every size. It must never block looking: it took 2.6 s, and a prompt that came up
  meanwhile was missed. Once anything has been recognised at the current size, it stops.
- **Speed:**
  - Resize "down first, then across" with SIMD: 55 ms became 8 ms per look.
  - Turning colour into "least of R, G, B" with SIMD: 10 ms became 4 ms.
  - Time from a prompt appearing to a press at 175%, with Roblox running: 62 ms.
- **Debugging help in dev builds only** (`MainWindow.KitDebug.cs`): when the key was pressed and nothing was
  recognised, it saves that picture and a log line. One saved picture is how the cut-off was found.
- **Mac specifics:**
  - Screen capture needs the **Screen Recording** permission, and pressing keys needs **Accessibility**. Say which one is missing.
  - On Windows, capture had to switch its thread to per-monitor DPI awareness. Without it, after
    scaling changed, Windows gave shrunken coordinates and only the top left of the game was captured.
    On Mac, make sure the capture is in real pixels, not points.
  - Tests that can be copied: `PictureSize.Tests.cs` (with the real 175% Hannah crop
    `Testing/fixtures/hannah-175.png`) and `AutoKit.Tests.cs`.
- Measured on Joshua's own recordings, redrawn at 125%, 150%, 175% and 200%:
  - Davey, Beatrix, Stella, Void Knight and Freiya were found at every size, with no wrong presses.
  - Evelynn, Grim Reaper and Metal Detector only had a frame or two to test.
  - Joshua confirmed Davey and Hannah in real games at 175%.

### 2.3 Crossbow switcher (1.15.3 card, rebuilt in 1.15.4)

- It's the first card on the Macro page, with a picture (`Assets/crossbow.png`), two slots, and its own hotkey that can toggle or hold.
- **It makes its own shot** (`CrossbowSwitcher.cs`):
  1. Crossbow key down.
  2. After 35 ms, click for 20 ms, with the autoclicker held off that whole time.
  3. Sword key.
  4. Wait 1275 ms.
- That makes one shot every 1.33 s. The BedWars wiki gives the crossbow a 1.3 s cooldown, so going faster wastes shots.
- The schedule never drifts: it is counted from the start, and a long stall is let go instead of caught up.
- A "Use the best times" button. Old default times (21 and 1300) are moved to the new ones once.
- The "Autoclicker on too, at your speed" option (on by default) starts the clicker with it and stops it again.
- Stopping at any point puts the sword back with no key or button left held. There's a test for this.
- It pauses while Jinxy is in front or chat is open.
- Nobody has tested it in a real match.

---

## 3. Kit Wheel

- It came back to the sidebar (1.15.3).
- **Kit fusion** (1.15.4):
  - A "1 kit / 2 kits (fusion)" switch rolls two different kits at once, side by side.
  - With an odd number left, the last kit is paired with one already played.
  - The switch is saved, and both reels slow down together.
  - `KitWheel.RollTogether` and its tests are plain C#.
- Fixed: loading a saved wheel left the last rolled kit on screen.

---

## 4. Mod page

- **Crosshair** is the first tab, and free (1.15.4). The other Mod tabs are Plus and send a free user to
  the Plus page. Ready-made crosshairs are free, and building your own is Plus.
- **FPS limit that works** (1.15.1):
  - Since September 2025 Roblox ignores the old FastFlag.
  - The setting it reads is `FramerateCap` in `GlobalBasicSettings_13.xml`, written only while Roblox is closed.
  - "Unlimited" writes 9999 (Joshua insisted). Roblox may still stop at 240.
  - **Mac:** find where the Mac client keeps that file. It hasn't been checked.
- **FastFlags** only offer the 18 that Roblox allows. Each has its own setting, and imports drop the
  ones Roblox blocks (`AllowedFlags.cs`). The Mac already has the import. It still needs the per-flag settings.
- **Clear View** (1.15.3), Plus:
  - Plain ground: texture quality 0, no grass, and flat plastic and stud files.
  - Clouds: a gray sky and empty cloud files.
  - Less weather: graphics level 1.
  - It keeps `.jinxybak` copies, and puts itself back after Roblox updates.
  - **It does not change BedWars block pictures**, which are the game's own downloads. The card says so now.
- **Potato Graphics** (1.15.4), on top of Clear View:
  - One button switches on all three, plus MSAA off, parts at their lowest detail, still grass and frozen lighting.
  - Undo turns off only what it turned on.
  - No two Clear View parts share a flag, so they can't undo each other.
  - Joshua wanted textures gone or blurred like a paid tool called Nexus. That can't be done from
    outside: Roblox's downloaded pictures carry a check that matches no standard checksum. Don't
    forge it. An NVIDIA LOD-bias slider was offered for Windows. Macs have nothing like it.
- **Custom death sound** (1.15.3): replaces `oof.ogg` and `ouch.ogg` in Roblox's `content/sounds`.
- **Motion blur** (1.15.1, made lighter in 1.15.4):
  - A see-through layer over the game that smears while the camera turns.
  - It draws 2, 4 or 6 copies depending on how long the streak is (it used to be 7 at any strength).
    Lowest strength is 5, and it lingers 3 s.
  - **Mac:** needs a click-through borderless window above Roblox. The capture also needs Screen Recording.
- **SOCD** and **Motion Blur** moved into Mod as tabs (1.15.3).
- **Mac reminder:** anything written inside `Roblox.app` needs the App Management permission (macOS 13
  and up). Diagnose it by trying the write, the way the flags already do.

---

## 5. Server page

- **Right cities** (1.15.3): ip-api puts Roblox's own 128.116.x addresses in the wrong city. The
  right table is in `RobloxRegions.cs`.
- **Better matchmaking** (1.15.3), Plus:
  - Join a server in the region you pick: RoValra's region list, crossed with Roblox's public server list, then a `roblox://` link.
  - In BedWars this only picks the lobby, because the game picks its own match server. The page says so.
  - It works the same on Mac.

---

## 6. Sidebar and pages

- The sidebar is down to a few groups: Clicking, Game, Performance, Capture, App, Plus.
- **Recorder/Editor** (1.15.4): Recorder, Clip Studio and Video Editor are tabs on one page. Recorder is free, and the other two are Plus.
- **Customize** (Settings): tabs can be hidden, renamed and moved.
  - Since 1.15.4 **whole sections** can be hidden and moved up and down too.
  - **Settings can never be hidden**, or there would be no way back. A test makes sure.
  - `NavLayout.cs` (plain C#) has `HiddenGroups`, `ShowsGroup`, `ShowsItem` and `MoveGroup`, with tests.
- **Moved in 1.15.3:** Presets became a tab on Clicker, History and Theme went into Settings, and the Performance page is Gaming Mode, Lower Ping and Tweaks.
- **Hide to bubble** (1.15.0):
  - The window hides and leaves a small round always-on-top button. Click it to reopen, drag it to move.
  - The spot is saved and kept on a real screen. Opening Jinxy again brings the window back.
  - Timers pause while hidden.
  - In 1.15.1 the bubble can be resized and locked.
- **Warning when Roblox runs as administrator** (1.15.2), because Windows blocks the clicks then. Windows only.
- **Sword hitreg gauges and the MS generator** (1.15.1). The MS generator follows the theme colour (1.15.3).
- **Anti-Ghost** (1.15.1): gives each click its own screen refresh.

---

## 7. Removed on purpose (don't add to the Mac)

- Hit Registration (Auto-tune, Blockhit assist, Combat profiles)
- Humanize
- Sound cues
- App Targeting
- Key macros
- The old multi-slot Auto Switcher (now the two-slot crossbow card)
- Input & Network tweaks
- Seasonal themes and snow
- The 1.15.0 dial redesign of the Clicker page
- "Teach my own" kit
- Eldertree

Rounded UI is wanted again, but not designed yet.

---

## 8. Windows only (nothing to port)

- Smart App Control
- The DPI-awareness fix (the Mac needs the idea, see 2.2)
- The admin warning
- Gaming Mode and PC tweaks
- The Display switcher
- NVIDIA LOD bias
- The Inno installer
- The elevated FPS helper

---

## 9. Not proven yet, on either platform

- Kit macros on anybody else's PC.
- 200% scaling in a real game.
- The new crossbow in a match.
- The faster reaction, which Joshua hasn't confirmed by feel.
- Death sound, Clear View and Potato Graphics in game.
- Whether HitFix off lands more hits.
