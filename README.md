# GroessereRucksaecke (bigger backpacks)

**Every backpack holds more.** All compartments grow by a factor you choose (default 1.5 = 50 % more cells), and backpacks with several compartments are still displayed cleanly.

## Features

| Feature | What it does |
|---|---|
| **Bigger compartments** | Works on all backpacks, with one factor for everything |
| **Keep the width** | Optional: compartments only grow downwards, so wide backpacks do not run off the screen |
| **Exceptions** | Single backpacks can be left untouched |
| **No overlapping** | Compartments of e.g. Mystery Ranch SATL or Dragon Egg MKII are moved apart in the window |

## Settings

**Server:** `rucksaecke.json` in `SPT_Runtime/user/mods/GroessereRucksaecke/`. Changes take effect on the next server start.

| Key | Default | Meaning |
|---|---|---|
| `faktor` | `1.5` | How much bigger every compartment gets (1.5 = +50 % cells) |
| `breiteBehalten` | `false` | `true` = compartments keep their original **width** and only grow **downwards**. Use this if wide backpacks push items off the right edge of the inventory screen |
| `ausnahmen` | `[]` | Backpack template IDs that stay untouched |

**Client:** F12 menu, section **Backpacks**, **Fix overlapping compartments** (on by default). Takes effect the next time you open a backpack.

> **Before switching `breiteBehalten` on:** move everything out of the extra columns on the right of your enlarged backpacks (stash included). Items that sit beyond the original width would end up outside the narrower compartment.

---

## How this mod was made (AI disclosure)

This mod was **programmed by Claude**, an AI assistant made by Anthropic.
**Kaan was the tester**: Kaan has no programming background, played with the mod
on SPT 5.0.0, reported what went wrong, and Claude fixed it. No human programmer
has reviewed the code. It is open source so anyone can check it — if you find a
bug, please open an [issue](https://github.com/Kaanori/spt-groessererucksaecke/issues).

## Requirements

- SPT 5.0.0 (EFT 1.3.5.1). This version does not run on SPT 4.1 - see the older releases for that. This mod has a client part and a server part; the ZIP contains both.

## Installation

1. Download `GroessereRucksaecke-2.0.0.zip` from the [Releases](https://github.com/Kaanori/spt-groessererucksaecke/releases) page.
2. Extract it **into your SPT game folder** (the folder that contains `EscapeFromTarkov.exe`).
   The ZIP already has the right layout; the mod ends up in `BepInEx/plugins/` (client part) and `SPT_Runtime/user/mods/GroessereRucksaecke/` (server part).
   On Windows, make sure "Extract All" does not add an extra subfolder.
3. Restart the SPT server and the game.

## Uninstall

Delete the mod's files from `BepInEx/plugins/` (client part) and `SPT_Runtime/user/mods/GroessereRucksaecke/` (server part) (settings: `BepInEx/config/` for client mods) and restart the SPT server and the game.

---

## How the overlap fix works

- **The problem:** backpacks with several compartments ship their window layout as a fixed template. Each compartment takes its size from the game data, but its *position* stays where the template put it. Enlarged upper compartments would grow into the lower ones.
- **The fix:** on first display the client part remembers the original layout and moves each compartment right/down by exactly as much as the compartments to its left or above have grown. Gaps are kept and the frame grows along.
- **Only where needed:** backpacks at vanilla size and single-compartment backpacks are untouched. It calculates once when you open a backpack, nothing runs per frame.
- **Needs the server part:** without enlarged compartments there is nothing to fix.

## Upgrading from the stand-alone RucksackAnordnung plugin

Delete `BepInEx/plugins/RucksackAnordnung.dll`. If it is still there, this client part detects it, stays off and logs a hint, so nothing is patched twice.

## Building from source

Needs the .NET 10 SDK and an SPT 5.0.0 installation (the server DLLs are referenced from there; the client references come from NuGet).

```bash
./build.sh             # Linux: build only
./build.sh --install   # build and copy into the game folder
```
```powershell
.\build.ps1            # Windows
.\build.ps1 -Install
```

The game folder is set in `Directory.Build.props` (Windows default `C:/SPT`)
or via the environment variable `SPT_DIR`.

## Support

Bugs and questions: [GitHub issues](https://github.com/Kaanori/spt-groessererucksaecke/issues).

## License

MIT — see [LICENSE](https://github.com/Kaanori/spt-groessererucksaecke/blob/main/LICENSE).
