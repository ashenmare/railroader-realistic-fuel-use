# Realistic Steam and Fuel Use feed (RealisticFuelUse.Api), Realistic Steam and Fuel Use 1.12.2

Realistic Steam and Fuel Use publishes a read-only feed: `RealisticFuelUse.Api` in `RealisticFuelUse.dll`. Another mod can read it by reflection, with no reference and no load order, to show each locomotive's fire or engine state, boiler pressure, fuel rates and how long the fuel lasts. This file gives the ashenmare feed convention first, then this feed's schema.

It is also on the shared feed list of the Railroader mod feeds standard (ModFeeds.cs), as `realistic-fuel-use`, so another mod can find it with `ModFeeds.List()` and read it with `ModFeeds.Read("realistic-fuel-use")`.

## Ashenmare feed convention, v1

A feed is a `public static class` named `Api` in the mod's own namespace with these three members:

| Member | Meaning |
| --- | --- |
| `public const int Version` | The feed's schema version. Within a version, fields are only ever added. A key whose meaning changes raises the version and is listed in the top-level `changed` map. A consumer takes any version, reads each key it needs by name and type, and skips only a key that is missing, mistyped or listed in `changed` at a version newer than the one it was written for. |
| `public const string Feed` | The feed's stable id, in kebab case. It never changes. |
| `public static object Read()` | The data. `"api"` (int, equal to `Version`) and `"feed"` (string, equal to `Feed`) are always at the top level. |

To find feeds generically, scan the loaded assemblies (`AppDomain.CurrentDomain.GetAssemblies()`) for public static classes named `Api` with a literal `int Version`, a literal `string Feed` and a public static parameterless `Read()` returning `object`. Read the constants with `FieldInfo.GetRawConstantValue()`, and bind `Read` once with `Delegate.CreateDelegate(typeof(Func<object>), method)`.

The rules:
- **Plain data only.** `Read()` returns BCL types only (`Dictionary<string, object>`, `List<object>`, `string`, `int`, `double`, `bool`, `null`), never one of the mod's own types. Numbers are always finite.
- **camelCase keys.**
- **Main thread.** Call feeds on Unity's main thread. Off it, this feed answers with `error`.
- **Never throws.** On a failure it returns `{ "api": <Version>, "feed": "<Feed>", "error": "<what went wrong>" }` and logs once in the mod's own log. Check for `"error"` first.
- **Read only.** Reading a feed changes nothing in the game.
- **Cheap to poll.** It works only when called (no timer, no Update loop, no Harmony patch of its own) and reads what the mod already keeps. Fine to read every couple of seconds.
- **Don't change the answers.** Each call builds a new answer; copy what you want to keep.

## Realistic Steam and Fuel Use's members

```csharp
namespace RealisticFuelUse
{
    public static class Api
    {
        public const int Version = 3;
        public const string Feed = "realistic-fuel-use";
        public static object Read();
        public static double PressureFraction(string carId);   // 1.4.0
    }
}
```

`PressureFraction(carId)` answers one steam locomotive's boiler pressure as a share of working pressure, 0 to 1 (`pressurePsi` over `pullBasePsi` in the feed, held to 0 and 1), as of the last once-a-second step of this mod: the same figure the air pump's rate was scaled by. It returns `NaN` when the share isn't known: this mod is off or not loaded, no car has that id, the car is not a steam locomotive, it hasn't been stepped yet, or the call is off the main thread. It allocates nothing and never throws, so a reader may call it every step. It only reads. Added in 1.4.0, `api` stays 3 (the feed's data is unchanged by it).

The feed only reads. To ask for a fire or engine change, see REQUESTS.md in this folder.
To add oil engines to the game with this mod, see OIL-ENGINES.md in this folder.

## Schema, version 3

Top level:

| Key | Type | Meaning |
| --- | --- | --- |
| `api` | int | `3` |
| `feed` | string | `"realistic-fuel-use"` |
| `enabled` | bool | The mod is on in this world (on a client: the host runs it and has it on). When `false`, `locomotives` is empty. |
| `honestSteam` | bool | Steam coal and water are charged by the work done. `false`: the game's own running rates. |
| `fireStates` | bool | Fires (Hot, Banked, Out), standing burn and boiler pressure are on. `false`: every engine is hot at full pressure. |
| `dieselIdleBurn` | bool | Diesels burn fuel at idle, and at the mod's loaded rate. |
| `autoStartStop` | bool | `true` while the mod is on. Before 0.5.0 this was the host's railroad-wide setting; since 0.5.0 each diesel's own switch, `autoStartStopHere`, is the whole of it. Listed in `changed` at `3`. |
| `host` | bool | This machine is the host (or single player). On a client the rates come from the host, at most 10 game seconds old. |
| `restartSteamPercent` | int | Extra working steam, percent, while the Auto Engineer's cylinder cocks blow out after a stand (scaled by how long they were shut, full after a minute). |
| `openCocksPercent` | int | Extra working steam, percent, while a player works with the cylinder cocks open. |
| `airLeakPercent` | int | Retired in 1.4.0 and always `0`: the leaks are real now (see `airLeaks`). The key stays so a reader of it finds it. |
| `airLeaks` | bool | Real air leaks are on (1.4.0, `api` stays 3): this machine's setting with the mod on; only the host's act. Brake pipe loss from every car and brake cylinder bleed-off in a cut with no air supply, modeled on Diesel Compressor RPM. Off for the mod while Diesel Compressor RPM runs (`dieselCompressorRpm`). |
| `brakePipeLeakPsiMin` | double | The base brake pipe leak, psi a minute per car, before hose ends and condition (setting, default 1.2, 1.4.0). |
| `cylinderBleedPsiMin` | double | An unattended brake cylinder's leak, psi a minute, before condition (setting, default 0.3 since 1.5.2, 2.2 before; 1.4.0). |
| `realAirPumps` | bool | Real air pumps are on (1.6.0, `api` stays 3): each engine has its own pumps' rate, a diesel's following its RPM. This machine's setting with the mod on; only the host's act. `false` while Diesel Compressor RPM runs (the rates are its own then). |
| `airPumpRate` | double | The multiplier on every pump's rate (setting, default 1, 0.25 to 4, 1.6.0). |
| `joinMuReservoirs` | bool | Diesel units in multiple share their main reservoirs (1.6.0): this machine's setting with the mod on; only the host's act. |
| `tieDownCars` | bool | A cut left standing with nothing that can make air (no engine, or only engines with the fire out or shut down) gets hand brakes (1.6.0, 1.6.12): this machine's setting with the mod on; only the host's act. |
| `dieselCompressorRpm` | bool | Diesel Compressor RPM is loaded and running: its air leaks and pump rates are used, and this mod's leaks and pump rate stand down (1.4.0). |
| `platformFuel` | bool | A diesel stand tops up the fuel tanks of a train standing at its station (Platform fueling, 1.5.0, `api` stays 3): this machine's setting with the mod on; only the host's acts. Bryson's station and its diesel stand by default. |
| `platformFuelGalPerMin` | int | The gallons a minute the stand passes, shared by the units at the stop (setting, default 100, 1.5.0). |
| `minimumPressurePercent` | int | An engine needs at least this percent of working pressure to start, as well as what its train needs; 0 is off. |
| `grateLimit` | int | The most coal the fire burns, lb per sq ft of grate an hour (setting, default 150). A modern engine's fire (this mod's table marks it, the B-65) burns up to 249/150 of it while the Modern steam power setting is on; its `steamMaxLbPerHour` is its own. |
| `bankedLevelPercent` | int | The pressure a banked fire holds, percent of working pressure (setting, default 45). |
| `hotStandingLossPercent` | int | A hot fire's standing loss, percent of the boiler's own heat loss (setting, default 100). |
| `litRelightPercent` | int | Coal for relighting a banked fire, percent of a cold start's per BTU (setting, default 70). |
| `startingResistance` | int | What a ton of train takes to start, lb (setting, default 25). |
| `coolingLossPercent` | int | The boiler's heat loss, percent: cooling, standing and the bank (setting, default 100). |
| `convertLaborPercent` | int | The shop's labor for an oil conversion, percent of the engine's price (setting, default 5). Added in 1.0.0, `api` stays 3. |
| `convertLaborMinimum` | int | The least a conversion costs, dollars (setting, default 800). Added in 1.0.0, `api` stays 3. |
| `hookUp` | bool | Hook Up is on: the Auto Engineer hooks the reverser up with speed, drops it on a hill, starts gently and keeps the regulator open above the floor cutoff (setting, default on). False when Honest steam rates and Fire states are both off: it needs one of them. |
| `slackStartCars` | int | Cars behind each group of engines that take starting resistance at once; the rest of the train only rolls (setting, default 10). |
| `injectorSize` | number | How much the injectors can feed, as a multiple of the most steam the fire makes, 1.3 to 1.5 (setting, default 1.3). |
| `injectorTrick` | string | How far the fireman lets the water glass drop on a hard pull: `"off"`, `"cautious"` (default) or `"bold"` (setting). |
| `changed` | object | Keys whose meaning changed, each with the `api` it last changed at: `canMove`, `hoursToMove`, `relightCoalLb` and `steamMakingLbPerHour` at `2`, `autoStartStop` at `3`. Keys added later are not listed. A reader that knows `api` 1 should skip all five, one that knows `api` 2 only `autoStartStop`. See "What changed in api 2" and "What changed in api 3". |
| `locomotives` | list | One entry per steam or diesel locomotive in the world, sorted by `id`. A slug of Locomotive Traction (a cabless unit with no engine of its own, which that mod says it is) has no entry since 1.6.4: it is no engine here, so no row, no fuel and no heat from it. With Locomotive Traction missing the same unit is a plain diesel and has its row. A locomotive the Electrification mod runs as an electric (its key `ashenmare.electrification.e` on the car holds a non-empty string) has no entry either since 1.9.12, with or without Locomotive Traction. |
| `designs` | object | One entry per steam or diesel locomotive design the game knows, keyed by definition id (no car needed). Empty when the mod is off. Added in 0.4.2 at `api` 2. Worked once per world and again when the settings change: the same object comes back until then, so read it and don't change it. See below. |
| `passengerHeat` | object | Passenger steam heat, added in 1.0.0 (`api` stays 3). `on` (bool: the heat is on here, the host's computer only), `setting` (`"auto"`, `"on"` or `"off"`, the host's Passenger heat setting, any other word reads as `"auto"`), Auto being on when Passenger Classes is installed and its own Steam heat switch (`settings.steamHeat` in its feed, a missing key reading as on) is on, `passengerClasses` (bool: Passenger Classes is installed, whether the heat is on or not; `false` while the mod is off), `outsideF` (the air now, F, or `null`), `raining` (bool), `cars` (steam-line cars in the world), `heatedCars` (how many an engine heats) and `heatLbPerHour` (their steam, lb an hour, line loss included). With the heat off, `on` is `false` and the rest are empty. |
| `passengerCars` | list | One entry per car with a steam line (a passenger or baggage car), sorted by `id`, added in 1.0.0. Empty when the heat is off and on a client (the host works it out). See below. |
| `heaterCars` | list | One entry per steam heater car in the world, sorted by `id`, added in 1.1.0 (`api` stays 3). See below. |

The `api` is 3 and the `changed` map is the five keys below. Every other key keeps the meaning it had at api 1. `rising`, `hoursToFull` and `hoursToMove` also cover a lit fire climbing back after a sag; `canMove` and `movePsi` count slack and engines in multiple unit; `waterGalPerHour` is the water taken from the tender (the injector's feed, less than the steam for a while when the fireman borrows from the glass). The steam, coal and water keys are what the engine uses. `throttleWaste` is the factor a part-closed regulator costs, already inside `steamLbPerIhpHour`. `hookUp` and `hookUpActive` say whether Hook Up is on and works the engine.

The nine settings keys echo the Preferences > Mods settings of the same name in force in this world (the host's, on a client), clamped to their ranges.

## Passenger heat (added in 1.0.0, `api` stays 3)

Every key here is new, so nothing changed meaning. A passenger or baggage car's entry in `passengerCars`:

| Key | Type | Meaning |
| --- | --- | --- |
| `id` | string | The car id. |
| `name` | string | The car's display name. |
| `type` | string | What the heat model takes it for: `"coach"`, `"lightweight coach"`, `"sleeper"`, `"lightweight sleeper"`, `"parlor"`, `"diner"`, `"baggage"` or `"mail"`. |
| `heated` | bool | An engine's steam line reaches the car and the engine can heat (fire states on and steam, or a diesel with fuel). `true` on a warm day too, when it draws nothing. Passenger Classes reads this for its fare rule. |
| `heatLbPerHour` | double | The car's steam now, lb an hour with its share of the line loss (`0.0` when unheated or in warm air). 2.85 lb an hour for each degree F that 70 F is over the air, times a type factor, plus 10 percent. |
| `outsideF` | double | The air the car was worked at, F (the real weather of the Sylva area, 1940 to 1959, by the game's date, or the loaded map pack's own weather file). |
| `heatedBy` | string or null | The id of the engine that heats it; `null` for a car the station heats (see `heatSource`) and for an unheated one. |
| `heatSource` | string or null | Who heats it, added in 1.0.0 (`api` stays 3): `"engine"`, `"station"` (a car standing at the platform of a big station, heated free by the station's steam line, `heated` true, `heatLbPerHour` 0), `"shop"` (added in 1.1.1: a car standing on a repair track, held at 60 F free by the shop's steam, `heated` true, `heatLbPerHour` 0; no engine, `heatedBy` null) or `null` when unheated. A reader that knows only `"engine"` and `"station"` should treat any other word as the station's. |
| `insideF` | double | The temperature inside the car, F: the car's own remembered temperature at the moment of the read (1.0.0; `api` stays 3). The key was added in round 3 as a steady figure from the steam share; it is now a value the car keeps: steam warms it, the car loses heat to the outside air (a time constant of 3 h for a heavyweight coach, sleeper, parlor or diner, 2 h for a lightweight, 1.5 h for a baggage or mail car), a standing cold car takes up to twice its steady steam need until it reaches 70 F, and a car at a station platform is held at 60 F or more by the station. A car never seen before starts at the outside air (60 F at a station). The same key, same name; the meaning widened (the old steady value is its long-run limit), so every reader still reads true. |
| `insideTrend` | string | `"warming"`, `"cooling"` or `"steady"` (under 0.5 F an hour), added in 1.0.0 (`api` stays 3). |
| `comfortSeconds` | double | Added in 1.0.0 (`api` stays 3): the running integral of the car's comfort, in seconds, since this world loaded. Comfort is +1 at 70 F and over, 0 at 62 F, -1 at 50 F and under, linear between (the three corners are the same as Passenger Classes'). A reader that notes `comfortSeconds` and `comfortAt` when a rider boards, and again when the rider gets off, has the average comfort over the ride: (later - earlier) / (`comfortAt` later - `comfortAt` earlier). The sum is kept in memory only, so after a world load it starts again from 0 (a later value under an earlier one means a load happened in between). |
| `comfortAt` | double | The game second `comfortSeconds` is as of (the moment of the read, whole seconds), added in 1.0.0 (`api` stays 3). |
| `heatShare` | double | How much of the steam the car asked for was met, 0 to 1, all engines together, added in 1.0.0 (`api` stays 3). From round 4 a car under 70 F asks for its warm-up rate (up to twice its steady need), so the share is of that. 1 when fully heated or at a station platform, 0 when unheated. A worn car needs up to 1.5 times the steam (at condition 0), so the same steam meets less of it. |

The engines' own totals are `heatLbPerHour`, `heatedCars` and, on a diesel, `heatGalPerHour` in each `locomotives` entry (above). The sum over the engines is `passengerHeat.heatLbPerHour`.

Added in 1.0.0 (`api` stays 3), in each `locomotives` entry: `heatOn` (bool, false while the engine's Heat valve is Off), `heatCut` (bool, true while a steam engine's train heat is cut back for the grade because its pressure fell under load; false for a diesel and for an engine that is not cut; `heatOn` stays true then) and, on a diesel, `generator`, an object:

| Key | Type | Meaning |
| --- | --- | --- |
| `capLbPerHour` | double | The generator's ceiling now, lb of steam an hour with the line loss, after the engine's condition cut it (as its pull is cut); 0 when it heats nothing. |
| `ratedLbPerHour` | double | The model's ceiling (SD7 2,750, F7 and GP 2,500, E7 3,000, E8 and E9 3,250, any other 2,500). |
| `loadPercent` | double or null | The steam now as a share of `capLbPerHour`, 0 to 100; `null` when the ceiling is 0. |
| `carsShort` | int | Cars that want steam from this engine and are not fully served (a cap or the line's limit). |
| `tankGal` | double or null | The water tank's level; `null` with the Generator water tank setting off. |
| `tankCapacityGal` | double | The model's tank (SD7 1,200, F7 A 1,100, F7 B 1,800, GP 800, E7 1,200, E8 and E9 1,950). |
| `tankHoursLeft` | double or null | Hours the water lasts at the steam now; `null` when no steam is drawn or the tank is off. |
| `waterLow` | bool | Under an hour of water left at the steam now. |
| `state` | string | `"heating"`, `"idle"`, `"off"` (the Heat valve) or `"no water"`. |


## Steam heater cars (added in 1.1.0, `api` stays 3)

The steam heater cars (definition ids `ashenmare/rfu-steam-heater-car`, the boxcar, from 1.2.0 `ashenmare/rfu-f7b-steam-generator-car`, the F7B hull, and from 1.12.2 `ashenmare/rfu-baggage-steam-heater-car`, the baggage car) heat the passenger cars coupled to them, like a diesel's generator, and each carries its own water and diesel in two load slots (the boxcar's and the baggage car's: water 0, diesel 1; the F7B car's: diesel 0, water 1; find a tank by its load id). Every key here is new, so nothing changed meaning. An entry of `heaterCars`; the steam and the cars are the host's (a client reads them from what the host saved on the car), the tanks are the car's own slots and read the same on every machine. A car heated by one is in `passengerCars` as usual with `heatedBy` the heater car's id and `heatSource` `"engine"`. Mod Feeds columns for a car: Heater steam, Heater water, Heater diesel and Heater state.

| Key | Type | Meaning |
| --- | --- | --- |
| `id` | string | The car's id. |
| `name` | string | The car's display name. |
| `heatOn` | bool | False while the car's Heat valve is Off. |
| `state` | string | `"heating"`, `"idle"`, `"off"` (the valve), `"no water"` or `"no fuel"`. |
| `steamLbPerHour` | double | The steam its cars draw now, lb an hour with the line loss. |
| `capLbPerHour` | double | The ceiling now, after the car's condition cut it as an engine's pull is cut; 0 when it heats nothing. |
| `ratedLbPerHour` | double | The car's ceiling, 5,000 (two generators of 2,500, an estimate). |
| `loadPercent` | double or null | The steam now as a share of `capLbPerHour`, 0 to 100; `null` when the ceiling is 0. |
| `heatedCars` | int | Cars it heats now. |
| `carsShort` | int | Cars that want steam from it and are not fully served. |
| `waterGal` | double | The water in its tank, gallons (the slot holding `rr/water`). |
| `waterCapacityGal` | double | The tank, 4,000. |
| `waterHoursLeft` | double or null | Hours the water lasts at the steam now; `null` when no steam is drawn. |
| `waterLow` | bool | Under an hour of water left at the steam now. |
| `fuelGal` | double | The diesel in its tanks, gallons (the slot holding `rr/diesel-fuel`). |
| `fuelCapacityGal` | double | The tanks, 500. |
| `fuelHoursLeft` | double or null | Hours the diesel lasts at the steam now (10.4 gal for every 1,000 lb of steam); `null` when no steam is drawn. |
| `fuelLow` | bool | Under an hour of diesel left at the steam now. |
| `waterGalPerHour` | double | The water the steam uses now, gallons an hour (a gallon is 8.34 lb). |
| `fuelGalPerHour` | double | The diesel the steam burns now, gallons an hour. |

Filling the car (for other mods). The tanks are ordinary load slots, so a mod fills them the way the game's own loaders do and the mod reads them every second, never keeping a level of its own: find each by its load, never by position: the boxcar car and the baggage car have `rr/water` (4,000 gal, `LoadUnits.Gallons`) in slot 0 and `rr/diesel-fuel` (500 gal) in slot 1, the F7B car the reverse (diesel 1,200 gal in slot 0, water 1,800 gal in slot 1). Write with `Car.SetLoadInfo(slot, new CarLoadInfo(loadId, quantity))`, never above the slot's `MaximumCapacity`. A heater car is any entry in `heaterCars`. The slot orders are frozen, and the water and the diesel each have a LoadTarget for a station's loader. Nothing needs to be written to the feed or asked of this mod. A bought car arrives with both tanks empty.

## A diesel's generator tank (for other mods, added in 1.1.0)

A diesel's steam generator keeps its water in a simulated tank (the Generator water tank setting), not a load slot. Two keys on the locomotive carry it for a mod on the host (aux-fuel-cars.json lists them under engineTanks, for a mod that tops engines up from a coupled car):
- `_ashenmare.realistic-fuel-use.gen-cap`: the tank's capacity in gallons, a Float, written for every diesel the mod runs (F7 A 1,100, F7 B 1,800, SD7 1,200, GP 800, E7 1,200, E8 and E9 1,950, any other 1,200). 0 or absent means no tank (the setting is off).
- `_ashenmare.realistic-fuel-use.gen-gal`: the level in gallons, a Float, host-written; absent means a full tank. A client sees the host's value.
A mod on the host may raise the level up to the capacity by writing that key (gallons). This mod reads it every step and takes a changed value as the new level, never putting an older one back; a value over the capacity is held to it, and the engine's weight follows. Write only on the host. A level written equal to the last one this mod wrote is not seen as a change. Saves from before 1.1.0 kept the level as a dictionary under `_ashenmare.realistic-fuel-use.gen`; it is read when the new key is absent and replaced at the first write.

## What changed in api 3

One key, with 0.5.0: `autoStartStop`. At api 2 it was the host's railroad-wide auto start-stop setting. That setting is gone (each diesel has its own switch, `autoStartStopHere`), so at api 3 the key is `true` whenever the mod is on and no longer says what the host chose. A reader written for api 2 skips it and reads `autoStartStopHere` per engine, which means what it always did.

## What changed in api 2

`api` became 2 because four keys changed meaning (they are in the `changed` map at `2`). Every other key keeps its meaning, and added keys are not in the map. A reader takes any `api`, reads each key it needs by name and type, and skips only a key listed in `changed` at an `api` newer than the one it was written for.

| Key | api 1 | api 2 |
| --- | --- | --- |
| `canMove` | At least a third of working pressure. | Its starting pull at the pressure it has beats what its train needs to start. True at a lower pressure for a light train, false at a higher one for a heavy train. |
| `steamMakingLbPerHour` | The fire's whole heat as steam, a standing fire included. | The fire's heat over the boiler's loss: at steady pressure it equals the steam used. |
| `hoursToMove` | Game hours until a third of working pressure. | Game hours until the engine can start its train. |
| `relightCoalLb` | The light-up coal scaled by the pressure to make up. | The heat the store still needs (a lit, banked fire 0.7 of a cold start's per BTU) plus the loss and blower meanwhile. |

Each steam entry (`kind` is `"steam"`):

| Key | Type | Meaning |
| --- | --- | --- |
| `id` | string | The car id. |
| `name` | string | The car's display name (reporting mark and number). |
| `kind` | string | `"steam"` |
| `fire` | string | `"hot"`, `"banked"` or `"out"`. |
| `rising` | bool | The pressure is coming up toward the fire's level: a relight, or a lit fire climbing back after a sag (gaining more than half a psi an hour, short of its level). On a fireless engine it is also true while the charging point or a hose is filling it (1.0.0). |
| `canMove` | bool | The engine can take steam: its starting pull at the pressure it has beats what its train needs to start (25 lb a ton coupled plus 20 a ton per percent of grade, and the minimum pressure setting; the starting resistance is on the engines, tenders and the first `slackStartCars` cars, the rest rolling at 1.3 lb a ton and 29 a car, and engines in multiple unit pull together at their own pressures); decided at a stand, kept while moving; the host's verdict on every machine. Listed in `changed`. |
| `pressurePsi` | double | Boiler pressure now, psi (one decimal). |
| `workingPsi` | double | Working (design) boiler pressure, psi. On a fireless engine (1.0.0) it is the tank's most, the pressure the store can hold. |
| `pullBasePsi` | double | The pressure the engine's pull is rated against, psi, added in 1.0.0 (`api` stays 3, the key is not in `changed`). The pull is its full figure at this pressure and falls in proportion below it, so the share of the pull is the smaller of 1 and `pressurePsi` over `pullBasePsi`. It is the definition's maximum boiler pressure: equal to `workingPsi` for every engine but a fireless one, where it is the reducer's setting (60 psi on the proof-of-concept engine) while `workingPsi` is the tank's (350). |
| `superheated` | bool | Counted as superheated now: the same as `superheaterFitted`. |
| `superheaterFitted` | bool | The engine has a superheater: its definition data or name says superheated, or the shop fitted one. Added in 0.5.5, `api` stays 3. |
| `hasTender` | bool | A tender is coupled (or it is a tank engine). Without one the rates are 0 and nothing is charged, as in the game. |
| `coalLb` | double | Coal on board, lb. On a fireless engine (1.0.0) it is the steam charge, the usable stored steam in lb, and `coalCapacityLb` is the charge's capacity. |
| `waterGal` | double | Water on board, gallons. |
| `coalCapacityLb` | double or null | The fuel car's coal capacity, lb: the slot capacity the game's own loader uses, the tender's, or a tank engine's own. `null` when there is no fuel car (no tender coupled). Added in 0.4.2, `api` stays 2. |
| `waterCapacityGal` | double or null | The fuel car's water capacity, gallons; `null` as for `coalCapacityLb`. Added in 0.4.2. |
| `fuelLoadId` | string or null | An oil-fired engine's fuel load id (for example `rr/diesel-fuel`); `null` for a coal engine. Added in 0.5.5, `api` stays 3. For an oil-fired engine `coalLb`, `coalCapacityLb` and the rates are pounds of coal as fired (the unit the model works in), not gallons. |
| `fuelGal` | double or null | An oil-fired engine's fuel on board, gallons; `null` for a coal engine. Added in 0.5.5. |
| `fuelCapacityGal` | double or null | An oil-fired engine's fuel capacity, gallons; `null` for a coal engine or with no fuel car. Added in 0.5.5. |
| `coalLbPerHour` | double | Coal burned now, lb per game hour (0 while out of fuel or without a tender). |
| `waterGalPerHour` | double | Water used now, gallons per game hour: what the injector feeds and the safety valve blows (less than the steam while the fireman borrows from the glass, more while he repays it). |
| `coalHoursLeft` | double or null | Game hours the coal lasts at the last game hour's average use: the larger of the tender's fall and the coal burned, so a thick bed feeding a lighter fire still gives a figure. `null` until about 5 game minutes of history, after a refill, or when nothing is being used. |
| `waterHoursLeft` | double or null | The same for water. |
| `steamUsingLbPerHour` | double | Steam drawn now, lb per game hour: working, blower, air pump, turbo-generator, whistle. |
| `steamMakingLbPerHour` | double | Steam the fire makes now, lb per game hour: the fire's heat over the boiler's loss, as steam. At steady pressure it equals the steam used; more while the pressure rises; 0 with no fire (Out, or the coal gone). The boiler's loss is taken out. Listed in `changed`. |
| `hoursToFull` | double or null | Game hours until full pressure while a hot fire's pressure climbs (a relight, or after a sag: the heat still missing over the heat going in now on the host, the pressure missing over its rate on a client); `null` otherwise. |
| `hoursToMove` | double or null | Game hours until the engine can start its train while the pressure climbs and it can't yet (a relight, or after a sag); `null` otherwise.. Listed in `changed`. |
| `relightCoalLb` | double or null | Coal a relight to Hot would burn from now, lb: the heat the store still needs (45 lb a sq ft of grate takes a cold store to full; a lit, banked fire 0.7 of that per BTU) plus the loss and blower meanwhile; 0 at working pressure; `null` with fire states off. It does not include the bed the fire then lays (a C-25 about 300 lb), which the tender pays too. Listed in `changed`. |
| `relightHours` | double or null | Game hours that relight takes; `null` with fire states off. |
| `wakeAtSecond` | double or null | Wake up (0.5.0): the game second this engine is to be at working pressure by (the host lights it a relight before, `relightHours`), a whole number; `null` when none is set. Saved with the engine (`wk`), the same on host and client. Added in 0.5.0, `api` stays 2. |
| `wakeNotLit` | string or null | Why the last wake up did not light the fire: `"noCoal"`, `"noWater"` or `"noTender"`; `null` otherwise. Cleared by the next ready-by or fire change. An engine that wakes every day (`wakeDaily`) keeps it beside tomorrow's `wakeAtSecond`. Added in 0.5.0. |
| `wakeDaily` | bool | Wake up, every day (1.11.0): `true` while the pending ready-by repeats, so `wakeAtSecond` moves on a day each time it comes. `false` for one time only or none. Saved with the engine (`wkd`). Added in 1.11.0, `api` stays 3. |
| `boilerTempF` | double or null | The boiler's store temperature, F (from the host's last write on a client); `null` with fire states off. |
| `outsideF` | double or null | The air the boiler works in, F, whole degrees: the passenger heat's own daily weather table (the loaded map's, or the shipped one). `null` with fire states off and where there is no weather (the boiler then works at 70 F). On a client, the host's last publish. Added in 1.0.0, `api` stays 3. |
| `feedWaterF` | double or null | The tender water's temperature the injector feeds, F: the mean air of the day before, never under 33 F; `null` as for `outsideF`. Added in 1.0.0. |
| `boilerRaining` | bool or null | Rain now (the boiler loses 10 percent more heat to the air); `null` as for `outsideF`. Added in 1.0.0. |
| `storeHeatBtu` | double or null | The store's heat above a cold boiler at the air (70 F where there is no weather), BTU, never negative; `null` with fire states off. The meaning widened in 1.0.0 (it was above 70 F); with no weather the figures are the same. |
| `movePsi` | double or null | The pressure this engine (and its multiple-unit partners, all at the same pressure) needs to start its train now, psi (`canMove`'s need, capped at 99% of `pullBasePsi`); `null` with fire states off. The grade counts along the way the engine will move (the reverser's side, or the Auto Engineer's order), so a downgrade lowers it, to 0 when the train rolls; with the reverser centered and no orders it counts against the start, as before (0.5.1: a value that is now lower, the same meaning, so api 3 stands). |
| `heatLossBtuPerHour` | double or null | The boiler's loss to the air now, BTU per hour, at every setting (0.20 lb of steam per sq ft of heating surface an hour at 200 psi, by temperature over the air, 10 percent more in rain; the air is 70 F where there is no weather). Host only (`null` on a client and with fire states off). |
| `fireHeatBtuPerHour` | double or null | The fire's heat into the water now, BTU per hour (0 with no fire); the stack's waste is not in it. Host only. |
| `stackWasteBtuPerHour` | double or null | Heat the fire sends up the stack now, BTU per hour: the Hot standing loss setting's extra over the boiler's own loss (0 at the default 100%, and with no hot fire). Not in `heatLossBtuPerHour` or `fireHeatBtuPerHour`. Host only. |
| `blowOffLbPerHour` | double or null | Steam lost at the safety valve now, lb per hour (its water is charged). Host only. |
| `firingRateLbPerSqFtHour` | double or null | Coal burned now per sq ft of grate per hour (the fire's limit is 150). Host only. |
| `evaporationLbPerLb` | double or null | Steam made per lb of coal burned now (`null` when nearly nothing is burned). Host only. |
| `indicatedHp` | double or null | Indicated horsepower now: the game's own pull times speed over 375, over 0.87. Host only (`null` on a client). |
| `steamLbPerIhpHour` | double or null | Steam per indicated hp-hour chosen for that work (pressure, cutoff, speed, superheat, cylinder cocks, throttle waste); a cutoff over 0.56 and slow running add to it, and `throttleWaste` multiplies it; a superheated engine's least-steam cutoff is 0.33 (saturated 0.40). Lb of steam per indicated hp-hour. `null` when not working or on a client. |
| `throttleWaste` | double or null | What the part-closed regulator costs this engine now, as a factor on `steamLbPerIhpHour` (already in it): exp(K (1 - r)^2) at the engine's own cutoff, r the regulator held at 0.60 and under (the tests stop there), K 1.3 saturated and 0.90 - 0.75 x cutoff superheated; 1 at full regulator, with the regulator closed (drifting), and for an engine the Auto Engineer drives the game's own way (Hook Up off), or a follower of one. At 0.60 regulator and under it is flat: about 1.23 saturated and 1.10 superheated at 0.40 cutoff. `null` when not working or on a client. |
| `waterBorrowedLb` | double or null | Water the fireman has let the glass drop by, lb (0 when none; a client reads the host's last write); `null` with fire states off. |
| `hookUpActive` | bool or null | Hook Up works this engine now: the Auto Engineer runs it, or it follows one in multiple unit. Host only (`null` on a client). |
| `dropDown` | double or null | How far the reverser is dropped toward the most pull, 0 (on the hook-up ladder) to 1; `null` when Hook Up isn't working the engine or on a client. |
| `falling` | bool | The pressure is falling: not rising, losing more than half a psi an hour, with pressure left (the Fire tab's rule). `false` with fire states off. |
| `psiPerMinute` | double or null | The pressure's rate of change, psi per game minute, signed (negative is falling): an average of each second's rate over about 10 game seconds, so a throttle change reads about 63% in 10 seconds and it doesn't flicker; a client reads the host's. `null` with fire states off. |
| `steamMaxLbPerHour` | double | The most steam the fire makes, lb per hour: the Grate limit setting times the grate area, through the evaporation curve; `null` with fire states off. Steam locomotives only. |
| `grateSqFt` | double | The grate area the mod uses, sq ft (its estimate, or `engines.json`). |
| `heatingSurfaceSqFt` | double | The heating surface the mod uses, sq ft: the evaporating part where the table has one (D-46, B-65 and P-43 differ from the game's totalHeatingSurface). |
| `boilerWaterLb` | double | The boiler's water, lb (9 lb a sq ft of heating surface unless given). |
| `boilerSteelLb` | double | The boiler's steel that follows its temperature, lb (15 lb a sq ft unless given). |
| `heatLossBtuPerHourF` | double | The boiler's loss coefficient, BTU per hour per F over the air. |
| `engineData` | string | Where the boiler's figures come from: `"estimate"`, `"table"` (the mod's own sourced table) or `"override"` (the player's `engines.json`). |
| `booster` | bool | Added in 1.9.3 (`api` stays 3, not in `changed`): a trailing truck booster is bought for this engine and the Booster setting is on, so it adds its pull below the cut-out speed. `false` for every other steam engine. |
| `boosterLb` | double or null | Added in 1.9.3: the booster's starting pull, lb (the shipped table's figure), whole pounds; it falls with speed and boiler pressure and is held to a quarter of its axle's load. `null` unless `booster` is `true`. |
| `boosterCutoutMph` | double or null | Added in 1.9.3: the speed above which the booster cuts out, mph (35; it cuts in at 21 or under and holds in to 35). `null` unless `booster` is `true`. |
| `boosterAxleLb` | double or null | Added in 1.9.3: the load on the booster's axle, lb; the booster never pulls more than a quarter of it before its wheels slip (adhesion cap = 0.25 x this). `null` unless `booster` is `true`. |

Each diesel entry (`kind` is `"diesel"`):

| Key | Type | Meaning |
| --- | --- | --- |
| `id` | string | The car id. |
| `name` | string | The car's display name. |
| `kind` | string | `"diesel"` |
| `engine` | string | `"running"` or `"shutDown"` (also an engine stopped with Rex's Tool Box's Stop; `stoppedBy` is then `null`). |
| `stoppedBy` | string or null | `"auto"` (auto start-stop), `"hand"` (a player), or `null` when running. |
| `autoStartStopHere` | bool | This engine's own auto start-stop switch: on unless a player turned it off (saved with the engine as `auto: false` in the mod's own key on the car; absent is on). |
| `fuelGal` | double | Fuel on board, gallons. |
| `fuelCapacityGal` | double or null | The fuel tank's capacity, gallons, the slot capacity the game's own loader uses; `null` when the engine has no slot for its fuel. Added in 0.4.2, `api` stays 2. |
| `fuelGalPerHour` | double | Fuel burned now, gallons per game hour (0 when shut down, or when `dieselIdleBurn` is off). |
| `fuelHoursLeft` | double or null | Game hours the fuel lasts at the last game hour's average use; `null` as for steam. |
| `heatLbPerHour` | double or null | Steam this engine's heated cars draw now, lb an hour (line loss included), 0 when it heats none. On every steam and diesel entry, added in 1.0.0; on a client it is the host's last write. |
| `heatedCars` | int | Cars this engine heats now. On every steam and diesel entry, added in 1.0.0. |
| `heatGalPerHour` | double or null | A diesel's steam generator, gallons of diesel an hour for those cars (10.4 gal for every 1,000 lb of steam), only while its prime mover runs. Diesel entries only, added in 1.0.0. |

### `designs` entries

Each value is an object. A steam design has all keys, a diesel only `kind`, `driverInches`, `fuelGalPerMile` and `fuelReferenceMph`. (`topSpeedMinMph` and `topSpeedMaxMph` were added within api 2.) Figures are at the settings in force, the same the Fire tab shows for a car of that design.

| Key | Type | Meaning |
| --- | --- | --- |
| `kind` | string | `"steam"` or `"diesel"`. |
| `maxSteamLbPerHour` | double or null | The most steam the fire makes at the Grate limit setting, lb/h (the Fire tab's Max steam). `null` when Fire states is off. |
| `boilerPsi` | double | Working boiler pressure, psi. |
| `superheated` | bool | The default for superheated: the player's data, the shipped table, the definition's own data, then the word in its name or description. A superheater the shop fitted is not part of a design. |
| `grateSqFt` | double | Grate area, sq ft. |
| `grateSource` | string | `"sourced"` (the player's file or the shipped table) or `"estimated"`. |
| `heatingSurfaceSqFt` | double | Heating surface, sq ft: the evaporating part where the shipped table has one (D-46, B-65 and P-43 differ from the game's totalHeatingSurface). |
| `heatingSurfaceSource` | string | `"sourced"` (the game's own figure, the player's file or the shipped table) or `"estimated"` (none authored). |
| `driverInches` | double or null | Driver diameter, inches: a steam engine's main driver wheelset, a diesel's wheel (`null` if not given). |
| `additionalDriverInches` | list | Steam only: the driver diameters of an articulated's other engine sets, in order (empty for any other engine). |
| `topSpeedMinMph` | double or null | Steam only: the least top speed the game gives an engine of this design, mph (the main driver's inches + 5). |
| `topSpeedMaxMph` | double or null | Steam only: the most, mph (the main driver's inches + 9). The game gives each engine a random whole step of 5 to 9 over its driver; a steam engine has no fixed top speed. |
| `waterGalPerMile` | double or null | Steam only, added in 1.0.0: the water a mile (gallons) at the settings in force, the engine pulling the load the game rates it for (its tractive effort at the speed, on a 2 percent grade) at 25 and 35 mph, the mean of the two. The same number prices the engine (below). `null` when the engine has no pull. |
| `coalLbPerMile` | double or null | Steam only, added in 1.0.0: the coal as fired, lb a mile, at that same load. An oil engine's is the coal its oil stands for. |
| `oilLoad` | string or null | Steam only, added in 1.0.0: the oil an oil-fired design burns, `null` for coal. |
| `oilGalPerMile` | double or null | Steam only, added in 1.0.0: an oil-fired design's gallons a mile at that load (`coalLbPerMile` over the oil's coal equivalent per gallon). |
| `convertToOilFee` | int or null | Steam only, added in 1.0.0: what the shop would charge to convert this coal engine to oil with the labor settings in force (`convertLaborPercent` of its price as this mod prices it, never under `convertLaborMinimum`); `null` when the library has no oil twin for it (0 is a free conversion). |
| `fuelGalPerMile` | double or null | Diesel only, added in 1.0.0: gallons a mile at full power at `fuelReferenceMph` (every horsepower the engine has, at 25 mph), the diesel model's own idle and load figures. |
| `fuelReferenceMph` | double | Diesel only, added in 1.0.0: the reference speed of `fuelGalPerMile`, 25. |

On a failure the answer is instead `{ "api": 3, "feed": "realistic-fuel-use", "error": "..." }`, where `error` is a string (also when no railroad is loaded, or when called off the main thread). The error text never carries a home folder or account name.

Example (shortened):

```json
{ "api": 3, "feed": "realistic-fuel-use", "enabled": true, "honestSteam": true, "fireStates": true,
  "dieselIdleBurn": true, "autoStartStop": true, "host": true,
  "restartSteamPercent": 15, "openCocksPercent": 15, "airLeakPercent": 0, "airLeaks": true, "platformFuel": true, "platformFuelGalPerMin": 100, "brakePipeLeakPsiMin": 1.2, "realAirPumps": true, "airPumpRate": 1.0, "joinMuReservoirs": true, "tieDownCars": true, "cylinderBleedPsiMin": 0.3, "dieselCompressorRpm": false, "minimumPressurePercent": 0,
  "grateLimit": 150, "bankedLevelPercent": 45, "hotStandingLossPercent": 100, "litRelightPercent": 70,
  "startingResistance": 25, "coolingLossPercent": 100,
  "changed": { "canMove": 2, "steamMakingLbPerHour": 2, "hoursToMove": 2, "relightCoalLb": 2, "autoStartStop": 3 },
  "locomotives": [
    { "id": "a1b2", "name": "BCR 205", "kind": "steam", "fire": "hot", "rising": false, "canMove": true,
      "pressurePsi": 175.0, "workingPsi": 175.0, "pullBasePsi": 175.0, "superheated": false, "hasTender": true,
      "coalLb": 11960.0, "waterGal": 4870.0, "coalCapacityLb": 16000.0, "waterCapacityGal": 8000.0, "coalLbPerHour": 586.3, "waterGalPerHour": 505.6,
      "coalHoursLeft": 20.4, "waterHoursLeft": 9.63, "steamUsingLbPerHour": 4210.0, "steamMakingLbPerHour": 4210.0,
      "hoursToFull": null, "hoursToMove": null, "relightCoalLb": 0.0, "relightHours": 0.0,
      "wakeAtSecond": null, "wakeDaily": false, "wakeNotLit": null },
    { "id": "c3d4", "name": "BCR 60", "kind": "diesel", "engine": "shutDown", "stoppedBy": "auto",
      "autoStartStopHere": true, "fuelGal": 640.0, "fuelCapacityGal": 1200.0, "fuelGalPerHour": 0.0, "fuelHoursLeft": null }
  ],
  "designs": {
    "rr/example-2-8-0": { "kind": "steam", "maxSteamLbPerHour": 11800.0, "boilerPsi": 190.0, "superheated": false,
      "grateSqFt": 41.3, "grateSource": "estimated", "heatingSurfaceSqFt": 2610.0, "heatingSurfaceSource": "sourced",
      "driverInches": 57.0, "additionalDriverInches": [] },
    "rr/example-gp": { "kind": "diesel", "driverInches": 40.0 }
  } }
```
