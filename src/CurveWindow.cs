using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Model;
using TMPro;
using UI.Builder;
using UI.Windows;
using UnityEngine;
using UnityEngine.UI;

namespace RealisticFuelUse
{
    // The Performance curves window: up to three steam engines' pull, power and steam against speed, drawn as three graphs, in a window of its own. Opened from the Engine House's
    // "Curves" button (the second window of a mod is opened from its first, as Conductor opens its planner) and from the Fire tab's own button, which opens it on that engine. Read only:
    // the numbers are src/Curves.cs worked from the live engines (src/CurveRead.cs), the drawing is src/CurvePlot.cs's triangles copied into one UI graphic a panel (PlotGraphic below) with the
    // tick labels as the game's own label control. REASONED, ONLY THE GAME CAN SHOW: that the graphic draws at all (a MaskableGraphic added at run time to a panel of the game's builder, the game's
    // own WedgeImage is the same kind), where the labels sit, how big the text is, how the colors read on the window's background and what resizing does.
    //
    // THE WINDOW'S LIFE (as the Engine House's, src/HouseWindow.cs): a custom window of the game's own; its definition lasts one world and is registered at the first open; the game builds it once, at
    // its first show, and a later open or a settings change asks the root panel to build again, in place and deferred (UIPanel.SetNeedsRebuild), never CustomWindow.Rebuild (bug note 12).
    // A pick or the speed slider changes nothing but the graphics and the label texts in place; nothing runs while the window is shut; the curves are worked when the window is built or a pick
    // changes, never on a timer. Its own failure latch (five failures and the window and its buttons stop for the session; the world load clears it), apart from the Engine House's.
    internal static class CurveWindow
    {
        internal const string Identifier = "ashenmare/performance-curves";
        private const int MaxFailures = 5, Slots = CurvePlot.MaxEngines, PoolPerPanel = 26, Panels = 4;
        private static int _failures;

        private static readonly List<CurveSubject> Roster = new List<CurveSubject>();   // the player's own engines
        private static readonly List<CurveSubject> ModelRoster = new List<CurveSubject>();   // every locomotive model of the game's library
        private static readonly List<CurveSubject> All = new List<CurveSubject>();      // what the pickers list: the own engines, a null (the separator), then the models; rebuilt at each build
        private static readonly Dictionary<string, int> Left = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> LeftModels = new Dictionary<string, int>();
        private const string Separator = "---------- all models ----------";
        private static bool _helpOpen;                                                  // the ? help panel, per world
        private static TMP_Text _help;
        private static readonly string[] PickId = new string[Slots];      // the car id each picker holds (null: none); kept across rebuilds, cleared with the world
        private static string _wantId;                                      // the engine to put first at the next build (an open "on that engine")
        private static readonly CurveResult[] Res = new CurveResult[Slots];
        private static readonly string[] Name = new string[Slots];
        private static readonly string[] WhyNot = new string[Slots];
        private static int _mph = 30, _sliderMax = 80;
        private static string[] _mphText = new string[0];   // "0 mph" to "N mph", made once a build, so the slider's text closure makes no string
        private static PlotModel _model;
        private static bool _built;
        private static bool _follow = true;                // the Follow box: the slider tracks the first box's engine's speed (the selected engine when the box is empty); set at each open, cleared by a drag
        private static UIPanelBuilder _root;
        private static bool _hasRoot;
        private static readonly Action StaleNow = Stale;
        // the window's live parts, set at each build: one graphic and one label pool a panel, and the texts that change
        private static readonly PlotGraphic[] Graphics = new PlotGraphic[Panels];
        private static readonly TMP_Text[][] Pool = new TMP_Text[Panels][];
        private static readonly RectTransform[] Column = new RectTransform[Panels];   // each graph's column: shown when the picks have a line for it (no steam engine picked, no Steam graph)
        private static TMP_Text _legend, _readout, _points, _note;
        private static LegendGraphic _key;                 // the legend strip under the graphs (samples of the line styles and the ring) and its word labels
        private static TMP_Text[] _keyPool;
        private static int _keyShade = -1;                 // which key is on the strip: 1 with the one-engine shade, 0 without, -1 none yet
        private const int KeyWords = 5;

        // the mod is live (every patch in, not stood down) and this window has not stood itself down; nothing is patched for it, it is only reachable through its two buttons
        internal static bool Live => Switch.Live && _failures < MaxFailures;

        // A new world (and leaving one): nothing of the last world's window is kept.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Reset()
        {
            _failures = 0; _hasRoot = false; _root = default(UIPanelBuilder); _built = false; _wantId = null; _mph = 30; _follow = true; _model = null;
            for (int i = 0; i < Slots; i++) { PickId[i] = null; Res[i] = null; Name[i] = null; WhyNot[i] = null; Graphics[i] = null; Pool[i] = null; }
            _legend = _readout = _points = _note = null; _key = null; _keyPool = null; _keyShade = -1; _help = null; _helpOpen = false;
            Roster.Clear(); Left.Clear(); ModelRoster.Clear(); LeftModels.Clear(); All.Clear();
            CurveRead.ResetWorld();
        }

        internal static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-curves-" + where, "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the performance curves window is off for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // Whether an engine gets the Fire tab's button: the mod live in this world, the window not stood down, and an engine a curve can be drawn for
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Offers(Car car) => Live && Cfg.Now.On && CurveRead.WhyNot(car) == null;

        // ---- opening ----

        // The Fire tab's button: the window opened on this engine (shown, never toggled)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Open(Car car)
        {
            try { if (Live) Show(car == null ? null : car.id); }
            catch (Exception e) { Failed("the performance curves button", e); }
        }

        // The Engine House's button: the window opened on the selected engine when it has a curve, else on the first
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void OpenSelected()
        {
            try
            {
                if (!Live) return;
                TrainController tc = TrainController.Shared;
                Car sel = (object)tc == null ? null : tc.SelectedCar;
                Show((object)sel != null && CurveRead.WhyNot(sel) == null ? sel.id : null);
            }
            catch (Exception e) { Failed("the performance curves button", e); }
        }

        // `WindowManager.Shared`, `HasDefinition`, `RegisterCustomWindow(CustomWindowDefinition)`, `ShowWindow(string)` (opens, never toggles) and `WindowConfig.Resizable`
        // `UIPanelBuilder.AddDropdown`, `AddSlider`, `HStack`, `VStack`, `AddLabel(string, Action<TMP_Text>)` (rich text: `<mark>`), the `Width` extension and `UIPanelBuilder.SetNeedsRebuild`; `TMP_Text` `fontSize`, `textWrappingMode`,
        // `overflowMode`, `alignment`, `raycastTarget`; `MaskableGraphic.OnPopulateMesh(VertexHelper)` with `VertexHelper.AddVert(Vector3, Color32, Vector4)` and `AddTriangle`; `LayoutElement`
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Show(string id)
        {
            WindowManager wm = WindowManager.Shared;
            if ((object)wm == null) return;
            _wantId = id; _follow = true;
            if (!wm.HasDefinition(Identifier))
            {
                _hasRoot = false; _built = false;
                wm.RegisterCustomWindow(new CustomWindowDefinition
                {
                    Identifier = Identifier,
                    Title = "Performance curves",
                    Config = WindowConfig.Resizable(new Vector2Int(1320, 780), new Vector2Int(760, 520), new Vector2Int(2200, 1300)),
                    BuilderAction = Build,
                });
            }
            else if (_hasRoot) AskRoot();   // built before: the engines are read again and the pick moves, in place
            wm.ShowWindow(Identifier);
        }

        // The game calls this at the window's first show in a world, and again at each rebuild of its root panel (Stale), inside its own UI code where nothing catches.
        private static void Build(UIPanelBuilder builder)
        {
            try
            {
                Forget();
                Watch(builder);
                if (Live) Body(builder);
                else builder.AddLabel("The performance curves are off after errors. See Player.log.");
            }
            catch (Exception e) { Failed("the performance curves window", e); }
        }

        // The settings in force are watched on the root panel (the Engine House's way): a change builds the window again, which works the curves again.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Watch(UIPanelBuilder root)
        {
            _root = root; _hasRoot = true;
            IDisposable cfg = World.ObserveCfg(StaleNow);
            if (cfg != null) root.AddObserver(cfg);
        }

        internal static void Stale()
        {
            try { if (_hasRoot) AskRoot(); }
            catch (Exception e) { _hasRoot = false; Failed("the performance curves rebuild", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AskRoot() => _root.SetNeedsRebuild();

        private static void Forget()
        {
            for (int i = 0; i < Panels; i++) { Graphics[i] = null; Pool[i] = null; Column[i] = null; }
            _legend = _readout = _points = _note = null; _built = false; _key = null; _keyPool = null; _keyShade = -1; _help = null;
        }

        // ---- the body ----

        private static void Body(UIPanelBuilder b)
        {
            Cfg c = Cfg.Now;
            if (!c.On) { b.AddLabel("Realistic Steam and Fuel Use is off in this world."); b.AddExpandingVerticalSpacer(); return; }
            CurveRead.Roster(Roster, Left);
            CurveRead.Models(ModelRoster, LeftModels);
            All.Clear(); All.AddRange(Roster);
            if (Roster.Count > 0 && ModelRoster.Count > 0) All.Add(null);   // the separator, only when there are engines of the player's above it
            All.AddRange(ModelRoster);
            if (Roster.Count + ModelRoster.Count == 0)
            {
                b.AddLabel("No steam engine or diesel to show.");
                b.AddExpandingVerticalSpacer();
                return;
            }
            Resolve();
            var names = new List<string>(All.Count + 1);
            for (int i = 0; i < All.Count; i++) names.Add(All[i] == null ? Separator : All[i].Label);
            var namesNone = new List<string>(All.Count + 1) { "None" };
            namesNone.AddRange(names);
            double top = 0.0;   // the slider reaches the highest top speed of any engine or model listed (the pick's own top speed is the graphs' axis; above an engine's top the readout says so)
            for (int i = 0; i < All.Count; i++) if (All[i] != null) top = Math.Max(top, All[i].Top);
            _sliderMax = Math.Max(10, (int)Math.Ceiling(top));
            if (_mph > _sliderMax) _mph = _sliderMax;
            _mphText = new string[_sliderMax + 1];
            for (int i = 0; i <= _sliderMax; i++) _mphText[i] = i + " mph";
            // the pickers: one per slot, its color beside it
            b.HStack(row =>
            {
                for (int s = 0; s < Slots; s++)
                {
                    int slot = s;
                    row.AddLabel("<mark=#" + CurvePlot.EngineHex[slot] + ">   </mark>").Width(26f);
                    int at = IndexOf(PickId[slot]);
                    if (slot == 0) row.AddDropdown(names, Math.Max(0, at), i => Picked(0, i)).Width(250f);
                    else row.AddDropdown(namesNone, at + 1, i => Picked(slot, i - 1)).Width(250f);
                    row.Spacer(10f);
                }
                row.Spacer();
                row.AddButtonCompact("?", ToggleHelp).Width(34f).Tooltip("Help", "How to read the graphs.");
            });
            _help = Text(b.AddLabel(HelpText));
            if ((object)_help != null) _help.gameObject.SetActive(_helpOpen);
            _legend = Text(b.AddLabel(""));
            Work();
            // the three graphs side by side, each a title, the plot with its tick labels
            var columns = Column;
            RectTransform strip = b.HStack(row =>
            {
                for (int k = 0; k < Panels; k++)
                {
                    int panel = k;
                    var pool = new RectTransform[PoolPerPanel];
                    columns[panel] = row.VStack(col =>
                    {
                        Title[panel] = Text(col.AddLabel(CurvePlot.TitleOf(panel)));   // the units' words go in at each Apply
                        for (int i = 0; i < PoolPerPanel; i++) pool[i] = col.AddLabel("", TickStyle);
                    });
                    var fit = columns[panel].gameObject.AddComponent<LayoutElement>();
                    fit.flexibleWidth = 10000f; fit.flexibleHeight = 10000f; fit.minWidth = 240f; fit.minHeight = 240f;
                    Pool[panel] = new TMP_Text[PoolPerPanel];
                    Graphics[panel] = Plot(columns[panel], pool, Pool[panel]);
                }
            });
            var stripFit = strip.gameObject.AddComponent<LayoutElement>();
            stripFit.flexibleWidth = 10000f; stripFit.flexibleHeight = 10000f; stripFit.minHeight = 260f;
            var keyLabels = new RectTransform[KeyWords];
            RectTransform keyRow = b.HStack(row => { for (int i = 0; i < KeyWords; i++) keyLabels[i] = row.AddLabel("", TickStyle); });
            var keyFit = keyRow.gameObject.AddComponent<LayoutElement>();
            keyFit.minHeight = 24f; keyFit.preferredHeight = 24f; keyFit.flexibleWidth = 10000f;
            _keyPool = new TMP_Text[KeyWords];
            _key = KeyArea(keyRow, keyLabels, _keyPool);
            b.HStack(row =>
            {
                row.AddLabel("Read at").Width(70f);
                row.AddSlider(() => _mph, () => _mphText[Math.Max(0, Math.Min(_mphText.Length - 1, _mph))], v => Moved((int)Math.Round(v)), 0f, _sliderMax, true).Width(420f);
                row.Spacer(14f);
                // `UIPanelBuilder.AddToggle(Func<bool>, Action<bool>)` (its updater sets the box without notice, so only a click calls the action) and `Car.velocity`, read on the first box's `BaseLocomotive` (`TrainController.TryGetCarForId`, else `SelectedCar`)
                row.AddToggle(() => _follow, on => { _follow = on; if (on) FollowStep(); }).Tooltip("Follow", "The slider follows the speed of the engine in the first box. Moving the slider turns this off.");
                row.AddLabel("Follow").Width(60f).Tooltip("Follow", "The slider follows the speed of the engine in the first box. Moving the slider turns this off.");
                row.Spacer();
            });
            _readout = Text(b.AddLabel(""));
            _points = Text(b.AddLabel(""));
            _note = Text(b.AddLabel(""));
            _built = true;
            MarkTicker();
            try { FollowRead(); } catch (Exception e) { Failed("the performance curves follow", e); }
            Apply();
        }

        // The first graph's graphic is the window's clock (PlotGraphic.Update, about 4 a second); it is part of the window, so it is gone with it and idle while the window is closed
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void MarkTicker()
        {
            if ((object)Graphics[0] != null) Graphics[0].Ticker = true;
        }

        // Follow: the slider goes to the first box's engine's speed (the selected engine's when the box holds none) (the mod's own mph conversion, rounded to the slider's whole steps), through the same Apply a drag ends in; no engine selected: where it is
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void FollowStep()
        {
            try
            {
                if (!_built) return;
                bool moved = FollowRead();
                UnitSet u = Units.Now;
                if (!ReferenceEquals(u, _unitsSeen)) { _unitsSeen = u; Work(); moved = true; }   // the units changed (the setting, or the translation mod's file): the curves are worked in the new ones
                if (moved) Apply();
            }
            catch (Exception e) { Failed("the performance curves follow", e); }
        }

        // The car Follow reads: the engine in the first box (the one graphed first; its own speed is its train's, in a multiple-unit set too: every car of a set gets the set's speed,
        // PGSIntegrationSet.PositionCarsFromPGS). With no engine in the box, or a library model there (no car), the selected car, as before 1.9.12.
        private static Car FollowCar(TrainController tc)
        {
            string id = PickId[0];
            Car car;
            if (id != null && tc.TryGetCarForId(id, out car) && (object)car != null) return car;
            return tc.SelectedCar;
        }

        // True when the slider's value changed
        private static bool FollowRead()
        {
            if (!_follow) return false;
            TrainController tc = TrainController.Shared;
            BaseLocomotive loco = (object)tc == null ? null : FollowCar(tc) as BaseLocomotive;
            if ((object)loco == null) return false;
            int now = Math.Max(0, Math.Min(_sliderMax, (int)Math.Round(Math.Abs(loco.velocity) * 2.23694)));
            if (now == _mph) return false;
            _mph = now;
            return true;
        }

        private static void TickStyle(TMP_Text t)
        {
            t.fontSize = 11f;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
        }

        private static readonly TMP_Text[] Title = new TMP_Text[Panels];
        private static UnitSet _unitsSeen;

        private static TMP_Text Text(RectTransform r) => r.GetComponent<TMP_Text>();

        // One panel's plot: an area under the title with room left of it for the y tick labels and under it for the x ones, the graphic filling the area, the pool's labels moved onto it
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PlotGraphic Plot(RectTransform column, RectTransform[] labels, TMP_Text[] pool)
        {
            var host = new GameObject("curves-plot", typeof(RectTransform));
            host.transform.SetParent(column, false);
            var fit = host.AddComponent<LayoutElement>();
            fit.flexibleWidth = 10000f; fit.flexibleHeight = 10000f; fit.minHeight = 200f; fit.minWidth = 220f;
            var area = new GameObject("curves-area", typeof(RectTransform));
            RectTransform art = area.GetComponent<RectTransform>();
            art.SetParent(host.transform, false);
            art.anchorMin = Vector2.zero; art.anchorMax = Vector2.one;
            art.offsetMin = new Vector2(46f, 22f); art.offsetMax = new Vector2(-10f, -6f);
            PlotGraphic g = area.AddComponent<PlotGraphic>();
            g.raycastTarget = false;
            g.color = Color.white;
            for (int i = 0; i < labels.Length; i++)
            {
                RectTransform lr = labels[i];
                lr.SetParent(art, false);
                ContentSizeFitter fitter = lr.GetComponent<ContentSizeFitter>();   // a fitter on the label control would resize the label around its own preferred size: the size is set here
                if ((object)fitter != null) UnityEngine.Object.Destroy(fitter);
                lr.anchorMin = lr.anchorMax = Vector2.zero;
                lr.sizeDelta = new Vector2(60f, 14f);
                pool[i] = lr.GetComponent<TMP_Text>();
                lr.gameObject.SetActive(false);
            }
            return g;
        }

        // the legend strip: a graphic filling the row with the word labels moved onto it (placed in pixels from its left by CurvePlot.LegendLabels)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static LegendGraphic KeyArea(RectTransform row, RectTransform[] labels, TMP_Text[] pool)
        {
            var area = new GameObject("curves-key", typeof(RectTransform));
            RectTransform art = area.GetComponent<RectTransform>();
            art.SetParent(row, false);
            var fit = area.AddComponent<LayoutElement>();
            fit.ignoreLayout = true;
            art.anchorMin = Vector2.zero; art.anchorMax = Vector2.one; art.offsetMin = Vector2.zero; art.offsetMax = Vector2.zero;
            LegendGraphic g = area.AddComponent<LegendGraphic>();
            g.raycastTarget = false;
            g.color = Color.white;
            for (int i = 0; i < labels.Length; i++)
            {
                RectTransform lr = labels[i];
                lr.SetParent(art, false);
                ContentSizeFitter fitter = lr.GetComponent<ContentSizeFitter>();
                if ((object)fitter != null) UnityEngine.Object.Destroy(fitter);
                LayoutElement le = lr.GetComponent<LayoutElement>();
                if ((object)le != null) le.ignoreLayout = true;
                lr.anchorMin = lr.anchorMax = new Vector2(0f, 0.5f);
                lr.pivot = new Vector2(0f, 0.5f);
                lr.sizeDelta = new Vector2(320f, 16f);
                pool[i] = lr.GetComponent<TMP_Text>();
                lr.gameObject.SetActive(false);
            }
            return g;
        }

        // the key for the picks now: with one engine the shade is in it, with two or three it is not
        private static void ApplyKey()
        {
            if ((object)_key == null || _keyPool == null) return;
            int picked = 0;
            for (int s = 0; s < Slots; s++) if (Res[s] != null) picked++;
            int shade = picked < 2 ? 1 : 0;
            if (shade == _keyShade) return;
            _keyShade = shade;
            _key.Shade = shade == 1;
            _key.SetVerticesDirty();
            List<PlotLabel> labels = CurvePlot.LegendLabels(shade == 1);
            for (int i = 0; i < _keyPool.Length; i++)
            {
                TMP_Text t = _keyPool[i];
                if ((object)t == null) continue;
                if (i >= labels.Count) { t.gameObject.SetActive(false); continue; }
                t.text = labels[i].Text;
                ((RectTransform)t.transform).anchoredPosition = new Vector2((float)labels[i].Dx, 0f);
                t.gameObject.SetActive(true);
            }
        }

        // ---- the engines and the picks ----

        // the help panel, plain words (short, nothing the README does not also say)
        internal const string HelpText = "Bold is RFU pull: what the engine can keep up with. Thin is Vanilla pull: the game without RFU, with unlimited steam. Power has the same two lines.\n"
            + "Dashed is the pull the boiler can hold. A ring is where the boiler starts or stops limiting.\n"
            + "Slow, the push of the pistons caps the pull, and more steam would not help.\n"
            + "In the middle the fire and boiler cap it. They can't make steam fast enough.\n"
            + "Fast, steam can't get in and out of the cylinders quickly enough.\n"
            + "A diesel pulls hardest from a stand and fades as speed rises, because its power is fixed. Steam starts softer and holds on at speed.\n"
            + "An articulated shows its engine sets added together on one boiler. A compound's sets each pull at their own pressure.\n"
            + "Rim hp is the power at the wheels, pull times mph over 375.\n"
            + "Assumed is full pressure, a hot fire, a full glass and a dry rail.";

        // `UIPanelBuilder.AddButtonCompact(string, Action)` and the element's `Tooltip(string, string)`; the click shows or hides one label in place
        private static void ToggleHelp()
        {
            try
            {
                _helpOpen = !_helpOpen;
                if ((object)_help != null) _help.gameObject.SetActive(_helpOpen);
            }
            catch (Exception e) { Failed("the performance curves help", e); }
        }

        // the index of a pick key in the pickers' list (the separator is never one), or -1
        private static int IndexOf(string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < All.Count; i++) if (All[i] != null && All[i].Id == id) return i;
            return -1;
        }

        // the picks after a read: an open on an engine puts it first; a pick whose engine has gone is dropped; the first slot is never empty (the selected engine, else the first)
        private static void Resolve()
        {
            if (_wantId != null && IndexOf(_wantId) >= 0) PickId[0] = _wantId;
            _wantId = null;
            for (int s = 0; s < Slots; s++) if (IndexOf(PickId[s]) < 0) PickId[s] = null;
            if (PickId[0] == null)
            {
                TrainController tc = TrainController.Shared;
                Car sel = (object)tc == null ? null : tc.SelectedCar;
                if (sel != null && IndexOf(sel.id) >= 0 && All[IndexOf(sel.id)].Why == null) PickId[0] = sel.id;
                else
                {
                    // the first with a curve (one listed with a reason is never the opening pick), else the first there is
                    for (int i = 0; i < All.Count && PickId[0] == null; i++) if (All[i] != null && All[i].Why == null) PickId[0] = All[i].Id;
                    if (PickId[0] == null) PickId[0] = Roster.Count > 0 ? Roster[0].Id : ModelRoster[0].Id;
                }
            }
        }

        // ---- the work ----

        private static void Picked(int slot, int index)
        {
            try
            {
                if (index >= 0 && index < All.Count && All[index] == null) { AskRoot(); return; }   // the separator is no engine: the window builds again so the picker shows the real pick
                PickId[slot] = index >= 0 && index < All.Count ? All[index].Id : null;
                Work(slot);   // only the picker that changed is worked again: one debug line a curve worked
                Apply();
            }
            catch (Exception e) { Failed("the performance curves pick", e); }
        }

        private static void Moved(int mph)
        {
            try
            {
                int to = Math.Max(0, Math.Min(_sliderMax, mph));
                if (to != _mph) _follow = false;   // a drag (the follow itself sets _mph and calls Apply, never this)
                _mph = to;
                Apply();
            }
            catch (Exception e) { Failed("the performance curves slider", e); }
        }

        // The curves of the engines picked, from the live objects, and the model of the three graphs. Once a pick, an open or a settings change: `only` is the one picker that changed (the others keep
        // the curve they have), or -1 for all of them.
        private static void Work(int only = -1)
        {
            for (int s = 0; s < Slots; s++)
            {
                if (only >= 0 && s != only) continue;
                Res[s] = null; Name[s] = null; WhyNot[s] = null;
                int at = IndexOf(PickId[s]);
                if (at < 0) continue;
                CurveSubject sub = All[at];
                string why;
                Res[s] = sub.Def != null ? CurveRead.RunModel(sub, s, out why) : CurveRead.Run(sub.Loco, s, out why);
                Name[s] = sub.Name; WhyNot[s] = why;
            }
            var results = new List<CurveResult>(Slots);
            var slots = new List<int>(Slots);
            for (int s = 0; s < Slots; s++) if (Res[s] != null) { results.Add(Res[s]); slots.Add(s); }
            _model = results.Count > 0 ? CurvePlot.Model(results, slots) : null;
        }

        // The model onto the screen, in place: the graphics' triangles, the tick labels, the legend and the texts. Nothing is made here but strings.
        private static void Apply()
        {
            if (!_built) return;
            if (_model != null)
            {
                PlotPanel[] panels = _model.Panels;
                for (int k = 0; k < Panels; k++)
                {
                    if ((object)Column[k] != null) Column[k].gameObject.SetActive(panels[k].Has);
                    PlotGraphic g = Graphics[k];
                    if ((object)g == null) continue;
                    if ((object)Title[k] != null) Title[k].text = panels[k].Title;
                    g.Panel = panels[k]; g.Cursor = _mph;
                    g.SetVerticesDirty();
                    Labels(k, panels[k]);
                }
            }
            var sb = new System.Text.StringBuilder();
            var rd = new System.Text.StringBuilder();
            var pt = new System.Text.StringBuilder();
            for (int s = 0; s < Slots; s++)
            {
                if (Name[s] == null) continue;
                if (sb.Length > 0) sb.Append("     ");
                sb.Append("<mark=#").Append(CurvePlot.EngineHex[s]).Append(">   </mark> ").Append(Name[s]);
                if (Res[s] == null) { rd.AppendLine(Name[s] + ". " + CurveRead.Reason(WhyNot[s])); continue; }
                rd.AppendLine(CurvePlot.Readout(Res[s], Name[s], _mph));
                pt.AppendLine(CurvePlot.Points(Res[s], Name[s]));
            }
            ApplyKey();
            if ((object)_legend != null) _legend.text = sb.ToString();
            if ((object)_readout != null) _readout.text = rd.ToString().TrimEnd();
            if ((object)_points != null) _points.text = pt.ToString().TrimEnd();
            if ((object)_note != null) _note.text = CurvePlot.Assumed(Cfg.Now.Honest, AnyOf(false), AnyOf(true));
        }

        private static bool AnyOf(bool diesel)
        {
            for (int s = 0; s < Slots; s++) if (Res[s] != null && Res[s].Diesel == diesel) return true;
            return false;
        }

        // a panel's tick labels onto its pool: placed by fraction of the plot area, so a resize needs no work here
        private static void Labels(int k, PlotPanel p)
        {
            TMP_Text[] pool = Pool[k];
            if (pool == null) return;
            List<PlotLabel> labels = p.Labels();
            for (int i = 0; i < pool.Length; i++)
            {
                TMP_Text t = pool[i];
                if ((object)t == null) continue;
                if (i >= labels.Count) { t.gameObject.SetActive(false); continue; }
                PlotLabel l = labels[i];
                t.text = l.Text;
                var rt = (RectTransform)t.transform;
                rt.anchorMin = rt.anchorMax = new Vector2((float)l.Fx, (float)l.Fy);
                rt.pivot = new Vector2(l.Ax * 0.5f, l.Ay * 0.5f);
                rt.anchoredPosition = new Vector2(l.Ax == 2 ? -4f : 0f, l.Ay == 2 ? -3f : 0f);
                t.alignment = l.Ax == 2 ? TextAlignmentOptions.MidlineRight : (l.Ax == 1 ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft);
                t.gameObject.SetActive(true);
            }
        }
    }

    // One panel's graphic: the triangles src/CurvePlot.cs builds for the area's size, copied into the UI's mesh (UGUI's own material, the vertex colors as given). It is a plain MonoBehaviour of
    // this mod's, added to the area at run time, so it is only named from NoInlining methods in the window's own try.
    internal sealed class PlotGraphic : MaskableGraphic
    {
        internal PlotPanel Panel;
        internal double Cursor = double.NaN;
        internal bool Ticker;                 // the first graph's graphic runs the window's Follow
        private float _next;

        private void Update()
        {
            if (!Ticker) return;
            float t = Time.unscaledTime;
            if (t < _next) return;
            _next = t + 0.25f;
            CurveWindow.FollowStep();
        }
        private readonly PlotMesh _mesh = new PlotMesh();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            try
            {
                Rect r = rectTransform.rect;
                CurvePlot.Build(Panel, r.width, r.height, Cursor, _mesh);
                for (int i = 0; i < _mesh.Count; i++)
                {
                    uint c = _mesh.C[i];
                    vh.AddVert(new Vector3(r.xMin + _mesh.X[i], r.yMin + _mesh.Y[i], 0f), new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24)), Vector4.zero);
                }
                for (int i = 0; i + 2 < _mesh.T.Count; i += 3) vh.AddTriangle(_mesh.T[i], _mesh.T[i + 1], _mesh.T[i + 2]);
            }
            catch (Exception e) { CurveWindow.Failed("the performance curves drawing", e); vh.Clear(); }
        }
    }

    // The legend strip's graphic: the samples src/CurvePlot.cs builds for the strip's size (the line styles and the ring), in the same UI mesh as a plot's. Like PlotGraphic, only named from NoInlining methods in the window's own try.
    internal sealed class LegendGraphic : MaskableGraphic
    {
        internal bool Shade;
        private readonly PlotMesh _mesh = new PlotMesh();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            try
            {
                Rect r = rectTransform.rect;
                CurvePlot.LegendBuild(r.width, r.height, Shade, _mesh);
                for (int i = 0; i < _mesh.Count; i++)
                {
                    uint c = _mesh.C[i];
                    vh.AddVert(new Vector3(r.xMin + _mesh.X[i], r.yMin + _mesh.Y[i], 0f), new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24)), Vector4.zero);
                }
                for (int i = 0; i + 2 < _mesh.T.Count; i += 3) vh.AddTriangle(_mesh.T[i], _mesh.T[i + 1], _mesh.T[i + 2]);
            }
            catch (Exception e) { CurveWindow.Failed("the performance curves legend", e); vh.Clear(); }
        }
    }
}
