# Cluedo Tempo Mod

Speeds up Clue/Cluedo (Steam, Windows) in offline matches and can let the game's AI play
your turns. A [BepInEx](https://builds.bepinex.dev/projects/bepinex_be) 6 plugin, tested
with BepInEx 6.0.0-be.793 (Unity IL2CPP, x64) and Unity 6000.3.17.

Not affiliated with the makers of the game. Mods may be against the game's terms of use;
use at your own risk.

## Controls

- **F8** cycles the speed: 1x -> 3x -> 8x -> 1x. The game always starts at 1x.
- **F9** switches AI takeover on or off. Needs a running match with exactly one human
  player. When the match is over, the seat returns to you automatically.
- While the AI plays your seat it uses the game's hard strategy, and it accuses at the
  end of a turn as soon as it has deduced all three solution cards. It never reads the
  hidden solution.
- The overlay in the top left corner shows both states.
- Both are locked in network rooms and online matches.
- Levels and keys: `BepInEx\config\local.cluedo.tempo.cfg` in the game folder.

## Crash fix

BepInEx hooks an unrelated game function on this Unity version
([Il2CppInterop #291](https://github.com/BepInEx/Il2CppInterop/pull/291)), which crashed
the game when a token moved. The mod restores that function at startup. The log
(`BepInEx\LogOutput.log`) then contains `Removed the faulty hook (crash fix)`.
Without this mod, BepInEx stays affected: disable BepInEx if you remove the mod.

## Build and install

Requires the .NET SDK and BepInEx in the game folder, with the game started once so that
BepInEx has generated its files. The project expects the default Steam location; set the
`GameDir` property otherwise.

```powershell
dotnet build -c Release
```

Close the game, copy `bin\Release\net6.0\ClueTempoMod.dll` to
`BepInEx\plugins\ClueTempoMod\` and start the game again.

## Disable or remove

Game folder: `C:\Program Files (x86)\Steam\steamapps\common\ClueCluedo`

- Disable BepInEx and the mod: set `enabled = false` in `doorstop_config.ini`.
- Remove everything: delete `BepInEx`, `dotnet`, `winhttp.dll`, `doorstop_config.ini`,
  `.doorstop_version` and `changelog.txt`.

## Save data

Back up your save data before the first use:
`%USERPROFILE%\AppData\LocalLow\Marmalade Game Studio\Cluedo`
