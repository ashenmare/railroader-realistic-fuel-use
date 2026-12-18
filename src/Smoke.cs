using System;
using System.Collections.Generic;

namespace RealisticFuelUse
{
    internal enum Aspiration { Neutral = 0, Roots = 1, Turbo = 2 }

    // The Smoke setting: Vanilla is the game's own exhaust, Realistic and Smoky are the model below at 0.6 and 1 of its strength.
    internal static class SmokeLevel
    {
        internal const int Vanilla = 0, Realistic = 1, Smoky = 2, Default = Smoky;
        internal static readonly string[] Names = { "Vanilla", "Realistic", "Smoky" };
        internal static readonly float[] Scale = { 0f, 0.6f, 1f };
        // Smoky a shade darker: its own constants (the model's plain ones stay Realistic's); a strength of Smoky's is Smoky
        internal static bool IsSmoky(float scale) => scale >= Scale[Smoky];
        internal static int Of(string name)
        {
            if (name != null)
                for (int i = 0; i < Names.Length; i++)
                    if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return Default;
        }
    }

    // The diesel smoke, game-free. The game's exhaust controller lags the notch about five seconds and draws its smoke from its
    // profile's curves at that one number. This adds the dirt a real diesel shows on top of it, from five causes:
    //   puff    the fuel rack follows the notch at once and the air follows the engine's rpm (a Roots blower is geared to the crank and
    //           barely lags, a turbocharger spools over seconds): Puff x sqrt(notch rpm share - air), so even one notch is visible
    //   load    the pull is heavy (a loaded start): Load x pull squared (the engine's own normalized tractive effort, host only)
    //   lug     the pull asks for more than the notch's rpm gives: Lug x (pull - notch rpm share) (host only)
    //   haze    idle wet-stacking: a stack that has idled for minutes carries a light oily haze: Haze x wet
    //   cloud   and the next notch-up blows it out as a heavier dirty cloud: Cloud x wet, which clears under load (WetClearSeconds)
    // times what the kind of engine does (Roots 1, an unknown engine 1.5, a turbocharged one 2.2), times its wear (the car's own Condition:
    // a worn engine smokes up to double), times the setting's strength. dirt raises the game's density number, scales its rate and size, and
    // darkens its colour; the colour also darkens while the pull is rising (a loaded start). The figures are design values for a look, not
    // measured ones; only the game shows how it looks.
    internal static class SmokeModel
    {
        internal struct Cls
        {
            internal float TauUp, TauDown;   // the air's lag toward the engine's rpm, seconds
            internal float Mul;              // how much more than a Roots engine this kind smokes
            internal float Dark;             // colour index shift per unit of rising pull
        }

        internal static readonly Cls[] Classes =
        {
            new Cls { TauUp = 1.0f,  TauDown = 0.6f,  Mul = 1.5f, Dark = 0.45f },   // Neutral: a loco nothing is known about
            new Cls { TauUp = 0.15f, TauDown = 0.15f, Mul = 1.0f, Dark = 0.3f },    // Roots (EMD 567, every diesel the game ships)
            new Cls { TauUp = 3.0f,  TauDown = 1.5f,  Mul = 2.2f, Dark = 0.6f },    // Turbo
        };

        // Roots at the Smoky setting; every other kind and setting is these times its factor
        internal const float Puff = 0.5f, Load = 0.12f, Lug = 0.2f, Haze = 0.05f, Cloud = 0.45f;
        internal const float WearGain = 1.0f;          // wear factor = 1 + WearGain x (1 - Condition)
        internal const float WetBuildSeconds = 480f;   // idling this long (notch 0 or 1) fills the stack's wet to 1
        internal const float WetClearSeconds = 20f;    // the wet's time constant under load: 5% left after a minute
        internal const float MaxDirt = 0.6f;           // the most dirt, whatever the factors
        internal const float PullLagSeconds = 2f;      // the pull's own lag, for "rising"
        internal const float MaxRateMul = 2f;          // the rate never passes this many times the game's own (was 3, a cloud bigger than the engine)
        internal const float RateGain = 4f;            // rate factor = 1 + RateGain x dirt
        internal const float SizeGain = 0.5f;          // size factor = 1 + SizeGain x dirt (was 1; the most at Smoky is 1.35 diesel, 1.3 steam)
        internal const float DarkenMax = 0.8f;         // the share of the colour taken away at DarkenAt dirt and over
        internal const float DarkenAt = 0.25f;
        internal const float SmokyDarkenMax = 0.9f;    // Smoky a shade darker (was Half the way from there to black)
        internal const float SmokyDirtGain = 1.25f;    // Smoky a shade darker (was 1: the dirt a quarter more, before the cap and the shade)
        internal const float SmokyMaxDirt = 0.7f;      // Smoky a shade darker (was A little more opaque while dirty)
        // the game's governor: a first-order lag toward the notch's rpm, GovernorResponseTime 0.9 s for every
        // generated spec, 1.85 times faster coming down (DecelMultiplier). A client's
        // simulation isn't stepped, so there the rpm is this lag worked here, unloaded.
        internal const float GovernorUp = 0.9f;
        internal const float GovernorDown = 0.9f / 1.85f;
        internal const float MaxDt = 0.25f;
        internal const float Eps = 0.002f;             // under this the game's own numbers stand

        internal sealed class State
        {
            internal Aspiration Asp;
            internal float[] NotchRpm01 = new float[9];   // each notch's rpm, 0 at idle and 1 at the top notch, from THIS engine's own definition
            internal float Air, Pull, RpmEst, Wet;
            internal float Idle, Span;                    // the engine's own idle rpm and its idle-to-top range
            internal int LastNotch = -1;
            internal bool Init, WetLogged;
            internal float Puffed;                        // the puff part of the last step's dirt (the debug log's peak)
        }

        // The notch's rpm as a share of this engine's own idle-to-top range. A definition without nine usable numbers gets the game's own default row.
        internal static void SetRpm(State s, float[] notchRpm)
        {
            float[] d = notchRpm != null && notchRpm.Length == 9 ? notchRpm : new float[] { 275, 275, 355, 435, 515, 595, 675, 755, 835 };
            float idle = d[0], span = d[8] - d[0];
            s.Idle = idle; s.Span = span;
            for (int i = 0; i < 9; i++) s.NotchRpm01[i] = span > 1f ? Clamp01((d[i] - idle) / span) : 0f;
        }

        internal static float Clamp01(float v) => float.IsNaN(v) ? 0f : v < 0f ? 0f : v > 1f ? 1f : v;
        // what wear does: 1 for a car in perfect condition (and for a condition nobody can read), 1 + WearGain for a worn-out one (diesel and steam alike)
        internal static float Wear(float condition) => 1f + WearGain * (1f - (float.IsNaN(condition) ? 1f : Clamp01(condition)));

        // One step: dt seconds, the notch the engine is on (0 when it has no fuel), the setting's strength (SmokeLevel.Scale), the engine's
        // Condition (0 to 1), and on a host the engine's own rpm share and pull as the game stepped them (rpm01: idle 0, top notch 1; te01: 0 to 1),
        // else (a client, whose simulation isn't stepped) the rpm is the governor's lag worked here and there is no pull. dirt is the density
        // raise (0 to MaxDirt); dark is the colour index shift.
        internal static void Step(State s, float dt, int notch, float scale, float condition, bool host, float rpm01, float te01, out float dirt, out float dark)
        {
            dirt = 0f; dark = 0f;
            if (dt <= 0f || float.IsNaN(dt)) return;
            if (dt > MaxDt) dt = MaxDt;
            if (notch < 0) notch = 0; else if (notch > 8) notch = 8;
            float d = s.NotchRpm01[notch];
            Cls c = Classes[(int)s.Asp];
            if (!s.Init && !host) s.RpmEst = d;   // a first sighting is a steady state, not a start
            float r;
            if (host) r = Clamp01(rpm01);
            else
            {
                // the governor's lag, worked here: exact for a constant target at any dt
                float tau = d > s.RpmEst ? GovernorUp : GovernorDown;
                s.RpmEst += (d - s.RpmEst) * (1f - (float)Math.Exp(-dt / tau));
                r = s.RpmEst;
            }
            float te = host ? Clamp01(te01) : 0f;
            if (!s.Init) { s.Init = true; s.Air = r; s.Pull = te; s.RpmEst = host ? s.RpmEst : r; }
            float tauA = r > s.Air ? c.TauUp : c.TauDown;
            s.Air += (r - s.Air) * (1f - (float)Math.Exp(-dt / tauA));
            s.Pull += (te - s.Pull) * (1f - (float)Math.Exp(-dt / PullLagSeconds));
            // the stack's wet: it fills while the engine idles and clears under load
            if (notch <= 1) { s.Wet += dt / WetBuildSeconds; if (s.Wet > 1f) s.Wet = 1f; }
            else s.Wet *= (float)Math.Exp(-dt / WetClearSeconds);
            float rich = d - s.Air;
            float puff = rich > 0f ? Puff * (float)Math.Sqrt(rich) : 0f;
            float lug = te - d;
            float sum = puff + Load * te * te + (lug > 0f ? Lug * lug : 0f) + (notch <= 1 ? Haze : Cloud) * s.Wet;
            bool smoky = SmokeLevel.IsSmoky(scale);
            float k = scale * c.Mul * Wear(condition) * (smoky ? SmokyDirtGain : 1f);
            float cap = smoky ? SmokyMaxDirt : MaxDirt;
            s.Puffed = 0f;
            if (!(k > 0f)) return;
            float pk = puff * k;
            s.Puffed = pk > cap ? cap : pk;
            float total = sum * k;
            dirt = total > cap ? cap : total;
            float rise = te - s.Pull;
            dark = rise > 0f ? c.Dark * rise * (scale < 1f ? scale : 1f) : 0f;
        }

        // What dirt does to the game's own numbers (the postfix applies these to the profile's curve values read at value + dirt)
        internal static float RateMul(float dirt) { float m = 1f + RateGain * dirt; return m > MaxRateMul ? MaxRateMul : m; }
        internal static float SizeMul(float dirt) => 1f + SizeGain * dirt;
        // The volume bound: what is written is never more than MaxRateMul times the rate, and MaxSizeMul times the size, the game's own curve gives for the
        // game's own value. `raw` is the curve read at the raised value times the factor; `game` the same curve at the game's own value. No floor: where the game's own number is 0, so is this.
        internal const float MaxSizeMul = 1.35f;
        internal static float Bound(float raw, float game, float maxMul) { float cap = game * maxMul; return raw > cap ? cap : raw; }
        // the share of the colour left: 1 at no dirt, 1 - DarkenMax at DarkenAt dirt and over (the setting's strength picks Smoky's darker DarkenMax)
        internal static float Shade(float dirt, float scale) { float x = dirt / DarkenAt; if (x > 1f) x = 1f; if (x < 0f) x = 0f; return 1f - (SmokeLevel.IsSmoky(scale) ? SmokyDarkenMax : DarkenMax) * x; }
    }

    // The steam smoke, game-free. The game's chuff controller draws the stack from its profile's curves at one number, the engine's
    // (lagged) tractive effort, and its white is 1 - 0.75 x effort whatever the fire does. This reads the fire this mod already models (its mode,
    // the coal burned a sq ft of grate an hour, the boiler's pressure, the firings that coal makes) and gives the curves another effort to be read at
    // (effort + dirt), a rate and size factor, and a colour of its own (a worn engine, by the car's own Condition, smokes up to double: the dirt terms and the
    // good fire's grey are times Wear):
    //   Hot     a good fire at a steady pull is a light grey (GoodDark x the pull; Smoky a clear grey, SmokyGoodDark), darker as the burn rises (to HardGoodDark / SmokyHardGoodDark at FullLb); on top of it, dirt (the setting's strength times each):
    //           force  the fire burns past what a grate burns cleanly: ForceGain x (burn - CleanLb) / (FullLb - CleanLb), 0 to 1
    //           fresh  the fireman just fired: a black puff, FreshPerFiring a firing, gone as it catches (CatchSeconds). He fires as the coal goes: every
    //                  FiringLb of coal burned a sq ft is a firing, so a hard burn (FullLb, 150 lb a sq ft an hour, 0.0417 lb a sq ft a second) fires every
    //                  FiringLb / 0.0417 = 70 s, and a burn of 100 every 105 s
    //           lowP   pulling with the pressure under LowPAt of working: LowPGain x the shortfall over LowPSpan x the pull
    //   Banked  a thin light wisp: the curves at BankedEffort, BankedRate of their rate, BankedDark
    //   Out     steam only: the game's own numbers, white
    // The figures are design values for a look, not measured ones; only the game shows how it looks.
    internal static class SteamSmokeModel
    {
        internal const int Hot = 0, Banked = 1, Out = 2;   // the same numbers as FireMode
        internal const float CleanLb = 100f, FullLb = 150f;   // lb of coal a sq ft of grate an hour: burned cleanly to here, as hard as a fireman fires (Burn.FwHardBurn) at FullLb
        internal const float PullFull = 0.4f;         // the effort at which the pull counts whole
        internal const float GoodDark = 0.2f;         // a good fire at a full pull: this much of the way from white to black
        internal const float ForceGain = 0.6f, FreshGain = 1f, LowPGain = 0.3f;
        internal const float LowPAt = 0.9f, LowPSpan = 0.4f;   // the pressure share where struggling starts, and the span to full
        // A firing is the coal the fireman puts on between puffs: at the hardest burn (FullLb) one every HardFiringSeconds, so FiringLb = 150 x 70 / 3600 = 2.917 lb of
        // coal a sq ft of grate (a 50 sq ft grate: 146 lb, a dozen shovels). Every machine counts the coal burned (the host's draw, a client reads the written one).
        internal const float HardFiringSeconds = 70f;
        internal const float FiringLb = FullLb * HardFiringSeconds / 3600f;
        internal const float FreshPerFiring = 0.8f, CatchSeconds = 15f;
        internal const float MaxDirt = 0.5f;          // the most the curves' effort is raised by
        internal const float BlackWhite = 0.04f;      // the white of full dark
        internal const float SmokyBlackWhite = 0.02f; // Smoky a shade darker (was Half the way to pure black), a burning fire only
        internal const float SmokyHeavyGain = 1.25f;  // Smoky a shade darker (was 1: a firing's puff 0.8 counts 1.0)
        internal const float SmokyMaxDirt = 0.6f;     // Smoky a shade darker (was A little more opaque while dirty)
        internal const float SmokyGoodDark = 0.45f;   // Smoky a clear grey working fire (was 0.2), a burning fire only
        // A hard-working fire reads darker all the time, not only in a firing's puff (a Berkshire working hard shows a solid dark column): the good fire's
        // grey goes from GoodDark / SmokyGoodDark at a burn of CleanLb and under to HardGoodDark / SmokyHardGoodDark at FullLb and over, linear in the burn between (the same ramp as Force).
        // The pull, the strength and the wear multiply it as before; the dirt terms stack on top. The volume is not touched (the rate and size caps are the dirt's alone).
        internal const float HardGoodDark = 0.5f, SmokyHardGoodDark = 0.8f;
        internal const float BankedEffort = 0.1f, BankedRate = 0.5f, BankedDark = 0.1f;
        // Stoker-fed engines: the ICC's 1937 rule is taken to be a mechanical stoker on a coal-burning road engine with 160,000 lb or
        // more on its driving wheels (the mod's own figure, not checked against the order). Such an engine has no periodic firings: no black firing puff, no firebox door (a hand-fired engine's steps, above). Its smoke
        // follows the burn only (the forced-fire and low-pressure terms). The weight is the game's own AdhesiveWeight (an articulated's sets summed).
        internal const float StokerLb = 160000f;
        internal static bool IsStoker(float weightOnDriversLb) => weightOnDriversLb >= StokerLb;

        // Switchers stay hand-fired, whatever their weight: the Whyte notation at the start of the definition's description ("0-6-0 Steam Locomotive",
        // "0-8-0T ...") starts with 0 and ends with 0 (no leading truck, no trailing wheels). 1 a switcher, 0 not, -1 the description has no notation (a mod's free text, null): the weight rule alone then.
        internal static int Switcher(string description)
        {
            if (description == null) return -1;
            string t = description.Trim();
            int sp = t.IndexOf(' ');
            if (sp >= 0) t = t.Substring(0, sp);
            if (t.Length > 1 && (t[t.Length - 1] == 'T' || t[t.Length - 1] == 't')) t = t.Substring(0, t.Length - 1);
            string[] parts = t.Split('-');
            if (parts.Length < 3) return -1;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) return -1;
                for (int k = 0; k < parts[i].Length; k++) if (parts[i][k] < '0' || parts[i][k] > '9') return -1;
            }
            return parts[0] == "0" && parts[parts.Length - 1] == "0" ? 1 : 0;
        }

        // Whether an engine is stoker-fed: the player's firing word first (engines.json: 1 hand, 2 stoker), then a switcher is hand-fired, then the weight rule. `why` names which decided.
        internal static bool Fed(float weightOnDriversLb, string description, int firingWord, out string why)
        {
            if (firingWord == 1) { why = "setting"; return false; }
            if (firingWord == 2) { why = "setting"; return true; }
            if (Switcher(description) == 1) { why = "switcher"; return false; }
            why = "weight";
            return IsStoker(weightOnDriversLb);
        }

        internal static float Force(float burnLb) => SmokeModel.Clamp01((burnLb - CleanLb) / (FullLb - CleanLb));
        // the good fire's grey at a burn: the clean value at CleanLb and under, the hard value at FullLb and over
        internal static float GoodAt(bool smoky, float burnLb) { float a = smoky ? SmokyGoodDark : GoodDark, b = smoky ? SmokyHardGoodDark : HardGoodDark; return a + (b - a) * Force(burnLb); }
        internal static float Pull(float te) => SmokeModel.Clamp01(te / PullFull);
        internal static float LowP(float pf, float pull) => SmokeModel.Clamp01((LowPAt - pf) / LowPSpan) * pull;
        // a firing's puff gone as the coal catches: exact for any step
        internal static float Caught(float fresh, double seconds) => seconds <= 0.0 ? fresh : fresh * (float)Math.Exp(-seconds / CatchSeconds);
        // The coal burned (lb a sq ft) is owed until it makes a whole firing; the firings it made. owed is the remainder (0 to FiringLb).
        internal static int Firings(ref double owed, double added)
        {
            if (!(added > 0.0) || double.IsInfinity(added)) return 0;
            owed += added;
            int n = (int)(owed / FiringLb);
            owed -= n * (double)FiringLb;
            return n;
        }
        internal static float Fired(float fresh, int firings) { float f = fresh + firings * FreshPerFiring; return f > 1f ? 1f : f; }

        // The look for a fire mode, the setting's strength (SmokeLevel.Scale), the fire's burn (lb of coal a sq ft an hour), the pressure share
        // (0 to 1 of working), the game's own effort (0 to 1), the puff left (0 to 1) and the car's Condition (0 to 1): v the effort to read the curves at, dirt the raise (0 to MaxDirt),
        // white the colour's grey (0 black, 1 white), the rate and size factors.
        internal static void Look(int mode, float scale, float burnLb, float pf, float te, float fresh, float condition, out float v, out float dirt, out float white, out float rateMul, out float sizeMul)
        {
            te = SmokeModel.Clamp01(te);
            dirt = 0f; rateMul = 1f; sizeMul = 1f; v = te; white = 1f;
            if (mode == Out) return;
            float dark, bw = BlackWhite;
            if (mode == Banked)
            {
                v = te > BankedEffort ? te : BankedEffort;
                rateMul = 1f - scale * (1f - BankedRate);
                dark = scale * BankedDark;
            }
            else
            {
                float pull = Pull(te);
                float wear = SmokeModel.Wear(condition);
                bool smoky = SmokeLevel.IsSmoky(scale);
                if (smoky) bw = SmokyBlackWhite;
                float heavy = scale * wear * (smoky ? SmokyHeavyGain : 1f) * (ForceGain * Force(burnLb) + FreshGain * SmokeModel.Clamp01(fresh) + LowPGain * LowP(float.IsNaN(pf) ? 1f : SmokeModel.Clamp01(pf), pull));
                heavy = SmokeModel.Clamp01(heavy);
                dirt = (smoky ? SmokyMaxDirt : MaxDirt) * heavy;
                v = SmokeModel.Clamp01(te + dirt);
                rateMul = SmokeModel.RateMul(dirt); sizeMul = SmokeModel.SizeMul(dirt);
                dark = SmokeModel.Clamp01(scale * GoodAt(smoky, burnLb) * wear * pull + heavy);
            }
            white = 1f - dark * (1f - bw);
        }
    }

    // The plume's change of look, eased. The steam smoke's colour, size and rate are worked from the fire each frame (SteamSmokeModel.Look); a firing, a change of
    // mode or a hard pull used to change them at once, so dark smoke and white steam swapped sharply. This moves what is SHOWN toward that target with an exponential
    // approach, x += (target - x) x (1 - e^(-dt/tau)): the same curve whatever the frame rate (two half steps are one whole step), it never overshoots, and a step longer
    // than a few tau lands on the target. The targets are Look's, unchanged. tau is shorter going dark (a firing shows) than going clear, both a couple of seconds. Design values.
    internal static class PlumeEase
    {
        internal const float DarkenSeconds = 2f, ClearSeconds = 3f;
        internal const double SnapSeconds = 10.0;   // a gap this long (the engine was not drawn, or it is the first look): no easing, the target is shown
        internal static float Toward(float cur, float target, double dt, float tau)
        {
            if (!(dt > 0.0)) return cur;
            if (!(tau > 0f) || dt >= SnapSeconds) return target;
            return cur + (target - cur) * (1f - (float)Math.Exp(-dt / tau));
        }
        // going darker = a higher dirt share, rate or size, or a lower white
        internal static float Up(float cur, float target, double dt) => Toward(cur, target, dt, target > cur ? DarkenSeconds : ClearSeconds);
        internal static float Down(float cur, float target, double dt) => Toward(cur, target, dt, target < cur ? DarkenSeconds : ClearSeconds);
    }

    // The firebox glow: how bright and how lively the glow in the firebox is for the fire's state. The game's own FireboxEffectController shows its full look whenever the
    // engine has fuel (and black with none); this scales that look, so each factor is a multiple of the game's own value for the engine (1 is the game's look): `color` on the
    // material's colour, `light` on the light's intensity, `speed` on the material's flicker speed. A good fire (a burn up to CleanLb) is the game's look; a hard burn (up to
    // FullLb, the same Force as the smoke) is brighter and flickers faster; a firing is a short flare on top (the door is open); a banked fire is dim and slow; an out fire is dark
    // (the game's own no-fuel look: black, a tenth of the flicker). A design value for a look, not a measurement.
    internal static class FireGlowModel
    {
        internal const float HardColor = 0.25f, HardLight = 0.5f, HardSpeed = 1f;         // added at a full hard burn (Force 1)
        internal const float FlareColor = 0.25f, FlareLight = 0.75f, FlareSpeed = 0.5f;   // added at the instant of a firing, gone FlareSeconds later
        internal const float FlareSeconds = 6f;                                           // the firebox door's own open time (FireboxDoor.DoorOpenSeconds)
        internal const float BankedColor = 0.3f, BankedLight = 0.25f, BankedSpeed = 0.4f;
        internal const float OutSpeed = 0.1f;                                              // the game's own no-fuel flicker (FireboxEffectController.HasFuelDidChange: _speed x 0.1)

        // the flare left (0 to 1) `seconds` after a firing; none for a negative or NaN time
        internal static float Flare(double seconds) => double.IsNaN(seconds) || seconds < 0.0 ? 0f : SmokeModel.Clamp01(1f - (float)(seconds / FlareSeconds));

        // mode: SteamSmokeModel.Hot, Banked or Out; burnLb: lb of coal a sq ft of grate an hour; flare: 0 to 1 (Hot only)
        internal static void Look(int mode, float burnLb, float flare, out float color, out float light, out float speed)
        {
            if (mode == SteamSmokeModel.Out) { color = 0f; light = 0f; speed = OutSpeed; return; }
            if (mode == SteamSmokeModel.Banked) { color = BankedColor; light = BankedLight; speed = BankedSpeed; return; }
            float f = SteamSmokeModel.Force(burnLb), fl = SmokeModel.Clamp01(flare);
            color = 1f + HardColor * f + FlareColor * fl;
            light = 1f + HardLight * f + FlareLight * fl;
            speed = 1f + HardSpeed * f + FlareSpeed * fl;
        }

        // the state's name for the debug log (an edge line when it changes)
        internal static int Case(int mode, float burnLb, float flare) =>
            mode == SteamSmokeModel.Out ? 0 : mode == SteamSmokeModel.Banked ? 1 : flare > 0f ? 4 : SteamSmokeModel.Force(burnLb) > 0.05f ? 3 : 2;
        internal static readonly string[] CaseNames = { "out", "banked", "good", "hard", "flare" };
    }

    // Which kind of engine breathes how, by the engine's definition id. The game's definitions carry no base or parent id (a pack that
    // copies one gets its own id), so a definition not named here is Neutral, unless the player's smoke.json names it. Locomotive Gearing's
    // variants are the exception: their id says the base model (BaseOf).
    internal static partial class SmokeClass
    {
        // the game's own diesels (AssetPacks ld-f7, ld-gp9, ld-sd7, ld-sw1: every one an EMD 567 two-stroke with a Roots blower); see the roster notes
        private static readonly Dictionary<string, Aspiration> Known = new Dictionary<string, Aspiration>(StringComparer.Ordinal)
        {
            { "rr/ld-sw1", Aspiration.Roots }, { "rr/ld-f7a", Aspiration.Roots }, { "rr/ld-f7b", Aspiration.Roots },
            { "rr/ld-gp9", Aspiration.Roots }, { "rr/ld-sd7", Aspiration.Roots },
        };
        private static Dictionary<string, Aspiration> _over = new Dictionary<string, Aspiration>(StringComparer.Ordinal);

        // A Locomotive Gearing variant (its source, Logic.CloneId: "ashenmare/ld-<key>-g<axle><pinion>", e.g. ashenmare/ld-f7a-g6215) is its base model's engine with
        // another gear ratio: it is classed as the base ("rr/ld-<key>"). Anything not shaped like that has no base.
        private const string GearingPrefix = "ashenmare/ld-";
        internal static string BaseOf(string id)
        {
            if (id == null || !id.StartsWith(GearingPrefix, StringComparison.Ordinal)) return null;
            int g = id.LastIndexOf("-g", StringComparison.Ordinal);
            if (g <= GearingPrefix.Length || g + 2 >= id.Length) return null;
            for (int i = g + 2; i < id.Length; i++) if (id[i] < '0' || id[i] > '9') return null;
            return "rr/ld-" + id.Substring(GearingPrefix.Length, g - GearingPrefix.Length);
        }

        // smoke.json (the player's) first, by the id and then by its base model; then the roster, the same way
        internal static Aspiration Of(string id)
        {
            if (id == null) return Aspiration.Neutral;
            string bid = BaseOf(id);
            if (_over.TryGetValue(id, out Aspiration a)) return a;
            if (bid != null && _over.TryGetValue(bid, out a)) return a;
            if (Known.TryGetValue(id, out a)) return a;
            return bid != null && Known.TryGetValue(bid, out a) ? a : Aspiration.Neutral;
        }

        internal static bool Parse(string word, out Aspiration a)
        {
            a = Aspiration.Neutral;
            if (word == null) return false;
            if (string.Equals(word, "roots", StringComparison.OrdinalIgnoreCase)) { a = Aspiration.Roots; return true; }
            if (string.Equals(word, "turbo", StringComparison.OrdinalIgnoreCase)) { a = Aspiration.Turbo; return true; }
            if (string.Equals(word, "neutral", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static void Reset() { _over = new Dictionary<string, Aspiration>(StringComparer.Ordinal); }
    }
}
