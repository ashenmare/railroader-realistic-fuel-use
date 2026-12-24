using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game.State;
using Model;
using Model.AI;
using Model.Definition;
using Model.Definition.Data;
using Model.Ops;
using Model.Physics;
using TMPro;
using UI.Builder;
using UnityEngine;

namespace RealisticFuelUse
{
    // the Engine House's reader: the game's engines into the sheet's rows (src/House.cs: HouseRow, HouseSheet), once
    // when the window is built and once a second while it is open; never while it is closed. Every figure is the Fire and Engine
    // tabs' own (Steam.Look, Steam.Outlook, the record's one-hour window, State's reads): no second formula. A row object is made
    // once per engine and filled again each read, so a read makes nothing of its own, the game's own reads aside.
    internal static class HouseReader
    {
        internal static HouseSheet Sheet = new HouseSheet();
        private static readonly Dictionary<string, HouseRow> ById = new Dictionary<string, HouseRow>();

        // A new world: no row, selection or order of the last one is kept.
        internal static void Reset()
        {
            ById.Clear();
            Sheet = new HouseSheet();
        }

        // The rows as the game has its engines now: the roster's own list (every car that is a locomotive and not in bardo), less the
        // ones the mod has no fire or engine for (CarUi.TabKind: a slug, another mod's prime mover without horsepower).
        // The game's car list is a List<Car> behind an interface: walked by index, since a foreach
        // over the interface boxes the list's enumerator on every read (40 bytes). Another kind of collection (a game
        // update): the foreach, which costs that and still works.
        // the engine roster lists `TrainController.Shared.Cars` that are `BaseLocomotive` and not `IsInBardo`
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Sync(HouseSheet sheet)
        {
            List<HouseRow> rows = sheet.Rows;
            for (int i = 0; i < rows.Count; i++) rows[i].Seen = false;
            Cfg c = Cfg.Now;
            sheet.Fire = c.Fire;
            TrainController tc = TrainController.Shared;
            if ((object)tc != null)
            {
                IReadOnlyCollection<Car> cars = tc.Cars;
                List<Car> list = cars as List<Car>;
                if (list != null) for (int i = 0; i < list.Count; i++) Meet(sheet, list[i], c);
                else if (cars != null) foreach (Car car in cars) Meet(sheet, car, c);
            }
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                HouseRow gone = rows[i];
                if (gone.Seen) continue;
                HouseRow held;
                if (ById.TryGetValue(gone.Id, out held) && ReferenceEquals(held, gone)) ById.Remove(gone.Id);
                rows.RemoveAt(i);
            }
        }

        // one car of the game's list: its row found or made, and filled
        private static void Meet(HouseSheet sheet, Car car, Cfg c)
        {
            BaseLocomotive loco = car as BaseLocomotive;
            if ((object)loco == null || car.IsInBardo) return;
            int kind = CarUi.TabKind(car);
            if (kind != 1 && kind != 2) return;
            HouseRow r;
            if (!ById.TryGetValue(car.id, out r) || !ReferenceEquals(r.Car, car))
            {
                r = new HouseRow { Id = car.id, Car = car, Steam = kind == 1 };
                ById[car.id] = r;
                sheet.Rows.Add(r);
            }
            r.Seen = true;
            Fill(r, loco, c);
        }

        private const int MayEvery = 10;

        private static void Fill(HouseRow r, BaseLocomotive loco, Cfg c)
        {
            r.Name = loco.DisplayName ?? "";
            r.Sort = loco.SortName ?? r.Name;
            // the roster's own crew label, its three parts; the multiple-unit switch is the game's own key
            // (BaseLocomotive.IsMuEnabled is internal and reads this key)
            // `AutoEngineerPersistence(KeyValueObject).Orders.Enabled`, the Mu control's key, `Car.TryGetTrainName(out string)`, `DisplayName`, `SortName`
            r.Ae = new AutoEngineerPersistence(loco.KeyValueObject).Orders.Enabled;
            r.Mu = loco.KeyValueObject[Steam.MuKey].BoolValue;
            r.Moving = Math.Abs(loco.velocity) * 2.23694 > Move.MovingMph;   // the same moving test as the steam model's
            string train;
            r.Train = loco.TryGetTrainName(out train) ? train : null;
            r.On = c.On; r.Fire = c.Fire;
            if (!c.On) return;
            // The host may change anything. A client's answer is the game's own check, which builds a message each call: asked at a
            // row's first read as a client and every tenth read after (ten seconds), not every second. It only mutes the
            // row's auto start-stop box: a click and a bulk action ask again themselves.
            if (StateManager.IsHost) { r.May = true; r.MayReads = 0; }
            else if (r.MayReads++ % MayEvery == 0) r.May = Control.MayChange(loco);
            if (r.Steam) FillSteam(r, (SteamLocomotive)loco, c); else FillDiesel(r, (DieselLocomotive)loco);
        }

        // As the Fire tab and the feed read a steam engine (CarUi.SteamFuelText, BoilerText, RelightText, SteamText, GlassText;
        // FeedReader.SteamEntry): the host's own boiler and rates, a client's from the host's writes.
        private static void FillSteam(HouseRow r, SteamLocomotive loco, Cfg c)
        {
            Steam.Look(loco, out BoilerState s, out double p, out double pmax, out double u, out bool can, out Rec rec);
            Car fuel = Reflect.FuelCar(loco);
            r.Tender = (object)fuel != null;
            if (r.Tender)
            {
                string coalId = loco.LocoDefinition.FuelLoadId;
                if (!ReferenceEquals(fuel, r.FuelCar))
                {
                    r.FuelCar = fuel;
                    r.FuelSlot = Steam.SlotFor(fuel, coalId); r.WaterSlot = Steam.SlotFor(fuel, "rr/water");
                    r.FuelCap = Capacity(fuel, r.FuelSlot, coalId) * (rec.OilCe > 0 ? rec.OilCe : 1.0); r.WaterCap = Capacity(fuel, r.WaterSlot, "rr/water");
                }
                // by slot, as the once-a-second step reads the tender (Steam.LoadAt): the game's by-name read builds a key string each call
                r.Fuel = Steam.LoadAt(fuel, coalId, r.FuelSlot, out int _);
                r.Water = Steam.LoadAt(fuel, "rr/water", r.WaterSlot, out int _);
                if (rec.OilCe > 0) r.Fuel *= rec.OilCe;   // Lb of coal as fired, as the rates are (House shows gallons by OilCe)
            }
            else { r.FuelCar = null; r.Fuel = 0; r.Water = 0; r.FuelCap = double.NaN; r.WaterCap = double.NaN; }
            r.OilCe = rec.OilCe;
            double ac, aw;
            r.HaveAvg = rec.Roll.Rate(out ac, out aw);   // this computer's one-hour window (Steam.Tick feeds it on the host and on a client alike)
            r.AvgFuel = ac; r.AvgWater = aw;
            double rc = 0, rw = 0;
            r.HaveRecent = r.HaveAvg && rec.Roll.Recent(out rc, out rw);
            r.RecentFuel = r.HaveRecent ? rc : 0.0; r.RecentWater = r.HaveRecent ? rw : 0.0;
            r.Mode = (int)s.Mode; r.Psi = p; r.Pmax = pmax; r.CanMove = can;
            r.BedLeft = c.Fire && s.Mode == FireMode.Out && s.M > 0 ? Balance.BedLeft(s) : double.NaN;
            if (!c.Fire)
            {
                r.RatesFor = null; r.IdleCoal = double.NaN; r.IdleWater = double.NaN; r.BankCoal = double.NaN; r.IdleBed = double.NaN; r.Bed = double.NaN;
                r.Glass = false; r.Borrowed = 0; r.Using = 0; r.Making = 0; r.RelightCoal = 0; r.RelightHours = 0; r.Daily = false; r.Wake = double.NaN; r.WakeLack = House.LackNone; r.Missed = double.NaN;
                return;
            }
            Steam.Outlook(s, can, rec, p, u, out bool _, out double _, out double _, out double relightCoal, out double relightHours);
            r.RelightCoal = relightCoal; r.RelightHours = relightHours;
            // for the run time estimate: the boiler's standing rates, worked again only for another boiler or other settings
            Boiler b = rec.B;
            if (!ReferenceEquals(b, r.RatesFor) || !ReferenceEquals(b.Tune, r.RatesTune) || r.RatesAir != b.AirKey)
            {
                r.RatesFor = b; r.RatesTune = b.Tune; r.RatesAir = b.AirKey;
                House.Standing(b, FireMode.Hot, out double idleCoal, out double idleWater);
                House.Standing(b, FireMode.Banked, out double bankCoal, out double _);
                r.IdleCoal = idleCoal; r.IdleWater = idleWater; r.BankCoal = bankCoal; r.IdleBed = House.StandingBed(b, idleCoal);
            }
            r.Bed = double.IsNaN(s.M) ? double.NaN : s.M * b.Grate;
            r.Glass = State.ReadGlass(loco.KeyValueObject);
            r.Borrowed = s.Borrowed(rec.B);
            if (StateManager.IsHost) { r.Using = rec.DrawSteam; r.Making = rec.DrawMaking; }
            else { State.ReadDraw(loco.KeyValueObject, out double _, out double _, out double _, out double us, out double mk); r.Using = us; r.Making = mk; }
            r.Wake = State.ReadWake(loco.KeyValueObject, out int lack);
            r.WakeLack = lack;
            r.Daily = State.ReadDaily(loco.KeyValueObject);
            r.Missed = rec.Missed;   // this computer's own memory of the session (the host drops a stale wake up; a client has none)
        }

        // As the Engine tab reads a diesel (CarUi.BuildDiesel, DieselFuelText).
        private static void FillDiesel(HouseRow r, DieselLocomotive loco)
        {
            State.ReadDiesel(loco.KeyValueObject, out bool off, out bool byAuto, out bool autoOn);
            r.Off = off || Diesel.RtbStopped(loco); r.ByAuto = byAuto; r.AutoOn = autoOn;
            string id = loco.DefinitionInfo.Definition is LocomotiveDefinition ld ? ld.FuelLoadId : "rr/diesel-fuel";
            if (!ReferenceEquals(loco, r.FuelCar)) { r.FuelCar = loco; r.FuelSlot = Steam.SlotFor(loco, id); r.FuelCap = Capacity(loco, r.FuelSlot, id); }
            r.Fuel = Steam.LoadAt(loco, id, r.FuelSlot, out int _);
            Rec rec = Steam.Find(loco);
            double a = 0, unused = 0;
            r.HaveAvg = rec != null && rec.Roll.Rate(out a, out unused);
            r.AvgFuel = a;
            double ra = 0, ru = 0;
            r.HaveRecent = r.HaveAvg && rec.Roll.Recent(out ra, out ru);
            r.RecentFuel = r.HaveRecent ? ra : 0.0;
            // for the run time estimate: the idle burn, where the mod charges this engine's fuel (Diesel.Tick: Diesel fuel
            // rates on and the game's own prime mover; another mod's charges its own)
            r.IdleGph = rec != null && Cfg.Now.Diesel && loco.primeMover is DieselPrimeMover ? Burn.DieselIdleGph(rec.MaxHp, rec.Era567) : double.NaN;
        }

        // What a full slot holds, the game's own figure (FeedReader.CapacityOf's call); not a number when the car has no slot
        // for the load. Read once per fuel car, not per refresh: a car's slots don't change.
        private static double Capacity(Car car, int slot, string loadId)
        {
            List<LoadSlot> slots = car.Definition.LoadSlots;
            if (slot < 0 || slots == null || slot >= slots.Count) return double.NaN;
            return slots[slot].CalculateMaximumCapacity(loadId, car);
        }

        // A bulk action (and the wake up control): the code to every row that takes it (House.Takes: ticked, shown, the right kind
        // of engine), through the Fire and Engine tabs' own request path (Control.Ask: the host applies, a client asks the host).
        // An engine this player may not change is skipped and counted, not asked.
        // The rows are read again first (Sync) and one not met by that read is skipped: an engine sold or removed since the last
        // refresh is a destroyed object that a reference test still passes.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Bulk(HouseSheet sheet, int code, out int sent, out int refused)
        {
            sent = 0; refused = 0;
            Sync(sheet);
            for (int i = 0; i < sheet.View.Count; i++)
            {
                HouseRow r = sheet.View[i];
                if (!r.Seen || !House.Takes(r, code)) continue;
                BaseLocomotive loco = r.Car as BaseLocomotive;
                if ((object)loco == null) continue;
                if (!Control.MayChange(loco)) { refused++; continue; }
                Control.Ask(loco, code);
                sent++;
            }
        }

        // One row's every day box: its two codes through the same request path. False: not this player's to change.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool FlipDaily(HouseRow r)
        {
            BaseLocomotive loco = r.Car as BaseLocomotive;
            if (!r.Seen || (object)loco == null) return false;
            if (!Control.MayChange(loco)) return false;
            Control.Ask(loco, r.Daily ? House.DailyOff : House.DailyOn);
            return true;
        }

        // One row's auto start-stop box: the Engine tab's own two codes. False: not this player's to change.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool FlipAuto(HouseRow r)
        {
            BaseLocomotive loco = r.Car as BaseLocomotive;
            if (!r.Seen || (object)loco == null || !Control.MayChange(loco)) return false;
            Control.Ask(loco, r.AutoOn ? Requests.AutoOff : Requests.AutoOn);
            return true;
        }
    }

    // The Unity side of the Engines tab's table: the game's own table cells, made once for a shape and then only written to. The
    // sheet says which texts changed; this puts each on its cell (TableCell.text). The cells are made again (the game's AddTable)
    // only when the count of rows shown or the columns change; a sort, a tick, a filter that keeps the count and every refresh
    // write texts and nothing else, so no cell is configured twice (TableCell.SetBorders fades a border each time it runs).
    // tools/housegate has no Unity: it drives HouseReader and the sheet; what is here only the game can show.
    internal static class HouseTable
    {
        // `UIPanelBuilder._container` (private RectTransform): where AddTable puts the table it makes, as its next child
        private static readonly FieldInfo ContainerField = typeof(UIPanelBuilder).GetField("_container", BindingFlags.Instance | BindingFlags.NonPublic);
        internal static bool Usable => ContainerField != null && ContainerField.FieldType == typeof(RectTransform);

        private static TableCell[][] _cells;
        private static UIPanelBuilder _panel;
        private static bool _hasPanel;
        private static readonly Action<int, int, string> PutCell = Put;
        private const float RowHeight = 26f;

        internal static void Reset() { _cells = null; _hasPanel = false; _panel = default(UIPanelBuilder); }

        // the window is being built again: the old cells are going
        internal static void Forget() { _cells = null; _hasPanel = false; }

        // Builds the table into `b` (the scroll view's own panel, which a shape change rebuilds alone): one read, the order, the
        // cells with their first texts, then the cells found by the names the game's TableBuilder gives them ("row-cell").
        // `UIPanelBuilder.AddTable`, `TableRow`, `TableCellEntry`, `TableBuilderConfig`, `TableCell.text` and the cell names
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Build(UIPanelBuilder b)
        {
            _cells = null;
            _panel = b; _hasPanel = true;
            HouseSheet sheet = HouseReader.Sheet;
            HouseReader.Sync(sheet);
            sheet.Arrange();
            sheet.Bound();
            sheet.Refresh(null);   // every text worked out, to make the cells with
            int lines = sheet.Lines + 1, cols = sheet.Cols.Length;
            var config = new TableBuilderConfig
            {
                TextOverflowMode = TextOverflowModes.Ellipsis,   // the game's own Load Inventory table's style
                TextWrappingMode = TextWrappingModes.NoWrap,
                TextMargin = new Vector4(4f, 0f, 4f, 0f),
                BorderOpacity = 0.3f,
            };
            var widths = new List<float>(cols);
            for (int c = 0; c < cols; c++) widths.Add(House.Widths[sheet.Cols[c]]);
            var rows = new List<TableRow>(lines);
            for (int line = 0; line < lines; line++)
            {
                var cells = new List<TableCellEntry>(cols);
                for (int c = 0; c < cols; c++)
                {
                    int col = sheet.Cols[c];
                    bool click = line == 0 || col == House.ColSelect || col == House.ColEngine || col == House.ColAuto || col == House.ColWake;
                    TableCellAlign align = col == House.ColSelect || col == House.ColAuto ? TableCellAlign.Center : TableCellAlign.Left;
                    cells.Add(new TableCellEntry(sheet.TextAt(line, c), 1, (byte)(line == 0 ? TableCellBorder.B : 0), line == 0, click ? ClickFor(line, c) : null, align));
                }
                rows.Add(new TableRow(cells, RowHeight));
            }
            var container = ContainerField.GetValue(b) as RectTransform;
            if ((object)container == null) throw new InvalidOperationException("the table's panel has no container");
            int at = container.childCount;
            b.AddTable(rows, widths, config);
            GameObject table = at < container.childCount ? container.GetChild(at).gameObject : null;
            if ((object)table == null) throw new InvalidOperationException("the table wasn't added where expected");
            var made = new TableCell[lines][];
            for (int line = 0; line < lines; line++) made[line] = new TableCell[cols];
            foreach (TableCell cell in table.GetComponentsInChildren<TableCell>(true))
            {
                string[] ij = cell.name.Split('-');
                int i, j;
                if (ij.Length == 2 && int.TryParse(ij[0], out i) && int.TryParse(ij[1], out j) && i >= 0 && i < lines && j >= 0 && j < cols) made[i][j] = cell;
            }
            for (int c = 0; c < cols; c++)
            {
                string tip = House.Tip(sheet.Cols[c]);
                if (tip != null && made[0][c] != null && made[0][c].transform is RectTransform rt) rt.Tooltip(House.Title(sheet.Cols[c], sheet.Filter), tip);
            }
            // A Run time cell says on hover when its figure is the last five minutes' rate (asked only then; empty otherwise)
            for (int c = 0; c < cols; c++)
            {
                if (sheet.Cols[c] != House.ColRun) continue;
                for (int line = 1; line < lines; line++)
                {
                    int ln = line;
                    if (made[ln][c] != null && made[ln][c].transform is RectTransform cell)
                        cell.Tooltip(() => RunTip(ln));
                }
            }
            // A Wake up cell with the every day box says on hover what the box does (asked only then; empty otherwise)
            for (int c = 0; c < cols; c++)
            {
                if (sheet.Cols[c] != House.ColWake) continue;
                for (int line = 1; line < lines; line++)
                {
                    int ln = line;
                    if (made[ln][c] != null && made[ln][c].transform is RectTransform cell)
                        cell.Tooltip(() => DailyTip(ln));
                }
            }
            _cells = made;
        }

        private static TooltipInfo DailyTip(int line)
        {
            HouseSheet sheet = HouseReader.Sheet;
            bool box = line >= 1 && line <= sheet.View.Count && House.HasDailyBox(sheet.View[line - 1]);
            return box ? new TooltipInfo(House.DailyTitle, House.DailyTip) : TooltipInfo.Empty;
        }

        // the row on line `line` now (the order can change between builds), its note or nothing
        private static TooltipInfo RunTip(int line)
        {
            HouseSheet sheet = HouseReader.Sheet;
            string tip = line >= 1 && line <= sheet.View.Count ? House.RunTip(sheet.View[line - 1]) : null;
            return tip == null ? TooltipInfo.Empty : new TooltipInfo("Run time", tip);
        }

        private static Action ClickFor(int line, int c) => () => HouseWindow.Clicked(line, c);

        private static void Put(int line, int c, string text)
        {
            TableCell[][] cells = _cells;
            if (cells == null || line >= cells.Length || c >= cells[line].Length) return;
            TableCell cell = cells[line][c];
            if (cell != null && cell.text != null) cell.text.text = text;
        }

        // Once a second while the window is open (the status line's own periodic update calls it), and after a click: one read;
        // then the cells made again if the shape changed, else only the texts that changed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Tick()
        {
            if (!_hasPanel || _cells == null) return;
            HouseSheet sheet = HouseReader.Sheet;
            HouseReader.Sync(sheet);
            if (sheet.Arrange()) { _panel.Rebuild(); return; }
            sheet.Refresh(PutCell);
        }
    }
}
