# Ped Loader V

[![English](https://img.shields.io/badge/lang-English-2f9e44?style=for-the-badge)](README.md)
[![العربية](https://img.shields.io/badge/lang-%D8%A7%D9%84%D8%B9%D8%B1%D8%A8%D9%8A%D8%A9-1f6feb?style=for-the-badge)](README.ar.md)

**Ped Loader V** — a custom ped loader for GTA V. Add the ped files you downloaded, press Build, and the ped shows up in the
game.

## Screenshots

| Manager UI | In-Game Menu |
| :---: | :---: |
| ![Ped Loader V Manager UI](Docs/Screenshots/App%20ui.png) | ![Ped Loader V In-Game Menu](Docs/Screenshots/Asi%20ui.png) |

- **What it needs at runtime: ScriptHook V.** No ScriptHookVDotNet, no emulator, no extra DLLs, no other
  framework. The same thing every other mod on your list already asks for.
- Easy to install, and it follows the normal GTA V modding conventions, so it should work on the usual
  Legacy builds. Versions other than the current Legacy PC build are **not tested**.
- Everything is logged: when something is wrong it says why, with a code you can search for.
- Free and open source under the GPLv3. Fork it, change it, rename it, ship your own version.

Works with **GTA V Legacy** (the normal PC version with `GTA5.exe`). Enhanced is not supported yet.

## Recommended: the usual limit adjusters

GTA V has fixed-size pools for models, packfiles and memory. Every ped you add takes a slot, and a big
ped/vehicle collection will hit those limits. Nearly everyone who mods GTA V installs these first, and so
should you - they are not optional once you have more than a handful of add-ons:

- [GameConfig](https://www.gta5-mods.com/misc/gta-5-gameconfig-300-cars)
- [Packfile Limit Adjuster](https://www.gta5-mods.com/tools/packfile-limit-adjuster)
- [HeapAdjuster](https://www.gta5-mods.com/tools/heapadjuster)
- [Resource Adjuster](https://www.gta5-mods.com/tools/resource-adjuster)

PedLoader does not install or need them to run, but a large install without them is the usual reason a ped
refuses to spawn or the game dies while loading. Follow each page's own instructions.

## Install

1. Install [ScriptHook V](http://www.dev-c.com/gtav/scripthookv/) - `ScriptHookV.dll` and `dinput8.dll`
   go in the GTA V folder, next to `GTA5.exe`.
2. Copy **`PedLoader.asi`** into that same GTA V folder.
3. Copy **everything else** from here into `Grand Theft Auto V\PedLoader\`.
4. Run `PedLoader.Manager.exe`, add your ped, press **Build & install**.
5. Start the game and press `L`.

That is the whole install. You do not make an RPF and you do not edit an XML file by hand.

**OpenIV is not required.** But it is genuinely useful for checking your work: open
`mods\update\x64\dlcpacks\pedloader\dlc.rpf` in OpenIV and look at what PedLoader put inside. If a ped
misbehaves, comparing the pack against the download is the fastest way to see a missing or misnamed file.
Same for CodeWalker, which can open the pack and show the ped's metadata.

**Close everything that touches the archives before you press Build.** Do not install peds while GTA V is
running, and do not have OpenIV, CodeWalker or any other RPF tool open on `update.rpf` or the pedloader pack.
Two programs writing the same archive is how packs get corrupted, and a corrupted pack can crash the game
on load. The manager already refuses to build while `GTA5.exe` is running; the rest is on you.

You need .NET Framework 4.8 for the manager (Windows 10 and 11 already have it).

If the manager cannot find your game, use the **Game folder...** button or pass
`--game "C:\...\Grand Theft Auto V"` on the command line.

A `mods` folder with `mods\update\update.rpf` (made by OpenIV once, for other mods) is recommended but not
required. Without it the tool asks before touching the base game's `update.rpf`.

## Adding a ped

One control does this: **Add ped...**. It opens a normal file dialog, and you can do either of these:

- **select the files** — the `.yft` alone is enough, or select all four (`lana.yft`, `lana.ytd`, `lana.ydd`,
  `lana.ymt`). Selecting several of a ped's files still adds it once.
- **just go into the ped folder and press Open** — no file selected, and it takes the whole folder. That is
  what you want for a multi-component ped whose body parts sit in a folder.

You can also drag the folder (or the `.yft`) onto the ped list. The dialog opens where you were last time.

Then PedLoader figures out the rest:

| What you downloaded | What happens |
| --- | --- |
| `.yft` + `.ydd` + `.ytd` + `.ymt` loose in one folder | the four files are copied, `IsStreamedGfx=false` — this is the normal single-model ped |
| `.yft` + `.ytd` and a folder named after the ped with `head_`/`uppr_`/`lowr_` parts | the files and the body-part folder are copied, `IsStreamedGfx=true` |
| the same body parts flat, next to the `.yft`, with no folder | a `<ped>` folder is created for the parts, `IsStreamedGfx=true` |
| the inner body-part folder by mistake | it notices the parent has `<ped>.yft` and uses the parent instead |
| a folder with several peds in it | it asks which model you want |

**Body parts always end up in a folder named after the model.** That is how the game finds a component ped,
so you do not have to create `peds.rpf\lana\` by hand or move `head_000_r.ydd` anywhere: if the parts were
sitting flat next to `lana.yft`, PedLoader puts them in `lana\` for you, both in the peds folder and inside
the pack. The build log shows the final path of every file.

**The four-file ped needs nothing special.** `lana.yft`, `lana.ytd`, `lana.ydd`, `lana.ymt` is the simplest
case: the `.ydd` is named after the model, so it *is* the ped's drawable and stays at the root of `peds.rpf`
with the others. PedLoader detects that and marks the ped as a single model, not as body parts.

Your download folder is only read, never moved or changed. Files are copied into `PedLoader\peds\<model>\`.

Then fill in the fields and press **Build & install**:

| Field | What it is |
| --- | --- |
| **Display name** | What the in-game menu shows. |
| **Model** | Read-only. The spawn name, taken from the `.yft`. Lowercase letters, digits, underscores. |
| **Detected as** | male / female / animal, and where that came from. |
| **Gender / type** | `Auto` (trust the detection), `Male`, `Female`, `Animal`. |
| **Layout** | `Auto (detected)`, `Body parts in a folder`, or `One model, no folder`. Detected when you add the ped. Override it when you know better — for example a body part with an unusual name that was not detected. A name like `head_000_r.ydd` always goes in the folder, because putting it at the root would break the ped; `Auto` is right for almost everything. |
| **Save changes** | Writes the settings for that one ped. |
| **Build & install** | This is AddonPeds' "Generate". It builds the pack, copies the plugin, registers it. |
| **Check install** | Read-only report of what is present and what is missing. |

Build while the game is closed. Writing the game's update archive while GTA V holds it open is exactly how
packs get corrupted, so the manager refuses to build while the game is running.

Along the top of the manager there is also:

| Control | What it does |
| --- | --- |
| **Language** | English / العربية / Русский / Español, for both the manager and the in-game menu |
| **Accent** / **Text** | colour pickers for the menu accent and font colour |
| **Reset** | back to the default black panel with white text |
| **Theme** | dark (default) or light window |

Next to the ped list:

| Control | What it does |
| --- | --- |
| **Open peds folder** | opens `PedLoader\peds` in Explorer |
| **Refresh** | re-reads the ped folder after you copied something in by hand |
| **Remove** | deletes that ped's folder inside `PedLoader\peds` after asking. Nothing outside it is touched. |
| **Verify only** | full build and validation without writing anything |

The manager remembers your last folder, your game folder and your theme in `PedLoader.manager.ini`, so the
dialogs and the window come back the way you left them.

## The four things everyone gets stuck on

**"Do I have to make an RPF file myself?"**
No. An empty `mods\update\x64\dlcpacks\pedloader\` folder before your first build is normal - the program
writes `dlc.rpf` into it. If that folder is still empty after pressing Build, the build did not run or it
failed: use **Check install** and read `PedLoader\PedLoader.install.log`.

**"Where is `appdata.xml`? I thought that was important."**
It is not a thing in GTA V's format. The pack needs two manifest files, and both are generated inside
`dlc.rpf` on every build, always with matching names. That matching is the part that breaks hand-made packs,
and you never have to think about it.

**"Can I put the whole tool in `scripts\PedLoader`?"**
Yes, except the plugin. `PedLoader.asi` **must** sit in the game root, because ScriptHook V only loads
`.asi` files from there - put it in `scripts\` and the menu simply never appears, with no error at all. The
rest of the tool works fine from `scripts\PedLoader\`; it finds the game by noticing it is inside a game
folder, and copies the `.asi` to the root for you. Logs, config and your peds always stay in
`<game>\PedLoader\`.

**"Why does it still want a `.yft`? I have body parts."**
The `.yft` is the ped's character file - skeleton, physics, which drawable goes where. No loader can
register a ped without it, AddonPeds included; it just never asks because it expects you to have put the
files into `peds.rpf` yourself first. A folder with only `.ydd`/`.ytd` parts cannot become a ped, and a
`.ydr` is a map or prop model, not a ped.

If you see **"This folder only has body-part files"**, you picked the inner folder. Pick the outer one, the
one containing `<ped>.yft`.

## Why a pack at all?

GTA V does not stream loose `.yft`/`.ydd`/`.ytd` files out of a folder - there is no such mechanism. Add-on
peds have to belong to a mounted content pack. That is the part AddonPeds hides from you; PedLoader builds
the same kind of pack, but openly, and validates every file on the way in.

One pack is created, holding every ped you add:

```
<game>\mods\update\x64\dlcpacks\pedloader\dlc.rpf
```

After adding or removing peds, press Build and restart GTA V once.

## The in-game menu

Black panel, white text by default, `made by sensin` under the title. Three tabs, switched with
**Left / Right**:

| Tab | What is in it |
| --- | --- |
| **Peds** | your installed peds. Enter opens the action menu. |
| **Spawned** | everything PedLoader spawned, with distance. Enter opens actions. |
| **Settings** | language, colours, hints, camera, save. |

| Key | Action |
| --- | --- |
| `L` | open the menu (changeable in the ini) |
| Left / Right, numpad 4 / 6 | switch tab |
| Up / Down, numpad 8 / 2 | move the selection (speeds up while held) |
| Enter / numpad 5 | confirm, or open the action menu |
| Ctrl+Enter | play as the selected ped |
| A-Z, 0-9, Space | filter the list |
| Delete | clear the filter |
| Backspace | back one level |
| Esc | close the menu |

Your character cannot move while the menu is open, so typing a filter never walks you into traffic.

**Actions on a ped:** Spawn near me, Spawn with no clothes, Spawn with no clothes as follower, Spawn with no
clothes as guard, Play as, Make follower, Make guard, Dismiss, Spawn at startup (On / Off), Back.

**Actions on a spawned ped:** Look at this ped, Invincible (the row shows `Invincible: On` / `Off`),
Give all weapons, Set voice, Play animation, Delete this ped, Delete all spawned, Back.

Dead peds drop out of the Spawned list on their own and lose their marker, so a body can never be selected
or photographed by accident.

**Camera:** static 3/4 front view by default, framed on the whole body. You can switch it to a very slow
up/down drift, and zoom from 0.6x to 2.0x, in Settings.

## Followers and guards

- **Follower** joins your group: walks with you, gets in your car or bike when there is a free seat, catches
  up when you stop. It follows, it does not mirror you.
- **Guard** is a follower with 2000 HP, full armour and aggressive combat settings.
- **Dismiss** stops the follow behaviour and lets the ped wander off. It does not delete the ped.

Companions get their own relationship group, so an armed companion does not shoot you or the other
companions. They are also told to fight instead of flee, and to attack whoever is shooting at you.

**Honest warning about this feature:** companion protection is not reliable yet. When police are involved
they can still turn on you or run off, and occasionally it happens with no police around either. It is
better than it was, but do not rely on a guard to keep you alive. See **Known issues**.

## No clothes

`Spawn with no clothes` clears props and drops the clothing components to their lowest drawable. It works
on component peds (freemode-based models with separate body parts). A single-mesh custom ped has one fixed
body, so there is nothing to remove and it will look exactly the same.

It comes in three flavours - alone, as follower, as guard - so you can create an undressed companion in one
step.

## Voices

Custom peds are silent by default, because the metadata that tells the game which voice bank to use is
usually left empty by mod authors. PedLoader writes it, and you set it **in game**:

**Spawned tab -> Set voice.** Scrolling the list applies that voice to the selected ped and makes it say a
line, so you can pick by ear instead of by name. The voice stays on the ped until it despawns, and
`Set voice` is the only place it is handled - the manager does not duplicate it.

To make a voice permanent for a ped, put `Voice=<group>` in its `ped.ini` (see **Per-ped settings**) and
rebuild; that writes the voice bank into the generated metadata, so the ped uses it from the moment it
spawns.

## Spawn at startup

One place: **in game**, ped actions -> **Spawn at startup: On / Off**. Press once to add the ped to the
startup list, press again to remove it. The config is written immediately and the label shows the state.

Peds in that list are marked `startup` in the manager's ped list, so you can see at a glance which ones will
appear on their own. The manager does not have its own toggle any more; the game is the single source of
truth, which also stops the two from disagreeing.

## Colours and languages

Both are changeable from inside the game, in **Settings**:

- **Language**: English, Arabic, Russian, Spanish. Enter cycles them.
- **Background**, **Accent**, **Text**: Enter opens a colour editor. Up / Down picks a channel, Left / Right
  changes it by 8 (hold Ctrl for 1), and the whole panel recolours while you adjust it.
- **Reset colours**: back to black background with white text.
- **Save settings**: writes it all to the ini and keeps your other lines and comments.

Arabic works properly: right-to-left, joined letters, correct shaping. GTA's own font has no Arabic glyphs
and its text engine is left-to-right only, so the plugin draws the menu text itself. That renderer is the
Arabic Language-Support-Kit engine, **made by sensin**, and it is used here unmodified.

## Animations

**Play animation** reads `PedLoader\animations.txt`. The shipped file has 515 animations taken from the
game's own data:

- 306 ambient world loops (phone call, smoke, coffee, sit, push-ups, guard stands, ...),
- 145 Online celebration emotes, labelled `Emote M:` / `Emote F:`,
- 64 Online upper-body emotes, labelled `Emote (upper):`.

One per line, `dictionary|clip|label`, and you can add any pair you know:

```
amb@world_human_smoking@male@idle_a|idle_a|Smoke
```

The list is sorted by label, so file order does not matter. A name that does not exist does nothing and is
written to the log. Delete the file and you get the built-in short list back.

## Configuration

`Grand Theft Auto V\PedLoader\PedLoader.ini` is created on the first build:

```ini
[General]
MenuKey=L
MenuKey2=
LogLevel=Info
SpawnDistance=2.0
Language=en
BackgroundColor=000000
AccentColor=FFFFFF
TextColor=FFFFFF
AutoSpawn=
AutoSpawnRole=None
AutoSpawnNaked=false
MaxSpawned=12
```

| Key | Meaning |
| --- | --- |
| `MenuKey` / `MenuKey2` | a letter, a digit, `F1`-`F12`, or names like `INSERT`, `DELETE`, `HOME`, `END`, `PGUP`, `PGDN`, `SPACE`, `ENTER`, `TAB`, `ESC`, `LSHIFT`, `RSHIFT`, `LCTRL`, `RCTRL`, `LALT`, `RALT`, or arrow key names |
| `LogLevel` | `Error`, `Warn`, `Info` or `Debug` |
| `SpawnDistance` | 1.0 to 10.0 metres in front of you |
| `Language` | `en`, `ar`, `ru` or `es` |
| `BackgroundColor` / `AccentColor` / `TextColor` | `RRGGBB` hex. Easier to use the manager buttons or the in-game editor. |
| `AutoSpawn` | comma separated model names spawned once at game start |
| `AutoSpawnRole` | `None`, `Follower` or `Guard` |
| `AutoSpawnNaked` | `true` / `false` |
| `ShowHints` | `true` / `false`. Markers on spawned peds so you can find them. Off by default. |
| `CameraMotion` | `static` or `bob` |
| `CameraDistance` | 0.6 to 2.0 zoom for the preview camera |
| `MaxSpawned` | how many PedLoader peds may exist at once, 1-40, default 12. The ped pool is fixed, so a high number is a crash risk. |

## Per-ped settings (`ped.ini`)

The manager writes this file inside each ped's folder. You can also edit it by hand:

```ini
DisplayName=Black Widow
Model=black_widow
Profile=female
Voice=GENBIKERFEMALE_R2PVG
IsStreamedGfx=false
Meta=auto
```

| Key | Meaning |
| --- | --- |
| `DisplayName` | name shown in the menu, defaults to the folder name |
| `Model` | spawn name, must match the `.yft`, defaults to the `.yft` name |
| `Profile` | `male` or `female`, only used when no usable metadata is found |
| `Kind` | `auto`, `male`, `female` or `animal`; `animal` means the ped must keep its own metadata |
| `Voice` | writes the voice bank into the generated metadata; leave out to keep the author's |
| `IsStreamedGfx` | `true` when the body parts live in a folder named after the model. Detected when you add a ped; the manager's **Layout** dropdown and the build both use it. |
| `Meta` | `auto`, `builtin`, or `file`. `file` turns unreadable metadata into a hard error. |

Supported files inside a ped folder: `.yft` (required), `.ydd`, `.ytd`, `.ymt`, `.yld`.

## Male, female or animal

You do not have to know. The tool detects it and prints the result:

```
  black_widow: female (from its metadata), using supplied metadata
  a_c_boar:    animal (from the file name), using supplied metadata
  mystery_ped: male (default), using built-in profile
```

Detection order, strongest first:

1. The ped's own metadata field `<Pedtype>`: `ANIMAL`, `CIVFEMALE`, `CIVMALE`. The mod author wrote this,
   so it is the most trustworthy source.
2. The model name, which GTA V builds from group and sex: `a_c_*` is an animal, `*_f_*` is female,
   `*_m_*` is male.
3. `Kind=` in `ped.ini`, if you set one (that is what the manager's Gender buttons write for animals).
4. `Profile=` in `ped.ini`, if you set it. It forces the template used for the body.
5. Otherwise male, and the log says it was a default.

Why it matters: humans get a built-in template for walk animation, capsule, voice and personality - the
wrong sex gives you the wrong walk, and on some female peds the feet sink into the ground. Fix it with
`Profile=female` and rebuild. Animals get their own metadata used verbatim, because a human template would
produce a human capsule and human voice on a boar. If an animal ped has no readable metadata, the installer
**refuses** it with a clear error instead of building a pack that crashes your game.

## Command line

`PedLoader.Install.exe` does the same job as the manager, for scripts and batch use.

```
--game <path>      GTA V folder
--peds <path>      ped folder (default <game>\PedLoader\peds)
--target <mode>    auto | mods | base (auto prefers the mods folder)
--profile <sex>    force male/female defaults for peds without metadata
--no-register      build and copy the pack, do not touch dlclist.xml
--backup-rpf       copy update.rpf before editing it (needs ~2 GB free)
--dry-run          validate and build, but write nothing
--inspect          dump the installed pack contents into PedLoader\inspect
--status           check the install and list what is missing (changes nothing)
--add <path>       add a ped from a folder or a .yft, then stop
--name <text>      display name for --add
--yes, -y          required when the base game update.rpf would be patched
--verbose, -v      verbose log
--help, -h         this list
```

The first thing to try when something is wrong:

```
PedLoader.Install.exe --status
```

It changes nothing and prints what is present, what is missing and why.

## Where everything lives

| Path | What it is |
| --- | --- |
| `PedLoader\PedLoader.install.log` | full installer transcript |
| `PedLoader\PedLoader.log` | runtime log: loaded peds, model requests, spawns, errors |
| `PedLoader\peds.index` | the ped list the plugin reads |
| `PedLoader\peds\` | your peds |
| `PedLoader\backup\` | copy of `dlclist.xml` from before it was edited |
| `PedLoader\inspect\` | pack contents extracted by `--inspect` |

When a spawn fails, the menu shows the reason and the log records whether the model was valid, whether it
was in the game's image, whether it loaded or timed out, and the exact hash.

## When a ped fails: it should not crash the game

GTA V has no exception handling for a bad ped, so the plugin refuses risky cases instead of asking the game
to deal with them. Every refusal is shown in the menu and written to `PedLoader\PedLoader.log` with a code
you can search for:

| Code | Meaning | What to do |
| --- | --- | --- |
| `PL-101` | the game has no such model registered | rebuild, check `dlclist.xml`, restart the game |
| `PL-102` | the model never finished streaming (20 s) | verify the pack, close other RPF tools, add GameConfig / limit adjusters |
| `PL-103` | `CREATE_PED` gave back no usable ped | check the ped's files and metadata; a broken `.ymt` is the usual cause |
| `PL-104` | the spawn limit (`MaxSpawned`) was reached | delete a spawned ped, or raise the limit carefully |

What the guard does:

- The model is checked **before** spawning. An unknown model is refused immediately with `PL-101` instead
  of leaving the game to spawn something it does not have.
- A ped whose entity does not come back valid is deleted again rather than left in the world as an orphan,
  because orphan entities are what turn into crash-on-save or a frozen ped pool.
- A model that failed once is remembered for the rest of the session and shows `Blocked, failed before` in
  the ped list. Retrying a broken model is the most common way to make a bad ped crash the game.
- The number of PedLoader peds alive at once is capped (`MaxSpawned`, default 12). Filling the fixed ped
  pool kills the game with no message, so the cap refuses instead.
- Each failure logs the concrete next step, not just an error number.

This is a guard rail, not a fix for a broken pack: if a ped's own files are corrupt, the ped will not spawn.
The difference is that you get a line in the log instead of a dead game.

## Troubleshooting

**"Model not found", or a 20 second timeout.**
The pack is installed but not registered, or the game was not restarted. Run
`PedLoader.Install.exe --status`. If you use a `mods` folder, the entry has to be in
`mods\update\update.rpf`, not the base game.

**"update.rpf is not encrypted".**
That is fine, not an error. It means the archive is open and no key is needed.

**"Could not read the RPF keys".**
You are probably on GTA V Enhanced or another unsupported build. Use `--no-register` to still build the
pack and add the entry yourself.

**The game crashes when I die while playing as an add-on ped.**
A GTA engine limitation for ped models that are not player models. Use a respawn fix, or spawn the ped as
an NPC instead of playing as it. PedLoader does not patch the game's death handling.

**Too many peds, or invalid model at startup.**
GTA V has a budget for ped model definitions. With big collections you may need a `gameconfig.xml` with
higher `MaxPedModelInfos` / `MaxExtraPedModelInfos`. The installer logs how many peds it wrote.

**"ignored unusable metadata (x.ymt: ...)".**
The ped's `.ymt` could not be read, so the built-in male/female template was used. The ped still works but
gets default walk and voice. Both forms are supported (plain XML and extracted `RSC7` resources); if you see
this on a current build, send that `.ymt` - it is a variant that is not handled yet.

**A ped spawns invisible or untextured.**
Missing `.ydd`/`.ytd`, mismatched file names, or metadata pointing at assets you did not download. Check the
warnings in `PedLoader.install.log`.

**The ped walks like the wrong sex, or the feet sink into the ground.**
Wrong guess. Add `Profile=female` (or `male`) to that ped's `ped.ini`, rebuild, restart the game.

**"This is an animal ped, but its .ymt metadata is missing".**
Copy the `.ymt` that came with the animal mod into that ped folder. There is no generic animal template.

**I renamed the files.**
Do not, unless you also change the model name inside them. The `.yft` name is the spawn name, and other
assets may still reference the old one.

**I updated the mod but nothing changed.**
GTA V loads the plugin once at startup. The header in the menu shows the version (`v1.0.7`) and the log
records it on the first line. If it does not match, an old `PedLoader.asi` is still being loaded. Close the
game, replace the file in the game root, start again. `Ctrl+R` script reloading does not reload an ASI
unless ScriptHook V developer mode is on (an empty `ScriptHookV.dev` file in the game folder).

## Known issues

- **Companion protection is not reliable.** Guards and followers are supposed to fight for you, and they
  now do most of the time - but when police arrive they can still turn hostile or run away, and sometimes it
  happens without police at all. Treat companions as extra flavour, not as a bodyguard.
- **No 3D preview in the manager.** Showing a real rendered ped means loading its drawables, textures and
  the game's shader set - that is an entire renderer, not a small feature. The manager shows the detected
  model, type and metadata instead; in game, **Look at this ped** gives you the scripted camera view.
- **No runtime model injection.** The trick of pushing new models into the streaming system at runtime is
  build-specific, needs hooks into the game, and is the usual cause of crashes in other ped loaders.
- **No clothing or prop browser** for freemode peds. That is a different metadata system. `Spawn with no
  clothes` only strips to the lowest drawable.
- **No EUP / freemode clothing pack conversion.** A standalone ped needs its own `.yft`.
- **No camera preset picker.** GTA's camera metadata is engine-side data that no scripted camera can load by
  name, so the preview camera is built from position and zoom instead.
- **No GTA V Enhanced support.**
- Some menu text overlaps on very small in-game font settings; the layout assumes the default scale.

## Building from source

Requirements:

- Visual Studio 2022 or newer with the C++ x64 toolset.
- .NET SDK 8 or newer.
- ScriptHook V SDK extracted to `Scripthook v sdk` (not included - it may not be redistributed, download it
  from [dev-c.com](http://www.dev-c.com/gtav/scripthookv/)).

Then run `.\build.ps1`, which produces `dist\PedLoader\`:

- `src\PedLoader.Asi` -> `PedLoader.asi`
- `src\PedLoader.Installer` -> `PedLoader.Install.exe` plus CodeWalker and SharpDX assemblies
- `src\PedLoader.Manager` -> `PedLoader.Manager.exe`

Manual build, if script execution is disabled on your machine:

```powershell
dotnet build .\src\PedLoader.Installer\PedLoader.Installer.csproj -c Release
dotnet build .\src\PedLoader.Manager\PedLoader.Manager.csproj -c Release

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
& $msbuild .\src\PedLoader.Asi\PedLoader.Asi.vcxproj /p:Configuration=Release /p:Platform=x64 /v:minimal
```

RPF creation, RPF editing and metadata parsing come from
- [CodeWalker.Core](https://github.com/dexyfex/CodeWalker) by dexyfex. The Arabic text renderer is the
Language-Support-Kit engine by **sensin**, kept unmodified. See `THIRD-PARTY-NOTICES.md`.

## Why this exists

I did not set out to write a ped loader. I was working on an app that generates peds - days of work, a lot
of tokens, a lot of searching by me and by AI - and the thing that kept blocking me was the middle man: the
tool that puts a generated ped into the game so it can actually be spawned.

AddonPeds is that middle man, and it stopped being maintained in 2023. To be fair, having a back end that
builds the ped is not the problem - mine has one too, something has to put the files into a pack. The
problem is that its editor program is from 2023 and nothing about it ever got better. No log files, so an
error either does nothing or takes the whole game down with it. No real customisation. A handful of
languages. And the menus that lean on that editor still want a pile of DLLs before they will start, which
is a lot of surface for other mods to trip over.

So I looked for alternatives, and there are two. One is a menu that uses the old AddonPeds editor as its
backend, so it keeps every one of those problems and adds a few of its own. The other is PedSelector. A few
months ago I talked myself into trying it: two or three versions, two or three tutorials, one of them
nearly up to date, and it still threw errors at me every time. I am not saying that because it was made
with AI - the last few versions were genuinely rough. It was not a wall of complaints either, but there
were plenty, and they were the same ones over and over: crashes, guides that did not match what was on the
screen, files that can break other mods, and a UI plus install steps that changed almost every couple of
versions. There was never a stable enough version to actually learn.

This one tries to go the other way: one obvious button, a short install, a page like this that matches the
version you downloaded, and the source in the open so you can check what it does instead of taking my word
for it.

either way, this started as a personal fix. It is still personal, but it is here, and you can download it,
fork it, and add whatever you want - I have plenty more ideas and I will keep adding them. You have the same
freedom I had: use it, change it, or write your own with AI or without.

One thing while you are testing the features: spawning a ped, making it follow you, keeping it around after
a restart - none of that is new, and it is not GTA 6 either. What is here is a loader that respawns your peds
for you if you turn that on. GTA 6 is nearly here; enjoy the last stretch of GTA V modding.

And if you think writing code with AI is cheating: the creator of Linux treats AI as just another tool -
useful, overhyped, not going away. This project is AI-assisted and says so openly. The code still has to be
read, tested in game, and fixed when it misbehaves, which is most of the work.

## Feedback, support, legal

- Bugs, crashes, weird behaviour, feature ideas: tell me. Log files first - `PedLoader\PedLoader.log` and
  `PedLoader\PedLoader.install.log` turn "it does not work" into something I can actually fix.
- I might take a while to answer. This is a hobby project, not a support desk.
- Donations and support are welcome if you feel like it; anything of that sort will be posted on the mod
  page rather than dropped into the source code.
- Grand Theft Auto V and all of its assets belong to Rockstar Games and Take-Two. This project ships no
  game assets, no game code and no ScriptHook V binaries, and it is not affiliated with or endorsed by
  Rockstar or Take-Two. Use it on your own legally owned copy of the game.
- If something in here looks like a legal problem, a licensing mistake, or simply the wrong way to do it,
  say so and it will be dealt with.

## License

PedLoader is free software under the **GNU General Public License v3.0** - see `LICENSE`. You can use it,
change it, and share it, including commercially, as long as the source stays available under the same
license.

Third-party components and their own licenses are listed in `THIRD-PARTY-NOTICES.md`. CodeWalker (MIT) and
the Language-Support-Kit are compatible with the GPLv3. The ScriptHook V SDK is not part of this repository
and must not be redistributed.
