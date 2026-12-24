using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UI.Builder;
using UI.Windows;
using UnityEngine;

namespace RealisticFuelUse
{
    // the Engine House: the window's own on and off. Its failures are its own: logged once each, and after five the
    // window and its button stop for the session; the fuel, the fires and the car window's tabs carry on (a broken window is no
    // reason to put an engine back to vanilla). The latch, the rows, the selection and the order are per world.
    internal static class HouseUi
    {
        private const int MaxFailures = 5;
        private static int _failures;
        private static bool _ready;

        internal static bool Live => _ready && Switch.Live && _failures < MaxFailures;

        // The toolbar row is offered while the window is ready and has not stood down (the mod's own switch aside: the row stays on the bar
        // as the button did, and a click then does nothing)
        internal static bool Offered => _ready && _failures < MaxFailures;

        // At mod load, after the mod's own patches: the shared toolbar button's patch and this mod's row in it. A game member missing: no
        // button and no window, one line (returned), and nothing else of the mod is touched.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Start()
        {
            _ready = false; _failures = 0;
            if (!HouseTable.Usable) return "UIPanelBuilder._container";
            string missing = ToolbarButton.Patch();
            if (missing != null) return missing;
            _ready = true;
            ToolbarButton.Show();
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Stop()
        {
            _ready = false;
            try { ToolbarHook.Stop(); } catch (Exception) { }   // off the shared toolbar (after the feed's Withdraw, in Main.OnModUnload)
            try { ToolbarButton.Remove(); } catch (Exception) { }
            Reset();
        }

        // A new world (and leaving one): nothing of the last world's window is kept.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Reset()
        {
            _failures = 0;
            try { if (_ready) ToolbarButton.Show(); } catch (Exception) { }   // a stand-down ends with the world: the row is offered again (not after Stop: that took it out)
            HouseReader.Reset();
            HouseTable.Reset();
            HouseWindow.Reset();
            try { CurveWindow.Reset(); } catch (Exception) { }   // the performance curves window is the Engine House's second window: nothing of the last world's is kept either
        }

        // The "Engine House button" setting, changed in Preferences > Mods: shown or hidden at once.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Apply() { if (_ready) ToolbarButton.Show(); }

        internal static string Doing;   // set by HouseWindow.Guard around a click or a build: the part of the window at work

        internal static void Failed(string where, Exception e)
        {
            try
            {
                if (Doing != null) where = Doing;
                Main.WarnOnce("fail-house-" + where, "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures)
                {
                    Main.Log?.Warning("Realistic Steam and Fuel Use: the Engine House window is off for this session after repeated errors");
                    HouseWindow.Stale();   // a window already built shows the "off after errors" line, not its last table
                    ToolbarButton.Show();   // and its row leaves the toolbar (the button stopped with the window before the shared menu too)
                }
            }
            catch (Exception) { }
        }
    }

    // The Engine House window: a custom window of the game's own (its size and place are remembered by the game, by identifier),
    // two tabs, Engines and Help. The game builds it once per world, at its first show, and a reopen only
    // shows it again; after that the whole window is built again only when the settings in force change or the window stands
    // down (Watch, Stale), in place, by the root panel's own deferred rebuild. Nothing else runs while it is closed: the window's
    // objects are inactive, so the status line's once-a-second update, which is what refreshes the table, doesn't run. Open, a
    // refresh reads every engine once and writes only the cell texts that changed (src/HouseTable.cs).
    internal static class HouseWindow
    {
        internal const string Identifier = "ashenmare/engine-house";
        private static int _tab;                 // 0 Engines, 1 Help
        private static int _wakeMinute = House.WakeDefaultMinute;
        private static string _status = "";
        private static readonly Func<string> StatusLine = Status;
        private static List<string> _hours, _minutes;
        private static UIPanelBuilder _root;      // the window's root panel, as the last build got it
        private static bool _hasRoot;
        private static readonly Action StaleNow = Stale;

        internal static void Reset() { _tab = 0; _wakeMinute = House.WakeDefaultMinute; _status = ""; _hasRoot = false; _root = default(UIPanelBuilder); }

        // The toolbar button's click. A custom window's definition lasts one world (the game clears them when a map unloads), so it
        // is registered here whenever it isn't there.
        // `WindowManager.Shared`, `HasDefinition`, `RegisterCustomWindow(CustomWindowDefinition)`, `ToggleWindow` and `WindowConfig.Resizable`
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Toggle()
        {
            WindowManager wm = WindowManager.Shared;
            if ((object)wm == null) return;
            if (!wm.HasDefinition(Identifier))
                wm.RegisterCustomWindow(new CustomWindowDefinition
                {
                    Identifier = Identifier,
                    Title = "Engine House",
                    Config = WindowConfig.Resizable(new Vector2Int(1260, 520), new Vector2Int(640, 300), new Vector2Int(1900, 1200)),
                    BuilderAction = Build,
                });
            wm.ToggleWindow(Identifier);
        }

        // The game calls this at the window's first show in a world, and again at each rebuild of its root panel (Stale), inside
        // its own UI code where nothing catches. The settings are watched first, before anything that can return early or throw.
        private static void Build(UIPanelBuilder builder)
        {
            try
            {
                HouseTable.Forget();
                Watch(builder);
                if (HouseUi.Live) BuildTabs(builder);
                else builder.AddLabel("The Engine House is off after errors. See Player.log.");
            }
            catch (Exception e) { HouseUi.Failed("the Engine House window", e); }
        }

        // ONE observer of the settings in force, on the window's root panel: any change (a setting; the mod turned on or off in
        // this world) asks the root to build again, which makes the Engines tab, the Help tab's numbers and the "off in this
        // world" line current together and sorts afresh. The panel disposes the observer at each rebuild and this
        // registers the next. No observer when the world's settings aren't there (ObserveCfg gives none: AddObserver(null) would
        // throw at the next rebuild).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Watch(UIPanelBuilder root)
        {
            _root = root; _hasRoot = true;
            IDisposable cfg = World.ObserveCfg(StaleNow);
            if (cfg != null) root.AddObserver(cfg);
        }

        // The window's content is out of date: its root panel builds again, in place and deferred (UIPanel.SetNeedsRebuild queues the
        // panel once and the game's scheduler runs it in LateUpdate,
        // then UIPanelRebuildRunner). Never CustomWindow.Rebuild, which makes a new root panel each time and leaks the old one's
        // lifecycle component (bug note 12), and never a synchronous Rebuild from inside an observer.
        // The game's settings storage calls this (the observer) with nothing catching, so it names no game member itself: the one
        // call that does is AskRoot, compiled inside this try, because a game member gone after an update throws where the
        // method that names it is first called.
        internal static void Stale()
        {
            try { if (_hasRoot) AskRoot(); }
            catch (Exception e) { _hasRoot = false; HouseUi.Failed("the Engine House rebuild", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AskRoot() => _root.SetNeedsRebuild();

        // The window's own strip of two tab buttons over one panel each (the game's tab view builds a tab again on every switch):
        // a tab's panel is built the first time it shows and then only shown or hidden.
        private static void BuildTabs(UIPanelBuilder builder)
        {
            string[] titles = { "Engines", "Help" };
            int n = titles.Length;
            var panels = new RectTransform[n];
            var builders = new UIPanelBuilder[n];
            var built = new bool[n];
            if (_tab < 0 || _tab >= n) _tab = 0;
            UIPanelBuilder strip = default(UIPanelBuilder);
            Action<int> select = null;
            builder.AddRebuildableSection(s =>
            {
                strip = s;
                s.ButtonStrip(row =>
                {
                    for (int i = 0; i < n; i++)
                    {
                        int k = i;
                        row.AddButtonSelectable(titles[k], k == _tab, () => select(k));
                    }
                });
            });
            for (int i = 0; i < n; i++)
            {
                int k = i;
                panels[k] = builder.VStack(s =>
                {
                    builders[k] = s;
                    if (k != _tab && !built[k]) return;
                    built[k] = true;
                    Guard(k == 0 ? "the Engines tab" : "the Help tab", () => { if (k == 0) BuildEngines(s); else HouseHelp.Build(s); });
                });
                var fill = panels[k].gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                fill.flexibleWidth = 10000f;
                fill.flexibleHeight = 10000f;
                panels[k].gameObject.SetActive(k == _tab);
            }
            select = k => Guard("an Engine House tab", () =>
            {
                if (k == _tab) return;
                _tab = k;
                for (int i = 0; i < n; i++) if (i != k && panels[i] != null) panels[i].gameObject.SetActive(false);
                if (panels[k] != null) panels[k].gameObject.SetActive(true);
                if (!built[k]) builders[k].Rebuild();
                strip.Rebuild();
            });
        }

        // Every click and build of the window runs inside the game's UI code, where nothing catches: never let one reach the game.
        private static void Guard(string where, Action work)
        {
            string was = HouseUi.Doing;
            HouseUi.Doing = where;   // what the log line names if this throws
            try { if (HouseUi.Live) work(); }
            catch (Exception e) { HouseUi.Failed("the Engine House", e); }
            finally { HouseUi.Doing = was; }
        }

        // The Engines tab: the filter and the column chips, the bulk actions, the table in its own scroll view (the game's timetable
        // puts its table in the same two-way scroll view), and the status line. The controls are rebuilt when one of them is
        // clicked (to move the highlight); the table only when its shape changes. A settings change builds the whole window again (Watch).
        // `UIPanelBuilder`'s `AddRebuildableSection`, `ButtonStrip`, `HStack`, `VStack`, `AddButtonSelectable`, `AddButton`, `AddDropdown`,
        // `HVScrollView`, `VScrollView`, `AddSection`, `Rebuild`, `SetNeedsRebuild`, `AddObserver`, and `AddLabel(Func<string>, Frequency.Periodic)` (a text updated once a real second while shown)
        private static void BuildEngines(UIPanelBuilder b)
        {
            Cfg c = Cfg.Now;
            if (!c.On) { b.AddLabel("Realistic Steam and Fuel Use is off in this world."); b.AddExpandingVerticalSpacer(); return; }
            HouseSheet sheet = HouseReader.Sheet;
            sheet.Fire = c.Fire;
            sheet.Thaw();   // a build sorts afresh: the first show in a world, and a settings change
            b.AddRebuildableSection(s =>
            {
                UIPanelBuilder controls = s;
                s.ButtonStrip(row =>
                {
                    for (int i = 0; i < House.FilterNames.Length; i++)
                    {
                        int k = i;
                        row.AddButtonSelectable(House.FilterNames[k], sheet.Filter == k, () => Guard("an Engine House filter", () =>
                        {
                            sheet.Filter = k; sheet.Thaw();
                            controls.Rebuild();
                            HouseTable.Tick();
                        }));
                    }
                    row.Spacer(16f);
                    for (int i = 0; i < House.Optional.Length; i++)
                    {
                        int col = House.Optional[i];
                        if (col == House.ColWake && !c.Fire) continue;
                        IConfigurableElement chip = row.AddButtonSelectable(House.OptionalNames[i], (sheet.Toggles & (1 << col)) != 0, () => Guard("an Engine House column", () =>
                        {
                            sheet.Toggles ^= 1 << col;
                            controls.Rebuild();
                            HouseTable.Tick();
                        }));
                        string tip = House.Tip(col);
                        if (tip != null) chip.Tooltip(House.OptionalNames[i], tip);
                    }
                });
            });
            b.ButtonStrip(row =>
            {
                if (c.Fire)
                {
                    row.AddButton("Light", () => Bulk("Light", Requests.Hot));
                    row.AddButton("Bank", () => Bulk("Bank", Requests.Banked));
                    row.AddButton("Out", () => Bulk("Out", Requests.Out));
                    row.Spacer(16f);
                }
                row.AddButton("Start", () => Bulk("Start", Requests.Start));
                row.AddButton("Shut down", () => Bulk("Shut down", Requests.ShutDown));
                row.AddButton("Auto on", () => Bulk("Auto start-stop on", Requests.AutoOn));
                row.AddButton("Auto off", () => Bulk("Auto start-stop off", Requests.AutoOff));
                row.Spacer(16f);
                row.AddButton("Curves", () => Guard("the curves button", CurveWindow.OpenSelected)).Tooltip("Performance curves", "Pull, power and steam against speed.");
            });
            if (c.Fire)
                b.HStack(row =>
                {
                    row.AddLabel("Ready by").Width(80f);
                    row.AddDropdown(Hours(), _wakeMinute / 60, i => _wakeMinute = i * 60 + _wakeMinute % 60).Width(80f);
                    row.AddDropdown(Minutes(), _wakeMinute % 60 / House.WakeStepMinutes, i => _wakeMinute = _wakeMinute / 60 * 60 + i * House.WakeStepMinutes).Width(80f);
                    row.AddButton("Wake up", () => Bulk("Wake up by " + House.MinuteText(_wakeMinute), House.WakeCode(_wakeMinute)));
                    row.AddButton("Cancel wake up", () => Bulk("Wake up canceled", House.WakeCancel));
                    row.Spacer();
                });
            b.HVScrollView(s => Guard("the Engine House table", () => HouseTable.Build(s)));
            // the status line is what keeps the table current: the game updates this label once a second while the window shows
            b.AddLabel(StatusLine, UIPanelBuilder.Frequency.Periodic);
        }

        private static List<string> Hours()
        {
            if (_hours == null) { var h = new List<string>(24); for (int i = 0; i < 24; i++) h.Add(i.ToString("00")); _hours = h; }
            return _hours;
        }

        private static List<string> Minutes()
        {
            if (_minutes == null) { var m = new List<string>(); for (int i = 0; i < 60; i += House.WakeStepMinutes) m.Add(i.ToString("00")); _minutes = m; }
            return _minutes;
        }

        // The game's periodic label update: the table's refresh rides on it. The text is the last bulk action's line.
        private static string Status()
        {
            try { if (HouseUi.Live) HouseTable.Tick(); }
            catch (Exception e) { HouseUi.Failed("the Engine House refresh", e); }
            return _status;
        }

        private static void Bulk(string what, int code) => Guard("an Engine House action", () =>
        {
            HouseReader.Bulk(HouseReader.Sheet, code, out int sent, out int refused);
            _status = House.BulkLine(what, sent, refused);
            HouseTable.Tick();
        });

        // A click on a table cell (HouseTable made the cell with it).
        // The rows are read again first, and a click on the row of an engine that has gone since the last refresh (sold, removed:
        // a destroyed object) does nothing but refresh.
        internal static void Clicked(int line, int c) => Guard("an Engine House click", () =>
        {
            HouseRow row;
            HouseReader.Sync(HouseReader.Sheet);
            int what = HouseReader.Sheet.Click(line, c, out row);
            if (what == HouseSheet.Nothing) return;
            if (row != null && !row.Seen) { HouseTable.Tick(); return; }
            if (what == HouseSheet.Jump) { Jump(row); return; }
            if (what == HouseSheet.Auto && !HouseReader.FlipAuto(row)) _status = House.BulkLine("Auto start-stop", 0, 1);
            if (what == HouseSheet.EveryDay && !HouseReader.FlipDaily(row)) _status = House.BulkLine(House.DailyTitle, 0, 1);
            HouseTable.Tick();
        });

        // The roster's own Jump To.
        // `CameraSelector.shared.FollowCar(Car)`
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Jump(HouseRow row)
        {
            Model.Car car = row.Car as Model.Car;
            CameraSelector cam = CameraSelector.shared;
            if ((object)car != null && (object)cam != null) cam.FollowCar(car);
        }
    }
}
