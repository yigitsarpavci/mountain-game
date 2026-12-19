# Mountain Game — Open-World Alpine Sports Game

[![Unity](https://img.shields.io/badge/Engine-Unity%206%20(URP)-000000?logo=unity&logoColor=white)](#build--run)
[![EditMode Tests](https://img.shields.io/badge/Tests-900%2B%20EditMode-brightgreen)](#tests--builds)

An open-world alpine sports game built in **Unity 6 (URP)** with **C#** and custom **HLSL** shaders. Ski or snowboard across one large map with four mountains and two villages (58 pistes and link trails served by 30 lifts of five types), drop into off-piste heli-ski bowls, and unwind in a village with a lodge lounge and mini-games. The map is built by code from data; most models come from C# and Blender scripts, joined by a few CC0 models, character base bodies and surface textures; sounds are CC0 recordings. A desktop game, alone or with friends online: it runs on macOS, and the same project builds for other desktop systems.

## Play

**On a Mac (Apple Silicon, macOS 12 or later)**

1. Download `MountainGame-macOS.zip` from the [latest release](https://github.com/yigitsarpavci/mountain-game/releases/latest) and unzip it.
2. Move `MountainGame.app` to Applications.
3. The app is not notarized, so the first time macOS blocks it: open it once, then go to **System Settings → Privacy & Security** and choose **Open Anyway**.

**On other computers:** build it from source as described under [Build & Run](#build--run).

---

## Screenshots

| Skiing on Piste | Base Village & NPCs |
|---|---|
| ![Skiing on piste](Screenshots/Zirve-run.png) | ![Base village](Screenshots/Zirve-village.png) |

| Interactive Map & East Heli-Ski Mountain | Speed Riding Wing |
|---|---|
| ![Interactive map](Screenshots/Zirve-map.png) | ![Speed riding wing](Screenshots/Zirve-wing.png) |

| Lodge Lounge / Mini-Games | Horseback Riding |
|---|---|
| ![Lodge lounge](Screenshots/Zirve-play-room.png) | ![Horseback riding](Screenshots/Zirve-horse.png) |

| Heli-Skiing | Village at Night |
|---|---|
| ![Helicopter to the heli-ski mountain](Screenshots/Zirve-heli.png) | ![Village at night](Screenshots/Zirve-village-night.png) |

---

## The Map

One map, four mountains joined by saddles and valleys, ringed by high ranges whose shade reaches across at dawn and dusk:

- **Zirve:** the middle of it all, skiable in every direction, with the Snow Park and the modern resort village **Zirve Köyü** at its foot.
- **Akdoruk:** far bigger, to the west, with about 600 m of descent.
- **Karadoruk:** the tallest and steepest (about 2730 m), with two black runs off its rock horn.
- **Gündoğdu:** a long ridge to the south-east with broad runs, three snow parks and the old stone village **Taşköy** below it. A long gondola links the two villages' sides.
- **Heli-ski mountain:** off-piste powder, chutes and an open bowl to the east.

---

## Features

**Locomotion & Alpine Sports**
- Walking, running, steep-slope pole climbing, and V-angled **herringbone** climbing on skis.
- Skiing and snowboarding: true ground contact, leg suspension, fixed-bone-length hinged knees, upper-body lean and weight shifting, carving, braking, light sideslipping, and jumping.
- Air spins, flips, and grabs with trick scoring (stationary hops do not award points).
- Park rail grinding with aligned entry and natural exit physics.
- Sledding, horseback riding (slope-aware walk, trot, canter, gallop), speed-riding wing (dive/glide/stall aerodynamics), and heli-skiing on eastern off-piste powder.
- **Piste furniture**: fan snow guns and lances down the lower half of every run (some blowing new snow), parked piste groomers, padded lift towers, slow-zone banners and off-piste avalanche warnings.
- **Powder off the runs**: away from the groomed pistes, the village and the lift stations the snow lies knee-deep and untouched: slower, softer to turn in, with billowing spray and its own sound.
- **Wingsuit** flying (`I`): dive off a summit exit or out of a jump, bank through turns at about 140 km/h on a near 3:1 glide, flare, then open the canopy (`Space`) to land; touching down fast in the suit is a fall. Hold `Shift` for the rocket wing: a few seconds of push from a back-mounted motor, refilled on the ground. Other online players see the suit too.
- **Race courses** with timing gates: slalom, giant slalom and super-G set on real runs, red and blue poles that bend when hit, missed-gate penalties and a best time kept for each course.
- ATV, car, and snowmobile with snow-traction acceleration, braking, and obstacle collision handling.
- Carrying skis/snowboards in hand or strapped to the back; crash animations with detaching gear and fall-height checks across all modes.

**Lifts**
- Five lift types: enclosed gondola, chairlift, T-bar, platter/button lift, and rope tow.
- Carriers decelerate through stations and turn around; players wait for the next carrier.
- Chairlifts include safety bars, footrests, and ski racks; gondolas feature sliding doors.
- First-person or external ride cameras, free look, fast-forward, or instant teleport; fenced low-clearance sections under suspended lifts.

**World & Atmosphere**
- Four times of day (sunrise, day, sunset, night) and five weather presets (clear, cloudy, snowfall, blizzard, fog) that dynamically affect wind and snow friction.
- Night-lit pistes, sun lens flare, custom HLSL snow/sky/lamp/sign shaders.
- Persistent ski, foot, tire, and hoof tracks; snow spray particles; bendable piste flags; trail gates, junction signs, and a click-to-teleport map (the top or foot of any run or lift, summits, race starts, wingsuit exits, the helipad and the heli-ski drop).
- Autonomous NPCs: skiers of every skill level (from snowploughing beginners to carving experts) who ski in company and rest at the edge of a run, villagers who queue, eat, drink, sit and wave, and lift riders, all with obstacle avoidance.
- Recorded sounds that carry as far as the real thing; your place, score, time of day and weather are saved.

**Base Village**
- Café, kiosk, bar, and ski shop with a wardrobe (outfit colorways, ski and snowboard designs; male and female character models); sit on benches, café tables, or by the fire.
- Ice rink, clock tower, and humorous storefront signage.
- Enterable lodge lounge with mini-games (4 slot machines, single-zero roulette, blackjack, 3-opponent Texas Hold'em, chip cashier, and table drink service). *In-game currency only—earned via tricks (1/10 of score), with no real-money transactions or cash-out.*

**Playing with Friends**
- One player hosts from their own computer and shares a short invite code (Unity Relay, so no port forwarding).
- Friends appear with name tags on the same mountain: their ski tracks, sounds, wingsuit flights, casino seats and the shared helicopter.
- Map pings and racing together on the timed courses.

---

## Build & Run

1. Open the project in Unity Hub using **Unity 6000.6.11f1**.
2. Run **Mountain → Build Zirve** from the menu to generate `Assets/Game/Zirve.unity`.
3. Open `Assets/Game/Zirve.unity` and press **Play**.
4. Press **H** for controls and **M** for the interactive map.

> Scenes and `Assets/Game/Generated` are excluded from git and regenerated deterministically from code.

---

## Controls

### Keyboard & Mouse

| Key | Action |
|---|---|
| `W A S D` / Arrow keys | Movement and steering |
| `Shift` | Sprint; gallop; speed up lift and helicopter |
| `Space` | Jump; dismount rail; stand up |
| **On Skis:** `W` / `S` | Push at low speed, tuck / brake at speed |
| **On Skis:** `A`, `D` | Carve turns; rotate ski/board on rails |
| **In Air:** `A`, `D` · `Shift+W/S` · `Q` | Spin · Flip · Grab |
| `E` / `B` | Equip / unequip skis or snowboard |
| `N` | Carry gear in hand or on back |
| `V` / `X` / `Y` | ATV / Car / Snowmobile |
| `L` / `P` | Sled / Horse |
| `O` | Speed-riding wing (while on skis; `Space` to launch, `A/D` turn, `W` dive, `S` brake/glide) |
| `F5` | Camera: behind / first person |
| `F` / `Z` | Board/interact/sit/helicopter · Instant lift teleport or skip flight |
| `1` – `9` / `R` | Teleport to stations 1–9 / Return to last station (resets score) |
| `M` / `H` / `Esc` | Map / Controls overlay / Close window |
| Mouse drag / Wheel / `C` | Rotate camera / Zoom / Center camera |
| `T` / `G` / `K` | Cycle time of day / weather / character |

### Gamepad

Left stick steer, `RT`/`LT` throttle/brake, `LB` sprint/flip/lift boost, `RB` grab, `A`/`X`/`Y` jump/skis/snowboard, `B` interact, D-pad carry/vehicles, `Start` map/close.

---

## Repository Layout

| Path | Contents |
|---|---|
| `Assets/Game/Scripts/Player` | Locomotion engine, ski/vehicle physics, trick scoring |
| `Assets/Game/Scripts/Character` | Posture solver, animation, character/outfit customization, horse rig |
| `Assets/Game/Scripts/World` | Terrain shaping (`MountainShape`), `MapDefinition`, sky, weather, lighting, flags |
| `Assets/Game/Scripts/Lifts`, `Park` | Five lift systems, fences, park rails |
| `Assets/Game/Scripts/Air` | Speed-riding wing aerodynamics, heli-ski |
| `Assets/Game/Scripts/Village`, `Casino` | Village interactions, wallet, mini-game rules |
| `Assets/Game/Scripts/Net` | Online play: invite codes, remote riders, pings |
| `Assets/Game/Scripts/Npc` | Autonomous NPC skiers, pedestrians, and lift riders |
| `Assets/Game/Scripts/Effects`, `UI`, `Input`, `Cam` | Tracks, audio, IMGUI HUD/map, input, camera |
| `Assets/Game/Editor` | Builds the map from code: `World` (snow, rocks, ice, lifts, parks, signs), `Village`, `People`, `Shared` helpers |
| `Assets/Game/Shaders` | Custom HLSL/URP shaders (`Snow`, `SnowCap`, `SnowTrack`, `SnowParticle`, `Surface`, `MountainSky`, `DistantPeaks`, `SunShafts`, `Flag`, `LampGlow`, `SignText`) |
| `Assets/Game/Tests` | EditMode unit tests by topic: `Rider`, `Riding`, `Snow`, `World`, `Village`, `People`, `Interface`, `SoundAndSpeed`, `FixedBugs` |
| `Tools/PlayTests` | Checks run in Play mode ([what is where](Tools/PlayTests/README.md)) |
| `Tools/Blender` | Python scripts that model trees, chalet details, lift parts, vehicles and furniture |
| `devir` | Shell helpers for tests, screenshots and performance runs |

---

## Tests & Builds

- **EditMode Tests:** Run via **Window → General → Test Runner → EditMode → Run All** in Unity (covers ski/vehicle/wing/horse physics, posture/herringbone solvers, the map, heli-ski bowl, lifts, NPC obstacle avoidance, and mini-game rules).
- **macOS Build:** Run **Mountain → Build macOS** (`Builds/macOS/MountainGame.app`).

---

## Architecture Notes

- **Code-first scenes:** The map is generated from `MapDefinition` data using shared builders.
- **Single elevation source:** `MountainShape` drives terrain, trees, lifts, rails, and the interactive map.
- **Testable pure math:** Ski, vehicle, wing, horse, posture, lift loop, and sky calculations are decoupled from scene objects.
- **Time-based lift loop:** Carrier positions are computed deterministically from elapsed time (`LiftLoop`).
- **Draw-call batching:** Static geometry is merged via `StaticMerger`; up to 16 nearest NPCs animate live while distant NPCs use lightweight pose models.

---

## Third-Party Assets

CC0 (public domain) unless noted:

- Character base bodies: [Quaternius Universal Base Characters](Assets/ThirdParty/Quaternius/README.md), dressed by code.
- Heads, skin, eyes, brows and lashes: MakeHuman / MPFB2, CC0, reshaped for this project ([list](Assets/Game/Models/Rider/LICENSE.md)). Clothes are made for this project in Blender.
- Rock, cliff, boulder and furniture scans, surface textures and sky HDRIs: Poly Haven ([models](Assets/Game/Models/Scanned/LICENSE.md), [textures](Assets/Game/Textures/Scanned/LICENSE.md), [HDRIs](Assets/Game/Resources/HDRI/LICENSE.md)).
- Fabric print textures: generated for this project, CC0 ([list](Assets/Game/Textures/Fabric/LICENSE.md)).
- Sound recordings: [sources](Assets/Game/Audio/SOURCES.md); some newer Freesound clips are CC-BY, credited in [Audio/LICENSE.md](Assets/Game/Audio/LICENSE.md).
- UI fonts: SIL Open Font License 1.1 ([list](Assets/Game/UI/LICENSE.md)).
- Distant mountain ranges: elevation from [AWS Terrain Tiles](https://registry.opendata.aws/terrain-tiles/) (Mapzen; includes SRTM, NASA/USGS public domain, and other open sources; see their attribution page).

---

## License

[MIT](LICENSE) · Yiğit Sarp Avcı · [GitHub](https://github.com/yigitsarpavci) · [LinkedIn](https://www.linkedin.com/in/yigitsarpavci)
