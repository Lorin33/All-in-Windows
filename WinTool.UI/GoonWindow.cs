using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinTool.Core;

namespace WinTool.UI
{
    sealed class GoonWindow : Form
    {
        readonly Action<string> openMap;
        readonly Func<GoonReport[]> fetch;
        readonly Color surface = Color.FromArgb(41, 49, 44),
            gold = Color.FromArgb(246, 205, 136),
            quiet = Color.FromArgb(194, 204, 194);

        sealed class EncounterButton : Button
        {
            public string Map,
                Time,
                Age;

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (Map == null)
                    return;
                var format =
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                TextRenderer.DrawText(
                    e.Graphics,
                    Map,
                    Font,
                    new Rectangle(15, 0, 100, Height),
                    ForeColor,
                    format
                );
                TextRenderer.DrawText(
                    e.Graphics,
                    Time,
                    Font,
                    new Rectangle(114, 0, 118, Height),
                    ForeColor,
                    format | TextFormatFlags.HorizontalCenter
                );
                TextRenderer.DrawText(
                    e.Graphics,
                    Age,
                    Font,
                    new Rectangle(233, 0, 132, Height),
                    ForeColor,
                    format | TextFormatFlags.Right
                );
                TextRenderer.DrawText(
                    e.Graphics,
                    "↗",
                    Font,
                    new Rectangle(377, 0, 25, Height),
                    ForeColor,
                    format
                );
            }
        }

        readonly Button[] rows = new Button[6];
        readonly Button refresh;
        readonly Label status;
        readonly Timer clock = new Timer { Interval = 30000 };
        GoonReport[] reports = new GoonReport[0];
        DateTime? last;
        bool busy;

        public GoonWindow(
            Func<GoonReport[]> fetch,
            Action<string> navigate,
            Action source,
            Action<Form> frame
        )
        {
            this.fetch = fetch;
            openMap = navigate;
            Text = "AIW · Гун-трекер PvE";
            AccessibleName = Text;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(448, 490);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(24, 30, 27);
            ForeColor = Color.White;
            KeyPreview = true;
            frame(this);
            Caption("ГУН-ТРЕКЕР    /    PvE", 22, 13, 340, 36, 19, gold);
            Make("×", 388, 14, 40, 34, Close).AccessibleName = "Закрыть трекер";
            Caption("Последние встречи по данным игроков", 22, 55, 406, 26, 14, quiet);
            for (int i = 0; i < rows.Length; i++)
            {
                int index = i;
                rows[i] = Make(
                    "",
                    21,
                    i == 0 ? 89 : 119 + i * 43,
                    406,
                    i == 0 ? 64 : 38,
                    () => openMap(reports[index].Map)
                );
                rows[i].Visible = false;
                if (i == 0)
                {
                    rows[i].BackColor = Color.FromArgb(67, 57, 38);
                    rows[i].ForeColor = gold;
                }
            }
            status = Caption("", 22, 377, 404, 48, 13, quiet);
            Make("Tarkov Goon Tracker ↗", 21, 434, 218, 36, source);
            refresh = Make("Обновить   F5", 247, 434, 180, 36, RefreshFeed);
            Shown += delegate
            {
                RefreshFeed();
                clock.Start();
            };
            clock.Tick += delegate
            {
                Display();
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                    Close();
                else if (e.KeyCode == Keys.F5)
                    RefreshFeed();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                clock.Dispose();
            base.Dispose(disposing);
        }

        Label Caption(string text, int x, int y, int w, int h, int size, Color color)
        {
            var label = new Label
            {
                Bounds = new Rectangle(x, y, w, h),
                Text = text,
                ForeColor = color,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font(
                    "Segoe UI",
                    size,
                    size > 16 ? FontStyle.Bold : FontStyle.Regular,
                    GraphicsUnit.Pixel
                ),
            };
            label.MouseDown += (o, e) =>
            {
                if (y < 50)
                    OnMouseDown(new MouseEventArgs(e.Button, e.Clicks, e.X + x, e.Y + y, 0));
            };
            Controls.Add(label);
            return label;
        }

        Button Make(string text, int x, int y, int w, int h, Action action)
        {
            var b = new EncounterButton
            {
                Bounds = new Rectangle(x, y, w, h),
                Text = text,
                Font = new Font("Segoe UI", h > 40 ? 16 : 14, FontStyle.Bold, GraphicsUnit.Pixel),
                FlatStyle = FlatStyle.Flat,
                BackColor = surface,
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(77, 83, 66);
            b.Click += delegate
            {
                action();
            };
            Controls.Add(b);
            return b;
        }

        static string Title(string slug)
        {
            switch (slug)
            {
                case "woods":
                    return "Лес";
                case "lighthouse":
                    return "Маяк";
                case "shoreline":
                    return "Берег";
                default:
                    return "Таможня";
            }
        }

        void Display()
        {
            for (int i = 0; i < rows.Length; i++)
            {
                var b = rows[i];
                b.Visible = i < reports.Length;
                if (!b.Visible)
                    continue;
                var report = reports[i];
                var age = DateTimeOffset.UtcNow - report.Seen;
                string elapsed =
                    age.TotalDays >= 1 ? (int)age.TotalDays + " дн."
                    : age.TotalHours >= 1 ? (int)age.TotalHours + " ч."
                    : Math.Max(0, (int)age.TotalMinutes) + " мин.";
                var line = (EncounterButton)b;
                line.Map = Title(report.Map);
                line.Time = report.Seen.ToLocalTime().ToString("dd.MM HH:mm");
                line.Age = elapsed + " назад";
                line.Invalidate();
                b.AccessibleName = "Открыть карту. " + line.Map + " " + line.Time + " " + line.Age;
            }
        }

        public async void RefreshFeed()
        {
            if (busy)
                return;
            busy = true;
            refresh.Enabled = false;
            status.Text = "Загружаем отчёты игроков…";
            try
            {
                var result = await Task.Run(fetch);
                if (IsDisposed)
                    return;
                reports = result;
                last = DateTime.Now;
                Display();
                status.Text =
                    reports.Length == 0
                        ? "Пока нет отчётов PvE. Попробуйте обновить позже."
                        : "Обновлено в "
                            + last.Value.ToString("HH:mm")
                            + "  ·  Время местное\nНажмите на встречу, чтобы открыть карту с зонами боссов.";
            }
            catch (Exception)
            {
                if (!IsDisposed)
                    status.Text =
                        (
                            last.HasValue
                                ? "Предыдущие данные от " + last.Value.ToString("dd.MM HH:mm") + ". "
                                : ""
                        ) + "Не удалось получить отчёты. Нажмите F5 или откройте сайт.";
            }
            finally
            {
                busy = false;
                if (!IsDisposed)
                    refresh.Enabled = true;
            }
        }
    }
}

partial class Island
{
    WinTool.UI.GoonWindow tracker;

    void OpenGoonTracker()
    {
        if (tracker == null || tracker.IsDisposed)
        {
            tracker = new WinTool.UI.GoonWindow(
                () => GoonFeed.Fetch(DownloadTo),
                delegate(string slug)
                {
                    OpenRaidMap();
                    raidMap.ShowSighting(
                        slug == "customs" ? 0
                        : slug == "woods" ? 1
                        : slug == "lighthouse" ? 4
                        : 8
                    );
                },
                () => Launch(GoonFeed.Url, "", false),
                form => GameFrame(form, new Rectangle(0, 0, 380, 54))
            );
            tracker.Show();
        }
        else
        {
            tracker.WindowState = FormWindowState.Normal;
            tracker.Activate();
        }
    }
}
