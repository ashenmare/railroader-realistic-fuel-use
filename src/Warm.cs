using System;
using System.Runtime.CompilerServices;
using Game.State;
using Model;

namespace RealisticFuelUse
{
    // Steam from a hot engine. The player picks it on the Fire tab of the engine to be warmed or charged (the receiver). A hot steam engine coupled to it, with nothing between
    // but tenders (the donor), gives it steam by a hose: a cold or relighting boiler warms toward the donor's pressure, a fireless engine's store charges to it, and a lit receiver's
    // blower draws on it first (Share, src/Logic.cs). The donor pays every pound as steam drawn, so its water and its fire are debited by its own balance (Draws takes GivePend as
    // auxiliary steam). Host only: the receiver's switch is a request code (Control.Take), the figures a client reads are the saved "hs", "hd", "hg" and "hr" (State).
    // Car.CoupledTo(LogicalEnd) is the game's own neighbor walk and CarType.IsTender marks a tender (CarType.cs), the same two calls Steam.Walk makes; a steam
    // locomotive's Rec (Steam.Find) holds its host store (S), mode and boiler (B), its Known flag says the saved boiler was read.
    internal static class Warm
    {
        // request codes (the Fire tab's switch), outside Requests like House's wake codes: not part of the public request document
        internal const int OnCode = 20, OffCode = 21;
        internal static bool IsCode(int code) => code == OnCode || code == OffCode;
        internal const string WhyNoDonor = "no-donor", WhyOff = "share-off";
        private static readonly Car.LogicalEnd[] Ends = { Car.LogicalEnd.A, Car.LogicalEnd.B };

        // The steam engine directly coupled on one end: the first car past any tenders, when it is a steam locomotive that isn't this one.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static SteamLocomotive Neighbor(SteamLocomotive loco, Car.LogicalEnd end)
        {
            if ((object)loco.set == null) return null;   // CoupledTo asks the car's integration set
            Car cur = loco;
            for (int n = 0; n < 6; n++)
            {
                Car next = cur.CoupledTo(end);
                if ((object)next == null || ReferenceEquals(next, loco)) return null;
                if (next.CarType != null && next.CarType.IsTender) { cur = next; continue; }
                return next is SteamLocomotive sl && (object)sl.engine != null ? sl : null;
            }
            return null;
        }

        // The donor to use: of the two ends' neighbors, the one with the higher pressure whose engine is a boiler engine (a fireless one gives none), else null.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static SteamLocomotive FindDonor(SteamLocomotive loco, out Rec dr)
        {
            SteamLocomotive best = null; dr = null; double bestP = double.NegativeInfinity;
            foreach (Car.LogicalEnd end in Ends)
            {
                SteamLocomotive n = Neighbor(loco, end);
                if ((object)n == null) continue;
                Rec nr = Steam.Find(n);
                if (nr == null || !nr.Known || nr.Fireless) continue;
                double p = SteamTable.PsigAt(nr.S.T);
                if (p > bestP) { bestP = p; best = n; dr = nr; }
            }
            return best;
        }

        // The name the Fire tab shows for an engine: the game's own display name, else its id.
        internal static string NameOf(Car car) => !string.IsNullOrEmpty(car.DisplayName) ? car.DisplayName : (car.id ?? "");

        // Called when the engine's record is first read from the save: the switch as saved, and any left-over partner figures cleared (the host rewrites them while it runs).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Load(SteamLocomotive loco, Rec r)
        {
            r.ShareOn = State.ReadShareOn(loco.KeyValueObject);
            State.ReadShare(loco.KeyValueObject, out string from, out string to, out int rate);
            if (from.Length > 0 || to.Length > 0 || rate > 0) State.Write(loco.KeyValueObject, d => State.PutShare(d, r.ShareOn, "", "", 0));
        }

        // The Fire tab's switch (host): on only with a hot donor coupled that has steam to give; off any time.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Take(SteamLocomotive loco, int code)
        {
            Cfg c = Cfg.Now;
            if (!c.On) return Requests.WhyModOff;
            if (!c.Fire) return Requests.WhyFireOff;
            if (!Main.Settings.shareSteam) return WhyOff;
            Rec r = Steam.RecFor(loco);
            bool on = code == OnCode;
            if (on == r.ShareOn) return Requests.WhySame;
            if (on)
            {
                SteamLocomotive donor = FindDonor(loco, out Rec dr);
                if ((object)donor == null)   // Take: no hot engine coupled
                {
                    // No hot engine coupled, but standing at the steam charging point: the plant's steam is there for a boiler engine
                    if (!PlantSteam.Offered(loco, r) || Share.Why(FireMode.Hot, PlantSteam.Psig, r.S.T, r.B.Ts, SteamTable.TsatPsig(PlantSteam.Psig)) != Share.Go) return WhyNoDonor;
                    r.ShareOn = true;
                    State.Write(loco.KeyValueObject, d => State.PutShare(d, true, "", "", 0));
                    if (DebugLog.On) DebugLog.Event(Main.Id, "share", "what", "on", "recv", loco.id, "donor", PlantSteam.Name);
                    return Requests.WhyApplied;
                }
                int why = Share.Why(dr.S.Mode, SteamTable.PsigAt(dr.S.T), r.S.T, r.B.Ts, dr.S.T);
                if (why != Share.Go) return WhyNoDonor;
                r.ShareOn = true;
                State.Write(loco.KeyValueObject, d => State.PutShare(d, true, "", "", 0));
                if (DebugLog.On) DebugLog.Event(Main.Id, "share", "what", "on", "recv", loco.id, "donor", donor.id);
                return Requests.WhyApplied;
            }
            Stop(loco, r, 5);
            return Requests.WhyApplied;
        }

        // Host, once a second before the engine's balance step (Steam.Tick): moves the steam across for this second, as the receiver, and stops it when it must.
        // r.Draft is the blower's lb an hour for this second's balance (BalanceIn.DraftSteam); the donor is charged through GivePend.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Step(SteamLocomotive loco, Rec r, double now, double dt)
        {
            r.Draft = 0.0; r.TakeRate = 0.0; r.WarmBtuH = 0.0; r.WarmDPsi = 0.0;
            if (!r.ShareOn) return;
            if (!Main.Settings.shareSteam) { Stop(loco, r, 6); return; }
            SteamLocomotive donor = FindDonor(loco, out Rec dr);
            if ((object)donor == null) { if (PlantStep(loco, r, now, dt)) return; Stop(loco, r, 0); return; }   // uncoupled (or the donor is gone), or the steam plant's hose
            double donorPsig = SteamTable.PsigAt(dr.S.T), donorT = dr.S.T;
            int why = Share.Why(dr.S.Mode, donorPsig, r.S.T, r.B.Ts, donorT);
            if (why != Share.Go) { Stop(loco, r, why); return; }
            double seconds = Clock.FireStep(dt);
            // the donor's spare steam (what its fire makes beyond its own use), less what another receiver on its other end has already asked this second
            double pend = seconds > 0 ? dr.GivePend / seconds * 3600.0 : 0.0;
            double spare = Math.Max(0.0, Share.Spare(dr.B, dr.S, dr.Last, dr.Generated, dr.GiveUsed) - pend);
            int size = Share.SizeOf(Main.Settings.steamHoseSize);
            double taken, blower = 0.0;
            double e0 = r.B.Heat(r.S.T, r.S.Water), psi0 = SteamTable.PsigAt(r.S.T);
            if (r.Fireless) taken = Share.Charge(r.B, ref r.S, donorPsig, donorT, seconds, size, spare);
            else taken = Share.Warm(r.B, ref r.S, donorPsig, donorT, seconds, size, spare, out blower, out double _);
            r.Draft = blower;
            // the heat the hose put in this step, as a rate, and the pressure it raised (the rate shown on the Fire tab and the times projected from it count both)
            if (seconds > 0) { r.WarmBtuH = Math.Max(0.0, (r.B.Heat(r.S.T, r.S.Water) - e0) / seconds * 3600.0); r.WarmDPsi = SteamTable.PsigAt(r.S.T) - psi0; }
            dr.GivePend += taken;
            double rate = seconds > 0 ? taken / seconds * 3600.0 : 0.0;
            r.TakeRate = rate; dr.GiveRate = rate; r.ShareTotal += taken;
            int shown = Shown(rate);
            // written when the shown figure changed and not more than once in 5 s (the figure follows a working donor's spare), or on the first second
            if (r.SharePartner.Length == 0 || dr.GivePartner.Length == 0 || shown != Shown(r.PubShareRate) && now - r.PubShareAt >= PublishGap)
            {
                r.PubShareAt = now;
                Publish(loco, r, donor, dr, rate, shown, donorPsig);
            }
        }

        // the steam plant as the donor (PlantSteam): true when this second's hose ran (or stopped itself), false when there is no plant hose for this engine (the caller stops the switch)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool PlantStep(SteamLocomotive loco, Rec r, double now, double dt)
        {
            if (!PlantSteam.Offered(loco, r)) return false;
            double psig = PlantSteam.Psig, tsat = SteamTable.TsatPsig(psig);
            int why = Share.Why(FireMode.Hot, psig, r.S.T, r.B.Ts, tsat);
            if (why != Share.Go) { Stop(loco, r, why); return true; }
            double seconds = Clock.FireStep(dt);
            int hose = Share.SizeOf(Main.Settings.steamHoseSize);
            double e0 = r.B.Heat(r.S.T, r.S.Water), psi0 = SteamTable.PsigAt(r.S.T);
            double taken = Share.Warm(r.B, ref r.S, psig, tsat, seconds, hose, PlantSteam.Spare(seconds), out double blower, out double _);
            if (taken > 0) PlantSteam.TakeLb(taken);   // the plant's store pays, its fire refills it (its formula burns the coal)
            r.Draft = Math.Max(0.0, blower);
            if (seconds > 0) { double dE = r.B.Heat(r.S.T, r.S.Water) - e0; r.WarmBtuH = dE > 0.0 ? dE / seconds * 3600.0 : 0.0; r.WarmDPsi = SteamTable.PsigAt(r.S.T) - psi0; }
            double rate = seconds > 0 ? taken * 3600.0 / seconds : 0.0;
            r.TakeRate = rate; r.ShareTotal += taken;
            int shown = Shown(rate);
            if (r.SharePartner.Length == 0 || (shown != Shown(r.PubShareRate) && now - r.PubShareAt >= PublishGap))
            {
                r.PubShareAt = now;
                PublishPlant(loco, r, rate, shown, psig);
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PublishPlant(SteamLocomotive loco, Rec r, double rate, int shown, double psig)
        {
            bool first = r.SharePartner.Length == 0;
            r.SharePartner = PlantSteam.Name; r.PubShareRate = rate;
            State.Write(loco.KeyValueObject, d => State.PutShare(d, true, PlantSteam.Name, State.ReadTo(loco.KeyValueObject), shown));
            if (DebugLog.On && first) DebugLog.Event(Main.Id, "share", "what", "start", "recv", loco.id, "donor", PlantSteam.Name, "lbh", shown, "donorPsi", psig, "recvPsi", SteamTable.PsigAt(r.S.T));
        }

        // The rate as saved: 0 under 5 lb an hour, to 10 under 1,000, to 100 above (the Fire tab shows it to the same grain), so a working donor's changing spare doesn't write every second.
        internal const double PublishGap = 5.0;
        internal static int Shown(double rate) => rate < 5.0 ? 0 : rate < 1000.0 ? (int)(Math.Max(10.0, Math.Round(rate / 10.0) * 10.0)) : (int)(Math.Round(rate / 100.0) * 100.0);

        // Its own method: the closures below are allocated when it is entered, and Step runs every second. Written only when the partner or the rate (to 10 lb an hour) changed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Publish(SteamLocomotive loco, Rec r, SteamLocomotive donor, Rec dr, double rate, int shown, double donorPsig)
        {
            string from = NameOf(donor), to = NameOf(loco);
            r.ShareDonor = donor;
            bool first = r.SharePartner.Length == 0;
            r.SharePartner = from; dr.GivePartner = to; r.PubShareRate = rate;
            State.Write(loco.KeyValueObject, d => State.PutShare(d, true, from, State.ReadTo(loco.KeyValueObject), shown));
            State.Write(donor.KeyValueObject, d => State.PutShare(d, State.ReadShareOn(donor.KeyValueObject), State.ReadFrom(donor.KeyValueObject), to, shown));
            if (DebugLog.On && first) DebugLog.Event(Main.Id, "share", "what", "start", "recv", loco.id, "donor", donor.id, "fireless", r.Fireless, "lbh", shown, "donorPsi", donorPsig, "recvPsi", SteamTable.PsigAt(r.S.T));
        }

        // The switch off, the figures cleared on both engines, the reason logged (0 uncoupled, 1 donor not Hot, 2 donor under its floor, 3 receiver hot, 4 level with the donor, 5 the switch, 6 the setting).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Stop(SteamLocomotive loco, Rec r, int why)
        {
            bool was = r.ShareOn;
            r.ShareOn = false; r.Draft = 0.0; r.TakeRate = 0.0; r.WarmBtuH = 0.0; r.WarmDPsi = 0.0; r.SharePartner = ""; r.PubShareRate = 0.0;
            State.Write(loco.KeyValueObject, d => State.PutShare(d, false, "", State.ReadTo(loco.KeyValueObject), 0));
            if (DebugLog.On && was) DebugLog.Event(Main.Id, "share", "what", "stop", "recv", loco.id, "why", why, "lb", r.ShareTotal, "recvPsi", SteamTable.PsigAt(r.S.T));
            r.ShareTotal = 0.0;
            SteamLocomotive n = r.ShareDonor;   // the donor as last served (it may be uncoupled by now)
            r.ShareDonor = null;
            if ((object)n == null) return;
            Rec nr = Steam.Find(n);
            if (nr == null || nr.GivePartner != NameOf(loco)) return;
            nr.GivePartner = ""; nr.GiveRate = 0.0;
            State.Write(n.KeyValueObject, d => State.PutShare(d, State.ReadShareOn(n.KeyValueObject), State.ReadFrom(n.KeyValueObject), "", 0));
        }

        // The Fire tab's line for this engine: as receiver (warming, blower steam or charging) or as donor (feeding), with the lb an hour; "" when neither.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Row(SteamLocomotive loco, bool fireless, bool lit)
        {
            State.ReadShare(loco.KeyValueObject, out string from, out string to, out int rate);
            string lbh = " at " + Units.Weight(rate, NF.Rate, "/h");
            // a partner and nothing moving: the donor's fire has no steam beyond its own use (the rate is 0 only then: no flow stops the share)
            if (from.Length > 0) return (fireless ? "Charging from " : (lit ? "Blower steam from " : "Warming from ")) + from + (rate <= 0 ? (from == PlantSteam.Name ? ", waiting for plant steam" : ", waiting for spare steam") : lbh);
            if (to.Length > 0) return "Feeding " + to + (rate <= 0 ? ", no spare steam" : lbh);
            return "";
        }
    }
}
