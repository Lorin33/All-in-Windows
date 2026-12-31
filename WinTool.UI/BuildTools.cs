using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

partial class Island
{
    sealed partial class StalPanel
    {
        const int boostStart = 9,
            boostCount = 12;
        readonly Dictionary<int, List<string>> history = new Dictionary<int, List<string>>();
        readonly Dictionary<int, int> position = new Dictionary<int, int>();
        readonly HashSet<string> properties = new HashSet<string>();
        readonly HashSet<string> closed = new HashSet<string>();
        ComboBox profiles,
            baseline;
        bool populating;
        string notice = "";
        int compareTo,
            site;
        readonly ToolTip help = new ToolTip { InitialDelay = 350, ReshowDelay = 80 };
        readonly Dictionary<Rectangle, string> hints = new Dictionary<Rectangle, string>();
        string previousHint;

        void Hints(Point p)
        {
            var message = hints.FirstOrDefault(x => x.Key.Contains(p)).Value ?? "";
            if (message == previousHint)
                return;
            previousHint = message;
            help.SetToolTip(this, message);
        }

        string ProfileName(int i)
        {
            var name = builds[i].Title;
            if (!string.IsNullOrWhiteSpace(name))
                return name;
            return "Сборка " + (char)('A' + i);
        }

        void SetupTools()
        {
            foreach (var item in catalog.Values)
            foreach (var n in item.stats.Keys)
                properties.Add(n);
        }

        void StartTools()
        {
            compareTo = current == 0 ? 1 : 0;
            profiles = FilterBox(this, 545, 169, "", new string[0]);
            profiles.Top = 19;
            baseline = FilterBox(this, 801, 197, "", new string[0]);
            baseline.Top = 88;
            profiles.SelectedIndexChanged += delegate
            {
                if (!populating && profiles.SelectedIndex >= 0)
                    Switch(profiles.SelectedIndex);
            };
            baseline.SelectedIndexChanged += delegate
            {
                if (!populating && baseline.SelectedIndex >= 0)
                {
                    compareTo = baseline.SelectedIndex;
                    page = 0;
                    Invalidate();
                }
            };
            foreach (var control in new[] { profiles, baseline })
            {
                control.MaxDropDownItems = 12;
                control.IntegralHeight = true;
            }
            RefreshNames();
            Snapshot();
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (site != 0 || profiles.DroppedDown || baseline.DroppedDown)
                    return;
                if (e.KeyCode == Keys.Escape && propertySearch.Visible)
                    SearchProperties(false);
                else if (e.KeyCode == Keys.Escape && itemMode)
                {
                    Effects();
                    RefreshFields();
                }
                else if (e.Control && e.KeyCode == Keys.F)
                    SearchProperties(true);
                else if (inputs.Any(f => f.Focused) || propertySearch.Focused)
                    return;
                else if (e.Control && e.KeyCode == Keys.Z)
                    Step(-1);
                else if (e.Control && e.KeyCode == Keys.Y)
                    Step(1);
                else if (e.Control && e.KeyCode == Keys.D)
                    DuplicateArtifact();
                else if (e.KeyCode == Keys.F2)
                    Rename();
                else if (e.KeyCode == Keys.Delete && selected >= 2)
                {
                    Assign(selected, null);
                    RefreshFields();
                    Invalidate();
                }
                else if (e.Alt && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D7)
                {
                    int i = 2 + (int)e.KeyCode - (int)Keys.D1;
                    if (i < 2 + Capacity(Active))
                    {
                        if (Find(Active.Gear[i]) == null)
                            Pick(i);
                        else
                            selected = i;
                        RefreshFields();
                        Invalidate();
                    }
                }
                else if (!profiles.Focused && !baseline.Focused && e.KeyCode == Keys.PageDown)
                    ScrollTo(page + 12 + ExtraHeight / 26);
                else if (!profiles.Focused && !baseline.Focused && e.KeyCode == Keys.PageUp)
                    ScrollTo(page - 12 - ExtraHeight / 26);
                else
                    return;
                e.SuppressKeyPress = true;
            };
        }

        void RefreshNames()
        {
            populating = true;
            profiles.Items.Clear();
            baseline.Items.Clear();
            for (int i = 0; i < builds.Length; i++)
            {
                profiles.Items.Add(ProfileName(i));
                baseline.Items.Add(i == current ? "Без сравнения" : ProfileName(i));
            }
            profiles.SelectedIndex = current;
            baseline.SelectedIndex = compareTo;
            populating = false;
        }

        void Switch(int i)
        {
            if (compareTo == i)
                compareTo = current;
            current = i;
            selected = 1;
            itemMode = false;
            page = 0;
            notice = "";
            RefreshNames();
            Snapshot();
            StoreTool(key, current);
            RefreshFields();
            Invalidate();
        }

        void Snapshot()
        {
            var raw = json.Serialize(Active);
            if (!history.ContainsKey(current))
            {
                history[current] = new List<string> { raw };
                position[current] = 0;
                return;
            }
            var h = history[current];
            int i = position[current];
            if (h[i] == raw)
                return;
            h.RemoveRange(i + 1, h.Count - i - 1);
            h.Add(raw);
            if (h.Count > 51)
                h.RemoveAt(0);
            position[current] = h.Count - 1;
            notice = "";
        }

        void Step(int direction)
        {
            var list = history[current];
            int next = position[current] + direction;
            if (next < 0 || next >= list.Count)
                return;
            position[current] = next;
            builds[current] = json.Deserialize<Build>(list[next]);
            if (selected >= 2 + Capacity(Active))
                selected = 1;
            itemMode = false;
            Save();
            RefreshNames();
            RefreshFields();
            notice = direction < 0 ? "Изменение отменено" : "Изменение повторено";
        }

        void CloneBuild()
        {
            int i = Array.FindIndex(
                builds,
                x =>
                    x != Active
                    && string.IsNullOrWhiteSpace(x.Title)
                    && x.Gear.All(t => t.Id == null)
                    && x.Boosts.All(t => t == null)
            );
            if (i < 0)
            {
                MessageBox.Show(this, "Все 20 сборок заняты. Освободите одну из них.", "Сборки");
                return;
            }
            int original = current;
            var clone = json.Deserialize<Build>(json.Serialize(Active));
            var text = ProfileName(current);
            clone.Title = text.Substring(0, Math.Min(15, text.Length)) + " · копия";
            Switch(i);
            builds[i] = clone;
            compareTo = original;
            Save();
            RefreshNames();
            RefreshFields();
            notice = "Копия сохранена";
        }

        string Encode()
        {
            return "AIW-SC1."
                + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json.Serialize(Active)));
        }

        Build Decode(string code)
        {
            if (code == null || code.Length > 16000 || !code.StartsWith("AIW-SC1.", StringComparison.Ordinal))
                return null;
            var text = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(code.Substring(8)));
            if (text.Length > 7900)
                return null;
            var b = new System.Web.Script.Serialization.JavaScriptSerializer
            {
                RecursionLimit = 10,
                MaxJsonLength = 8000,
            }.Deserialize<Build>(text);
            return Valid(b) ? b : null;
        }

        void ClipboardBuild(bool import)
        {
            try
            {
                if (!import)
                {
                    Clipboard.SetText(Encode());
                    notice = "Код скопирован";
                    return;
                }
                var b = Decode(Clipboard.GetText().Trim());
                if (b == null)
                    throw new FormatException();
                if (
                    MessageBox.Show(
                        this,
                        "Заменить «" + ProfileName(current) + "» сборкой из буфера обмена?",
                        "Импорт AIW",
                        MessageBoxButtons.YesNo
                    ) != DialogResult.Yes
                )
                    return;
                builds[current] = b;
                selected = 1;
                itemMode = false;
                Save();
                RefreshNames();
                RefreshFields();
                notice = "Импорт завершён";
            }
            catch (Exception)
            {
                MessageBox.Show(
                    this,
                    import
                        ? "Нужен корректный код сборки AIW-SC1 из буфера обмена."
                        : "Не удалось записать код в буфер обмена.",
                    "Обмен сборками"
                );
            }
        }

        Form Popup(string title, int width, int height)
        {
            var dialog = new PickerWindow
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                BackColor = bg,
                ClientSize = new Size(width, height),
                KeyPreview = true,
                FormBorderStyle = FormBorderStyle.None,
            };
            GameFrame(dialog, new Rectangle(0, 0, width - 54, 52));
            dialog.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                    dialog.Close();
            };
            var close = new Rectangle(width - 50, 11, 34, 32);
            dialog.MouseUp += (s, e) =>
            {
                if (close.Contains(e.Location))
                    dialog.Close();
            };
            dialog.Paint += (s, e) =>
            {
                e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Txt(e.Graphics, title, new Rectangle(16, 7, width - 75, 38), 17, accent, true);
                Fill(e.Graphics, close, 9, tile);
                Txt(e.Graphics, "×", close, 19, ink, true, 1);
            };
            return dialog;
        }

        Button Command(Form dialog, string title, int x, int y, int width)
        {
            var button = new Button
            {
                Bounds = new Rectangle(x, y, width, 34),
                Text = title,
                BackColor = accent,
                ForeColor = bg,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            button.FlatAppearance.BorderSize = 0;
            dialog.Controls.Add(button);
            return button;
        }

        TextBox Field(Form dialog, int x, int y, int w, string value)
        {
            var box = new TextBox
            {
                Left = x,
                Top = y,
                Width = w,
                Font = new Font("Segoe UI", 12),
                BackColor = tile,
                ForeColor = ink,
                BorderStyle = BorderStyle.FixedSingle,
                Text = value,
            };
            dialog.Controls.Add(box);
            return box;
        }

        void Rename()
        {
            using (var d = Popup("Название сборки", 360, 164))
            {
                var name = Field(d, 20, 60, 320, ProfileName(current));
                name.MaxLength = 24;
                var ok = Command(d, "Сохранить", 20, 108, 320);
                d.AcceptButton = ok;
                ok.Click += delegate
                {
                    Active.Title = name.Text.Trim();
                    Save();
                    RefreshNames();
                    d.Close();
                };
                d.ShowDialog(this);
            }
        }

        void ToolHeader(Graphics g)
        {
            Txt(g, "STALCRAFT", new Rectangle(18, 16, 146, 40), 22, accent, true);
            Button(
                g,
                175,
                20,
                92,
                "AIW",
                delegate
                {
                    ShowSite(0);
                },
                site == 0
            );
            Button(
                g,
                274,
                20,
                108,
                "SC Tools",
                delegate
                {
                    ShowSite(1);
                },
                site == 1
            );
            Button(
                g,
                389,
                20,
                138,
                "Stalzone Wiki",
                delegate
                {
                    ShowSite(2);
                },
                site == 2
            );
            if (site == 0)
            {
                Button(
                    g,
                    722,
                    20,
                    42,
                    "↶",
                    delegate
                    {
                        Step(-1);
                    }
                );
                Button(
                    g,
                    770,
                    20,
                    42,
                    "↷",
                    delegate
                    {
                        Step(1);
                    }
                );
                hints[new Rectangle(722, 20, 42, 32)] = "Отменить • Ctrl+Z";
                hints[new Rectangle(770, 20, 42, 32)] = "Повторить • Ctrl+Y";
                Button(
                    g,
                    819,
                    20,
                    108,
                    "Очистить",
                    delegate
                    {
                        if (
                            MessageBox.Show(
                                this,
                                "Очистить «" + ProfileName(current) + "»?",
                                "STALCRAFT",
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Question
                            ) == DialogResult.Yes
                        )
                        {
                            builds[current] = new Build();
                            selected = 1;
                            itemMode = false;
                            page = 0;
                            Save();
                            RefreshNames();
                        }
                    }
                );
            }
            else
            {
                Button(
                    g,
                    550,
                    20,
                    116,
                    "Обновить",
                    delegate
                    {
                        ShowSite(site, true);
                    }
                );
                Button(g, 676, 20, 150, "В браузере ↗", LaunchSite);
            }
            Button(
                g,
                938,
                20,
                36,
                "−",
                delegate
                {
                    WindowState = FormWindowState.Minimized;
                }
            );
            Button(g, 982, 20, 36, "×", Close);
        }

        void Library(Graphics g)
        {
            Fill(g, new Rectangle(550, 588 + ExtraHeight, 468, 94), 14, panel);
            Txt(
                g,
                string.IsNullOrEmpty(notice) ? "Мои сборки   ·   " + (current + 1) + " / 20" : notice,
                new Rectangle(566, 595 + ExtraHeight, 258, 32),
                14,
                ink,
                true
            );
            Txt(g, "Сохранено на ПК", new Rectangle(809, 595 + ExtraHeight, 191, 32), 13, muted, false, 2);
            Button(g, 564, 635 + ExtraHeight, 123, "Название", Rename);
            Button(g, 695, 635 + ExtraHeight, 78, "Копия", CloneBuild);
            Button(
                g,
                781,
                635 + ExtraHeight,
                114,
                "Код сборки",
                delegate
                {
                    ClipboardBuild(false);
                }
            );
            Button(
                g,
                903,
                635 + ExtraHeight,
                99,
                "Импорт",
                delegate
                {
                    ClipboardBuild(true);
                }
            );
            hints[new Rectangle(781, 635 + ExtraHeight, 114, 32)] =
                "Скопировать код сборки AIW в буфер обмена";
            hints[new Rectangle(903, 635 + ExtraHeight, 99, 32)] = "Импортировать код AIW из буфера обмена";
        }

        void BoostRow(Graphics g)
        {
            Fill(g, new Rectangle(18, 588, 516, 94), 14, panel);
            Txt(g, "Усиления", new Rectangle(33, 594, 111, 30), 16, ink, true);
            Txt(g, "ЛКМ — выбрать   ·   ПКМ — убрать", new Rectangle(151, 594, 363, 30), 13, muted, false, 2);
            for (int j = 0; j < boostCount; j++)
            {
                int n = j;
                var r = BoostRect(j);
                hits[r] = delegate
                {
                    Pick(boostStart + n);
                };
                var id = Active.Boosts[j];
                Fill(g, r, 9, r.Contains(hover) ? C(0x48515f) : tile);
                if (id == null)
                {
                    Txt(g, "+", r, 18, muted, true, 1);
                    continue;
                }
                var it = catalog[id];
                g.DrawImage(it.Picture(), r);
                hints[r] = it.name + "   ·   " + it.duration + Environment.NewLine + it.Info();
            }
        }

        Rectangle BoostRect(int i)
        {
            return new Rectangle(32 + i * 41, 631, 36, 36);
        }

        void SetBoost(int i, Item it)
        {
            if (it != null && Active.Boosts.Contains(it.id))
            {
                notice = "Усиление уже добавлено";
                return;
            }
            Active.Boosts[i] = it == null ? null : it.id;
            Save();
        }

        static int AllowedRolls(Item item, int level)
        {
            return level / 5 + (item.name == "Рубик" ? 1 : 0);
        }

        void QualityPresets(Graphics g, Slot slot, Item item)
        {
            string[] tiers = { "Обычный", "Необычный", "Особый", "Редкий", "Исключительный", "Легендарный" };
            Color[] colors = { muted, C(0x7be6ac), C(0x7dbaff), C(0xc196ff), C(0xff797f), C(0xffca69) };
            int tier = Math.Max(0, (slot.Quality - 86) / 15);
            for (int j = 0; j < 6; j++)
            {
                int n = j;
                var r = new Rectangle(34 + j * 26, 547, 23, 23);
                Fill(g, r, 7, tier == j || r.Contains(hover) ? colors[j] : tile);
                r.Inflate(-5, -5);
                Fill(g, r, 5, colors[j]);
                r.Inflate(5, 5);
                hits[r] = delegate
                {
                    slot.Quality = 100 + 15 * n;
                    Save();
                };
                hints[r] = tiers[j] + "   " + (100 + 15 * j) + "%";
            }
            Txt(g, tiers[tier], new Rectangle(193, 545, 144, 26), 13, colors[tier], true);
            int count = AllowedRolls(item, slot.Level);
            var edit = new Rectangle(345, 544, 170, 28);
            Fill(g, edit, 8, tile);
            Txt(
                g,
                count == 0
                    ? "Бонусы с уровня 5"
                    : "Доп. свойства   " + slot.Extras.Take(count).Count(x => x != null) + " / " + count,
                edit,
                13,
                count == 0 ? muted : accent,
                true,
                1
            );
            if (count > 0)
                hits[edit] = delegate
                {
                    EditExtras(item, slot, count);
                };
        }

        public class Bonus
        {
            public string Name { get; set; }
            public double Base { get; set; }
        }

        void EditExtras(Item item, Slot slot, int count)
        {
            using (var d = Popup("Доп. свойства   /   " + item.name, 498, 178 + count * 47))
            {
                var stats = new ComboBox[count];
                var values = new TextBox[count];
                var options = properties.Except(hazards).Except(item.stats.Keys).OrderBy(n => n).ToList();
                for (int j = 0; j < count; j++)
                {
                    var b = slot.Extras[j];
                    stats[j] = FilterBox(d, 18, 323, "Без бонуса", options);
                    stats[j].Top = 95 + 47 * j;
                    if (b != null)
                        stats[j].SelectedItem = b.Name;
                    values[j] = Field(d, 353, 96 + 47 * j, 123, b == null ? "" : b.Base.ToString());
                }
                d.Paint += (s, e) =>
                {
                    Txt(
                        e.Graphics,
                        "Укажите базовые значения при 100% и уровне 0.",
                        new Rectangle(17, 45, 470, 22),
                        14,
                        ink
                    );
                    Txt(
                        e.Graphics,
                        "Возможность выпадения бонуса проверьте в игре.",
                        new Rectangle(17, 66, 470, 22),
                        13,
                        muted
                    );
                };
                var ok = Command(d, "Применить", 18, d.Height - 57, 458);
                ok.Click += delegate
                {
                    var chosen = new HashSet<string>();
                    var edits = new Bonus[4];
                    for (int j = 0; j < count; j++)
                    {
                        if (stats[j].SelectedIndex == 0)
                            continue;
                        string n = (string)stats[j].SelectedItem;
                        double v;
                        if (
                            !chosen.Add(n)
                            || !double.TryParse(
                                values[j].Text.Replace(',', '.'),
                                NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                                CultureInfo.InvariantCulture,
                                out v
                            )
                            || !(Math.Abs(v) <= 1000)
                            || v == 0
                        )
                        {
                            MessageBox.Show(
                                d,
                                "Выберите разные свойства и введите ненулевые значения.",
                                "Доп. свойства"
                            );
                            return;
                        }
                        edits[j] = new Bonus { Name = n, Base = v };
                    }
                    slot.Extras = edits;
                    Save();
                    d.Close();
                };
                d.ShowDialog(this);
            }
        }

        string Section(string n)
        {
            if (hazards.Contains(n) || n == "Отравление" || n == "Горение" || n == "Кровотечение")
                return "Накопления";
            if (n.StartsWith("Реакция"))
                return "Реакции на аномалии";
            if (
                n.Contains("Скорость")
                || n == "Переносимый вес"
                || n.ToLowerInvariant().Contains("выносливост")
            )
                return "Мобильность";
            if (
                n.Contains("Защита")
                || n.Contains("Сопротивление")
                || n == "Химзащита"
                || n == "Электрозащита"
            )
                return "Защита";
            if (
                n == "Живучесть"
                || n == "Стойкость"
                || n == "Пулестойкость"
                || n.Contains("лечени")
                || n.Contains("здоровья")
            )
                return "Выживаемость";
            return "Прочее";
        }

        void Sources(string n)
        {
            var rows = new List<string>();
            for (int i = 0; i < 9 + boostCount; i++)
            {
                string id = i < 9 ? Active.Gear[i].Id : Active.Boosts[i - 9];
                if (id == null)
                    continue;
                double value = Get(Totals(Active, i), n);
                if (Math.Abs(value) > .00001)
                    rows.Add(
                        (
                            i < 2 ? ""
                            : i < 9 ? "Слот " + (i - 1) + "    "
                            : "Усиление    "
                        )
                            + catalog[id].Label()
                            + "      "
                            + Signed(value)
                            + (percent.Contains(n) ? "%" : "")
                    );
            }
            if (rows.Count == 0)
                rows.Add("В текущей сборке нет таких эффектов.");
            using (var d = Popup(n + "   /   Источники", 510, Math.Min(575, 93 + rows.Count * 32)))
            {
                var list = new ListBox
                {
                    Bounds = new Rectangle(15, 54, 480, d.Height - 67),
                    BackColor = panel,
                    ForeColor = ink,
                    BorderStyle = BorderStyle.None,
                    Font = new Font("Segoe UI", 10),
                    IntegralHeight = false,
                    DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = 30,
                };
                list.Items.AddRange(rows.ToArray());
                list.DrawItem += (s, e) =>
                {
                    if (e.Index >= 0)
                        Txt(e.Graphics, rows[e.Index], e.Bounds, 14, ink);
                };
                d.Controls.Add(list);
                d.ShowDialog(this);
            }
        }

        bool positiveOnly;

        void Results(Graphics g)
        {
            var t = Totals(Active);
            bool compare = current != compareTo;
            var other = compare ? Totals(builds[compareTo]) : new Dictionary<string, double>();
            Fill(g, new Rectangle(550, 76, 468, 502 + ExtraHeight), 16, panel);
            Txt(g, "Итог сборки", new Rectangle(566, 87, 160, 32), 18, ink, true);
            Txt(g, "Сравнить", new Rectangle(708, 87, 85, 32), 13, muted, false, 2);
            var names = new[] { "Приведённое HP", "Лечение / с", "Прив. лечение / с" };
            double[] actual = { Ehp(t), Hps(t), Ehp(t) * Hps(t) / 100 };
            double[] old = { Ehp(other), Hps(other), Ehp(other) * Hps(other) / 100 };
            for (int i = 0; i < 3; i++)
            {
                int x = 564 + 149 * i;
                Fill(g, new Rectangle(x, 129, 141, 72), 10, tile);
                Txt(g, names[i], new Rectangle(x + 6, 133, 132, 22), 13, muted, true, 1);
                double v = actual[i],
                    diff = v - old[i];
                Txt(g, Num(v) + (i == 1 ? "%" : ""), new Rectangle(x, 151, 141, 28), 19, ink, true, 1);
                if (compare)
                    Txt(
                        g,
                        Signed(diff) + (i == 1 ? "%" : ""),
                        new Rectangle(x, 179, 141, 19),
                        12,
                        diff < 0 ? red : mint,
                        true,
                        1
                    );
            }
            var groups = new[]
            {
                "Накопления",
                "Выживаемость",
                "Мобильность",
                "Защита",
                "Реакции на аномалии",
                "Прочее",
            };
            var rows = new List<string>();
            var keys = hazards
                .Concat(t.Keys)
                .Concat(other.Keys)
                .Where(n =>
                    !searching
                    || n.IndexOf(propertySearch.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0
                )
                .Distinct()
                .Where(x => !positiveOnly || Math.Abs(Get(t, x)) > .00001 || Math.Abs(Get(other, x)) > .00001)
                .ToList();
            foreach (string group in groups)
            {
                var sub = keys.Where(x => Section(x) == group)
                    .OrderByDescending(x => x == "Пулестойкость" || x == "Живучесть")
                    .ToList();
                if (sub.Count == 0)
                    continue;
                rows.Add(group);
                if (!closed.Contains(group))
                    rows.AddRange(sub);
            }
            int capacity = 12 + ExtraHeight / 26;
            track.Height = 309 + ExtraHeight;
            scrollMax = Math.Max(0, rows.Count - capacity);
            page = Math.Min(scrollMax, page);
            var all = new Rectangle(563, 208, 132, 28);
            var hide = new Rectangle(700, 208, 112, 28);
            Txt(g, closed.Count > 0 ? "Развернуть всё" : "Свернуть всё", all, 13, accent, true);
            hits[all] = delegate
            {
                if (closed.Count > 0)
                    closed.Clear();
                else
                    closed.UnionWith(groups);
                ScrollTo(0);
            };
            Txt(g, positiveOnly ? "Вернуть нули" : "Скрыть нули", hide, 13, accent, true);
            hits[hide] = delegate
            {
                positiveOnly = !positiveOnly;
                ScrollTo(0);
            };
            Txt(g, "Итог", new Rectangle(806, 208, 86, 28), 13, muted, true, 2);
            if (compare)
                Txt(g, "Разница", new Rectangle(895, 208, 90, 28), 13, muted, true, 2);
            int y = 239;
            foreach (var row in rows.Skip(page).Take(capacity))
            {
                string n = row;
                var r = new Rectangle(562, y, 429, 26);
                if (groups.Contains(n))
                {
                    Fill(g, r, 6, C(0x30313c));
                    Txt(g, (closed.Contains(n) ? "  ▸   " : "  ▾   ") + n, r, 13, accent, true);
                    hits[r] = delegate
                    {
                        if (!closed.Add(n))
                            closed.Remove(n);
                        Invalidate();
                    };
                }
                else
                {
                    double v = Get(t, n),
                        delta = v - Get(other, n);
                    bool hazard = hazards.Contains(n),
                        bad = hazard && v > Limit(n) + .00005;
                    bool inverse =
                        hazard
                        || n == "Отравление"
                        || n == "Кровотечение"
                        || n == "Горение"
                        || n == "Отдача"
                        || n == "Покачивание";
                    if (bad || r.Contains(hover))
                        Fill(g, r, 6, bad ? C(0x492e38) : tile);
                    Txt(g, n, new Rectangle(570, y, 228, 26), 14, bad ? red : ink);
                    Txt(
                        g,
                        (bad ? "! " : "")
                            + Num(v)
                            + (
                                hazard ? " / " + Limit(n)
                                : percent.Contains(n) ? "%"
                                : ""
                            ),
                        new Rectangle(787, y, 105, 26),
                        14,
                        bad ? red : ink,
                        true,
                        2
                    );
                    if (compare)
                        Txt(
                            g,
                            Signed(delta) + (percent.Contains(n) ? "%" : ""),
                            new Rectangle(896, y, 87, 26),
                            13,
                            delta == 0 ? muted
                                : (inverse ? delta < 0 : delta > 0) ? mint
                                : red,
                            true,
                            2
                        );
                    hits[r] = delegate
                    {
                        Sources(n);
                    };
                    hints[r] = "Посмотреть источники • " + n;
                }
                y += 26;
            }
            if (rows.Count == 0)
                Txt(
                    g,
                    searching
                        ? "Совпадений нет. Измените запрос или нажмите Esc."
                        : "Выберите снаряжение или усиление",
                    new Rectangle(565, 263, 415, 36),
                    15,
                    muted
                );
            if (scrollMax > 0)
            {
                int h = track.Height * capacity / rows.Count;
                thumb = new Rectangle(
                    track.X,
                    track.Y + (track.Height - h) * page / scrollMax,
                    track.Width,
                    h
                );
                Fill(g, new Rectangle(track.X + 6, track.Y, 4, track.Height), 2, tile);
                Fill(
                    g,
                    new Rectangle(thumb.X + 4, thumb.Y, 8, h),
                    4,
                    grab >= 0 || track.Contains(hover) ? ink : accent
                );
            }
            var searchBox = new Rectangle(564, 551 + ExtraHeight, 432, 25);
            if (searching)
            {
                Fill(g, searchBox, 7, tile);
                var clear = new Rectangle(952, searchBox.Y, 45, 25);
                Txt(g, "×", clear, 18, accent, true, 1);
                hits[clear] = () => SearchProperties(false);
            }
            else
            {
                Txt(g, "Нажмите на свойство для детализации", searchBox, 12, muted);
                var start = new Rectangle(852, searchBox.Y, 144, 25);
                Txt(g, "Поиск   Ctrl+F", start, 13, accent, true, 2);
                hits[start] = () => SearchProperties(true);
            }
        }

        readonly Control[] websites = new Control[3];
        static readonly string[] urls =
        {
            "",
            "https://sctools.tech/calc",
            "https://stalzone.wiki/builds-calculator",
        };

        void LaunchSite()
        {
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(urls[site]) { UseShellExecute = true }
                );
            }
            catch (Exception)
            {
                MessageBox.Show(this, urls[site], "Калькулятор");
            }
        }

        void ShowSite(int n, bool reload = false)
        {
            ActiveControl = null;
            site = n;
            profiles.Visible = n == 0;
            baseline.Visible = n == 0 && !itemMode;
            foreach (var w in websites)
                if (w != null)
                    w.Hide();
            if (n > 0)
            {
                if (websites[n] == null || reload)
                {
                    if (websites[n] != null)
                        websites[n].Dispose();
                    CalculatorRuntime.Register();
                    var view = new CalculatorView(urls[n]);
                    view.Bounds = WebArea;
                    websites[n] = view;
                    Controls.Add(view);
                    view.BringToFront();
                    view.OpenPage();
                }
                else
                    websites[n].Show();
            }
            RefreshFields();
            Invalidate();
        }

        sealed class CalculatorView : Panel
        {
            readonly string address;
            WebView2 browser;
            public bool ready,
                error;

            public CalculatorView(string url)
            {
                address = url;
                Bounds = new Rectangle(12, 65, 1012, 599);
                BackColor = panel;
                DoubleBuffered = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Txt(
                    e.Graphics,
                    error
                        ? "Страница недоступна. Обновите её или откройте в браузере."
                        : "Подключение к " + new Uri(address).Host + "…",
                    ClientRectangle,
                    17,
                    ink,
                    true,
                    1
                );
            }

            bool Allowed(string url)
            {
                Uri u;
                return Uri.TryCreate(url, UriKind.Absolute, out u)
                    && u.Scheme == "https"
                    && u.IsDefaultPort
                    && u.UserInfo.Length == 0
                    && u.Host == new Uri(address).Host;
            }

            void Failed()
            {
                if (IsDisposed)
                    return;
                error = true;
                if (browser != null)
                    browser.Hide();
                Invalidate();
            }

            public async void OpenPage()
            {
                try
                {
                    CalculatorRuntime.EnsureLoader();
                    browser = new WebView2
                    {
                        Dock = DockStyle.Fill,
                        DefaultBackgroundColor = panel,
                        CreationProperties = new CoreWebView2CreationProperties
                        {
                            UserDataFolder = System.IO.Path.Combine(
                                CalculatorRuntime.Folder,
                                "Calc-" + new Uri(address).Host
                            ),
                        },
                    };
                    Controls.Add(browser);
                    await browser.EnsureCoreWebView2Async(null);
                    if (IsDisposed || browser.IsDisposed)
                        return;
                    var core = browser.CoreWebView2;
                    browser.ZoomFactor = .8;
                    core.Settings.AreHostObjectsAllowed = false;
                    core.Settings.IsWebMessageEnabled = false;
                    core.Settings.AreDevToolsEnabled = false;
                    core.Settings.IsPasswordAutosaveEnabled = false;
                    core.Settings.IsGeneralAutofillEnabled = false;
                    core.Settings.IsStatusBarEnabled = false;
                    core.NavigationStarting += (s, e) =>
                    {
                        if (!Allowed(e.Uri))
                            e.Cancel = true;
                    };
                    core.PermissionRequested += (s, e) => e.State = CoreWebView2PermissionState.Deny;
                    core.DownloadStarting += (s, e) => e.Cancel = true;
                    core.NewWindowRequested += (s, e) =>
                    {
                        e.Handled = true;
                        if (Allowed(e.Uri))
                            core.Navigate(e.Uri);
                    };
                    core.NavigationCompleted += (s, e) =>
                    {
                        if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled || IsDisposed)
                            return;
                        if (!e.IsSuccess || e.HttpStatusCode >= 400)
                            Failed();
                        else
                            ready = true;
                    };
                    core.Navigate(address);
                }
                catch (Exception)
                {
                    Failed();
                }
            }

#if WINTOOL_TEST
            public void VerifyPage(int i)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!ready && !error && sw.ElapsedMilliseconds < 44000)
                    Pump(100);
                Check(ready && !error, "Online build calculator " + i);
                Pump(2200);
                Check(Allowed(browser.CoreWebView2.Source), "Calculator stays on source " + i);
                using (var file = System.IO.File.Create("workbench" + i + ".png"))
                {
                    var task = browser.CoreWebView2.CapturePreviewAsync(
                        CoreWebView2CapturePreviewImageFormat.Png,
                        file
                    );
                    while (!task.IsCompleted && sw.ElapsedMilliseconds < 52000)
                        Pump(50);
                    Check(
                        task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion,
                        "Rendered calculator " + i
                    );
                }
            }
#endif
        }

#if WINTOOL_TEST
        public void VerifySites()
        {
            for (int i = 1; i <= 2; i++)
            {
                ShowSite(i);
                ((CalculatorView)websites[i]).VerifyPage(i);
            }
            ShowSite(0);
            Check(profiles.Visible && !websites[1].Visible && !websites[2].Visible, "Return to local builds");
        }
#endif
    }

#if WINTOOL_TEST
    public static void CheckLocalBuilds()
    {
        try
        {
            using (var window = new StalPanel())
            {
                window.Show();
                Pump(100);
                window.Verify();
                window.Close();
            }
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(prefs, false);
        }
    }

    public static void CheckOnlineBuilds()
    {
        using (var window = new StalPanel())
        {
            window.Show();
            window.VerifySites();
            window.Close();
        }
    }
#endif
}
