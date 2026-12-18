using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RealisticFuelUse
{
    // PERFORMANCE CURVES, the drawing half that needs no game: the three graphs as data (axes, ticks, lines, bands), the triangles that draw them at a pixel size, and the
    // texts under them. src/CurveWindow.cs only copies this file's triangles into a UI graphic and puts its labels on the screen, so what is checked offline (tests/CurveCheck.cs)
    // is the picture's geometry; whether the game shows it, and how it looks there, only the game can show. Compiles with Curves.cs and Logic.cs alone.
    //
    // THE LINES (one color per engine, one style per meaning; the same in every panel):
    //   Pull ... Available (bold, worded "RFU pull": what the engine can keep up with under this mod): the pull the engine can deliver, the least of the cylinders, the boiler and the rail. Game (thin, worded "Vanilla pull": the game alone, unlimited steam): the game's own pull at full regulator, CurveRow.VanillaPull (no table of this mod's, the game's own piston factor and cylinder count). Boiler (dashed): the
    //            pull the boiler can hold at full regulator (the cutoff shortened until the steam is its most); it is far above the chart at low speed, where the clip takes it off the top.
    //   Power .. Available and Game, rim hp (pull x mph / 375), worded "RFU power" and "Vanilla power".
    //   Steam .. the steam drawn at the available pull (medium), and the boiler's most as a flat dashed line.
//   Fuel ... (a diesel's panel, shown only when a diesel is picked; the Steam panel is shown only when a steam engine is) the fuel an hour at full notch, gallons, as one medium line. A diesel has no
//            boiler line and no band; its thin pull line is the game's own maximum pull (DieselSimulation.CalculateMaxTractiveEffort) and its bold one the simulation's steady pull, held to the rail.
    // THE BAND: with ONE engine shown, a light shade in its color over the speeds where the boiler is what limits the pull (CurveRow.Limit is "boiler"). With two or three engines there is no shade (the
    // shades overlap into colors nobody can tell apart).
    // THE RINGS: an open circle in the engine's color on its bold curve (pull, power and steam) at the first speed the boiler limits and at the last, in any mode; a limit that holds from a stand
    // has no first ring, one that holds to the top speed has no last.
    // THE LEGEND: the line styles and the ring drawn as small samples in a strip under the graphs (LegendBuild, LegendLabels), in place of a line of text.
    internal enum PlotStyle { Bold, Thin, Medium, Dashed }

    internal sealed class PlotLine
    {
        internal int Slot;            // the picker the engine is in (0 to 2): its color
        internal PlotStyle Style;
        internal double[] X, Y;       // data coordinates; a NaN y breaks the line (no value at a stand)
    }

    internal struct PlotBand { internal int Slot; internal double X0, X1; }

    // a ring on a curve: the engine's color (Slot) and the point in data coordinates
    internal struct PlotRing { internal int Slot; internal double X, Y; }

    internal struct PlotLabel
    {
        internal string Text;
        internal double Fx, Fy;       // the place in the plot area, 0 to 1 from the left and from the bottom
        internal double Dx;           // pixels added to the place, right positive (the legend strip's labels are placed in pixels)
        internal int Ax, Ay;          // which part of the text sits at the place: Ax 0 left, 1 center, 2 right; Ay 0 bottom, 1 middle, 2 top
    }

    internal sealed class PlotPanel
    {
        internal string Title;
        internal double XMax, YMax;
        internal double[] XTicks, YTicks;
        internal string[] XText, YText;
        internal List<PlotLine> Lines = new List<PlotLine>();
        internal List<PlotBand> Bands = new List<PlotBand>();
        internal List<PlotRing> Rings = new List<PlotRing>();
        internal bool Has => Lines.Count > 0;   // a panel with no line (no steam engine picked, no diesel picked) is not shown

        // the tick labels as labels (a tick on the x axis under the plot, on the y axis left of it)
        internal List<PlotLabel> Labels()
        {
            var l = new List<PlotLabel>();
            for (int i = 0; i < XTicks.Length; i++) l.Add(new PlotLabel { Text = XText[i], Fx = XTicks[i] / XMax, Fy = 0.0, Ax = 1, Ay = 2 });
            for (int i = 0; i < YTicks.Length; i++) l.Add(new PlotLabel { Text = YText[i], Fx = 0.0, Fy = YTicks[i] / YMax, Ax = 2, Ay = 1 });
            return l;
        }
    }

    internal sealed class PlotModel
    {
        internal PlotPanel Pull, Power, Steam, Fuel;
        internal double XMax;
        internal PlotPanel[] Panels => new[] { Pull, Power, Steam, Fuel };
    }

    // the triangles of one panel at a pixel size: x and y from the plot area's bottom left, a color (ARGB) a vertex
    internal sealed class PlotMesh
    {
        internal readonly List<float> X = new List<float>(), Y = new List<float>();
        internal readonly List<uint> C = new List<uint>();
        internal readonly List<int> T = new List<int>();
        internal void Clear() { X.Clear(); Y.Clear(); C.Clear(); T.Clear(); }
        internal int Count => X.Count;
        internal int Add(double x, double y, uint c) { X.Add((float)x); Y.Add((float)y); C.Add(c); return X.Count - 1; }
        internal void Tri(int a, int b, int c) { T.Add(a); T.Add(b); T.Add(c); }
        internal void Rect(double x0, double y0, double x1, double y1, uint c)
        {
            int a = Add(x0, y0, c), b = Add(x1, y0, c), d = Add(x1, y1, c), e = Add(x0, y1, c);
            Tri(a, b, d); Tri(a, d, e);
        }
    }

    internal static class CurvePlot
    {
        // Okabe and Ito's colorblind-safe palette: blue, orange, bluish green (the first three of its eight)
        internal static readonly uint[] EngineColor = { 0xFF0072B2, 0xFFE69F00, 0xFF009E73 };
        internal static readonly string[] EngineHex = { "0072B2", "E69F00", "009E73" };
        internal const uint GridColor = 0x40D0CBBE, AxisColor = 0xFFD0CBBE, CursorColor = 0xB0FFFFFF;
        internal const int MaxEngines = 3;
        internal const double BandAlpha = 0.14;
        // a ring's outer radius and stroke, pixels (about 9 px across, a 2 px stroke), and the segments of its circle
        internal const double RingRadius = 4.5, RingStroke = 2.0;
        internal const int RingSegments = 20;
        // line widths and dashes, pixels
        internal const double WidthBold = 4.0, WidthMedium = 2.5, WidthThin = 1.5, GridWidth = 1.0, AxisWidth = 1.5, DashOn = 8.0, DashOff = 5.0;

        // the panels' titles in the units shown (Units: the pull in lb or kN, steam in lb/h or kg/h, fuel in gal/h or L/h; the power stays hp)
        internal static string TitleOf(int panel) => panel == 0 ? "Pull, " + Units.PullUnit() : (panel == 1 ? "Power, rim hp" : (panel == 2 ? "Steam, " + Units.WeightUnit("/h") : "Fuel, " + Units.VolumeUnit("/h")));

        // ---- the model from the engines' results ----

        // results[i] is the engine in picker slot slots[i]. The speed axis runs from 0 to the highest top speed.
        internal static PlotModel Model(IList<CurveResult> results, IList<int> slots)
        {
            var m = new PlotModel();
            double xmax = 1.0;
            for (int i = 0; i < results.Count; i++) xmax = Math.Max(xmax, results[i].TopMph);
            m.XMax = xmax;
            m.Pull = new PlotPanel { Title = TitleOf(0), XMax = xmax };
            m.Power = new PlotPanel { Title = TitleOf(1), XMax = xmax };
            m.Steam = new PlotPanel { Title = TitleOf(2), XMax = xmax };
            m.Fuel = new PlotPanel { Title = TitleOf(3), XMax = xmax };
            double pullTop = 0.0, hpTop = 0.0, steamTop = 0.0, fuelTop = 0.0;
            bool compare = results.Count >= 2;   // two or three engines: no shade, the rings alone
            for (int i = 0; i < results.Count; i++)
            {
                CurveResult r = results[i]; int slot = slots[i];
                int n = r.Rows.Count;
                var mph = new double[n]; var avail = new double[n]; var game = new double[n]; var tuned = new double[n]; var rhp = new double[n]; var ghp = new double[n]; var drawn = new double[n]; var smax = new double[n];
                for (int k = 0; k < n; k++)
                {
                    CurveRow w = r.Rows[k];
                    mph[k] = w.Mph; avail[k] = Units.PullIn(w.Avail); game[k] = Units.PullIn(w.VanillaPull); tuned[k] = Units.PullIn(w.TunedPull); rhp[k] = w.RailHp; ghp[k] = w.VanillaHp; drawn[k] = Units.WeightIn(w.SteamDrawn); smax[k] = Units.WeightIn(w.SteamMax);
                    // the chart's height is the pull the engine can show (the game's and the available), never the boiler's line, which diverges at a stand (in the units shown)
                    pullTop = Math.Max(pullTop, Math.Max(game[k], avail[k]));
                    hpTop = Math.Max(hpTop, Math.Max(w.RailHp, w.VanillaHp));
                    if (!r.Diesel) steamTop = Math.Max(steamTop, Math.Max(drawn[k], smax[k]));
                }
                m.Pull.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Bold, X = mph, Y = avail });
                m.Pull.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Thin, X = mph, Y = game });
                if (!r.Diesel) m.Pull.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Dashed, X = mph, Y = tuned });
                m.Power.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Bold, X = mph, Y = rhp });
                m.Power.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Thin, X = mph, Y = ghp });
                if (r.Diesel)
                {
                    var fuel = new double[n];
                    for (int k = 0; k < n; k++) { fuel[k] = Units.VolumeIn(r.Rows[k].FuelGph); fuelTop = Math.Max(fuelTop, fuel[k]); }
                    m.Fuel.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Medium, X = mph, Y = fuel });
                    continue;
                }
                m.Steam.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Medium, X = mph, Y = drawn });
                m.Steam.Lines.Add(new PlotLine { Slot = slot, Style = PlotStyle.Dashed, X = mph, Y = smax });
                foreach (double[] span in Spans(r, "boiler"))
                {
                    if (!compare)
                    {
                        var band = new PlotBand { Slot = slot, X0 = span[0], X1 = span[1] };
                        m.Pull.Bands.Add(band); m.Power.Bands.Add(band); m.Steam.Bands.Add(band);
                    }
                    // the rings: the run's first row unless it begins at the stand, its last unless it runs to the top speed (the rows are a whole mph apart, so each ring sits on a vertex of the bold curve)
                    int a = (int)span[4], b2 = (int)span[5];   // the run's first and last row, by index (the last row can be a fractional top speed, so a speed is never rounded back to a row)
                    if (a > 0 && a < n) AddRings(m, slot, a, mph, rhp, avail, drawn);
                    if (b2 < n - 1 && b2 >= 0) AddRings(m, slot, b2, mph, rhp, avail, drawn);
                }
            }
            Axes(m.Pull, pullTop, true); Axes(m.Power, hpTop, false); Axes(m.Steam, steamTop, true); Axes(m.Fuel, fuelTop, false);
            return m;
        }

        // the three rings of one row: on the bold available pull, the bold power line and the steam line, at that row's speed
        private static void AddRings(PlotModel m, int slot, int row, double[] mph, double[] rhp, double[] avail, double[] drawn)
        {
            m.Pull.Rings.Add(new PlotRing { Slot = slot, X = mph[row], Y = avail[row] });
            m.Power.Rings.Add(new PlotRing { Slot = slot, X = mph[row], Y = rhp[row] });
            m.Steam.Rings.Add(new PlotRing { Slot = slot, X = mph[row], Y = drawn[row] });
        }

        // the speed ranges a limit binds over (the rows' own Limit, one row a mph): [0] and [1] the band to shade, the run widened half a step each way so a one-row run still shows (not past the ends), [2] and [3] the first and last row's speed, [4] and [5] their row indices
        internal static List<double[]> Spans(CurveResult r, string limit)
        {
            var l = new List<double[]>();
            int i = 0, n = r.Rows.Count;
            while (i < n)
            {
                if (r.Rows[i].Limit != limit) { i++; continue; }
                int j = i;
                while (j + 1 < n && r.Rows[j + 1].Limit == limit) j++;
                double a = r.Rows[i].Mph, b = r.Rows[j].Mph;
                l.Add(new[] { i == 0 ? a : a - 0.5, j == n - 1 ? b : b + 0.5, a, b, i, j });
                i = j + 1;
            }
            return l;
        }

        // ---- axes and ticks ----

        // 1, 2 or 5 times a power of ten, the step that gives about `want` ticks over the range
        internal static double NiceStep(double range, int want)
        {
            if (!(range > 0.0) || want < 1) return 1.0;
            double raw = range / want, mag = Math.Pow(10.0, Math.Floor(Math.Log10(raw))), norm = raw / mag;
            double step = norm < 1.5 ? 1.0 : (norm < 3.0 ? 2.0 : (norm < 7.0 ? 5.0 : 10.0));
            return step * mag;
        }

        private static void Axes(PlotPanel p, double top, bool thousands)
        {
            if (!(top > 0.0)) top = 1.0;
            double ystep = NiceStep(top, 5);
            double ymax = Math.Ceiling(top * 1.04 / ystep - 1e-9) * ystep;
            p.YMax = ymax;
            var yt = new List<double>();
            for (double v = 0.0; v <= ymax + ystep * 1e-6; v += ystep) yt.Add(Math.Round(v / ystep) * ystep);
            p.YTicks = yt.ToArray();
            p.YText = new string[p.YTicks.Length];
            bool k = thousands && ymax >= 10000.0 && ystep >= 1000.0;
            for (int i = 0; i < p.YTicks.Length; i++) p.YText[i] = p.YTicks[i] == 0.0 ? "0" : (k ? Fmt(p.YTicks[i] / 1000.0, "0") + "k" : Fmt(p.YTicks[i], "#,0"));
            double xstep = NiceStep(p.XMax, 6);
            var xt = new List<double>();
            for (double v = 0.0; v <= p.XMax + 1e-9; v += xstep) xt.Add(Math.Round(v / xstep) * xstep);
            p.XTicks = xt.ToArray();
            p.XText = new string[p.XTicks.Length];
            for (int i = 0; i < p.XTicks.Length; i++) p.XText[i] = Fmt(p.XTicks[i], "0");
        }

        // a figure of the readouts in the units shown: the original keeps today's text ("#,0" lb, "#,0.0" gal/h); a converted one is numbered in the units' culture, and Mixed puts the original beside it in brackets
        internal static string PullText(double lb) => double.IsNaN(lb) || double.IsInfinity(lb) ? "- " + Units.PullUnit() : Units.Pull(lb, NF.WholeUp, "", true, NF.OneUp);
        internal static string WtText(double lb, bool unit) => double.IsNaN(lb) || double.IsInfinity(lb) ? "-" + (unit ? " " + Units.WeightUnit("/h") : "") : Units.Weight(lb, NF.WholeUp, unit ? "/h" : "", unit);
        internal static string VolText(double gph, bool unit) => double.IsNaN(gph) || double.IsInfinity(gph) ? "-" + (unit ? " " + Units.VolumeUnit("/h") : "") : Units.Volume(gph, NF.OneUp, unit ? "/h" : "", unit);

        internal static string Fmt(double v, string f) => double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString(f, Units.NumCulture);

        // ---- the triangles ----

        // The panel at w x h pixels (the plot area): bands, the grid, the axes, the lines clipped to the box, and the cursor at `cursorMph` (NaN: none).
        internal static void Build(PlotPanel p, double w, double h, double cursorMph, PlotMesh mesh)
        {
            mesh.Clear();
            if (!(w > 4.0) || !(h > 4.0) || p == null) return;
            double sx = w / p.XMax, sy = h / p.YMax;
            foreach (PlotBand b in p.Bands)
            {
                uint c = Alpha(EngineColor[b.Slot % MaxEngines], BandAlpha);
                double x0 = Math.Max(0.0, b.X0 * sx), x1 = Math.Min(w, b.X1 * sx);
                if (x1 > x0) mesh.Rect(x0, 0.0, x1, h, c);
            }
            for (int i = 0; i < p.XTicks.Length; i++) if (p.XTicks[i] > 0.0) mesh.Rect(p.XTicks[i] * sx - GridWidth * 0.5, 0.0, p.XTicks[i] * sx + GridWidth * 0.5, h, GridColor);
            for (int i = 0; i < p.YTicks.Length; i++) if (p.YTicks[i] > 0.0) mesh.Rect(0.0, p.YTicks[i] * sy - GridWidth * 0.5, w, p.YTicks[i] * sy + GridWidth * 0.5, GridColor);
            mesh.Rect(0.0, 0.0, w, AxisWidth, AxisColor);
            mesh.Rect(0.0, 0.0, AxisWidth, h, AxisColor);
            // bold lines first, so a thin line of the same color over it shows where the two differ
            for (int pass = 0; pass < 2; pass++)
                foreach (PlotLine ln in p.Lines)
                {
                    bool bold = ln.Style == PlotStyle.Bold || ln.Style == PlotStyle.Medium;
                    if (bold != (pass == 0)) continue;
                    Stroke(ln, sx, sy, w, h, mesh);
                }
            foreach (PlotRing rg in p.Rings) Ring(rg.X * sx, rg.Y * sy, EngineColor[rg.Slot % MaxEngines], w, h, mesh);
            if (!double.IsNaN(cursorMph) && cursorMph >= 0.0 && cursorMph <= p.XMax)
                mesh.Rect(cursorMph * sx - 0.5, 0.0, cursorMph * sx + 0.5, h, CursorColor);
        }

        // an open circle (a ring of RingSegments quads) centered at (cx, cy), wholly inside the box or not drawn (a point at the box's edge would be cut in half)
        internal static void Ring(double cx, double cy, uint c, double w, double h, PlotMesh mesh)
        {
            if (cx < RingRadius || cx > w - RingRadius || cy < RingRadius || cy > h - RingRadius) return;
            double ri = RingRadius - RingStroke;
            int first = -1, prevO = -1, prevI = -1, o0 = -1, i0 = -1;
            for (int k = 0; k <= RingSegments; k++)
            {
                double t = 2.0 * Math.PI * (k % RingSegments) / RingSegments, ca = Math.Cos(t), sa = Math.Sin(t);
                int o, i;
                if (k == RingSegments) { o = o0; i = i0; }
                else { o = mesh.Add(cx + ca * RingRadius, cy + sa * RingRadius, c); i = mesh.Add(cx + ca * ri, cy + sa * ri, c); }
                if (first < 0) { first = o; o0 = o; i0 = i; }
                if (prevO >= 0) { mesh.Tri(prevO, prevI, i); mesh.Tri(prevO, i, o); }
                prevO = o; prevI = i;
            }
        }

        // ---- the legend strip ----
        // The key to the graphs as samples: each item a small drawing then its words, laid out left to right in pixels (the word widths are an estimate, WordPx a character: only the game shows the real
        // text width). `shade` adds the one-engine shade. Items are returned in the order they are laid out: sample x0, x1 and the label's left.
        internal const double LegendSample = 34.0, LegendGap = 6.0, LegendBetween = 22.0, WordPx = 6.4, LegendLeft = 4.0;
        internal static readonly uint LegendColor = 0xFFE8E3D6;

        internal static string[] LegendWords(bool shade) => shade
            ? new[] { "RFU pull and power", "Vanilla pull and power, without RFU", "the boiler's limit", "ring where the boiler starts or stops limiting", "shaded where the boiler limits" }
            : new[] { "RFU pull and power", "Vanilla pull and power, without RFU", "the boiler's limit", "ring where the boiler starts or stops limiting" };

        // the left edge of item i's sample, pixels from the strip's left
        internal static double LegendX(string[] words, int i)
        {
            double x = LegendLeft;
            for (int k = 0; k < i; k++) x += LegendSample + LegendGap + words[k].Length * WordPx + LegendBetween;
            return x;
        }

        internal static List<PlotLabel> LegendLabels(bool shade)
        {
            string[] words = LegendWords(shade);
            var l = new List<PlotLabel>();
            for (int i = 0; i < words.Length; i++)
                l.Add(new PlotLabel { Text = words[i], Fx = 0.0, Fy = 0.5, Dx = LegendX(words, i) + LegendSample + LegendGap, Ax = 0, Ay = 1 });
            return l;
        }

        // the samples in a strip w x h px: bold line, thin line, dashed line, a ring on a short line, and (one engine) a shaded block
        internal static void LegendBuild(double w, double h, bool shade, PlotMesh mesh)
        {
            mesh.Clear();
            if (!(w > 4.0) || !(h > 4.0)) return;
            string[] words = LegendWords(shade);
            double cy = h * 0.5;
            for (int i = 0; i < words.Length; i++)
            {
                double x0 = LegendX(words, i), x1 = x0 + LegendSample;
                var px = new List<double> { x0, x1 }; var py = new List<double> { cy, cy };
                if (i == 0) Poly(px, py, 0, 2, WidthBold, LegendColor, mesh);
                else if (i == 1) Poly(px, py, 0, 2, WidthThin, LegendColor, mesh);
                else if (i == 2) Dashes(px, py, WidthThin, LegendColor, mesh);
                else if (i == 3) { Poly(px, py, 0, 2, WidthBold, LegendColor, mesh); Ring(0.5 * (x0 + x1), cy, LegendColor, x1 + RingRadius + 1.0, h, mesh); }
                else mesh.Rect(x0, 2.0, x1, h - 2.0, Alpha(LegendColor, BandAlpha * 2.0));
            }
        }

        internal static uint Alpha(uint argb, double a) => ((uint)Math.Round(Math.Max(0.0, Math.Min(1.0, a)) * 255.0) << 24) | (argb & 0x00FFFFFF);

        private static double Width(PlotStyle s) => s == PlotStyle.Bold ? WidthBold : (s == PlotStyle.Medium ? WidthMedium : WidthThin);

        // the line in pixels: each segment clipped to the box, joined into runs (a gap, or a segment outside the box, ends one), each run drawn whole or as dashes
        private static void Stroke(PlotLine ln, double sx, double sy, double w, double h, PlotMesh mesh)
        {
            uint c = EngineColor[ln.Slot % MaxEngines];
            double width = Width(ln.Style);
            bool dashed = ln.Style == PlotStyle.Dashed;
            var px = new List<double>(); var py = new List<double>();
            bool have = false; double lx = 0.0, ly = 0.0;
            for (int i = 0; i < ln.X.Length; i++)
            {
                if (double.IsNaN(ln.Y[i]) || double.IsInfinity(ln.Y[i])) { Flush(px, py, width, c, dashed, mesh); have = false; continue; }
                double x = ln.X[i] * sx, y = ln.Y[i] * sy;
                if (have)
                {
                    double ax, ay, bx, by;
                    if (Clip(lx, ly, x, y, w, h, out ax, out ay, out bx, out by))
                    {
                        bool joined = px.Count > 0 && Math.Abs(px[px.Count - 1] - ax) < 1e-6 && Math.Abs(py[py.Count - 1] - ay) < 1e-6;
                        if (!joined) { Flush(px, py, width, c, dashed, mesh); px.Add(ax); py.Add(ay); }
                        px.Add(bx); py.Add(by);
                    }
                    else Flush(px, py, width, c, dashed, mesh);
                }
                lx = x; ly = y; have = true;
            }
            Flush(px, py, width, c, dashed, mesh);
        }

        private static void Flush(List<double> px, List<double> py, double width, uint c, bool dashed, PlotMesh mesh)
        {
            if (px.Count >= 2)
            {
                if (dashed) Dashes(px, py, width, c, mesh);
                else Poly(px, py, 0, px.Count, width, c, mesh);
            }
            px.Clear(); py.Clear();
        }

        // Liang and Barsky: the part of a segment inside the box 0..w, 0..h
        internal static bool Clip(double x0, double y0, double x1, double y1, double w, double h, out double ax, out double ay, out double bx, out double by)
        {
            double t0 = 0.0, t1 = 1.0, dx = x1 - x0, dy = y1 - y0;
            ax = ay = bx = by = 0.0;
            double[] p = { -dx, dx, -dy, dy };
            double[] q = { x0, w - x0, y0, h - y0 };
            for (int i = 0; i < 4; i++)
            {
                if (p[i] == 0.0) { if (q[i] < 0.0) return false; continue; }
                double t = q[i] / p[i];
                if (p[i] < 0.0) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            ax = x0 + t0 * dx; ay = y0 + t0 * dy; bx = x0 + t1 * dx; by = y0 + t1 * dy;
            return true;
        }

        // a thick polyline, one strip with the corners shared (the miter, held to twice the half width so a sharp turn doesn't spike)
        internal static void Poly(List<double> px, List<double> py, int from, int to, double width, uint c, PlotMesh mesh)
        {
            int n = to - from;
            if (n < 2) return;
            double hw = width * 0.5;
            int first = -1, prevL = -1, prevR = -1;
            for (int i = 0; i < n; i++)
            {
                double x = px[from + i], y = py[from + i];
                double d0x = 0, d0y = 0, d1x = 0, d1y = 0;
                if (i > 0) { d0x = x - px[from + i - 1]; d0y = y - py[from + i - 1]; Norm(ref d0x, ref d0y); }
                if (i < n - 1) { d1x = px[from + i + 1] - x; d1y = py[from + i + 1] - y; Norm(ref d1x, ref d1y); }
                double nx, ny;
                if (i == 0) { nx = -d1y; ny = d1x; }
                else if (i == n - 1) { nx = -d0y; ny = d0x; }
                else
                {
                    double mx = d0x + d1x, my = d0y + d1y;
                    double len = Math.Sqrt(mx * mx + my * my);
                    if (len < 1e-9) { nx = -d1y; ny = d1x; }
                    else
                    {
                        nx = -my / len; ny = mx / len;
                        double cos = nx * (-d1y) + ny * d1x;   // the cosine of the half turn: the miter's stretch is 1 / cos
                        double stretch = cos < 0.5 ? 2.0 : 1.0 / cos;
                        nx *= stretch; ny *= stretch;
                    }
                }
                int l = mesh.Add(x + nx * hw, y + ny * hw, c), r = mesh.Add(x - nx * hw, y - ny * hw, c);
                if (first < 0) first = l;
                if (prevL >= 0) { mesh.Tri(prevL, prevR, r); mesh.Tri(prevL, r, l); }
                prevL = l; prevR = r;
            }
        }

        private static void Norm(ref double x, ref double y)
        {
            double len = Math.Sqrt(x * x + y * y);
            if (len < 1e-12) { x = 1.0; y = 0.0; return; }
            x /= len; y /= len;
        }

        // the polyline cut into dashes by arc length: DashOn pixels drawn, DashOff not, the pattern running on across the corners
        internal static void Dashes(List<double> px, List<double> py, double width, uint c, PlotMesh mesh)
        {
            var dx = new List<double>(); var dy = new List<double>();
            double pos = 0.0, period = DashOn + DashOff;
            bool open = false;
            for (int i = 0; i + 1 < px.Count; i++)
            {
                double x0 = px[i], y0 = py[i], x1 = px[i + 1], y1 = py[i + 1];
                double len = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
                double s = 0.0;
                while (s < len - 1e-9)
                {
                    double phase = pos % period;
                    if (period - phase < 1e-9) phase = 0.0;
                    bool on = phase < DashOn - 1e-9;
                    double boundary = on ? DashOn - phase : period - phase;
                    double step = Math.Min(boundary, len - s);
                    if (on)
                    {
                        if (!open) { dx.Clear(); dy.Clear(); dx.Add(x0 + (x1 - x0) * s / len); dy.Add(y0 + (y1 - y0) * s / len); open = true; }
                        dx.Add(x0 + (x1 - x0) * (s + step) / len); dy.Add(y0 + (y1 - y0) * (s + step) / len);
                    }
                    s += step; pos += step;
                    if (open && (!on || step >= boundary - 1e-9)) { if (dx.Count >= 2) Poly(dx, dy, 0, dx.Count, width, c, mesh); open = false; }
                }
            }
            if (open && dx.Count >= 2) Poly(dx, dy, 0, dx.Count, width, c, mesh);
        }

        // ---- the texts under the graphs ----


        // one engine's readout at a whole mph: its row, or null above its top speed
        internal static string Readout(CurveResult r, string name, double mph)
        {
            CurveRow row = default(CurveRow);
            bool found = false;
            for (int i = 0; i < r.Rows.Count; i++) if (r.Rows[i].Mph == mph) { row = r.Rows[i]; found = true; break; }
            if (!found) return name + ": above its top speed";
            if (r.Diesel)
                return name + ": RFU pull " + PullText(row.Avail) + ", RFU power " + Fmt(row.RailHp, "#,0") + " hp, fuel " + VolText(row.FuelGph, true) + ", " + (row.Limit == "adhesion" ? "the wheels slip" : "the engine limits");
            string limit = LimitWords(r, row);
            return name + ": RFU pull " + PullText(row.Avail) + ", RFU power " + Fmt(row.RailHp, "#,0") + " hp, steam " + WtText(row.SteamDrawn, false) + " of " + WtText(row.SteamMax, true) + ", " + limit;
        }

        // What limits a steam engine's pull at a row, in plain words. The boiler's band says "the boiler can't make steam fast enough"; where the cylinders limit it says which end: below the
        // boiler's band (or, with no band, up to the speed of the engine's peak power) the pistons' push is the cap and more steam would not help; above it the cylinders can't take steam in and out fast enough.
        internal const string WordsBoiler = "the boiler can't make steam fast enough", WordsPush = "capped by the cylinders' push, more steam won't help", WordsBreath = "steam can't get in and out fast enough", WordsSlip = "the wheels slip";
        internal static string LimitWords(CurveResult r, CurveRow row)
        {
            if (row.Limit == "boiler") return WordsBoiler;
            if (row.Limit == "adhesion") return WordsSlip;
            List<double[]> spans = Spans(r, "boiler");
            bool push = spans.Count > 0 ? row.Mph < spans[0][2] : row.Mph <= r.PeakHpMph;
            return push ? WordsPush : WordsBreath;
        }

        // the marked points of one engine: its start pull, its peak power and where, where the boiler limits, where the wheels slip, its top speed
        internal static string Points(CurveResult r, string name)
        {
            var sb = new StringBuilder(name).Append(": starts with ").Append(PullText(r.Rows.Count > 0 ? r.Rows[0].Avail : double.NaN)).Append(", peak ").Append(Fmt(r.PeakHp, "#,0")).Append(" hp at ").Append(Fmt(r.PeakHpMph, "0")).Append(" mph");
            if (r.Diesel) { if (!double.IsNaN(r.HpKneeMph)) sb.Append("; the horsepower limit takes over from ").Append(Fmt(r.HpKneeMph, "0")).Append(" mph"); sb.Append("; most fuel ").Append(VolText(r.PeakFuelGph, true)); }
            else AppendSpans(sb, r, "boiler", "the boiler limits");
            AppendSpans(sb, r, "adhesion", "the wheels slip");
            sb.Append(", top speed ").Append(Fmt(r.TopMph, "0.#")).Append(" mph");
            return sb.ToString();
        }

        private static void AppendSpans(StringBuilder sb, CurveResult r, string limit, string words)
        {
            List<double[]> spans = Spans(r, limit);
            if (spans.Count == 0) return;
            sb.Append("; ").Append(words).Append(" ");
            for (int i = 0; i < spans.Count; i++)
            {
                if (i > 0) sb.Append(" and ");
                sb.Append(Fmt(spans[i][2], "0")).Append(" to ").Append(Fmt(spans[i][3], "0")).Append(" mph");
            }
        }

        internal static string Assumed(bool honest, bool steam, bool diesel)
        {
            var sb = new StringBuilder();
            if (steam) sb.Append(honest ? "Steam: full pressure, a hot fire, water in the glass, full regulator, a dry rail." : "Steam: Honest steam is off, so the engine draws the game's own steam use, not the steam charged here.");
            if (steam && diesel) sb.Append(' ');
            if (diesel) sb.Append("Diesel: full notch forward, settled at each speed, empty weight, a dry rail.");
            sb.Append(" Power is at the rim (pull x mph / 375).");
            return sb.ToString();
        }
    }
}
