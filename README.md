# You or Humanity

A first-person zombie survival shooter built in **Unity 6** for CITA312.

**Author:** Robert Holloway  
**Term:** Fall 2026  
**Course:** CITA312 Final Project

- Playable build: _add your WebGL / Itch.io / executable link here_
- E-Portfolio: _add your E-Portfolio link here_

---

## Game Overview

You are alone in a walled arena at night. The dead rise in waves, and every wave is bigger, faster and tougher than the last. Find ammo and health, unlock stronger weapons as the waves go on, and survive. Clear **wave 6** to reach the win screen. If your health reaches zero, the game is over and you can restart.

### How the game flows

Main menu (title, name, term, credits) → intro screen ("See if you survive the night") → gameplay, waves 1 to 6 → Game Over or Victory screen → restart or quit.

### Controls

| Key | Action |
|---|---|
| W A S D | Move |
| Shift | Sprint |
| Space | Jump |
| Mouse | Look |
| Left click | Fire |
| Right click | Aim / zoom |
| R | Reload |
| F | Flashlight |
| 1 / 2 / 3 or mouse wheel | Switch weapon |
| Esc | Pause |

### Main features

- **Three weapons** (pistol, rifle, shotgun) that unlock on waves 1, 3 and 5. Weapons are hitscan, with recoil, spread, headshots for extra damage, hit markers, bullet streaks and a muzzle flash.
- **Three zombie types** (walker, runner, tank). Zombies use a state machine (idle, chase, attack, dead) on a NavMesh, and every wave raises their health and speed.
- **Wave spawner** with a limit on how many zombies are alive at once, and spawn points that are never next to the player.
- **Adaptive drops:** the chance of health and ammo drops goes up when the player needs them, and an empty gun always gets ammo. Clearing a wave also drops a supply crate.
- **Player survival:** 150 health, healing when a wave is cleared, and slow regeneration after a few seconds without being hit.
- **Atmosphere:** dark night fog that gets thicker every wave, rain, lightning with thunder, and a flashlight with a battery that dims and flickers.
- **HUD and UI:** a Black Ops-style HUD (points, wave, ammo, health, weapon slots), main menu, intro, credits, pause, Game Over and Victory screens.
- **Polish:** camera shake when hit, a death camera, hit flashes on zombies, and pooled effects.

---

## Project Structure

All gameplay scripts are commented in plain English so each part can be explained.

| Area | Scripts |
|---|---|
| Player | `FirstPersonController`, `CameraShake`, `DeathCamera`, `Flashlight`, `PlayerRegen` |
| Weapons | `Weapon`, `WeaponData` (a ScriptableObject for each gun), `WeaponSwitcher`, `WeaponZoom`, `GunVisuals` |
| Zombies | `ZombieAI`, `HitZone`, `HitFlash`, `WaveSpawner` |
| Health and items | `Health`, `Pickup`, `PickupDropper` |
| Game flow | `GameManager`, `MainMenu` |
| UI | `HUD`, `ZombiesHUD` |
| Atmosphere | `AtmosphereController`, `RainController`, `ZombieAudio` |
| Performance | `ObjectPooling` (`GameObjectPool`, `EffectPool`), `PooledEffect` |
| Editor tools (in `Assets/Editor`) | `ZombieFpsSceneBuilder`, `ZombieModelSetup`, `WeaponModelSetup`, `GunModelBuilder` |

### Design choices

- **Object pooling** reuses zombies and effects instead of creating and destroying them, which avoids stutter.
- **Event-driven scripts:** `Health`, `Weapon` and `WaveSpawner` raise events, and the HUD, sound and drops listen to them, so scripts stay independent.
- **Data-driven weapons:** a new gun is a new `WeaponData` file, not new code.
- **Throttled AI:** zombies recalculate their path four times a second instead of every frame.
  
## Credits

- **Game and design:** Robert Holloway
- **Code:** Robert Holloway, Claude, Perplexity
- **Sound effects:** [Pixabay](https://pixabay.com/sound-effects/search/zombie/)

