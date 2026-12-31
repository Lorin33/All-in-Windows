using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Island
{
    StalPanel scBuild;

    void OpenStal()
    {
        if (scBuild == null || scBuild.IsDisposed)
            scBuild = new StalPanel();
        if (scBuild.WindowState == FormWindowState.Minimized)
            scBuild.WindowState = FormWindowState.Normal;
        scBuild.Show();
        scBuild.Activate();
    }

    sealed partial class StalPanel : Form
    {
        public class Catalog
        {
            public Item[] items { get; set; }
        }

        public class Stat
        {
            public double value { get; set; }
            public bool bad { get; set; }
            public bool percent { get; set; }
        }

        public class Item
        {
            public string group { get; set; }
            public string rank { get; set; }
            public string id { get; set; }
            public string name { get; set; }
            public string icon { get; set; }
            public int type { get; set; }
            public int capacity { get; set; }
            public double eff { get; set; }
            public double shield { get; set; }
            public double[] bullet { get; set; }
            public string duration { get; set; }
            public string purpose { get; set; }
            public int priority { get; set; }
            public string compat { get; set; }
            public Dictionary<string, Stat> stats { get; set; }
            Bitmap picture;

            public Bitmap Picture()
            {
                if (picture == null)
                    using (var stream = new MemoryStream(Convert.FromBase64String(icon)))
                    using (var image = Image.FromStream(stream))
                        picture = new Bitmap(image);
                return picture;
            }

            public void Release()
            {
                if (picture != null)
                    picture.Dispose();
            }

            public string Label()
            {
                return name.Replace("Контейнер «", "«").Replace("Бронекостюм ", "");
            }

            public string Info()
            {
                if (type == 1)
                    return capacity
                        + " мест   •   защита "
                        + Num(shield)
                        + "%   •   эффективность "
                        + Num(eff)
                        + "%";
                return string.Join(
                    "   ",
                    stats
                        .OrderByDescending(s => s.Key == "Пулестойкость")
                        .Select(s => s.Key + " " + Signed(s.Value.value) + (s.Value.percent ? "%" : ""))
                );
            }
        }

        public class Slot
        {
            public string Id { get; set; }
            public int Level { get; set; }
            public int Quality { get; set; }

            public Bonus[] Extras { get; set; }

            public Slot()
            {
                Quality = 100;
                Extras = new Bonus[4];
            }
        }

        public class Build
        {
            public string Title { get; set; }
            public string[] Boosts { get; set; }
            public Slot[] Gear { get; set; }

            public Build()
            {
                Boosts = new string[boostCount];
                Gear = Enumerable.Range(0, 9).Select(i => new Slot()).ToArray();
            }
        }

        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 20000000 };
        readonly Dictionary<string, Item> catalog;
        readonly HashSet<string> percent = new HashSet<string>();
        readonly string[] hazards =
        {
            "Радиация",
            "Биологическое заражение",
            "Пси-излучение",
            "Температура",
            "Холод",
        };
        readonly Build[] builds = new Build[20];
        int current,
            selected = 1,
            page;
        Build Active
        {
            get { return builds[current]; }
        }
        const string key = "StalcraftBuild";

        static string Num(double v)
        {
            return v.ToString("0.##");
        }

        static string Signed(double v)
        {
            return v.ToString("+0.##;-0.##;0");
        }

        Item Find(Slot slot)
        {
            Item item;
            return slot != null && slot.Id != null && catalog.TryGetValue(slot.Id, out item) ? item : null;
        }

        int Capacity(Build b)
        {
            var box = Find(b.Gear[1]);
            return box == null ? 0 : box.capacity;
        }

        bool Valid(Build b)
        {
            if (
                b == null
                || b.Boosts == null
                || b.Boosts.Length != boostCount
                || b.Title != null && (b.Title.Length > 24 || b.Title.Any(char.IsControl))
            )
                return false;
            var unique = new HashSet<string>();
            foreach (var id in b.Boosts)
                if (id != null && (!catalog.ContainsKey(id) || catalog[id].type != 3 || !unique.Add(id)))
                    return false;
            if (b == null || b.Gear == null || b.Gear.Length != 9)
                return false;
            for (int i = 0; i < 9; i++)
            {
                var slot = b.Gear[i];
                var item = Find(slot);
                if (
                    slot == null
                    || slot.Quality < 85
                    || slot.Quality > 175
                    || slot.Level < 0
                    || slot.Level > 15
                    || (slot.Id != null && (item == null || item.type != Math.Min(i, 2)))
                )
                    return false;
                if (
                    slot.Extras == null
                    || slot.Extras.Length != 4
                    || slot.Extras.Any(x =>
                        x != null
                        && (
                            i < 2
                            || item == null
                            || !properties.Contains(x.Name)
                            || !(Math.Abs(x.Base) <= 1000)
                        )
                    )
                )
                    return false;
            }
            return true;
        }

        Build LoadBuild(int i)
        {
            var raw = Registry.GetValue(@"HKEY_CURRENT_USER\" + prefs, key + i, null) as string;
            if (!string.IsNullOrEmpty(raw) && raw.Length < 8000)
                try
                {
                    var b = json.Deserialize<Build>(raw);
                    if (Valid(b))
                        return b;
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
            return new Build();
        }

        void Save()
        {
            Snapshot();
            StoreTool(key + current, json.Serialize(Active));
            StoreTool(key, current);
            Invalidate();
        }

        double Get(Dictionary<string, double> totals, string n)
        {
            double v;
            return totals.TryGetValue(n, out v) ? v : 0;
        }

        Dictionary<string, double> Totals(Build b, int only = -1)
        {
            var totals = new Dictionary<string, double>();
            var box = Find(b.Gear[1]);
            for (int i = 0; i < 2 + Capacity(b); i++)
            {
                var slot = b.Gear[i];
                var item = Find(slot);
                if (item == null)
                    continue;
                if (only >= 0 && i != only)
                    continue;
                foreach (var pair in item.stats)
                {
                    string n = pair.Key;
                    var stat = pair.Value;
                    double value = stat.value;
                    if (i == 0 && n == "Пулестойкость" && slot.Level > 0)
                        value = item.bullet[slot.Level - 1];
                    if (i >= 2)
                    {
                        int q = slot.Quality;
                        // Penalties restart at each rarity boundary. Containment only affects positive buildup.
                        double penalty = q <= 100 ? q : 86 + (q - 101) % 15;
                        value *= (stat.bad ? penalty : q * (1 + .02 * slot.Level)) / 100;
                        value *= hazards.Contains(n)
                            ? (value > 0 && n != "Холод" ? 1 - box.shield / 100 : 1)
                            : box.eff / 100;
                    }
                    totals[n] = Get(totals, n) + value;
                }
                if (i >= 2)
                {
                    foreach (var extra in slot.Extras.Take(AllowedRolls(item, slot.Level)))
                    {
                        if (extra == null)
                            continue;
                        totals[extra.Name] =
                            Get(totals, extra.Name)
                            + extra.Base * slot.Quality / 100.0 * (1 + .02 * slot.Level) * box.eff / 100;
                    }
                }
            }
            for (int j = 0; j < boostCount; j++)
            {
                if (only >= 0 && only != j + boostStart)
                    continue;
                var id = b.Boosts[j];
                if (id == null)
                    continue;
                foreach (var pair in catalog[id].stats)
                    totals[pair.Key] = Get(totals, pair.Key) + pair.Value.value;
            }
            return totals;
        }

        double Ehp(Dictionary<string, double> t)
        {
            return (100 + Get(t, "Пулестойкость")) * (1 + Get(t, "Живучесть") / 100);
        }

        double Hps(Dictionary<string, double> t)
        {
            return Get(t, "Периодическое лечение") * (1 + Get(t, "Эффективность лечения") / 100)
                + (2.5 + Get(t, "Регенерация здоровья")) * .2;
        }

        static readonly Color bg = C(0x19191e),
            panel = C(0x24252e),
            tile = C(0x2a303c),
            ink = C(0xf4f5f8),
            muted = C(0xa6b1c3),
            accent = C(0xff9f68),
            mint = C(0x6ae4cc),
            red = C(0xff8181);
        readonly Dictionary<Rectangle, Action> hits = new Dictionary<Rectangle, Action>();
        Point hover = new Point(-1, -1);

        // One transform for drawing, child controls and pointer input.
        float LayoutScale
        {
            get { return Math.Max(.01f, Math.Min(ClientSize.Width / 1036f, ClientSize.Height / 702f)); }
        }
        int LayoutLeft
        {
            get { return (int)Math.Round((ClientSize.Width - 1036 * LayoutScale) / 2); }
        }
        int ExtraHeight
        {
            get { return Math.Max(0, (int)Math.Round(ClientSize.Height / LayoutScale) - 702); }
        }

        Rectangle ScaledBounds(Rectangle r)
        {
            float zoom = LayoutScale;
            return new Rectangle(
                LayoutLeft + (int)Math.Round(r.X * zoom),
                (int)Math.Round(r.Y * zoom),
                (int)Math.Round(r.Width * zoom),
                (int)Math.Round(r.Height * zoom)
            );
        }

        Rectangle WebArea
        {
            get
            {
                return new Rectangle(
                    12,
                    (int)(65 * LayoutScale),
                    ClientSize.Width - 24,
                    ClientSize.Height - (int)(103 * LayoutScale)
                );
            }
        }

        MouseEventArgs LogicalMouse(MouseEventArgs e)
        {
            return new MouseEventArgs(
                e.Button,
                e.Clicks,
                (int)Math.Floor((e.X - LayoutLeft) / LayoutScale),
                (int)Math.Floor(e.Y / LayoutScale),
                e.Delta
            );
        }

        readonly TextBox propertySearch = new TextBox
        {
            Visible = false,
            AccessibleName = "Поиск по свойствам",
            MaxLength = 60,
            BorderStyle = BorderStyle.None,
            ForeColor = Color.White,
            BackColor = tile,
            Font = new Font("Segoe UI", 10),
        };
        bool searching,
            previousPositive;
        string[] previousGroups;

        void SearchProperties(bool enable)
        {
            if (enable && !searching)
            {
                previousPositive = positiveOnly;
                previousGroups = closed.ToArray();
            }
            if (!enable && searching)
            {
                positiveOnly = previousPositive;
                closed.Clear();
                closed.UnionWith(previousGroups);
            }
            searching = enable;
            if (enable)
            {
                itemMode = false;
                closed.Clear();
                positiveOnly = false;
            }
            else
                propertySearch.Clear();
            page = 0;
            RefreshFields();
            if (enable)
            {
                propertySearch.Focus();
                propertySearch.SelectAll();
            }
            Invalidate();
        }

        void DuplicateArtifact()
        {
            if (selected < 2 || selected >= 2 + Capacity(Active) || Find(Active.Gear[selected]) == null)
                return;
            for (int i = 2; i < 2 + Capacity(Active); i++)
            {
                if (Find(Active.Gear[i]) == null)
                {
                    CopyArtifact(selected, i);
                    notice = "Копия в слоте " + (i - 1);
                    Invalidate();
                    return;
                }
            }
            notice = "Свободных слотов нет";
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x84 || WindowState != FormWindowState.Normal)
                return;
            long value = m.LParam.ToInt64();
            var p = PointToClient(new Point(unchecked((short)value), unchecked((short)(value >> 16))));
            bool left = p.X < 9,
                right = p.X >= Width - 9,
                top = p.Y < 9,
                bottom = p.Y >= Height - 9;
            int hit =
                top
                    ? (
                        left ? 13
                        : right ? 14
                        : 12
                    )
                : bottom
                    ? (
                        left ? 16
                        : right ? 17
                        : 15
                    )
                : left ? 10
                : right ? 11
                : 0;
            if (hit != 0)
                m.Result = new IntPtr(hit);
        }

        void EnableSizing()
        {
            MinimumSize = new Size(820, 560);
            ResizeRedraw = true;
            inputs[0].AccessibleName = "Уровень";
            inputs[1].AccessibleName = "Качество, %";
            profiles.AccessibleName = "Текущая сборка";
            baseline.AccessibleName = "Сравнить со сборкой";
            Controls.Add(propertySearch);
            propertySearch.TextChanged += delegate
            {
                page = 0;
                Invalidate();
            };
            propertySearch.Bounds = ScaledBounds(new Rectangle(575, 555, 366, 18));
            var layout = new Dictionary<Control, Rectangle>();
            foreach (Control c in new Control[] { inputs[0], inputs[1], profiles, baseline })
                layout.Add(c, c.Bounds);
            SizeChanged += delegate
            {
                if (WindowState == FormWindowState.Minimized)
                    return;
                foreach (var pair in layout)
                    pair.Key.Bounds = ScaledBounds(pair.Value);
                foreach (var view in websites)
                    if (view != null)
                        view.Bounds = WebArea;
                propertySearch.Bounds = ScaledBounds(new Rectangle(575, 555 + ExtraHeight, 366, 18));
            };
        }

        public StalPanel()
        {
            Text = "AIW   ·   STALCRAFT   /   Калькулятор сборок";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(1036, 702);
            StartPosition = FormStartPosition.CenterScreen;
            GameFrame(this, new Rectangle(0, 0, 164, 70), () => ScaledBounds(new Rectangle(0, 0, 164, 70)));
            FormClosing += delegate
            {
                ActiveControl = null;
            };
            MaximizeBox = false;
            DoubleBuffered = true;
            BackColor = bg;
            using (
                var r = new StreamReader(typeof(Island).Assembly.GetManifestResourceStream("StalcraftData"))
            )
                catalog = json.Deserialize<Catalog>(r.ReadToEnd()).items.ToDictionary(x => x.id);
            foreach (var item in catalog.Values)
            foreach (var pair in item.stats)
                if (pair.Value.percent)
                    percent.Add(pair.Key);
            SetupTools();
            var savedStars = Registry.GetValue(@"HKEY_CURRENT_USER\" + prefs, "StalcraftStars", "") as string;
            favorites.UnionWith((savedStars ?? "").Split(',').Where(catalog.ContainsKey));
            for (int i = 0; i < builds.Length; i++)
                builds[i] = LoadBuild(i);
            current = Math.Max(0, Math.Min(builds.Length - 1, ToolInt(key, 0)));
            Fields();
            StartTools();
            EnableSizing();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                help.Dispose();
            if (disposing && catalog != null)
                foreach (var item in catalog.Values)
                    item.Release();
            base.Dispose(disposing);
        }

        static readonly string[] ranks = { "Легенда", "Мастер", "Ветеран", "Сталкер", "Новичок", "Отмычка" };

        static Color RankColor(string rank)
        {
            int index = Array.IndexOf(ranks, rank);
            return index < 0
                ? muted
                : new[] { C(0xffcb70), C(0xff797f), C(0xc493ff), C(0x71afff), C(0x77dd9f), muted }[index];
        }

        readonly TextBox[] inputs = new TextBox[2];
        int drag = -1,
            slider = -1,
            scrollMax,
            grab = -1;
        bool moving;
        Point origin;
        Rectangle track = new Rectangle(995, 244, 16, 309),
            thumb;

        Rectangle Cell(int i)
        {
            return new Rectangle(18 + (i - 2) % 4 * 131, 202 + (i - 2) / 4 * 96, 123, 88);
        }

        int At(Point p)
        {
            for (int i = 2; i < 2 + Capacity(Active); i++)
                if (Cell(i).Contains(p))
                    return i;
            return -1;
        }

        void CopyArtifact(int from, int to)
        {
            if (from < 2 || to < 2 || to == from || Math.Max(from, to) >= Capacity(Active) + 2)
                return;
            var src = Active.Gear[from];
            if (Find(src) == null)
                return;
            Active.Gear[to] = new Slot
            {
                Id = src.Id,
                Quality = src.Quality,
                Level = src.Level,
                Extras = src
                    .Extras.Select(x => x == null ? null : new Bonus { Name = x.Name, Base = x.Base })
                    .ToArray(),
            };
            selected = to;
            Save();
            RefreshFields();
        }

        int Param(int i)
        {
            return i == 0 ? Active.Gear[selected].Level : Active.Gear[selected].Quality;
        }

        static int MinParam(int i)
        {
            return i == 0 ? 0 : 85;
        }

        static int MaxParam(int i)
        {
            return i == 0 ? 15 : 175;
        }

        void SetParam(int i, int n)
        {
            if (Param(i) == n)
                return;
            if (i == 0)
                Active.Gear[selected].Level = n;
            else
                Active.Gear[selected].Quality = n;
            Invalidate();
        }

        void Fields()
        {
            for (int j = 0; j < 2; j++)
            {
                int i = j;
                var box = new TextBox
                {
                    BorderStyle = BorderStyle.None,
                    Font = new Font("Segoe UI", 11, FontStyle.Bold),
                    TextAlign = HorizontalAlignment.Center,
                    MaxLength = 3,
                    BackColor = tile,
                    ForeColor = ink,
                    Width = 57,
                    Left = 448,
                    Top = 468 + 48 * i,
                };
                inputs[i] = box;
                Controls.Add(box);
                box.MouseClick += delegate
                {
                    box.SelectAll();
                };
                box.Enter += delegate
                {
                    box.SelectAll();
                };
                box.TextChanged += delegate
                {
                    int n;
                    if (!box.Focused)
                        return;
                    bool good = int.TryParse(box.Text, out n) && n >= MinParam(i) && n <= MaxParam(i);
                    box.ForeColor = good ? ink : red;
                    if (good)
                        SetParam(i, n);
                };
                box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        ActiveControl = null;
                        e.SuppressKeyPress = true;
                    }
                };
                box.Leave += delegate
                {
                    int n;
                    if (int.TryParse(box.Text, out n))
                        SetParam(i, Math.Max(MinParam(i), Math.Min(MaxParam(i), n)));
                    box.Text = Param(i).ToString();
                    box.ForeColor = ink;
                    Save();
                };
            }
            RefreshFields();
        }

        void RefreshFields()
        {
            propertySearch.Visible = searching && site == 0 && !itemMode;
            if (baseline != null)
                baseline.Visible = site == 0 && !itemMode;
            for (int i = 0; i < 2; i++)
            {
                var box = inputs[i];
                box.Visible =
                    site == 0
                    && Find(Active.Gear[selected]) != null
                    && (selected >= 2 || (selected == 0 && i == 0));
                box.Text = Param(i).ToString();
                box.ForeColor = ink;
            }
        }

        void Slide(int x)
        {
            int n =
                MinParam(slider)
                + (int)
                    Math.Round(
                        Math.Min(1, Math.Max(0, (x - 157) / 260.0)) * (MaxParam(slider) - MinParam(slider))
                    );
            SetParam(slider, n);
            inputs[slider].Text = n.ToString();
        }

        void ScrollTo(int value)
        {
            page = Math.Min(scrollMax, Math.Max(0, value));
            Invalidate();
        }

        void MoveThumb(int y)
        {
            ScrollTo(
                (int)
                    Math.Round(
                        (y - track.Y - grab) * scrollMax / (double)Math.Max(1, track.Height - thumb.Height)
                    )
            );
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(page - e.Delta / 120 * 3);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            e = LogicalMouse(e);
            if (site == 0 && e.Button == MouseButtons.Right)
            {
                for (int j = 0; j < boostCount; j++)
                    if (BoostRect(j).Contains(e.Location))
                        SetBoost(j, null);
                return;
            }
            if (e.Button != MouseButtons.Left)
                return;
            ActiveControl = null;
            origin = e.Location;
            drag = site == 0 ? At(origin) : -1;
            moving = false;
            if (drag >= 2 && Find(Active.Gear[drag]) == null)
                drag = -1;
            if (site == 0 && scrollMax > 0 && track.Contains(origin))
            {
                grab = thumb.Contains(origin) ? e.Y - thumb.Y : thumb.Height / 2;
                MoveThumb(e.Y);
                Capture = true;
                return;
            }
            for (int i = 0; i < 2; i++)
                if (inputs[i].Visible && new Rectangle(145, 461 + i * 48, 284, 34).Contains(origin))
                {
                    slider = i;
                    Slide(e.X);
                    Capture = true;
                    return;
                }
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            e = LogicalMouse(e);
            hover = e.Location;
            Hints(hover);
            if (slider >= 0)
                Slide(e.X);
            if (grab >= 0)
                MoveThumb(e.Y);
            if (drag >= 2 && (Math.Abs(e.X - origin.X) > 5 || Math.Abs(e.Y - origin.Y) > 5))
                moving = true;
            Cursor =
                moving ? Cursors.Cross
                : hits.Keys.Any(r => r.Contains(hover)) || track.Contains(hover) ? Cursors.Hand
                : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = new Point(-1, -1);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            e = LogicalMouse(e);
            if (e.Button != MouseButtons.Left)
                return;
            bool sliding = slider >= 0,
                scrolling = grab >= 0,
                copy = moving;
            int source = drag;
            moving = false;
            drag = slider = grab = -1;
            Capture = false;
            Invalidate();
            if (sliding)
            {
                Save();
                return;
            }
            if (scrolling)
                return;
            if (copy)
            {
                CopyArtifact(source, At(e.Location));
                return;
            }
            var action = hits.FirstOrDefault(h => h.Key.Contains(origin) && h.Key.Contains(e.Location)).Value;
            if (action != null)
            {
                action();
                if (!IsDisposed)
                {
                    RefreshFields();
                    Invalidate();
                }
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && (MouseButtons & MouseButtons.Left) != 0)
            {
                moving = false;
                drag = slider = grab = -1;
                Invalidate();
            }
        }

        void DrawCopy(Graphics g)
        {
            if (!moving || drag < 2)
                return;
            int target = At(hover);
            if (target >= 2 && target != drag)
            {
                var cell = Cell(target);
                Fill(g, cell, 12, Color.FromArgb(95, mint));
            }
            var r = new Rectangle(hover.X + 10, hover.Y - 54, 142, 48);
            Fill(g, r, 12, tile);
            g.DrawImage(Find(Active.Gear[drag]).Picture(), r.X + 4, r.Y + 4, 40, 40);
            Txt(
                g,
                target < 2 || target == drag ? "Копия"
                    : Find(Active.Gear[target]) == null ? "Вставить"
                    : "Заменить",
                new Rectangle(r.X + 47, r.Y, 93, 48),
                14,
                mint,
                true
            );
        }

        void Button(Graphics g, int x, int y, int w, string label, Action action, bool on = false)
        {
            var r = new Rectangle(x, y, w, 32);
            hits[r] = action;
            Fill(
                g,
                r,
                9,
                on ? accent
                    : r.Contains(hover) ? C(0x424c60)
                    : tile
            );
            Txt(g, label, r, 14, on ? bg : ink, true, 1);
        }

        void Assign(int index, Item item)
        {
            if (index >= boostStart)
            {
                SetBoost(index - boostStart, item);
                return;
            }
            if (item == null)
                itemMode = false;
            Active.Gear[index] = new Slot { Id = item == null ? null : item.id };
            selected = index;
            Save();
        }

        // Keep standard keyboard and dropdown behaviour while drawing the collapsed selector in AIW colours.
        sealed class FilterSelect : ComboBox
        {
            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (!IsHandleCreated || IsDisposed)
                    return;
                if (m.Msg == 15 || ((m.Msg == 792 || m.Msg == 791) && m.WParam != IntPtr.Zero))
                {
                    using (var g = m.Msg == 15 ? CreateGraphics() : Graphics.FromHdc(m.WParam))
                    {
                        using (var surface = new SolidBrush(bg))
                            g.FillRectangle(surface, ClientRectangle);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        var bounds = ClientRectangle;
                        Fill(g, bounds, 8, Focused ? accent : tile);
                        bounds.Inflate(-1, -1);
                        Fill(g, bounds, 7, tile);
                        string label = SelectedItem as string ?? "";
                        Txt(
                            g,
                            label,
                            new Rectangle(10, 0, Width - 34, Height),
                            14,
                            ranks.Contains(label) ? RankColor(label) : ink,
                            true
                        );
                        using (var pen = new Pen(muted, 1.8f))
                            g.DrawLines(
                                pen,
                                new[]
                                {
                                    new Point(Width - 22, Height / 2 - 2),
                                    new Point(Width - 17, Height / 2 + 3),
                                    new Point(Width - 12, Height / 2 - 2),
                                }
                            );
                    }
                }
            }
        }

        [System.Runtime.InteropServices.DllImport(
            "uxtheme.dll",
            CharSet = System.Runtime.InteropServices.CharSet.Unicode,
            ExactSpelling = true
        )]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string sub);

        sealed class PickerWindow : Form
        {
            public PickerWindow()
            {
                DoubleBuffered = true;
            }
        }

        ComboBox FilterBox(Form parent, int x, int w, string caption, IEnumerable<string> options)
        {
            var box = new FilterSelect
            {
                Left = x,
                Top = 82,
                Width = w,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 27,
                BackColor = tile,
                ForeColor = ink,
            };
            box.Items.Add(caption);
            foreach (var option in options)
                box.Items.Add(option);
            box.SelectedIndex = 0;
            box.DrawItem += (s, e) =>
            {
                if (e.Index < 0)
                    return;
                string label = (string)box.Items[e.Index];
                using (
                    var brush = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? C(0x364452) : tile)
                )
                    e.Graphics.FillRectangle(brush, e.Bounds);
                var r = e.Bounds;
                r.Inflate(-6, 0);
                Txt(e.Graphics, label, r, 14, ranks.Contains(label) ? RankColor(label) : ink, true);
            };
            parent.Controls.Add(box);
            return box;
        }

        readonly HashSet<string> favorites = new HashSet<string>();

        void Pick(int index)
        {
            int kind = index >= boostStart ? 3 : Math.Min(2, index);
            var entries = catalog
                .Values.Where(x => x.type == kind)
                .OrderBy(x => Array.IndexOf(ranks, x.rank))
                .ThenBy(x => x.name)
                .ToList();
            using (
                var dialog = new PickerWindow
                {
                    Text = "AIW   ·   " + new[] { "Броня", "Контейнер", "Артефакт", "Усиление" }[kind],
                    BackColor = bg,
                    ClientSize = new Size(850, 614),
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.CenterParent,
                    MaximizeBox = false,
                    MinimizeBox = false,
                    KeyPreview = true,
                }
            )
            using (var font = new Font("Segoe UI", 11))
            {
                GameFrame(dialog, new Rectangle(0, 0, 208, 74));
                bool starred = false;
                var starBox = new Rectangle(610, 23, 130, 34);
                var dismiss = new Rectangle(793, 23, 36, 34);
                var search = new TextBox
                {
                    Left = 254,
                    Top = 30,
                    Width = 312,
                    Font = font,
                    BackColor = tile,
                    ForeColor = ink,
                    BorderStyle = BorderStyle.None,
                };
                var list = new ListBox
                {
                    Bounds = new Rectangle(20, 132, 425, 460),
                    BackColor = panel,
                    ForeColor = ink,
                    BorderStyle = BorderStyle.None,
                    DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = 57,
                    IntegralHeight = false,
                };
                dialog.Controls.AddRange(new Control[] { search, list });
                list.HandleCreated += delegate
                {
                    SetWindowTheme(list.Handle, "DarkMode_Explorer", null);
                };
                var rank = FilterBox(dialog, 20, 166, "Все ранги", ranks);
                rank.Visible = kind != 2;
                var group = FilterBox(
                    dialog,
                    kind == 2 ? 20 : 198,
                    kind == 2 ? 275 : 208,
                    "Все типы",
                    entries.Select(x => x.group).Distinct().OrderBy(x => x)
                );
                group.Visible = true;
                var stat = FilterBox(
                    dialog,
                    kind == 2 ? 308
                        : kind == 1 ? 418
                        : 418,
                    kind == 2 ? 387
                        : kind == 1 ? 277
                        : 277,
                    "Все характеристики",
                    entries.SelectMany(x => x.stats.Keys).Distinct().OrderBy(x => x)
                );
                var clear = new Rectangle(707, 82, 123, 32);
                var choose = new Rectangle(480, 545, 330, 38);
                Action filter = delegate
                {
                    string query = search.Text.Trim();
                    list.BeginUpdate();
                    list.Items.Clear();
                    foreach (var item in entries.Where(x => !starred || favorites.Contains(x.id)))
                    {
                        if (
                            rank.SelectedIndex > 0 && item.rank != (string)rank.SelectedItem
                            || group.SelectedIndex > 0 && item.group != (string)group.SelectedItem
                            || stat.SelectedIndex > 0 && !item.stats.ContainsKey((string)stat.SelectedItem)
                        )
                            continue;
                        if (
                            (item.name + " " + item.id + " " + item.Info()).IndexOf(
                                query,
                                StringComparison.CurrentCultureIgnoreCase
                            ) >= 0
                        )
                            list.Items.Add(item);
                    }
                    if (list.Items.Count > 0)
                        list.SelectedIndex = 0;
                    list.EndUpdate();
                    dialog.Invalidate();
                };
                list.DrawItem += (s, e) =>
                {
                    if (e.Index < 0 || e.Index >= list.Items.Count)
                        return;
                    var item = (Item)list.Items[e.Index];
                    var r = e.Bounds;
                    var g = e.Graphics;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    bool active = (e.State & DrawItemState.Selected) != 0;
                    using (var brush = new SolidBrush(active ? C(0x46312c) : panel))
                        g.FillRectangle(brush, r);
                    if (active)
                        Fill(g, new Rectangle(0, r.Y + 6, 3, 45), 1, accent);
                    g.DrawImage(item.Picture(), 10, r.Y + 5, 47, 47);
                    Txt(g, item.name, new Rectangle(66, r.Y + 3, r.Width - 105, 26), 15, ink, true);
                    bool saved = favorites.Contains(item.id);
                    Txt(
                        g,
                        saved ? "★" : "☆",
                        new Rectangle(r.Right - 37, r.Y + 1, 33, 26),
                        18,
                        saved ? accent : muted,
                        false,
                        1
                    );
                    Txt(
                        g,
                        kind == 2
                            ? item.group
                            : item.rank + "    ·    " + (kind == 1 ? item.capacity + " мест" : item.group),
                        new Rectangle(66, r.Y + 29, 300, 22),
                        13,
                        kind == 2 ? muted : RankColor(item.rank),
                        true
                    );
                    Stat property;
                    if (
                        stat.SelectedIndex > 0
                        && item.stats.TryGetValue((string)stat.SelectedItem, out property)
                    )
                        Txt(
                            g,
                            Signed(property.value) + (property.percent ? "%" : ""),
                            new Rectangle(r.Width - 95, r.Y + 28, 85, 22),
                            14,
                            property.bad ? red : mint,
                            true,
                            2
                        );
                    else
                        Txt(g, item.id, new Rectangle(r.Width - 75, r.Y + 28, 60, 22), 12, muted, false, 2);
                };
                dialog.Paint += (s, e) =>
                {
                    var g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    Txt(
                        g,
                        new[] { "Выбор брони", "Контейнеры", "Артефакты", "Усиления" }[kind],
                        new Rectangle(18, 18, 190, 44),
                        20,
                        mint,
                        true
                    );
                    Fill(g, new Rectangle(210, 18, 383, 44), 11, tile);
                    using (var pen = new Pen(muted, 2))
                    {
                        g.DrawEllipse(pen, 227, 31, 13, 13);
                        g.DrawLine(pen, 238, 42, 245, 49);
                    }
                    Txt(g, list.Items.Count.ToString(), new Rectangle(741, 18, 49, 44), 15, ink, true, 1);
                    Fill(g, starBox, 9, starred ? accent : tile);
                    Txt(g, "★  Избранное", starBox, 14, starred ? bg : ink, true, 1);
                    Fill(g, dismiss, 9, tile);
                    Txt(g, "×", dismiss, 21, ink, false, 1);
                    Fill(g, clear, 8, tile);
                    Txt(g, "Сбросить", clear, 14, ink, true, 1);
                    Fill(g, new Rectangle(460, 132, 370, 460), 14, panel);
                    var item = list.SelectedItem as Item;
                    if (item == null)
                    {
                        Txt(
                            g,
                            "Измените запрос или фильтры",
                            new Rectangle(466, 310, 358, 40),
                            16,
                            muted,
                            false,
                            1
                        );
                        return;
                    }
                    g.DrawImage(item.Picture(), 475, 144, 65, 65);
                    Txt(g, item.Label(), new Rectangle(544, 147, 276, 24), 15, ink, true);
                    Txt(
                        g,
                        kind == 2 ? item.group : item.rank + "  ·  " + item.group,
                        new Rectangle(544, 173, 273, 24),
                        13,
                        kind == 2 ? muted : RankColor(item.rank),
                        true
                    );
                    int y = 215;
                    if (kind == 3)
                    {
                        Txt(
                            g,
                            item.purpose + "   ·   " + item.duration,
                            new Rectangle(473, y, 350, 28),
                            12,
                            accent,
                            true
                        );
                        y += 32;
                    }
                    if (kind == 1)
                    {
                        Txt(g, item.Info(), new Rectangle(473, y, 350, 28), 12, mint, true);
                        y += 32;
                    }
                    int step = Math.Min(25, (535 - y) / Math.Max(1, item.stats.Count));
                    foreach (var p in item.stats.OrderByDescending(x => x.Key == (string)stat.SelectedItem))
                    {
                        var value = p.Value;
                        Txt(
                            g,
                            p.Key,
                            new Rectangle(477, y, 230, step),
                            Math.Min(14, step - 1),
                            p.Key == (string)stat.SelectedItem ? accent : ink
                        );
                        Txt(
                            g,
                            Signed(value.value) + (value.percent ? "%" : ""),
                            new Rectangle(710, y, 100, step),
                            Math.Min(14, step - 1),
                            value.bad ? red : mint,
                            true,
                            2
                        );
                        y += step;
                    }
                    Fill(g, choose, 10, accent);
                    Txt(g, "Выбрать", choose, 15, bg, true, 1);
                };
                Action confirm = delegate
                {
                    if (list.SelectedItem != null)
                    {
                        Assign(index, (Item)list.SelectedItem);
                        dialog.Close();
                    }
                };
                Point press = new Point(-1, -1);
                dialog.MouseDown += (s, e) =>
                {
                    if (e.Button == MouseButtons.Left)
                        press = e.Location;
                };
                dialog.MouseUp += (s, e) =>
                {
                    if (e.Button != MouseButtons.Left)
                        return;
                    if (dismiss.Contains(press) && dismiss.Contains(e.Location))
                    {
                        dialog.Close();
                        return;
                    }
                    if (starBox.Contains(press) && starBox.Contains(e.Location))
                    {
                        starred = !starred;
                        filter();
                        return;
                    }
                    if (clear.Contains(press) && clear.Contains(e.Location))
                    {
                        starred = false;
                        rank.SelectedIndex = group.SelectedIndex = stat.SelectedIndex = 0;
                        filter();
                        search.Clear();
                        search.Focus();
                    }
                    else if (choose.Contains(press) && choose.Contains(e.Location))
                        confirm();
                };
                dialog.MouseMove += (s, e) =>
                    dialog.Cursor =
                        clear.Contains(e.Location)
                        || choose.Contains(e.Location)
                        || dismiss.Contains(e.Location)
                            ? Cursors.Hand
                            : Cursors.Default;
                list.MouseClick += (s, e) =>
                {
                    int i = list.IndexFromPoint(e.Location);
                    if (i < 0 || e.X < list.ClientSize.Width - 37 || e.Y - list.GetItemRectangle(i).Y > 28)
                        return;
                    string id = ((Item)list.Items[i]).id;
                    if (!favorites.Add(id))
                        favorites.Remove(id);
                    StoreTool("StalcraftStars", string.Join(",", favorites));
                    if (starred)
                        filter();
                    else
                        list.Invalidate();
                };
                list.MouseDoubleClick += (s, e) =>
                {
                    if (e.X < list.ClientSize.Width - 37 && list.IndexFromPoint(e.Location) >= 0)
                        confirm();
                };
                list.SelectedIndexChanged += delegate
                {
                    dialog.Invalidate();
                };
                search.TextChanged += delegate
                {
                    filter();
                };
                foreach (var box in new[] { rank, group, stat })
                    box.SelectedIndexChanged += delegate
                    {
                        filter();
                    };
                dialog.KeyDown += (s, e) =>
                {
                    if (rank.DroppedDown || group.DroppedDown || stat.DroppedDown)
                        return;
                    if (e.KeyCode == Keys.Enter)
                        confirm();
                    else if (e.KeyCode == Keys.Escape)
                        dialog.Close();
                    else if (
                        search.Focused
                        && list.Items.Count > 0
                        && (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
                    )
                        list.SelectedIndex = Math.Max(
                            0,
                            Math.Min(
                                list.Items.Count - 1,
                                list.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1)
                            )
                        );
                    else
                        return;
                    e.SuppressKeyPress = true;
                };
                filter();
                dialog.ShowDialog(this);
            }
        }

        void Card(Graphics g, int index, Rectangle r)
        {
            bool gear = index < 2,
                locked = index >= 2 + Capacity(Active);
            var slot = Active.Gear[index];
            var item = Find(slot);
            hints[r] =
                locked ? "Выберите контейнер большей вместимости"
                : item == null ? "Нажмите, чтобы выбрать предмет"
                : gear ? item.name
                : item.name + " · Перетащите для копирования";
            if (!locked)
                hits[r] = delegate
                {
                    if (item == null)
                        Pick(index);
                    else
                        selected = index;
                };
            Fill(
                g,
                r,
                12,
                locked ? bg
                    : selected == index ? accent
                    : r.Contains(hover) ? C(0x505c71)
                    : tile
            );
            r.Inflate(-2, -2);
            Fill(
                g,
                r,
                10,
                locked ? bg
                    : selected == index ? C(0x402c29)
                    : tile
            );
            if (locked)
            {
                Txt(g, item == null ? "—" : "Вне расчёта", r, 13, muted, false, 1);
                return;
            }
            if (gear)
            {
                int x = r.X + 65;
                if (item != null)
                    g.DrawImage(item.Picture(), r.X + 4, r.Y + 10, 58, 58);
                else
                    Txt(g, "+", new Rectangle(r.X, r.Y, 63, r.Height), 28, accent, true, 1);
                Txt(
                    g,
                    index == 0
                        ? item == null
                            ? "БРОНЯ"
                            : "БРОНЯ  ·  " + item.rank
                        : "КОНТЕЙНЕР",
                    new Rectangle(x, r.Y + 6, 172, 20),
                    12,
                    muted,
                    true
                );
                Txt(
                    g,
                    item == null ? "Выбрать" : item.Label(),
                    new Rectangle(x, r.Y + 24, r.Width - 71, 25),
                    15,
                    ink,
                    true
                );
                if (item != null)
                    Txt(
                        g,
                        index == 0
                            ? "Уровень  " + slot.Level
                            : item.capacity + " мест  ·  защита " + Num(item.shield) + "%",
                        new Rectangle(x, r.Y + 49, r.Width - 70, 20),
                        12,
                        accent
                    );
            }
            else
            {
                if (item != null)
                    g.DrawImage(item.Picture(), r.X + (r.Width - 46) / 2, r.Y, 46, 46);
                else
                    Txt(g, "+", new Rectangle(r.X, r.Y + 5, r.Width, 42), 24, accent, false, 1);
                Txt(
                    g,
                    item == null ? "Слот " + (index - 1) : item.name,
                    new Rectangle(r.X + 1, r.Y + 44, r.Width - 2, 21),
                    13,
                    item == null ? muted : ink,
                    true,
                    1
                );
                if (item != null)
                    Txt(
                        g,
                        "+" + slot.Level + "    " + slot.Quality + "%",
                        new Rectangle(r.X, r.Y + 64, r.Width, 18),
                        12,
                        accent,
                        false,
                        1
                    );
            }
        }

        void DrawParam(Graphics g, int i)
        {
            int y = 478 + 48 * i;
            double f = (Param(i) - MinParam(i)) / (double)(MaxParam(i) - MinParam(i));
            int pos = (int)Math.Round(f * 260);
            Txt(g, i == 0 ? "Уровень" : "Качество, %", new Rectangle(35, y - 17, 116, 34), 15, ink, true);
            Fill(g, new Rectangle(157, y - 3, 260, 6), 3, C(0x424c60));
            Fill(g, new Rectangle(157, y - 3, pos, 6), 3, accent);
            Fill(g, new Rectangle(148 + pos, y - 9, 18, 18), 9, accent);
            Fill(g, new Rectangle(153 + pos, y - 4, 8, 8), 4, bg);
            Fill(g, new Rectangle(439, y - 17, 75, 34), 9, tile);
        }

        void Details(Graphics g)
        {
            int i = selected;
            var slot = Active.Gear[i];
            var item = Find(slot);
            Fill(g, new Rectangle(18, 402, 516, 176), 14, panel);
            if (item == null)
            {
                Txt(g, "С чего начать", new Rectangle(38, 420, 460, 30), 18, ink, true);
                Txt(
                    g,
                    Capacity(Active) == 0
                        ? "Выберите контейнер, чтобы открыть ячейки артефактов."
                        : "Чтобы добавить артефакт, нажмите на пустую ячейку.",
                    new Rectangle(38, 454, 482, 28),
                    15,
                    muted
                );
                Txt(
                    g,
                    "Выберите предмет для настройки. Ctrl+Z отменяет изменение.",
                    new Rectangle(38, 482, 482, 28),
                    15,
                    muted
                );
                Button(
                    g,
                    38,
                    526,
                    195,
                    Capacity(Active) == 0 ? "Выбрать контейнер"
                        : i == 0 ? "Выбрать броню"
                        : "Добавить артефакт",
                    delegate
                    {
                        Pick(Capacity(Active) == 0 ? 1 : i);
                    }
                );
                return;
            }
            Txt(g, item.name, new Rectangle(34, 416, 288, 32), 16, ink, true);
            Button(
                g,
                330,
                416,
                104,
                "Заменить",
                delegate
                {
                    Pick(i);
                }
            );
            Button(
                g,
                442,
                416,
                76,
                "Убрать",
                delegate
                {
                    Assign(i, null);
                }
            );
            if (i == 1)
            {
                Txt(
                    g,
                    "Внутренняя защита   "
                        + Num(item.shield)
                        + "%        Эффективность   "
                        + Num(item.eff)
                        + "%",
                    new Rectangle(34, 458, 485, 28),
                    15,
                    accent,
                    true
                );
                Txt(
                    g,
                    item.stats.Count == 0
                        ? "Без дополнительных эффектов"
                        : string.Join(
                            "    ",
                            item.stats.Select(p =>
                                p.Key + " " + Signed(p.Value.value) + (p.Value.percent ? "%" : "")
                            )
                        ),
                    new Rectangle(34, 490, 485, 24),
                    14,
                    ink
                );
                Txt(
                    g,
                    "Ячейки за пределами вместимости не учитываются.",
                    new Rectangle(34, 526, 485, 28),
                    14,
                    muted
                );
                return;
            }
            DrawParam(g, 0);
            if (i >= 2)
                DrawParam(g, 1);
            else
                Txt(g, "Контейнеры   ·   " + item.compat, new Rectangle(34, 504, 485, 28), 14, muted);
            if (i == 0)
                Txt(g, "Уровень от 0 до 15", new Rectangle(34, 546, 485, 24), 13, muted);
            else
                QualityPresets(g, slot, item);
        }

        // EXBO RU reports buildup in hundredths. Frost bypasses internal protection.
        static int Limit(string n)
        {
            return n == "Холод" ? 20 : 10;
        }

        bool itemMode;

        void Effects()
        {
            itemMode = !itemMode;
            page = 0;
            Invalidate();
        }

        void DrawEffects(Graphics g, Item item)
        {
            var stats = Totals(Active, selected);
            scrollMax = 0;
            Fill(g, new Rectangle(550, 76, 468, 502 + ExtraHeight), 16, panel);
            Txt(g, "Вклад в сборку", new Rectangle(570, 88, 254, 32), 18, ink, true);
            Button(g, 860, 88, 138, "К итогам", Effects);
            g.DrawImage(item.Picture(), 570, 130, 62, 62);
            Txt(g, item.Label(), new Rectangle(644, 133, 355, 30), 17, ink, true);
            var slot = Active.Gear[selected];
            string caption =
                selected == 1
                    ? item.Info()
                    : item.group
                        + "    ·    Ур. "
                        + slot.Level
                        + (selected == 0 ? "    ·    " + item.rank : "    ·    " + slot.Quality + "%");
            Txt(g, caption, new Rectangle(644, 161, 365, 25), 13, accent, true);
            Txt(g, "ХАРАКТЕРИСТИКИ", new Rectangle(570, 201, 213, 27), 12, muted, true);
            Txt(g, "Базовые", new Rectangle(795, 201, 94, 27), 13, muted, false, 2);
            Txt(g, "В сборке", new Rectangle(890, 201, 107, 27), 13, muted, false, 2);
            int y = 235,
                step = Math.Min(30, (330 + ExtraHeight) / Math.Max(1, stats.Count));
            if (stats.Count == 0)
                Txt(
                    g,
                    selected == 1
                        ? "Контейнер меняет действие артефактов."
                        : "Задайте дополнительные свойства.",
                    new Rectangle(570, y, 420, 32),
                    15,
                    muted
                );
            foreach (var pair in stats)
            {
                Stat raw;
                if (!item.stats.TryGetValue(pair.Key, out raw))
                    raw = new Stat
                    {
                        value = slot.Extras.First(x => x != null && x.Name == pair.Key).Base,
                        percent = percent.Contains(pair.Key),
                    };
                string unit = raw.percent ? "%" : "";
                Txt(g, pair.Key, new Rectangle(570, y, 245, step), 14, ink);
                Txt(g, Signed(raw.value) + unit, new Rectangle(810, y, 79, step), 14, muted, false, 2);
                Txt(
                    g,
                    Signed(pair.Value) + unit,
                    new Rectangle(890, y, 107, step),
                    14,
                    raw.bad ? red : mint,
                    true,
                    2
                );
                y += step;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            hits.Clear();
            e.Graphics.TranslateTransform(LayoutLeft, 0);
            e.Graphics.ScaleTransform(LayoutScale, LayoutScale);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            hints.Clear();
            ToolHeader(g);
            if (site != 0)
            {
                Txt(
                    g,
                    "Онлайн-калькулятор   ·   Сборки на сайтах и в AIW сохраняются отдельно",
                    new Rectangle(14, 666 + ExtraHeight, 1010, 31),
                    13,
                    muted,
                    false,
                    1
                );
                return;
            }
            Card(g, 0, new Rectangle(18, 76, 253, 82));
            Card(g, 1, new Rectangle(281, 76, 253, 82));
            Txt(g, "Артефакты", new Rectangle(19, 164, 160, 32), 16, ink, true);
            int count = Active.Gear.Skip(2).Take(Capacity(Active)).Count(s => Find(s) != null);
            Txt(
                g,
                Capacity(Active) == 0 ? "Нужен контейнер" : "Занято   " + count + " / " + Capacity(Active),
                new Rectangle(270, 164, 264, 32),
                14,
                muted,
                false,
                2
            );
            for (int i = 0; i < 7; i++)
                Card(g, i + 2, Cell(i + 2));
            if (count == 0 && Capacity(Active) > 0)
                Txt(g, "Нажмите «+», чтобы добавить артефакт", new Rectangle(155, 164, 245, 32), 12, muted);
            if (Find(Active.Gear[selected]) != null)
                Button(g, 411, 313, 123, itemMode ? "К итогам" : "Свойства", Effects, itemMode);
            if (selected >= 2 && Find(Active.Gear[selected]) != null)
            {
                Button(g, 411, 350, 123, "Копировать", DuplicateArtifact);
                hints[new Rectangle(411, 350, 123, 32)] = "Ctrl+D · В первый пустой слот";
            }
            else
                Txt(g, "Автосохранение", new Rectangle(410, 345, 124, 31), 13, muted, false, 1);
            Details(g);
            var picked = Find(Active.Gear[selected]);
            if (itemMode && picked != null)
                DrawEffects(g, picked);
            else
                Results(g);
            BoostRow(g);
            Library(g);
            DrawCopy(g);
        }

#if WINTOOL_TEST
        public void Verify()
        {
            var originalSize = ClientSize;

            ClientSize = new Size(920, 620);
            Pump(50);
            Check(
                profiles.Left == ScaledBounds(new Rectangle(545, 19, 169, 32)).Left
                    && Math.Abs(LogicalMouse(new MouseEventArgs(MouseButtons.Left, 1, 460, 310, 0)).X - 518)
                        <= 1,
                "Resize calculator controls and hit targets"
            );
            ClientSize = new Size(1300, 620);
            Pump(40);
            var square = ScaledBounds(new Rectangle(5, 5, 60, 60));
            Check(square.Width == square.Height && LayoutLeft > 0, "Wide windows preserve aspect ratio");
            ClientSize = new Size(920, 830);
            Pump(40);
            Check(ExtraHeight >= 200 && LayoutLeft == 0, "Tall windows show more properties");
            ClientSize = originalSize;
            Pump(50);
            Assign(1, catalog.Values.First(x => x.name.Contains("Берлога-6")));
            Assign(0, catalog.Values.First(x => x.name.Contains("Авангард")));
            Active.Gear[0].Level = 15;
            var spiral = catalog.Values.First(x => x.name == "Спираль");
            Assign(2, spiral);
            DuplicateArtifact();
            Check(
                selected == 3 && Active.Gear[2].Id == Active.Gear[3].Id,
                "Duplicate to empty artifact slot"
            );
            Assign(3, null);
            selected = 2;
            Active.Gear[2].Level = 15;
            Active.Gear[2].Quality = 145;
            var t = Totals(Active);
            Check(
                Math.Abs(t["Скорость бега"] - 1.35 * 1.45 * 1.3) < .001
                    && Math.Abs(t["Радиация"] - 5.375) < .001,
                "Stalcraft upgrade and containment"
            );
            Assign(7, spiral);
            Check(
                Totals(Active)["Радиация"] > Limit("Радиация") && Totals(Active, 7)["Радиация"] < 10,
                "Stalcraft infection threshold and item contributions"
            );
            Assign(1, catalog.Values.First(x => x.capacity == 1));
            Check(
                Active.Gear[7].Id == spiral.id
                    && Math.Abs(Totals(Active)["Радиация"] - 25 * (1 - Find(Active.Gear[1]).shield / 100))
                        < .001,
                "Stalcraft overflow inactive"
            );
            Assign(1, catalog.Values.First(x => x.name.Contains("Берлога-6")));
            Assign(3, catalog.Values.First(x => x.name == "Виток"));
            Assign(4, catalog.Values.First(x => x.name == "Призма"));
            selected = 2;
            Save();
            Check(
                LoadBuild(0).Gear[2].Quality == 145 && Capacity(builds[1]) == 0,
                "Stalcraft independent saved profiles"
            );
            RefreshFields();
            Pump(60);
            var beforeSearch = scrollMax;
            OnKeyDown(new KeyEventArgs(Keys.Control | Keys.F));
            propertySearch.Text = "радиа";
            Pump(70);
            Check(
                propertySearch.Visible && scrollMax == 0 && hints.Values.Any(h => h.Contains("Радиация")),
                "Filter properties by text"
            );
            Snap(this, "sc-search");
            OnKeyDown(new KeyEventArgs(Keys.Escape));
            Pump(40);
            Check(!propertySearch.Visible && scrollMax == beforeSearch, "Escape restores filters");
            ClientSize = new Size(1190, 635);
            Pump(50);
            Snap(this, "sc-wide");
            ClientSize = new Size(920, 810);
            Pump(50);
            Snap(this, "sc-tall");
            ClientSize = originalSize;
            Pump(50);
            inputs[0].Focus();
            inputs[0].Text = "12";
            ActiveControl = null;
            inputs[1].Focus();
            inputs[1].Text = "160";
            ActiveControl = null;
            Check(Active.Gear[2].Level == 12 && Active.Gear[2].Quality == 160, "Stalcraft typed values");
            SendMessageTimeout(
                Handle,
                0x201,
                new IntPtr(1),
                new IntPtr(55 + (225 << 16)),
                2,
                500,
                out pointResult
            );
            SendMessageTimeout(
                Handle,
                0x200,
                new IntPtr(1),
                new IntPtr(447 + (225 << 16)),
                2,
                500,
                out pointResult
            );
            SendMessageTimeout(
                Handle,
                0x202,
                IntPtr.Zero,
                new IntPtr(447 + (225 << 16)),
                2,
                500,
                out pointResult
            );
            Check(
                selected == 5
                    && Active.Gear[5].Id == spiral.id
                    && Active.Gear[5].Level == 12
                    && Active.Gear[5].Quality == 160
                    && Active.Gear[2] != Active.Gear[5],
                "Stalcraft independent drag copy"
            );
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 417, 478, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 417, 478, 0));
            Check(Active.Gear[5].Level == 15 && Active.Gear[2].Level == 12, "Stalcraft level slider");
            Pump(70);
            OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 700, 400, -1200));
            Check(page > 0 && page == scrollMax, "Stalcraft scroll to final property");
            ClickTest(this, 1002, 245);
            Pump(50);
            Check(page == 0, "Stalcraft draggable scrollbar returns to first row");
            ClickTest(this, 468, 333);
            Pump(60);
            Check(itemMode, "Stalcraft inline property view");
            Snap(this, "sc-properties");
            ClickTest(this, 915, 102);
            Pump(60);
            Check(!itemMode, "Stalcraft return to totals");
            ClickTest(this, 55, 225);
            Pump(50);
            Check(selected == 2 && inputs[0].Text == "12", "Stalcraft select existing slot");
            ClickTest(this, 245, 526);
            Pump(50);
            Check(Active.Gear[2].Quality == 115, "Stalcraft quality slider");
            int before = Active.Gear[2].Quality;
            CopyArtifact(2, 8);
            Check(
                Active.Gear[8].Id == null && Active.Gear[2].Quality == before,
                "Stalcraft locked slot rejects copy"
            );
            foreach (int testIndex in new[] { 0, 2 })
            {
                bool valid = false;
                BeginInvoke(
                    new Action(
                        delegate
                        {
                            var dialog = OwnedForms.FirstOrDefault();
                            if (dialog == null)
                                return;
                            try
                            {
                                var filters = dialog.Controls.OfType<ComboBox>().ToArray();
                                var list = dialog.Controls.OfType<ListBox>().First();
                                var f = filters[testIndex == 0 ? 0 : 1];
                                f.SelectedIndex = 1;
                                var sample = (Item)list.Items[0];
                                var property = sample.stats.Keys.First();
                                filters[2].SelectedItem = property;
                                valid =
                                    list.Items.Count > 0
                                    && list.Items.Cast<Item>()
                                        .All(it =>
                                            (testIndex == 0 ? it.rank : it.group) == (string)f.SelectedItem
                                            && it.stats.ContainsKey(property)
                                        );
                                if (testIndex == 0)
                                    filters[2].SelectedIndex = 0;
                                dialog.Refresh();
                                using (var b = new Bitmap(dialog.Width, dialog.Height))
                                {
                                    dialog.DrawToBitmap(b, new Rectangle(Point.Empty, dialog.Size));
                                    b.Save("sc-filter" + testIndex + ".png");
                                }
                            }
                            finally
                            {
                                dialog.Close();
                            }
                        }
                    )
                );
                Pick(testIndex);
                Check(valid, "Stalcraft filters " + testIndex);
            }
            Pump(100);
            var oldBuild = json.Deserialize<Build>(
                "{\"Gear\":[" + string.Join(",", Enumerable.Repeat("{\"Quality\":100,\"Level\":0}", 9)) + "]}"
            );
            Check(Valid(oldBuild), "Existing calculator profiles migrate");
            var mandarin = catalog.Values.First(a => a.type == 3 && a.name == "Мандарин");
            double vitality = Get(Totals(Active), "Живучесть");
            SetBoost(0, mandarin);
            Check(
                Math.Abs(Get(Totals(Active), "Живучесть") - vitality - 1.8) < .001,
                "Stalcraft boost effect"
            );
            SetBoost(1, mandarin);
            Check(Active.Boosts[1] == null, "Duplicate boost rejected");
            Step(-1);
            Check(Active.Boosts[0] == null, "Undo boost");
            Step(1);
            Check(Active.Boosts[0] == mandarin.id, "Redo boost");
            var statName = "Пулестойкость";
            var previous = Get(Totals(Active), statName);
            Active.Gear[2].Extras[0] = new Bonus { Name = statName, Base = 2 };
            Save();
            Check(
                Math.Abs(Get(Totals(Active), statName) - previous - 2 * 1.15 * 1.24) < .001,
                "Artifact bonus scales by quality and level"
            );
            var decoded = Decode(Encode());
            Check(
                decoded != null && decoded.Boosts[0] == mandarin.id && decoded.Gear[2].Extras[0].Base == 2,
                "Build code round trip"
            );
            decoded.Boosts[0] = spiral.id;
            Check(!Valid(decoded), "Invalid boost rejected");
            CloneBuild();
            Check(
                current == 1 && compareTo == 0 && Active.Gear[2].Extras[0].Base == 2,
                "Duplicate build and compare"
            );
            Active.Gear[2].Extras[0].Base = 3;
            Save();
            Switch(0);
            Check(Active.Gear[2].Extras[0].Base == 2, "Independent profiles");
            SetBoost(1, catalog.Values.First(a => a.type == 3 && a.name == "Военная аптечка"));
            SetBoost(2, catalog.Values.First(a => a.type == 3 && a.name == "Грог"));
            Pump(60);
            ClickTest(this, 595, 249);
            Pump(50);
            Check(closed.Contains("Накопления"), "Collapse stats group");
            ClickTest(this, 595, 249);
            Pump(40);
            BeginInvoke(
                new Action(
                    delegate
                    {
                        var d = OwnedForms.FirstOrDefault();
                        if (d != null)
                        {
                            d.Refresh();
                            Snap(d, "sc-boosts");
                            d.Close();
                        }
                    }
                )
            );
            Pick(12);
            Pump(100);
            using (var shot = new Bitmap(Width, Height))
            {
                DrawToBitmap(shot, new Rectangle(Point.Empty, Size));
                shot.Save("sc-build.png");
            }
            int found = 0;
            BeginInvoke(
                new Action(
                    delegate
                    {
                        var dialog = OwnedForms.FirstOrDefault();
                        if (dialog == null)
                            return;
                        try
                        {
                            var input = dialog.Controls.OfType<TextBox>().First();
                            input.Text = "Спираль";
                            found = dialog.Controls.OfType<ListBox>().First().Items.Count;
                            ClickTest(dialog, 630, 562);
                        }
                        finally
                        {
                            dialog.Close();
                        }
                    }
                )
            );
            Pick(6);
            Check(Active.Gear[6].Id == spiral.id, "Stalcraft add from filtered preview");
            Check(found > 0 && found < 10, "Stalcraft search by artifact name");
        }
#endif
    }
}
