using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Game;
using Game.AccessControl;
using Game.State;
using HarmonyLib;
using Model;
using Model.AI;
using Model.Database;
using Model.Definition.Components;
using Model.Definition.Data;
using Model.Ops;
using Model.Physics;
using UI.Builder;
using UI.CarInspector;

namespace RealisticFuelUse
{
    // The game members the mod relies on, resolved once at mod load. Null from Resolve means every one is there;
    // otherwise the missing ones, comma separated, and nothing is patched. Members the code calls directly are checked
    // here too, so a game update that drops one leaves a vanilla game and one log line instead of a mid-game error.
    internal static class Reflect
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static MethodInfo FuelIdM, ConsumeFuel, EngineTe, LocoMaxTe, CarAuth, DieselRate, DieselSetHasFuel, DieselPeriodic, InspectorTabs, CarDetailsM;
        internal static MethodInfo FuelCarM, HasFuelChangedM, MultiplierM, ResetIdleM, PlannerCommand, PlannerSay, PostNoticeM, ConsoleDispatch;
        internal static FieldInfo InspectorCarF, IdleResetF, PlannerLocoF, WheelStatesF;
        internal static MethodInfo MessageAuth, PlanCondition;
        internal static MethodInfo CutoffM, StartThrottleM, MuSourceM;
        internal static MethodInfo ThrottleSetM, ReverserSetM, PlanTableM, MuUpdateM, AdapterThrottleGetM;
        // The once-a-second reflection calls as delegates made at load (MethodInfo.Invoke builds an
        // argument array and boxes a float return each call); a delegate made over the virtual or internal method keeps its dispatch
        private static Func<SteamLocomotive, Car> _fuelCar;
        private static Func<SteamLocomotive, float> _multiplier;
        private static Func<BaseLocomotive, BaseLocomotive> _muSource;

        // False when the game's pack list isn't as C43 expects: engine data from packs is off, nothing else is.
        internal static bool PacksOk;
        // False when the game's active-map members aren't as C98 expects: a pack's weather file is off (the shipped table serves every map), nothing else is.
        internal static bool MapPacksOk;
        // The underblown whistle: its two targets, found apart from the rest (WhistleOk false: the game's own whistle, one log line)
        internal static MethodInfo HornSetM, HornGetM;
        internal static bool WhistleOk;
        // round 5, the whistle's pitch: the synth player's Doppler figure and the legacy player's Update, each found by itself (null:
        // that kind of whistle keeps its own pitch, one log line)
        internal static MethodInfo DopplerM, LegacyTuneM;

        internal static string Resolve() => Resolve(PacksTypesOk);

        // packTypes: the check on the pack types (PacksTypesOk; tools/gamecheck passes one that throws as a failed type load does).
        internal static string Resolve(Func<bool> packTypes)
        {
            PacksOk = false; MapPacksOk = false;
            WhistleOk = false; HornSetM = HornGetM = null;
            DopplerM = LegacyTuneM = null;
            var missing = new List<string>();
            FuelIdM = null;
            ConsumeFuel = EngineTe = LocoMaxTe = CarAuth = DieselRate = DieselSetHasFuel = DieselPeriodic = InspectorTabs = CarDetailsM = null;
            FuelCarM = HasFuelChangedM = MultiplierM = ResetIdleM = PlannerCommand = PlannerSay = PostNoticeM = ConsoleDispatch = null;
            InspectorCarF = IdleResetF = PlannerLocoF = WheelStatesF = null; _idleReset = null;
            MessageAuth = PlanCondition = null;
            CutoffM = StartThrottleM = MuSourceM = null;
            _fuelCar = null; _multiplier = null; _muSource = null;

            // SteamLocomotive.PeriodicUpdateConsumeFuel(float) is a protected virtual void,
            // called once a second on every machine from PeriodicUpdate, which BaseLocomotive calls as PeriodicUpdate(1f);
            // it charges coal and water on the host only and, on every machine, sets engine.HasWaterAndCoal from the
            // fuel car's coal and water, raising HasFuelDidChange and the air system's HasFuel on a change. It is the
            // one place both happen; ArticulatedSteamLocomotive does not override it (one call for every engine set, main rates
            // x FuelConsumptionMultiplier). Virtual and called virtually: never inlined.
            ConsumeFuel = typeof(SteamLocomotive).GetMethod("PeriodicUpdateConsumeFuel", Inst | BindingFlags.DeclaredOnly, null, new[] { typeof(float) }, null);
            if (ConsumeFuel == null || ConsumeFuel.ReturnType != typeof(void) || !ConsumeFuel.IsVirtual) missing.Add("SteamLocomotive.PeriodicUpdateConsumeFuel(float)");
            // SteamLocomotive.FuelCar() is internal virtual returning Car: the locomotive for a tank engine, the
            // tender at its R end, or null with no tender coupled; BaseLocomotive.InvokeHasFuelDidChange()
            // is protected; SteamLocomotive.FuelConsumptionMultiplier is a protected virtual float
            // property. Called through reflection, which keeps
            // virtual dispatch. Car.GetLoadInfo(string, out int) and SetLoadInfo(int, CarLoadInfo?) are public extensions
            // (the first slot whose RequiredLoadIdentifier matches, as LoadSlotIndex finds it);
            // CarLoadInfo(string, float, string); coal in lb, water in gal
            // ("rr/water"), diesel in gal (DieselLocomotiveDefinition.FuelLoadId "rr/diesel-fuel").
            // SteamLocomotiveDefinition.FuelLoadId is a public string property the class itself overrides; the oil postfix answers on its getter.
            PropertyInfo fid = typeof(SteamLocomotiveDefinition).GetProperty("FuelLoadId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
            FuelIdM = fid?.GetGetMethod();
            if (FuelIdM == null || fid.PropertyType != typeof(string) || !FuelIdM.IsVirtual) missing.Add("SteamLocomotiveDefinition.FuelLoadId");
            FuelCarM = typeof(SteamLocomotive).GetMethod("FuelCar", Inst, null, Type.EmptyTypes, null);
            if (FuelCarM == null || FuelCarM.ReturnType != typeof(Car)) missing.Add("SteamLocomotive.FuelCar()");
            HasFuelChangedM = typeof(BaseLocomotive).GetMethod("InvokeHasFuelDidChange", Inst, null, Type.EmptyTypes, null);
            if (HasFuelChangedM == null) missing.Add("BaseLocomotive.InvokeHasFuelDidChange()");
            PropertyInfo mult = typeof(SteamLocomotive).GetProperty("FuelConsumptionMultiplier", Inst);
            MultiplierM = mult?.GetGetMethod(true);
            if (MultiplierM == null || mult.PropertyType != typeof(float)) missing.Add("SteamLocomotive.FuelConsumptionMultiplier");

            // SteamEngine.CalculateTractiveEffort(float) is public, sets the public float field tractiveEffort and
            // returns it: regulator x TE(pressure, v) x ReverserPowerMultiplier x PistonSpeedEfficiency,
            // 0 when HasWaterAndCoal is false. It is the one physics path (SteamLocomotive.CalculateTractiveEffort;
            // SteamEngineSet.CalculateTractiveEffort for an articulated's other sets). The boiler pressure
            // it reads (SteamEngine.pressure, set to maximumBoilerPressure once) is ignored whenever the definition
            // publishes a starting tractive effort, 15 of the 55 steam definitions, so the mod scales the
            // result instead of the field. SteamLocomotive.MaxTractiveEffortAtVelocity(float) is the public override
            // (the main engine set only, as the game has it) the Auto Engineer reads in its speed model
            // and its starting throttle; its rollout pull table does not. Both are large
            // or virtual: not inlined.
            EngineTe = typeof(SteamEngine).GetMethod("CalculateTractiveEffort", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null);
            if (EngineTe == null || EngineTe.ReturnType != typeof(float)) missing.Add("SteamEngine.CalculateTractiveEffort(float)");
            LocoMaxTe = typeof(SteamLocomotive).GetMethod("MaxTractiveEffortAtVelocity", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(float) }, null);
            if (LocoMaxTe == null || LocoMaxTe.ReturnType != typeof(float)) missing.Add("SteamLocomotive.MaxTractiveEffortAtVelocity(float)");
            foreach (string f in new[] { "tractiveEffort", "reverser", "maximumBoilerPressure", "pistonDiameterInches", "pistonStrokeInches", "driverDiameterInches" })
            {
                FieldInfo fi = typeof(SteamEngine).GetField(f, BindingFlags.Instance | BindingFlags.Public);
                if (fi == null || fi.FieldType != typeof(float)) missing.Add("SteamEngine." + f);
            }
            PropertyInfo hwc = typeof(SteamEngine).GetProperty("HasWaterAndCoal", BindingFlags.Instance | BindingFlags.Public);
            if (hwc == null || hwc.PropertyType != typeof(bool) || hwc.GetSetMethod() == null) missing.Add("SteamEngine.HasWaterAndCoal");
            if (typeof(SteamEngine).GetProperty("WaterConsumptionRate", BindingFlags.Instance | BindingFlags.Public) == null
                || typeof(SteamEngine).GetProperty("CoalConsumptionRate", BindingFlags.Instance | BindingFlags.Public) == null)
                missing.Add("SteamEngine.WaterConsumptionRate, CoalConsumptionRate");
            if (typeof(ArticulatedSteamLocomotive).GetProperty("AdditionalEngineSets", BindingFlags.Instance | BindingFlags.Public) == null
                || typeof(SteamEngineSet).GetProperty("Engine", BindingFlags.Instance | BindingFlags.Public) == null)
                missing.Add("ArticulatedSteamLocomotive.AdditionalEngineSets");
            MethodInfo r2c = typeof(TrainMath).GetMethod("ReverserToCutoff", Stat, null, new[] { typeof(float) }, null);
            if (r2c == null || r2c.ReturnType != typeof(float)) missing.Add("TrainMath.ReverserToCutoff(float)");
            if (typeof(SteamLocomotiveDefinition).GetProperty("TotalHeatingSurface") == null) missing.Add("SteamLocomotiveDefinition.TotalHeatingSurface");

            // Car.AuthorizationRequirementForPropertyWrite(string) is the public instance method the
            // game asks, through the car's registration as its own access-control delegate, for every
            // property write: on the host before a client's PropertyChange is accepted (PropertyChangeAuthorizationRuleAttribute
            // -> StateManager.CheckAuthorizationForPropertyChange -> PropertyObjectManager; a refused one is
            // answered with the host's value) and locally by
            // StateManager.CheckAuthorizedToChangeProperty. It returns an AuthorizationRequirementInfo struct
            // (Requirement, Object; AuthorizationRequirementInfo.cs) and its levels are the AuthorizationRequirement numbers
            // (AuthorizationRequirement.cs: Crew 11 .. President 15; SenderSatisfiesAuthorizationRequirement).
            CarAuth = typeof(Car).GetMethod("AuthorizationRequirementForPropertyWrite", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null);
            if (CarAuth == null || CarAuth.ReturnType != typeof(AuthorizationRequirementInfo)) missing.Add("Car.AuthorizationRequirementForPropertyWrite(string)");
            foreach (var lv in new[] { ("MinimumLevelCrew", 11), ("MinimumLevelDispatcher", 12), ("MinimumLevelTrainmaster", 13), ("MinimumLevelOfficer", 14), ("MinimumLevelPresident", 15) })
                if (!Enum.IsDefined(typeof(AuthorizationRequirement), lv.Item1) || Convert.ToInt32(Enum.Parse(typeof(AuthorizationRequirement), lv.Item1)) != lv.Item2)
                    missing.Add("AuthorizationRequirement." + lv.Item1);
            if (typeof(StateManager).GetMethod("CheckAuthorizedToChangeProperty", Stat, null, new[] { typeof(string), typeof(string) }, null) == null)
                missing.Add("StateManager.CheckAuthorizedToChangeProperty(string, string)");
            if (typeof(Car).GetField("trainCrewId", BindingFlags.Instance | BindingFlags.Public) == null) missing.Add("Car.trainCrewId");

            // DieselPrimeMover.FuelConsumptionRate is the getter the host's fuel charge reads,
            // which is availableHp / 3600 x 0.4 / 7, and HasFuel's setter is how DieselLocomotive.PeriodicUpdate
            // sets it from the tank (it raises HasFuelDidChange and the air system's HasFuel on a change); both are
            // called through the IPrimeMover interface (the field primeMover is IPrimeMover), so never inlined.
            // HasFuel false stops tractive effort, the compressor
            // and the exhaust. AvailableHp is public.
            // DieselLocomotive.PeriodicUpdate(float) is the protected override, once a second on every machine.
            // DieselLocomotiveDefinition.MaxHorsepower is a public float property.
            PropertyInfo rate = typeof(DieselPrimeMover).GetProperty("FuelConsumptionRate", BindingFlags.Instance | BindingFlags.Public);
            DieselRate = rate?.GetGetMethod();
            if (DieselRate == null || rate.PropertyType != typeof(float)) missing.Add("DieselPrimeMover.FuelConsumptionRate");
            PropertyInfo hf = typeof(DieselPrimeMover).GetProperty("HasFuel", BindingFlags.Instance | BindingFlags.Public);
            DieselSetHasFuel = hf?.GetSetMethod();
            if (DieselSetHasFuel == null || hf.PropertyType != typeof(bool)) missing.Add("DieselPrimeMover.HasFuel");
            if (typeof(DieselPrimeMover).GetProperty("AvailableHp", BindingFlags.Instance | BindingFlags.Public) == null) missing.Add("DieselPrimeMover.AvailableHp");
            DieselPeriodic = typeof(DieselLocomotive).GetMethod("PeriodicUpdate", Inst | BindingFlags.DeclaredOnly, null, new[] { typeof(float) }, null);
            if (DieselPeriodic == null || DieselPeriodic.ReturnType != typeof(void)) missing.Add("DieselLocomotive.PeriodicUpdate(float)");
            if (typeof(DieselLocomotiveDefinition).GetProperty("MaxHorsepower") == null) missing.Add("DieselLocomotiveDefinition.MaxHorsepower");

            // BaseLocomotive.IsIdle (public bool) is set on the host once a second: true
            // when the locomotive is still (|velocity| < 0.01) and nothing has reset its idle timer for 600 s;
            // the timer is reset by any change of throttle, reverser, brakes, cut-out, bell or horn. The Auto
            // Engineer's orders are the public struct AutoEngineerPersistence(KeyValueObject).Orders,
            // under the key "aiOrders"; Orders.Enabled / MaxSpeedMph. With no fuel the planner stops and
            // zeroes the orders' speed, so a stopped engine is started before it looks.
            // BaseLocomotive.ResetIdleTimer() is protected (host only): a start by the mod counts as a touch. It
            // sets the private float _idleTimerLastReset, which the mod reads (never writes) to see a touch after
            // a stop during a skip.
            PropertyInfo idle = typeof(BaseLocomotive).GetProperty("IsIdle", BindingFlags.Instance | BindingFlags.Public);
            ResetIdleM = typeof(BaseLocomotive).GetMethod("ResetIdleTimer", Inst, null, Type.EmptyTypes, null);
            if (ResetIdleM == null) missing.Add("BaseLocomotive.ResetIdleTimer()");
            IdleResetF = typeof(BaseLocomotive).GetField("_idleTimerLastReset", Inst);
            if (IdleResetF == null || IdleResetF.FieldType != typeof(float)) missing.Add("BaseLocomotive._idleTimerLastReset");
            else { try { _idleReset = MakeIdleGetter(IdleResetF); } catch (Exception) { _idleReset = null; } }
            if (typeof(Car).GetProperty("IsInBardo", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(bool)) missing.Add("Car.IsInBardo");
            if (typeof(Orders).GetField("Waypoint")?.FieldType != typeof(OrderWaypoint?) || typeof(Orders).GetField("MaxSpeedMph")?.FieldType != typeof(int))
                missing.Add("Orders.Waypoint, MaxSpeedMph");
            // Orders.Forward (public readonly bool) and SteamEngine.reverser (public float), read by Steam.Direction
            if (typeof(Orders).GetField("Forward")?.FieldType != typeof(bool) || typeof(SteamEngine).GetField("reverser")?.FieldType != typeof(float))
                missing.Add("Orders.Forward, SteamEngine.reverser");
            // C17: the planner's command entry (Diesel.BeforeCommand)
            PlannerCommand = typeof(AutoEngineerPlanner).GetMethod("HandleCommand", BindingFlags.Instance | BindingFlags.Public, null,
                new[] { typeof(Game.Messages.AutoEngineerCommand), typeof(Game.IPlayer) }, null);
            if (PlannerCommand == null || PlannerCommand.ReturnType != typeof(void)) missing.Add("AutoEngineerPlanner.HandleCommand(AutoEngineerCommand, IPlayer)");
            // the planner's fuel check says "Check the tender, we're empty." through AutoEngineerPlanner.Say(string)
            // (public, not small enough to inline) and posts the stop note "No fuel"
            // through the static extension Game.Notices.NoticeExtensions.PostNotice(Car, string, string) (called from the tiny
            // AutoEngineer.PostStopNotice, which Mono could inline and is called from the planner, so the larger
            // PostNotice is the patched one), with the planner's stop note key. Both texts are matched whole.
            PlannerSay = typeof(AutoEngineerPlanner).GetMethod("Say", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(string) }, null);
            if (PlannerSay == null || PlannerSay.ReturnType != typeof(void)) missing.Add("AutoEngineerPlanner.Say(string)");
            PostNoticeM = typeof(Game.Notices.NoticeExtensions).GetMethod("PostNotice", Stat, null, new[] { typeof(Car), typeof(string), typeof(string) }, null);
            if (PostNoticeM == null || PostNoticeM.ReturnType != typeof(void)) missing.Add("NoticeExtensions.PostNotice(Car, string, string)");
            PlannerLocoF = typeof(AutoEngineerPlanner).GetField("_locomotive", Inst);
            if (PlannerLocoF == null || PlannerLocoF.FieldType != typeof(BaseLocomotive)) missing.Add("AutoEngineerPlanner._locomotive");
            if (idle == null || idle.PropertyType != typeof(bool)) missing.Add("BaseLocomotive.IsIdle");
            if (typeof(AutoEngineerPersistence).GetConstructor(new[] { typeof(KeyValue.Runtime.KeyValueObject) }) == null
                || typeof(AutoEngineerPersistence).GetProperty("Orders") == null)
                missing.Add("AutoEngineerPersistence(KeyValueObject).Orders");

            // the car window adds its tabs in one compiled closure, a lambda in CarInspector.BuildContent in 0.6.3
            // and in PopulatePanel ('<PopulatePanel>b__27_0') in 0.6.2. Mono never inlines it (it
            // is reached by ldftn). It is found by what it is, not by the enclosing method's name: an instance method declared
            // on CarInspector, compiler-made (name '<...>b__...'), with exactly one parameter, a UITabbedPanelBuilder; two
            // such closures stand the part down. (The game offers no public hook for adding a tab; TenderLove uses the
            // UIExtensionRegistry sections instead.) A postfix on it adds a tab before the TabView lays out
            // (UIPanelBuilder.AddTabbedPanels); UITabbedPanelBuilder is a readonly struct whose AddTab(string, string,
            // Action<UIPanelBuilder>) forwards to the TabView. The window's car is the private
            // field _car.
            foreach (MethodInfo m in typeof(CarInspector).GetMethods(Inst | BindingFlags.DeclaredOnly))
            {
                ParameterInfo[] ps = m.GetParameters();
                if (m.Name.StartsWith("<", StringComparison.Ordinal) && m.Name.IndexOf(">b__", StringComparison.Ordinal) > 0 && ps.Length == 1 && ps[0].ParameterType == typeof(UITabbedPanelBuilder))
                {
                    if (InspectorTabs != null) { InspectorTabs = null; missing.Add("CarInspector tab closure (two found)"); break; }
                    InspectorTabs = m;
                }
            }
            if (InspectorTabs == null && !missing.Contains("CarInspector tab closure (two found)")) missing.Add("CarInspector tab closure");
            InspectorCarF = typeof(CarInspector).GetField("_car", Inst);
            if (InspectorCarF == null || InspectorCarF.FieldType != typeof(Car)) missing.Add("CarInspector._car");
            if (typeof(UITabbedPanelBuilder).GetMethod("AddTab", new[] { typeof(string), typeof(string), typeof(Action<UIPanelBuilder>) }) == null)
                missing.Add("UITabbedPanelBuilder.AddTab");

            // TimeWeather.Now (public static GameDateTime: scaled Time.time, so it stops in a
            // pause, and a /wait or Sleep moves it in hourly steps) and GameDateTime.TotalSeconds
            // (double). TimeMultiplier is pinned to 1 at every restore, so a game
            // second is a real second while the clock runs.
            PropertyInfo now = typeof(TimeWeather).GetProperty("Now", Stat);
            if (now == null || now.PropertyType != typeof(GameDateTime) || typeof(GameDateTime).GetProperty("TotalSeconds")?.PropertyType != typeof(double))
                missing.Add("TimeWeather.Now.TotalSeconds");

            // LocomotiveAirSystem (Car.air, public field) has public fields compressorRunning (bool,
            // true only while it pumps: under 128 psi it starts if HasFuel, over 140 it stops) and compressorRate
            // (float 0.5 psi/s, never set elsewhere in the game) and the HasFuel property. The air graph takes the
            // fill rate from compressorRate each update, so a changed rate is data, not a patch on the
            // Burst-compiled kernel.
            FieldInfo cr = typeof(LocomotiveAirSystem).GetField("compressorRate", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo crun = typeof(LocomotiveAirSystem).GetField("compressorRunning", BindingFlags.Instance | BindingFlags.Public);
            if (cr == null || cr.FieldType != typeof(float) || crun == null || crun.FieldType != typeof(bool)) missing.Add("LocomotiveAirSystem.compressorRate, compressorRunning");
            // The pump's cut-out: the public float compressorLimitUpper (140) against MainReservoir (a readonly Reservoir
            // field) and its float field Pressure; it stops above the cut-out: how long a
            // running pump still has to go.
            if (typeof(LocomotiveAirSystem).GetField("compressorLimitUpper")?.FieldType != typeof(float)
                || typeof(LocomotiveAirSystem).GetField("MainReservoir")?.FieldType != typeof(Reservoir)
                || typeof(Reservoir).GetField("Pressure")?.FieldType != typeof(float))
                missing.Add("LocomotiveAirSystem.compressorLimitUpper, MainReservoir.Pressure");
            if (typeof(Network.Multiplayer).GetProperty("HostingState", Stat)?.PropertyType != typeof(Network.HostingState)) missing.Add("Multiplayer.HostingState");
            // the save hook (AirKeep): EventBus.Subscribe<T>(Action<T>) is a public static generic answering an IDisposable, and WorldWillSave is the game's message (Game.Events)
            bool saveSub = false;
            foreach (MethodInfo em in typeof(Game.Events.EventBus).GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (em.Name == "Subscribe" && em.IsGenericMethodDefinition && em.GetParameters().Length == 1 && em.ReturnType == typeof(IDisposable)) saveSub = true;
            if (!saveSub || typeof(Game.Events.WorldWillSave).Name != "WorldWillSave") missing.Add("EventBus.Subscribe, WorldWillSave");

            // ObjectDefinition.Components (OrdinalSortedDictionary<Component>) and
            // ComponentsOfType<T>(); DynamoComponent (DynamoComponent.cs) marks a turbo-generator. A component kind
            // the base game doesn't know (a pack's ArticulatedSteamEngineComponent with isSuperheated) is
            // only there if something registered its type; the mod looks for it by type name and reads its bool field as data
            // (FieldInfo.GetValue), never calling the pack's code. Car.DefinitionInfo.Metadata Name and Description
            // for the "superheat" word.
            if (typeof(Model.Definition.Data.ObjectDefinition).GetField("Components") == null) missing.Add("ObjectDefinition.Components");
            if (!typeof(Model.Definition.Component).IsAssignableFrom(typeof(DynamoComponent))) missing.Add("DynamoComponent");

            // C10 (World) and C06's StateManager.IsHost
            PropertyInfo host = typeof(StateManager).GetProperty("IsHost", Stat);
            if (host == null || host.PropertyType != typeof(bool)) missing.Add("StateManager.IsHost");
            if (typeof(StateManager).GetMethod("RegisterPropertyObject", Inst, null, new[] { typeof(string), typeof(KeyValue.Runtime.IKeyValueObject), typeof(AuthorizationRequirement), typeof(object) }, null) == null
                || typeof(StateManager).GetMethod("UnregisterPropertyObject", Inst, null, new[] { typeof(string) }, null) == null)
                missing.Add("StateManager.RegisterPropertyObject, UnregisterPropertyObject");

            Resolve014(missing);
            Resolve016(missing);
            Resolve020(missing);
            Resolve021(missing);
            Resolve030(missing);
            Resolve040(missing, packTypes);
            Resolve042(missing);
            Resolve055(missing);
            try { WhistleOk = ResolveGameWhistle(); } catch (Exception) { WhistleOk = false; HornSetM = HornGetM = null; }
            try { ResolveGameDoppler(); } catch (Exception) { DopplerM = null; }
            try { ResolveGameLegacy(); } catch (Exception) { LegacyTuneM = null; }
            return missing.Count == 0 ? null : string.Join(", ", missing.ToArray());
        }

        // The whistle's targets are never "missing": without them only the whistle stays the game's own. The type is named in its
        // own NoInlining method, called inside the try above.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ResolveGameWhistle() => ResolveWhistle(typeof(RollingStock.LocomotiveControlAdapter));

        // LocomotiveControlAdapter.Horn, a public float property declared on the abstract base, not virtual:
        // the setter hands the value to audio.AudioInputControl.Value, the one input of the
        // whistle the engine's WhistleController bound (the synth's player, SpectralMorphSynthPlayer.Value = its synth's input,
        // or the legacy WhistlePlayer's parameter), and the getter reads it back.
        // The setter's one caller is each locomotive's own observer of its horn property, on every machine;
        // the getter's is UpdateCabControls, which places the cab's cord by it.
        // Inlining: the bodies are 31 and 27 bytes of IL in 0.6.2 (ikdasm of the game's Railroader.dll), and Mono inlines only
        // bodies under 20 bytes ([R] mono/mini/method-to-ir.c, INLINE_LENGTH_LIMIT), so the patches are reached. A body that has
        // become smaller than that, an abstract one or one marked AggressiveInlining could be inlined past a patch: treated as
        // not found. `adapter` is a parameter so tools/gamecheck can ask it of a type that has no such property.
        internal const int InlineLimit = 20;
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ResolveWhistle(Type adapter)
        {
            HornSetM = HornGetM = null;
            PropertyInfo horn = adapter.GetProperty("Horn", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
            MethodInfo set = horn?.GetSetMethod(), get = horn?.GetGetMethod();
            if (horn == null || horn.PropertyType != typeof(float) || set == null || get == null || !Patchable(set) || !Patchable(get)) return false;
            HornSetM = set; HornGetM = get;
            return true;
        }

        internal static bool Patchable(MethodInfo m)
        {
            if (m.IsAbstract || (m.MethodImplementationFlags & MethodImplAttributes.AggressiveInlining) != 0) return false;
            MethodBody body = m.GetMethodBody();
            return body != null && body.GetILAsByteArray().Length >= InlineLimit;
        }

        // Round 5, the whistle's pitch: never "missing" either, and each of the two by itself, so a game version without one kind of
        // player (or without its source's type) still gets the other. Each type is named in its own NoInlining method, called inside
        // its own try above.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ResolveGameDoppler() => ResolveDoppler(typeof(Audio.SpectralMorph.SpectralMorphSynthPlayer));
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ResolveGameLegacy() => ResolveLegacy(typeof(Audio.WhistlePlayer));

        // the synth whistle's pitch is SpectralMorphSynth.dopplerRatio, a multiplier on every partial's frequency and
        // the noise bands, which the synth's player writes every Update from its private
        // `float ComputeDopplerRatio(Transform)` (the player's own smoothing state is
        // a separate field, so scaling the return value feeds nothing back). The legacy whistle's (a recorded clip: 12 of the
        // game's 24 whistles, the default of 14 of its 23 steam engines) is the pitch of its private IAudioSource `_audioSource`,
        // which WhistlePlayer's private Update writes anew every frame, so a factor applied after it
        // never compounds. Both bodies are far over Mono's inline limit (Patchable).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ResolveDoppler(Type synthPlayer)
        {
            DopplerM = null;   // found anew at every look
            MethodInfo d = synthPlayer.GetMethod("ComputeDopplerRatio", Inst | BindingFlags.DeclaredOnly, null, new[] { typeof(UnityEngine.Transform) }, null);
            if (d != null && d.ReturnType == typeof(float) && Patchable(d)) DopplerM = d;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ResolveLegacy(Type legacyPlayer)
        {
            LegacyTuneM = null;   // found anew at every look
            MethodInfo u = legacyPlayer.GetMethod("Update", Inst | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            FieldInfo source = legacyPlayer.GetField("_audioSource", Inst | BindingFlags.DeclaredOnly);
            if (u != null && u.ReturnType == typeof(void) && Patchable(u) && source != null && source.FieldType == typeof(Audio.IAudioSource)) LegacyTuneM = u;
        }

        // The members of the completeness check.
        private static void Resolve014(List<string> missing)
        {
            // the cylinder cock and horn controls are car properties under the game's own keys
            // (PropertyChange.KeyForControl; CylinderCock bool;
            // Horn float), written through Car.SendPropertyChange on every machine's copy.
            foreach (string n in new[] { "CylinderCock", "Horn", "Handbrake" })
                if (!Enum.IsDefined(typeof(Game.Messages.PropertyChange.Control), n)) missing.Add("PropertyChange.Control." + n);
            if (typeof(Game.Messages.PropertyChange).GetMethod("KeyForControl", Stat, null, new[] { typeof(Game.Messages.PropertyChange.Control) }, null)?.ReturnType != typeof(string))
                missing.Add("PropertyChange.KeyForControl");
            // BaseLocomotive.DriverWheelStates, a protected DriverWheelState[], one per engine
            // set, WheelVelocity in m/s and written each step; the engine's pull is computed at that speed.
            // Read by FieldInfo once a second per steam engine. Also the game's IsSlipping (a bool
            // property: WheelState == Slip), which Hook Up reads so it holds its drop-down while the drivers slip.
            WheelStatesF = typeof(BaseLocomotive).GetField("DriverWheelStates", Inst);
            if (WheelStatesF == null || WheelStatesF.FieldType != typeof(DriverWheelState[]) || typeof(DriverWheelState).GetField("WheelVelocity")?.FieldType != typeof(float)
                || typeof(DriverWheelState).GetProperty("IsSlipping")?.PropertyType != typeof(bool))
                missing.Add("BaseLocomotive.DriverWheelStates");
            // C23: the air walk and volumes (Car.AirConnectedTo; EndGear.AnglecockSetting;
            // Reservoir.Volume; CarAirSystem.BrakeLine; LocomotiveAirSystem.IsCutOut;
            // IntegrationSet.MarkAirActive; Car.set)
            if (typeof(Car).GetMethod("AirConnectedTo", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(Car.LogicalEnd) }, null)?.ReturnType != typeof(Car)
                || typeof(Car.EndGear).GetField("AnglecockSetting")?.FieldType != typeof(float)
                || typeof(Reservoir).GetField("Volume")?.FieldType != typeof(float)
                || typeof(CarAirSystem).GetField("BrakeLine")?.FieldType != typeof(Reservoir)
                || typeof(LocomotiveAirSystem).GetField("IsCutOut")?.FieldType != typeof(bool)
                || typeof(Model.Physics.IntegrationSet).GetMethod("MarkAirActive", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null) == null
                || typeof(Car).GetProperty("set")?.PropertyType != typeof(Model.Physics.IntegrationSet))
                missing.Add("the air walk (Car.AirConnectedTo, EndGear.AnglecockSetting, Reservoir.Volume, IsCutOut, MarkAirActive)");
            // the handbrake hold. PropertyChangeAuthorizationRuleAttribute.CheckAuthorization(PlayerId, AccessLevel,
            // IGameMessage) sees every property change with its value: locally before ApplyLocal handles or sends it
            // and through HostManager.CheckAuthorizedToSendMessage, and on the host for a client's
            // message, through RoutingForMessage; a refused one is answered with the host's value.
            // Called through the IMessageAuthorizationRuleAttribute interface: not inlined.
            MessageAuth = typeof(Game.AccessControl.PropertyChangeAuthorizationRuleAttribute).GetMethod("CheckAuthorization", BindingFlags.Instance | BindingFlags.Public, null,
                new[] { typeof(Game.PlayerId), typeof(Game.AccessControl.AccessLevel), typeof(Game.Messages.IGameMessage) }, null);
            if (MessageAuth == null || MessageAuth.ReturnType != typeof(bool)) missing.Add("PropertyChangeAuthorizationRuleAttribute.CheckAuthorization");
            if (typeof(CarAirSystem).GetField("handbrakeApplied")?.FieldType != typeof(bool)
                || typeof(LocomotiveAirSystem).GetField("brakeFeedValvePressure")?.FieldType != typeof(float)
                || typeof(UI.Common.Toast).GetMethod("Present", Stat, null, new[] { typeof(string), typeof(UI.Common.ToastPosition) }, null) == null
                || typeof(PlayersManager).GetProperty("PlayerId", Stat)?.PropertyType != typeof(Game.PlayerId)
                || typeof(TrainController).GetMethod("TryGetCarForId", BindingFlags.Instance | BindingFlags.Public) == null
                || typeof(Game.Messages.PropertyValueConverter).GetMethod("SnapshotToRuntime", Stat, null, new[] { typeof(Game.Messages.IPropertyValue) }, null) == null)
                missing.Add("the handbrake hold (handbrakeApplied, brakeFeedValvePressure, Toast.Present, PlayersManager.PlayerId, TryGetCarForId, SnapshotToRuntime)");
            // DieselPrimeMover.Simulation, Reverser and Notch; DieselSimulation.State
            // (ref readonly), LocomotiveState.PrimeMover, PrimeMoverState.MechanicalLoadHp,
            // set only in gear.
            if (typeof(DieselPrimeMover).GetProperty("Simulation")?.PropertyType != typeof(Model.DieselSim.DieselSimulation)
                || typeof(DieselPrimeMover).GetProperty("Reverser")?.PropertyType != typeof(int) || typeof(DieselPrimeMover).GetProperty("Notch")?.PropertyType != typeof(int)
                || typeof(Model.DieselSim.LocomotiveState).GetField("PrimeMover")?.FieldType != typeof(Model.DieselSim.PrimeMoverState)
                || typeof(Model.DieselSim.PrimeMoverState).GetField("MechanicalLoadHp")?.FieldType != typeof(float))
                missing.Add("DieselSimulation.State.PrimeMover.MechanicalLoadHp");
            // a button's tooltip may be a function, asked each time it shows (IConfigurableElement.Tooltip(Func<TooltipInfo>),
            // through RectTransformLayoutExtensions to UITooltipProvider.DynamicTooltipInfo);
            // TooltipInfo(string, string). The dynamo plays while !IsIdle && HasFuel, HasFuel being the
            // engine's HasWaterAndCoal.
            if (typeof(IConfigurableElement).GetMethod("Tooltip", new[] { typeof(Func<TooltipInfo>) }) == null
                || typeof(TooltipInfo).GetConstructor(new[] { typeof(string), typeof(string) }) == null)
                missing.Add("IConfigurableElement.Tooltip(Func<TooltipInfo>)");
        }

        // The member the Auto Engineer's pull table needs.
        private static void Resolve016(List<string> missing)
        {
            // the Auto Engineer's rollout builds its own pull table in managed code each rollout tick
            // (RolloutController.BeginTick -> RolloutPlantBuilder.Build -> BuildTraction):
            // AccumulateSteamEffort works each steam engine's pull from the game's
            // own formula at SteamEngine.pressure (the design figure) and never calls CalculateTractiveEffort or
            // MaxTractiveEffortAtVelocity, so the mod's two pull postfixes don't reach it; only HasFuel stops it. It
            // multiplies every row by the private static TractiveEffortConditionMultiplier(BaseLocomotive),
            // called once per traction engine per build (diesels too). 58 IL bytes with a call to Serilog (the IL dump),
            // over Mono's default inline size. The Burst job that runs the table (RolloutSegmentJob) only reads it.
            PlanCondition = typeof(Model.AI.SpeedControl.Rollout.RolloutPlantBuilder).GetMethod("TractiveEffortConditionMultiplier", Stat, null, new[] { typeof(BaseLocomotive) }, null);
            if (PlanCondition == null || PlanCondition.ReturnType != typeof(float)) missing.Add("RolloutPlantBuilder.TractiveEffortConditionMultiplier(BaseLocomotive)");
        }

        // The members for the console's dispatcher, where /rfu is answered (a prefix that answers only /rfu).
        private static void Resolve021(List<string> missing)
        {
            // UI.Console.ConsoleCommandHandler._HandleSlashCommand(CommandProcessor, string[]), internal static string:
            // the one place every slash line passes, as Feed Browser's /feeds uses it
            ConsoleDispatch = typeof(UI.Console.ConsoleCommandHandler).GetMethod("_HandleSlashCommand", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null,
                                                                                new[] { typeof(UI.Console.CommandProcessor), typeof(string[]) }, null);
            if (ConsoleDispatch == null || ConsoleDispatch.ReturnType != typeof(string)) missing.Add("ConsoleCommandHandler._HandleSlashCommand");
            if (typeof(FeatureEnables).GetProperty("CanSetProperties", Stat)?.PropertyType != typeof(bool)) missing.Add("FeatureEnables.CanSetProperties");
            if (typeof(TrainController).GetProperty("SelectedCar", Inst)?.PropertyType != typeof(Car)
                || typeof(TrainController).GetProperty("Shared", Stat)?.PropertyType != typeof(TrainController)) missing.Add("TrainController.Shared.SelectedCar");
        }

        // The members for (cylinders and the weight on the drivers): all read or written directly by Steam.cs, so a game that moved one leaves the mod patching nothing.
        private static void Resolve055(List<string> missing)
        {
            FieldInfo cyl = typeof(SteamEngine).GetField("numberOfCylinders", BindingFlags.Instance | BindingFlags.Public), wod = typeof(SteamEngine).GetField("weightOnDrivers", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo upd = typeof(SteamEngine).GetMethod("UpdateMaximumTractiveEffort", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (cyl == null || cyl.FieldType != typeof(int) || wod == null || wod.FieldType != typeof(float) || upd == null || upd.ReturnType != typeof(void)) missing.Add("SteamEngine.numberOfCylinders, weightOnDrivers, UpdateMaximumTractiveEffort()");
            if (typeof(DriverWheelState).GetField("AdhesiveWeight", BindingFlags.Instance | BindingFlags.Public)?.FieldType != typeof(float)) missing.Add("DriverWheelState.AdhesiveWeight");
            if (typeof(SteamLocomotiveDefinition).GetProperty("WeightOnDrivers", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(float)
                || typeof(SteamLocomotiveDefinition).GetProperty("MainDriverIndex", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(int)
                || typeof(SteamEngineSet).GetProperty("WeightOnDrivers", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(float)
                || typeof(WheelsetDefinition).GetProperty("NumberOfAxles", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(int)) missing.Add("the definitions' WeightOnDrivers, MainDriverIndex and NumberOfAxles");
            Type load = typeof(Model.Ops.Definition.Load);
            if (typeof(Model.Ops.Definition.CarLoadLibrary).GetMethod("GetLoad", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(string) }, null)?.ReturnType != load
                || load.GetMethod("Pounds", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null)?.ReturnType != typeof(float)
                || typeof(Model.Ops.LoadSlotExtensions).GetMethod("CalculateMaximumCapacity", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(LoadSlot), typeof(string), typeof(Car) }, null)?.ReturnType != typeof(float)) missing.Add("CarLoadLibrary.GetLoad, Load.Pounds, LoadSlot.CalculateMaximumCapacity");
        }

        // The members for (the purchase window's rows and the feed's designs).
        private static void Resolve042(List<string> missing)
        {
            // EquipmentWindow.BuildCarDetails(UIPanelBuilder, CarDefinition), private, void: the purchase
            // window's own rows after its stats (Curve Radius, Capacity, Hint); called once for the locomotive (BuildDetails) and
            // once for a tender inside the Tender section. A loop over the load slots and many calls: far over Mono's inline
            // size. The definition is all it has (the identifier is BuildDetails'). UIPanelBuilder.AddField(string, string) returns an
            // IConfigurableElement, whose Tooltip(string, string) is the game's own tooltip (IConfigurableElement.cs).
            CarDetailsM = typeof(UI.Equipment.EquipmentWindow).GetMethod("BuildCarDetails", Inst | BindingFlags.DeclaredOnly, null, new[] { typeof(UIPanelBuilder), typeof(Model.Definition.Data.CarDefinition) }, null);
            if (CarDetailsM == null || CarDetailsM.ReturnType != typeof(void) || CarDetailsM.IsStatic) missing.Add("EquipmentWindow.BuildCarDetails(UIPanelBuilder, CarDefinition)");
            if (typeof(UIPanelBuilder).GetMethod("AddField", new[] { typeof(string), typeof(string) })?.ReturnType != typeof(IConfigurableElement)
                || typeof(IConfigurableElement).GetMethod("Tooltip", new[] { typeof(string), typeof(string) }) == null)
                missing.Add("UIPanelBuilder.AddField(string, string), IConfigurableElement.Tooltip(string, string)");
            // The definition members a design is worked from (src/Designs.cs), and the content library's list
            if (typeof(SteamLocomotiveDefinition).GetProperty("MainDriverIndex")?.PropertyType != typeof(int)
                || typeof(SteamLocomotiveDefinition).GetProperty("Wheelsets")?.PropertyType != typeof(List<WheelsetDefinition>)
                || typeof(WheelsetDefinition).GetProperty("Diameter")?.PropertyType != typeof(float)
                || typeof(SteamLocomotiveDefinition).GetProperty("PistonDiameterInches")?.PropertyType != typeof(float)
                || typeof(SteamLocomotiveDefinition).GetProperty("PistonStrokeInches")?.PropertyType != typeof(float)
                || typeof(SteamLocomotiveDefinition).GetProperty("MaximumBoilerPressure")?.PropertyType != typeof(float)
                || typeof(SteamLocomotiveDefinition).GetProperty("TotalHeatingSurface")?.PropertyType != typeof(float)
                || typeof(ArticulatedSteamLocomotiveDefinition).GetProperty("EngineSets")?.PropertyType != typeof(List<SteamEngineSetDefinition>)
                || typeof(SteamEngineSetDefinition).GetProperty("DriverWheelsetIndex")?.PropertyType != typeof(int)
                || typeof(SteamEngineSetDefinition).GetProperty("Wheelsets")?.PropertyType != typeof(List<WheelsetDefinition>)
                || typeof(DieselLocomotiveDefinition).GetProperty("WheelDiameterIn")?.PropertyType != typeof(float))
                missing.Add("the locomotive definitions' pistons, pressure, drivers and WheelDiameterIn");
            // A compound's own word (src/Steam.cs IsCompound) and the prime mover's Running flag (src/Diesel.cs ExternalStop), and the pack list (src/Packs.cs Has)
            if (typeof(ArticulatedSteamLocomotiveDefinition).GetProperty("ArticulationType")?.PropertyType != typeof(ArticulationType)
                || !Enum.IsDefined(typeof(ArticulationType), "Compound")
                || typeof(DieselPrimeMover).GetProperty("Running", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(bool))
                missing.Add("ArticulatedSteamLocomotiveDefinition.ArticulationType (Compound), DieselPrimeMover.Running");   // the pack list is C43's own check
            if (typeof(TrainController).GetProperty("ContentLibrary", Inst)?.PropertyType != typeof(IContentLibrary)
                || typeof(IContentLibrary).GetProperty("AllCarDefinitionInfos")?.PropertyType != typeof(IReadOnlyList<Model.Definition.TypedContainerItem<Model.Definition.Data.CarDefinition>>))
                missing.Add("TrainController.ContentLibrary.AllCarDefinitionInfos");
        }

        // The members for (Hook Up, the slack-aware start's partners) and the delegates for the per-second calls.
        // The members for (the 1916 rule).
        private static void Resolve040(List<string> missing, Func<bool> packTypes)
        {
            // RolloutPlantBuilder.AccumulateSteamEffort(SteamLocomotive, int), private, builds one steam engine's
            // rows of the planner's pull table: per half mph the engine's own
            // CutoffSettingForVelocity rounded to 0.05, TrainMath.TractiveEffort at SteamEngine.pressure x
            // ReverserPowerMultiplier x PistonSpeedEfficiency. The planner's pull is its notch x this table
            // (RolloutSegmentJob.TractiveEffortN: ThrottleFraction() x SampleSpeedCurve(FullRegulatorEffortLbs), steam's
            // NotchCount 0 so the fraction is the notch itself). A loop, a log call and a dozen calls: far over Mono's
            // inline size. Main thread (RolloutController.BeginTick -> Build).
            PlanTableM = typeof(Model.AI.SpeedControl.Rollout.RolloutPlantBuilder).GetMethod("AccumulateSteamEffort", Inst, null, new[] { typeof(SteamLocomotive), typeof(int) }, null);
            if (PlanTableM == null || PlanTableM.ReturnType != typeof(void)) missing.Add("RolloutPlantBuilder.AccumulateSteamEffort(SteamLocomotive, int)");
            // the Auto Engineer's notch is the car property under PropertyChange.KeyForControl(Control.Throttle): its
            // LocomotiveControlHelper.Throttle setter writes it by Car.SendPropertyChange and
            // its getter reads it back for the planner's next step (one eighth up or
            // down from it), the expected acceleration and the stall test. The property's observer sets
            // the engine through the abstract LocomotiveControlAdapter.AbstractThrottle, for steam
            // SteamLocomotiveControl's override (engine.regulator = value), a virtual call
            // through the abstract type: never inlined. The reverser the same.
            // SteamEngine.regulator and reverser are public fields; nothing else writes them
            // but an articulated's copy to its extra sets.
            Type ctl = typeof(RollingStock.Steam.SteamLocomotiveControl);
            ThrottleSetM = ctl.GetProperty("AbstractThrottle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetSetMethod();
            ReverserSetM = ctl.GetProperty("AbstractReverser", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetSetMethod();
            if (ThrottleSetM == null || !ThrottleSetM.IsVirtual || ReverserSetM == null || !ReverserSetM.IsVirtual) missing.Add("SteamLocomotiveControl.AbstractThrottle and AbstractReverser setters");
            if (ctl.GetField("locomotive", BindingFlags.Instance | BindingFlags.Public)?.FieldType != typeof(SteamLocomotive)) missing.Add("SteamLocomotiveControl.locomotive");
            if (!Enum.IsDefined(typeof(Game.Messages.PropertyChange.Control), "Throttle")) missing.Add("PropertyChange.Control.Throttle");
            // BaseLocomotive.ControlHelper (public) and LocomotiveControlHelper.Reverser's
            // setter (the reverser property through Car.SendPropertyChange, clamped to -1..1),
            // the same door the Auto Engineer's own reverser goes through.
            if (typeof(BaseLocomotive).GetProperty("ControlHelper", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(LocomotiveControlHelper)
                || typeof(LocomotiveControlHelper).GetProperty("Reverser")?.GetSetMethod() == null)
                missing.Add("BaseLocomotive.ControlHelper, LocomotiveControlHelper.Reverser");
            // SteamEngine.MaximumSpeedMph (public field), the speed the game fades a long
            // cutoff's pull by, in the pull itself and in the planner's table.
            if (typeof(SteamEngine).GetField("MaximumSpeedMph", BindingFlags.Instance | BindingFlags.Public)?.FieldType != typeof(float)) missing.Add("SteamEngine.MaximumSpeedMph");
            // the game's own list of enabled packs, AssetPackManager.Shared and OrderedPacks, and each PackEntry's Info.Identifier and
            // Store.BasePath (see Packs.Folders); missing: only the pack-data feature stands down (PacksOk false, one log line in
            // EngineData.Load); the mod patches everything else.
            PacksOk = ResolvePacks(packTypes);
            // the active map and where it comes from (see Packs.MapPackFolders): ActiveMapDefinition.Identifier and MapLayerIdentifiers, and AssetPackManager.TryGetStoreForDefinition(string, out store);
            // missing: only a pack's weather file stands down (MapPacksOk false), the shipped table serves every map.
            MapPacksOk = ResolvePacks(MapPacksTypesOk);
            // BaseLocomotive.PeriodicUpdateForMu() (private, non-virtual) copies the source locomotive's
            // locomotiveControl.AbstractThrottle to a follower's throttle property with one callvirt of
            // LocomotiveControlAdapter.AbstractThrottle's getter (an abstract float property); for steam
            // that getter is the engine's regulator FIELD, which the 1916 rule trims. The mod puts its
            // own call in place of that one callvirt (MuThrottle): the source's notch, for an engine it has trimmed. 184 bytes of IL,
            // over Mono's inline size.
            MuUpdateM = typeof(BaseLocomotive).GetMethod("PeriodicUpdateForMu", Inst, null, Type.EmptyTypes, null);
            if (MuUpdateM == null || MuUpdateM.ReturnType != typeof(void) || MuUpdateM.IsVirtual) missing.Add("BaseLocomotive.PeriodicUpdateForMu()");
            AdapterThrottleGetM = typeof(RollingStock.LocomotiveControlAdapter).GetProperty("AbstractThrottle", BindingFlags.Instance | BindingFlags.Public)?.GetGetMethod();
            if (AdapterThrottleGetM == null || AdapterThrottleGetM.ReturnType != typeof(float) || !AdapterThrottleGetM.IsVirtual) missing.Add("LocomotiveControlAdapter.AbstractThrottle getter");
        }

        // C43: true when the game's pack list is as Packs.Folders reads it. Resolve names none of the pack types: the typeofs are in
        // PacksTypesOk, a NoInlining method this one calls inside its try, so a renamed or moved type (the JIT throws when PacksTypesOk
        // is compiled, at the call) lands in the catch and turns off the pack data alone.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ResolvePacks(Func<bool> packTypes)
        {
            try { return packTypes(); }
            catch (Exception) { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool PacksTypesOk() =>
            PacksMembersOk(typeof(AssetPackManager), typeof(AssetPackManager.PackEntry), typeof(IReadOnlyList<AssetPackManager.PackEntry>));

        // C98: the active-map members, in a NoInlining method of their own like PacksTypesOk (a renamed or moved one throws when this is compiled, inside ResolvePacks' try)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool MapPacksTypesOk() =>
            MapPacksMembersOk(typeof(Game.ActiveMapDefinition), typeof(AssetPackManager));

        // The same check on any active-map type and manager type (tools/gamecheck calls it on stand-ins with a member missing).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool MapPacksMembersOk(Type active, Type apm)
        {
            MethodInfo get = apm.GetMethod("TryGetStoreForDefinition", BindingFlags.Instance | BindingFlags.Public);
            ParameterInfo[] ps = get?.GetParameters();
            return active.GetProperty("Identifier", BindingFlags.Static | BindingFlags.Public)?.PropertyType == typeof(string)
                && active.GetProperty("MapLayerIdentifiers", BindingFlags.Static | BindingFlags.Public)?.PropertyType == typeof(IReadOnlyList<string>)
                && get != null && get.ReturnType == typeof(bool) && ps.Length == 2 && ps[0].ParameterType == typeof(string) && ps[1].IsOut
                && ps[1].ParameterType.GetElementType() == typeof(AssetPack.Runtime.AssetPackRuntimeStore);
        }

        // The same check on any manager type and entry type (tools/gamecheck calls it on stand-ins with a member missing).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool PacksMembersOk(Type apm, Type entry, Type list) =>
            apm.GetProperty("Shared", BindingFlags.Static | BindingFlags.Public)?.PropertyType == apm
            && apm.GetProperty("OrderedPacks", BindingFlags.Instance | BindingFlags.Public)?.PropertyType == list
            && entry.GetProperty("Info")?.PropertyType == typeof(AssetPack.Common.AssetPackInfo)
            && entry.GetProperty("Store")?.PropertyType.GetProperty("BasePath")?.PropertyType == typeof(string);

        private static void Resolve030(List<string> missing)
        {
            // SteamLocomotive.CutoffSettingForVelocity(float) is the public override every reverser-by-speed caller asks
            // (BalancedCutoff as a reverser): the Auto Engineer through its private wrapper, rounded to
            // 0.05, called every speed-control update and while starting, the rollout's
            // pull table for every engine of the group, a multiple-unit follower each second
            // (rounded up to 0.05) and the simplified controls. Virtual,
            // called virtually: never inlined. ArticulatedSteamLocomotive doesn't override it.
            CutoffM = typeof(SteamLocomotive).GetMethod("CutoffSettingForVelocity", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(float) }, null);
            if (CutoffM == null || CutoffM.ReturnType != typeof(float) || !CutoffM.IsVirtual) missing.Add("SteamLocomotive.CutoffSettingForVelocity(float)");
            // AutoEngineer.CalculateThrottleForTargetVelocityStarting(float targetVelocity, float brakingForceN, float
            // aggressiveness), private, the throttle the Auto Engineer sets each step of a start until 1 mph
            // as InverseLerp(0, the group's pull, gravity + Davis + pull x aggressiveness x InverseLerp(-1, 3, mph short)),
            // rounded up to the eighth; called with aggressiveness 0.5. It is a LINQ sum and many calls, far over Mono's inline size.
            // AutoEngineer.Locomotive is public.
            StartThrottleM = typeof(AutoEngineer).GetMethod("CalculateThrottleForTargetVelocityStarting", Inst, null, new[] { typeof(float), typeof(float), typeof(float) }, null);
            if (StartThrottleM == null || StartThrottleM.ReturnType != typeof(float)) missing.Add("AutoEngineer.CalculateThrottleForTargetVelocityStarting");
            if (typeof(AutoEngineer).GetProperty("Locomotive", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(BaseLocomotive)) missing.Add("AutoEngineer.Locomotive");
            // the multiple-unit switch is the car property under PropertyChange.KeyForControl(Control.Mu) (IsMuEnabled),
            // and BaseLocomotive.FindMuSourceLocomotive() internal, non-virtual; BaseLocomotive.RatedTractiveEffort
            // public abstract (steam engine.MaximumTractiveEffort; diesel the prime mover's);
            // Car.CarType.IsTender (null-safe); TrainPlantModel.DavisResistanceLbs's 1.3 a ton and 29 a car.
            if (!Enum.IsDefined(typeof(Game.Messages.PropertyChange.Control), "Mu")) missing.Add("PropertyChange.Control.Mu");
            MuSourceM = typeof(BaseLocomotive).GetMethod("FindMuSourceLocomotive", Inst, null, Type.EmptyTypes, null);
            if (MuSourceM == null || MuSourceM.ReturnType != typeof(BaseLocomotive) || MuSourceM.IsVirtual) missing.Add("BaseLocomotive.FindMuSourceLocomotive()");
            else _muSource = (Func<BaseLocomotive, BaseLocomotive>)Delegate.CreateDelegate(typeof(Func<BaseLocomotive, BaseLocomotive>), MuSourceM, false);
            if (typeof(BaseLocomotive).GetProperty("RatedTractiveEffort", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(float)
                || typeof(CarType).GetProperty("IsTender")?.PropertyType != typeof(bool))
                missing.Add("BaseLocomotive.RatedTractiveEffort, CarType.IsTender");
            // Orders.FromPropertyValue(Value) public static, Orders.Disabled, Enabled
            if (typeof(Orders).GetMethod("FromPropertyValue", Stat, null, new[] { typeof(KeyValue.Runtime.Value) }, null) == null) missing.Add("Orders.FromPropertyValue");
            // CarOpsExtensions.KeyForLoadInfoSlot(int) public static string, the slot's key "load.N";
            // CarLoadInfo.FromPropertyValue(Value) public static CarLoadInfo?; LoadSlot.RequiredLoadIdentifier;
            // Car.Definition.LoadSlots (a List property; RequiredLoadIdentifier a property)
            if (typeof(CarOpsExtensions).GetMethod("KeyForLoadInfoSlot", Stat, null, new[] { typeof(int) }, null)?.ReturnType != typeof(string)
                || typeof(CarLoadInfo).GetMethod("FromPropertyValue", Stat, null, new[] { typeof(KeyValue.Runtime.Value) }, null)?.ReturnType != typeof(CarLoadInfo?)
                || typeof(LoadSlot).GetProperty("RequiredLoadIdentifier")?.PropertyType != typeof(string)
                || typeof(CarDefinition).GetProperty("LoadSlots")?.PropertyType != typeof(List<LoadSlot>))
                missing.Add("the load slot reads (KeyForLoadInfoSlot, CarLoadInfo.FromPropertyValue, LoadSlots)");
            if (FuelCarM != null) _fuelCar = (Func<SteamLocomotive, Car>)Delegate.CreateDelegate(typeof(Func<SteamLocomotive, Car>), FuelCarM, false);
            if (MultiplierM != null) _multiplier = (Func<SteamLocomotive, float>)Delegate.CreateDelegate(typeof(Func<SteamLocomotive, float>), MultiplierM, false);
            if (_fuelCar == null || _multiplier == null || (MuSourceM != null && _muSource == null)) missing.Add("delegates for FuelCar, FuelConsumptionMultiplier, FindMuSourceLocomotive");
        }

        // The members for (the move check and the engine data's key).
        private static void Resolve020(List<string> missing)
        {
            // SteamEngine.MaximumTractiveEffort (public float, the pull at full pressure and 0 mph, set by
            // UpdateMaximumTractiveEffort, honoring a published figure); Car.Weight (public float,
            // empty plus load, lb), Car.Grade (public float, rise over run between the trucks),
            // Car.CoupledTo(LogicalEnd) (public), Car.DefinitionInfo.Identifier (TypedContainerItem's public
            // string field), Car.velocity.
            if (typeof(SteamEngine).GetProperty("MaximumTractiveEffort", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(float)
                || typeof(Car).GetProperty("Weight", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(float)
                || typeof(Car).GetProperty("Grade", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(float)
                || typeof(Car).GetMethod("CoupledTo", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(Car.LogicalEnd) }, null)?.ReturnType != typeof(Car)
                || typeof(Model.Definition.TypedContainerItem<CarDefinition>).GetField("Identifier")?.FieldType != typeof(string))
                missing.Add("the move check (SteamEngine.MaximumTractiveEffort, Car.Weight, Grade, CoupledTo, DefinitionInfo.Identifier)");
            // Car.GravityForce (public float) and Car.EndToLogical(Car.End) (public): the gentle start's
            // signed grade (Steam.Walk) sums them as the game's own SumGravityForce does.
            if (typeof(Car).GetProperty("GravityForce", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(float)
                || typeof(Car).GetMethod("EndToLogical", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(Car.End) }, null)?.ReturnType != typeof(Car.LogicalEnd))
                missing.Add("the gentle start's grade (Car.GravityForce, EndToLogical)");
        }

        // Reflection calls (virtual dispatch kept by MethodInfo.Invoke). Each runs at most once a second per locomotive, or
        // on a fuel change.
        internal static Car FuelCar(SteamLocomotive loco) => _fuelCar(loco);
        internal static void HasFuelChanged(BaseLocomotive loco) => HasFuelChangedM.Invoke(loco, null);
        internal static float Multiplier(SteamLocomotive loco) => _multiplier(loco);
        // the game's own multiple-unit source; its walk throws when the car isn't in its set:
        // none then
        internal static BaseLocomotive MuSource(BaseLocomotive loco)
        {
            try { return _muSource?.Invoke(loco); }
            catch (Exception) { return null; }
        }
        internal static void ResetIdle(BaseLocomotive loco) => ResetIdleM.Invoke(loco, null);
        // the game's _idleTimerLastReset, read a second per diesel with no allocation (FieldInfo.GetValue boxes the float): a getter compiled once at resolve
        private static Func<BaseLocomotive, float> _idleReset;
        internal static float IdleReset(BaseLocomotive loco) => _idleReset != null ? _idleReset(loco) : (float)IdleResetF.GetValue(loco);
        private static Func<BaseLocomotive, float> MakeIdleGetter(FieldInfo f)
        {
            var dm = new System.Reflection.Emit.DynamicMethod("rfu_idle_reset", typeof(float), new[] { typeof(BaseLocomotive) }, typeof(BaseLocomotive).Module, true);
            var il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, f); il.Emit(OpCodes.Ret);
            return (Func<BaseLocomotive, float>)dm.CreateDelegate(typeof(Func<BaseLocomotive, float>));
        }
        internal static BaseLocomotive PlannerLoco(AutoEngineerPlanner planner) => PlannerLocoF.GetValue(planner) as BaseLocomotive;
        internal static DriverWheelState[] Wheels(BaseLocomotive loco) => WheelStatesF.GetValue(loco) as DriverWheelState[];
    }

    // The patches. Every method here names game types, so Main reaches them only through NoInlining trampolines inside a
    // try; each patch body has its own try and on any exception returns the game's own behavior. Five failures in one
    // session stand the mod down (Switch.Live false, one log line); a new world tries again.
    //
    //  1. Prefix SteamLocomotive.PeriodicUpdateConsumeFuel: the mod's own charge (Steam.Tick) in place of the game's.
    //  2. Postfix SteamEngine.CalculateTractiveEffort and SteamLocomotive.MaxTractiveEffortAtVelocity: pull follows pressure.
    //  3. Postfix Car.AuthorizationRequirementForPropertyWrite: the request key needs the host's chosen level.
    //  4. Prefix DieselPrimeMover.FuelConsumptionRate (getter): 0 while the mod charges diesel fuel itself.
    //  5. Prefix DieselPrimeMover.HasFuel (setter): a shut-down engine reads as out of fuel.
    //  6. Postfix DieselLocomotive.PeriodicUpdate: the diesel charge and auto start-stop (Diesel.Tick).
    //  7. Postfix the car window's tab closure: the Fire or Engine tab (CarUi).
    //  8. Prefix AutoEngineerPlanner.HandleCommand: an engine auto start-stop stopped starts before the orders are written.
    //  9. Prefix AutoEngineerPlanner.Say and NoticeExtensions.PostNotice: the Auto Engineer's "empty tender" line and "No fuel"
    //     note say the fire is out (or coming up) when it is the mod's fire that stopped the engine.
    // 10. Postfix PropertyChangeAuthorizationRuleAttribute.CheckAuthorization: a steam engine's own handbrake can't be
    //     released while its air is too low (AIR UNTIL PRESSURE).
    // 11. Postfix RolloutPlantBuilder.TractiveEffortConditionMultiplier: the Auto Engineer plans a steam engine's pull at
    //     its pressure too.
    // 12. Postfix SteamLocomotive.CutoffSettingForVelocity: Hook Up's reverser for an engine the Auto Engineer runs.
    // 13. Postfix AutoEngineer.CalculateThrottleForTargetVelocityStarting: the gentle start.
    // 14. Prefix and postfix RolloutPlantBuilder.AccumulateSteamEffort: the cutoff calls inside it are the planner's table's.
    // 15. Postfix SteamLocomotiveControl's AbstractThrottle and AbstractReverser setters: the 1916 rule's regulator.
    // 16. Postfix EquipmentWindow.BuildCarDetails: a locomotive design's engine rows in the purchase window.
    // 17. Prefix LocomotiveControlAdapter.Horn's setter and postfix its getter: a steam whistle gets less of its cord under a low
    //     boiler, and the cab's cord still reads as pulled. These two are apart from the rest: both on or neither, and a
    //     failure to find or apply them leaves the game's own whistle and one log line (PatchWhistle).
    // 18. Postfix SpectralMorphSynthPlayer.ComputeDopplerRatio and postfix WhistlePlayer.Update: a steam whistle pulled under a low
    //     boiler sounds flat. Apart again, and each by itself: one that isn't found or won't go on leaves that kind
    //     of whistle its own pitch (its loudness still follows the boiler) and one log line (PatchPitch).
    internal static class Hooks
    {
        private const int MaxFailures = 5;
        private static int _failures, _uiFailures, _textFailures, _whistleFailures, _pitchFailures;
        internal static bool WhistleOn;   // both whistle patches are on (PatchWhistle)
        internal static bool PitchOn, LegacyPitchOn;   // the synth whistle's pitch patch is on; the legacy whistle's is (PatchPitch)
        private static bool _detailsOff;   // the purchase window's rows stood down after a throw; reset at world load

        internal static void Patch(Harmony harmony)
        {
            foreach (string n in new[] { nameof(AfterFuelId), nameof(BeforeConsume), nameof(AfterEngineTe), nameof(AfterLocoMaxTe), nameof(AfterAuth),
                                         nameof(BeforeDieselRate), nameof(BeforeSetHasFuel), nameof(AfterDieselPeriodic), nameof(AfterTabs),
                                         nameof(BeforeAeCommand), nameof(BeforeSay), nameof(BeforeNotice), nameof(AfterMessageAuth),
                                         nameof(AfterPlanPull), nameof(BeforeConsole), nameof(AfterCutoff), nameof(AfterStartThrottle),
                                         nameof(BeforeTable), nameof(AfterTable), nameof(AfterThrottle), nameof(AfterReverser), nameof(MuThrottle), nameof(AfterDetails),
                                         nameof(BeforeHorn), nameof(AfterHornRead) })
                RuntimeHelpers.PrepareMethod(typeof(Hooks).GetMethod(n, BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
            harmony.Patch(Reflect.FuelIdM, postfix: Of(nameof(AfterFuelId)));
            harmony.Patch(Reflect.ConsumeFuel, prefix: Of(nameof(BeforeConsume)));
            harmony.Patch(Reflect.EngineTe, postfix: Of(nameof(AfterEngineTe)));
            harmony.Patch(Reflect.LocoMaxTe, postfix: Of(nameof(AfterLocoMaxTe)));
            harmony.Patch(Reflect.CarAuth, postfix: Of(nameof(AfterAuth)));
            harmony.Patch(Reflect.DieselRate, prefix: Of(nameof(BeforeDieselRate)));
            harmony.Patch(Reflect.DieselSetHasFuel, prefix: Of(nameof(BeforeSetHasFuel)));
            harmony.Patch(Reflect.DieselPeriodic, postfix: Of(nameof(AfterDieselPeriodic)));
            harmony.Patch(Reflect.InspectorTabs, postfix: Of(nameof(AfterTabs)));
            harmony.Patch(Reflect.CarDetailsM, postfix: Of(nameof(AfterDetails)));
            harmony.Patch(Reflect.PlannerCommand, prefix: Of(nameof(BeforeAeCommand)));
            harmony.Patch(Reflect.PlannerSay, prefix: Of(nameof(BeforeSay)));
            harmony.Patch(Reflect.PostNoticeM, prefix: Of(nameof(BeforeNotice)));
            harmony.Patch(Reflect.MessageAuth, postfix: Of(nameof(AfterMessageAuth)));
            harmony.Patch(Reflect.PlanCondition, postfix: Of(nameof(AfterPlanPull)));
            harmony.Patch(Reflect.ConsoleDispatch, prefix: Of(nameof(BeforeConsole)));
            harmony.Patch(Reflect.CutoffM, postfix: Of(nameof(AfterCutoff)));
            harmony.Patch(Reflect.StartThrottleM, postfix: Of(nameof(AfterStartThrottle)));
            harmony.Patch(Reflect.PlanTableM, prefix: Of(nameof(BeforeTable)), postfix: Of(nameof(AfterTable)));
            harmony.Patch(Reflect.ThrottleSetM, postfix: Of(nameof(AfterThrottle)));
            harmony.Patch(Reflect.ReverserSetM, postfix: Of(nameof(AfterReverser)));
            harmony.Patch(Reflect.MuUpdateM, transpiler: Of(nameof(MuSourceThrottle)));
            PatchWhistle(harmony, Reflect.WhistleOk ? Reflect.HornSetM : null, Reflect.WhistleOk ? Reflect.HornGetM : null);
            PatchPitch(harmony, Reflect.DopplerM, Reflect.LegacyTuneM);
            // 19, last and by itself, like 17 and 18: the Auto Engineer's notch timer and the diesel smoke (src/CrewHooks.cs)
            try { CrewHooks.Patch(harmony); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer's notch timer and the diesel smoke stay the game's own (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 30, by itself: the engines' lamps follow the dynamo (src/Lamps.cs): their own patches, their own failure handling
            try { CrewHooks.PatchLamps(harmony); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the engines' lamps stay the game's own (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 31, by itself: the real air leaks (src/AirLeaks.cs): their own patch and failure handling
            try { AirLeaks.Patch(harmony); }
            catch (Exception e) { AirLeaks.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: air leaks stay off (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // MU main reservoirs joined (MuAir), a second postfix on the same TrainController.FixedUpdate
            try { MuAir.Patch(harmony); }
            catch (Exception e) { MuAir.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: MU main reservoirs stay apart (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 35, by itself: idle up for air (src/IdleUp.cs): the diesel controls' two setters let go of a held notch, and the one Mathf.Sign read in PeriodicUpdateForMu answers 0 for a lead in neutral
            try { IdleUp.Patch(harmony); }
            catch (Exception e) { IdleUp.On = false; IdleUp.MuFixOn = false; Main.Log?.Warning("Realistic Steam and Fuel Use: idle up for air is off (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 32, by itself: the Customize window's copy button reaches the F7B Steam Generator Car (src/F7bPaint.cs): its own shape check, its own failure handling
            try { F7bPaint.Patch(harmony); }
            catch (Exception e) { F7bPaint.CopyOn = false; Main.Log?.Warning("Realistic Steam and Fuel Use: the Customize copy button skips the F7B Steam Generator Car as the game's does (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 21, by itself: the superheated upkeep (src/Upkeep.cs): the repair parts (no wear), with their own hooks and failure handling
            try { Upkeep.Patch(harmony); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the superheated upkeep is the game's own (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // the firebox glow's members (src/FireGlow.cs): found now, or the glow stays the game's own
            try { if (!FireGlow.Resolve()) Main.Log?.Warning("Realistic Steam and Fuel Use: the firebox glow stays the game's own on this game version (FireboxEffectController isn't as expected); the rest of the mod works"); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the firebox glow stays the game's own (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 20, by itself: the debug log's planner line (src/PlannerLog.cs); its own patches, its own failure handling
            try { PlannerLog.Patch(harmony, CrewHooks.BeginTickM); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the debug log's planner line is off (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 23, by itself: the planner's fuel check treats a diesel auto start-stop stopped (tank not empty) as fueled (src/PlannerFuel.cs)
            try { PlannerFuel.Patch(harmony); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer keeps the game's fuel check for stopped diesels (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 25, by itself: oil conversion at a repair track (src/Convert.cs): its own load check, its own failure handling
            try { OilConvert.Patch(harmony); }
            catch (Exception e) { OilConvert.Off = true; OilConvert.Live = false; Main.Log?.Warning("Realistic Steam and Fuel Use: oil conversion is off (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 26, by itself: the Auto Engineer's comfortable rate of acceleration (src/AccelCap.cs): its own checks, its own failure handling
            try { AccelCap.Patch(harmony); }
            catch (Exception e) { AccelCap.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer keeps the game's own rate of acceleration (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 27, by itself: the steam charging point, one map water column turned into a steam spout (src/SteamCharger.cs): its own shape check, its own failure handling
            try { SteamCharger.Patch(harmony); }
            catch (Exception e) { SteamCharger.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: the steam charging point is off (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 27b, by itself: one Player.log line when cars are waybilled to a steam plant the map lacks (src/SteamSites.cs Watch): its own shape check, its own failure handling
            try { SteamSites.Watch.Patch(harmony); }
            catch (Exception e) { SteamSites.Watch.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: cars waybilled to a missing steam plant are not counted (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 28, by itself: an engine bought new or used arrives cold and dead, or part-loaded (src/ArrivalHook.cs): its own shape check, its own failure handling
            try { ArrivalHook.Patch(harmony); }
            catch (Exception e) { ArrivalHook.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: engines arrive as the game makes them (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 30, by itself: a steam engine's price follows this mod's own fuel use, an oil tender's fuel counts like the coal it replaces (src/Pricing.cs): its own shape check, its own failure handling
            try { Pricing.Patch(harmony); }
            catch (Exception e) { Pricing.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: engines are priced as the game prices them (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 29, by itself: the water of a diesel's steam generator tank is weight on the car (src/GenTank.cs): its own shape check, its own failure handling
            try { GenTank.Patch(harmony); }
            catch (Exception e) { GenTank.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: the generator water's weight is off (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 33, by itself: the piston speed factor, one postfix every place that works a steam engine's pull from its size follows (src/PistonHook.cs): its own shape check, its own failure handling
            try { PistonHook.Patch(harmony); }
            catch (Exception e) { PistonHook.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: the piston speed curve stays the game's own (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 34, by itself and after 33 (it needs the piston curve's patch on): the modern engines' pull, one postfix every place that works a steam engine's pull from its size follows (src/SuperHook.cs)
            try { SuperHook.Patch(harmony); }
            catch (Exception e) { SuperHook.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: the modern engines' pull stays the game's own (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 35, by itself: the trailing truck booster's pull, added after the drivers' slip step (src/BoosterHook.cs): its own shape check, its own failure handling
            try { BoosterHook.Patch(harmony); }
            catch (Exception e) { BoosterHook.On = false; Main.Log?.Warning("Realistic Steam and Fuel Use: the booster is off (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
            // 24, by itself: the exhaust plays two beats a cylinder a turn (src/ChuffBeats.cs)
            try { ChuffBeats.Patch(harmony); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the exhaust keeps four beats a turn (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
        }

        // 17, last and by itself: nothing thrown from here reaches Patch's caller (which would take every hook off).
        internal static bool PatchWhistle(Harmony harmony, MethodInfo set, MethodInfo get)
        {
            WhistleOn = false;
            if (set == null || get == null)
            {
                Main.Log?.Warning("Realistic Steam and Fuel Use: the whistle stays the game's own on this game version (LocomotiveControlAdapter.Horn isn't as expected); the rest of the mod works");
                return false;
            }
            MethodInfo before = typeof(Hooks).GetMethod(nameof(BeforeHorn), BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo after = typeof(Hooks).GetMethod(nameof(AfterHornRead), BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                harmony.Patch(set, prefix: new HarmonyMethod(before));
                harmony.Patch(get, postfix: new HarmonyMethod(after));
                WhistleOn = true;
            }
            catch (Exception e)
            {
                // what went on stays and does nothing (nothing is ever unpatched, src/PatchOnce.cs): WhistleOn is false, so both bodies return at once
                Main.Log?.Warning("Realistic Steam and Fuel Use: the whistle stays the game's own (its hooks wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message));
            }
            return WhistleOn;
        }

        // 18, after 17 and by itself like it. The pitch needs the whistle's own hook (Steam.Blow is where a whistle's player and its
        // flat figure are noted): without that it does nothing, and the whistle's line has said why. One line names what is left out.
        internal static void PatchPitch(Harmony harmony, MethodInfo doppler, MethodInfo legacy)
        {
            PitchOn = LegacyPitchOn = false;
            if (!WhistleOn) return;
            PitchOn = PatchOnePitch(harmony, doppler, "AfterDoppler");
            LegacyPitchOn = PatchOnePitch(harmony, legacy, "AfterLegacyTune");
            if (PitchOn && LegacyPitchOn) return;
            string which = !PitchOn && !LegacyPitchOn ? "a whistle" : !PitchOn ? "a synth whistle" : "a recorded whistle";
            Main.Log?.Warning("Realistic Steam and Fuel Use: " + which + " keeps the game's own pitch under a low boiler on this game version (its loudness still follows the boiler; the rest of the mod works)");
        }

        // The hook is looked up, compiled and put on inside the try: the two live in a class of their own (PitchHooks), so a player
        // type this game version doesn't have fails here, for that one hook, and never where the mod's other hooks are looked up.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool PatchOnePitch(Harmony harmony, MethodInfo target, string name)
        {
            if (target == null) return false;
            MethodInfo after = null;
            try
            {
                after = PitchHook(name);
                RuntimeHelpers.PrepareMethod(after.MethodHandle);
                harmony.Patch(target, postfix: new HarmonyMethod(after)); return true;
            }
            catch (Exception) { return false; }   // what went on stays and does nothing (nothing is ever unpatched, src/PatchOnce.cs): the body tests PitchLive, which this false keeps off
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MethodInfo PitchHook(string name) => typeof(PitchHooks).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);

        private static HarmonyMethod Of(string name) => new HarmonyMethod(typeof(Hooks).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void EnterWorld()
        {
            _failures = _uiFailures = _textFailures = _whistleFailures = _pitchFailures = 0;
            _detailsOff = false;
            CrewHooks.ResetWorld();
            try { UnitsSource.Refresh(); } catch (Exception) { }   // the translation mod's units file is read again each world
            try { OilConvert.ResetWorld(); } catch (Exception) { }
            try { PlatformFuel.ResetWorld(); PlatformFuel.LoadPairs(); } catch (Exception) { }   // The fueling's world-load reset and its pairs
            SteamCharger.ResetWorld(); PlantSteam.ResetWorld(); SteamSites.Watch.ResetWorld();
            PaxHeat.ResetWorld();
            Slug.ResetWorld();   // Which units Locomotive Traction says are slugs (asked once a car, kept for the world)
            LoadState.ResetWorld();   // Whether Tetz's Diesel Traction says how much of a notch's power an engine has taken up (the notch timer and the ramp wait for it)
            LtLoad.ResetWorld();   // Whether Tetz's Diesel Traction counts the generator's loss and the auxiliaries in its load
            Outdoor.ResetWorld();   // Weather: the boiler's air latches and the client's copy of the host's air
            // The weather table is read now, at the world load, from the loaded map's pack or the mod's own folder (the map is active before the mods' world load runs); the host works the heat
            try { if (StateManager.IsHost) HeatTable.Ensure(); } catch (Exception) { }
            SmokeClass.Load();
            EngineData.Load();
            FuelOil.Build();
            PistonHook.Build();   // the engine sizes the data marks as poppet valved (a failure inside is one log line and none marked)
            SuperHook.Build();    // the modern engine sizes and their pull tables (a failure inside is one log line and none marked)
            BoosterHook.Reset();  // a new world tries the booster's failures again
            Designs.Reset();
            Compat.Reset(); AirLeaks.Reset(); MuAir.Reset(); TieDown.Reset(); IdleUp.ResetWorld();   // Diesel Compressor RPM is looked for again (his assembly may load after this mod's), the leaks' latch and clock start over
            Compat.Detect(); Compat.Say();
            try { Compat.SayBoilerPower(); } catch (Exception) { }   // one line when the Realistic Boiler Power pack is loaded; changes nothing
            if (DebugLog.On && Compat.DocRuns) Dbg.DocFound(true);
            F7bPaint.ResetWorld();
            F7bPaint.Apply();   // The F7B Steam Generator Car's paint rows (its own try inside: a failure is one log line, never the mod's stand-down); after the packs' Main.rl scripts, which have run before this world load
            Steam.Reset();
            Diesel.Reset();
            Fans.Reset();   // A stand-down of the fans' follow in the last world is forgotten
            World.Register();
            try { AirKeep.EnterWorld(); } catch (Exception) { }   // Each engine's main reservoir back from the save, the save hook on (before any step of the mod's: Steam.Reset above, the first KeepHold is the game's next tick)
            Main.Log?.Info("Realistic Steam and Fuel Use: " + Cfg.Now.Describe() + ", passenger heat " + Main.Settings.passengerHeat + ", air leaks " + (Compat.DocRuns ? "Diesel Compressor RPM's" : (Main.Settings.airLeaks ? "on" : "off")) + (StateManager.IsHost ? "" : " (the host's settings)"));
            if (DebugLog.On) Dbg.WorldIn(StateManager.IsHost);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void LeaveWorld()
        {
            if (DebugLog.On) Dbg.WorldEnd();
            try { IdleUp.LeaveWorld(); } catch (Exception) { }   // Every notch idle up holds goes back to the saved throttle (before the records are dropped)
            try { Fans.RestoreAll(); } catch (Exception) { }   // Every radiator fan this mod slowed is back at full speed (before the records are dropped)
            try { Steam.Restore(); } catch (Exception) { }
            try { Diesel.Restore(); } catch (Exception) { }
            try { SoundPlay.RestoreAll(); } catch (Exception) { }   // Every engine's own sound profile back (before the world load's reset destroys the set profiles)
            try { Designs.Reset(); } catch (Exception) { }
            try { FuelOil.Reset(); } catch (Exception) { }
            try { PistonHook.Reset(); } catch (Exception) { }
            try { SuperHook.Reset(); } catch (Exception) { }
            try { World.Unregister(); } catch (Exception) { }
            try { AirKeep.LeaveWorld(); } catch (Exception) { }   // the save hook off
        }

        // The car window's own failures: logged once, and after five the tabs stop for the session, but the fuel, the fires
        // and the engines carry on (a broken tab is no reason to put every engine back to vanilla mid-session).
        internal static void UiFailed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-" + where, "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_uiFailures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the Fire and Engine tabs are off for this session after repeated errors");
            }
            catch (Exception) { }
        }

        internal static bool UiLive => Switch.Live && _uiFailures < MaxFailures;

        // The Auto Engineer's words and the handbrake hold: a failure here only keeps the game's own (logged once; after five they stop for
        // the session), never stands the fuel down.
        private static bool TextLive => Switch.Live && _textFailures < MaxFailures;
        private static void TextFailed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-" + where, "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_textFailures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer's fire words and the handbrake hold are off for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // The whistle: a failure keeps the game's own input for that pull (logged once; after five the whistle is the game's for the
        // session), never stands the fuel down.
        private static bool WhistleLive => WhistleOn && Switch.Live && _whistleFailures < MaxFailures;
        // (the text is cleaned where the exception is caught: tools/rawmsg.py lets an exception reach the log no other way)
        private static void WhistleFailed(Exception e) => WhistleFault(PathClean.CleanText(e.ToString(), 2000));
        private static void WhistleFault(string cleaned)
        {
            try
            {
                Main.WarnOnce("fail-whistle", "Realistic Steam and Fuel Use: the whistle failed (logged once): " + cleaned);
                if (++_whistleFailures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the whistle is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // The whistle's pitch: its own count, the same way (five and the pitch is the game's for the session; the loudness carries on).
        internal static bool PitchLive => WhistleLive && _pitchFailures < MaxFailures;
        internal static void PitchFault(string cleaned)
        {
            try
            {
                Main.WarnOnce("fail-pitch", "Realistic Steam and Fuel Use: the whistle's pitch failed (logged once): " + cleaned);
                if (++_pitchFailures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the whistle's pitch is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        internal static void Failed(string where, Exception e)
        {
            try
            {
                if (DebugLog.On) Dbg.Failed(where, e.GetType().Name, _failures + 1, _failures + 1 >= MaxFailures && Switch.Live);
                Main.WarnOnce("fail-" + where, "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures >= MaxFailures && Switch.Live)
                {
                    Switch.Live = false;
                    try { LeaveWorld(); } catch (Exception) { }
                    Main.Log?.Warning("Realistic Steam and Fuel Use stood down for this session after repeated errors; the game's own fuel use applies until the next load");
                }
            }
            catch (Exception) { }
        }

        // On a throw the game's own step runs, unless the mod already took this step's fuel from the tender (then the game
        // charging it again would double it).
        private static bool BeforeConsume(SteamLocomotive __instance, float __0)
        {
            if (!Switch.Live) return true;
            Steam.TookFuel = false;
            try
            {
                if (Steam.Tick(__instance, true, __0)) return false;
                // Not handled (the mod's settings are off): an oil-fired engine still pays in gallons, never the game's pounds out of a gallon tank
                return !Steam.OilGameStep(__instance, __0);
            }
            catch (Exception e) { Failed("the steam fuel charge", e); return !Steam.TookFuel; }
        }

        // Oil: the definition's fuel, for the oil-fired engines this mod answers for (FuelOil); everything else is the game's own, untouched.
        // And a fireless definition's (FuelOil.IsFireless), whether or not the mod is switched on (the game's validation asks before any world exists, and a fireless engine
        // that was refused there would be gone from the library)
        private static void AfterFuelId(SteamLocomotiveDefinition __instance, ref string __result)
        {
            if (!Switch.Loaded) return;   // An unloaded mod's hook does nothing, the fireless answer too (the game's own until the game restarts); Loaded, not Live: a stand-down keeps it
            try
            {
                if (__result == "rr/coal" && FuelOil.IsFireless(__instance)) { __result = Fireless.LoadId; return; }
            }
            catch (Exception e) { Failed("the fireless fuel id", e); return; }
            if (!Switch.Live) return;
            try { __result = FuelOil.Of(__instance, __result); }
            catch (Exception e) { Failed("the oil fuel id", e); }
        }

        private static void AfterEngineTe(SteamEngine __instance, ref float __result)
        {
            if (!Switch.Live) return;
            try
            {
                float f = Steam.FactorOf(__instance);
                if (f < 1f) { __result *= f; __instance.tractiveEffort = __result; }
            }
            catch (Exception e) { Failed("the steam pull", e); }
        }

        private static void AfterLocoMaxTe(SteamLocomotive __instance, ref float __result)
        {
            if (!Switch.Live) return;
            try
            {
                float f = Steam.FactorOf(__instance.engine);
                if (f < 1f) __result *= f;
            }
            catch (Exception e) { Failed("the steam pull", e); }
        }

        // The Auto Engineer's pull table: each steam engine's row is multiplied by the same pressure factor as its real
        // pull (AfterEngineTe), so the planner plans the pull the engine has. Diesels and a full boiler: the game's own number.
        private static void AfterPlanPull(BaseLocomotive __0, ref float __result)
        {
            if (!Switch.Live) return;
            try
            {
                if (!(__0 is SteamLocomotive steam)) return;
                float f = Steam.FactorOf(steam.engine);
                if (f < 1f) __result *= f;
            }
            catch (Exception e) { Failed("the Auto Engineer's steam pull", e); }
        }

        // Hook Up: the reverser an Auto Engineer engine works to at this speed; the game's own for everything else.
        private static void AfterCutoff(SteamLocomotive __instance, float __0, ref float __result)
        {
            if (!Switch.Live) return;
            try { if (Steam.HookReverser(__instance, __0, out float rev)) __result = rev; }
            catch (Exception e) { Failed("Hook Up", e); }
        }

        // The planner's pull table: the cutoff calls between these two are the table's (Steam.HookReverser gives it the
        // cutoff a full notch runs). A throw inside the game's method leaves the mark set until the next build, half a second
        // later, sets it again and clears it: meanwhile the Auto Engineer gets the table's cutoff.
        private static void BeforeTable() { if (!Switch.Live) return; Steam.InTable = 1; }
        private static void AfterTable() { if (!Switch.Live) return; Steam.InTable = 0; }

        // The 1916 rule: after the game sets a steam engine's regulator or reverser from its property, the regulator is
        // trimmed for an engine the Auto Engineer runs (and a new notch moves its reverser first).
        private static void AfterThrottle(RollingStock.Steam.SteamLocomotiveControl __instance)
        {
            if (!Switch.Live) return;
            try { SteamLocomotive l = __instance.locomotive; if ((object)l != null && (object)l.engine != null) Steam.ThrottleSet(l); }
            catch (Exception e) { Failed("the regulator", e); }
        }

        private static void AfterReverser(RollingStock.Steam.SteamLocomotiveControl __instance)
        {
            if (!Switch.Live) return;
            try { SteamLocomotive l = __instance.locomotive; if ((object)l != null && (object)l.engine != null) Steam.ReverserSet(l); }
            catch (Exception e) { Failed("the regulator", e); }
        }

        // The underblown whistle. The setter: the value on its way to the whistle becomes the cord times the boiler's share
        // (Steam.Blow; a diesel's horn and anything the mod doesn't know pass as they are). The getter: the cab's cord is placed by
        // the cord as pulled, not by the lesser figure the whistle got; it has nothing to do unless some whistle is underblown now.
        private static void BeforeHorn(RollingStock.LocomotiveControlAdapter __instance, ref float __0)
        {
            if (!WhistleLive) return;
            try { __0 = Steam.Blow(__instance, __0); }
            catch (Exception e) { WhistleFault(PathClean.CleanText(e.ToString(), 2000)); }
        }

        private static void AfterHornRead(RollingStock.LocomotiveControlAdapter __instance, ref float __result)
        {
            if (Steam.Underblown == 0 || !WhistleLive) return;
            try { __result = Steam.Cord(__instance, __result); }
            catch (Exception e) { WhistleFault(PathClean.CleanText(e.ToString(), 2000)); }
        }

        // A multiple-unit follower's copy of its source's throttle: the one read of the source's
        // AbstractThrottle in PeriodicUpdateForMu goes through MuThrottle. The shape is checked when the patch goes on: exactly one such
        // read, or the hooks don't go on and nothing is patched (a decision from the game's own dll, made again at every patch).
        // The call has the stack shape of the one it replaces (the adapter in, a float out), and is changed in place so no label moves.
        private static IEnumerable<CodeInstruction> MuSourceThrottle(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            int at = -1, count = 0;
            MethodInfo want = Reflect.AdapterThrottleGetM;
            for (int i = 0; i < list.Count; i++)
                if ((list[i].opcode == OpCodes.Callvirt || list[i].opcode == OpCodes.Call) && list[i].operand is MethodInfo m
                    && m.MetadataToken == want.MetadataToken && m.Module == want.Module) { at = i; count++; }
            if (count != 1) throw new InvalidOperationException("PeriodicUpdateForMu reads the source's AbstractThrottle " + count + " times, not once");
            list[at].opcode = OpCodes.Call;
            list[at].operand = typeof(Hooks).GetMethod(nameof(MuThrottle), BindingFlags.Static | BindingFlags.NonPublic);
            return list;
        }

        // What a follower copies from its source: the source's notch when the mod has trimmed that engine's regulator (the notch is what
        // the Auto Engineer commanded), else the game's own value. Once a second per follower; allocates nothing.
        private static float MuThrottle(RollingStock.LocomotiveControlAdapter source)
        {
            float game = source.AbstractThrottle;
            if (!Switch.Live) return game;
            try { return Steam.MuNotch(source, game); }
            catch (Exception e) { Failed("a follower's throttle", e); return game; }
        }

        // The gentle start: the throttle a steam engine's train needs to start, for the game's resistance plus half its pull.
        private static void AfterStartThrottle(AutoEngineer __instance, float __0, float __2, ref float __result)
        {
            if (!Switch.Live) return;
            try { __result = Steam.GentleStart(__instance, __0, __2, __result); }
            catch (Exception e) { Failed("the gentle start", e); }
            if (CrewHooks.CrewOn) __result = CrewHooks.DieselStart(__instance, __result);   // 19: a diesel's start steps a notch an interval
        }

        // the two keys a player at the control level may write on a locomotive: the request code and the sound choice (lengths first: this runs for every property write)
        internal static bool IsControlKey(string key) =>
            (key.Length == State.RequestKey.Length && key == State.RequestKey) || (key.Length == State.SoundKey.Length && key == State.SoundKey);

        private static void AfterAuth(Car __instance, string key, ref AuthorizationRequirementInfo __result)
        {
            if (!Switch.Live || key == null || !IsControlKey(key)) return;
            try
            {
                if (!(__instance is SteamLocomotive) && !(__instance is DieselLocomotive) && !HeaterCar.IsHeater(__instance)) return;   // locomotives and the steam heater car take requests
                Cfg c = Cfg.Now;
                if (!c.On) return;
                int lvl = c.Level < 11 || c.Level > 15 ? 13 : c.Level;
                __result = lvl == 11
                    ? new AuthorizationRequirementInfo(AuthorizationRequirement.MinimumLevelCrew, __instance.trainCrewId)
                    : new AuthorizationRequirementInfo((AuthorizationRequirement)lvl);
            }
            catch (Exception e) { Failed("the request check", e); }
        }

        // Left as it is for a locomotive Electrification runs as an electric: 0 is right for it too (it burns no diesel; Electrification meters and bills its own power).
        private static bool BeforeDieselRate(ref float __result)
        {
            if (!Switch.Live || !Cfg.Now.Diesel) return true;
            __result = 0f;
            return false;
        }

        private static void BeforeSetHasFuel(DieselPrimeMover __instance, ref bool value)
        {
            if (!Switch.Live || !value) return;
            try { if (Diesel.IsShut(__instance)) value = false; }
            catch (Exception e) { Failed("the diesel shut-down", e); }
        }

        private static void AfterDieselPeriodic(DieselLocomotive __instance, float __0)
        {
            if (!Switch.Live) return;
            try { Diesel.Tick(__instance, __0); }
            catch (Exception e) { Failed("the diesel fuel charge", e); }
        }

        // The console's slash lines: /rfu is answered here and every other line goes on to the game, untouched (the same shape as
        // Feed Browser's /feeds). Fail-safe: a fault in /rfu answers with one line, never reaches the game's own commands.
        private static bool BeforeConsole(string[] __1, ref string __result)
        {
            if (!Switch.Live || __1 == null || __1.Length == 0 || !string.Equals(__1[0], "/rfu", StringComparison.OrdinalIgnoreCase)) return true;
            try { __result = RfuCommand.Run(__1); }
            catch (Exception e)
            {
                Main.WarnOnce("fail-rfu", "Realistic Steam and Fuel Use: /rfu failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                __result = "Realistic Steam and Fuel Use couldn't run that; see Player.log.";
            }
            return false;
        }

        private static void AfterTabs(CarInspector __instance, UITabbedPanelBuilder __0)
        {
            if (!UiLive) return;
            try { CarUi.AddTab(__instance, __0); }
            catch (Exception e) { UiFailed("the Fire tab", e); }
        }

        // The purchase window's rows for a locomotive design. A throw adds nothing more, logs once and stands the rows down for
        // the session (the world load resets it); the window is the game's own either way. The builder is the game's struct, by value.
        private static void AfterDetails(UIPanelBuilder __0, CarDefinition __1)
        {
            if (_detailsOff || !UiLive) return;
            try { CarUi.AddDesignRows(__0, __1); }
            catch (Exception e)
            {
                _detailsOff = true;
                Main.WarnOnce("fail-purchase-rows", "Realistic Steam and Fuel Use: the purchase window's engine rows failed and are off (logged once): " + PathClean.CleanText(e.ToString(), 2000));
            }
        }

        // __0 by value: AutoEngineerCommand is a (non-readonly) struct, taken typed.
        private static void BeforeAeCommand(AutoEngineerPlanner __instance, Game.Messages.AutoEngineerCommand __0)
        {
            if (!Switch.Live) return;
            try { Diesel.BeforeCommand(__instance, __0.Mode); Steam.BeforeCommand(__instance, __0.Mode, __0.MaxSpeedMph); }
            catch (Exception e) { Failed("the engine start for the Auto Engineer", e); }
        }

        // The planner's chat line when its fuel check fails: the game's words stand unless this
        // locomotive is a steam engine the mod's fire has stopped or a diesel the mod shut down. Matched whole, so any other line passes untouched.
        private static void BeforeSay(AutoEngineerPlanner __instance, ref string message)
        {
            if (message == null || !TextLive || (message != Text.GameChat && message != Text.GameChatDiesel)) return;
            try
            {
                BaseLocomotive loco = Reflect.PlannerLoco(__instance);
                string mine = message == Text.GameChat ? Steam.FireStop(loco, true) : Diesel.StopSay(loco);   // And a diesel the mod shut down
                if (mine != null) message = mine;
            }
            catch (Exception e) { TextFailed("the Auto Engineer's fire line", e); }
        }

        // A property change's authorization, value and all: a release of a steam engine's own handbrake while its air is
        // too low is refused, on the machine that sends it (with the game's toast, there) and on the host for a client's
        // message (the game sends the client the host's value back). A failure keeps the game's answer.
        private static void AfterMessageAuth(Game.PlayerId __0, Game.Messages.IGameMessage __2, ref bool __result)
        {
            if (!__result || !Switch.Live || !(__2 is Game.Messages.PropertyChange)) return;
            try { if (Steam.RefuseHandbrake((Game.Messages.PropertyChange)__2, __0)) __result = false; }
            catch (Exception e) { TextFailed("the handbrake hold", e); }
        }

        // The stop note on the engine's tag and status (the planner's stop note key, text "No fuel"): the fire's
        // words for a steam engine the fire stopped, "Auto stop" for a diesel auto start-stop shut down, "Shut down" for one shut down by hand.
        // A diesel's note shows once per shutdown episode; the planner's repeats every 2 s return false, so an X stays
        // dismissed (Diesel.FirstPost). Steam's note and the game's own "No fuel" are as before.
        private static void AeLeftNote(Car car, string key)
        {
            try { if (key == "ai-stop") IdleUp.AeLeft(car); }
            catch (Exception e) { TextFailed("the Auto Engineer's start note", e); }
        }

        private static bool BeforeNotice(Car car, string key, ref string content)
        {
            if (Switch.Live && content == null) { AeLeftNote(car, key); return true; }   // the Auto Engineer's PostStopNotice(null): it left Stopped
            if (content == null || !TextLive || content != Text.GameNotice || key != "ai-stop") return true;
            try
            {
                BaseLocomotive loco = car as BaseLocomotive;
                string mine = Steam.FireStop(loco, false);
                if (DebugLog.On && mine != null) Dbg.NoticeOther(car.id, "steam", mine);
                if (mine != null) { content = mine; return true; }
                mine = Diesel.StopNote(loco);
                if (DebugLog.On && mine == null) Dbg.NoticeOther(car.id, "game", content);
                if (mine == null) return true;
                content = mine;
                return Diesel.FirstPost(car);
            }
            catch (Exception e) { TextFailed("the Auto Engineer's fire note", e); }
            return true;
        }
    }

    internal static class PitchHooks
    {
        // The whistle's pitch. The synth: the ratio its player is about to hand the synth, times the ratio of the
        // engine's flat figure (Steam.Pitch; a diesel's horn player, a whistle not pulled flat and the game's own figure otherwise
        // pass as they are). The return value only: the player's own smoothing state is not touched, and the synth's field is
        // written by the player itself. The legacy player: its source's pitch as Update just set it, times the same ratio.
        // Both run every frame for every such player: nothing at all unless some whistle was last pulled flat (Steam.Flats).
        // A class of their own: see Hooks.PatchOnePitch.
        private static void AfterDoppler(Audio.SpectralMorph.SpectralMorphSynthPlayer __instance, ref float __result)
        {
            if (Steam.Flats == 0 || !Hooks.PitchLive) return;
            try { __result = Steam.Pitch(__instance, __result); }
            catch (Exception e) { Hooks.PitchFault(PathClean.CleanText(e.ToString(), 2000)); }
        }

        private static void AfterLegacyTune(Audio.WhistlePlayer __instance, Audio.IAudioSource ____audioSource)
        {
            if (Steam.Flats == 0 || !Hooks.PitchLive) return;
            try
            {
                if (____audioSource == null) return;
                float ratio = Steam.Pitch(__instance, 1f);
                if (ratio != 1f) ____audioSource.pitch = ____audioSource.pitch * ratio;
            }
            catch (Exception e) { Hooks.PitchFault(PathClean.CleanText(e.ToString(), 2000)); }
        }
    }
}
