# Sidecountry — Open-World Alpine Sports Game

[![Unity](https://img.shields.io/badge/Engine-Unity%206%20(URP)-000000?logo=unity&logoColor=white)](#how-it-is-made)
[![Platforms](https://img.shields.io/badge/Platforms-macOS%20%7C%20Windows-blue)](#play)
[![Status](https://img.shields.io/badge/Status-In%20development-orange)](#status)
[![EditMode Tests](https://img.shields.io/badge/Tests-900%2B%20EditMode-brightgreen)](#how-it-is-made)

An open-world alpine sports game built in **Unity 6 (URP)** with **C#** and custom **HLSL** shaders. Ski or snowboard across one large map with four mountains and two villages (58 pistes and link trails served by 30 lifts of five types), drop into off-piste heli-ski bowls, and unwind in a village with a lodge lounge and mini-games. The map is built by code from data; most models come from C# and Blender scripts, joined by a few CC0 models, character base bodies and surface textures; most sounds are CC0 recordings. A desktop game for macOS and Windows, alone or with friends online.

## Status

Sidecountry (formerly Mountain Game) is **still in development**, for **macOS and Windows** only; there is no browser version any more. The newest playable build is always on the [Releases page](https://github.com/yigitsarpavci/mountain-game/releases/latest). This repository holds the downloads, the pictures and the credits; the source code is private.

## Play

**On a Mac (Apple Silicon, macOS 12 or later)**

1. Download `Sidecountry-macOS.zip` from the [latest release](https://github.com/yigitsarpavci/mountain-game/releases/latest) and unzip it.
2. Move `Sidecountry.app` to Applications.
3. The app is not notarized, so the first time macOS blocks it: open it once, then go to **System Settings → Privacy & Security** and choose **Open Anyway**.

**On Windows (64 bit)**

1. Download `Sidecountry-Windows.zip` from the [latest release](https://github.com/yigitsarpavci/mountain-game/releases/latest) and unzip all of it.
2. Open the `Sidecountry` folder and run `Sidecountry.exe`. The game is not signed, so Windows may warn the first time: choose **More info → Run anyway**.

Press `H` in the game for the controls.

---

## Screenshots

| Trick over the Chairlift | Snowboarding at Sunset |
|---|---|
| ![Skier upside down above a chairlift at sunset](Screenshots/trick-sunset.jpg) | ![Snowboarder carving at sunset](Screenshots/snowboard.jpg) |

| Slalom Course | Wingsuit over the Village |
|---|---|
| ![Skier racing through slalom gates](Screenshots/slalom.jpg) | ![Wingsuit flight above the village roofs](Screenshots/wingsuit.jpg) |

| Online with Friends | Ice Climbing |
|---|---|
| ![Three online players jumping together](Screenshots/online-jump.jpg) | ![Climbing a frozen wall with two axes](Screenshots/ice-climb.jpg) |

| Heli-Skiing | Base Village |
|---|---|
| ![Helicopter above the village](Screenshots/helicopter.jpg) | ![Village square with the clock tower](Screenshots/village.jpg) |

| Snowmobile | Piste Map |
|---|---|
| ![Riding a snowmobile](Screenshots/snowmobile.jpg) | ![In-game piste map](Screenshots/piste-map.jpg) |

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
- **Wingsuit** flying (`B`): dive off a summit exit or out of a jump, bank through turns at about 140 km/h on a near 3:1 glide, flare, then open the canopy (`Space`) to land; touching down fast in the suit is a fall. Hold `Shift` for the rocket wing: a few seconds of push from a back-mounted motor, refilled on the ground. Other online players see the suit too.
- **Ice climbing**: swing two axes up frozen walls, on a rope.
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
- Photo mode and video recording; the game is in English and Turkish.

**Base Village**
- Café, kiosk, bar, and ski shop with a wardrobe (outfit colorways, ski and snowboard designs; male and female character models); sit on benches, café tables, or by the fire.
- Ice rink, clock tower, and humorous storefront signage.
- Enterable lodge lounge with mini-games (4 slot machines, single-zero roulette, blackjack, 3-opponent Texas Hold'em, chip cashier, and table drink service). *In-game currency only—earned via tricks (1/10 of score), with no real-money transactions or cash-out.*

**Playing with Friends**
- One player hosts from their own computer and shares a short invite code (Unity Relay, so no port forwarding).
- Friends appear with name tags on the same mountain: their ski tracks, sounds, wingsuit flights, casino seats and the shared helicopter.
- Map pings and racing together on the timed courses.

---

## Controls

### Keyboard & Mouse

| Key | Action |
|---|---|
| `W A S D` / Arrow keys | Walk, ski, drive, turn |
| `Shift` | Run; gallop; speed up lift and helicopter |
| `Space` | Jump; get off a rail; parachute |
| `1` / `2` | Skis / snowboard on and off |
| `3` – `8` | ATV, car, snowmobile, horse, bike, sled |
| **On snow:** `W` / `S` | Push, tuck / brake |
| **On snow:** `Shift` + `W` / `S` | Butter on the nose / tail |
| **In the air:** `A D` · `Shift + W S` · `Q` · `E` | Spin · flip · grab · style |
| `G` / `B` | Speed-riding wing on skis / wingsuit |
| `V` / `X` | Vehicle wheel / flight wheel |
| `F` / `Z` | Use, sit, board, get off / arrive at once on a lift |
| `R` | Back to the last station (hold it in the air) |
| `Y` / `T` | Set the session marker / go back to it (hold it in the air) |
| `Tab` / `O` | Place a marker / ghost replay |
| `M` / `H` / `Esc` | Map / controls / menu |
| Mouse / Wheel / `C` | Look around / zoom / first person (hold: centre) |
| `K` / `L` | Time of day / weather |
| `P` / `0` | Photo mode / record a video |
| `N` / `J` / `U` | Carry style, poles / drink / cigarette |

Every key can be moved in Settings, Controls.

### Gamepad

Left stick steer, `RT`/`LT` throttle/brake, `LB` sprint/flip/lift boost, `RB` grab, `A`/`X`/`Y` jump/skis/snowboard, `B` interact, D-pad carry/vehicles, `LB` + D-pad selection wheels, `RB` + D-pad sled/horse/wing/wingsuit, right stick click marker, `Select` last station, `Start` pause.

---

## How It Is Made

- **Code-first map:** the terrain, lifts, parks and both villages are generated from data by C# code, so a design change never means hand-editing a scene.
- **Single elevation source:** one height function drives terrain, trees, lifts, rails and the in-game map.
- **Testable pure math:** ski, vehicle, wing, horse, posture, lift and sky calculations are written apart from scene objects and covered by 900+ EditMode tests.
- **Time-based lifts:** where every chair and cabin is follows from elapsed time alone, so all players see the same thing.
- **Drawing:** static geometry is merged by place; the nearest people are animated live and distant ones use light models.
- **Models:** Python scripts in Blender make trees, chalet details, lift parts, vehicles, clothes and furniture.

---

## Known Limitations

- Still in development: expect rough edges, and features that change between builds.
- The Windows build is made on a Mac and has not been tried on a real Windows computer yet.
- Online play has been tested with two copies on one Mac, not yet between two separate computers.
- The apps are not notarized or signed, so both systems warn on first launch.

---

## Third-Party Assets

Character base bodies (Quaternius, MakeHuman), rock scans, textures and skies (Poly Haven) and most sound recordings are CC0; four sounds are CC BY, the fonts are under the SIL Open Font License, and the distant ranges use open elevation data. The full list, with the required credits, is in [CREDITS.md](CREDITS.md).

---

## License

© 2026 Yiğit Sarp Avcı, all rights reserved. You may download and play the builds; please do not redistribute or resell them. Third-party assets keep their own licenses, listed above.

[GitHub](https://github.com/yigitsarpavci) · [LinkedIn](https://www.linkedin.com/in/yigitsarpavci)
