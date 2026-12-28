# GawdAwful's KO

A Vintage Story 1.22.8 mod for single-player and multiplayer. Lethal damage knocks your character unconscious. Another player can revive you before the countdown ends. At zero, the game processes a normal death and automatically respawns you if you have lives remaining.

## Install

Download `gako-1.0.0.zip` from [GitHub Releases](https://github.com/Homie-Hills/KO/releases) and leave it zipped in the Mods folder. On a multiplayer server, install it on the server and on each client.

Handcuffs is optional. To enable binding while unconscious, install the KO-compatible `gahandcuffs-0.1.6.zip` included with the release. Use the same version on the server and each client.

## Play

- **Revive** with a bandage or poultice. Stand within 3.5 blocks with a clear view, aim at the downed player and right-click. This uses one healing item and restores health according to the item.
- **Bind** with Handcuffs installed. Right-click the downed player with a loose rope before applying medicine. They wake up with their hands still tied. Normal Handcuffs release and escape controls apply after they wake.
- **Give up** using the button on the unconscious screen when enabled. This ends the countdown immediately. Expiry and giving up both use the world's usual death penalties, spawn point and life limit.

## Server configuration

Start the game once to create `ModConfig/gako.json` in the server's data directory. For single-player, use the local game data directory. Edit it and restart the game or server.

```json
{
  "RespawnSeconds": 60,
  "AllowGiveUp": true,
  "AllowRevive": true
}
```

`RespawnSeconds` accepts 1 to 3,600 real-time seconds. The timer keeps running while disconnected. Any time left is shown when you return. A player whose timer expired while offline goes through death and respawn after reconnecting.

## Build and test

From PowerShell 7.4 or later with Vintage Story 1.22.8 and the game's .NET runtime installed, run `./BuildKO.ps1`. Supply `-Game` if your installation is outside the default Windows location. The ZIP is written to `dist`.

The scenarios in `scenarios` run in VS Lab. From the VS Lab workspace, use the scenarios by path and supply the built ZIPs. Apply the included harness patch to a clean checkout of [VS Lab](https://github.com/GawdAwful-bit/VS-Lab) at `5900544`. The patch adds the damage fixture, GUI element clicks and config staging.

```powershell
$ko = 'E:/KO'
git apply "$ko/scenarios/vs-lab.patch"
$mods = @("$ko/dist/gako-1.0.0.zip", "$ko/dist/gahandcuffs-0.1.6.zip")
./Pair.ps1 test "$ko/scenarios/ko.json" -Mod $mods -RequireMod gako,gahandcuffs
./Pair.ps1 test "$ko/scenarios/ko-timeout.json" -Profile ko-timeout -Mod $mods[0] -RequireMod gako -ModConfig "$ko/scenarios/ko-disabled/gako.json"
./Lab.ps1 test all -Profile ko-regression -Mod $mods[0] -RequireMod gako
./Lab.ps1 test "$ko/scenarios/ko-solo.json" -Profile ko-solo -Mod $mods[0] -RequireMod gako
```

The paired run uses one real client and a server-side simulated partner. The server damage fixture calls the game's damage API. Medical and rope interactions from the real client go through its game input. The reverse rope interaction is simulated at the server.
