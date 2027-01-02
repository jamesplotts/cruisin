# Cruisin'

[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](https://github.com/the-shop/mitnc/blob/main/LICENSE)

A Railroader 0.6 mod: traffic on the roads.

Cars, trucks and semis drive the map's roads around wherever you're looking, to give the background some life.

![Cars and trucks on the road beside a passenger train](docs/traffic.jpg)

**Vehicles:** Cruisin' looks best with the **[BMR Vehicles Pack](https://www.nexusmods.com/railroader/mods/2353)** by Malidene (BMR - Malidene Modding) installed and enabled (it shows as *MM Vehicles Pack* on the Mods screen). Cruisin' then drives its models: 1940s sedans, coupe and touring car, 1950s pickup, panel truck and delivery van, stake, tank and dump trucks (conventional and cab-over), and semi tractors (conventional, tandem, sleeper, cab-over, logging) pulling box, flatbed, grain and log trailers, each in a period colour. Cruisin' only uses the pack as you have it installed; nothing from it is included here, and all credit for the models goes to Malidene. Without the pack, Cruisin' uses its own simple sedan, pickup, panel truck and semis.


- **Trips:** by day, about half head for the dead ends by the industries (going to work); the rest run between homes and side roads. A vehicle that reaches the dead end at the end of its trip is gone (into the works, the yard or the driveway), and a new one takes to the road somewhere out of sight, so traffic keeps moving instead of piling up. Fewer are out in the evening and late at night.
- **Driving:** they keep to the right, slow for curves and junctions, keep their distance from the vehicle ahead, and slow over the rails. A semi's trailer pivots on the tractor's fifth wheel and its wheels cut inside a turn, so semis swing wide through junction turns (out into the other lane on a right turn) to keep the trailer on the road.
- **Junctions:** stop-sign rules where three or more roads meet: each vehicle stops short and waits its turn (first come, first through); vehicles following each other along the same way go through together.
- **Grade crossings:** they stop short of a crossing while a train is on it or coming up to it, and never stop on the rails (on a shallow crossing they stop short of the whole stretch where the road runs close to the track): a vehicle only goes over when there's room beyond for all of it. A train standing near a crossing but clear of the road doesn't hold anyone up: each vehicle stops at the crossing, looks, and goes over. If a car is standing across the road itself, the car or truck first in line gives up after about half a minute, turns round and finds another way; the next in line follows a few seconds later. Semis wait it out.
- **Destinations:** at most two vehicles head for the same dead end at once (three by an industry).
- **Log trucks:** with the BMR Vehicles Pack, logging tractors haul loaded log trailers by day to the road ends by log loading tracks near you (Walker Logging and Connelly Creek on the base map, and any a mod adds), stand there while the logs come off, and leave with the empty trailer. One at a time to each landing.
- **Lights:** from dusk to dawn the headlights, tail lights and marker lights glow, placed on each model's own lamps (with the BMR Vehicles Pack): amber clearance and side markers along semi trailers and trucks, the five amber ID lights on a tractor's cab roof, red markers on the back of trailers. The nearest vehicles cast real light down the road from both headlights. Brake lights come on bright, day or night, whenever a vehicle slows or stands in traffic.
- **Sound:** the nearest vehicles on the move can be heard: engines (cars, gas trucks and diesel semis each their own note, up through the gears and louder pulling away), tyres on the road, Doppler as they go by, and the hiss of a semi's air brakes when it stops. The sounds are made in code, nothing recorded.
- **Mix:** `TruckShare` of them are semis and as many again straight trucks; the rest are cars and light trucks.

The roads come from the map itself when a railroad loads, including roads added by other mods. Roads that stop either side of a bridge are joined across it, and vehicles keep to the deck. Vehicles only run within a radius of the camera.

**Ctrl+Shift+C** turns the traffic on and off.

![A tank truck keeping pace with the train](docs/tanker.jpg)

## Settings

On its own page in **Company > Settings** (under Mods): traffic on/off, how many vehicles by day (slide down for quieter roads, up for busier), how many are out at night, the share of trucks, how far around you traffic runs, cruising speed, how many cast headlight beams, and sound (on/off, volume, how many you hear). Changes take effect at once and are saved to `Cruisin.json` in the mod folder:

| Setting | Default | |
|---|---|---|
| `MaxVehicles` | `14` | vehicles around you by day |
| `NightShare` | `0.35` | share of those still out late at night |
| `Radius` | `1200` | how far from the camera traffic runs, metres |
| `TruckShare` | `0.2` | share of semis (and again of straight trucks) |
| `SpeedMph` | `35` | cruising speed on the open road |
| `LitVehicles` | `8` | nearest vehicles casting real headlight beams at night |
| `Sound` | `true` | engine and tyre sounds |
| `Volume` | `1` | road traffic volume, 0-2 (also follows the game's Main and Environment volume) |
| `HeardVehicles` | `8` | nearest vehicles you can hear |

## Install

0. Recommended: install the [BMR Vehicles Pack](https://www.nexusmods.com/railroader/mods/2353) first (it needs Railroader 0.6.3 or newer).
1. In Railroader, turn on **Preferences > Features > Experimental > Allow Unsafe DLL Mods**, then restart the game.
2. Unzip into `Documents\Railroader\Mods\` (you should get `Mods\Cruisin\`).
3. On the main menu, open **Mods** and enable Cruisin' (and MM Vehicles Pack).

## Building

Copy `Paths.user.example` to `Paths.user`, set `GameDir`, then `dotnet build Cruisin/Cruisin.csproj` (`-c Release` makes `bin/Cruisin_<version>.zip`). `tools/build_vehicles.py` makes the models (it uses Ela Meat Packing's mesh tools and copies its semi tractor and cattle trailer).

## Changelog

### 0.4.12 (2027-01-02)

- Ignored short disconnected road stubs (< 120 m total length, such as isolated road splines across a river with no bridge) so traffic doesn't spawn on them and vanish at the riverbank.

### 0.4.11 (2027-01-02)

- Stopped `JoinGaps()` from joining facing dead-end roads across empty air where there is no bridge (such as the river crossing at Barker's Creek spur): a gap is now joined only when there is actually a bridge mesh/collider spanning the midpoint at deck height (checked in local mesh bounds), or solid terrain on a short spline break.

### 0.4.10 (2027-01-02)

- Fixed vehicles stopping on the first track at closely-spaced double crossings (such as Wilmot and Ela): upcoming crossings are now evaluated farthest-to-nearest so a stop at the second track (whether for a train or a stop-and-look) propagates back to the first track whenever there isn't room for the full vehicle between them, and a single stop-and-look clears closely-spaced crossings in one pass instead of stopping twice.

### 0.4.9 (2026-12-30)

- Fixed vehicles glitching/snapping vertically at bridge abutments: replaced the abrupt 1 m terrain-height cutoff in `Ground()` with a smooth blend back to bridge deck height as terrain drops away, snapped joined bridge endpoints flush with the abutment ground height, and fixed semi trailer axles to use the road height under the trailer rather than the tractor's fifth wheel.
- Boosted headlight lens HDR emission and local glow intensity (and synced lamp material state in `Beams()`) so headlights glow visibly even when they are on during overcast/dawn/dusk daytime.

### 0.4.8 (2026-12-29)

- Fixed traffic bottlenecks around trackside spurs and short dead-end crossings (such as Barker's Creek Pulpwood Spur east of Wilmont):
  - Tightened crossing detection (`At = 2.4 m`) so parallel loading/pulpwood spurs beside a road aren't treated as grade crossings blocking the road.
  - Regular traffic heading into a short dead end past a crossing no longer freezes forever before the crossing waiting for extra parking length (since it vanishes on arrival rather than parking with its tail on the tracks).
  - Prevented `CrossObstacle` from falsely deadlocking slow opposing-lane vehicles on tight bends or narrow approaches.
  - Added an anti-bottleneck watchdog: any vehicle stuck for 45 s with no moving train holding it up U-turns (cars/trucks), or clears out after 75 s (including semis) so jams can't become permanent.

### 0.4.7 (2026-12-28)

- Taillight glows now use rear-aimed wide spotlights instead of omnidirectional point lights, so their red glow casts strictly to the rear onto the road and no longer spills forward or reflects off the vehicle's own body.

### 0.4.6 (2026-12-28)

- Taillights and brake lights now match Ela Meat Packing's semi trailer: rear-facing taillight lenses are nudged slightly outward with rounded bulb depth so they read cleanly from angled/overhead views, and the nearest lit vehicles at night get twin rear red point-light glows (on the trailer for semis, on the body for cars and trucks) that flare brighter immediately when braking.

### 0.4.5 (2026-12-28)

- Brighter, more realistic headlights at night (matching Ela Meat Packing's semi): guaranteed an emission-capable shader for lamp lenses, nudged headlight lenses slightly forward with rounded bulb depth so they show cleanly from angled/overhead views, and added a small warm point-light glow at each headlight lens alongside the forward beam so the lamp housings and front of the vehicle light up.

### 0.4.4 (2026-12-27)
- Fix memory leak: destroy fallback OBJ Mesh assets in Models.Unload() when running without MM Vehicles Pack.

### 0.4.3 (2026-12-27)

- Fixed junction deadlocks after trains clear a crossing: vehicles waiting behind another car on the same road can no longer jump ahead in the junction queue and deadlock with the leader; vehicles stopped for a busy crossing don't claim/hog the junction hold; and a vehicle already past its stop line is never frozen inside the junction or on the tracks.
- Vehicles now wait before entering a junction if a busy crossing right past the junction would leave them parked across the intersection.
- Side-road traffic no longer drives through a car or semi (including its trailer) stopped across an intersection: both the junction occupancy check and a cross-traffic obstacle check keep approaching cars clear of vehicles blocking their path.

### 0.4.2 (2026-12-26)

- Reworked the tyre/road sound: replaced the short, bright pulsing noise loop with a steady 6-second low-end road rumble and soft tread body, mixed quieter underneath the engine.

### 0.4.1 (2026-12-23)

- No more waiting on the rails where a junction is just past a crossing (e.g. the crossing west of Governor's Island): a vehicle that would have to wait for its turn at the junction with any of it on the tracks now queues and waits short of the crossing instead, and goes over once the junction is its own.
- A vehicle slowing down just beyond a crossing counts as in the way: the next one waits short of the crossing until there's room past it.

### 0.4.0 (2026-12-22)

- Vehicle sounds: the nearest vehicles on the move have engines (cars, gas trucks and diesel semis each their own note, rising through the gears and dropping at each shift, louder pulling away), tyre roar that grows with speed, Doppler as they pass, and a hiss of air brakes when a semi stops. All made in code; nothing recorded. New **Sound** section in the settings (on/off, volume, how many you hear); it also follows the game's Main and Environment volume.
- Vehicles keep to their lane straight across bridges and straight past junctions instead of zigzagging to the middle of the road at every join (e.g. the Whittier wye bridge and the T by Whittier station). They still ease to the middle at dead ends and where they turn.
- A side road meeting a road part way along no longer pulls the junction (and the road going straight on) over toward it.

### 0.3.1 (2026-12-12)

- The settings page now ends with a pointer to RailroaderMods.com for other mods.

### 0.3.0 (2026-12-12)
- Lights placed on each vehicle's own lamps (measured from the BMR Vehicles Pack's lamp meshes): headlights, tail lights, amber clearance and side markers on trailers and trucks, the five amber ID lights on tractor cabs, red rear markers on trailers.
- Two real headlight beams per lit vehicle, brighter, aimed down the road.
- Brake lights: tail lights brighten when a vehicle slows or stands in traffic, day or night.

### 0.2.9 (2026-12-12)
- Log trucks: by day, logging tractors bring loaded log trailers to the road ends by log loading tracks near you, unload, and leave empty. Log rigs no longer wander the roads at large.

### 0.2.8 (2026-12-12)
- Crossings tell a train standing across the road from one standing nearby: only a car actually over the road makes vehicles wait (and, after half a minute, turn round). A train stopped near the crossing but clear of it means stop, then go over.

### 0.2.7 (2026-12-12)
- Grade crossings know how much of the road is close to the track: on a shallow crossing (like the gold mine spur at Ela) vehicles stop short of the whole stretch instead of on the rails, and only go over when there's room past all of it.

### 0.2.6 (2026-12-12)
- Semi trailers pivot on the tractor's fifth wheel, with their wheels trailing and cutting inside turns, instead of swinging about their middle.
- Semis swing wide through junction turns to keep the trailer's wheels on the road.

### 0.2.5 (2026-12-12)
- Vehicles no longer park and pile up at dead ends: one that reaches a dead end is gone, and a new one starts out of sight, so more of the traffic is on the move.

### 0.2.4 (2026-12-12)
First public release.
- Cars, straight trucks and semis on the map's roads around you, using the BMR Vehicles Pack's models when it's installed.
- Trips to the industries by day and home again, fewer at night with lights on; parking at dead ends.
- Stop-sign rules at junctions; grade crossings kept clear and waited out; a stopped train sends the first in line round another way after about half a minute.
- Roads joined across bridges.
- Settings page in Company > Settings.

## License

[MIT + NO CLAUDE (MITNC-1.0)](LICENSE)
