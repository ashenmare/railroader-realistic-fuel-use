// Realistic Steam and Fuel Use: the steam charging point for fireless engines (0.6.0), the steam heater car (1.1.0), and the F7B steam generator car (1.2.0).
//
// THE STEAM CHARGING POINT (0.6.0). modifyMap adds, at Sylva, one steam plant (an industry, data only) and one
// water column beside it that the mod turns into a steam spout when the game configures it (src/SteamCharger.cs). Nothing existing is changed: the script adds
// one map object and one industry, and only when the map is as the base map is (the segments Srhz and Sy7y with their nodes, the Sylva area, neither new id taken).
// If anything differs it adds nothing, with one warning.
//
// Where. Srhz is the 29.7 m lead of the paperboard mill's coal spur Sy7y, a dead end that carries the mill's coal hopper span pw1. The spout stands on the lead,
// 8 m from the spur end of Srhz (anchor Srhz|b|8), so a fireless engine charges on the lead and the hoppers still reach the spur behind it. The nearest buildings,
// the powerhouse props, are more than 40 m away, and the lead's switch is 21.7 m away.
//
// What it costs. The steam plant has its own coal unloader on the spur (the same stretch as the mill's pw1: each industry works only on cars waybilled to it, so
// sharing the track mixes no cars), which takes coal cars the way an engine service's coaling tower does (no automatic orders: waybill coal cars to it). A formula
// turns that coal into ashenmare/hp-steam at the ratio below, into a holder of five full charges, and the spout draws from the holder. The industry has no
// contract, so it always runs.
//
// The ratio. One pound of stored charge is one pound of steam let into the tank (the store's water grows by what the charge gives back, so pounds in equal pounds
// out), made at the tank's 350 psig from feed water. A stationary plant boiler is fired lightly, about 30 lb of steam per sq ft of grate per hour (a locomotive's
// grate is worked at 100 to 150), and this mod's own evaporation curve (src/Logic.cs Burn.Evap, Illinois 958 Table 25 with the as-fired factor 0.92) gives
// 0.92 x (8.43 - 0.00408 x 30) = 7.643 lb of steam per lb of coal there. So 1 lb of charge costs 1 / 7.643 = 0.1308 lb of coal, a full 8,997 lb charge about 1,177 lb.
// The formula runs at 108,000 lb of steam a day (twelve full charges, one every two hours of game time at normal speed) for 108,000 / 7.643 = 14,130.6 lb of coal a
// day, and only while the holder has room. The charging point fills at 10 lb a second (15 minutes a full charge, a setting), so a full holder of 45,000 lb (five charges)
// covers five charges back to back, and the plant then refills one charge in two hours. A day's output covers twelve charges, more than a tank can use in a day.

import json
import log

// THE STEAM HEATER CAR (1.1.0). modifyDefinitions clones the game's 1937 AAR 40ft Boxcar (rr/xm-1937-aar-40ft) with modifyAs, as Aux Fuel Cars clones its tank cars: no bundle and no model edit, so the
// clone is filed under the pack that owns its base and "./xm-1937-aar-40ft-boxcar" is the stock model. Info.json requires that pack and rr/car-styles, because Data.rl only sees definitions from packs
// ordered before it. Real basis: Great Northern's 40 ft express boxcar 2525, made Heater Car 9 in 1947.
// What the DLL reads (src/Heater.cs, frozen once shipped): the id, the car type, slot 0 water (4,000 gal), slot 1 diesel (500 gal). Saved loads are keyed by slot index.
//   Car type SG (steam generator): no CarTypeFilter of the base game's packs or map, of the game's freight prefixes (X H T F G) or of Aux Fuel Cars (the AX prefix) matches it, so no industry orders it, no
//   loader or unloader takes it and it is not a freight type (tools/cartypecheck.py proves it on the real files). Not XM, XM* or H*: those are ordered as revenue cars; not AX*: Aux Fuel Cars' own types.
//   Weight: weightEmpty 60,000 lb is an ESTIMATE: the base boxcar's 44,900 lb plus about 15,100 for four steel tanks, two generators and piping. The water and the diesel are real loads, so the game adds
//   their weight (Load.Pounds) to this; full, the car is about 96,900 lb. The one documented car, CN 15444 (43 ft 10 in, built new), is 97,000 lb light and 132,000 working.
//   Price: the car has no pricing rule of the game's own (EquipmentPricing prices locomotives and tenders; any other car sells at its authored basePrice). So: the boxcar's own $950, plus the game's own
//   tender rule for the water the car carries (EquipmentPricing.Capacity: $200 x (thousand gallons)^1.3 = $200 x 4^1.3 = $1,212.6, rounded to the step of 50 = $1,200) = $2,150. The generators and the
//   diesel tank have no rule and are not priced.
//   Empty when bought: a definition's defaultProperties are merged only into a ghost and a sandbox placement (TrainController.MergeDefaultAndCarProperties, called from ConsistPlacer's ghost and
//   HandlePlaceTrain), not into a car the shop creates (EquipmentPurchase.CarDescriptorsFromRequest gives it only "owned"), so no default load is set here: the tanks are filled at a stand or a stop.
//   Load targets: a station's loader fills a slot only through a LoadTarget component for that slot (CarLoadTargetLoader.LoadSlotFromCar), so the water slot has one at one end of the car and the diesel
//   slot one at the other, each 1 m in radius like Aux Fuel Cars' tank targets; the car goes under a water column or a diesel stand with its target at the spout.
let heaterId = "ashenmare/rfu-steam-heater-car"
// The game's X-type schemes for the base car (pack rr/car-styles), cloned for ours: [base, new id]. The Customize window offers paint only when a style applies by carTypeFilter or by naming the car in
// carIdentifiers (CarStyleSelector.OfferedStyles); ours is not an X type, so each clone names it.
let heaterStyles = [
    ["rr/style-oxide-red", "ashenmare/style-rfu-heater-oxide-red"],
    ["rr/style-muddy-brown", "ashenmare/style-rfu-heater-muddy-brown"],
    ["rr/style-mineral-red", "ashenmare/style-rfu-heater-mineral-red"],
    ["rr/style-tuscan", "ashenmare/style-rfu-heater-tuscan"],
    ["rr/style-dark-brown", "ashenmare/style-rfu-heater-dark-brown"],
    ["rr/style-oxide-brown-red", "ashenmare/style-rfu-heater-oxide-brown-red"]
]

func heaterTarget(slot, name, z) {
    return {
        "kind": "LoadTarget",
        "radius": 1.0,
        "slotIndex": slot,
        "name": name,
        "transform": { "position": [0.0, 2.0, z], "rotation": [0.0, 0.0, 0.0, 1.0], "scale": [1.0, 1.0, 1.0] },
        "enabled": true
    }
}

// THE F7B STEAM GENERATOR CAR (1.2.0). A second heater car, sold in the shop beside the boxcar one: the game's EMD F7B (rr/ld-f7b, the pack rr/ld-f7) made a plain Car with modifyAs, as the boxcar was, so the
// clone is filed under the F7B's pack and "./emd-f7b", the trucks and the paint maps are the stock assets (dig notes/f7b-heater-conversion-2026-11-23). Not a conversion of an engine: its own car, bought and sold.
// Real precedent: Amtrak's HC 12, an ex Great Northern F7B made a steam generator car, and the D&RGW's 252 and 253, ex PB-1 B units.
//   Kind Car, car type SG (the same type as the boxcar's, so Heater.cs and the shared heat code take it by id): a type starting with L would make the game treat it as a locomotive (CarType.IsLocomotive).
//   The locomotive fields are removed. The two diesel exhausts and the compressor are removed: the exhaust's particle controller and the engine sound player look for a locomotive above them and throw on a Car.
//   Load slots: 0 is the F7B's own rr/diesel-fuel 1,200 gal with its own LoadTarget (the stock "loadtarget"), 1 is rr/water 1,800 gal (the F7B manual's tank sizes) with a second LoadTarget. Saved loads are keyed by slot.
//   Weight: weightEmpty 165,000 lb is an ESTIMATE (the F7B is listed at 230,000 lb; the engine, generator and traction motors come out, the hull, trucks and tanks stay). The game adds the loads: 1,200 gal of
//   diesel is 9,304 lb and 1,800 gal of water 15,015 lb, so full the car is about 189,300 lb.
//   Price: authored, $3,000 (owner 11-24: "they would be just salvage units converted", a bit more than the boxcar for being
//   nicer). The game prices only locomotives and tenders by rule; the stock F7B computes $32,700, the boxcar heater is $2,150.
let f7bId = "ashenmare/rfu-f7b-steam-generator-car"
// The game's eight F7B schemes (pack rr/ld-f7), cloned to name our car: [base, new id].
let f7bStyles = [
    ["rr/ld-f7b-gn-empire", "ashenmare/style-rfu-f7b-sg-gn-empire"],
    ["rr/ld-f7b-sou-tuxedo", "ashenmare/style-rfu-f7b-sg-sou-tuxedo"],
    ["rr/ld-f7b-atsf-warbonnet", "ashenmare/style-rfu-f7b-sg-atsf-warbonnet"],
    ["rr/ld-f7b-clinchfield", "ashenmare/style-rfu-f7b-sg-clinchfield"],
    ["rr/ld-f7b-cnw", "ashenmare/style-rfu-f7b-sg-cnw"],
    ["rr/ld-f7b-sp-black-widow", "ashenmare/style-rfu-f7b-sg-sp-black-widow"],
    ["rr/ld-f7b-prr-5stripe", "ashenmare/style-rfu-f7b-sg-prr-5stripe"],
    ["rr/ld-f7b-bm-minuteman", "ashenmare/style-rfu-f7b-sg-bm-minuteman"]
]
// What an F7B has as a locomotive and a Car does not
let f7bLocoFields = ["startingTractiveEffort", "numMotors", "gearRatio", "wheelDiameterIn", "maxHorsepower", "maxSpeedMph", "notchRpm", "maxVoltage", "motorContinuousAmps"]
let f7bLocoParts = ["compressor", "dieselexhaust-front", "dieselexhaust-rear"]

func f7bDefinition(obj) {
    obj["metadata"]["name"] = "F7B Steam Generator Car"
    obj["metadata"]["description"] = "An F7B hull with two steam generators and no engine. Heats the passenger cars behind it. Carries its own water and diesel."
    var def = obj["definition"]
    def["kind"] = "Car"
    // explicit: a mod that runs before this one (Locomotive Gearing) hides the stock F7B with visibleInPlacer false, and modifyAs would copy that
    def["visibleInPlacer"] = true
    for key in f7bLocoFields { def.remove(key) }
    for key in f7bLocoParts { def["components"].remove(key) }
    def["carType"] = "SG"
    def["weightEmpty"] = 165000
    def["basePrice"] = 3000
    def["builderPhoto"] = "rr/ld-f7b--bp0"
    def["loadSlots"] = [
        { "maximumCapacity": 1200.0, "loadUnits": "Gallons", "requiredLoadIdentifier": "rr/diesel-fuel" },
        { "maximumCapacity": 1800.0, "loadUnits": "Gallons", "requiredLoadIdentifier": "rr/water" }
    ]
    def["components"]["rfu-water-loadtarget"] = heaterTarget(1, "Heater Water LoadTarget", 3.0)
}

func modifyDefinitions(context) {
    context.modifyAs("rr/xm-1937-aar-40ft", heaterId, (obj) => {
        obj["metadata"]["name"] = "Steam Heater Car (40ft)"
        obj["metadata"]["description"] = "Two steam generators heat the passenger cars behind it. Carries its own water and diesel."
        // explicit: another mod hiding the stock boxcar must not hide this car
        obj["definition"]["visibleInPlacer"] = true
        obj["definition"]["carType"] = "SG"
        obj["definition"]["weightEmpty"] = 60000
        obj["definition"]["basePrice"] = 2150
        obj["definition"]["builderPhoto"] = "rr/xm-1937-aar-40ft--bp0"
        obj["definition"]["loadSlots"] = [
            { "maximumCapacity": 4000.0, "loadUnits": "Gallons", "requiredLoadIdentifier": "rr/water" },
            { "maximumCapacity": 500.0, "loadUnits": "Gallons", "requiredLoadIdentifier": "rr/diesel-fuel" }
        ]
        obj["definition"]["components"]["rfu-water-loadtarget"] = heaterTarget(0, "Heater Water LoadTarget", 2.5)
        obj["definition"]["components"]["rfu-fuel-loadtarget"] = heaterTarget(1, "Heater Diesel LoadTarget", -2.5)
    })
    context.modifyAs("rr/ld-f7b", f7bId, f7bDefinition)
    for pair in f7bStyles {
        context.modifyAs(pair[0], pair[1], (obj) => {
            obj["definition"]["carIdentifiers"] = [f7bId]
        })
    }
    for pair in heaterStyles {
        context.modifyAs(pair[0], pair[1], (obj) => {
            obj["definition"]["carTypeFilter"] = ""
            obj["definition"]["carIdentifiers"] = [heaterId]
        })
    }
}

let objectId = "rfu-steam-charge"
let industryId = "sylva-steam-plant"

// "" when the map is as expected, else the first thing that is not.
func problem(data) {
    if !data.has("graph") || !data["graph"].has("segments") { return "no track graph" }
    var segs = data["graph"]["segments"]
    if !segs.has("Srhz") || !segs.has("Sy7y") { return "the lead Srhz or the spur Sy7y is missing" }
    if segs["Srhz"]["a"] != "Nq6u" || segs["Srhz"]["b"] != "N2ns" || segs["Sy7y"]["a"] != "N2ns" { return "the lead and the spur are not joined as in the base map" }
    if !data.has("ops") || !data["ops"].has("areas") || !data["ops"]["areas"].has("sylva") || !data["ops"]["areas"]["sylva"].has("industries") { return "no sylva area" }
    if !data["ops"]["areas"]["sylva"]["industries"].has("sylva-paperboard") { return "no Sylva Paperboard" }
    if data["ops"]["areas"]["sylva"]["industries"].has(industryId) { return "the industry id is taken" }
    if !data.has("objects") || data["objects"].has(objectId) { return "no objects, or the map object id is taken" }
    return ""
}

func modifyMap(map) {
    var patch = json.load("Data/Map.json")
    map.modify((data) => {
        var why = problem(data)
        if why != "" {
            log.warning("[realistic-fuel-use] the steam charging point was not added (\(why))")
            return
        }
        data["objects"][objectId] = patch["objects"][objectId]
        data["ops"]["areas"]["sylva"]["industries"][industryId] = patch["ops"]["areas"]["sylva"]["industries"][industryId]
        log.info("[realistic-fuel-use] the steam charging point is on the Sylva Paperboard lead")
    })
}
