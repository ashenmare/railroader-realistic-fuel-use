# Realistic Steam and Fuel Use

**Nexus Mods** https://www.nexusmods.com/railroader/mods/2184

This is the source of Realistic Steam and Fuel Use 1.12.2. The ready-made zip is on the Nexus page.

Steam engines burn coal and water for the work they do, and each keeps one heat balance: the fire, the steam used, the
boiler's loss and its store of hot water, so the pressure rises and falls as it would. Fires can be banked or let go out.
The Auto Engineer and its fireman work the engine as a crew would: a gentle start, the reverser hooked up with speed and
dropped on a hill, the fire pushed to recover, the water glass borrowed from on a hard pull. Diesels burn fuel at idle and can be shut down. A Fire tab (steam) or Engine tab (diesel) in the car window shows
the boiler pressure, the rates and how long the fuel lasts. The Engine House, a window on the top toolbar, lists every engine at once.

STEAM: HONEST RATES

The base game charges water by how much steam the cylinders admit (cutoff x speed), with a floor that charges a fifth of
full steam even at a cracked throttle. That makes light running two to five times too thirsty, and slow heavy pulls too
cheap on coal, and a standing engine burns nothing. This mod charges by the power the engine actually makes:
- Rail power is the game's own tractive effort times speed. Indicated power is that over 0.87 (the game's own machine
  efficiency, and the Illinois tests' 0.866).
- Steam per indicated horsepower-hour comes from boiler pressure (Goss, Purdue 1907: 29.1 lb at 120 psi to 24.7 at
  240 psi, scaled up 8% toward the Illinois road tests), with a small correction for cutoff and speed fitted to the
  Illinois 2-8-0 tests. Superheated engines use 0.75 of that. Goss (1910) found 0.85 for steam superheated about 150 F and said the
  saving grows with the superheat; service engines ran about 200 F. Nine superheated tests set against saturated tests of the same
  plant, speed and cutoff (the Pennsylvania Railroad's H8sb over H6a and K-29 over E2a, tested at Altoona) give 0.72 to 0.77, and the 20.8 lb an
  indicated horsepower-hour that designers sized superheated boilers with (Mr. Cole, Railway Age 1928, about 200 psi and 200 F)
  is 27.75 lb at 200 psi times 0.75. The saving is not lower, because the Lima A-1's road test (Type E superheater, 240 psi) read
  20.16 lb and a 1917 engine does not beat it. Until 1.9.0 it was 0.85, which read 10% to 18% high on those pairs.
- The cutoff that uses the least steam depends on superheat. A saturated engine's is 40% (the Illinois 2-8-0; every
  saturated test at hand fits 30 to 40% about equally, so it stays). A superheated engine's is 33%: the Pennsylvania
  Railroad's tests of two superheated piston-valve engines (a 2-8-0, class H8sb, and a Pacific, class K-29) put it near 30%,
  a simulation of the cylinders (the steam cycle stroke by stroke, with valve gear, wall condensation and leakage) near
  35%, and 33% sits inside both. Shorter cutoffs cost more steeply than longer ones: about 4% more at 25%, 10% at 20%,
  19% at 15%, and under 1% at 40%. No piston-valve test ran shorter than 20%, so the 15% figure is the curve carried on
  (Goss's slide-valve engine agrees in size).
- Slow running costs more steam per horsepower: a fixed loss each hour (cylinder walls, leakage) spread over less
  work. Against the same engine at 30 mph, a superheated engine uses 15% more at 10 mph and 2% less at 40; a saturated one
  9% more at 10 mph. The H8sb tests give 24% more at 7 mph (superheated), the 1904 B1 and H6a tests 14% to 18% (saturated);
  below 7 mph there is no test, and the simulation alone says twice the steam at 2 mph. The rate is held at its 2 mph figure
  under 2 mph (the steam drawn there is that rate times a work that falls to nothing at a stand, so it stays small).
- One more correction to that rate. A cutoff over 56% costs more: the Pennsylvania Railroad's 1914 tests of a superheated
  2-8-0 (class H8sb) show about 4% more at 65%, 11% at 75% and 19% at the full-gear 85%. It rests on one engine's tests.
- Throttling costs steam at every cutoff. A part-closed regulator costs steam per horsepower: saturated, x exp(1.3 (1 - r)^2)
  at any cutoff; superheated, x exp((0.90 - 0.75 c) (1 - r)^2) at cutoff c; r is the regulator opening, held at 0.60 and
  under: the tests behind it go down to a regulator of 0.60 (Goss, 1907) and about 0.67 (Illinois, 1904), so below 0.60
  the cost stays flat at its 0.60 value (23% more for a saturated engine; for a superheated one 10% at 40% cutoff, 12%
  at the 20% floor, 4% in full gear) and is not extrapolated. At 0.80 regulator that is 5% more steam for a saturated engine, 2% for a superheated one at 40% cutoff.
  At full regulator, or with the regulator closed (drifting, the game uses no steam), it
  costs nothing. The cylinder simulation finds light work costs about 20% more per horsepower whichever lever does it,
  the reverser or the regulator, so the regulator is no longer free at the floor of the practice the railroads' master
  mechanics recommended in 1916 (full regulator and the reverser down to 25% cutoff, 20% here with superheated steam; below
  that the regulator). The Auto Engineer drives by it, so above the floor it pays under 3%, and light running pays the
  throttle's flat cost, 23% more steam for a saturated engine and 12% for a superheated one (the simulation finds about 20%); a player on the wrong lever pays a little more.
  With Hook Up off the Auto Engineer drives the game's own way (the regulator is its notch, a long cutoff) and is not charged the throttle's cost, nor are the steam engines following a steam one; a steam engine behind a diesel lead is still charged, and so is a player's.
  The saturated figure is fitted to five part-throttle tests of one 1904 engine (Pennsylvania class B1), whose throttle
  opening was not recorded and is worked back from its power: it could be half or nearly twice as large. The simulation
  does not reproduce those tests (it gives 4% to 5% where they show 15%, and nothing at cutoffs over 60%), so the tests
  stand. The superheated figure is the simulation's: no test of a throttled superheated engine was found. The 0.60 is
  the lowest regulator with a test that separates the regulator from the cutoff: Goss's constant-cutoff table (one test at
  0.60, not clean, at a higher boiler pressure) and the B1 tests' worked-back 0.67. Goss's constant-pull tests reach a
  regulator of 0.25 but change the cutoff with it, so they do not fix the cost there.
- Coal is that steam over the evaporation (lb of water per lb of coal), which falls as the firing gets harder (Illinois
  tests: 8.43 - 0.00408 x water per sq ft of grate per hour, per lb of dry coal, x 0.92 as fired). The fire is held to 150
  lb of coal per sq ft of grate per hour, as the game holds it (the Grate limit setting).
- The game has no grate area, so it is estimated from the engine's cylinders, boiler pressure and heating surface (fitted
  to 41 real classes; typically within about 11%). The game's own estimate is too small for small engines and too big for
  big ones.
- Pulling beyond the boiler: past the grate limit (150 lb of coal per sq ft of grate an hour) a real boiler can't keep up.
  The fire stops there and the boiler's store makes up the rest: the pressure falls, and the pull with it (THE FIRE).
- The steam rate follows the boiler's pressure at the moment: an engine working on low steam uses more steam for the same
  work (32 lb per horsepower-hour at 79 psi, 29 at 175).
- Wheel slip: a slipping engine's cylinders turn at the wheels' speed, not the train's, and use their steam there.
- Cylinder cocks: when the Auto Engineer starts an engine it opens the cocks for its first seconds (the game's own puff).
  While they are open after a stand the engine uses extra steam to blow out the water that condensed in the cylinders:
  the Restart steam setting (15%) of the working steam, scaled like the game's puff by how long the cocks were shut, full
  after a minute. Cocks a player leaves open while working waste the Open cocks setting (15%) of the working steam.
- The whistle uses steam while it blows, the Auto Engineer's crossing blasts too: about 0.5 lb a second on a small engine
  to 1.5 on the biggest (by starting pull), less at lower pressure.
- Articulateds: every engine set's own pull counts. The game charged the main set's rate times a multiplier for the
  extra sets instead.
Examples by the model, for the C-25's working steam alone (no air pump, turbo-generator or whistle): running light at 25 mph
(regulator a quarter, the game's cutoff) it uses about 740 lb of coal and 630 gallons an hour (the game: about 1,970 lb and
1,430 gal). At full throttle at 10 mph it uses about 3,710 lb and 2,300 gal (the game: about 2,390 lb and 1,910 gal). Light
running costs well under what the game charges; slow heavy drags cost more coal.

Superheat. The game has no such field, so an engine counts as saturated unless its definition data says superheated (engines.json, the shipped
table, or a pack's ArticulatedSteamEngine component marked superheated, read as data), its name or description mentions superheat, or the shop has
fitted it a superheater (SUPERHEATER, below). Superheat is a fact of the engine, so it is set by engines.json ("superheated") or the shop's job,
and the Fire tab's Superheater row only reads Fitted or None. Before 0.5.5 a Superheated switch on the Fire tab could turn it on or off for one engine.
That switch is gone, and a switch setting a saved game still holds is ignored.

Superheated upkeep (setting: Superheated repair parts, 15 percent by default, 0 to 100, the host's): a superheater's units and flues
needed cleaning and renewing, and hot dry steam was hard on valves and cylinders without good lubrication; the railroads paid it because the coal and water
saved dwarfed it. An ordinary repair of a superheated engine takes that much more repair parts for each percent of condition (the shop's bill follows the work, so it is
that much more too). An overhaul is the same as a saturated engine's, and wear per mile is the game's own. 0 gives the game's own numbers. The figure is a design value, not a measurement.

Compounds: an engine whose definition says Compound (the game's own articulation type; the Virginian AE pack sets it, the GN M-2
pack is simple) or that engines.json marks "compound": true is charged 0.857 of the steam a simple engine uses for the same work
and cutoff. That is the 1904 St. Louis tests' figure: the New York Central's four-cylinder compound made 1,204 indicated hp on the
steam the Pennsylvania's simple engine made 1,032 on (both saturated). The pull and the indicated hp shown are the real ones. The game's own fuel rule
for a compound is 1.3 sets against 2, which would take off 35%; charging only the high-pressure set's work would take off 36% for
the Virginian AE; the tests say 14%, so that is what is charged. A superheated compound is charged 0.729 of a saturated simple engine's steam, which is 0.857
times the old saving of 0.85, not times 0.75 (0.643): both of the tests behind the 0.857 were saturated, compounding saves less on a superheated engine, and no
superheated compound test was found, so it stays where it was before 1.9.0 until one turns up. "compound": false in engines.json makes an engine simple again.

STEAM: POWER AT HIGH PISTON SPEED

The game takes a steam engine's pull away between 1,200 and 1,800 feet a minute of piston speed. It is full at 1,200, 30% at
1,800, and never under 10%. For an engine with 69 inch drivers and a 32 inch stroke that is 46 mph to 69 mph, and the older
engines with small drivers meet it at 40 mph or less. Engines of the period did not lose power like that. This mod puts a
gentler curve in the game's place everywhere the game works a steam engine's pull from its size: the engine itself, the
train rating in the purchase window and the Auto Engineer's plan of what the train can do. The three always agree.
- Up to 1,200 feet a minute nothing changes. The pull is the game's own, bit for bit.
- Above that the pull falls by 0.025% for each foot a minute. That is 95% at 1,400, 90% at 1,600, 80% at 2,000, and never under 60%.
- An engine this mod's own table marks with poppet valves keeps its full pull to 1,500 feet a minute and then falls by 0.01%
  for each foot a minute, 95% at 2,000. No engine that comes with the game is marked. The mark is never read from engines.json
  or the engines folder, because every player's game works the pull itself and all must agree (a mod pack's file may set it: FOR MOD AUTHORS). Two engines of exactly the same bore,
  stroke and driver size cannot be told apart, so if only one of them is marked the mark is ignored and the log says so.
- The rest of the pull is the game's own: the fall with speed that the heating surface sets, the cutoff, the weight on the drivers.
- The Gentle piston speed loss setting turns it off, and the game's own factor is back. In multiplayer the host's setting
  decides and every player's game follows it.
The slope lies between the two piston valve engines on record (the K4s falls 0.033% for each foot a minute and the L-3 0.023%,
both read off the published graphs) and under Wood's table, which holds an engine's power flat to 1,700 feet a minute. Past
2,000 feet a minute nothing is on record, so the 60% floor is a round figure that no engine in the game reaches.

STEAM: MODERN ENGINES

The game holds every steam engine to the power of a boiler rule from 1916, about half of what the big engines of the late 1930s
and 1940s made on test. The B-65 is the L&N M-1 of 1942, and this mod's own table marks it modern.
- Above about 15 mph a modern engine pulls as such engines did on test, through the same engine, train rating and Auto Engineer
  plan as above. Its near twin, the New York Central L-3 of 1940, made 4,120 drawbar horsepower at 58 mph on the road, and the
  B-65 now makes about 4,165. At a stand and up to 15 mph nothing changes, so what it can start and drag up a grade is the same.
- Its boiler is a modern one too. On its real 90.2 sq ft grate the fire may burn 249 lb a sq ft an hour (the Grate row shows
  that limit for it), each lb of coal makes 13% more steam, and 15% more again with the feedwater heater the L&N gave it (1.9.4;
  Locobase, a secondary source), the most is about 97,800 lb an hour, and each horsepower takes 16% less steam. The heater
  changes the coal, not the pull: the most steam is the heating surface's limit at the default Grate limit, and only a lower Grate
  limit (under about 110) lets the heater raise it. Flat out it burns more coal and water than before, at ordinary work less.
- The Modern steam power setting (on) turns it off. In multiplayer the host's setting decides. Only this mod's own table and a mod pack's file mark
  an engine modern, never engines.json or the engines folder. No other engine that comes with the game is marked, and an articulated
  engine never is.
- The rlw Pennsylvania pack (1.9.8): this mod's own file marks the K4s and the M1s modern, with the grate and fire side evaporating surface of
  each (K4s 69.3 sq ft and 3,686, M1 69.9 and 4,297; the M1's printed 4,702 is water side, taken to the fire side by the K4s's own ratio), and the
  L1s modern too, with their 70.0 and 3,678, hand firing and 60,000 lb of steam an hour (their 1915 Altoona test: the game's old rule left them 21% under it). No feedwater heater is set for either. Not played
  in the game yet; the figures are worked from the printed tests.

STEAM: EXPRESS ENGINES (1.9.4)

Between the game's 1916 rule and the modern engine sits the fast passenger engine of the 1920s and 1930s: big cylinders, piston
valves, a Type A superheater. This mod's own table marks the P-48 Express. It is the Southern Railway's Ps-4 Pacific.
- Above about 23 mph an Express engine pulls on a curve read from the tested engine of its kind, the Pennsylvania K4s No. 5341
  (the same 27 x 28 in. cylinders) on the Altoona test plant, scaled by piston speed to the engine's own stroke and drivers,
  and never more than the engine's own boiler makes. Through the same engine, train rating and Auto Engineer plan as a modern one.
- From 10 mph to about 23 (22.8 on the P-48, the speed of the K4s's 25 mph) the pull is one smooth curve from the engine's own
  pull to that curve, with no corner at either end. The test graph is dashed there (no test), so this join is an estimate, not a
  reading. It is worked in piston speed, so it holds for any size.
- Its boiler is its own, not the modern one: the P-48 has an Elesco feedwater heater (each lb of coal makes 15% more steam), and makes
  70,076 lb of steam an hour, the K4s's 70,000 on 3,686 sq ft of surface scaled to the Ps-4's 3,690. That figure is reasoned from
  the sister engine's test, not a Ps-4 test. To make it the fire burns up to about 192 lb a sq ft an hour (the Grate limit setting
  is 150; the Grate row shows the engine's own limit). The steam for each horsepower is the plain rate, the same as before.
- The P-48 holds about 2,780 indicated horsepower at 30 mph, 3,070 at 40, 3,240 at 50 and 3,320 at 60 (2,420 to 2,890 at the rim).
  Before 1.9.4 it held 1,775, 1,690, 1,560 and 1,350 on the game's rule. It works harder and burns more coal at speed: about
  12,100 lb an hour at 30 mph and 12,800 from 40 to 70, where it burned 4,400 to 7,800 before. From 34 mph up its boiler is the
  limit, not the cylinders. At a stand and up to 10 mph nothing changes.
- The Modern steam power setting turns it off with the modern engines. Only this mod's own table marks an engine Express.
- The K4s figures were read off a printed graph by eye, and the graph has no test under about 25 mph.
- Train Rating reads the game's pull for a definition without the reverser, so it may show a marked engine stronger at speed
  than it runs. The Performance curves window shows what it holds.

STEAM: THE BOOSTER

A booster is a small two-cylinder engine on the trailing truck's rear axle that helps an engine start and pull up to 35 mph.
No engine that comes with the game has one. Boosters are offered only on engines with a published booster figure; today the
B-65. The host can buy one in the Fire tab of such an engine and take it off again. Other engines have no Booster row. A
trailing truck is not enough: a booster's size and the load on its axle need a printed source, and none was found for them.
- The Booster row says None, Fitted, cut out, or Cut in with its pull. Under it the host has a Buy booster button with the
  price, or Remove booster. The engine must stand still, be the railroad's own and not leased. Removing it refunds nothing.
  Another player sees the row and a greyed button.
- The price is 6.3% of the engine's price, the share one railroad paid for its boosters in 1937 (Railway Age, January 1 1938,
  p. 51, lists the same 2-8-4 at $122,922 without one and $130,722 with one). The Booster price setting scales it, 0 is free.
- It cuts in by itself at 21 mph or less when the engine stands or moves forward with the regulator open and the reverser
  forward of center. It stays in up to 35 mph and cuts out above 35, or when the regulator closes or the reverser goes to
  center or back. Once out above 21 mph it stays out until the engine is under 21 again. It never works in reverse.
- Its pull is its size at a start and falls with speed by the 1926 chart, 92% at 6 mph, 77% at 12, 62% at 16, 50% at 20 and
  36% at 25 (read off the graph), and its power is held from there to 35. It follows the boiler pressure and the regulator,
  and never pulls more than a quarter of the load on its axle. It drives its own axle, so it never slips the drivers and
  their slip never takes it away.
- The B-65's is 14,000 lb, the figure of the later Lima batch of its class (the L&N M-1 specification sheet). The Baldwin
  batch the game's engine matches had none. The load on its axle is the sheet's 127,400 lb on the trailing truck shared over
  its two axles, 63,700 lb (the even split is reasoned). An engine goes in the table only with a published figure for both.
- Its steam comes from the boiler while it is cut in, 30 lb an hour for each of its horsepower and never less than at 6 mph.
  That is about 6,200 lb an hour at a stand and 10,300 at 12 mph on the B-65. No printed rate was found, so this figure is
  reasoned, not sourced.
- The Trailing truck boosters setting (on) turns them all off and hides the row. Bought boosters stay on their engines. In
  multiplayer the host's setting decides.
- The Auto Engineer does not know about the booster in this version and plans without it.

STEAM: THE FIRE

Each steam engine has a fire (Hot, Banked or Out) and a boiler that keeps one heat balance: heat in from the fire, heat
out as steam and as loss to the air, and a store of hot water and steel between them. The store's temperature sets the
pressure, from a steam table (IAPWS-97). Every engine starts Hot at full pressure, as in the base game.
- The store: 9 lb of water and 15 lb of steel per sq ft of heating surface (estimates; a C-25 holds about 12,150 lb of
  water). The loss: 0.20 lb of steam per sq ft an hour at 200 psi (Goss, lagged boilers), so it falls as the boiler cools.
  A boiler with no fire cools on a time constant of about 21 hours. The Boiler cooling setting scales the loss: at 200%
  the time constant is about 10 hours, and a hot engine's standing burn and a bank's bed follow it, being that same loss.
- The fire: coal burned times the evaporation curve above. A fire burns at most 150 lb per sq ft of grate an hour (the
  game's own limit; the Grate limit setting). Work harder than that and the store makes up the rest: the pressure falls, and the pull with it.
  A K-35 asking a quarter more than its grate can give drops from 175 to about 142 psi in 5 minutes (124 with the
  Injector trick off).
- Hot: the fire holds working pressure. Standing, it burns what covers the loss and the blower (a C-25: about 33 lb of
  coal and 8 gallons an hour; more with the turbo-generator and the air pump). The Hot standing loss setting
  adds a draftier fire: heat that goes up the stack and never reaches the boiler (200%: about 58 lb of coal an hour). Working, it burns for the work
  and the loss. After a hard pull it makes the pressure back up at its full rate (THE CREW).
- Banked: a small fire that holds about 45% of working pressure (a C-25: 79 psi, about 20 lb of coal an hour, no blower,
  no turbo-generator). The Banked level setting moves that level; the bank's bed is sized to hold it. Above its level
  a banked boiler pays for the whistle and the pump from its stored steam; at its level the bed burns for them. A hot engine banked cools toward that slowly: a C-25 reads about 155 psi after 4 hours, 105 after a
  day. Worked, a banked fire livens toward a full fire over about 12 minutes.
- Out: no fire. The steam in the boiler is still there: the engine runs on it while it can start, and every lb used
  (working, the pump, the turbo-generator, the whistle) lowers the pressure. A dropped C-25 reads about 120 psi after 2
  hours, 54 after 6, 12 after 12, and none after about 16.
  Pressing Out stops the firing, and the coal on the grate burns down at the rate the draft allows. Every fire carries a
  weight of coal on its grate: about 12 lb a sq ft when idle (3 inches), up to 43 (11 inches) worked hard, building over
  about 10 minutes, and 20 for a banked heap (a guess; no source gives one). Put Out, the bed burns until an inch is left
  (3.9 lb a sq ft); the last 1.5 lb a sq ft above that burns on a taper, down to a tenth of the rate, so the heat fades
  instead of stopping. Working exhaust draws it hard: a hard-worked fire burns out in about 17 minutes, a bank in about
  8 (most of it in 6: the Altoona plant's bank "burned out in less than seven minutes"), a light engine running in about
  50. Standing, with nothing drawing the fire, it smoulders at what a banked fire burns, so the heat is a bank's and it
  lasts hours: a C-25 idle about 16 hours, the last seven fading. The game has no blower control, so none is modeled; the
  draft is the steam the engine uses. The coal on the grate is paid for when it is built: a fire is charged for every lb it
  adds to its bed (a bank's heap, 8 lb a sq ft over an idle fire's, is about 215 lb on a C-25), a bed that falls under a
  live fire feeds it (a thick bed over a lighter fire, a worked fire gone idle, is not drawn from the tender for hours; the Fire tab's time left is figured from the coal burned), and what the Out bed burns costs nothing more. So over any run the tender gives what was burned plus
  what is still on the grate, and an Out fire is not a free bank: it burns what a hot fire paid for. A bed that is dumped
  or burns dead keeps nothing (no refund). A light-up pays for the bed it lays too, on top of its heat. A bed the mod has
  never saved or measured (a new engine, an old save) counts as paid, once. A C-25 put Out standing from the button
  reads 169 psi after an hour, 164 after 2, 147 after 6, 105 after 12, 53 after 16 (a fire dropped at once: 145, 120,
  54, 12, 0).
  The Fire tab says "burning down, N% left" while it burns, and has a Dump fire button that drops it into the ash pit
  at once (the host's choice, as with the other fire buttons). The bed is saved with the game (an Out bed to within a few minutes
  of its burn-down, a hot or banked one whenever it has moved 2 lb a sq ft). A fire dropped any other way, with no water,
  or by /rfu fire out, goes out at once.
  Clicking Hot or Banked on a burning bed keeps its coal, and the fire builds its bed back at its usual pace with the coal
  coming from the tender. The "N% left" stays measured against the full the bed burned down from. A quick Hot and then Out
  again reads what it read before, and only a fire that has climbed back to its pressure starts again at 100%.
  With the fire Out the fireman holds off the injector while the glass is in its safe band (the reserve, 8.5% of the
  boiler's water: feeding cold water costs pressure and there is no fire to win it back), so the steam used comes from
  the glass first and the tender's water isn't drawn; at the reserve's floor he feeds what is used. An injector can't
  start on less than about 30 psi (the makers' catalogs say 25 to 35), so under that nothing is fed and the water falls with the
  steam used. The Glass row shows the glass low meanwhile, and a relight (Hot) pays it back. A standing engine's pump,
  dynamo and whistle draw from that same capped glass under 30 psi, so they can bring it to the reserve, and the engine then can't
  start until relit.
- Raising steam: from cold to full in 2 game hours, from banked in 30 game minutes (settings, fixed when you set the
  fire). The fire grows as the boiler warms. It starts gentle (natural draft only, no blower steam yet), so from cold there is
  no pressure for the first hour or more, and burns harder as the pressure comes up and the blower can draw it, up to the grate's limit.
  The whole climb from cold still takes the setting's time and the same coal. A part-cooled boiler comes up sooner, because it starts
  further up the curve. A hose from a hot engine helps most at the start: its heat moves the boiler up the curve, so the fire grows
  sooner and the relight finishes earlier than the setting. The Fire tab's Boiler row says "rising" with its psi a minute, and every time
  it shows (the Boiler row, Relight) counts the hose while it is on.
- A relight costs coal by the heat the store still needs: 45 lb per sq ft of grate takes a cold store to full (Purdue's
  firing-up figures), plus the loss and blower meanwhile. A cold C-25: about 1,620 lb (1,280 for the heat, about 340 for the bed it lays). A banked fire is already lit and
  hot, so it raises steam on 0.7 of that coal per BTU (the Lit fire relight setting): a settled banked C-25 to Hot about
  175 lb. A dead fire at 58 psi:
  about 310 lb. A relight while the bed still burns is a lit fire too (0.7 of the cold coal per BTU). Hovering over Out shows the relight from now; an Out engine's Fire tab has a Relight row.
- Banking: for a short stop the coal burned is the same as Out's (a C-25 for 4 hours: about 127 lb either way, against
  149 standing hot). Past 12 to 16 hours an Out bed dies and a cold relight follows, so banking wins (24 hours: about 616 lb
  burned against about 1,000 Out). The bank's heap is paid when it is built (above) and comes back as the fire burns it
  when the fire is hot again, so the tender gives more for a short bank than the coal burned. A worked fire's bed feeds its bank.
- Can it move: at a stand, the engine starts only when its pull at the pressure it has beats what its train needs to
  start: 25 lb a ton (plain bearings, warm weather; railway engineering's figure; the Starting resistance setting) for
  the engines, their tenders and the first 10 cars behind them (the Slack start setting), the game's own rolling
  resistance for the rest (a crew takes slack: the head end is moving before the rear cars are picked up), plus 20 lb a
  ton for each percent of grade under each car (the train's own gravity, as the game's Auto Engineer sums it, so a train
  over a crest counts each part where it stands), taken along the way the engine is about to move (the reverser's side,
  or the Auto Engineer's order): a downgrade takes it away. With the reverser centered and no orders the way is unknown
  and the engine's grade counts against the start on every ton. Engines in multiple unit pull
  together, each at its own pressure. A light C-25 with a full tender (about 107 tons) starts at about 19 psi; on a 2%
  grade at about 48 psi; with 400 tons behind it at about 88 psi. Three C-55s with 61 loaded cars (about 7,150 tons) start
  at about 57 psi on the flat, 136 on a 0.5% grade. A train too heavy even at full pressure is left to the game. Once
  moving it never loses its steam for this: it keeps going on whatever pull its pressure gives. The game itself has no
  starting resistance, so this is stricter than its physics. An optional minimum pressure (a setting, off) can be added.
- The pull follows the pressure: at half pressure an engine has half its pull, and the Auto Engineer plans with that.
- An empty tender: out of water, the fire is dropped at once (relight once it has water). Out of coal, the firebed burns
  down for about 30 game minutes, making nothing (any steam used comes from the store), then the fire is Out: the bed
  that is on the grate burns down as under Out, since nobody can shovel, and is not thrown away. Taking coal
  on before then keeps the fire.
- The air pump uses steam while it makes air (1,400 lb an hour flat out, an estimate for a 9.5 inch pump), and pumps
  slower at lower pressure. The game's air runs in real seconds, so a Sleep or wait doesn't run the pump for the hours
  skipped, and neither does the steam it costs.
- Air until pressure: the pump makes no air under a third of working pressure. While the engine's main reservoir is below
  the brake pipe's running pressure (the game's 90 psi), the engine's own handbrake can't be released ("Low air pressure -
  no brakes"); other cars' handbrakes are never held. A dead engine keeps its main
  reservoir until its brakes and the leaks (AIR LEAKS) have used the air. In multiplayer the host's main reservoir decides, and the host refuses a release the air does not allow. An engine with no coal or no
  water on board can't make air, so its handbrake is never held: it can be released and towed to a loader. A cold Out
  engine with coal and water stays held: relight it, and the release works once the boiler is past a third and the pump
  has filled the main reservoir. The hold is for an engine standing alone, with no air and so no brakes. An engine with
  Cut Out on (or MU, which cuts it out) is never held, and neither is one coupled to a car on open hoses and cocks whose
  brake line is within 5 psi of the feed pressure: in a train the line brakes it, and a cut-out engine brakes from its
  own triple valve like a freight car. The mod never sets or releases the handbrake itself, it only stops refusing your
  release; uncouple the engine from the air, or cut it in, with the main reservoir still low, and the hold is back (the
  host checks once a second). A save keeps each engine's main reservoir, so a reload does not give it the full 140 psi the game would;
  an older save, or an engine new since, gets the game's 140.
- Air leaks: real since 1.4.0, in the cars' own air, so the pump's steam above pays for them (AIR LEAKS).
- An engine with a turbo-generator (dynamo) uses 100 lb of steam an hour for it (an estimate) while the game shows it
  running (its plume and sound play while the engine has steam and isn't idle), never while Banked. The game marks an
  engine idle after 10 real minutes untouched; a Sleep counts as idle time, so it runs at most 10 game minutes of one.
- The engine's electric lamps follow that same dynamo (1.4.0, steam engines with fire states on): the headlight, the rear and tender
  lights and the cab lights go dark while the dynamo is not running (the fire Banked, no steam to start on, or the engine idle),
  and come back to where you set them when it runs. The switch itself is never changed, only what the lamp shows, so it reads the
  same and a lamp you turned off stays off. Each computer works it out from the engine's saved state, so everyone sees the same.
  The pressure a real turbo-generator needs is not known here (an estimate: lamps dim well under working pressure), so no pressure
  of its own is set: the dynamo is off when the engine has no steam to move on, the mod's own rule. The class and marker lamps are
  oil lamps with colored lenses and are left as they are. Diesels, whose lamps run from batteries, are untouched.
- Time is game time: a pause stops everything, and a Sleep or wait runs the boiler through the hours you skip (in steps
  of a minute). Driving draw is not charged during a skip (trains don't move through one). Setting the clock back (/time)
  counts as no time passed.
- Wake up (ready by): a steam engine can be given a time of day to be ready by (the next time the game clock reads it).
  The host lights the fire a relight before that time, the Relight row's own figure for the boiler as it stands, so the
  engine is at working pressure by then: an Out fire is lit as the Hot button lights it (a cold boiler at the Out to Hot
  setting, 120 minutes from cold; one still warm takes less and is lit later), a Banked fire is raised to Hot (the Banked
  to Hot setting, 30 minutes from its level), a Hot fire is left alone. A boiler that cools while it waits needs longer,
  so the light time is worked out again every second. With less time than the relight takes, the fire is lit at once and
  arrives late. With no coal, no water or no tender when the time comes, the fire is not lit and the ready-by is cleared,
  with the reason kept for the engine's row. A Sleep or wait that passes the light time lights the fire at that moment
  inside the skip, not at the hour's edge, so the engine arrives as if you had played the time. The ready-by is saved with
  the engine, cleared once used, and can be canceled; the coal is the relight's usual coal. A ready-by that has already
  passed when the host next tends the fire is dropped, not lit late: the engine was in transit off the map, or fire states
  or the mod were off, when its time came. Its row reads "Missed by 06:00" on the host until the next wake up or load. Back before the ready-by with the light time past, the fire is lit at once.
  Fire states off: no wake up.
- Wake up, every day: a steam engine with a ready-by has a box beside its time in the Engine House, off to start with. Ticked,
  the ready-by moves to the same time the next day each time it comes and goes: when the fire is lit for it, when the fire is
  Hot already (nothing is done to it), when it is not lit for want of coal, water or a tender, and when it had passed before
  the host could tend the fire. So there is never more than one pending, and a long skip or a load lands on the next time
  still ahead. A wake up that was not lit keeps its reason on the row until the next one, or until you change the fire. A new
  time keeps the tick. Unticking leaves the coming one as a one time wake up. Cancel wake up clears the time and the tick.
- A locomotive in transit off the map burns nothing and its boiler holds until it is back.
- The Auto Engineer never lights a fire that is out, and this mod never changes, keeps, restores or ends one of its orders (1.6.12).
  An engine that can't move (its fire is out, it is short of steam, or it is a fireless engine with no steam) is stopped by the
  game's own check: one chat line, the speed goes to 0, and the order stays as the game left it. Give the order again once
  the engine is ready; this mod starts nothing when the steam comes up, however long it takes, and a train that runs short of
  steam on its way is not restarted by it either. The one exception is the game's own: while the Auto Engineer is held up by
  a hand brake set outside yard mode or a brake line problem it never gets to that check, so the order keeps its speed and
  goes once the brakes are clear and the engine has steam. The chat line says "Fire is out, light it and give the order again" for a fire that
  is out, "Not enough steam yet, give the order again when it is up" for a lit or Banked fire that is short of steam, and
  "No steam, charge it and give the order again" for a fireless engine. The engine's tag says "Fire is out", "Fire coming up",
  "Not enough steam" or "No steam" (the same words every pass, so the notice doesn't repeat). Light the fire yourself, with the
  Fire tab or the Engine House. A tender that really is empty keeps the game's words.
  A Banked engine given an order that moves keeps its bank when the train behind it, its own tender
  left out, weighs no more than twice the engine's own weight (a 110 t S-51: 220 t behind it, 330 t in all) and goes if its
  banked pressure can start the train, saying "Not enough steam" if it can't. A heavier train opens the fire up to Hot
  the way the Hot button does, and the crew says so once in the message log ("Train too heavy for a banked fire, building
  the fire up."); the engine then stops for steam as above until you give the order again. The weight is read when the order
  is given, so cars coupled afterwards are met at the next order; an engine you drive yourself is never touched, nor is a
  Hot fire, an order at 0 mph or a client's game (the host decides). The 2 is a fixed number, not a setting.
- Engine data: the mod estimates every engine from its definition (grate, heating surface, and from those the water,
  steel and loss). It ships a table for the 23 stock steam engines: a researched first pass at whether each is superheated (all the 1920s-plus
  engines are: S-51, B-65, F-71, C-55, P-43, P-48, C-46 and A-26 as rebuilt, D-46, and C-40 by a lean; the older and logging
  engines are saturated; sources and estimates are marked per engine in the code) and, for the B-65, P-43 and D-46, the
  prototype's evaporating heating surface (the game's own total includes the superheater, which makes no steam of its own, so the
  mod's steam-making, water and loss use the evaporating part, and so does the grate's estimate, whose fit was made on evaporating
  surfaces: the D-46's grate is 48.0 sq ft and the P-43's 68.8). The B-65 has its builder's own grate, 90.2 sq ft, and the F-71 its builder's 88 sq ft (the Southern Ss of 1917, Railway Mechanical Engineer, July 1917; the estimate from the game's total surface gave 97.6). The P-48 (the Southern Ps-4) has a grate of 70.5 sq ft and an evaporating surface of 3,690 sq ft (1.9.4). Both are from William C. Fitt, Southern Ps-4 Class Pacific Locomotive Drawings (Wildwood, 1973), a book of the Southern's own drawings, whose table gives 70.5 and 3,689. Its superheater (905 sq ft, from web pages) has no field. The steam it makes, 70,076 lb an hour at the default grate limit, is explained under STEAM: EXPRESS ENGINES. Everything else keeps the game's total. An engine from a mod pack with no row that is superheated has the superheater's share (19.1% of the total, the middle of 16 real classes) taken off the total before the grate is estimated (1.9.8); the stock engines keep what they had. The table is a first pass; engines.json
  overrides it. Known packs' engines matched none of the 41 real classes the grate fit was built from. You can give your own figures for any
  engine in engines.json in the mod's folder, and in any .json file in an engines folder beside it (one file per pack suits), by the
  engine's definition id, any of: grateSqFt, heatingSurfaceSqFt, boilerWaterLb, boilerSteelLb, heatLossBtuPerHourF, superheated, compound, firing, cylinders, fuelOnDrivers, fuel and fuelEfficiency
  (true or false, except firing, which is "hand" or "stoker", and cylinders, fuelOnDrivers, fuel and fuelEfficiency, below; for superheated this wins over the mod's own detection, a superheater the shop fits makes any engine superheated; compound is
  the game's own articulation type unless you say; airPump and dynamo, FIRELESS ENGINES below). A file's valves, power, modern, feedwaterHeater or steamLbPerHour is not used, with one line in the log for each, because they change the pull (a mod pack's file may set them). engines.json is read
  first, then the folder's files in file-name order; a later file overrides an earlier one field by field for the same engine, with one
  line in the log naming both. Under all of them, an enabled mod pack can ship its own realistic-fuel-use.json (FOR MOD AUTHORS, below;
  the Engine data from mod packs setting); your files win over a pack's. A file that can't be read is skipped, with one line, and the others still load. The Fire tab's Data row
  and the log name the packs and files an engine's figures came from. They are read when a save loads; a value of the wrong kind is ignored
  and logged. Nothing is ever added to another mod's files.

## Oil firing (0.5.5)
- Oil engines come from the Oil Conversion pack, a separate download that needs this mod (0.5.5 or later). With the pack, a coal engine is converted at a repair track that can overhaul. Right-click the engine and pick Convert to oil, and its tender goes with it. Convert to coal on an oil engine puts it back. The entry shows only when the pack's twin of that engine is loaded, so this mod alone has no Convert to oil entry and plays as it did before. None of the game's steam engines was built oil fired, so no oil engine is for sale and none is in the placer.
- The pack gives every stock steam engine an oil twin, and every tender a stock engine takes (23 engines and 25 tenders). A twin has the model, number, weight and boiler of its coal engine and differs only in its fuel. An engine from another pack has no twin and stays coal. The game fixes a steam engine's fuel as coal in its code, so the mod answers for the engines whose fuel slot holds oil and for no others, and every other engine is exactly as it was, bit for bit. An engines.json row with "fuel" set to "rr/diesel-fuel" or "scold/bunker-c" does the same for an engine from a pack whose tender (or own tank) has an oil slot. OIL-ENGINES.md in this folder is for pack authors who want to add oil engines.
- The oil tank holds the nearer 50 gallons of the larger of 0.35 of the tender's water and the heat of the coal bunker it replaces. The C-55's tender holds 3,000 gallons and no conversion loses range. Real oil tenders carried 0.33 to 0.39 of their water (2,940 gal with 9,000 gal of water, class C-10, 3,535 gal, Texas and New Orleans C-9, and 3,800 gal with 10,000 gal, Southern Pacific 745). Those figures were read from web pages and not checked against a print source. The K-28T holds 700 gal in its own tank. The fill point drops to 0.995 m, where a diesel stand's hose reaches, and the coal heap is taken off the tender, so its bunker may look empty. Fuel it at a diesel stand.
- The conversion is the host's. The engine and its tender must stand still on the shop's track, owned by the railroad and not leased, with the tender coupled behind the engine. Both cars keep their numbers, places, couplings, air, handbrake and condition. The old fuel is lost, the water stays and the saved coal bed goes, but the shop leaves fuel in the new tank (or bunker) to relight that engine from cold and run it about 3 miles light, rounded up to the next 50 gallons and never more than the tank. A C-55 gets 300 gallons and an F-71 400. Going back to coal it is the same heat in coal (0.094 gallons for each pound), rounded up to the next 100 lb and never more than the bunker, 2,900 lb for the C-55 and 4,300 for the F-71. The relight is the engine's own cold light-up (the Fire tab's Relight figure for an Out oil engine, so a slower Raising steam setting leaves more) and the run is 3 miles at 20 mph for the engine and tender alone, a guess with no source. The fire keeps its pressure. A refusal says so in one line and changes nothing.
- The fee is a percent of the engine's price (as this mod prices it, WHAT AN ENGINE COSTS), 5 by default and never under $800, paid as one Equipment line in the ledger (two settings in Preferences > Mods, Oil conversion labor and Oil conversion labor at least). Both are game-balance numbers. The one period figure found is about $800 to fit an average locomotive for oil, from Scientific American in 1911, a single source.
- Every player needs the pack, in a multiplayer game too, since the twins are definitions and the game refuses a join without them. Every player needs this mod as well (1.0.0). Take the pack out only after every oil engine is converted back, since a saved car whose definition is gone is missing when the save loads and the next save loses it for good. Conversion has not been played in multiplayer.
- The heat is worked from the fuel. The coal the fit uses is 13,000 BTU a pound as fired, diesel is 138,000 BTU a gallon and Bunker C 150,000 SCOLD is optional. Its Bunker C loads count only on a game that has SCOLD; a row of engines.json that names one without it leaves the engine coal, and the log says so once.
  (about 18,500 BTU a pound at 8 pounds a gallon). The same work takes 0.094 gal of diesel, or 0.087 of Bunker C, for each pound of coal. A real oil
  fire burns more completely than a hand-fired coal one, so a real engine needs a little less, but no locomotive test of the gain was found
  and none is taken. "fuelEfficiency" in the same row (0.5 to 2, 1 by default) moves it, so 1.1 uses a tenth less oil.
- The fire is a burner. It lays no bed of coal on the grate, so there is nothing to burn down when the fire goes Out and no coal to pay for
  as the fire builds. Nobody fires it, so there are no firings, no firebox door and no firing puff. It fires as hard as the grate limit
  setting allows, makes up a pressure drop in half a minute (the coal fire takes two) and livens a banked fire in two minutes (twelve and a half).
  Those three figures are estimates, with no source. A cold light-up costs the heat the boiler takes, at the evaporation of the fire's
  hardest firing, with no bed on top (by the mod's estimate a cold C-55 takes about 250 gallons). The time to raise steam is still the Raising steam setting.
- The Fire tab's Firing row reads Oil burner for an oil engine, and the debug log's lines for it say fuel=oil with the gallons beside the pounds of coal as fired (fuelGal, galAdded and so on).
- The Fire tab and the Engine House show an oil engine's fuel, rates and light-up in gallons. The feed keeps coalLb and its rates as pounds of
  coal as fired, which is what the model works in, and adds fuelLoadId, fuelGal and fuelCapacityGal for the tank.
- With the mod's settings off, an oil engine still pays in gallons by the same heat. With the mod stood down after errors it reads no coal slot
  and stops, it never drains its tank at the game's pounds.
- Left out for now. The heater coils' and the atomizer's steam, and a hand-worked burner (the fireman is automatic).

## Superheater (0.5.5)
- A saturated steam engine standing on a repair track that can overhaul gets a superheater from the shop. Right-click the engine and pick Add superheater. An engine that is superheated already, by its data or by an earlier fitting, has no such entry. It is the same shop and menu as oil conversion, and a separate job. Only adding is offered, nothing takes a superheater off.
- The job is the host's. The engine must stand still, owned by the railroad and not leased, with Honest steam rates on. Its tender and its train do not matter. The job changes no pull and no weight. A fitted engine is superheated like one that came so. It uses 0.75 of the steam for the same work, works a shorter best cutoff and pays the superheated upkeep (see Superheated upkeep above), and its Fire tab's Superheater row reads Fitted.
- The fee is a percent of the engine's price, 8 by default and never under $2,000, paid as one Equipment line in the ledger (two settings in Preferences > Mods, Superheater fee and Superheater fee at least). Both are game-balance numbers, with no period figure behind them. The $2,000 minimum is the fee for every stock engine that can be fitted, since 8 percent of the dearest of them, the K-35 at $13,100, is $1,048. The percent only matters for an engine from a pack that costs more, or at a higher setting.
- The fitting is a mark on the engine in the save, so it stays through an oil conversion and back. Without the mod the save stays valid and the engine reads as it was.
- Older engines were rebuilt with superheaters at their general overhauls, in the 1910s and 1920s. The shipped table notes two, the Southern Ks-1 class (1917 to 1921) and the Cotton Belt E-1 class (the mid 1920s), both from secondary sources.
- Not played in multiplayer.

## Cylinders and grip (0.5.5)
- The game gives every engine two cylinders and reads the number in one place only, the starting pull (the Auto Engineer's plan builds the
  same figure). The water it draws has the two baked in and its exhaust plays four beats a turn of the drivers whatever the engine has.
  An engines.json row can say "cylinders": 3 for an engine (a whole number from 1 to 6), or a list, one number for each engine set of an
  articulated ("cylinders": [3, 2]; a list of one covers every set, a short list repeats its last). The mod writes it to the game's own
  field when the engine is first seen, so the engine's own pull and the Auto Engineer's plan follow it, and its own steam and grate figures use it.
  The game's pages that work from a definition alone (the Equipment page, the price, the Placer's rating, so Train Rating) count two cylinders
  whatever the engine has: an engine whose definition publishes its starting pull reads the same on all of them. Three cylinders at the same bore and stroke start with one and a half times
  the pull of two, and three of 13.5 inches make exactly the pull and the steam of two of 16.534 (the same swept volume). An engine whose
  definition publishes its starting pull keeps that figure whatever the count says (12 of the 23 stock steam engines do),
  and an articulated's published pull was shared out between its sets at setup with two cylinders each; the count changes the rest.
- The exhaust plays two beats a cylinder a turn of the drivers: six for three cylinders, evenly spaced, four for two, eight for four, and
  the smoke puffs follow the beats. The mod does it by giving the game's chuff the driver diameter over cylinders / 2, so the sound filters
  that follow speed see a faster figure too. The wheels, rods, speed and pull do not change. The beats are set when the
  engine's model loads, so a change in engines.json shows after a reload. A compound's high and low pressure cylinders are counted
  per engine set only: a single set with unequal cylinders (a three-cylinder compound with one high and two low) is not modeled.
- A tank engine carries its coal and water on its own frame, and the game keeps its weight on the drivers (what its wheels grip with) at the
  full-tank figure whatever is left. With the mod on, that weight falls as the fuel and water burn off: the definition's figure minus
  what has gone, in pounds, times the share that rode on the drivers. The definition's figure is taken as the one for full tanks, which
  the data cannot confirm. The share is, unless engines.json says "fuelOnDrivers": a number from 0 to 1, the engine's driving axles over all its axles
  for an engine with no tender (the K-28T has four of six axles, so two thirds: its 120,500 lb falls to about 106,000 lb with the tanks
  empty), and 0 for an engine with a tender, whose tender rides on its own trucks (so a tender engine is exactly as before). An articulated
  with no figure of its own is 0; one with a figure puts the whole change on its main engine set. It is worked once a second from the loads
  on the car, written to the engine and to the copy the game's wheel slip reads (the game makes that copy once at setup), so the Auto Engineer's plan, the slip and the
  track wear see it. The Fire tab's Firing row keeps reading the definition's weight, so a stoker engine does not change as its tanks drain. Turning the mod off,
  leaving the world or standing down puts the definition's weights and the game's cylinder counts back, and with both Honest steam and Fire states off (the game's own step runs) the mod writes none of it and the exhaust keeps four beats.

## The crew

The Auto Engineer (the engineer) and every engine's fireman:
- Hook Up: the game's Auto Engineer sets the reverser by speed alone and hooks up slowly (about 70% cutoff at 6 mph, 50%
  at 20 on a C-25). With Hook Up it starts on 60% cutoff or more (the tonnage start below) and hooks up within the first few mph, as crews did: about 50% at
  6 mph, 40% at 10, 31% at 20, toward the most economical cutoff for the pressure it has (35% at 120 psi to 27% at 200,
  Goss 1907), never under 35% below 15 mph (the game cuts a shorter cutoff's pull there). A shorter cutoff gives less pull
  at full throttle, so the train accelerates within what the boiler makes instead of drawing it down: at full throttle a
  C-55 peaks at about 84% of what its fire makes (109% on the game's own cutoff, the sag), a C-25 at 74% (94%).
- Drop down: at full throttle and not gaining speed for 2 seconds, the reverser goes down toward the cutoff that gives the
  most pull at that speed (over about 10 seconds); with the throttle eased to three quarters or less for 4 seconds it
  hooks back up (over about 20), and it does the same while the train keeps gaining speed (over 0.02 mph a second for 4
  seconds: a slow climb of speed counts), as on the level after a hill. A trend between that and 0.01 neither drops nor
  hooks up. Boiler guard: with the pressure under 88% of working and falling, the reverser hooks back up whatever the speed
  does, and does not drop again until the pressure is back over 92%, as a crew will not hold a long cutoff into an empty
  boiler; a train stalling on a grade (under 10 mph and losing speed) keeps the pull. In between it holds. The most pull the reverser can give is about 8 to 10% over the
  game's own cutoff at 12 to 15 mph, so a hill the game climbs at 12 mph is climbed at about 13, and the boiler pays for
  it. Stopped, it starts over.
- A gentle start: the first throttle is what the train needs to start (the move check's figure above) and a quarter
  more, not the game's resistance plus half the engine's pull: a light train gets a notch or three, not about half.
  If the train hasn't moved after 3 seconds it opens an eighth more every 2 seconds. The grade counts the way the game
  counts it: against the travel it adds to the need, with it it takes away, and where gravity helps the throttle is
  never over the game's own figure (a train on a downgrade gets a lower notch than on the flat, and rolls). The move check
  (can it start the train at all) reads the grade the same way, along the move.
- The Auto Engineer drives by that 1916 rule. Its planner still asks for pull in eighths of a throttle; the
  engine makes that pull with the regulator wide open and the reverser hooked up as far as it takes, down to the floor
  (25% saturated, 20% superheated, 35% below 15 mph), and only there closes the regulator. Between two notches of the
  reverser the regulator trims the difference (it stays at 0.86 or more). From a stand it leaves on the
  gentle start's throttle at the cutoff the train needs (the tonnage start, below) and hooks up as it gathers way; slowing down it drifts with the regulator closed. The pull is
  exactly what the planner asked for.
- The tonnage start: the gentle start sizes the pull a train needs; the engine makes it at 60% cutoff or more
  with the regulator closed to suit, and only a train that needs a full notch gets full gear. A two-cylinder engine has
  four ends admitting steam 90 degrees apart, and with a connecting rod 6 to 8 cranks long some end admits at every
  crank angle from about 54% cutoff; at 55% the worst angle leaves only 3% of full gear's mean torque, at 60% 11%, so
  60% is the least it starts on from any crank position (the game's 0.05 steps make it 62%). The cutoff comes down with the
  speed to the 35% floor at 5 mph. The simulation puts the same pull at 60% cutoff 10% to 17% under full gear's steam per
  horsepower at 5 mph and 1% to 11% at 2 mph; this mod's own steam model, which has no such fixed losses by cutoff, shows
  2% to 4% over a whole start from a stand to 5 mph.
- What the rule costs the Auto Engineer: it pays the throttle's cost only where it closes the regulator (at the floor), so light running
  pays the flat figure above, and a start costs more per horsepower (the slow-running term) on very little power. A player at half
  regulator and 40% cutoff pays 23% more (saturated) or 10% more (superheated). Above 30 mph the model has no speed term for a part-closed
  regulator, so a saturated engine's longer cutoff can read a few percent cheaper than the rule's pair; the Auto Engineer keeps to the rule.
- The Auto Engineer plans with the cutoff it will use at a full throttle: its planner's pull table asks the same call,
  and every reverser Hook Up sets is on the game's own 0.05 grid, for an engine in multiple unit too.
- Engines in multiple unit hook up and drop down with their lead (a follower with its switch off, or behind a lead you
  drive, keeps the game's own cutoff, as does any engine whose tender is uncoupled). An engine you drive yourself is
  never touched, nor is the reverser of the game's simplified controls. A follower of any kind, a diesel too, runs its lead's notch.
  Hook Up off gives the game's own cutoff and
  starting throttle. It needs Honest steam rates or Fire states on, as it rides the mod's once-a-second step; with both
  off it is off.
- Hook Up shortens the cutoff, and the steam for the same power falls with it: the corrections above charge full
  gear about 19% more per horsepower than the shorter cutoff Hook Up uses, so at 10 mph the same power in full gear
  costs 25% more steam than hooked up wide open on a saturated engine.
- Recovery at the cap: after a hard pull, a hot fire builds up over about 30 seconds to all its spare capacity (the
  grate limit less what holding pressure takes) and makes the pressure back up at that rate. A C-55 down 20 psi at a
  stand is back in about 41 seconds. The Boiler line says "rising, full in N m" whenever the
  pressure climbs back, not only on a relight; the time is the heat still missing over the heat going in now, so it reads
  long while the fire is still building.
- The injector trick (a setting: Off, Cautious, Bold; Cautious by default): on a pull past the grate's limit the fireman
  feeds less cold water than the engine uses and lets the water glass drop, so the fire's heat isn't spent warming feed
  water (about a quarter of it at working pressure): up to about 37% more steam with the feed shut. He cuts the feed only
  as far as the shortfall asks, so a pull a little over the limit borrows a little. The glass has a reserve of 8.5% of
  the boiler's water (a C-55 about 3,400 lb, a K-35 2,300); Cautious cuts at most half the draw and borrows at most half
  the reserve, Bold may cut all of it and use all of the reserve; below the reserve is the safety floor, never touched.
  The water is paid back from the fire's spare once the pressure is back, and only while the fire is Hot: a banked or
  Out fire keeps the glass low (the Glass row stays) until it is Hot again. The Fire tab shows a Glass row from 50 lb
  borrowed until it is paid back (a few lb either way never shows), and the tender's water rate is what the injector feeds. The Glass row adds "refilling, about N m" while that rate is over the steam used (the time is the water borrowed over the difference, a client reads the host's published figures, which are rounded, so it can differ a little). A borrowed glass is saved with the game to within
  about a tenth of the reserve (a C-55: about 340 lb), so a save and load can read that much more or less borrowed.

## Ae acceleration (0.5.5)

The game's Auto Engineer plans a standing start at the full track speed from the first foot, so it opens the throttle all the way
and a light train pulls away much harder than a crew would. With this on, the engineer plans a comfortable rate of speeding up
instead, 0.30 mph a second by default (Comfortable acceleration, 0.10 to 1.50 in steps of 0.05), and a train that carries
passengers gets one and a half times that. The rate is a ceiling on the plan, not a speed. A light train settles at part throttle
and speeds up at that rate, and Hook Up hooks the reverser up as it gathers speed. A train that the engines cannot pull that hard
(a heavy drag, a climb, a worn engine) asks for all its power as before, so it is not held back and its plan from a stop is the game's own,
the full limit from the first foot (1.0.0: this used to be a ramp from zero for every stopped train, and a worn engine that could not follow
the ramp braked, stopped and started over). A worn engine's pull is counted at its condition when the engineer plans a ramp, as the
engineer's own throttle control counts it.
On a climb steeper than 1% where the engineer starts planning there is no gentle start: a light engine could outrun the slow ramp
there, brake to a stop and start over. The engineer plans as the game does until the next plan off the climb. On gentler climbs the
rate is held to the pull left after the train's rolling resistance and the grade, and a light train needs more throttle for it. A light train's standstill is planned from zero, so its plan starts at 0 mph and rises, and the
first few seconds ask for little. The planned speed is what changes. Braking, stopping distances and speed limits are the game's own, and the
engineer still brakes to the same stop points, because the ramp is joined to the game's braking plan. The default is a judgment
(the game's own comfortable braking is 0.34 mph a second), meant to be tuned in play. Where a plan would be 0 (a train that
cannot start on a steep grade) the rate is held at least 0.02 meters a second squared, so a stopped train is never planned to stay stopped.
Auto Engineer accelerates gently (on) is the master switch. Off, the engineer plans as the game does, from a stop and in motion.
Also for diesels (on) holds a diesel to the same rate. Steam engines always follow the rate while the master switch is on, and the
passenger test is any car in the train that carries passengers. At 1.50 a light train is rarely held back, but the plan still starts
from zero and climbs with the engines' own pull, so only the master switch gives the game's plan. The host's settings apply (the
Auto Engineer plans only on the host). It works beside AE Holds Power (it flattens a falling stretch of the plan after this one is
built, so it sees the ramp and never feeds it) and Highball (it raises the speed ceiling, and the ramp climbs to the raised ceiling at the same rate).

## A dead engine hauled (1.4.0)

A steam engine the mod counts as having no working steam (fire states on; no water, or less pressure than it can start its train on:
the same test that makes the game treat it as out of fuel) makes no exhaust beats and no puffs while another engine hauls it,
though its drivers turn. The fire's own smoke is the fire state's. When it has steam to move on, the chuffs come back. The game
stops the stack's effect and its sound only at "no fuel"; this makes the sound and the puffs follow the same word. Not yet heard in game.
A shut-down diesel in an MU consist: the game already stops that unit's exhaust at no fuel; nothing is added.

## The whistle

With fire states on, a steam whistle follows the boiler. At 60% of working pressure and above it is the game's own. Below
that it is weaker and flat: at half of working pressure it gets 91% of the cord's pull and sounds 100 cents (a semitone)
flat, at 20% 58% and 234 cents, and with no pressure none, so a dead engine has no whistle. The loudness comes from the
pull the whistle gets; the pitch is lowered apart from it, so a low boiler's whistle is still heard. The game's own
whistles also sink a little as the pull lessens, on top of this. Not yet heard in game.
- Each computer does this for its own sound, from the pressure it has for the engine (a client's comes from the host).
- The pressure counts when the cord moves; a cord held still keeps the loudness and the pitch it had, and the pitch stays
  as the sound dies away. The cord in the cab moves as pulled. The steam plume at the whistle follows the same share as the sound (1.4.0, for the engine
  whose cab is loaded; with no pressure there is none). Diesel horns are
  untouched.
- Both kinds of whistle are covered: the game's synth whistles and its recorded ones.
- Setting: Whistle follows boiler pressure (on), on this computer only. If its hooks don't fit a game update, the whistle
  stays the game's own (or keeps the game's pitch) and the log says so once.

## Diesels

- Idle burn: 1 + 0.0011 x horsepower gallons an hour while running (2.65 gal/h for 1,500 hp), from EPA, state DOT and
  railroad measurements of real idling. Under load: 0.36 lb per horsepower-hour at 7.1 lb a gallon (the game uses 0.4 at
  7), charged by the load the main generator actually carries (the game's own engine simulation), not by the throttle
  notch: in neutral or at idle notch nothing over the idle burn; a train pulling hard at low speed less than the notch's
  full power. These are the modern (645 and 710) engines' figures, and they stay for any engine not listed below.
- The EMD 567 era burns more (1.0.0). Its engines are the F2 to F9 and FP7 and FP9, the E7 to E9, the GP7 and GP9, the SD7
  and SD9, the BL2, the NW2 to NW5 and the SW switchers to the SW1200, which the mod knows by the model name in the
  definition's id (the game's F7A, F7B, GP9, SD7 and SW1, and a pack's units that name them the same way). The
  SW1500, SW1000, GP18, GP38 and later are not 567s. A 567 burns 0.39 lb per horsepower-hour at 7.1 lb a gallon on the
  engine's total output, which is what goes into the generator (its electrical output over 0.93) plus the auxiliaries (EMD's 1951 paper gives .382 at rated load
  and the spec sheet .390 at most, flat from notch 4 to 8), and idles at 2.0 + 0.001 x horsepower gallons an hour, 3.5
  at 1,500 hp (an operator table for the 1,500 hp EMD; 3.0 at 1,000 hp is a 12-567 switcher's, the line runs through
  both). The auxiliaries are the aux generator, the radiator fans, the blowers and the compressor: 125 hp at full
  throttle on the 1,500 hp unit (EMD's booklet), scaling as the cube of the engine's rpm and with the unit's rating.
  What they draw at idle is already in the idle figure, so only the rise above idle is added. The stock SD7 comes to
  about 3.5 gal/h at idle, 34 at notch 4 and 93 to 94 at notch 8 (the table says 33.5 and 93.1); the worst notch
  is 7 percent under, notch 2. The 0.39, the 3.5 and the 125 hp are published figures, the line
  through the two idles and the cube law are estimates, and the table's railroad is unknown. Sources: E. W. Kettering,
  History and Development of the 567 Series General Motors Locomotive Engine, ASME 1951; EMD's booklet on locomotive
  power; an EMD fuel consumption table for 1,500 hp units.
- Tetz's Locomotive Traction, with its API 4, tells this mod, car by car, what the engine load of a diesel holds (its API 4). For a diesel it drives, the load already holds the generator's loss and the auxiliaries and the fuel is charged on it as it is; for a diesel it does not model, the game's own load is charged with this mod's 0.93 and auxiliary rise. Without Locomotive Traction the second kind is all there is.
- Tetz's Locomotive Traction: its diesel-hydraulics (RDC, MB-3750) burn their own fuel, idle included, through the game's own
  prime mover interface, so this mod adds no idle burn to them. Their Engine tab has Run, Shut down and auto start-stop: a stop
  sets the engine not running (no pull, no fuel, no rpm); the game's own fuel flag is left alone, so the exhaust, sound and air
  pump of a stopped one may keep going (not yet seen in game). Only an engine this mod stopped is started again by it.
- A slug of Locomotive Traction (a cabless unit with traction motors and no engine, fed by the diesel it is coupled to) is no engine here.
  It burns nothing and is never auto stopped or shut down. It has no Engine tab and no row in the Engine House or the feed, the fuel
  stand does not fill its small tank, and it makes no air. A slug makes no air, so a cut with only a slug in it is tied down. This needs Locomotive Traction, which says which units are slugs. Without it a slug is an ordinary diesel with an empty tank.
- Locomotives that the Electrification mod runs as electrics are left alone: no diesel charge, no auto start-stop. Such a unit has no
  Engine tab, no row in the Engine House or the feed, and the fuel stand does not fill it. Its air and handling stay as a locomotive's: it
  still feeds its cut, holds a train's air and counts as an engine for tie down. Its compressor runs at the game's own rate (an
  electric's runs off the wire, not the engine's RPM): when a unit is marked, the rate Real air pumps had set goes back, any notch Idle
  up held is let go, and this mod's engine sound, fans and heat let go too. A unit this mod had shut down before Electrification marked
  it is let go at the next step. The exhaust smoke is the game's own, as this mod's
  smoke setting shapes the diesel's. This needs the Electrification mod, which marks its locomotives; without it nothing changes.
  For other mods: a car is an electric to this mod when its saved key "ashenmare.electrification.e" (Car.KeyValueObject) holds a
  non-empty string, the profile id ("ef1"). Absent, null, empty or any other kind of value means a diesel. The key is read on every
  step and never kept, so marking or clearing a car takes effect within a second. Neither mod needs the other's assembly.
- Diesel smoke (setting: Vanilla, Realistic or Smoky; Smoky by default; this computer only, a visual): the game's diesel exhaust follows the notch
  over about 5 seconds and is never dirty. Realistic and Smoky (a shade darker than Realistic) add what a real diesel shows: every notch-up is a puff of
  dark smoke (the fuel rack opens before the engine's speed and air catch up), bigger for a bigger step; a heavy pull (a loaded start)
  and lugging (more pull than the notch's speed gives) add to it; after minutes of idle the stack carries a light oily haze and the next
  notch-up blows a bigger dirty cloud that clears over about a minute under load (wet stacking); and a worn engine (the car's own
  Condition) smokes up to twice as much. Every diesel in the base game is an EMD 567 with a Roots blower: its puff comes at once and
  clears in a few seconds. Locomotive Gearing's variants (ids like ashenmare/ld-f7a-g6215) count as their base model. A turbocharged engine puffs about twice as hard and for several seconds. An engine this mod doesn't know counts
  as in between. The game stops a standing engine's exhaust after 10 minutes of idle, so the haze shows before that. A player on another
  computer sees the puff, the haze and the wear, not the load smoke (the engine's pull isn't simulated there). The figures are design
  values for a look, not measurements. Vanilla is the game's own exhaust, untouched.
- Steam smoke (setting: Vanilla, Realistic or Smoky; Smoky by default; this computer only, a visual; needs Fire states): the game draws a steam
  stack from the throttle alone. Realistic and Smoky (a shade darker than Realistic) draw it from the fire this mod models. A good fire at a steady pull is a
  light gray at Realistic, a clear gray at Smoky, and the gray darkens as the engine works harder: from 100 lb of coal a sq ft an hour, it is a good deal darker by 150 (a Smoky engine burning 125 or more draws a black column all the time, not only after a firing; Realistic a dark gray). The volume of the smoke is not changed by this. A fire forced past what a grate burns cleanly (100 lb of coal a sq ft an hour, full at 150, the grate limit's default) gives a
  darker, heavier plume, and so does pulling at low pressure (under 90 percent of working). The fireman fires as the coal burns: each 2.9 lb of
  coal a sq ft of grate burned is one firing, a black puff that clears over about 15 seconds (at 150 lb a sq ft an hour, a firing about every
  70 seconds; at 100, about every 105; a standing fire seldom). A worn engine (the car's own Condition) smokes up to twice as much:
  a darker gray and more from each cause above. A banked fire is a thin light wisp while the engine stands (a banked or Out engine that cannot
  move shows none: the game stops its stack), and an Out fire is steam only. Another player's computer sees the same from what the host writes:
  the fire's mode, the coal rate and the pressure a few seconds old, and its firings are counted from that coal rate. The game stops the stack
  of an engine with no fuel or standing 10 minutes, so nothing shows then. A steam engine with 160,000 lb or more on its driving wheels is stoker-fed: it is
  never fired by hand, so it has no firing puff and no firebox door, and its smoke follows the burn alone (the forced fire and low pressure above). Lighter engines are hand-fired, and so is a switcher whatever its weight (an engine whose wheel notation in its description starts 0 and ends 0, like 0-6-0 and 0-8-0).
  The weight is the game's own weight on drivers (an articulated's engine sets added); the Fire tab's Firing row says Stoker or Hand-fired. Of the base game's steam engines, the D-46, F-71, C-46, C-55,
  B-65 Berkshire, P-43, P-48 and C-40 are stoker-fed and the other 15 are hand-fired (the S-23 and S-51 switchers among them). An engine whose description has no wheel notation goes by weight alone, and
  engines.json can say "firing": "hand" or "stoker" for any engine. The smoke's volume, at every setting: at the engine's own pull, what is drawn never has more than twice the game's own
  rate or 1.35 times its size (so where the game draws nothing, neither does the mod). The figures are design values for a look, not measurements. Vanilla is the game's own stack.
- Firebox door (setting: Firebox door opens when firing, on by default; the host's): on engines with a firebox door, the door swings open while the fireman fires. 20 of the base game's 23 steam engines have one in their definition (a cab click works it; the K-28T,
  K-35 and P-18 have none), and a modded engine can have one. The 12 hand-fired ones are the S-23, S-51, L-27, G-24, G-25, C-25, G-16, A-23, A-26, T-17, T-21 and T-22; the other stock engines with a door are stoker-fed. The host's game opens it at each firing (the firings of the steam smoke above: one every 70 seconds
  at a hard burn; a stoker-fed engine has none, so its door is never opened) and shuts it 6 seconds after the last, so firings closer together keep it open; every player sees it, and no other player's game writes it. It needs
  Fire states and a Hot fire; a Banked or Out fire never opens it. A door you opened yourself is left open and never shut by the mod, and one you shut while the mod has it open is left shut.
  An engine with no door is never touched. A modded model's door needs the model loaded on the host, so an engine far from the host shows none (a stock engine's door is found from
  its definition and does not). Turning the setting off, leaving the world or turning the mod off shuts a door the mod opened. A save made in the 6 seconds after a firing
  (the door is open then) loads with it open; click it shut where the engine has a cab click (a modded door may have none). The mod only shuts what it opened this session. It changes nothing of the fire, the fuel or the pull.
- Firebox glow (setting: Firebox glow follows the fire, on by default; this computer only): the glow in a steam engine's firebox follows the fire. The game only has it lit or dark; here a good fire is the game's look,
  a hard burn (up to the grate limit) is brighter and flickers faster, each firing is a short flare of about 6 seconds (hand-fired engines only), a banked fire is dim and slow, and an Out fire is dark, like an engine with no fuel.
  It needs Fire states. Another player's computer shows the same from what the host writes, a few seconds old. An engine whose model has no firebox glow is left alone. Turning the setting off, leaving the world or turning the mod
  off puts the game's own look back. The factors are design values for a look; nothing of the fire, the fuel or the pull is touched.
- Engine sounds from sound packs (setting: Engine sounds from sound packs, on by default; Engine sound volume, 100 percent of the pack's own, 10 to 150, though a source never plays above full: over 100 only lifts a pack whose own volume is under full; this
  computer only): a diesel can play a sound pack's whole engine sound: its idle and notch loops and the changes between notches, plus a start-up
  sound when it goes from stopped to running and a shutdown sound when it stops, whether by hand or by auto start-stop, from the locomotive, on every
  player's computer. This mod ships no audio. The sounds come from audio packs you install, such as DevilsReaper31's EMD 567 Prime Mover Audio Pack
  (Nexus mod 1935). Any folder in your Mods folder that holds Audio/PrimeMoverConfig.json and a WAV whose name starts "Start up" and one that starts
  "Shutdown" is a sound set, named by the config's displayName (the folder's name if it has none); the files must be 16-bit PCM WAV, mono or stereo,
  any rate. The packs are read when a world loads. A pack ticked off in Manage Mods is still found, so remove its folder to drop it. The config's
  lists are the game's own: 9 notch loops (idle and notches 1 to 8), 8 transitions up and 8 down; a longer list is cut. A sound the pack doesn't have
  (no such file, or one that isn't a plain WAV) is the engine's own for that slot, so a partial pack never goes silent; a set with no sound for a notch,
  on an engine whose own has none either, isn't used on that engine. A set's files are read the first time an engine uses it, once each, so that engine
  may pause for a moment then. With Automatic (the default) the GP7, GP9, F7 A and B and SD7, and their Locomotive Gearing variants, get the first set
  (by folder name) with 16-567 in its name or folder name, and the SW1 the first with 6-567; any other engine keeps the game's own engine sound and
  makes no start or stop sound. The Engine tab's Sounds row picks Automatic, None or one set by name for that locomotive: None is the game's own engine
  sound with no start or stop sound. The pick is saved with the locomotive, whoever may change the fire and engine controls may change it, and a set
  that isn't installed on a computer is the game's own sound on that computer. The sound plays through the game's locomotive volume, from the engine,
  and falls off with distance as the engine's own sound does. Each computer puts the set on the engine by itself, within a second of a pick, of the
  volume setting, of a model loading (a car that comes into view, a player who joins), and the engine's loop restarts when it changes. The game's own
  sound can play for that second. Turning the setting off, the mod off or leaving the world puts the game's own sound back. A sound profile another
  mod put on the same engine is left alone. The start-up sound plays before the engine idles: the engine's idle loop waits until the start-up sound is over (a shutdown during it cuts it short and the loop comes back), within a second of its end; an engine with no set, or None picked, has no wait. A start or stop sound cuts off the one still playing. An engine starting or stopping while it is out of view (its model unloaded by the game) plays no start or stop sound and counts as no error. Loading a game or joining one plays no start or stop
  sound for an engine already running or stopped, and an engine with an empty tank makes none. The engine's own start, stop, fuel and pull are not
  touched. The volume setting scales the pack's own volume (the pack's file says 0.7 for the 16-567B, so 100 percent here is 0.7 of full).
- Shut down and Run on the Engine tab. A shut-down diesel has no pull, no air pump and no exhaust, and burns nothing. The
  Auto Engineer won't run it, so start it first; its tag says "Shut down" (or "Auto stop") and its chat line says the same,
  in place of the game's "No fuel" and "All out of fuel." A tank that really is empty keeps the game's words.
  The stop note shows once for each shutdown: close it and it stays closed until the engine starts and stops again (the Auto
  Engineer would otherwise post it again every 2 seconds). A shutdown by hand also switches that engine's Auto Engineer off;
  an auto start-stop keeps the orders and the engine starts again when they are given or it is touched. In a consist, only the
  engine you shut down changes: a trailing unit has no Auto Engineer orders of its own.
- Auto start-stop (a switch on each engine's Engine tab, on unless you turn it off; saved with the engine): a diesel
  that stands still, untouched, for the "Idle before auto stop (game minutes)" setting shuts down. The setting runs from 1 to 60 and
  starts at 10. It counts game time, not real time, so a faster time multiplier stops it sooner and a Sleep or wait counts as idle time
  (a skip burns only the part of the setting not yet used). The count restarts when the engine moves or a control is touched, and at a
  world load. The game's own idle flag is a separate thing, 10 real minutes, and is not read for this; the exhaust and the dynamo still
  follow it. With the Auto Engineer on, the engine stops only when its orders want no movement (the game's own test: Road at 0 mph, Yard
  with no distance, Waypoint with no waypoint). A Waypoint order that has arrived keeps its mode and speed, so the engine shuts down
  after the setting and its tag says "Auto stop" in place of the game's "No fuel". The Auto Engineer keeps its orders and speed meanwhile,
  so a new waypoint (yours, or another mod's that writes only the waypoint) starts the engine and it goes at the kept speed.
  The Auto Engineer's own brake and throttle writes do not count as a touch.
  For other mods: an engine stopped this way has "off" true and "by" 2 in the car's saved value "_ashenmare.realistic-fuel-use" (1 is a
  stop by hand), with fuel in the tank. A tank that really is empty keeps the game's behavior.
- It starts again the moment anyone touches the controls (an Auto Engineer on is not a touch), the engine moves, or the Auto Engineer
  is given orders that want movement, before the Auto Engineer looks at it. A start restarts the count. An engine shut down by hand
  stays down until someone presses Run.
- Rex's Tool Box (RTB): only when it is among the enabled mods (found by its mod identifier, rex/components-enhancements; nothing of RTB
  is read), a diesel somebody else shut down burns no idle fuel and the mod leaves its fuel flag alone. That is read from the game's
  own state: the prime mover's Running flag is off (the game never turns it off itself), or its HasFuel reads false with fuel in the
  tank. Whether RTB's Shut down does either is only the game to show; if an engine RTB stopped still burns idle fuel, turn Diesel rates
  off as before. Without RTB nothing changes.
- Rex's Tool Box: an engine stopped with its Stop control burns no fuel, and the Engine tab, the Engine House and the feed show it shut down.
  Known limit: RTB's own exception for the BeeMan GP38 controller is not copied.
- A Sleep, wait or time jump counts as idle time (nobody can touch an engine during one): an idle engine with the Auto Engineer as
  above burns at most 10 game minutes of the skip, then shuts down.
- Before 0.5.0 there was also a railroad-wide Auto start-stop setting. It is gone: each engine's switch decides. If a save
  was last played with that setting off, the host's first load of it on 0.5.0 turns off the switch of every diesel that
  has none set, once, so nothing starts shutting down by surprise; engines bought later start with it on. A settings
  file that still holds the old setting is read as before and the setting is ignored.

- Notches like a crew (setting, on; diesel locomotives only): the game's Auto Engineer plans a throttle step to cost the next one 2 seconds, but every replan
  (about twice a second) forgets it, so it walked a diesel from idle to notch 8 in a few seconds. With the setting on the replan is told the real time
  since the throttle last changed, as the game already does for the brakes: one notch, then about 2 seconds, so 0 to 8 takes about 15. A step down
  is never held, as a crew would ease off at once. The Auto Engineer can lower the notch the moment it wants to, and only the next step up waits the
  delay (since 1.6.5, before that the game's own gate held a close notch by notch too, so right after a notch up the planner could only brake). A brake apply and the
  game's emergency stop are not held either. A diesel's start from a stand (the game writes its throttle outside the
  planner, every half second) also steps up one notch an interval toward the notch it wants; closing is never held there. A throttle changed by hand
  is never held, and the interval counts from it. A steam engine's regulator is never held: the game's own timing stands. It is the host's planner,
  so it is the host's setting on the host's computer. Off keeps the game's own timing.

- Notch delay (setting, 2 seconds, 2 to 10 in whole seconds, the host's, diesel locomotives only, needs Notches like a crew on). It is the least seconds between one notch and the next (since 1.10.2 the load meter, below, can make it longer).
  The replan, the start from a stand and the planner's own model all use it, so the plan never counts on a step the engineer will not make (the game's planner
  assumes 2 seconds after each step, and the mod changes that number inside each plan). At 2 it is the same 2 second step as 0.5.3.
  At 10 a climb from idle to notch 8 takes about 70 seconds. A step down is never held. A standing train gets its full starting pull
  from about notch 2, so a heavy train still starts on the first notches. A brake apply, the game's emergency stop and a throttle changed by hand are not held. A saved
  value outside 2 to 10 is read as the nearest end. A plan keeps the delay it began with, so a change takes effect at the next one.

- The load meter (since 1.10.2, part of Notches like a crew, diesel locomotives only, the host's). A crew does not notch up by the clock: it watches the ammeter. The Auto Engineer now reads
  the lead unit's traction motor current, per motor, the same figure as the cab's ammeter, and a step up waits until all of these hold: the notch delay has passed (at a crawl, under 3 mph, at
  least 5 seconds); the needle has come back to 0.9 of its peak since the last notch, or has not climbed for 4 seconds; the train is under the speed its plan has here; and, with Auto Engineer
  accelerates gently on for diesels, it is not already gaining speed at that comfortable rate. A step down is never held. The motors' ratings are not a bar of their own: on a grade the current
  is set by the pull the grade needs and not by the notch, so a bar at a rating would pin a heavy train at the notch it had; a needle that is over its rating and still climbing waits like any
  climbing needle, and one that has settled may go on. Before, a diesel whose motors load up slowly (Tetz's Locomotive Traction does, many seconds) could be walked up two or three notches a few seconds apart while its pull was still coming on, and outrun the gentle ramp. Where the meter cannot be read (an engine that is
  not the game's diesel kind, or a motor with no continuous rating) the clock alone decides, as before. Where Locomotive Traction 2.21.2 or later is installed, its own answer for how much of the
  notch's power the engine has taken up (LoadTakenUp, 0 to 1) is asked of every unit in the consist too: a step up waits until the least loaded unit is at 0.98. With an older Locomotive Traction or
  none that part is off. The gentle ramp itself is not changed by it: the planner builds its profile when a route is set, not as an engine loads, so a share read then would hold the ramp low after
  the engine had loaded. The debug log's notch-amps line says why a step up waited (gap, loading, rising, at-target, gaining, patience, not-start), with the amps, their peak since the notch, the motors' continuous and
  short-time ratings, the notch, the mph and the gain in mph a second, at most every 3 seconds. A wait for loading or for a climbing needle ends 20 seconds after the last notch whatever the readings say (the line then says patience), so a unit that never reports loaded or a needle that never settles cannot hold the throttle for ever; the gap, the plan's speed and the train's gain end by themselves. Since 1.10.3 the waits for loading and for a climbing needle apply only while the train is starting from a stop. A start begins when the train is seen under 3 mph and ends when it reaches the speed its plan has there, or when the throttle is closed while it is moving. Outside a start (a train that slows on a grade, a throttle another mod closed on the move) a step up goes on the notch delay alone, because a slowing train draws more current at the same notch and the needle would only be climbing for that; the line then says not-start. The numbers (0.9, 4 seconds, 5 seconds, 0.98) are first figures: nobody has yet logged a real
  consist's amps against them. Steam is untouched.

CONSOLE (cheats on, host)

/rfu on the selected locomotive; the host only, and only where cheats are on (a sandbox game, or /debug on).
/rfu shows its boiler, fire, whether it can move and the steam it makes against its maximum, and a Crew line while Hook Up
works the engine or water is borrowed. /rfu pressure 100 sets the boiler to 100 psi (0 to working), the temperature and
stored heat moving with it, and a lit fire then works it back to its level (a hot fire at its full rate, as after a pull). /rfu fire hot, banked or out switches the fire at once, with no relight cost and no wait: hot or banked bring the
boiler up to that level in one step, out leaves the steam to cool. A diesel only shows what the mod knows.
/rfu isn't in the game's /help list (the game lists only its own commands). Neither command touches an Auto Engineer order.

## The tab

Fire tab (steam): the fire's buttons, "Boiler 85 of 200 psi, rising, full in 42 m" (or "can move in 12 m" while it can't
start its train), "Relight" when Out, "Steam: using 4,210 lb/h, making 4,210 lb/h", "Max steam 20.5k lb/h" (steam figures from 10,000 lb/h read in thousands with one decimal, so the row keeps its width), "Glass 1,140 lb low" while the
fireman has borrowed water ("Glass 990 lb low, refilling, about 2 m" while the injectors feed more than the engine uses), "Grate 106 lb/sq ft an hour of 150, bed 38 lb/sq ft" (the coal burned an hour for each sq ft of grate against the Grate limit setting, and the coal lying on the grate, left off while none is saved; an oil engine reads "Grate 3.4k gal/h of 6.0k" for its burner, with no bed), "Coal 120 lb/h, 9 h left", "Water 310 gal/h, 3 h 10 m left", and a read-only Superheater row, Fitted or None. With a booster possible (STEAM: THE BOOSTER), a Booster row and the host's Buy booster or Remove booster button.
- Steam: using is all the steam drawn now (working, blower, air pump, turbo-generator, whistle); making is the fire's heat
  over the boiler's loss, as steam. At steady pressure they are equal; more is made while the pressure rises; with no fire
  nothing is made. Engine tab (diesel): Run and Shut down (reading "Shut down: auto start-stop" when auto start-stop stopped it), "Fuel 3
  gal/h, 120 h left", the engine's auto start-stop switch, and a Sounds row when a sound set is installed here (see DIESELS).
- Max steam is the most the fire can make: the Grate limit setting times the grate area, through the evaporation curve
  (a modern engine's own, STEAM: MODERN ENGINES).
  Ask for more steam than that and the boiler falls: the Boiler line says "falling 3 psi/min". That rate is an average
  over about 10 game seconds, so it follows a throttle change without flickering.
- "Can move in" and "full in": while a cold fire is being lit they follow the relight's own plan (one minute less each
  minute). While a steam hose warms the engine, or a lit fire climbs back under its level, they are worked from the heat going
  in, averaged over about 5 game minutes so the pump, the whistle or a donor's changing spare steam don't move them; a
  real change (fire banked, dumped, coal out, hose switched off) starts the average again at once.
- The purchase window lists a locomotive's engine figures too: a steam engine's Max steam (its grate and heating surface, sourced or
  estimated, in the tooltip), Boiler pressure, Superheated, Drivers (whole inches) and Top speed (the game gives a steam engine no fixed top speed: each one gets its main driver's inches plus 5 to 9 mph when it is set up, so the row shows that range), a diesel's Drivers. They are the Fire tab's figures at the current
  settings; the feed's designs map has the same for every design (Used Equipment can show them in its lot).
- The rate is this moment's draw: it drops when you stop, and shows the standing burn while parked.
- "Left" is the fuel on board divided by the average use over the last game hour, so it counts your stops and your hard
  pulls alike. It needs about 5 game minutes of history (the row says "left: measuring" until then, while there is fuel on board), and starts over after a refill.
- On a client the rates come from the host, updated every 10 game seconds at most.
- The game's cab pressure gauge still reads full pressure (the game shows the design figure there, not the boiler's).

## The engine house

A button on the top toolbar opens the Engine House: a window with every engine as a row, a Help tab, and
buttons that act on several engines at once. The game remembers its size and place. Nothing of it runs while it is closed; open,
it reads every engine once a second and changes only the cells whose text changed.
- The rows are the engines the game's roster lists (steam first, then diesels, each by name); slugs and engines with another
  mod's prime mover that this mod doesn't run are left out. Beside the name is the roster's own crew label (AE, MU, the train).
- A steam row: the fire (a dot and Hot, Banked or Out; "Out 40%" while the bed burns down, the share left), coal in the tender
  (a bar and tons of 2,000 lb), water (a bar and gallons), run time, the boiler (a bar against working pressure and psi; green
  while the engine can start its train, amber while it can't). A diesel row: Running, Auto stop or Shut down, fuel (a bar and
  gallons), run time, and a box for its auto start-stop (the Engine tab's switch: click it to change it).
- A bar is ten squares, lit by how full the tender or tank is (never none while there is any). Its color is how long that load
  lasts at the last hour's average use (or the last 5 game minutes' when that is more than double or less than half of the
  hour's; see below): green over 2 hours, amber from 1 to 2, red at 1 hour or less. Each bar goes by its own
  load, so on a steam engine the red one is what runs out first. A bar is also amber at 20% full or less and red at 10% or
  less (the game's own low coal, fuel and water marks); the color shown is the worse of the two. Run time is the shorter of coal and water. These are the Fire
  and Engine tabs' own "left" figures, which need about 5 game minutes of history on this computer and some use in the last
  hour. The colors are the game's own.
- A sudden change in use: after a long stand, a climb draws far more than the hour's average, and the time left would read
  hours too long. So when the rate over the last 5 game minutes is more than double, or less than half, the hour's, the run
  time (and the Fire and Engine tabs' "left") uses that recent rate instead; otherwise the hour's. It switches whole, not a
  blend, and the Per hour column stays the hour's average. Hover a run time that uses the recent rate in the Engine House to
  see it. It needs the same 5 minutes of history as before, and a refill starts the history over.
- With no such figure (the first 5 minutes, or an hour unused) a standing engine's run time is an estimate, marked ~, and colors the bars: Hot or
  Banked at the fire's standing burn, Out as if lit now with the relight paid (red and "Needs 1,620 lb" when the tender holds less
  than the relight takes: it still lights, and runs dry before the fire is made up), a diesel at idle. It leaves out the air pump, turbo-generator and leaks.
  Standing means the Auto Engineer is not driving it and it is not moving. A working engine with no last-hour figure shows a dash
  (a standing fire's burn is not what it uses), and its bars go by how full they are until the hour has history.
- Chips over the table turn columns on and off: Per hour (coal or fuel, the last hour's average; on to start with), Wake up (on
  to start with), Glass (water borrowed), Steam (used and made, lb an hour) and Relight (coal and time to raise steam from now;
  for an Out engine the coal is what the tender pays: the Fire tab's figure and the bed it lays).
  All, Steam, Diesel and Selected filter the rows; Diesel hides the water and boiler columns, Steam the Auto column.
- Click a column's title to sort by it, again for the other way, a third time for the usual order. The order is decided when you
  click (a title, a filter), when the window is first opened in a world and when the settings change, and kept between, so rows
  don't jump as the figures move; a new engine joins at the end until then. Rows with no figure for the column sort last both ways. Click an engine's name to jump to it.
- Tick rows with the box at the left (the box in the titles row ticks all or none). The buttons act on the ticked rows that are
  shown: Light, Bank and Out on steam engines (the Fire tab's Hot, Banked and Out), Start and Shut down on diesels, Auto on and
  Auto off on diesels' auto start-stop. Each engine is asked the way its own tab asks, so in multiplayer the host applies it and
  the host's chosen role decides: an engine you may not change is skipped, and the line under the buttons says how many were
  asked and how many were not allowed. An engine sold or removed in the last second is skipped. Dump fire stays on
  the Fire tab.
- Wake up: pick a time (hours and minutes, in steps of 5), tick the steam engines and press Wake up; Cancel wake up clears it.
  The row's Wake up cell shows "by 06:00", the time to be ready by (the fire is lit earlier, by each engine's own relight time),
  or in red why it wasn't lit (No coal, No water, No tender). The rule is under STEAM: THE FIRE.
- Every day: click a Wake up cell with a time to tick its box (the box fills). That engine is ready at that time every day
  until you untick it or cancel the wake up. Hover the cell to see what the box is.
- Fire states off: no fire, boiler, wake up or relight figures and no fire buttons. The mod off in the world: one line saying so.
- The Help tab is a short guide to all of this, with the numbers of the settings in force. A change to the settings (the host's,
  on a client), or the mod turned on or off in the world, builds the window again at once, the Help tab with it.
- The Engine House button setting shows or hides the toolbar button on this computer only. If the window or its button fails on
  a game update, it logs one line and stays off; the rest of the mod works.
- Toolbar: one ashenmare menu: on by default. With another ashenmare mod that has the toolbar button, the two share one "ashenmare" button; a click opens a menu with a row for each mod, A to Z. One mod alone keeps its own icon. The switch is shared by those mods: turn it off in any of them and each mod shows its own icon again. It is also a file, ashenmare-toolbar.split, in Documents\Railroader\Logs: when it is there the menu is off. If the menu can't be made, each mod keeps its own icon.
Not yet seen in game (0.5.0): how the bars, dots and boxes draw.

SETTINGS (Preferences > Mods > Realistic Steam and Fuel Use)

Enabled (on). Honest steam rates (on). Fire states (on). Out to Hot, minutes (120). Banked to Hot, minutes (30). Restart
steam, percent (15, 0 to 30). Open cocks waste, percent (15, 0 to 50). Air leaks (on), Brake pipe leak, psi a minute (1.2, 0 to 20) and Parked brake bleed-off, psi a minute (0.3, 0 to 30): AIR LEAKS, the host's. Real air pumps (on), Air pump rate, a multiplier (1, 0.25 to 4), Join MU main reservoirs (on) and Idle up for air (on): AIR PUMPS, the host's. Tie down standing cars (on): TIE DOWN STANDING CARS, the host's. Minimum pressure, percent of working pressure an engine needs to start as well as its train's need (0, off; 0 to
100). Grate limit, lb of coal per sq ft of grate an hour (150, 20 to 500). Banked level, percent of working pressure a
banked fire holds (45, 5 to 95). Hot standing loss, percent of the boiler's own heat loss a hot fire burns for (100, 100
to 500). Lit fire relight, percent of a cold start's coal per BTU that a relight from a banked fire costs (70, 10 to
100). Starting resistance, lb a ton to start a train (25, 0 to 200). Boiler cooling, percent of the boiler's heat loss
(100, 25 to 400). Engine data from mod packs (on). Hook Up (on). Gentle piston speed loss (on, the host's: STEAM: POWER AT HIGH PISTON SPEED). Modern steam power (on, the host's: STEAM: MODERN ENGINES). Trailing truck boosters (on) and Booster price, percent of the period price (100, 0 to 300, 0 is free): STEAM: THE BOOSTER, the host's. Injector trick (Cautious; Off, Cautious or Bold). Injector size, how much the injectors can feed against the most steam the fire makes (1.3, 1.3 to 1.5; a real injector was sized 1.2 to 1.5 times the boiler's evaporation, and it only limits how fast a low glass refills). Slack start, cars behind the engines that
take starting resistance at once (10, 0 to 200; 0 is the engines alone, 200 any real train whole). Auto Engineer accelerates gently (on), Comfortable acceleration (0.30 mph a second, 0.10 to 1.50) and Also for diesels (on): AE ACCELERATION, the host's. Diesel fuel rates (on;
the idle burn and the diesel's loaded rate). Fire and engine controls: the lowest role that may
change a fire or an engine in multiplayer (Trainmaster; the same level the game asks for to skip time). Engine House button (on): the
toolbar button of THE ENGINE HOUSE, on this computer only (it is not one of the host's settings). Toolbar: one ashenmare menu (on): the
shared toolbar button, see THE ENGINE HOUSE; this computer only too. Whistle follows boiler
pressure (on): THE WHISTLE, on this computer only too. Auto Engineer notches like a crew (on) and Notch delay (2 seconds, 2 to 10): THE CREW, the host's. Diesel smoke and Steam smoke (Smoky;
Vanilla, Realistic or Smoky each): DIESELS and STEAM SMOKE, on this computer only. Units (US or Metric) and Pressure in Metric (bar or kPa): UNITS, on this computer only. Firebox door opens when firing (on): see DIESELS (the Firebox door bullet), the host's. Firebox glow follows the fire (on): see DIESELS (the Firebox glow bullet), this computer only. Superheated repair parts (15): see STEAM: HONEST RATES (Superheated upkeep), the host's. Engine sounds from sound packs (on) and Engine sound volume (100): see DIESELS, on this computer only too. Debug log, for bug reports (off): see DEBUG LOG.
Honest rates off and fire states on gives the game's own running steam, with the fire burning for it and the boiler's
balance as above. Both off gives the game's own steam fuel use.
Grate limit to Boiler cooling, six in all, are the model's judgment numbers, set to the values this text describes; each takes effect at once on every
engine, and the host's apply to every player. What they change, and nothing else: the grate limit is the most the fire can
burn (a lower one makes hard work draw the boiler down sooner); the banked level is the pressure a bank settles at (60%:
105 psi on a C-25) and what a relight from it starts from; hot standing loss is extra heat a hot fire burns that goes up
the stack (the boiler's own loss is 100, and not lower: the fire can't burn less than the boiler loses and hold pressure),
so it changes a hot fire's coal, and the loss and the stack's waste in the feed (the loss to the air stays the boiler's own; the waste
is its own key), and nothing else; the lit fire relight is the coal per BTU of a relight from a banked fire
(100%: a settled banked C-25 to Hot about 240 lb, not 175); starting resistance changes what a train needs to start; boiler
cooling scales the loss everything else takes from (cooling, the bank's bed, a hot fire's standing burn, the relights'
side burn), so it is the one to change for a better or worse lagged boiler, and an engines.json loss figure is scaled by it
too. Very large losses with a small grate limit make a boiler that can't reach working pressure, which is what those
numbers ask for: extreme settings together (a grate limit of 20 with a hot standing loss of 500 and cooling at 400, say) can
leave a big engine unable to hold pressure at all, and it takes a long while to recover from a hard pull.

## Debug log

The "Debug log (for bug reports)" setting is one switch for every ashenmare mod that has it: turn it on in any of them and
it is on in all, now, and it stays on after a restart until you turn it off. While it is on, the mods write one file per
game session, Documents\Railroader\Logs\ashenmare-debug-<date>-<time>.log (Linux/Proton: the same folder inside the
game's Proton prefix). To report a bug: turn it on, play until it happens, turn it off, and send the newest file. Each
line is a time, the mod, what it decided and the numbers it used. It holds no chat, no player or company names, and
this mod's lines carry no home folder, account name, machine name, Steam id or address (a path is cut to what follows
Railroader). A file stops at 5 MB and the next one starts; files older than 7 days go, and the oldest go past 100 MB in all
(this session's files always stay). With the setting off nothing is written and nothing extra runs.
Here: a line a game minute for each engine with its fire or engine, the rates it was charged, the tender and the time left
(the hour's rate, the last 5 minutes' rate, and which one the run time used); a line when the run time changes between those two,
when a tender is refilled, when a fire is changed, when a diesel is shut down or started and why, when a hand shutdown switches the
Auto Engineer off, and when a diesel's stop notice is posted or held back; each Auto Engineer notch change and each time its next
step is held back; and for the smoke, each exhaust's engine and kind, each notch-up puff, and a stack gone half wet at idle; for the steam smoke, each engine's first read, each firing and each change of the fire's case (hot, forced, low pressure, banked, out); for the firebox glow, each change of its state; for the superheated upkeep, an engine's first scaled repair; for the engine sounds, each start or shutdown with the engine's kind, its pick, the set and the volume, and each time a set is put on an engine or taken off, with the number of its 25 sounds the pack lacks; and each time a firebox door is opened or shut. For the air: each engine's pump rate when it changes, the units joined in multiple, a line a minute for the leaks when the number of cars bleeding changes (with one car's brake pipe and one car's cylinder before and after), each cut tied down (why, and which cars were braked), each release of the mod's hand brakes (the engine, its main reservoir and the feed pressure), each tied cut that moved, and each hand brake of the mod's that someone else released. Also a line a game minute for each engine or heater car that heats cars (the cars, the steam, the temperature outside) and for each heater car's water and fuel, and a line when an engine's lamps go dark or light again, when its exhaust beats go silent, when its own hand brake is held or let go and each time a release is refused, when a diesel's fans are told to stop or turn, when a diesel's model loads without counting as a touch, for each price the mod changes, and for the F7B Steam Generator Car's paint rows at the load. Engines are named by the game's car id, never by a name
you gave them. In multiplayer each player's log is what that player's own game did.

## Multiplayer

The host runs everything: the fuel, the fires, the engines, the boilers. The host's settings apply to every player,
and a change to them reaches every player at once. The host writes each boiler's pressure when it has moved about a psi
from what the other players carry on with, and whether the engine can start its train.
- A player with the mod sees the tabs. At or above the host's chosen role they can change fires and engines; the game
  itself checks the role on the host and refuses anyone below it. Below it they see the rows, no buttons.
- Every player needs this mod, and the Oil Conversion pack too. The mod adds a steam plant to the map for each charging point switched on, the steam charge load and keys on the cars, and fireless engines and the heat state need the mod's code on every machine, so the game refuses a join without it. The host still works everything out; the other players' copies show it.
- If the host doesn't run the mod, it stays off for everyone: the game matches a joining player's mods to the host's.
  If the host's copy stops for errors mid-session, it turns off for its players too.
- Wake up and the Engine House's Auto box need the host on 0.5.0. With a host on 0.4.2 a 0.5.0 player's wake up is not taken
  (no row ever shows a time) and the old railroad-wide auto start-stop setting still decides.
- On another player's screen an Auto Engineer engine's regulator lever shows the throttle the Auto Engineer asked for,
  not the regulator the host's engine is working at; the reverser is the host's.
Played with a host and one player (0.4.0, 11-10).

## For mod authors

To give your engines real boiler figures here, put a file named exactly realistic-fuel-use.json in your pack's own folder (beside its
Info.json), in the same format as engines.json: by engine definition id, any of grateSqFt, heatingSurfaceSqFt, boilerWaterLb,
boilerSteelLb, heatLossBtuPerHourF, superheated (true or false), firing ("hand" or "stoker"), cylinders, fuelOnDrivers (CYLINDERS AND GRIP), fuel and fuelEfficiency (OIL FIRING), airPump and dynamo (true or false, default true; FIRELESS ENGINES). The fields that change the pull (valves, power, feedwaterHeater, steamLbPerHour) are read from your file whatever the player's Engine data from mod packs setting says, so every machine in a game works the same pull; the player's own engines.json and engines folder cannot set them. It is plain data: the mod reads only that file, from the packs
the game has enabled, and never loads or calls anything of yours. The player can turn it off (Engine data from mod packs) and their
own engines.json and engines folder win over it. Between two packs, the later pack identifier in plain order wins per field, and
the log names both.

The rule an engine's pull follows. The game's own falloff is a boiler rule of 1916 and holds a big engine of the late 1930s well under what it made on
test. Your realistic-fuel-use.json can say "power": "modern" or "power": "1916" for an engine, with the figures a modern engine needs: grateSqFt and
heatingSurfaceSqFt (the evaporating surface, fire side, without the superheater), superheated true, and where you have them feedwaterHeater (true) and
steamLbPerHour (the most steam it makes at the default grate limit). Never for an articulated engine. Example:
{ "yourpack/yourengine": { "power": "modern", "grateSqFt": 70.0, "heatingSurfaceSqFt": 3686, "superheated": true } }
The order, lowest first: this mod's own table, this mod's own file for third-party engines (built in; it marks the Pennsylvania K4s and M1 of the
rlw pack), the packs' files by identifier, then the player's engines.json and engines folder, which cannot change the pull. So your "power": "1916" over
our file's "modern" for an engine takes it back to the game's rule. The pull's marks count from a pack whatever the Engine data from mod packs setting
says on a player's machine; that setting leaves your other figures off the boiler.

To tell the smoke what kind of engine a modded locomotive is (the game's definitions carry no parent id, so an engine it doesn't know
counts as in between), you can create smoke.json in this mod's folder: {"<definition id>": "roots"} (or "turbo", or "neutral"), read at each
world load. It is a second optional file like engines.json: data about engines, not a setting. A base model's id there also covers its
Locomotive Gearing variants.

## For other mods

A read-only feed, RealisticFuelUse.Api: per locomotive the fire or engine state, boiler pressure and temperature, the heat
balance's figures, rates and hours left. FEEDS.md in this folder has every key. Its api is 3 since 0.5.0: autoStartStop
changed meaning (it was the host's setting, now it is true whenever the mod is on) and is listed in the feed's changed map.
RealisticFuelUse.Api.PressureFraction(carId) (1.4.0) gives a steam engine's boiler pressure as a share of working pressure, 0 to 1, or NaN when it is not known; FEEDS.md has the details.

A steam engine's bought booster is in the feed too since 1.9.3 (booster, boosterLb, boosterCutoutMph, boosterAxleLb). A heater car's tanks and steam are in the feed too (heaterCars). A mod on the host can top up a diesel's generator water by raising the key named in aux-fuel-cars.json (engineTanks, which Aux Fuel Cars 2.3.0 reads), up to the capacity key beside it; FEEDS.md has the contract. Another mod can ask for a fire or engine change too. REQUESTS.md in this folder says how.
A pack that wants to add oil engines or mark a boiler superheated will find how in OIL-ENGINES.md in this folder.

## What it saves, and removing it

Saved with the game, as entries the game itself ignores. On a locomotive (every key below begins _ashenmare.realistic-fuel-use,
and the state dictionary is the key itself):
- its fire and boiler (pressure, temperature, a relight under way, whether it can start its train, water borrowed from
  the glass), superheater mark and diesel state, the time its coal ran out, the coal on the grate and an Out bed's start,
  and a fireless engine's water store (w);
- the Heat valve switch (th), the steam share's switch and its two engines and rate (hs, hd, hg, hr), and the time it
  was delivered cold (arr);
- its current rates for the other players' windows (.draw), the steam it gave its cars (.heat), and a diesel's steam
  generator tank (.gen-gal, its size .gen-cap);
- its main reservoir's pressure (.mr), written at each save and taken out again at the load that uses it (the game does not save it);
- a request a player made for it, until the host takes it (one left over is cleared, never carried out), the host's answer
  to the last request it took (REQUESTS.md, .request-result), and the sound a player picked.
On each passenger or baggage car with a steam line: its own inside temperature (.ct). On a steam heater car: the Heat valve switch (th) and the steam it gave its cars (.heat); its water and diesel are the car's own loads.
In the world: one entry with the host's settings, for the players who join, and one ("air") with the air the boilers work in.

Saved in the map, not in a key: the Sylva Paperboard Steam Plant industry (its coal unloader and its Steam Charge load,
ashenmare/hp-steam) and the water column beside it, both added by this mod's map patch. Since 1.9.4 also the Whittier Saw Mill
Steam Plant and the Bryson Steam Plant (at the engine service, or, with the Bryson Steam Electric Plant mod installed, at its
engine terminal; the same industry either way, so its pile stays if that mod is added or removed) and the Gov Island Steam Plant,
with their columns, and since 1.9.9 the Snowbird Paper Steam Plant at Andrews with its column. Each is an industry of its own, and the two works and the mill are left exactly as their own mods and the game made them.

Without the mod a steam heater car is a car whose definition the game no longer has. The game then drops an owned one when the save loads, logs "The car will be missing" and cuts its consist, and its price and loads are lost, so sell it first. Going back to a version before 1.12 drops the baggage heater car the same way. Every engine runs again at the game's own rates, a fire that was Out is hot again, a shut-down diesel runs,
and the steam heat and the cars' temperatures are gone. The steam plant and the water column are gone from the map. Coal
cars waybilled to the plant lose their destination, so send them on; only the game can show what it does with a waybill
whose industry is missing. A fireless engine's pounds of steam are a load the game does not know without this mod (it logs
an unknown load on that engine), so remove fireless engines first.

## Compatibility

It replaces the game's steam fuel step and adds to the diesel's, looks at Auto Engineer orders before the Auto Engineer
does (to start an auto-stopped diesel first), scales the Auto Engineer's planned steam pull, sets its steam cutoff and
starting throttle and trims a steam engine's regulator under it (Hook Up), and checks a release of a steam engine's own handbrake. Another mod that changes the Auto
Engineer's cutoff, or a steam engine's regulator, will clash with Hook Up (turn Hook Up off). It should work beside Auxiliary Fuel Cars (that mod
tops up after the fuel step), but the two haven't been tried together. Another mod that changes steam or diesel fuel use
will clash. The game's debug fuel overlay shows the game's own steam figures, and 0 for diesels while this mod charges
their fuel.

It changes the Auto Engineer's plan for speeding up (the game's climb limiter, in SpeedProfilePlanner) and nothing else of its planning. A mod that changes the same limiter will clash with it (turn Auto Engineer accelerates gently off). AE Holds Power and Highball work beside it, see AE ACCELERATION.

Diesel Compressor RPM (Doc): it runs the air itself, so with it loaded (and running) this mod's air leaks stand down, one line in
Player.log says so, and the steam pump's rate is left to that mod: this mod writes no compressorRate then. It keeps the HasFuel
gate (the pump makes air from a third of working pressure) and its steam charge for the pump, and gives that mod the boiler pressure
share (RealisticFuelUse.Api.PressureFraction). Read from its 1.2.6 source: its steam pump gate is the engine being able to start its
train, not this mod's from-a-third rule, and it takes coal and water for the pump itself; whether a later version changes that is
for its page. With its air leakage switched off nothing leaks at all while it is loaded. Only the game can show the two running together.

## Sources

W. F. M. Goss, Purdue University: Locomotive Performance and High Steam Pressures in Locomotive Service (1907),
Superheated Steam in Locomotive Service (1910). Steam properties: IAPWS-IF97. Starting resistance: AREMA, via a railway
engineering text. University of Illinois Engineering Experiment Station: tests of a
Consolidation (2-8-0 No. 958, 1912) and of a Mikado (1917); Bulletin 65 (1913: Pennsylvania classes K-29, H6a, B1 and E2a on the
Altoona test plant) and Circular 8 (1918, the 1916 recommended practice of the American Railway Master Mechanics'
Association). Pennsylvania Railroad Test Department Bulletin 10 (class H8sb, 1914). Westinghouse air pump ratings via the International
Correspondence Schools and Blackall's air brake catechism. Locomotive data from Wikipedia's class articles (41 classes).
Diesel idle and load: EPA Environmental Technology Verification (GP40-3), North Carolina DOT and NC State (Frey) on-board
measurements, CARB, Union Pacific and CSX idle studies, and the BNSF Vancouver idle-reduction report.
Arthur J. Wood, Principles of Locomotive Operation and Train Control (1916), Fig. 12: the speed factor table of the American Locomotive Co.
Railway Age, March 8 1941, pp. 405-410: the Altoona test plant's runs of the Pennsylvania Railroad's K4s Pacifics, piston valve and poppet valve.
Railway Age, September 6 1941, pp. 377-379 and June 26 1943, p. 1250: the New York Central's L-3 Mohawk, estimated and on the road.
Railway Age, March 10 1928, pp. 575-579: the speed curve of a modern engine and the Type E superheater's steam rate.
Railway Age, June 14 1926, p. 1783: the booster's pull at each speed (read off the graph).
Railway Age, June 17 1937: the Franklin Type E booster's speeds, cut in up to 21 mph and worked up to 35 mph.
Railway Age, January 1 1938, p. 51: the booster's price, one order of the same engine with and without it.
Railway Age, March 8 1941, pp. 405-410: the K4s plant tests, for the modern boiler's fire and evaporation.
Railway Age, June 26 1943: the L-3's road test, 4,120 drawbar horsepower at 58 mph.
RLHS Scrapbook Series 1 vol. 5, the builder's specification sheet of the L&N M-1: the B-65's grate, 90.2 sq ft.
Railway Mechanical Engineer, July 1917, p. 383: the Southern Ss (the F-71), grate 88 sq ft and superheater 1,341 sq ft.
Railway Age, March 8 1941, pp. 405-410, Fig. 3: the piston valve K4s No. 5341 at 70,000 lb of steam an hour, for the Express engine's curve (read off the graph).
Railway Age, October 11 1924 and May 16 1925: the Southern Ps-4 (the P-48), its cylinders, drivers, pressure, pull and weight. William C. Fitt, Southern Ps-4 Class Pacific Locomotive Drawings (Wildwood, 1973): its grate, heating surface, Type A superheater, air pump and Elesco feedwater heater (the 1926 engines, whose six-axle 14,000 gallon tender the game's P-48 has). Its steam figure is reasoned from the K4s test. The B-65's feedwater heater is Locobase's too (49).
Every constant and its source is listed beside it in the mod's code.

## Install

Unzip so the RealisticFuelUse folder sits in Documents/Railroader/Mods over the old one, turn on Allow DLL Mods
(Preferences > Features, Experimental section), restart, then tick it in Main menu > Mods > Manage Mods. On an existing
save choose Keep My Current Mods.

Your own files in the mod's folder (settings.json, engines.json, smoke.json and an engines folder) are not in the zip, so
unzipping over the old folder keeps them. If you replace the folder instead, copy those files across first: without
engines.json the engines you described fall back to the mod's estimates, with no message.

MIT licensed. Includes Harmony (MIT), see THIRD-PARTY-NOTICES.txt.

## Air leaks (1.4.0)

The game's air never leaks. With Air leaks on (the default) the host takes air out of every car and locomotive in the
world, in two ways, so a long train really draws on its pumps:
- Brake pipe and hoses: once a second each car's brake line loses (the Brake pipe leak setting, 1.2, plus 0.15 for each hose end
  connected) x a condition factor, in psi a minute. The factor runs from 1.85 at 0% condition to 0.75 at 100%. A mid-train
  car with both hoses connected loses about 1.1 at 100%, 1.95 at 50% and 2.6 at 10%. With a locomotive cut in, its feed valve tops
  the pipe up from the main reservoir and the pump cycles to make it back; without one, the pipe just keeps falling.
  A car with charged air that is in a train but not on the engine's air (its hoses not joined, or an angle cock closed) has
  such a pipe. It leaks down, the car's own valve sets its brakes within a few minutes, and they stay set for as long as a
  working engine is in the train. The Auto Engineer then stops with "Brake applied beyond brake line" and a train driven by
  hand drags those cars. Join the hoses and open the cocks, or bleed the car. Cars the game has just placed are charged
  cars of this kind. In the base game they roll free.
- Unattended brake cylinders: when no locomotive on the cut is cut in with fuel and over 20 psi in its main reservoir, and
  the brake pipe is not charging the car (the pipe under 20 psi, or not above the auxiliary reservoir by more than 0.1),
  each cylinder loses (the Parked brake bleed-off setting, 0.3) x a condition factor, from 1.6 at 0% to 0.8 at 100%: about
  0.24 psi a minute at 100%. While the brake is set the car's auxiliary reservoir, two and a half times the cylinder's
  size, stays open to the cylinder and makes most of that up, so the pressure you read falls about 0.07 psi a minute. A
  good car lets go from 50 psi in about 12 hours (about 6 hours at 0%). Those times are from a model of the game's brake
  valve, not measured in the game. Each cut's cylinders are bled once a minute, a minute's air at a time (1.6.2), so parked
  cars rest in between and cost the game nothing. A car left on a grade
  without a hand brake then lets go and can roll (it is taken out of rest; its stopped time is left alone, so a train standing at a platform still counts as stopped), as real cars did; a car with its hand brake applied holds.
  The 0.3 is reasoned, not copied: the 1950 AB single car test code caps brake pipe leakage at 2 psi a minute a car (via the
  Heritage Rail Alliance's RP-002-21, pp. 8 and 11) and no period source gives a typical cylinder rate, so it is set from the
  hours scale the rules imply (the FRA's off-air re-test at 4 hours in 2001, 24 hours in 2020) and Ludy's 1918 note (p. 116) that
  air should never hold a car "longer than ten minutes" on trains on air. 1.4.0 to 1.5.1 used 2.2 (Diesel Compressor RPM's
  default, about an hour and a half by the same model); 1.5.2 moves a settings.json that still has exactly 2.2 and no bleedDefaultMoved line to 0.3 once
  at load and adds that line, so a later 2.2 you pick stays. Any other value you saved stays as it is.
The brake pipe rate is Diesel Compressor RPM's default and its formula, and so is the cylinder's condition factor. A rate of 0 turns that leak off. Only the host's settings act,
and the leaks are taken from the host's air, which the other players receive as they do any air.
The steam pump's own steam (1,400 lb an hour flat out, while it runs) now pays for these leaks, because the pump runs more. There is
no separate leak steam any more. Air leaks off, or the mod off, leaves the game's air as it was.
Replacing airLeakPercent: the old setting (a steam charge for an assumed leak, percent of the FRA limits) is gone. A settings.json
that still has it is read once into the new switch when it has no Air leaks entry: 0 becomes Air leaks off, any other value
Air leaks on with the default rates. Nothing else of it is kept.
Modeled on Diesel Compressor RPM by Doc (MIT license): the two leaks, their numbers and the rules for when a set's air
is woken are its own, written here from its published description and source. No code of it is copied.
With Diesel Compressor RPM running this mod's leaks stand down and its pump rate is left to that mod, see COMPATIBILITY.
Only the game can show the pump cycling in a real train and cars rolling after the bleed; the rules and numbers are checked
against the game's own air classes and hand-worked figures.

## Air pumps (1.6.0)

In the game every engine has the same air pump: 0.5 psi a second into its main reservoir. With Real air pumps on (the default)
each engine pumps what its real pumps did.
- Steam engines. One 9-1/2 in. pump is 0.38 psi a second, slower than the game's; two are 0.77; one 8-1/2 in. cross-compound
  is 1.29; two are 2.58. The boiler's pressure share is on top, as before (a pump on low steam is slow). A simple pump adds
  nothing while the boiler is under the main reservoir's pressure plus 15 psi: it cannot pump far above its own steam.
  So a Banked engine with simple pumps stops short. Banked holds 45% of the working pressure by default, 90 psi on a 200 psi
  boiler, and its main reservoir then stops at about 75 psi, under the brake pipe's 90. Its train line does not fill, its
  own hand brake stays held (Air until pressure).
- Diesels. The compressor turns with the engine, so its rate follows the RPM: F7 and SW1 0.5 at idle, GP9 0.65, SD7 1.02, and
  about three times that at full speed.
- Idle up for air (on). A diesel standing still, its engine running and its compressor working, while the train's air is short,
  runs up to the 5th notch with the reverser in neutral, as the EMD manuals say to pump up a train, and goes back to idle when
  the air is charged. Neutral gives no pull. The RPM, the sound, the fuel and the pump follow the notch: the pump gives about
  twice its idle rate, and a 1,500 hp unit burns about 5.8 gal an hour against 3.5 at idle. Short means the brake pipe more than
  2 psi under the feed valve's setting, or the main reservoir more than 1 psi under the compressor's cut-in. It lets go when
  the pipe is within 0.5 psi of its setting and the main reservoir is within 0.5 psi of the compressor's cut-out, so it does not
  stop and start again at the cut-in. It also lets go when the pump has not been working for five seconds: the game can stop a
  pump early when a train's cars change, and then no notch makes air. It waits for three seconds of short air before it starts, so a lever passed through
  neutral does not start it. A train that only makes up its leaks never reads short (except in the Auto Engineer's wait, below). With the debug log on, a line idle-up-skip says which condition stopped it when the air was short or the Auto Engineer was waiting. The brake pipe it reads is the lead
  unit's own, which sits close to its setting while the main reservoir feeds it: the main reservoir is what shows a long train is
  still drawing air.
  It leaves your engine alone when you have set the throttle or the reverser. It lets go at once when you or the Auto Engineer
  move either, when the train moves, when the engine stops or the unit is cut out, and when the Auto Engineer is switched off
  (it waits 90 seconds before it starts again).
  It also charges while the Auto Engineer waits to depart: given orders on a long train, the Auto Engineer releases the train
  brakes and waits until the brake cylinders are under 5 psi, and the engine idles up through that wait. It reads the wait itself at every look, so it works for a departure given right after loading a save. It lets go when the wait
  ends, or at the Auto Engineer's first lever write, the reverser, and the departure is the game's own. The lead's brake pipe
  reads charged long before the rear cars' brakes are off, so while the Auto Engineer is waiting the air counts as short. Your saved throttle and reverser are never written: the notch is the engine's
  own and a save does not carry it. While it idles up the cab shows notch 5, so a throttle key steps from there. It does not
  act on an engine that has no pump row (the NW2 has none), with Real air pumps or Diesel fuel rates off, with Diesel
  Compressor RPM loaded, or on a slug. Auto start-stop does not stop an engine while it idles up. Steam engines have nothing to
  raise: their pump does not follow an engine speed.
  Units in multiple: the lead decides and the units behind it copy its notch, so all idle up together (their main reservoirs are
  joined) and let go together, up to a second after the lead. A game bug is fixed with it: with the lead in neutral, every unit
  behind it went to forward at the lead's notch and pulled. They now stay in neutral with the lead, with or without this
  setting, whatever kind of unit leads or follows.
  In multiplayer the host decides and every player's copy puts the same notch on its own engine, so all see and hear it.
  With Tetz's Locomotive Traction the mod's fuel figure for a unit that reports its own load may not rise with the notch (it
  reads the idle figure, 3.5 for 1,500 hp); the RPM, the sound and the pump do.
  Not seen in game yet: the sound, the cab lever, how long a real train takes to charge, and how the Auto Engineer's start
  looks with it. The rest is checked against the game's own code.
- Which engine has what: S-23, G-24, G-16, C-25, A-23, T-17 and T-21 one 9-1/2 in. pump; D-46, G-25, T-22 and P-18 two; S-51,
  F-71, L-27, C-46, C-55, K-28T, K-35, A-26, P-48 and C-40 one cross-compound; B-65 and P-43 two. An oil-fired twin and a
  Locomotive Gearing variant have their stock engine's. Another mod's engine keeps the game's 0.5.
- A long train stops gaining at about 1.2 psi a second: past that the brake pipe sets the pace, not the pump. So a second
  cross-compound charges 31 cars no faster than one.
Air pump rate multiplies every pump's rate (1; 0.25 to 4). Real air pumps off is the game's 0.5 on every engine.
Join MU main reservoirs (on): diesel units in multiple (the MU switch on, behind a lead unit that is cut in) share their main
reservoirs, as the equalizing pipe between real units does, so every unit's compressor helps charge the train and a lead
unit that is shut down is still fed by the units behind it. Steam engines are never joined, double-headed or not.
Only the host's settings act. With Diesel Compressor RPM running the pump rates are that mod's; the join still acts.
Where the numbers come from:
- The scale: the game's freight car holds 3.18 units of air, a 50 ft car with K brakes 3,292 cu in (Freight-Car Brake
  Equipment, International Correspondence Schools, 1935), so a unit is about 1,000 cu in and 1 psi a second into the main
  reservoir is about 102 cu ft of free air a minute. Reasoned from those volumes, not stated by any source.
- Steam pumps flat out on 200 lb steam against 130 lb: 9-1/2 in. 39, cross-compound 131 cu ft a minute (The Westinghouse
  Air-Brake Handbook, International Correspondence Schools, 1913, p. 46). That two pumps give twice one is reasoned.
- The stall: a 9-1/2 in. pump needs 100 lb of steam for 85 lb of air (the same handbook, 1918, pp. 56-58).
- Diesels: 178 cu ft a minute at 800 RPM (EMD manual 2312, 1951, p. 102; EMD Specification 8018-A for the GP7, 1949, which
  also gives 60 at 275 RPM), 234 at 835 (EMD GP9 manual, art. 108), 356 at 800 (EMD manual 2314); idle is 275 RPM. Those are
  displacement; 85% delivered is an estimate.
- Idle up for air: throttle to the 4th, 5th or 6th notch with the reverser in neutral (and the generator field off, which
  neutral does here): the SD7 manual art. 208, the F7 manual 2310 p. 204 and the E9 manual of 1954. The 5th is the middle one.
  The 2 psi, 1 psi, 0.5 psi, three seconds and 90 seconds are this mod's own judgment, not from a source. The NW2's compressor
  is listed as a Westinghouse 3C2C on American-Rails.com, but listings of that kind disagreed with EMD's own manuals for the
  SW1, F7 and SD7, and no capacity or speed was found for the NW2, so it keeps the game's flat 0.5.
- Which engine has what: sourced for two only (the C-55's cross-compound, Railway & Locomotive Historical Society
  Bulletin 98, 1958; the F-71's second pump on Saluda, a later fit, not modeled). The rest is read off the game's own models:
  one moving piston rod is a simple pump, two rods side by side a cross-compound. S-51, C-25 and B-65 have no pump in their
  model and are set by size and era. The D-46 is as built (two simple pumps); its rebuilt option shows a cross-compound.
- The real thing was slower still: "about twelve to fifteen minutes for a train of thirty or forty cars" with almost no leaks
  (Modern American Railway Practice, vol. 3, 1908, p. 31).
Only the game can show the charge times in a real train; the rates and the join are checked against the game's own air classes.

## Tie down standing cars (1.6.0)

With real air leaks a parked car's brake cylinder bleeds off, so cars left on air alone let go in time. They then stand only
until something wakes them (a car coupled on, or taken from the cut), and roll. So the crew ties them down, as real crews do.
With Tie down standing cars on (the default):
- Cars standing with nothing that can make air (no engine, or only engines with the fire out or shut down) get hand brakes set, once they have stood for a minute. An engine that can make air is a steam engine with its fire lit (Hot or Banked, at any pressure) or a diesel that is running. How many hand brakes is the game's own figure, the
  one it uses for a train it places: 1 for up to 9 cars, 2 for 10 to 19, 3 for 20 and more, or one for every 5 tons the
  grade pulls on the cut, whichever is more. The game's own limit of 3 is lifted, so a heavy cut on a steep grade gets what
  its grade asks for. Hand brakes already set count; only the missing ones are set, on the first cars without one; a tender
  is skipped.
- A cut is a run of coupled cars. An engine that only stands beside a cut, not coupled to it, changes nothing.
- A tied cut that loses or gains cars while it stands (the interchange takes some, you uncouple some) is looked at again at
  once, because the cars that held it may be the ones that left.
- If you release a hand brake by hand it stays off while that cut stands, for the rest of the session. The cut may roll.
  Once it has moved and stands again it is a cut left standing again, and after a load every standing cut is looked at
  again after a minute. Hand brakes that are set count, so nothing is set twice.
- When an engine in the cut has its air up, the hand brakes this mod set come off (the crew is there): it can make air, has done so for five
  seconds, and its main reservoir is up to the brake pipe's 90 psi. A relit engine with no air yet does not let the cut go: until then the
  hand brakes stay on, so a train never lets go on air it does not have yet. One you set, or another mod set, is left alone. A hand brake this mod set that somebody else released is no longer the
  mod's, so if you set it again it is yours and it stays.
- A cut with an engine that can make air is never tied, so a steam engine raising steam is never held by this. An engine that can't (the fire Out, a
  diesel shut down or out of fuel, an engine cut out, a slug of Locomotive Traction) counts as no engine: its cut is tied, and the engine gets its own
  hand brake too. A steam engine's own hand brake comes off a moment after the rest, when its own hold lets go (Air until pressure).
- Every time you load a save, every standing cut with nothing that can make air is looked at after a minute.
Why the hand brakes come off when an engine couples: the Auto Engineer will not move a train with a hand brake set (it says
"handbrakes applied"), except in yard mode, where it drags it; a hand brake holds three times as hard as a full brake
application. Nothing in the base game releases one.
Only the host's setting acts. Off, nothing is tied and a car whose brakes have bled off can run away. Hand brakes the mod
set before you turned the setting off, or removed the mod, stay set until you release them by hand.
Only the game can show a cut holding on a real grade; the count, the marks and the release are checked against the game's own
classes and its own hand brake count.

## Fireless engines (1.0.0)

No fireless engine is out yet. This section is for when one is, and for pack authors. It needs a charging point switched on (below).

A fireless engine has no fire, no coal and no tender. It carries a tank of hot water that a plant's boiler charges with steam, and it runs on that stored steam until the pressure falls to about 20 psi. The engine's fuel slot holds the charge in pounds of usable steam, so the Fire tab shows Charge, Boiler and Steam rows instead of the fire rows, and the exhaust is steam only. The Charge row is about the charge alone: how long it lasts at the recent draw ("2 h 3 m left"), "measuring" until there is an average, "no draw" when nothing is drawn, and at the charging point "charging, full in 12 m" (the room left in the slot and the tank over the rate it is filling at, which the mod reads from the slot's own rises: two steps within a few seconds, so a single jump from a test command is no fill). The draw is on the Steam row. The Boiler row reads rising while the charging point or a hose fills it. A hose's fill shows "charging" with no time, since it stops at the donor's pressure.

Everyone in a multiplayer game needs this mod, as for every other part of it. The game allows a steam engine with no tender only if its fuel slot is coal, so the mod answers "ashenmare/hp-steam" for an engine whose own data says it is fireless. That means no tender and exactly two load slots, one rr/water and one ashenmare/hp-steam (pounds). The load is in this mod's Definitions.json. Without this mod loaded, the game refuses such an engine when its pack loads.

How the store works, for pack authors and curious players.
- The charge is the steam the tank can still give before its pressure falls to the 20 psi floor. A full charge of the PP&L 4094's tank (1,080 cubic feet, 350 psi, 75% water, 37,300 lb of shell) is 8,997 lb. Set the slot's capacity to the figure your tank gives (/rfu charge reports it), because a slot larger than the tank only ever holds what the tank holds.
- Work draws the charge down and the pressure with it. The engine pulls at its working pressure, the definition's maximum boiler pressure and the reducer's setting, until the tank is under it, and then the pull falls as it does for any engine with low steam.
- A full tank left standing loses its pressure slowly, with a time constant of about 110 hours, and the Cooling setting scales it. A full tank stays above the reducer's 60 psi for about 2 days and above 20 psi for about 3. A store that has cooled to 20 psi has no charge left.
- Charging raises the slot and the pressure follows. Any change to the slot from outside, a plant or a test, moves the store by the same pounds. In a game with cheats on, /rfu charge 8000 on a selected fireless engine fills it for testing.
- The charging point is a water column on the lead of the Sylva Paperboard mill's coal spur (Srhz, 8 m from the spur end), titled Steam Charge. Stop the engine with its fuel filler at the column and it charges 10 lb of steam a second, so a full 8,997 lb charge takes 15 minutes at normal time. The Steam charge time setting (5 to 30 minutes, 15 by default, the host's, read when the world loads) sets it. Only this one column is changed. It appears when the Sylva Paperboard area is unlocked.
- The steam comes from a small Sylva Paperboard Steam Plant, a new industry beside the mill with no contract, so it always runs. Waybill coal cars to its coal unloader (the spur, the same stretch as the mill's hopper spot) the way you would to an engine service. A stationary plant boiler is fired lightly, about 30 lb of steam per square foot of grate an hour, which this mod's own evaporation curve puts at 7.64 lb of steam per lb of coal. So a charge costs 0.131 lb of coal per lb of steam, about 1,177 lb of coal for a full charge, up to 14,131 lb a day at full output. The plant holds up to five full charges, so five engines can charge back to back, and it makes up to twelve full charges a day (one every two hours) while it has coal.
- A charge leaves the plant's store and the coal is paid for when you buy the cars. The engine blocks the lead while it charges. If the map differs from the base map (the lead or the spur is missing or changed) the script adds nothing and logs one warning.
- Four more charging points (three in 1.9.4, Andrews in 1.9.9), each a Steam Charge water column that works as Sylva's does. Each is checked against the map by itself: if its track or industry is not as expected it is left out with one warning in Player.log and the others still go in.
  - Whittier Saw Mill. On the lead to the mill's lumber track SO1, on the short piece between the lead's curve and the lumber track, about 35 m in from the switch. A Whittier Saw Mill Steam Plant, with no contract, takes coal cars waybilled to it on the mill's SO1 track. The same spot is used with the Whittier Saw Mill Yard mod and without it.
  - Bryson. At the engine service, on the turntable lead that carries the water tower and the coaling tower, 15 m out from the turntable. A Bryson Engine Service Steam Plant, with no contract, takes coal cars waybilled to it on the coaling tower's track.
  - Bryson with the Bryson Steam Electric Plant mod. The point is at the plant's engine terminal instead, on engine track 1 beside the water tower and just short of the engine house, and there is no steam plant at the engine service. A Bryson Power Steam Plant (the same industry id, bryson-steam-plant) takes coal cars waybilled to it on the plant's coal trestle.
  - Gov Island Steel Works (with that mod). At the works' engine terminal, on engine track 1 behind the engine house, beside the water tower. A Gov Island Steel Steam Plant takes coal cars waybilled to it on the works' coal track.
  - Snowbird Paper Products, Andrews (1.9.9). On the through track that runs beside the mill's coal spur, abreast of the powerhouse, about 44 m from the track's upper end. The coal spur itself has no room for a column: the part of it past the switch is inside the switch's fouling distance, the rest is the hoppers' unloading track, and the powerhouse stands 3 m from it. A Snowbird Paper Steam Plant takes coal cars waybilled to it on that coal spur, the mill's own hopper track. The mill's own coal pile, orders and panel are untouched. The column is on the lead to the mill's pulp loading tracks, so an engine charging there stands on that lead. While Andrews is locked in a save the column is hidden (it follows its track's group) and the plant does not run (it follows the area's unlock); both come on when Andrews opens. If the map's track or the mill is not as expected the point is left out with one warning.
  - The coal for a pound of steam is the same everywhere, 0.131 lb. Each point holds five full charges.
  - The two works' and the mill's steam plants have no contract and are not part of the works: their own coal pile (rr/coal, plain coal; the steel works burns coking coal, which this plant does not take), their own holder and their own formula. The works' own coal, contract, orders and panel are untouched, so the steam plant cannot hold the works up. Each industry works only on cars waybilled to it, so the plant and the works share the track and take no cars from each other.
  - The mod loads after those three mods so it can see them. The Bryson steam plant keeps its id when the Bryson Steam Electric Plant mod is added or removed, so its coal pile and steam stay in the save; the point moves to the other place at the next load.
  - Not seen in the game yet: where each column stands (Andrews' too) was worked from the map files and the water column's own model (its post is 3 m to one side of the track), and what the works' panels show from the game's code. For Andrews, whether the column and the plant come on at the same moment when the area opens depends on the game's own unlock data, which was not read.
- engines.json (or a pack's realistic-fuel-use.json) may give a fireless engine's tank with "fireless": true, "tankPsi" (the most the tank holds, default 350), "tankCuFt" (default 1,080) and "tankFill" (the water's share of the tank, 0 to 1, default 0.75), and the usual boilerWaterLb, boilerSteelLb and heatLossBtuPerHourF override what the tank implies. An engine with the slot pair is fireless without any of them, with the 4094's tank.
- airPump and dynamo (1.9.2, true or false, both true when not given, so no engine changes unless its data says so; any steam engine may carry them, they are meant for fireless ones). "airPump": false makes the engine's air pump take no steam from the store: the pump makes air exactly as before and the brakes are unchanged, as if it were fed from charged air tanks. "dynamo": false draws no steam for the dynamo and keeps the engine's lamps lit as the game draws them, as if from a battery, so they are never dark for a dynamo that is not running. Why: the 1911 Lima fireless had no air compressor or generator (air tanks filled at the roundhouse, a storage battery for the headlights), while many later Porter firelesses had steam air pumps (the Carillon Park booklet, Project Gutenberg 64856). A later file overrides an earlier one for either field like any other; the debug log writes an "aux" line for each engine's record. With airPump false there is no air supply of its own to run down: the air is as unlimited as the game's pump makes it.
- The Auto Engineer works a fireless engine as any other. An order given to a fireless engine with no steam gets one chat line ("No steam, charge it and give the order again") and its tag says "No steam"; charging it later starts nothing. The fire request codes (Hot, Banked, Out, Dump fire) and the superheater codes answer wrong-engine on one.
- With the Fire states setting off, the engine keeps its charge, which falls with the steam it draws, but the store is not worked, so there is no pressure and no cooling. With the mod's settings all off, the game's own fuel step runs, which burns the charge as if it were coal and wants tender water. Leave Fire states on.

## Steam charging points (optional, per site) (1.10.0)

The charging points are for fireless engines, which are not out yet, so they start switched off. A fireless engine will need one switched on. A point that is on also lets a cold steam engine warm from its plant's steam (STEAM FROM A HOT ENGINE, below).

Each steam charging point has a switch in Preferences > Mods, "Steam charge point: <place>": Sylva, Whittier Saw Mill, Bryson, Gov Island and Andrews.
- A new install starts with all five off.
- If you already had the mod, Sylva, Bryson, Gov Island and Andrews stay as they were. The Whittier Saw Mill point is off if your settings are from before 1.10.0, because many players have a mod that changes the sawmill. If your settings say it is on, it stays on until you switch it off.
- "Reset to defaults" switches all five off.
- A steam plant needs coal and never orders any. Waybill a coal car to it yourself.
- Deleting the mod's folder and installing again counts as a new install.
- A site that is off adds nothing to the map: no Steam Charge column, no steam plant industry, no spans. The track, the mill or works and every stock industry there are the game's own, exactly as without this mod. With every site off the mod does not touch the map at all.
- A switch applies at the next world load: Save in Preferences, then load the game again or return to the menu and load. The map script reads the saved settings.json each time a map loads, so only a saved switch counts.
- Bryson is one switch for both of its places (the engine service, or the Bryson Steam Electric Plant's terminal when that mod is installed). Gov Island does nothing when the Gov Island Steel Works mod is not installed.
- The map is built on each machine from its own settings, as the mod's map patch always was. In multiplayer every player must set the switches the same as the host, and a new install starts with them all off; a joiner whose switches differ builds a different map from the host's.
- A save that used a site: switch it off and load. The column and the plant are gone. Coal cars waybilled to that plant (and cars that came from it) have a destination the map no longer has, so the game itself clears the waybill of a car you own and reroutes another railroad's car to an interchange, one message per car in its message list. This mod adds one line to Player.log with the count. Send or re-waybill your cars first to avoid it.
- The plant's coal pile and steam stay in the save under their old names (the game keeps saved data it cannot place); switch the site on again and the plant finds them. This is read from the game's code, not tried.
- Fireless engines keep their charge. With a site off there is one less place to charge them; with every site off there is none.
- A site that cannot be added because its track is not as expected is left out with one warning, as before, with or without its switch.
- Not tried in the game: how the game labels a car standing on a stretch two industries share (the steam plants' coal stretches are the same track as the Sylva mill's hopper spot, the Whittier mill's SO1 track, the Bryson coaling tower's track and the Andrews mill's hopper track). The mod takes no track from the mill and counts no car of the mill's, but the car's position line may name either industry.

## Steam from a hot engine (1.0.0)

A hot steam engine can warm a cold engine, or charge a fireless one, when the two are coupled with nothing between them but tenders. On the Fire tab of the engine to be warmed, press Take under Hot steam. The Hose row shows who gives and how much, and Off stops it. The setting Steam from a hot engine (on by default, the host's) turns it all off, and Steam hose size (2 in or 2.5 in, the host's) sets the hose.

The steam plant works the same way (1.0.0). A cold, banked or low steam engine standing at a Steam Charge column (Sylva Paperboard's, or since 1.9.4 Whittier's, Bryson's or Gov Island's, or since 1.9.9 Andrews', each drawing its own plant's store; the same place a fireless engine charges, a car of the engine within the spout's reach, at no more than 5 mph) can press Take with no engine coupled: the Fire tab then reads "Warming from the steam plant at N lb/h". The steam comes out of the plant's stored steam, the same store the charging point draws, so the plant burns coal to make it; with the store empty the line reads "waiting for plant steam". It warms at the same cap (200 F an hour, the Steam hose setting's size) up to the engine's own working pressure, the plant's steam being taken at 350 psi (an estimate, the pressure the plant's steam is made for). Off the charging point there is no such option, a fireless engine keeps charging through the spout, and a coupled hot engine is used first. The host does the work; a client sees the line. Whether the game puts the engine at the spout where the mod looks for it is something only the game can show.

- The connection is read as the steam-heat line, a 2 in steam train pipe with its couplers and a stop valve (Vapor Car Heating, Railway Mechanical Engineer, January 1928, which recommended 2 in for large engines). No source documents steaming one engine from another, so the hose is this mod's own sizing, 6 m of it. The 2.5 in setting is a game choice, not a historical size.
- The flow is the one a short hose really passes, critical flow through the bore (Napier's rule, 3,600 x area x absolute pressure / 70 lb an hour) cut by the friction of 6 m of rough hose and two couplers (Fanno flow, f 0.025, fittings 1.5, steam k 1.3). A 2 in hose passes 17,085 lb an hour from a 185 psi engine and 22,650 from a 250 psi one, a 2.5 in hose 27,890 and 36,970. It falls in a straight line to nothing as the other engine's pressure meets the donor's, from 0.577 of its absolute pressure.
- The donor pays every pound as steam it draws, so its water and its fire follow, and the other engine's water and tender are never touched.
- The hose takes only the steam the donor's fire can make beyond what the donor is using. A donor working hard gives nothing and does not lose pressure for it, and the share picks up again on the flat or at a stop. The Hose row says "waiting for spare steam" while it waits, and the donor's row says "no spare steam". A donor first makes up its own lost pressure. Towing while sharing is allowed.
- A cold boiler takes the steam's heat and warms toward the donor's pressure, never past it and never faster than 200 F an hour on the boiler's temperature (the donor is charged only the steam that heat takes). The cap is this mod's choice, faster than the 20 F an hour old textbooks advised and the 77 F an hour careful crews reached, and far under what the hose alone would do. The relight reads the warmer boiler, so it takes less coal and less time. A cold C-25 from a 185 psi engine reaches 100 psi in about 83 minutes and 170 psi in about 95, using about 4,700 lb of the donor's steam, the cap and not the hose setting the time. No water is added, as the game has no fill. Once the fire is lit the blower is served first, and it draws an Out bed harder.
- A fireless engine charges the same way, up to the donor's pressure, with no rate cap (it has no fire and a thick tank). From a 185 psi engine with the steam to spare, a 4094 reaches 100 psi in about 15 minutes, 150 in 24 and 170 in 32 on the 2 in hose, and in about 9, 15 and 20 on the 2.5 in. A donor that is not large gives only what its fire can spare, a C-25 about 18,000 lb an hour standing, which sets the 2.5 in time. A C-55 at 185 psi charges it to 185, never the 350 a plant gives, which is about 7,100 lb of the 8,997 lb a full charge holds.
- It stops by itself when the engines are uncoupled, when the donor's fire is not Hot or its pressure falls under 30 psi (the injector's working pressure, below which it cannot feed its own boiler), when the other engine is hot, or when the two are level.
- The times and rates are worked from the steam table and the flow formulas above. The hose length, the friction, the 2.5 in bore and the 200 F cap are estimates, and no manual gives a time saved. Real crews warmed a boiler slowly to spare its staybolts, which the mod does not model beyond the cap. Lighting a fire sooner than the pace you set is not modeled either, the relight's pace stays as set.

## Passenger heat (1.0.0)

Passenger and baggage cars are steam heated. A car draws steam from the engine heating it, so a steam engine pays for it in coal and water and a diesel in diesel for its steam generator. The setting Passenger heat (Auto, On or Off) decides. Auto turns it on when Passenger Classes is installed and its own Steam heat switch is on, and On turns it on without it. The host sets it. Auto looks at Passenger Classes' switch about once a minute, so a change there reaches the heat within the minute; an older Passenger Classes with no such switch counts as on.

- The air is the real weather of the Sylva area in western North Carolina, the daily high and low from 1940-04-01 to 1959-12-31 read by the game's own date (the game starts on 1 April 1940). The low comes about 6 in the morning and the high about half past three, with a smooth curve between that carries across midnight. After 1959 the twenty years repeat, a Feb 29 with no leap day in its year reads Feb 28, and January to March of a repeat read 1941's. Rain adds 10 percent. The table is Weather/Cullowhee-daily-1940-1959.csv in this folder (44 KB, one line a day). A map from another area can bring its own weather (WEATHER FOR YOUR MAP, below).
- A coach draws 2.85 lb of steam an hour for every degree F that 70 F is over the air (a steel coach, Railway Age 1927 and the International Railway Congress Bulletin of May 1928). The other cars take a share of that (lightweight coach 0.85, sleeper 1.15, lightweight sleeper 1.00, parlor and observation 1.10, diner 1.20 and 50 lb an hour for its kitchen, baggage 0.40, mail 0.70), the train's steam lines lose another 10 percent, and nothing is drawn at 70 F or more. The shares and the loss are estimates. The game's own cars are the coaches, the observation car and the baggage car. A mod's car counts by its car type or its id (sleeper, parlor, diner, lightweight).
- Heater car first (on, 1.3.0): a steam heater car, the boxcar, the baggage car or the F7B steam generator car, that can heat now (its tanks hold water and diesel and its Heat valve is on) heats the train before any engine does, up to its ceiling, nearest car first when there are two. An engine then heats only what the car cannot carry: the cars over its ceiling, or all of them once its tanks are empty, and the engine burns nothing for the cars the car carries. With the setting off every car is heated by the nearest source as before, so an engine beside the train does the work and the car's tanks are the spare. The host sets it; a joined player's game never runs the heat step. In an F7 A, F7B steam generator car, F7 A lashup the car heats the coaches behind the second A and neither A heats them while the car can carry the train.
- Otherwise, each car is heated by the nearest engine that can heat, so a car is never paid for twice. Where two engines are equally near, the one at the lower end of the consist heats it. A steam engine heats when Fire states is on, its boiler has at least 40 psi and it has water to feed it. A fireless engine never heats. A diesel heats only while its prime mover is running and its tank has diesel. Shut it down, by hand or by auto start-stop, and its steam generator stops: no diesel is burned for heat and its cars read Unheated. The setting Keep heating trains running (on, the host's) keeps auto start-stop from stopping a diesel whose generator is heating at least one car that needs heat now, as the EMD E9 manual says an engine is kept in operation while the steam generator is in use; the diesel's Steam row then reads "auto stop held" (on the host's computer). A car the station heats needs no engine, so a train standing wholly at a station platform can still auto-stop; on a warm day nothing is heated and the engine stops as usual. Off, auto start-stop is as before. Another mod's diesel that this mod does not charge fuel for does not heat.
- Station steam: a car standing at the platform of Sylva, Whittier, Bryson, Andrews or Dillsboro, stopped there 10 seconds, is kept at 60 F by the station's own steam line, free (railroads held standing cars at about 60 F so they could be heated quickly: Southern Railway, Ties, 1953). It is a floor, never a ceiling. A colder car is warmed to 60 F at the same rate as an engine would, for nothing, and a car with no engine, a shut-down engine, a closed Heat valve or an empty generator is held there. A car whose engine (or heater car) can heat it is still heated by that engine toward 70 F, as on the road, and the engine pays for the steam it gives, so the coaches do not cool at the platform; the station only covers what no engine's steam does. So are the cars coupled to one on the platform. Everywhere else a car is heated only by a running engine. Cars the station alone is heating read "station steam" on their Heat tab and in the feed (heatSource); cars an engine heats read the engine's figure there too. A diesel heating cars at a platform is kept running like anywhere else, and also while the station is still warming its cold coaches up to 60 F (it pays for no steam until they are there, then takes them on to 70 F). The stops are the five big ones of the stock map; one line in the mod's code lists them. Whether the game's platform spans catch a car the way the mod looks for them is something only the game can show.
- Shop steam: a passenger car standing on a repair track (any of the map's, the Sylva Car Shops included, stopped there 10 seconds) is kept at 60 F by the shop's steam, free, on exactly the rules of a platform car: a colder car is warmed to 60 F for nothing, a car with no engine or a shut-down one is held there, and a car whose engine heats it is still taken to 70 F by that engine, which pays for it. Cars coupled to one on the track count too. Off the track a car cools as usual. Those cars read "shop steam" on their Heat tab and "shop" in the feed (heatSource). Whether the game's repair track spans catch a car the way the mod looks for them is something only the game can show.
- The line's reducing valve limits how far the steam reaches. 40 psi carries 8 cars and each 5 psi more carries one more, up to 130 psi and 26 cars. A source with less pressure reaches fewer. Cars beyond that are not heated, and a long train or a weak boiler leaves its last cars cold. Only cars with a steam line count, and a freight car between them does not break the line.
- A steam engine gives the train line up to traction on a grade. While it is working hard and its boiler pressure has fallen, the heat is cut back: all of it at 95 percent of the working pressure and over, none at 85 percent and under, a straight line between. It stays cut until the pressure is back to 97 percent (or the engine has stood 30 seconds at 95 or more), and the cut moves slowly, a twentieth a second down and a sixtieth up, so a pressure hovering on a line does not flicker the heat. The cars then cool on their own memory and the ride-average fare does the rest. The Train heat row reads "Cut for the grade, 120 lb/h" and the feed has heatCut. A standing train, station steam, a diesel (its generator is separate) and the Heat valve (Off heats nothing, cut or not) are as before. The percentages are estimates of crew practice, not a measured valve. The cut needs Honest steam on (it reads the steam the engine works with). With two engines on a train, the engine that is cut gives its share to the other, which pays for it. A coach at 69.6 F with no heat for 246 seconds at 14 F falls to 68.35 F, by the 3 hour curve.
- A diesel's steam generator burns 10.4 gallons of diesel for every 1,000 lb of steam (an estimate, a thermal check gives 9 to 13). Its water is the mod's own tank (STEAM GENERATOR SIZE AND WATER, below), not a slot of the game's. A steam engine's heat is drawn from the boiler like the air pump, and a banked or dead fire heats from its steam until the pressure falls under 40 psi.
- A car keeps its own temperature (new in this round). Steam warms it and it loses heat to the air in proportion to how far it is over the air: a heavyweight coach, sleeper, parlor or diner has a time constant of 3 hours, a lightweight coach or sleeper 2 hours, a baggage or mail car 1.5 hours (estimates: the loss is the 2.85 lb/h/F above, the thermal mass is worked from the cars' weights and rounded up, because a standing car loses less than a moving one). A coach at 70 F with the steam off and 20 F outside is at 56 F after an hour and 38 F after three. A cold car takes up to twice the steam a coach needs at 0 F (399 lb/h a coach, times the car's share) until it reaches 70 F, and never passes it, so six cold coaches ask for about 2,630 lb/h and a 2,500 lb/h generator leaves the last one short; a car already at 70 F takes only the steam that holds it. A cold coach at 20 F reaches 68 F in about 1.3 hours. A car with no saved temperature starts at 60 F, or at the outside air when that is warmer, wherever it stands, and warms from there. That is every coach on the first load after updating from a version before this (the old save has no temperature on any car) and a car new to the world; the mod cannot tell a bought or delivered car from an old one, so both start at 60 F, and the first value is saved with the car (by the host) so a later load keeps it. After that a saved car keeps its temperature and a car left alone cools over the days. Riders already aboard at that load are paid by the temperature of the car when they get off (the ride's average is not known for them): a coach at 60 F is just under the 62 F where Passenger Classes starts to cut, so the cut is small and gone once the car is warm. A long step (a sleep or a skip) works the warming through, 10 minutes at a time, and charges the warm-up where it happened.
- Ten coaches at 70 F on a cold night, 14 F (6 December 1940 at 6 in the morning) draw 1,755 lb of steam an hour. A steam engine pays about 211 gal of water and 239 lb of coal an hour for it on the test engine, and a diesel pays about 18 gal of diesel an hour. On a mild day it is a few hundred lb, and none above 70 F.
- A coach's car window has a Heat tab with a row such as "Inside 62 F, warming, outside 28 F, 380 lb/h of steam", "Inside 74 F, outside 74 F, no heat needed" or "Inside 41 F, cooling, outside 20 F, unheated". An engine's Fire or Engine tab shows Train heat in lb/h or Generator in gal/h. Another mod reads the same figures from the feed (FEEDS.md, passengerHeat and passengerCars).
- Multiplayer. The host works the heat out. A joining player sees an engine's Train heat or Steam, Water and Gen fuel rows from what the host saves on the engine, and the car window's Heat tab shows the temperature the host saved on the car ("Inside 68 F, warming", as of its last save, up to a degree behind; the steam and the air are the host's).
- With the setting off, nothing of this runs and nothing about it is saved except an engine's totals while it heated.
- Not modeled. The speed of the train does not change the draw. A long step (a sleep or a skip) is worked over its whole span, the air taken minute by minute.

## Steam generator size and water (1.0.0)

A diesel's steam generator has a ceiling and a water tank, and a coach is only as warm as the steam it gets. The Train heat valve is on the Fire tab and the Engine tab.

- The ceiling, by model, in lb of steam an hour (the figure includes the 10 percent line loss, like the cars' shares). SD7 2,750, the rating of its Vapor OK-4625 generator (the SD7 Operating Manual, p. 600). F7 2,500 (EMD's 1951 booklet: 2,500 lb generators for the A units; a B unit could have a 4,000 lb one, which this table does not use). GP7 and GP9 2,500 (the same booklet; its OCR reads 2,550, taken as 2,500). E7 3,000 (the 4630 series, EMD Manual 2300). E8 and E9 3,250 (the OK-4630 that the E8 Operator Manual describes). This is an estimate where the books list options: the E8 manual's table also has 4,500, 2,750 and 1,700 models, the E9 manual says one large or two small generators were fitted, and the 1951 booklet says the E8 had two generators for a 100 percent factor of safety, which this table reads as a spare and not a second ceiling. Any other diesel has the F7's 2,500 and a 1,200 gallon tank, because the table has no row for it (the SW1 is one); this mod has always let any diesel heat. A Locomotive Gearing variant of a model has its base model's figures.
- A worn engine's generator is cut like its pull. The ceiling is multiplied by the factor the game applies to the locomotive's pull for its condition (the game's own curve, not a straight line: condition 27 percent gives 51 percent), so the Steam row can read "1,270 lb/h at capacity (worn)". A worn car needs more steam, 1.0 times at full condition up to 1.5 times at none.
- Steam goes to the nearest cars first. The cars are taken in the order of how near they are to their nearest able engine, each taking its need from that engine while it has steam and line left, and then from the next nearest. A car can be served in part by two engines. Where the steam runs out, a car gets part of its need or none, and the car settles where the steam it gets balances its heat loss (a car with half its steady steam at 0 F outside ends at 35 F, after some hours). One F7 A at 0 F outside serves 11 coaches that are already at 70 F in full, the 12th in part, and the 13th and 14th not at all; they cool by their own time constants, not at once. This is also a change from the first 1.0.0 builds: a car beyond one engine's line (8 cars at 40 psi) now goes on to a second engine with line left.
- A steam engine has no ceiling in lb an hour. Its boiler pressure is its limit, the line's valve already gives 8 cars at 40 psi and one more for each 5 psi, and the balance charges every pound in coal and water, so a boiler that cannot keep up loses pressure and the cars farthest from it go cold. The mod does not add a second limit there.
- The tank is the generator's water, by model. SD7 1,200 gal (the SD7 manual's general data). F7 A unit 1,100 gal and B unit 1,800 gal, the vertical tank and the hatch tank counted together (the F7 manual: A 500 + 600, B 1,200 + 600). GP7 and GP9 800 gal. E7 1,200 gal (EMD manual 2300). E8 and E9 1,950 gal, the basic 1,350 and the 600 gal roof hatch tank counted together, as the F7's two tanks are (the E8 manual's general data and the 1951 booklet; the hatch tank was an option, so this is the fully equipped unit). The generator uses a gallon for each 8.34 lb of steam. At 2,500 lb/h an F7 A's 1,100 gal last 3 h 40 m.
- The tank fills at a passenger stop. A train stopped on any passenger stop's track for 10 seconds takes 100 gallons a minute (the setting Generator water fill, 10 to 1,000; a hydrant's rate is not documented, this is an estimate). Not at a plain water column. A new engine starts full, and the level is saved on the engine.
- Empty, the generator stops. The cars cool by the inside temperature rule and the Steam row reads "no water, cars cooling". The diesel's generator has three rows. Steam: its steam and its share of the ceiling ("1,300 lb/h, 26% of 2,500"). Water: the level and the time it lasts at the steam now ("1,050 of 1,100 gal, 3 h 30 m left"), with ", low" after a time under an hour ("40 m left, low"). Gen fuel: the diesel the generator burns an hour ("13 gal/h"). A full tank shows its level too, and a diesel with a tank and a passenger car coupled shows the Water row out of the heat season ("1,800 of 1,800 gal", "Heat off, 1,800 of 1,800 gal" with the valve off), to top it up before a run; with the tank setting off there is no Water row. The feed has the same (FEEDS.md, generator).
- The water weighs. The game's own empty weight of an F7 (230,000 lb) and of an SD7 (360,000 lb) is the manuals' "fully loaded" weight, so a full tank is already in it, and the mod takes off the water that is missing: an empty F7 A is 9,174 lb lighter, half full 4,587 lb. The weight is rebuilt when the level has moved 100 gallons. The GP9 is treated the same way and the SW1 (no table row) is not changed; the game's weights for those two were not checked against a manual. The generator tank setting turns the whole tank off (the generator then never runs dry and the weight is the game's).
- The Heat valve (Fire tab or Engine tab, for a player who may change the engine) is the train line's valve. Off, the engine heats no car and spends nothing on it, and its cars cool or are served by another able engine. It is saved on the engine, the host's word, seen by every player, and the Generator or Train heat row reads "Heat off". Another mod can ask for it through the request contract (REQUESTS.md, codes 12 and 13).
- The generator and train heat rows show only when passenger cars are coupled. The Heat valve goes with them. An engine with only freight, or none, shows none of them, and the tab changes when a passenger car is coupled or the last one is uncoupled.
- Multiplayer. The host works the tank, the ceiling and the valve out. A player who joins sees the generator rows and the car's weight from what the host saves on the engine (the tank level in its own key, the valve in its state). Only the game can show the replication.
- Not modeled. The blowdown chores and a generator that stays on with the prime mover off (the E9 manual says an engine is kept running while it is used, and the mod stops it with the engine). The rating is the generator's best, with no drop for the water's temperature.

## Steam heater car (1.1.0)

A Steam Heater Car (40ft) is for sale in the Equipment window. It is the 1937 AAR boxcar with two steam generators, a 4,000 gallon water tank and a 500 gallon diesel tank, after the Great Northern's express boxcar 2525, made Heater Car 9 in 1947. It has no model of its own yet: it looks like the boxcar.

- Couple it ahead of cold passenger cars and it heats them like a diesel's steam generator: each car is heated by the nearest source that can heat, a car is never paid for twice, the line serves the same number of cars, and the car's own condition cuts its ceiling the way an engine's pull is cut. It stands beside any engine heating the same train, and it heats with no engine running.
- Its ceiling is 5,000 lb of steam an hour, two generators of 2,500. The diesel burn is the diesel generators' 10.4 gal for every 1,000 lb of steam, the water a gallon for every 8.34 lb. These figures, the tanks, the 60,000 lb empty weight and the $2,150 price are estimates: the one documented car with these tanks is the CN's 15444, a 43 ft car built new, and no source gives a generator rating for a heater car. The price is the boxcar's $950 plus the game's own tender rule for its water ($1,200 for 4,000 gal); the generators and the diesel tank are not priced.
- The tanks are the car's two load slots, water and diesel, so the game weighs them, a water column or tower and a diesel stand fill them (diesel fills at the hand brake (B) end, water at the A end; a car under the wrong end does not fill) and another mod's car can fill them. A passenger stop fills the water at the Generator water fill rate, as it does a diesel's tank. A bought car arrives with both tanks empty.
- The car window has a Heater tab with a Steam row ("2,300 lb/h, 46% of 5,000"), a Water row ("3,200 of 4,000 gal, 3 h 10 m left"), a Fuel row ("400 of 500 gal, 24 gal/h, 8 h 2 m left") and a Heat valve for a player who may change the car. Under an hour of water or diesel the time reads "40 m left, low". With no water or no diesel the car stops making steam, the Steam row says "no water, cars cooling" or "no fuel, cars cooling" and the cars cool by their own memory. The valve is saved on the car and the host's word.
- Multiplayer. The host works the steam, the tanks and the valve out. A joined player sees the row and the tanks from what the host saves, and a player who may change the car can use the valve.
- The host steps the car about once a second from whichever locomotive ticks first, so it needs a locomotive in the world (there always is one in play). It works with the passenger heat on (the Passenger heat setting) and, in the feed, appears as heaterCars; a car it heats is heatedBy its id.
- A mod that fills the car, such as Aux Fuel Cars, finds it by its definition id, ashenmare/rfu-steam-heater-car: slot 0 is rr/water (4,000 gal) and slot 1 is rr/diesel-fuel (500 gal), in that order for good. FEEDS.md has the rest.
- The car type is SG, a type no industry, loader or paint rule of the game or of Aux Fuel Cars uses, so industries never order it. aux-fuel-cars.json, in the mod's folder, tells Aux Fuel Cars 2.3.0 (older versions ignore the file) that the car takes water and diesel from a coupled aux car, and that a diesel's generator tank takes water from one.

## What an engine costs (1.0.0)

The game prices a steam engine from what it can pull, times a thirst multiplier from its own guess of the water it uses a mile (from the cylinders and the drivers), plus what its tank holds. This mod puts its own water in the guess: the gallons a mile its steam model burns pulling the load the game rates the engine for, at the game's road speeds (25 and 35 mph, the mean of the two), in the game's own formula and held to the game's band, 0.85 to 1.15. Nothing else of the price changes, and a diesel is priced as the game prices it.

- A thirstier engine is cheaper and a frugal one dearer, as the game meant it, but by what the engine really burns: a superheated engine is dearer than the same engine saturated. Against the game's price the 23 stock engines move from 4 percent cheaper to 22 percent dearer, the middle one about 7 percent dearer (this mod's water a mile runs under the game's guess for the middle sizes).
- An oil engine's tender is priced like its coal original. The game counts only the coal slot of a tender, so an oil tender read as a cheaper car, a trade-in paid less and a bought one cost less. The fuel slot of an oil tender (or of a tank engine) now counts as the coal slot it replaces, the original's own when the Oil Conversion pack's original is loaded, else the oil's heat over coal's.
- Multiplayer: the host takes the money, so the host's price is the price; a joined player sees the host's price in the shop window.
- The prices follow the settings at once. The engine's price (the shop's Price line adds the tender), the Used Equipment lot, the trade-in value and the oil conversion fee (a percent of the engine's price) all read the new figure.
- With Tetz's Locomotive Traction, which prices a diesel's lugging, the two changes are separate terms on separate engines: either order of the two gives the same price. Checked against its real dll with API 4 (Locomotive Traction 2.8.0).
- The feed's designs map has each steam design's water and coal a mile (waterGalPerMile, coalLbPerMile, for an oil design oilGalPerMile too), each diesel's gallons a mile at full power at 25 mph, and the fee the shop would charge to convert a coal engine to oil (convertToOilFee), and the top level has the two labor settings (FEEDS.md).

## Weather on the boiler (1.0.0)

The boiler works in the real outside air, not a fixed 70 F. Winter costs more coal, and a cold night cools a dead engine faster. The air is the passenger heat's own weather (the Sylva area's daily table, or the loaded map's own file, and the game's rain), whatever the Passenger heat setting says.

- The loss to the air is the boiler's loss coefficient times how far the store is over the air, 10 percent more in rain (the passenger heat's rain figure, an estimate). It reaches a hot fire's standing loss, a banked fire's hold, a dropped fire cooling, and a fireless tank's cooling.
- A dead store settles at the air's temperature and never under 33 F (there is no freezing model). A relight starts from the store's own temperature.
- The injector feeds the tender's water, which holds the day's weather, not the hour's: the mean air of the last 24 game hours, never under 33 F. Cold feed water costs more coal for each lb of steam: 33 F water costs about 3.7 percent more coal for each lb of steam than 70 F water (at 8,000 lb/h on a C-25).
- The Out to Hot and Banked to Hot minutes hold in any weather: the fire works harder and burns more coal in the cold, and the time is the same. On a grate far too small for its boiler (a 4 sq ft grate under a C-25's boiler) the grate limit still binds, so the climb runs over the setting, and more in deep cold.
- The Relight row of a cold C-25 (the bed it lays is on top) reads about 1,200 lb at 90 F, 1,280 at 70 F, 1,360 at 50 F and 1,440 at 20 F, with the tender's water at the air's temperature. A banked fire holds on about 440, 480, 520 and 580 lb a day at the same air.
- What the weather does not move: the 70 F the loss coefficient and the cold light-up's coal per BTU were fitted at, the zero of the store's heat and the grate's limit. Only what the air really changes moves, so the energy accounts close at every temperature.
- The Fire tab has an Outside row after Boiler, the air and rain ("70 F, no weather" where no table can be read). The feed has outsideF, feedWaterF and boilerRaining for each steam engine.
- Where no weather table can be read the boiler works at 70 F as it did before. An oil-fired boiler works in the same air. A conversion's carried fuel and the purchase window's figures use the 70 F reference, not the day's air. The Engine House's run time estimates follow the air as it moves a degree.
- Multiplayer. The host works the air in. A joining player's quotes use the air the host writes into the world, whole degrees, when it moves a degree (a few times a game day).
- A long step (a sleep or a skip) is worked in the air of each minute of it; its rain is the weather as it is when the step is taken. Snow is not modeled (the game has no snow weather), nor is wind, sun or the train's speed.

ENGINES THAT ARRIVE (1.0.0, changed in 1.3.0)

A steam engine bought new (the shop) or used (the Used Equipment lot) comes in cold and dead instead of hot at full pressure, and a diesel can come in with part of its fuel. The host's settings in Preferences > Mods are read when the engine is DELIVERED, not when it is ordered (1.3.0): an order placed days ago, under an older version of this mod or before it was installed, arrives by the settings of the day it arrives. Before 1.3.0 they were read at the order, so an engine ordered before you set them arrived hot and full.

- New and used steam engines arrive cold (on). The fire is Out with no bed on the grate, there is no pressure and nothing is being relit. The boiler is at the outside air of the day the engine is put on the track, never under 33 F (the weather section above), and the glass is full: the game has no boiler water to drain, so there is no drained variant. Raise steam as for any cold engine, or warm it from a hot one (steam from a hot engine).
- Arrive with partial coal and water (off) gives the coal and the water each a random share of a full load instead of the game's full one. The shares are drawn apart, anywhere from the least to the most percent set (10 to 60 by default); a least set over the most is read the right way round. The load goes in the engine's tender, or its own tanks.
- A fireless engine arrives with an empty charge when Arrive cold is on. Partial coal and water does not touch it, and with Arrive cold off it arrives full as the game makes it.
- What counts as an arrival: a locomotive the game puts on the track from an interchange's bardo for an equipment order, the shop's or a Used Equipment lot's (the game files each order with a paid amount; a car back from a repair or a regear, or a loaded car back from an interchange, has none and is the game's own; a unit with no paid amount, such as a fully financed or Used Equipment 0-paid one, arrives as the game makes it). The change is made as the game places the car (the one place both orders pass through, TrainController.PlaceTrain). An engine already on the railroad, a save load, a player joining a multiplayer game and an engine put down with the car placer are never changed. The placer is left as it is on purpose: it is a tool for putting an engine where you want it, not a purchase.
- The engine is made cold on its first moment out of the bardo, so the temperature is the air of delivery day and not of order day.
- Diesel fuel on delivery (100%) sets how full a bought diesel's tank is when it arrives, 0 to 100 percent of the tank. At 100 nothing changes: the game's own full tank. A slug (no tank) is left alone, and so are Aux Fuel Cars' diesel car and the F7B steam generator car (they are not locomotives).
- An engine ordered under 1.2.0 that already carries its old mark is read by the same delivery rules: with Arrive cold off now the mark is dropped, with it on the engine is cold as above. Its old part load, if it had one, stays.
- Arrive cold needs Fire states on (without them there is no fire to put out). With them off the engine arrives as the game makes it; Arrive with partial coal and water works either way.
- A tank engine waiting in the bardo is no longer put Out for having no coal and water yet (the game puts the loads in when it places the car), so with Arrive cold off it arrives as the game makes it.
- Multiplayer. The host's settings apply, and the state goes to every player as any fire state does.

WEATHER FOR YOUR MAP (1.0.0, for map pack authors)

A map pack gives passenger heat its own weather by shipping a file named realistic-fuel-use-weather.csv in the pack's folder, beside its Definitions.json. Players do nothing.

- Which file is used. The file of the pack that holds the loaded MAP definition. A pack that has the file but is not the loaded map's is ignored, and so is every file on the stock map (the Sylva area's table is used there, and when the map has no file). A map built on layers (mapLayers) uses its own pack's file first, then its layers' packs in the game's order, topmost first. If more than one of those packs has the file, the first is used and the log says which others were ignored. Map patches are not read. This mod's own folder is never read as a map pack.
- The format is the shipped table's. Comment lines start with #. The first line is start,1940-04-01 (the game's start date, always). Then one line a day, high,low, in whole degrees F, from that date on, in order and with no gaps. The last line must be a December 31 of 1941 or later (at least two years in all), so a file that lost or gained a day is refused. The three lines after the comments of a file that opens on a warm April:

    start,1940-04-01
    80,35
    87,41

- Past the file's last day the file's own years repeat (a 20-year file repeats every 20 years). A Feb 29 whose year in the file has no leap day reads Feb 28, and January to March after the first repeat read the file's second year, since the file has no first January to March. The rest of the rules (the daily curve, the rain, the draw) are the same as with the shipped table.
- A file that can't be used (a bad line, a day count that doesn't end on a December 31, a value out of range, an unreadable file) is skipped with one warning in Player.log naming the pack, the file and the first bad line, and the Sylva area's table is used instead. It never stops the game. With the debug log on, one line at each world load says which weather is in use.
- Real daily data. NOAA's NCEI GHCN-Daily has daily highs and lows for thousands of stations, and NOAA's data is public domain (cite the database, below). Find a station near your map (NCEI's Climate Data Online map search, or the station list ghcnd-stations.txt in https://www.ncei.noaa.gov/pub/data/ghcn/daily/), then download its daily highs and lows from NCEI's data service as a CSV, in degrees F, with the station's id (this example is USC00312200) and your last year:

    https://www.ncei.noaa.gov/access/services/data/v1?dataset=daily-summaries&stations=USC00312200&startDate=1940-04-01&endDate=1959-12-31&dataTypes=TMAX,TMIN&units=standard&format=csv

  The raw GHCN-Daily files are in tenths of degrees C instead; the service above does the conversion. Days a station did not report are missing, and some days have only a high or only a low, so the table has to be filled before the game can read it. This Python script (python3 convert.py download.csv 1959) writes the file, giving a missing day the day before's figures (a nearby station is a better fill when one has the day):

    import csv, sys
    from datetime import date, timedelta
    rows = {}
    for r in csv.DictReader(open(sys.argv[1], newline="")):
        if r["TMAX"] and r["TMIN"]:
            rows[r["DATE"]] = (round(float(r["TMAX"])), round(float(r["TMIN"])))
    d, last, prev = date(1940, 4, 1), date(int(sys.argv[2]), 12, 31), (60, 40)
    print("start,1940-04-01")
    while d <= last:
        prev = rows.get(d.isoformat(), prev)
        print("%d,%d" % prev)
        d += timedelta(days=1)

  Save its output as realistic-fuel-use-weather.csv. The file is read by position from 1940-04-01, so a station whose record starts later can be written out as years counted from 1940 (only the air reads it).

Daily temperatures for the Sylva area come from NOAA National Centers for Environmental Information, GHCN-Daily, station Cullowhee NC (USC00312200), with gap fills from nearby stations. The database is described in Menne, Durre, Vose, Gleason and Houston (2012), An Overview of the Global Historical Climatology Network-Daily Database, Journal of Atmospheric and Oceanic Technology 29(7), 897-910, doi 10.1175/JTECH-D-11-00103.1.

## Baggage car steam heater car (1.12.2)

A Steam Heater Car (Baggage) is for sale in the Equipment window. It is the game's baggage car with the boxcar heater's two steam generators, 4,000 gallon water tank and 500 gallon diesel tank, to match a passenger train.

- It heats exactly as the Steam Heater Car does (see above), with the same ceiling, tanks, rows, Heat valve and multiplayer rules, and heaterCars in the feed. Its tanks are in the boxcar car's order (slot 0 water, slot 1 diesel), and Aux Fuel Cars 2.3.0 fills it (aux-fuel-cars.json lists it). The water fills 3 m from the middle toward one end and the diesel 3 m toward the other; a car under the wrong point does not fill. A bought car arrives with both tanks empty.
- It carries no mail. It keeps the baggage car's six doors and bag racks, and its passenger paint schemes: Heavyweight Green, Pullman Green, Pullman Green (Dark), Passenger Maroon, PRR Tuscan Red, Southern Railway Green and B&O Blue.
- The $4,700 price is the $3,500 Passenger Classes sells the stock baggage car for, plus the game's own tender rule for its water ($1,200 for 4,000 gal), the same sum that makes the boxcar car $2,150. The generators and the diesel tank are not priced. The 75,000 lb empty weight is an estimate, about the stock 60,000 lb plus the same 15,100 lb of tanks, generators and piping as the boxcar car.
- With MH Train Lights installed, the baggage heater car has the lamps that mod adds to the baggage car.
- A mod that reads the definition id finds it as ashenmare/rfu-baggage-steam-heater-car.

## F7b steam generator car (1.2.0)

An F7B Steam Generator Car is for sale in the Equipment window beside the Steam Heater Cars. It is the game's EMD F7B hull with no engine and two steam generators, a 1,200 gallon diesel tank and an 1,800 gallon water tank. Real railroads made them: Amtrak's HC 12 was a Great Northern F7B, and the D&RGW's 252 and 253 were PB-1 B units.

- It is a car of its own, bought and sold, and not a conversion: an F7B you own stays an F7B. It heats exactly as the Steam Heater Car does (see above): the same 5,000 lb/h ceiling (two generators of 2,500), the same diesel and water burn, the Heater tab and Heat valve, the same multiplayer rules, and heaterCars in the feed.
- It looks like an F7B and wears the game's eight F7B paint schemes (Customize). It makes no exhaust and no engine sound, and it has no cab, throttle or engine roster entry. Since 1.4.1 its Customize window has the F7B's color rows (Primary, Secondary, Tertiary, Extra, Grab Irons, Rear Ends, Side Skirts, Exhausts, Underframe, Trucks, Side Number, Lettering), registered for it at each world load the way the game registers them for the F7B. The Customize copy button (copy to coupled) now also carries an F7A's or an F7B's scheme and colors onto it: the game's own copy skips it, because the schemes are one set per hull (an F7A's scheme is not offered to an F7B in the stock game either), so the button looks for the heater's scheme of the same name and keeps the colors the heater's parts take. An F7A's nose, cab and rear grab irons have no part on the F7B, so those three colors do not come across. Copying from the heater onto an F7A is the game's own rule and does not happen.
- The tanks are the car's two load slots, slot 0 rr/diesel-fuel (1,200 gal) and slot 1 rr/water (1,800 gal), in that order for good (the boxcar car's are the other way round). A diesel stand and a water column fill them like any car, and Aux Fuel Cars 2.3.0 fills it (aux-fuel-cars.json lists it). The diesel fills near the middle of the car and the water 3 m past the middle toward the other end; a car under the wrong point does not fill. A bought car arrives with both tanks empty.
- The 165,000 lb empty weight and the $3,000 price are estimates. The F7B is listed at 230,000 lb and the engine, generator and motors are not there; no source gives a figure for the shell. The game prices only engines and tenders by rule (the stock F7B comes to $32,700), so the car sells at an authored price: a salvaged B unit converted, a little more than the boxcar car's $2,150. Full, the car weighs about 189,300 lb (the game adds 9,304 lb of diesel and 15,015 lb of water).
- The car type is SG, the Steam Heater Car's, so no industry orders it. A mod that reads the definition id finds this car as ashenmare/rfu-f7b-steam-generator-car, and the others as ashenmare/rfu-steam-heater-car and ashenmare/rfu-baggage-steam-heater-car. Tag Loads 1.1.0 and later shows the heat line on heater cars.
- Info.json now requires the game's F7 pack (rr/ld-f7), which the car and its paint schemes are cloned from. Without this mod the car is a car whose definition the game no longer has: sell it first (see above).

## Platform fueling (1.5.0)

While a passenger train stands at Bryson's station, its diesel locomotives' fuel tanks and any steam heater car's diesel tank are topped up from the diesel in the Bryson Engine Service's storage, the same diesel the diesel stand beside the roundhouse draws on. It is the fuel tank counterpart of the generator water that fills at a passenger stop.

- The fuel is real. Every gallon pumped comes out of the stand's storage, the way the game's own stand takes it. An empty stand pumps nothing, and nothing is ever made. No money moves, the fuel was paid for when it was delivered to the stand.
- A train counts as standing when a car has been stopped on one of the station's tracks for 10 seconds, and every car coupled to it counts too (the same test as the generator water). Only cars you own are fueled, as at the game's own stand.
- The rate is the setting Platform fuel (gal a minute), 100 by default, 10 to 1,000. It is one hose: the units at the stop share it, filled one after the other in the order of their car ids, each to the top of its tank before the next. Game time counts, so a wait or a time skip fills the tanks at that rate.
- Platform fueling switches the whole thing off, on by default. The host's settings act in multiplayer.
- Only Bryson's station is paired by default (it is a real station stop; Dillsboro is small and Whittier yard is away from the city). A file platform-fuel.json in this mod's folder replaces the pairs: {"pairs": [{"stop": "bryson-house", "source": "bryson-roundhouse-ops", "load": "rr/diesel-fuel"}]}. The stop is the id of the industry the station belongs to, the source the id of the industry whose storage holds the fuel, the load the fuel's id. A pair that is not on the map does nothing. Read when a world loads.
- The Fuel row of a diesel and of a heater car adds ", filling" on the host while it is being fueled. A client's window does not show it.
- The debug log gets one platform-fuel line a visit (the gallons each car took, the stand's gallons before and after, and why it ended). Nothing goes to Player.log.
- Not tested in multiplayer, and the game's own stop test on Bryson's platform tracks is only proved on the game's code with a stand-in for the cars' positions.

PERFORMANCE CURVES (1.8.0, models and reading help 1.8.1, articulated engines 1.9.1, line names 1.9.2)
A window of its own, "Performance curves", opened from the Curves button in the Engine House or the Curves row on a steam engine's Fire tab or a diesel's Engine tab (that one opens it on that engine). It draws graphs against speed, from 0 to the highest top speed of the engines picked: Pull (lb), Power (rim hp), Steam (lb an hour) for steam engines and Fuel (gal an hour) for diesels. The Steam graph shows only when a steam engine is picked and the Fuel graph only when a diesel is. Up to three engines are picked from three dropdowns, your own engines first and, below a line, every locomotive model in the game's library (the game's and your mods'), A to Z; each keeps one color in every graph and in the legend (blue, orange, bluish green, a colorblind-safe set), and the legend names the road number and the model. The Read at slider puts a line through the graphs at a speed and prints each engine's pull, power, steam and what limits it there; under the graphs are each engine's start pull, its peak power and where, the speeds the boiler limits and the wheels slip, and its top speed.
- Pull. The bold line is RFU pull, the pull the engine can deliver: the least of the cylinders' (the game's own pull at full regulator and the cutoff of most pull), the boiler's and the rail's. The thin line is Vanilla pull, what the game alone gives that engine, with unlimited steam: none of this mod's pull tables, piston curve or cylinder counts. The dashed line is the pull the boiler can hold at full regulator, with the cutoff shortened until the steam used is the boiler's most; at low speed it is far above the graph and the graph leaves it off the top. With one engine picked, a shaded band is where the boiler is what limits the pull. With two or three there is no shade (the bands would run together); each engine has a ring on its bold line at the speed the boiler starts limiting and another where it stops (on the pull, power and steam graphs), and none where the boiler limits from a stand or to the top speed. A strip under the graphs shows the line styles and the ring.
- Power is rim horsepower, the pull times mph over 375, before the engine's and tender's own running resistance. It is not drawbar horsepower; a dynamometer car reads lower by that resistance. Bold is RFU power, what the engine can keep up with, thin is Vanilla power, the game's own.
- Steam is the steam drawn at the available pull (the cylinders', the booster's if it is cut in, and nothing for the pump, dynamo or whistle), against the boiler's most as a flat dashed line.
- What is assumed for steam: full boiler pressure held, a hot fire at the Grate limit setting, water in the glass, full regulator with the reverser at the cutoff of most pull (shortened where the boiler cannot feed it), cylinder cocks shut, the engine in perfect condition on dry rail with a full tender's weight, the wheels turning at the train's speed. The engine in play can sag below these: past the boiler's limit its pressure falls instead of stopping at the limit, so the real pull falls too.
- Read from the engine itself, as the mod runs it: the cylinders, drivers, pressure, heating surface and start pull the game made it with, the top speed it rolled (the game gives each engine its own, 5 to 9 mph over its driver's diameter in inches), the mod's own boiler for it (its grate and surface from the table or your engines.json, the modern boiler where Modern steam power is on and the engine is marked, an oil burner's cap), whether it is superheated and compound, the piston speed curve setting, and a booster if one is fitted and the setting is on (cut in from a start and held to 35 mph, its steam out of the same boiler).
- Diesels: the thin line is the game's own maximum pull (the starting pull until 0.95 x the top notch's horsepower x 375 / mph falls under it, DieselSimulation), the bold line the pull the game's own diesel simulation settles at, at full notch forward with each speed held until it settles, held to the dry rail. The simulation is the game's code run on a copy; the engine in play is not touched. Fuel is this mod's rate at that load (the Diesel fuel rates setting; off, the game's own 0.4 lb a horsepower-hour of the engine's hp). Rim hp is the same pull x mph / 375. The weight on the rail is the car's empty weight. The Engine tab has the same Curves button.
- Articulated engines (1.9.1): drawn as the game and this mod run them. Every engine set's pull is added (each set is a simple engine with its own cylinders, drivers and pressure, all on one reverser), one boiler feeds them all (the Steam graph is all the sets' steam together against the boiler's most), and each set meets the rail with its own weight, so the bold pull can sit under the thin one at low speed while one set is at its rail limit. A compound is drawn the way it runs: the game gives its low pressure set a pressure of its own and has no receiver between the sets, and this mod charges a compound's work 0.857 of a simple engine's steam (a superheated compound as said under the steam rate above). Nothing about how an articulated runs changed in 1.9.1. An articulated's other sets work the reverser as if their top speed were 75 mph (the game's own figure), so the cutoff of most pull is the best for the sets together.
- Read at (1.9.2): the slider under the graphs reads every line at one speed. The Follow box beside it, on when the window opens, moves the slider to the speed of the engine in the first picker (1.9.12; before, the engine selected in the game), about four times a second, rounded to a whole mph. With None in the first picker, or a library model there, it follows the engine selected in the game, and no engine at all leaves the slider where it is. Moving the slider by hand turns Follow off; ticking it again resumes. An engine in a multiple-unit set moves at its train's speed, so it reads that.
- No curve: fireless engines (not graphed yet), a locomotive whose figures can't be read, a slug, and a diesel with another mod's prime mover (it has no simulation to run). They are listed in the pickers with the reason beside the name, and picking one draws nothing.
- Models (1.8.1). A model is a locomotive definition from the game's library, picked with or without a car of it. Its curve is worked the way a new car of it would be: the definition's cylinders, pressure, heating surface, published pull and weight on the drivers, this mod's table and your engines.json for the engine, and the settings in force. The top speed is the middle of the game's roll (the driver's inches plus 7 mph), where your own engine has the speed it rolled. No booster is fitted (a car has none until the shop fits one) and no superheater is added beyond what the definition or the table says. Coal or oil as the definition says. A diesel model runs the game's own simulation from the definition with the starting pull a new car is rated at. Two definitions with one model name and the same figures are one model; the same name with different figures stay two, told apart by identifier. A model's curve is worked when you pick it and kept for that model until a setting changes. A diesel of another mod that the game's own spec would run (a slug is the known case) shows as a plain diesel if the mod has not told this one it is a slug; only the game shows that.
- Honest steam off: the engine draws the game's own steam use, not the steam these curves charge, so the Steam graph and the boiler's limit are not what the engine does; the window says so.
- A shut window does nothing. The curves are worked when the window is built, a pick changes or a setting changes, never on a timer, and the window saves nothing. On a client it works from the client's own copy of the engine, this mod's engine table and files on that computer, and the host's settings the mod already sends (the grate limit, the piston curve, Modern steam power, the booster switch). Not tested in multiplayer.
- Only the game can show how the window looks: that the graphs draw, where the labels sit, how the colors read, what resizing does. If a graph is missing or the window throws, it logs once in Player.log and stops after five failures; the Fire tab and the Engine House go on. With the debug log on, each curve worked writes a "curves" line with the engine's start pull and boiler beside the game's own.
READING THE CURVES (1.8.1, also behind the ? button in the window)
- Bold is RFU pull: what the engine can keep up with. Thin is Vanilla pull: the game without RFU, with unlimited steam. Power has the same two lines. Dashed is the pull the boiler can hold. A ring marks where the boiler starts or stops limiting.
- Three things can cap a steam engine's pull. Slow, the push of the pistons caps it, and more steam would not help. In the middle the fire and boiler cap it, they can't make steam fast enough. Fast, steam can't get in and out of the cylinders quickly enough. The readout says which.
- A diesel pulls hardest from a stand and fades as speed rises, because its power is fixed. A steam engine starts softer and holds on at speed.
- Rim hp is power at the wheels, pull times mph over 375. It is before the engine's own running resistance, so a drawbar figure is lower.
- Assumed is full pressure, a hot fire, a full glass and a dry rail.
The offline tool for the same numbers is not shipped.


## Units (1.9.3)

Units (US, the default, or Metric) sets the units of this mod's own figures: the Fire and Engine tabs, the Engine House, the Performance curves, the /rfu readout and the notes. Pressure in Metric (bar, the default, or kPa) is the pressure unit whenever the figures are metric. Metric shows temperatures in C, pressure in bar or kPa, coal, steam and the grate's load in kg and kg per m2 (areas in m2), water and fuel in litres, the driver size in mm and the pull in kN. Speed stays mph. Both settings are this computer's own, so a host in US and a player in Metric each read their own units.

It is display only. What the mod stores, its numbers, the saves and the feed (FEEDS.md keeps its imperial keys) are as they were. The game has no units setting, so the game's own screens, and the settings labels and the help text here, stay in lb, gal and miles. A metric figure is rounded as the lb figure was (whole under 100, tens above), so 1,540 lb/h reads 700 kg/h. Numbers use the player's own culture in Metric (11,0 bar in a German one); US is the same text as before in every culture.

The German translation mod (enusde/german-translation): when it is loaded and its settings file reads, this mod follows its choices instead, and the Units and Pressure picks hide while the translation mod's units apply, a line in their place saying so (the tooltip of the Units pick says the same). The picks are worked out when the Mods tab is built and when a value in it changes, so if that mod's settings change while the tab is open, the rows update when the tab is built again or a value in it changes. The file is ModSettings/enusde-translation.json in the Railroader folder. It is read at each world load and again when it changes (checked every few seconds), and never written. Weight sets the coal, steam and grate figures and the areas, volume sets water and fuel, distance sets the driver size and force sets the pull. Each is metric, mixed or original, as that mod's own settings have them, and an empty one follows its Convert and Show originals choices as it does. Mixed shows the metric figure with the original beside it in brackets, 100 kg (230 lb)/h, the form that mod's own converter leaves alone (every Mixed and Metric row of this mod was run through it and none changed). For the same reason a Mixed row has no k form (27,000 lb/h reads 12,250 kg (27,000 lb)/h) and the grate's kg per m2 is shown without its original. Temperature and pressure are not that mod's: they read C and this mod's Pressure pick when its weight or volume is metric or mixed, F and psi otherwise. Numbers use its number culture, de-DE unless the file names another. That mod only converts when its language is not English, so with English chosen this mod uses its own setting. A file that is missing or broken is one line in the log and this mod's own setting is used; with that mod not loaded the file is not looked at.

## The steam plume (1.9.3)

Realistic Boiler Power (a data mod by another author, 1.9.4): the two work together, and one line in Player.log says so when it is loaded. That mod rewrites every stock steam engine's heating surface to a figure worked backwards from a horsepower target, so its surfaces are not the engines' real ones (the P-48's 3,613 sq ft becomes 7,927, the B-65's 6,579 becomes 12,396). What follows from it here:
- The B-65 (Modern) and the P-48 (Express) keep this mod's own boiler: their grate and evaporating surface come from this mod's table, so the most steam they make does not change. That mod raises what the game lets their cylinders ask at low and middle speed, so they run on the boiler's limit over more of their range (the P-48 from about 20 to 49 mph, where it then holds about 2,700 to 3,350 indicated horsepower). The Vanilla pull line in the Performance curves window shows the higher figure, the RFU pull line what the boiler holds.
- Every other engine gets that mod's stronger pull, most at low and middle speed, on top of this mod's piston speed curve. For an engine with no surface in this mod's table, the grate this mod estimates grows a little with it (it is held to a share of the starting pull, so by about 12% at most) and the boiler is taken as heavier, so it warms slower and loses more heat standing.
- Not tried in the game together; worked from that mod's 1.0.1 script and this mod's code.

The steam plume's change between dark smoke and white steam eases over a few seconds (about 2 going dark, 3 going clear) instead of switching. The targets are the same: a firing, a hard pull, a low boiler and a banked or dead fire look as they did. It is the same whatever the frame rate. The diesel exhaust is as it was.

## Changes
1.12.2: Added: a steam heater car made from the baggage car.
1.11.1: Fixed: a parked diesel could stay revved up for good while pumping air. It now goes back to idle when its pump stops. Fixed: each steam charging point's coal has its own name in a waybill list; they all read Steam Plant Coal.
1.11.0: Added: Every day, a tick box beside an engine's wake-up time in the Engine House. The engine is ready at that time every day until you cancel it.
1.10.4: Fixed: a light engine starting up a steep hill could start and brake over and over. Changed: the sawmill's charging point is off for new installs and for settings from before 1.10.0; if your settings say it is on, it stays on. Switched off, a coal car waybilled to its plant is cleared or rerouted by the game, or reported if it can't be. Changed: new installs start with every steam charging point off; in multiplayer, set them the same as the host.
1.10.3: Fixed: the Auto Engineer waits on the load meter only when starting from a stop, so a train that slows on a grade notches back up promptly.
1.10.2: Changed: the Auto Engineer notches up like a crew reading the load meter: the next notch only once the amps have dropped back (and, with Tetz's Locomotive Traction 2.21.2 or newer, once the last notch has fully loaded).
1.10.0: Added: a switch for each steam charging point (Sylva, Whittier, Bryson, Gov Island, Andrews) in Preferences > Mods, all on by default. A site that is off adds nothing to the map there. Added: one line in Player.log when cars are waybilled to a steam plant the map lacks.
1.9.12: Changed: locomotives that the Electrification mod runs as electrics are left alone: no diesel charge, no auto start-stop. The curves window's Follow tracks the engine in its first box, not the selected engine.
1.9.11: Text only: the B-65's coal saving from its feedwater heater is up to a fifth, not about a fifth; no Conductor named.
1.9.10: Changed: a save keeps each engine's main reservoir and a load puts it back, where a load gave 140 psi. A save from an older version still loads at 140 once.
1.9.9: Added: a steam charging point for fireless engines at the Snowbird Paper Products mill in Andrews, with a steam plant of its own.
1.9.8: Added: this mod's own rows for the rlw Pennsylvania engines. The K4s and M1s are modern, with their real grates and heating surfaces; the L1s are modern with their tested steam. Added: a mod pack's realistic-fuel-use.json may set "power": "modern" or "1916" for its engines. Changed: the grate estimate for a superheated pack engine with no row takes the superheater out of the total first.
1.9.7: Fixed: idle up for air works for a departure given right after loading a save. Added: the debug log says why idle up for air did not start (idle-up-skip).
1.9.6: Added: Idle up for air. A diesel standing still with short air runs up to the 5th notch with the reverser in neutral to pump the train up, and goes back to idle when it is charged, also while the Auto Engineer waits for the brakes to release before it departs; a setting, on by default, the host's. Fixed: with the lead in neutral, every unit in multiple went forward at the lead's notch and pulled; they now stay in neutral with the lead.
1.9.5: Fixed: two warnings at every load about the track of the steam plants at Bryson and the Gov Island Steel Works. Changed: the Express engines' pull from 10 to 23 mph is one smooth join. Fixed: the thin Vanilla line in the performance curves is the game alone (it had this mod's pull table, piston curve and cylinder counts in it).
1.9.4: Added: three more steam charging points for fireless engines, at the Whittier Saw Mill, at Bryson and at the Gov Island Steel Works, each with a steam plant of its own. Added: an Express mark for fast passenger engines of the 1920s and 1930s. The P-48 has it, with an Elesco feedwater heater and a bigger steam figure from a sister engine's test: it pulls harder above 17 mph, works harder and burns more coal at speed. Changed: the P-48's boiler uses its prototype's grate and heating surface. Changed: the B-65 has a feedwater heater; the same pull, up to a fifth less coal (about 14 to 17 percent in ordinary work). Added: a note in Player.log when Realistic Boiler Power is loaded.
1.9.3: Added: a Units setting, US or Metric, with a Pressure pick (bar or kPa); the mod follows the German translation mod's unit choices when it is installed. Changed: the steam plume eases between dark smoke and white steam over a few seconds. Added: the feed lists a bought booster's pull, cut-out speed and axle load.
1.9.2: Added: engine data can switch off a fireless engine's air pump and dynamo steam (airPump, dynamo), for engines that ran on charged air tanks and a battery. Changed: the curves name their lines Vanilla pull and RFU pull. Added: a Follow box in the performance curves window; the Read at slider follows the selected engine's speed.
1.9.1: Added: the Performance curves graph articulated engines, yours and any model. Changed: an engine or model with no curve (a fireless engine, one that can't be read) is listed in the pickers with the reason beside its name.
1.9.0: Changed: a steam engine with a superheater uses about 12% less steam, so less water and coal, for the same work (the saving is 0.75, not 0.85, from period test data); the heavy superheated engines (the F-71, C-55, P-43, D-46) can pull a little more at speed, where the boiler held them back. The modern engines (the B-65 and its kind) and saturated engines are unchanged, and a superheated compound keeps its old figure. Engine prices follow the water a mile, so superheated engines cost more to buy (the 23 stock engines run from 4% under to 22% over the game's price, the C-55 $800 more) and the oil conversion fee, a percent of the price, follows. Fixed: ticking a mod in the game no longer crashes it because of this mod; this mod's hooks stay on until the game restarts and do nothing while it is unticked.
1.8.1: Added: the Performance curves pickers list every locomotive model in the game, not only your own, and a ? button that explains the graphs. Changed: with two or three engines, rings replace the shaded bands.
1.8.0: Added: a Performance curves window. It draws a steam engine's or a diesel's pull, power and steam or fuel against speed, for up to three engines at once, with a speed readout. Open it from the Curves button in the Engine House or on an engine's Fire or Engine tab. Changed: the F-71 makes steam like its real 1917 grate, 88 sq ft where the game's figures gave it about 98, so it is a little weaker on a long pull.
1.7.0: Changed: a steam engine no longer loses its pull in a cliff between 1,200 and 1,800 feet a minute of piston speed. The pull is the game's own up to 1,200, then falls 0.025% for each foot a minute, 80% at 2,000, never under 60%, and an engine marked with poppet valves keeps its full pull to 1,500. The engine, the train rating and the Auto Engineer's plan all use it. The new Gentle piston speed loss setting (on) turns it off, and the host's choice decides in multiplayer. Added: modern engines (the B-65) pull and steam as such engines did on test, about 4,400 rim horsepower at 60 mph against 1,200, with the new Modern steam power setting (on). The game prices an engine from its rating, so the B-65 costs about a quarter more (its road term 21,600 against 14,000). Changed: the grate is estimated from the evaporating surface where the table gives one, so the D-46's and the P-43's boilers are smaller (about 10% and 5% less steam), and the B-65 has its builder's 90.2 sq ft. Added: a trailing truck booster the host can buy in the Fire tab of the B-65 (offered only on engines with a published booster figure). It cuts in at 21 mph or less and out above 35, pulls by the 1926 chart (14,000 lb at a start on the B-65), and uses steam from the boiler. The new Trailing truck boosters setting (on) and Booster price setting (100%). The Auto Engineer does not know about it yet.
1.6.12: Changed: the Auto Engineer never lights a fire that is out. An engine that can't move stops, and you give the order again when it's ready: nothing is ended, kept, restored or switched to Manual for you any more, and a train that runs short of steam on its way is not restarted by the mod. Changed: cars standing with nothing that can make air (no engine, or only engines with the fire out or shut down) get hand brakes set, and a lit fire is never tied. Fixed: a fireless engine with no steam said "Fire is out"; it now says to charge it. The Auto Engineer's stop lines say the reason: fire out, not enough steam, or no steam. Changed: the generator and train heat rows on an engine's tab (and the Heat valve) show only when passenger cars are coupled. Fixed: a conversion that fails partway no longer breaks car syncing in multiplayer.
1.6.6: The Auto Engineer's quick notch down now also works beside another mod that adds to the planner's action list. A car that Locomotive Traction had not set up yet when first asked is no longer taken for no slug for the rest of the session.
1.6.5: Fixed the Auto Engineer braking a lone diesel to a crawl on a short move with Auto Engineer notches like a crew and Auto Engineer accelerates gently on. Right after a notch up it could not lower the notch, so it braked instead. It now notches down at once, and only a notch up waits the delay.
1.6.4: Fixed a slug of Locomotive Traction being taken for an engine. It was auto stopped like an idle diesel, which stopped its own pull, and it kept a train with a shut-down engine from being tied down. A slug is now no engine here: no fuel burn, no auto stop, no Engine tab, no feed row, no refueling, and it makes no air. Nothing changes without Locomotive Traction.
1.6.3: Fixed the Fire tab's "burning down, N% left" going back to 100% when you click Hot and then Out again. The bed keeps its coal and the percent stays against the full it burned down from, until the fire has climbed back to its pressure. A debug line says what each fire change did to the bed.
1.6.2: Fixed the tie-down. An engine that coupled onto a tied cut did not release the mod's hand brakes, and a car or train set down again afterwards was never tied again and could run away. An engine standing beside a cut, not coupled, no longer counts. The hand brakes now come off only when a coupled engine really has air (it has fed the train for five seconds and its main reservoir is at 90 psi), not the moment an engine is started, so a train started after hours shut down no longer lets go. A hand brake of the mod's that you released and set again is yours and stays. A train whose only running locomotive is cut out is tied too. After every load each standing cut is looked at again. Fixed parked cars costing frame time: a bleeding cut is bled once a minute and rests in between. Fixed auto-stopped diesels starting the moment they came into view. Fixed the Debug log and Toolbar rows showing the wrong state before this mod had a settings file, and saving another setting then flipping those shared switches for every mod. Corrected the bleed time in every text. At 0.3 a good car lets go from 50 psi in about 12 hours, not 3.5. A crash can no longer leave a broken debug or toolbar switch file.
1.6.1: Added tying down a train whose every locomotive is shut down: after a minute its cars get the game's own count of hand brakes and each dead locomotive its own, so a train parked with its engines off no longer lets go when its air has bled away; they come off when an engine makes air again.
1.6.0: Added real air pumps: each engine pumps air as its real pumps did (one 9-1/2 in. pump 0.38 psi a second, a cross-compound 1.29, two 2.58; the game gave every engine 0.5), a diesel's compressor follows its RPM, and diesel units in multiple share their main reservoirs. Settings Real air pumps, Air pump rate and Join MU main reservoirs. Added Tie down standing cars: a cut left standing with no locomotive gets hand brakes after a minute (the game's own count), so cars whose air has bled off no longer run away; the hand brakes the mod set come off when an engine couples on. Fixed a train with an engine shut down no longer counting as stopped at a platform while its brake cylinders bled (1.4.0 to 1.5.2): station steam, the platform water fill and fueling, and the game's own boarding and unloading stopped.
1.5.2: Changed the Parked brake bleed-off default from 2.2 to 0.3 psi a minute (about 12 hours for a good car to let go from 50 psi, 6 hours worn; was about an hour and a half). A settings.json still holding exactly the old 2.2 moves to 0.3 once.
1.5.1: Fixed an engine starting or stopping out of view turning engine sounds off for the session (the game has no model for it then, and the mod no longer asks for a sound).
1.5.0: Added Bryson's station topping up diesel tanks and heater car fuel from its diesel stand at passenger stops (settings Platform fueling and Platform fuel).
1.0.0: Added heat that yields to traction. A steam engine working hard on a grade with its pressure falling cuts back its train heat (all of it at 95 percent of the working pressure, none at 85) and gives it back as the pressure recovers. The Train heat row says "Cut for the grade" and the feed has heatCut.
1.0.0: Added prices from the steam model. A steam engine's thirst term in the game's price now follows the water this mod's steam model burns a mile at the road speeds, in the game's own band, and an oil tender is priced like its coal original (the Oil Conversion pack's promise).
1.0.0: Added to the feed: each design's water and coal a mile (a diesel's gallons a mile at 25 mph), the oil conversion fee, and the two labor settings.
1.0.0: Changed the steam generator of the E7 (3,000 lb/h, 1,200 gal), E8 and E9 (3,250 lb/h, 1,950 gal) to the EMD manuals' figures, in place of the estimate of two generators and 1,200 gal.
1.0.0: Changed diesel fuel under Tetz's Locomotive Traction with its API 4 to follow what it says of each diesel (its API 4), so a diesel it does not model is charged the game's load with the usual 0.93 and not as if it were modelled.
1.0.0: Changed the steam smoke to darken as a steam engine works harder (the coal burned a sq ft of grate): a hard-worked engine now draws a dark column all the time, not only after a firing. The size of the smoke is unchanged.
1.1.0: Added a steam heater car (a 40 ft boxcar with two steam generators, 4,000 gal of water and 500 gal of diesel) that heats the passenger cars coupled to it, with a Heater tab and a Heat valve.
1.1.0: Added heaterCars to the feed.
1.1.0: Changed the start of a car with no saved temperature (every coach on the first load after updating) to 60 F, or the air when warmer, and the start is saved with the car.
1.1.1: Added shop steam on repair tracks. A passenger car standing on one is held at 60 F free, like a platform car.
1.1.1: Fixed coaches cooling at a station platform while their engine heats them. The station's steam is now a floor of 60 F under the engine's heat, not a replacement for it.
1.1.1: Changed a diesel heating coaches at a platform to stay running and pay for the steam, also while the station warms cold coaches to 60 F. It could be auto-stopped then, and the coaches stayed at 60 F.
1.2.0: Added an F7B steam generator car (the F7B hull with no engine, two steam generators, 1,200 gal of diesel and 1,800 gal of water) that heats the passenger cars coupled to it, like the steam heater car.
1.4.0: Added real air leaks in the cars' own air (Brake pipe leak and Parked brake bleed-off, switched by Air leaks), so the pumps really cycle. Modeled on Diesel Compressor RPM.
1.4.0: Changed the Air leaks setting (a percent of the FRA limits) into that on/off switch; the pump's steam pays for the leaks, with no separate leak steam.
1.4.0: Added support for Diesel Compressor RPM: its air leaks and pump rates are used when it is loaded, and this mod keeps the pump's gate and steam.
1.4.0: Added RealisticFuelUse.Api.PressureFraction(carId) for other mods.
1.4.0: Fixed a diesel shut down, by hand or by auto start-stop, keeping its SD7 radiator fans turning (a 1.3.0 regression: they stop again as in 1.2.1).
1.4.0: Fixed a steam engine's electric lamps (headlight, rear and tender lights, cab lights) staying lit while its dynamo is not running (fire banked, no steam to move on, or idle); they go dark and come back as set.
1.4.0: Fixed a steam engine with no working steam chuffing while another engine hauls it.
1.4.0: Fixed the whistle's steam plume ignoring the pressure at 0 psi and under (for the engine whose cab is loaded).
1.4.0: Fixed a few small allocations per call when reading Tetz's Diesel Traction engine load.
1.4.1: Fixed the F7B heater unit taking the F7B paint schemes and colors (its Customize window had no color rows, and the copy button from an F7A skipped it).
1.4.2: Changed the heater rows: the heater car's one Generator row is now Steam, Water and Fuel rows, and a diesel's Generator row is Steam, Water and Gen fuel rows (the share of the ceiling reads "26% of 5,000", the time "11 h left").
1.4.0: Fixed the Fire tab's "can move in" and "full in" times jumping by minutes while a steam hose warms the engine or a lit fire climbs back; the heat they are worked from is now averaged over about 5 game minutes.
1.3.0: Fixed a steam engine waiting for pressure not resuming after a save and a load.
1.3.0: Added a shut-down diesel's radiator fans (SD7, GP9) slowing to a stop and spinning up when it starts.
1.3.0: Changed a steam heater car to heat the train first, and an engine to cover only what the car can't (the setting Heater car first, on by default).
1.3.0: Changed arriving cold and part-loaded to be read when the engine is delivered, not when it is ordered.
1.3.0: Added a Diesel fuel on delivery setting for how full a bought diesel's tank is on arrival.
1.3.0: Added opening a banked steam engine up to Hot when it is given an Auto Engineer order with a train over twice its own weight behind it.
1.0.0: Added fireless steam engines, which run on a stored steam charge with no fire, no coal and no tender.
1.0.0: Changed multiplayer: every player needs this mod now (the game refuses a join without it).
1.0.0: Added a steam charging point for fireless engines at Sylva Paperboard, where a steam plant makes the steam from coal (a Steam charge time setting).
1.0.0: Added steam from a hot engine. A coupled hot engine warms a cold one or charges a fireless one up to the donor's own pressure, paid from its water and fire (a Hot steam switch on the Fire tab, two settings).
1.0.0: Changed raising steam. The fire now grows as the boiler warms (gentle when cold, harder as the pressure comes up), the climb from cold still takes the setting's time and coal, and a hose from a hot engine helps most at the start.
1.0.0: Fixed fireless engines running as coal engines when another mod adds a slot (a sand slot), and the Boiler row reading falling while a hose warms the engine.
1.0.0: Added passenger steam heat on the real 1940s weather of the Sylva area. Passenger and baggage cars draw steam from the engine heating them, a steam engine paying in coal and water and a diesel in diesel (a Passenger heat setting, on with Passenger Classes).
1.0.0: Added weather files for other maps. A map pack can ship realistic-fuel-use-weather.csv for passenger heat (WEATHER FOR YOUR MAP, for pack authors).
1.0.0: Fixed the Auto Engineer braking, stopping and starting over on a climb with a worn engine when the comfortable acceleration is on: only a train the rate would hold back is ramped, and a worn engine's pull is counted at its condition.
1.0.0: Added steam from the steam plant. A cold steam engine at the Steam Charge column can take the plant's stored steam with the Hot steam switch, paid from the plant's store.
1.0.0: Added Keep heating trains running (on): auto start-stop no longer stops a diesel whose steam generator is heating cars, and the Generator row says "auto stop held".
1.0.0: Added station steam. Cars standing at the platform of Sylva, Whittier, Bryson, Andrews and Dillsboro are heated by the station, with no engine.
1.0.0: Changed passenger heat on Auto to follow Passenger Classes' Steam heat switch.
1.0.0: Changed a diesel's steam generator to run only while its prime mover runs.
1.0.0: Changed the fuel of EMD 567 era diesels (F7, GP7, GP9, SD7, SW1 and their kin) to the figures of those engines, about 3.5 gal/h at idle and 93 at full throttle for 1,500 hp.
1.0.0: Added a size for a diesel's steam generator, by model (SD7 2,750 lb/h, F7 and GP 2,500, E7 3,000, E8 and E9 3,250), cut by the engine's condition like its pull. Steam goes to the nearest cars first and a second engine serves the rest.
1.0.0: Added each car's own inside temperature: steam warms it, the air cools it, a cold car takes up to twice its steady steam until it reaches 70 F, and the temperature is saved with the car. Station steam keeps standing cars at 60 F. The cars' wear (a worn car needs up to 1.5 times the steam). The feed has insideF, insideTrend, comfortSeconds and heatShare.
1.0.0: Added a water tank for a diesel's steam generator (SD7 1,200 gal, F7 A 1,100 and B 1,800, GP 800, E7 1,200, E8 and E9 1,950). It drains with the steam, fills at passenger stops and weighs on the car (settings Generator water tank and Generator water fill).
1.0.0: Added the Generator row's steam, its share of the ceiling and the tank's time, and a Heat valve switch on the Fire tab and the Engine tab that stops an engine heating its cars.
1.0.0: Fixed an oil fuel from another pack that is not installed (SCOLD's Bunker C in an engines.json row): the engine stays coal and the log says so once.
1.0.0: Fixed diesel fuel under Tetz's Locomotive Traction when it already counts the generator's loss and the auxiliaries in its load (they were counted twice, about 13 percent too much at full throttle).
1.0.0: Changed a fireless engine's Charge row to the charge alone, and its Boiler row to read rising while the charging point fills it.
1.0.0: Added pullBasePsi to the feed, the pressure an engine's pull is rated against.
1.0.0: Changed the boiler to work in the real outside air. Winter costs more coal and a cold night cools a dead engine faster, rain is 10 percent worse, and the Fire tab has an Outside row.
1.0.0: Added arriving cold. New and used steam engines come in with the fire out, no pressure and the boiler at the outside air, and fireless engines empty (an Arrive cold setting, on), with an optional part load of coal and water (off).
0.5.5: Added superheated upkeep. Superheated engines (the 1920s and later road engines, 10 of the 23 stock steam engines) take about 15 percent more repair parts for ordinary repairs, and overhauls cost the same. The Superheated repair parts setting sets it, and 0 turns it off.
0.5.5: Removed the Superheated switch on the Fire tab. An engine saved with the switch off is superheated again, with the upkeep. Superheat now comes from the engine's engines.json entry or the shop job below, and request codes 4 and 5 answer removed.
0.5.5: Added a shop job, Add superheater, for a saturated steam engine on a repair track that can overhaul, for a fee set in Preferences > Mods. The engine uses less steam and pays the superheated upkeep, and the mark stays through an oil conversion.
0.5.5: Fixed the Auto Engineer stepping a diesel through all eight notches in a few seconds. It now waits about 2 seconds between notches.
0.5.5: Added a Notch delay setting (2 to 10 seconds, default 2) for how long the Auto Engineer waits between a diesel's notches. The planner follows it.
0.5.5: Added a comfortable rate of acceleration for the Auto Engineer, 0.30 mph a second by default (Comfortable acceleration, three settings). A light train pulls away at part throttle, a heavy train and braking are unchanged.
0.5.5: Changed a diesel's auto stop to count game minutes (Idle before auto stop, 10 by default). It also stops under an Auto Engineer order that wants no movement, and the order is kept.
0.5.5: Added oil firing, burning gallons by the fuel's heat with no coal bed and no hand firing. With the separate Oil Conversion pack, a repair track that overhauls converts a coal engine to oil and back for a fee set in Preferences > Mods, and the new tank or bunker holds enough fuel to relight and move a few miles.
0.5.5: Added OIL-ENGINES.md to the zip, for pack authors who want to add oil engines.
0.5.5: Added an Injector size setting (1.3 to 1.5, default 1.3) for how much the injectors can feed.
0.5.5: Added "refilling, about 2 m" to the Fire tab's Glass row while the injectors feed more than the engine uses, and a Grate row showing how hard the fire is worked and how thick the bed is.
0.5.5: Added an engine's own number of cylinders in engines.json, one number or one for each engine set. The pull, the Auto Engineer's plan and the exhaust follow it.
0.5.5: Added a tank engine's grip that follows its coal and water and falls as the tanks empty. Tender engines are unchanged.
0.5.5: Added Diesel smoke and Steam smoke settings (Vanilla, Realistic, Smoky). Smoky is the default, so exhaust looks different until you change it.
0.5.5: Added a firebox door that swings open while the fireman fires, on engines that have one, and a firebox glow that follows the fire. Each has a setting.
0.5.5: Added stoker-fed engines, those with 160,000 lb or more on the drivers that are not switchers. They have no firing puffs and no open door.
0.5.5: Added engine sounds for diesels from an installed sound pack (start-up, shutdown and notches), picked per engine on its Engine tab.
0.5.5: Added a soft diesel shutdown request, an answer on the car for each request and a request method, so another mod can drive fires and engines. REQUESTS.md in the zip has the codes.
0.5.2: Added a toolbar button that joins the shared ashenmare menu, and a setting puts it back on its own.
0.5.1: New: a Debug log (for bug reports) setting, off by default: it writes what the mod decided to a file you can send with a bug report (DEBUG LOG).
0.5.1: Changed: the run time (Engine House, Fire and Engine tabs) follows a sudden change in use: the last 5 minutes' rate when it is more than double or less than half the hour's.
0.5.1: Changed: a diesel's stop notice ("Shut down", "Auto stop") is posted once per shutdown instead of every two seconds, and again at the next shutdown.
0.5.1: Changed: shutting a diesel down by hand also switches its Auto Engineer off. An auto start-stop keeps the orders.
0.5.1: Changed: built for Railroader 0.6.3 (the car window tab works there again).
0.5.1: Changed: a steam engine starting downhill no longer needs the climbing pressure ("Not enough steam" at nearly full pressure); the grade counts along the way it will move.
0.5.0: Changed: auto start-stop is each diesel's own switch, on unless you turn it off; the railroad-wide setting is gone. A save where that setting was off gets every diesel's switch turned off once, at the host's first load.
0.5.0: New: the Engine House, a window behind a new toolbar button: every engine as a row with its fire, bars for coal, water and fuel colored by how long they last, run time and boiler pressure; sort, filter, jump to an engine.
0.5.0: New: bulk actions on the ticked rows: Light, Bank, Out, Start, Shut down, auto start-stop on and off.
0.5.0: New: wake up. A steam engine can be given a ready-by time of day; the host lights it a relight before, so it is at working pressure by then, also through a Sleep. Set from the Engine House for any number of engines.
0.5.0: New: a Help tab in the Engine House.
0.5.0: New: a setting to hide the Engine House button.
0.5.0: New: a steam whistle follows boiler pressure: under 60% of working pressure it is weaker and flat, and silent with none. A setting turns it off.
0.5.0: Changed: the feed's api is 3; autoStartStop is true whenever the mod is on (FEEDS.md).
0.4.2: New: every fire carries a weight of coal on its grate; Out burns it down at the rate the draft allows (minutes under working exhaust, hours standing), the Fire tab says "burning down, N% left" and has a Dump fire button. With the fire Out the fireman holds off the injector while the glass is in its band and can't feed under 30 psi.
0.4.2: Changed: the coal on the grate is paid when the fire builds it (a bank's heap, a thicker bed), and the Out bed burns what was paid, so Out is no longer a free bank; a dumped bed gets no refund. A bed never saved before (an old save) counts as paid once.
0.4.2: Changed: the last of an Out bed burns on a taper, so the heat fades out instead of stopping at once.
0.4.2: Changed: with no coal left, the bed on the grate burns down as under Out instead of being thrown away; a hot fire's bed is saved when it moves, so a reload neither charges nor hands back coal; the Fire tab's time left follows the coal burned while a thicker bed feeds a lighter fire.
0.4.2: Changed: compound engines (the Virginian AE) are charged 0.857 of a simple engine's steam for the same work.
0.4.2: Changed: a diesel the mod shut down no longer says it is out of fuel; its tag and the Auto Engineer say Shut down or Auto stop (the Engine tab's button says Shut down: auto start-stop).
0.4.2: New: Tetz's diesel-hydraulics get the Engine tab and can be shut down; the mod adds no idle fuel to them.
0.4.2: Changed: the 23 stock steam engines ship a researched first-pass Superheated setting (every 1920s-plus engine superheated) and, for three, the evaporating heating surface; engines.json overrides it.
0.4.2: New: with Rex's Tool Box loaded, a diesel somebody else shut down burns no idle fuel (not yet seen in game).
0.4.2: New: the feed adds each engine's fuel capacities (coalCapacityLb, waterCapacityGal, fuelCapacityGal).
0.4.2: New: the purchase window shows a locomotive's engine figures (steam: Max steam, Boiler pressure, Superheated, Drivers, Top speed; diesel: Drivers; drivers in whole inches), and the feed's designs map has them for every design.
0.4.1: First release.
0.4.1: New: steam coal and water by the power the engine makes, from real locomotive tests.
0.4.1: New: a heat balance per boiler; fires go Hot, Banked or Out.
0.4.1: New: the Auto Engineer drives steam by the 1916 rule, starts a train on the cutoff its weight needs and hooks up with speed.
0.4.1: New: the fireman recovers pressure at the fire's limit and borrows from the water glass on a hard pull.
0.4.1: New: steam figures from 10,000 lb/h on the Fire tab read like 27.4k, so the rows keep their width.
0.4.1: New: diesels burn fuel at idle, can be shut down, and stop and start by themselves.
0.4.1: New: Fire and Engine tabs in the car window, and a read-only feed.

## Building

Needs the .NET SDK (8 or newer) and a Railroader install for the game's dlls. Point the build at the game's
Managed folder (`Railroader_Data/Managed`) with a property or an environment variable.

```
dotnet build RealisticFuelUse.csproj -c Release -p:ManagedPath="<game folder>/Railroader_Data/Managed"
```

or set `RAILROADER_MANAGED` to that folder once and run `dotnet build RealisticFuelUse.csproj -c Release`. The build stops with a
message if the folder is missing. NuGet brings in Harmony and the .NET Framework reference assemblies.

The output is `bin/Release/RealisticFuelUse.dll` and `bin/Release/0Harmony.dll`. To try it, put both and the `Scripts` folder beside `Info.json`
in a folder named `RealisticFuelUse` under `Documents/Railroader/Mods`, and turn on Allow DLL Mods in Preferences.

## License

MIT, see LICENSE.
The release zip includes Harmony (MIT), see THIRD-PARTY-NOTICES.txt.

Making a Railroader mod? Use our settings menu in yours: https://github.com/ashenmare/railroader-mod-settings
Made with AI assistance (Claude), every release reviewed and audited in game by a human.
