using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// The field planner's window (touch). Like the big makers' planners, but it proposes: the pass directions compared
    /// (passes, turns, time - Fendt), the headland at the ends, all around or on the sides tapped on the map (Deere, CNH,
    /// Claas), the work order (next pass, or blocks with U-turns only - Trimble, Topcon), where the narrow last pass goes,
    /// and every turn checked on the field: the map shows the ones that do not fit (Ag Leader's preview).
    /// </summary>
    public class FormFieldPlan : Form
    {
        private const int W = 1100, H = 706, Pad = 10, SideW = 410, RowH = 44, BtnH = 46;

        private static readonly Color Green = Color.FromArgb(104, 159, 56), Plain = Color.FromArgb(246, 248, 251),
            Picked = Color.FromArgb(52, 120, 200), Line = Color.FromArgb(205, 211, 220);

        private readonly FormGPS mf;
        private readonly Panel map;
        private readonly Button[] rows = new Button[5];
        private readonly Button nudgeLeft, nudgeRight, flipStart, ringsMinus, ringsPlus, ringsAuto, sideButton, leftoverButton, use;
        private readonly Button[] headlandButtons = new Button[4], orderButtons = new Button[2];
        private readonly Label ringsLabel, message, hint;

        private PlanSetup setup;
        private List<PlanResult> candidates = new List<PlanResult>();
        private PlanResult plan;
        private List<TurnCheck> checks = new List<TurnCheck>();
        private int chosen;                       // the candidate in use, -1: a heading of the farmer's own
        private double ownHeading = double.NaN;   // tapped side or nudged
        private List<string> checklist = new List<string>();
        private bool widthChanged;                // the saved plan was for another implement width

        private static string Tr(string english) => AgLibrary.Localization.UiTranslator.TrText(english);

        public FormFieldPlan(FormGPS mf)
        {
            this.mf = mf;
            Text = Tr("Field planner");
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(236, 239, 243);
            Font = new Font("Segoe UI", 10f);
            ClientSize = new Size(W, H);

            map = new DoubleBufferedPanel { Location = new Point(Pad, Pad), Size = new Size(W - SideW - 3 * Pad, H - 2 * Pad), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            map.Paint += (s, e) =>
            {
                try { DrawPlan(e.Graphics); }
                catch (Exception ex) { Program.ReportPaintError("field plan", ex); }   // (else a red cross stays there)
            };
            map.MouseUp += (s, e) => TapMap(e.Location);
            Controls.Add(map);

            int x = W - SideW - Pad, y = Pad;
            Head(Tr("Direction"), x, ref y);
            for (int i = 0; i < rows.Length; i++)
            {
                int k = i;
                rows[i] = Big("", x, y, SideW, RowH - 4);
                rows[i].Font = new Font("Segoe UI", 9.5f);
                rows[i].TextAlign = ContentAlignment.MiddleLeft;
                rows[i].Click += (s, e) => { if (k < candidates.Count) { chosen = k; ownHeading = double.NaN; Replan(); } };
                y += RowH;
            }
            int third = (SideW - 8) / 3;
            nudgeLeft = Big("◄ 1°", x, y, third, BtnH);
            nudgeLeft.Click += (s, e) => Nudge(-1);
            nudgeRight = Big("1° ►", x + third + 4, y, third, BtnH);
            nudgeRight.Click += (s, e) => Nudge(1);
            flipStart = Big(Tr("Start side") + " ⇄", x + 2 * (third + 4), y, third, BtnH);
            flipStart.Font = new Font("Segoe UI Semibold", 10f);
            flipStart.Click += (s, e) => { setup.StartFar = !setup.StartFar; Recalculate(); };
            y += BtnH + 8;

            Head(Tr("Headland"), x, ref y);
            // the buttons in the order shown: Auto first
            PlanHeadland[] hdModes = { PlanHeadland.Auto, PlanHeadland.Ends, PlanHeadland.AllAround, PlanHeadland.Chosen };
            string[] hdNames = { Tr("Auto"), Tr("Ends only"), Tr("All around"), Tr("Chosen sides") };
            int quarter = (SideW - 12) / 4;
            for (int i = 0; i < 4; i++)
            {
                PlanHeadland mode = hdModes[i];
                headlandButtons[i] = Big(hdNames[i], x + i * (quarter + 4), y, quarter, BtnH);
                headlandButtons[i].Font = new Font("Segoe UI Semibold", 9.5f);
                headlandButtons[i].Tag = mode;
                headlandButtons[i].Click += (s, e) => { setup.Headland = mode; Recalculate(); };
            }
            y += BtnH + 4;
            int q = (SideW - 12) / 4;
            ringsMinus = Big("−", x, y, q, BtnH);
            ringsMinus.Click += (s, e) => StepRings(-1);
            ringsLabel = new Label { Location = new Point(x + q + 4, y), Size = new Size(q, BtnH), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI Semibold", 11f) };
            Controls.Add(ringsLabel);
            ringsPlus = Big("+", x + 2 * (q + 4), y, q, BtnH);
            ringsPlus.Click += (s, e) => StepRings(1);
            ringsAuto = Big(Tr("Auto"), x + 3 * (q + 4), y, q, BtnH);
            ringsAuto.Click += (s, e) => { setup.Rings = 0; Recalculate(); };
            y += BtnH + 8;

            Head(Tr("Work order"), x, ref y);
            int half = (SideW - 4) / 2;
            orderButtons[0] = Big(Tr("Next pass (Ω)"), x, y, half, BtnH);
            orderButtons[0].Click += (s, e) => { setup.Order = PlanOrder.NextPass; Recalculate(); };
            orderButtons[1] = Big(Tr("Blocks (U-turns only)"), x + half + 4, y, half, BtnH);
            orderButtons[1].Click += (s, e) => { setup.Order = PlanOrder.Blocks; Recalculate(); };
            foreach (Button b in orderButtons) b.Font = new Font("Segoe UI Semibold", 10f);
            y += BtnH + 4;
            sideButton = Big("", x, y, half, BtnH);
            sideButton.Font = new Font("Segoe UI Semibold", 9.5f);
            sideButton.Click += (s, e) => { setup.SidePasses = !setup.SidePasses; Recalculate(); };
            leftoverButton = Big("", x + half + 4, y, half, BtnH);
            leftoverButton.Font = new Font("Segoe UI Semibold", 9.5f);
            leftoverButton.Click += (s, e) => { setup.LeftoverAtStart = !setup.LeftoverAtStart; Recalculate(); };
            y += BtnH + 4;

            message = new Label { Location = new Point(x, y), Size = new Size(SideW, H - Pad - 56 - y - 4), Font = new Font("Segoe UI Semibold", 9.5f), TextAlign = ContentAlignment.TopLeft };
            Controls.Add(message);

            use = Big(Tr("Use the plan"), x, H - Pad - 52, SideW - 150, 52);
            use.Font = new Font("Segoe UI Semibold", 13f);
            use.Click += (s, e) => UsePlan();
            Button close = Big(Tr("Close"), x + SideW - 144, H - Pad - 52, 144, 52);
            close.Click += (s, e) => Close();

            hint = new Label { AutoSize = false, Size = new Size(map.Width - 2, 22), Location = new Point(0, map.Height - 24), BackColor = Color.Transparent, ForeColor = Color.Gray, Font = new Font("Segoe UI", 9f), TextAlign = ContentAlignment.MiddleCenter };
            map.Controls.Add(hint);

            Load += (s, e) => Start();
        }

        private void Head(string text, int x, ref int y)
        {
            Controls.Add(new Label { Text = text, Location = new Point(x, y), Size = new Size(SideW, 22), Font = new Font("Segoe UI Semibold", 10.5f), ForeColor = Color.FromArgb(60, 64, 72) });
            y += 24;
        }

        private Button Big(string text, int x, int y, int w, int h)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = Plain,
                UseVisualStyleBackColor = false,
                Font = new Font("Segoe UI Semibold", 12f)
            };
            b.FlatAppearance.BorderColor = Line;
            Controls.Add(b);
            return b;
        }

        private static void Mark(Button b, bool on, Color onColour)
        {
            b.BackColor = on ? onColour : Plain;
            b.ForeColor = on ? Color.White : Color.Black;
        }

        // ---------------- planning ----------------

        // the field, the machine and the saved choices; then the plans
        private void Start()
        {
            setup = mf.FieldPlanSetup();
            checklist = mf.FieldPlanChecklist();
            mf.LoadFieldPlan(setup, out double savedHeading, out double savedSwath);
            if (!double.IsNaN(savedHeading)) ownHeading = savedHeading;
            widthChanged = savedSwath > 0 && Math.Abs(savedSwath - setup.SwathM) > 0.05;
            Recalculate();
        }

        // the choices changed: every direction compared again
        private void Recalculate() => Compute(true);

        // the plan in use and its turns checked on the field
        private void Replan() => Compute(false);

        private int job;          // the newest planning job: older ones finishing late are dropped

        // the planning runs beside the window (a big field takes a few seconds); the newest choice wins
        private void Compute(bool all)
        {
            int my = ++job;
            PlanSetup s = setup.Copy();
            double own = ownHeading;
            int pick = chosen;
            List<PlanResult> old = candidates;
            use.Enabled = false;
            Say(Tr("Planning..."), false);
            System.Threading.Tasks.Task.Run(() =>
            {
                List<PlanResult> list = all ? (s.Fence == null ? new List<PlanResult>() : CFieldPlanner.Candidates(s)) : old;
                if (all)
                {
                    if (double.IsNaN(own)) pick = Math.Min(Math.Max(0, pick), Math.Max(0, list.Count - 1));
                    else
                    {
                        // the farmer's own heading: one of the candidates when it is that one
                        int same = list.FindIndex(c => CFieldPlanner.AngleBetweenLines(c.Heading, own) < 1e-6);
                        if (same >= 0) { pick = same; own = double.NaN; }
                        else pick = -1;
                    }
                }
                PlanResult p;
                if (s.Fence == null) p = null;
                else if (pick < 0 && !double.IsNaN(own)) p = CFieldPlanner.Plan(s, own);
                else p = pick >= 0 && pick < list.Count ? list[pick] : null;
                List<TurnCheck> turns = p != null && p.Ok ? CPlanCheck.Turns(s, p) : new List<TurnCheck>();
                return (list, pick, own, p, turns);
            }).ContinueWith(task =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    if (my != job) return;
                    if (task.IsFaulted)
                    {
                        Say(Tr("This plan cannot be used") + ": " + task.Exception?.GetBaseException().Message, true);
                        return;
                    }
                    (candidates, chosen, ownHeading, plan, checks) = task.Result;
                    ShowPlan();
                }));
            });
        }

        private double CurrentHeading => plan != null ? plan.Heading : (candidates.Count > 0 ? candidates[0].Heading : 0);

        private void Nudge(int degrees)
        {
            if (setup.Fence == null) return;
            ownHeading = CFieldPlanner.LineHeading(CurrentHeading + degrees * Math.PI / 180);
            chosen = -1;
            Replan();
        }

        private void StepRings(int delta)
        {
            int now = setup.Rings > 0 ? setup.Rings : (plan != null ? Math.Max(1, plan.Rings) : 1);
            setup.Rings = Math.Max(1, Math.Min(20, now + delta));
            Recalculate();
        }

        // a tap on a side: its headland on or off (chosen sides), else the passes along it
        private void TapMap(Point at)
        {
            if (plan == null || plan.Fence == null || plan.Fence.Count < 3 || !MapScale(out Func<double, double, PointF> P)) return;
            List<vec2> f = plan.Fence;
            int best = -1;
            double bestD = 30;
            for (int i = 0; i < f.Count; i++)
            {
                PointF a = P(f[i].easting, f[i].northing), b = P(f[(i + 1) % f.Count].easting, f[(i + 1) % f.Count].northing);
                double d = PixelSegmentDistance(a, b, at);
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best < 0) return;
            if (setup.Headland == PlanHeadland.Chosen)
            {
                if (!setup.ChosenSides.Remove(best)) setup.ChosenSides.Add(best);
                // the sides are numbered on the planner's own outline: keep the direction while they change
                ownHeading = CurrentHeading;
                Recalculate();
                return;
            }
            vec2 p = f[best], q = f[(best + 1) % f.Count];
            ownHeading = CFieldPlanner.LineHeading(Math.Atan2(q.easting - p.easting, q.northing - p.northing));
            chosen = -1;
            Recalculate();
        }

        private static double PixelSegmentDistance(PointF a, PointF b, Point p)
        {
            double de = b.X - a.X, dn = b.Y - a.Y, len2 = de * de + dn * dn;
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((p.X - a.X) * de + (p.Y - a.Y) * dn) / len2)) : 0;
            double x = a.X + t * de - p.X, y = a.Y + t * dn - p.Y;
            return Math.Sqrt(x * x + y * y);
        }

        private void UsePlan()
        {
            if (plan == null || !plan.Ok) return;
            string why = mf.ApplyFieldPlan(setup, plan);
            if (why != null) Say(Tr(why), true);
            else Say(Tr("Plan in use: go onto the line, then switch on the U-turn and steering"), false);
        }

        // ---------------- showing ----------------

        private void ShowPlan()
        {
            for (int i = 0; i < rows.Length; i++)
            {
                bool has = i < candidates.Count;
                rows[i].Visible = has;
                if (!has) continue;
                PlanResult c = candidates[i];
                rows[i].Text = (i + 1) + ".  " + (c.Heading * 180 / Math.PI).ToString("0") + "°" + (c.AlongSide >= 0 ? "  ∥ " + Tr("along a side") : "")
                    + "\n      " + c.MainLanes + " " + Tr("passes") + " · " + c.Turns + " " + Tr("turns") + " · " + Time(c.Minutes)
                    + (c.BareEnds + c.Breaks > 0 ? " · " + (c.BareEnds + c.Breaks) + " " + Tr("by hand") : "");
                Mark(rows[i], i == chosen, Picked);
            }
            foreach (Button b in headlandButtons) Mark(b, (PlanHeadland)b.Tag == setup.Headland, Green);
            for (int i = 0; i < 2; i++) Mark(orderButtons[i], (int)setup.Order == i, Green);
            PlanHeadland inUse = plan != null ? plan.Headland : setup.Headland;
            bool rings = inUse != PlanHeadland.Ends;
            ringsMinus.Enabled = ringsPlus.Enabled = ringsAuto.Enabled = rings;
            ringsLabel.Text = plan == null ? "" : (rings ? plan.Rings + " × " : "") + (plan.HeadlandM * mf.m2FtOrM).ToString("0.0") + " " + mf.unitsFtM;
            Mark(ringsAuto, rings && setup.Rings == 0, Green);
            sideButton.Visible = inUse == PlanHeadland.Ends;
            sideButton.Text = Tr("Side passes") + ": " + (setup.SidePasses ? Tr("Auto") : Tr("None"));
            Mark(sideButton, setup.SidePasses, Green);
            leftoverButton.Text = Tr("Narrow last pass") + ": " + (setup.LeftoverAtStart ? Tr("start side") : Tr("far side"));
            hint.Text = setup.Headland == PlanHeadland.Chosen ? Tr("Tap a side of the field: headland on it or not") : Tr("Tap a side of the field: passes along it");

            bool ok = plan != null && plan.Ok;
            use.Enabled = ok;
            Mark(use, ok, Green);
            nudgeLeft.Enabled = nudgeRight.Enabled = flipStart.Enabled = setup.Fence != null;

            var lines = new List<string>();
            foreach (string c in checklist) lines.Add("✗ " + Tr(c));
            if (widthChanged) lines.Add("• " + Tr("The saved plan was for another implement width: planned again for this one"));
            if (plan != null) foreach (string p in plan.Problems.Take(3)) lines.Add("• " + Tr(p));
            if (setup.Fence == null && checklist.Count == 0) lines.Add(Tr("A field boundary is needed"));
            if (plan == null && setup.Fence != null && candidates.Count == 0) lines.Add(Tr("No plan fits this field with these settings"));
            bool problem = checklist.Count > 0 || (plan != null && plan.Problems.Count > 0) || plan == null;
            Say(string.Join("\n", lines), problem);
            map.Invalidate();
        }

        private static string Time(double minutes)
        {
            if (double.IsNaN(minutes)) return "";
            int m = (int)Math.Round(minutes);
            return (m / 60) + ":" + (m % 60).ToString("00") + " h";
        }

        private void Say(string text, bool problem)
        {
            message.Text = text;
            message.ForeColor = problem ? Color.Firebrick : Color.ForestGreen;
        }

        // the map's scale: east / north to the panel (north up)
        private bool MapScale(out Func<double, double, PointF> toPanel)
        {
            toPanel = null;
            List<vec2> f = setup?.Fence;
            if (f == null || f.Count < 3) return false;
            double minE = f.Min(p => p.easting), maxE = f.Max(p => p.easting);
            double minN = f.Min(p => p.northing), maxN = f.Max(p => p.northing);
            double scale = Math.Min((map.ClientSize.Width - 40) / Math.Max(1, maxE - minE), (map.ClientSize.Height - 60) / Math.Max(1, maxN - minN));
            double cx = (minE + maxE) / 2, cy = (minN + maxN) / 2;
            int w = map.ClientSize.Width, h = map.ClientSize.Height;
            toPanel = (e, n) => new PointF((float)(w / 2 + (e - cx) * scale), (float)(h / 2 - 8 - (n - cy) * scale));
            return true;
        }

        // the field (north up): the headland, the passes, the first one, the turns that do not fit, the tractor, the figures
        private void DrawPlan(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fg = map.BackColor.GetBrightness() < 0.5f ? Color.White : Color.Black;
            if (!MapScale(out Func<double, double, PointF> P) || plan == null || plan.Fence == null) return;
            double scale = Distance(P(0, 0), P(1, 0));
            PointF[] Pts(IList<vec2> ring) => ring.Select(p => P(p.easting, p.northing)).ToArray();

            // the field (headland colour) with the work area over it
            PointF[] outline = Pts(plan.Fence);
            using (var hd = new SolidBrush(Color.FromArgb(90, 240, 170, 60))) g.FillPolygon(hd, outline);
            if (plan.WorkArea != null)
                using (var work = new SolidBrush(Color.FromArgb(70, 120, 200, 90))) g.FillPolygon(work, Pts(plan.WorkArea));
            foreach (List<vec2> o in plan.ObstacleAreas)
                using (var ob = new SolidBrush(Color.FromArgb(90, 240, 170, 60))) g.FillPolygon(ob, Pts(o));
            foreach (List<vec2> o in setup.Obstacles)
                using (var ob = new SolidBrush(Color.FromArgb(160, 120, 120, 120))) g.FillPolygon(ob, Pts(CFieldPlanner.Sides(o)));

            double h = plan.Heading, swath = setup.SwathM;
            float lineW = (float)Math.Max(1, Math.Min(swath * scale * 0.45, 4));
            using (var pass = new Pen(Color.FromArgb(70, 140, 60), lineW))
            using (var side = new Pen(Color.FromArgb(230, 140, 30), lineW))
            using (var first = new Pen(Color.FromArgb(30, 90, 200), lineW + 2))
            using (var ring = new Pen(Color.FromArgb(230, 140, 30), Math.Max(1, lineW - 1)) { DashStyle = DashStyle.Dash })
            {
                foreach (List<vec2> r in plan.RingLines) g.DrawPolygon(ring, Pts(r));
                PlanLane firstMain = plan.Lanes.FirstOrDefault(l => !l.IsSide);
                foreach (PlanLane lane in plan.Lanes)
                    for (int k = 0; k + 1 < lane.Pieces.Count; k += 2)
                    {
                        vec2 a = CFieldPlanner.Point(h, lane.Cross, lane.Pieces[k]), b = CFieldPlanner.Point(h, lane.Cross, lane.Pieces[k + 1]);
                        g.DrawLine(lane.IsSide ? side : lane == firstMain ? first : pass, P(a.easting, a.northing), P(b.easting, b.northing));
                    }
            }

            // the boundary: the sides with a headland thick
            using (var edge = new Pen(Color.FromArgb(200, 40, 40), 2f))
            using (var withHd = new Pen(Color.FromArgb(230, 120, 0), 5f))
                for (int i = 0; i < plan.Fence.Count; i++)
                {
                    PointF a = outline[i], b = outline[(i + 1) % outline.Length];
                    bool has = plan.SideHeadlandM != null && plan.SideHeadlandM[i] > 0;
                    g.DrawLine(has && setup.Headland == PlanHeadland.Chosen ? withHd : edge, a, b);
                }

            // the turns: red does not fit, yellow only the one-sided omega, purple by hand (inner corner); pass ends
            // without room to turn: red crosses
            using (var red = new SolidBrush(Color.FromArgb(220, 30, 30)))
            using (var yellow = new SolidBrush(Color.FromArgb(240, 190, 20)))
            using (var purple = new SolidBrush(Color.FromArgb(150, 60, 190)))
            using (var cross = new Pen(Color.FromArgb(220, 30, 30), 2.5f))
            {
                foreach (TurnCheck t in checks)
                {
                    if (t.Fits) continue;
                    PointF p = P(t.At.easting, t.At.northing);
                    Brush b = t.Break ? purple : t.OneSided ? yellow : red;
                    g.FillEllipse(b, p.X - 5, p.Y - 5, 10, 10);
                }
                foreach (vec2 v in plan.BarePoints)
                {
                    PointF p = P(v.easting, v.northing);
                    g.DrawLine(cross, p.X - 5, p.Y - 5, p.X + 5, p.Y + 5);
                    g.DrawLine(cross, p.X - 5, p.Y + 5, p.X + 5, p.Y - 5);
                }
            }

            PointF tractor = P(mf.pivotAxlePos.easting, mf.pivotAxlePos.northing);
            using (var dot = new SolidBrush(fg)) g.FillEllipse(dot, tractor.X - 6, tractor.Y - 6, 12, 12);

            DrawFigures(g, fg);
        }

        // the plan's figures in the map's corner
        private void DrawFigures(Graphics g, Color fg)
        {
            int fits = checks.Count(t => t.Fits), oneSided = checks.Count(t => t.OneSided), byHand = checks.Count(t => t.Break) + plan.BareEnds;
            int bad = checks.Count(t => !t.Fits && !t.OneSided && !t.Break);
            var lines = new List<(string, Color)>
            {
                (Tr("Passes") + ": " + plan.MainLanes + (plan.SideStart + plan.SideFar > 0 ? "  (+" + plan.SideStart + " + " + plan.SideFar + " " + Tr("side passes") + ")" : ""), fg),
                (Tr("Turns") + ": " + plan.Turns + "  " + (plan.Wide ? Tr("U-turn") : Tr("Omega")) + (plan.Skip > 1 ? "  " + Tr("skip") + " " + (plan.Skip - 1) : ""), fg),
            };
            if (checks.Count > 0)
            {
                lines.Add(("   " + Tr("fit") + ": " + fits, Color.FromArgb(40, 150, 40)));
                if (oneSided > 0) lines.Add(("   " + Tr("one-sided omega") + ": " + oneSided, Color.FromArgb(200, 150, 0)));
                if (byHand > 0) lines.Add(("   " + Tr("by hand") + ": " + byHand, Color.FromArgb(150, 60, 190)));
                if (bad > 0) lines.Add(("   " + Tr("do not fit") + ": " + bad, Color.FromArgb(220, 30, 30)));
            }
            lines.Add(((plan.Headland == PlanHeadland.Ends ? Tr("U-turn strip") : Tr("Headland")) + ": " + (plan.HeadlandM * mf.m2FtOrM).ToString("0.0") + " " + mf.unitsFtM
                + " (" + Math.Round(plan.HeadlandM / setup.SwathM) + " × " + (setup.SwathM * mf.m2FtOrM).ToString("0.0") + ")", fg));
            if (plan.LeftoverM > 0.05)
                lines.Add((Tr("Narrow last pass") + ": " + ((setup.SwathM - plan.LeftoverM) * mf.m2FtOrM).ToString("0.0") + " " + mf.unitsFtM, fg));
            lines.Add((Tr("Time") + ": " + Time(plan.Minutes) + "   " + plan.FieldHa.ToString("0.0") + " ha", fg));

            using (var f = new Font("Segoe UI Semibold", 9.5f))
            {
                float y = 6, wMax = 0;
                foreach (var (text, _) in lines) wMax = Math.Max(wMax, g.MeasureString(text, f).Width);
                using (var back = new SolidBrush(Color.FromArgb(170, map.BackColor)))
                    g.FillRectangle(back, 4, 4, wMax + 10, lines.Count * 18 + 6);
                foreach (var (text, colour) in lines)
                {
                    using (var b = new SolidBrush(colour)) g.DrawString(text, f, b, 8, y);
                    y += 18;
                }
            }
        }

        private static double Distance(PointF a, PointF b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; }
        }
    }
}
