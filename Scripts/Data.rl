// Realistic Steam and Fuel Use: the steam charging point for fireless engines, the two steam heater cars (boxcar and baggage), and the F7B steam generator car.
//
// THE STEAM CHARGING POINTS. Sylva's is described here; Whittier's, Bryson's and Gov Island's (1.9.4) and Andrews' (1.9.9) further down, above their code.
// modifyMap adds, at Sylva, one steam plant (an industry, data only) and one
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

// THE STEAM HEATER CAR. modifyDefinitions clones the game's 1937 AAR 40ft Boxcar (rr/xm-1937-aar-40ft) with modifyAs, as Aux Fuel Cars clones its tank cars: no bundle and no model edit, so the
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

// THE F7B STEAM GENERATOR CAR. A second heater car, sold in the shop beside the boxcar one: the game's EMD F7B (rr/ld-f7b, the pack rr/ld-f7) made a plain Car with modifyAs, as the boxcar was, so the
// clone is filed under the F7B's pack and "./emd-f7b", the trucks and the paint maps are the stock assets. Not a conversion of an engine: its own car, bought and sold.
// Real precedent: Amtrak's HC 12, an ex Great Northern F7B made a steam generator car, and the D&RGW's 252 and 253, ex PB-1 B units.
//   Kind Car, car type SG (the same type as the boxcar's, so Heater.cs and the shared heat code take it by id): a type starting with L would make the game treat it as a locomotive (CarType.IsLocomotive).
//   The locomotive fields are removed. The two diesel exhausts and the compressor are removed: the exhaust's particle controller and the engine sound player look for a locomotive above them and throw on a Car.
//   Load slots: 0 is the F7B's own rr/diesel-fuel 1,200 gal with its own LoadTarget (the stock "loadtarget"), 1 is rr/water 1,800 gal (the F7B manual's tank sizes) with a second LoadTarget. Saved loads are keyed by slot.
//   Weight: weightEmpty 165,000 lb is an ESTIMATE (the F7B is listed at 230,000 lb; the engine, generator and traction motors come out, the hull, trucks and tanks stay). The game adds the loads: 1,200 gal of
//   diesel is 9,304 lb and 1,800 gal of water 15,015 lb, so full the car is about 189,300 lb.
//   Price: authored, $3,000 (these are salvage units converted, so a bit more than the boxcar for being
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
    obj["metadata"]["description"] = "An F7B hull with two steam generators and no engine. Heats the passenger cars in its train. Carries its own water and diesel."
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

// THE BAGGAGE STEAM HEATER CAR. A third car of the same kind, to match a passenger train: the game's baggage car (rr/cbs-baggage01, pack rr/cbs-baggage01, required by Info.json) made a heater car with
// modifyAs, as the boxcar was, so the clone is filed under the baggage car's pack and "./baggage01", the trucks, the bag racks, the six doors and the lettering are the stock ones.
//   Car type SG, the boxcar's: a CBS type would be ordered for mail. Slot 0 water (4,000 gal), slot 1 diesel (500 gal), the boxcar's order, frozen once shipped. The stock mail slot is replaced,
//   not added to. The stock definition has no component that belongs to the mail load (no LoadTarget, no load model), so none is removed.
//   Weight: weightEmpty 75,000 lb is an ESTIMATE: about the stock 60,000 lb plus the same 15,100 lb of tanks, generators and piping as the boxcar's.
//   Price: $4,700, the boxcar's sum on this car: the $3,500 Passenger Classes sells the stock baggage car for (its src/Logic.cs, BaggagePrice) plus the game's tender rule for 4,000 gal of water, $1,200. The boxcar's $2,150 is
//   its own $950 plus the same $1,200. That puts it over the F7B car's $3,000. The stock price is 0, and the shop does not sell a car priced 0.
//   Load targets: as the boxcar's, one either side of the middle of the 18 m car.
//   Paint: the game's car-styles schemes that name CBS cars, cloned to name ours (the car is no longer a CBS, so their filter would not offer them).
let baggageId = "ashenmare/rfu-baggage-steam-heater-car"
let baggageStyles = [
    ["rr/style-heavyweight-green", "ashenmare/style-rfu-baggage-heater-heavyweight-green"],
    ["rr/style-pullman-green", "ashenmare/style-rfu-baggage-heater-pullman-green"],
    ["rr/style-pullman-green-alt", "ashenmare/style-rfu-baggage-heater-pullman-green-alt"],
    ["rr/style-passenger-maroon", "ashenmare/style-rfu-baggage-heater-passenger-maroon"],
    ["rr/style-prr-tuscan", "ashenmare/style-rfu-baggage-heater-prr-tuscan"],
    ["rr/style-sou-green", "ashenmare/style-rfu-baggage-heater-sou-green"],
    ["rr/style-bo-blue", "ashenmare/style-rfu-baggage-heater-bo-blue"]
]

func baggageDefinition(obj) {
    obj["metadata"]["name"] = "Steam Heater Car (Baggage)"
    obj["metadata"]["description"] = "Two steam generators heat the passenger cars in its train. Carries its own water and diesel."
    var def = obj["definition"]
    // explicit: another mod hiding the stock baggage car must not hide this car
    def["visibleInPlacer"] = true
    def["carType"] = "SG"
    def["weightEmpty"] = 75000
    def["basePrice"] = 4700
    def["builderPhoto"] = "rr/cbs-baggage01--bp0"
    def["loadSlots"] = [
        { "maximumCapacity": 4000.0, "loadUnits": "Gallons", "requiredLoadIdentifier": "rr/water" },
        { "maximumCapacity": 500.0, "loadUnits": "Gallons", "requiredLoadIdentifier": "rr/diesel-fuel" }
    ]
    def["components"]["rfu-water-loadtarget"] = heaterTarget(0, "Heater Water LoadTarget", 3.0)
    def["components"]["rfu-fuel-loadtarget"] = heaterTarget(1, "Heater Diesel LoadTarget", -3.0)
}

func modifyDefinitions(context) {
    context.modifyAs("rr/xm-1937-aar-40ft", heaterId, (obj) => {
        obj["metadata"]["name"] = "Steam Heater Car (40ft)"
        obj["metadata"]["description"] = "Two steam generators heat the passenger cars in its train. Carries its own water and diesel."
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
    // the baggage car last: if another mod takes away its base car or one of its schemes, the script stops here with the older cars and their paint already made
    context.modifyAs("rr/cbs-baggage01", baggageId, baggageDefinition)
    for pair in baggageStyles {
        context.modifyAs(pair[0], pair[1], (obj) => {
            obj["definition"]["carTypeFilter"] = ""
            obj["definition"]["carIdentifiers"] = [baggageId]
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

// THE OTHER CHARGING POINTS (1.9.4): Whittier, Bryson and Gov Island, from Data/SteamPoints.json. Each is one water column (src/SteamCharger.cs makes it a steam spout by its id) and
// its steam, checked against the map before anything is added, each by itself: a site whose track or industry is not as listed adds nothing, with one warning, and the others still go in.
// Nothing existing is moved or removed. A site of another mod's works is skipped without a word when that mod is not there.
//
// Where the column stands. The water column's post is 3 m to one side of its track (the prefab's own offset): the right of the direction from the anchor's named end with the angle -90,
// the left with 90. Each spot is chosen so that side is open ground.
//
// Whittier Saw Mill. On the lead to the mill's lumber track SO1, on the 10.4 m piece Sx8e between the lead's curve (Sq42) and the lumber track (Sznu), 34.7 m in from the switch Ndk9
// (the game's fouling distance there is 26 m). The post stands on the north side, away from the other mill tracks (7.9 m to the nearest, on the other side). Nothing here is touched by the
// Whittier Saw Mill Yard mod, so the same spot serves with it and without it; with it the mill's SO1 span begins 7 m past the spout. Its own steam plant (an industry, like Sylva's) takes
// coal cars waybilled to it on the mill's stock SO1 stretch.
//
// Bryson, without the Bryson Steam Electric Plant mod. At the engine service, on the turntable lead that carries the water tower and the coaling tower (Segn), 15 m out from the
// turntable and 34 m short of the water tower. The post stands on the north side, 24 m from the nearest building (the linemen's tool shed) and 14 m from the other turntable lead.
// Its own steam plant takes coal cars waybilled to it on the coaling tower's own stretch (S83r).
//
// Bryson, with that mod (its industry bryson-power is in the map). At the plant's engine terminal, on engine track 1 (pp-PE-E1E) 42.5 m in from the terminal's switch (fouling 35 m),
// level with the water tower that stands on the far side of track 2, and 7.5 m short of the two stall engine house. The post stands on the east side, open ground. The steam plant
// is its own industry, bryson-steam-plant, the same id as the engine service's (so a save keeps its pile if the plant mod is added or removed), and not a part of the plant's own
// industry: its own coal unloader stands on the stretch of the plant's coal trestle (the plant's span "coal", pp-K0-K1), which takes coal cars waybilled to it, the plant's own
// unloader takes only those waybilled to the plant (IndustryComponent.cs:238-245), and the plant's contract, coal pile and orders are not ours.
//
// Gov Island Steel Works (when its industry gov-island-steel is in the map). At the works' engine terminal, on engine track 1 (gis-e1a-e1E) 17 m in from its end, behind the engine
// house (8.6 m clear of it) and beside the water tower that stands on the far side of track 2. The post stands on the east side, open ground. Its own steam plant, gov-island-steam-plant,
// is an industry of its own as well, with its coal unloader on the stretch of the works' coal span (gis-co2-coalE to gis-coalE-coalX) and taking rr/coal waybilled to it. In both works
// the works' own industry comes out of this script as it went in.
// Andrews, Snowbird Paper Products (1.9.9, the base game's andrews-paper). The mill's coal hoppers are its span snowbird-paper-pw1: the last 3.6 m of the diverging leg Sghm and all of the dead end Si41 beside the
// powerhouse. No water column fits on that stretch: the span begins 30.6 m from its switch Nq8l whose fouling distance is 29 m, Si41 is unloading span for its whole length, and beside Si41 the powerhouse's measured box
// begins 2.8 to 3.1 m from the track on one side while the through track Sgea runs 4.8 m away on the other (a post 3 m out stands in the building or 1.8 m from Sgea). So the column stands on Sgea, 44 m from its upper end
// (Nn38), abreast of the powerhouse, 11.5 m of track clear of the fouling distance of the switch N1v2 beyond Sgea's lower end and 33 m clear of that of Nq8l; the post is on the open side, away from the powerhouse (the right of
// the direction from Nn38, the angle -90), 7.9 m from Si41 and 10.9 m from the powerhouse's box. Sgea is the lead to the mill's pulp loading tracks, so an engine charging there stands on that lead. Its own steam plant,
// andrews-steam-plant, has its coal unloader on the mill's own coal stretch (the same two points as the mill's span, which millProblem checks) and takes coal cars waybilled to it; the mill's own coal pile and orders
// are not ours, and the mill's industry comes out of this script as it went in.
let pointsFile = "Data/SteamPoints.json"
// "" when every listed segment is there between its listed nodes ("" for an end that is not checked), else the first that is not: rows of [segment, a, b]
func trackProblem(data, rows) {
    if !data.has("graph") || !data["graph"].has("segments") { return "no track graph" }
    var segs = data["graph"]["segments"]
    for r in rows {
        if !segs.has(r[0]) { return "the track \(r[0]) is missing" }
        if r[1] != "" && segs[r[0]]["a"] != r[1] { return "the track \(r[0]) is not joined as expected" }
        if r[2] != "" && segs[r[0]]["b"] != r[2] { return "the track \(r[0]) is not joined as expected" }
    }
    return ""
}

func hasIndustry(data, area, id) {
    return data.has("ops") && data["ops"].has("areas") && data["ops"]["areas"].has(area) && data["ops"]["areas"][area].has("industries") && data["ops"]["areas"][area]["industries"].has(id)
}

// A point with its own steam plant (Whittier, the Bryson engine service): "" when it can go in, else why not
func ownProblem(data, rows, area, neighbor, newIndustry, newObject) {
    var t = trackProblem(data, rows)
    if t != "" { return t }
    if !hasIndustry(data, area, neighbor) { return "no \(neighbor)" }
    if data["ops"]["areas"][area]["industries"].has(newIndustry) { return "the industry id is taken" }
    if !data.has("objects") || data["objects"].has(newObject) { return "no objects, or the map object id is taken" }
    return ""
}

// A point in another mod's works (the Bryson plant, Gov Island): the plain own-plant checks, and the works' own coal stretch must be the one this point's coal unloader is given
// (the span "coal" of the works' industry, two points), so the plant stands on the stretch the works use and nowhere else.
func worksProblem(data, rows, area, works, site, newIndustry, newObject) {
    var why = ownProblem(data, rows, area, works, newIndustry, newObject)
    if why != "" { return why }
    var ind = data["ops"]["areas"][area]["industries"][works]
    if !ind.has("trackSpans") || !ind["trackSpans"].has("coal") { return "the works has no coal stretch" }
    var have = ind["trackSpans"]["coal"]
    var want = site["industry"]["trackSpans"]["coal"]
    if have.count != 2 || have[0] != want[0] || have[1] != want[1] { return "the works' coal stretch is not as expected" }
    return ""
}

// A point at a mill whose coal stretch is a span of its own (Andrews): the mill's span of that name must be the one this point's coal unloader is given, point for point
func millProblem(data, area, mill, spanName, site) {
    var ind = data["ops"]["areas"][area]["industries"][mill]
    if !ind.has("trackSpans") || !ind["trackSpans"].has(spanName) { return "the mill has no coal stretch" }
    var have = ind["trackSpans"][spanName]
    var want = site["industry"]["trackSpans"]["coal"]
    if have.count != 2 || want[0] != have[0] || want[1] != have[1] { return "the mill's coal stretch is not as expected" }
    return ""
}

func addOwn(data, site, area, newIndustry, newObject) {
    data["objects"][newObject] = site["object"]
    data["ops"]["areas"][area]["industries"][newIndustry] = site["industry"]
}

func addWhittier(data, sites) {
    var id = "\(objectId)-whittier"
    var why = ownProblem(data, [["Sx8e", "Nzub", "Nw7j"], ["Sq42", "Nw7j", "Ndk9"], ["Sznu", "Niu5c", "Nzub"], ["Suixh", "Niu5c", ""]], "whittier", "whittier-sawmill", "whittier-steam-plant", id)
    if why != "" {
        log.warning("[realistic-fuel-use] the Whittier steam charging point was not added (\(why))")
        return
    }
    addOwn(data, sites["whittier"], "whittier", "whittier-steam-plant", id)
    log.info("[realistic-fuel-use] a steam charging point is on the Whittier Saw Mill lead")
}

func addBryson(data, sites) {
    var id = "\(objectId)-bryson"
    if hasIndustry(data, "bryson", "bryson-power") {
        var why = worksProblem(data, [["pp-PE-E1E", "pp-PE", "pp-E1E"], ["pp-PE-E20", "pp-PE", ""], ["pp-K0-K1", "pp-K0", "pp-K3"]], "bryson", "bryson-power", sites["bryson-plant"], "bryson-steam-plant", id)
        if why != "" {
            log.warning("[realistic-fuel-use] the Bryson steam charging point was not added at the power plant (\(why))")
            return
        }
        addOwn(data, sites["bryson-plant"], "bryson", "bryson-steam-plant", id)
        log.info("[realistic-fuel-use] a steam charging point is at the Bryson Steam Electric Plant's engine terminal, with its own steam plant")
        return
    }
    var why = ownProblem(data, [["Segn", "Nhfc", "Nmqo"], ["S83r", "Njjg", "Nv6n"]], "bryson", "bryson-roundhouse-ops", "bryson-steam-plant", id)
    if why != "" {
        log.warning("[realistic-fuel-use] the Bryson steam charging point was not added (\(why))")
        return
    }
    addOwn(data, sites["bryson-shop"], "bryson", "bryson-steam-plant", id)
    log.info("[realistic-fuel-use] a steam charging point is at the Bryson engine service")
}

func addGovIsland(data, sites) {
    if !hasIndustry(data, "gov-island", "gov-island-steel") { return }
    var id = "\(objectId)-gov-island"
    var why = worksProblem(data, [["gis-e1a-e1E", "gis-e1a", "gis-e1E"], ["gis-e2a-e2E", "gis-e2a", ""], ["gis-co2-coalE", "gis-co2", "gis-coalE"], ["gis-coalE-coalX", "gis-coalE", "gis-coalX"]], "gov-island", "gov-island-steel", sites["gov-island"], "gov-island-steam-plant", id)
    if why != "" {
        log.warning("[realistic-fuel-use] the Gov Island steam charging point was not added (\(why))")
        return
    }
    addOwn(data, sites["gov-island"], "gov-island", "gov-island-steam-plant", id)
    log.info("[realistic-fuel-use] a steam charging point is at the Gov Island Steel Works' engine terminal, with its own steam plant")
}

func addAndrews(data, sites) {
    var id = "\(objectId)-andrews"
    var why = ownProblem(data, [["Sgea", "Nn38", "N22l"], ["Sh3r", "Nq8l", "Nn38"], ["Sxg2", "N22l", "N1v2"], ["Sghm", "Nq8l", "Nibg"], ["Si41", "Nibg", "Nr7o"]], "andrews", "andrews-paper", "andrews-steam-plant", id)
    if why == "" { why = millProblem(data, "andrews", "andrews-paper", "snowbird-paper-pw1", sites["andrews"]) }
    if why != "" {
        log.warning("[realistic-fuel-use] the Andrews steam charging point was not added (\(why))")
        return
    }
    addOwn(data, sites["andrews"], "andrews", "andrews-steam-plant", id)
    log.info("[realistic-fuel-use] a steam charging point is at the Snowbird Paper Products mill at Andrews, with its own steam plant")
}

func addSylva(data, patch) {
    var why = problem(data)
    if why != "" {
        log.warning("[realistic-fuel-use] the steam charging point was not added (\(why))")
        return
    }
    data["objects"][objectId] = patch["objects"][objectId]
    data["ops"]["areas"]["sylva"]["industries"][industryId] = patch["ops"]["areas"]["sylva"]["industries"][industryId]
    log.info("[realistic-fuel-use] the steam charging point is on the Sylva Paperboard lead")
}

// PER-SITE SWITCHES (1.10.0). Preferences > Mods has one switch per charging point, saved in the mod's own settings.json, which sits in this pack's folder and so can be read here (json.load reads
// any file inside the pack, the same call that reads Data/SteamPoints.json). A key that is there is obeyed: the site is off when it says false (the bool false, "false" in any case, or 0, with the
// key in any case, the way the mod's own read takes a bool) and on with any other value. No settings.json at all (json.load's own error names json.load): every site off, a new player; the mod
// writes that file, every key false, when it first loads, which is before any map loads (src/Main.cs LoadSettings). A file that lacks a key (an older version's) or will not read: that site is on,
// except Whittier, which is off until switched on (most players have a mod that changes the sawmill). The script runs at every map load, so a change applies at the next world load. A skipped site
// adds nothing, so the map there is the game's. With every site skipped the map is not touched at all.
let siteKeys = ["steamSylva", "steamWhittier", "steamBryson", "steamGovIsland", "steamAndrews"]
let siteNames = ["Sylva", "Whittier", "Bryson", "Gov Island", "Andrews"]

func isOffValue(v) {
    if v == 0 { return true }
    return "\(v)".toLowerCase() == "false"
}

// the keys of siteKeys that are off, as a dictionary key -> true
func offSites() {
    var off = {}
    var there = {}
    try {
        let s = json.load("settings.json")
        for k in s.keys() {
            let low = k.toLowerCase()
            for key in siteKeys {
                if low == key.toLowerCase() {
                    there[key] = true
                    if isOffValue(s[k]) { off[key] = true }
                }
            }
        }
    } catch err {
        if "\(err)".startsWith("json.load") { return {"steamSylva": true, "steamWhittier": true, "steamBryson": true, "steamGovIsland": true, "steamAndrews": true} }
        return {"steamWhittier": true}
    }
    if !there.has("steamWhittier") { off["steamWhittier"] = true }
    return off
}

func modifyMap(map) {
    let off = offSites()
    var skipped = []
    var kept = 0
    var i = 0
    for key in siteKeys {
        if off.has(key) { skipped.add(siteNames[i]) } else { kept = kept + 1 }
        i = i + 1
    }
    if skipped.count > 0 {
        log.info("[realistic-fuel-use] steam charging points switched off in the settings: \(skipped.join(", "))")
    }
    if kept == 0 { return }
    var patch = json.load("Data/Map.json")
    var sites = json.load(pointsFile)
    map.modify((data) => {
        if !off.has("steamSylva") { addSylva(data, patch) }
        if !off.has("steamWhittier") { addWhittier(data, sites) }
        if !off.has("steamBryson") { addBryson(data, sites) }
        if !off.has("steamGovIsland") { addGovIsland(data, sites) }
        if !off.has("steamAndrews") { addAndrews(data, sites) }
    })
}
