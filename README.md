# Cluedo Tempo Mod

Speeds up Clue/Cluedo (Steam, Windows) in offline matches and can let the game's AI play
your turns. A [BepInEx](https://builds.bepinex.dev/projects/bepinex_be) 6 plugin.

Not affiliated with Marmalade Game Studio or Hasbro. The game's terms of use may forbid
mods like this one: use it at your own risk, up to losing access to your account.

## Download and install

**[Download from the releases page](https://github.com/exUs541/Clue-Cluedo-Automation/releases)**:
the file `ClueTempoMod-<version>.zip` of the newest release.

1. Extract the whole zip.
2. Close the game.
3. Double-click `Install.cmd` and confirm with `y`. It finds the game, downloads BepInEx
   6.0.0-be.793 from its official build server, checks the download and copies the mod.
   Windows may warn about files from the internet: **More info**, then **Run anyway**.
4. Start the game through Steam. The first start takes a few minutes and needs internet,
   because BepInEx prepares its files. Its console window opens next to the game.

Manual install instead: extract
[BepInEx 6.0.0-be.793, Unity IL2CPP, Windows x64](https://builds.bepinex.dev/projects/bepinex_be)
into the game folder and copy `files\ClueTempoMod.dll` from the zip to
`BepInEx\plugins\ClueTempoMod\`.

Requirements: Clue/Cluedo on Steam (app 2506480) and 64-bit Windows. Tested with Steam
build 25483798 (Unity 6000.3.17). A game update can break the mod.

## Controls

- **F8** cycles the speed: 1x -> 3x -> 8x -> 1x. The game always starts at 1x.
- **F9** switches AI takeover on or off. Needs a running match with exactly one human
  player. When the match is over, the seat returns to you automatically.
- While the AI plays your seat it uses the game's hard strategy. It never reads the
  hidden solution.
- **F10** switches the AI mode. The game always starts in win mode.
  - **Win:** accuses at the end of a turn as soon as all three solution cards are deduced.
  - **Tasks:** moves and suggests towards open case file tasks, and after solving the case
    plays on for a few turns (`ExtraTurns`, default 5) before it accuses.
- Task mode handles these task types: suggest your own cards, all cards of a kind, the
  same card, or different suspects in one room; enter a number of rooms; and make
  suggestions as a suspect.
- While your suspect still has to win a match, task mode plays that match to win: it does
  not steer, never guesses and accuses as soon as the case is solved. A win is not
  guaranteed. Other winning tasks are not steered.
- **F7** starts and stops full auto, also in the menus. It sets task mode and the highest
  speed, picks location and suspect from the open tasks (suspects first for "play as", then
  "make suggestions as", then "win as"; it stays with a suspect until that task is done),
  uses Clue Cards (or Ultimate Detective if a task is about key questions), plays the match,
  closes the result screens and starts the next one. It resumes a saved match instead of discarding it, dismisses
  store offers without buying, collects granted rewards, and stops on a screen it does
  not know. Set `StartWithGame` in the config to start it with the game.
- The overlay in the top left corner shows speed, AI, mode and full auto.
- Speed and AI are locked in network rooms and online matches.
- Levels and keys: `BepInEx\config\local.cluedo.tempo.cfg` in the game folder.

## Crash fix

BepInEx hooks an unrelated game function on this Unity version
([Il2CppInterop #291](https://github.com/BepInEx/Il2CppInterop/pull/291)), which crashed
the game when a token moved. The mod restores that function at startup. The log
(`BepInEx\LogOutput.log`) then contains `Removed the faulty hook (crash fix)`.
Without this mod, BepInEx stays affected: disable BepInEx if you remove the mod.

## Uninstall

Close the game and double-click `Uninstall.cmd` from the zip. It removes the mod and, if no
other mods are installed, switches BepInEx off.

By hand, in the game folder (default
`C:\Program Files (x86)\Steam\steamapps\common\ClueCluedo`):

- Disable BepInEx and the mod: set `enabled = false` in `doorstop_config.ini`.
- Remove everything: delete `BepInEx`, `dotnet`, `winhttp.dll`, `doorstop_config.ini`,
  `.doorstop_version` and `changelog.txt`.

## Save data

The AI and full auto change your real progress. Back up your save data before the first use:
`%USERPROFILE%\AppData\LocalLow\Marmalade Game Studio\Cluedo`

## Build from source

Requires the .NET SDK and BepInEx in the game folder, with the game started once so that
BepInEx has generated its files. The project expects the default Steam location; set the
`GameDir` property otherwise.

```powershell
dotnet build -c Release
```

Close the game, copy `bin\Release\net6.0\ClueTempoMod.dll` to
`BepInEx\plugins\ClueTempoMod\` and start the game again.

To create the download package in `dist\`:

```powershell
.\build-release.ps1
```

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md), Copyright exUs541.

- You may use, change and share the mod for any noncommercial purpose.
- Whoever gets a copy from you must also get the license terms and the notice naming
  exUs541 with the link to this repository.
- Making money with it needs an agreement with exUs541 first: open an issue in this
  repository.
