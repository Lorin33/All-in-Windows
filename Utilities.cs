using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

partial class Island
{
    ToolsHub toolsHub;

    sealed partial class Home
    {
        void EditBinding(int n)
        {
            var hub = app.toolsHub;
            hub.Suspend();
            try
            {
                using (var editor = new BindingEditor(n, hub.binds[n], hub.binds))
                {
                    if (editor.ShowDialog(this) == DialogResult.OK)
                        hub.SetBinding(n, editor.Draft);
                }
            }
            finally
            {
                hub.Enable(hub.enabled);
                Invalidate();
            }
        }

        static void UtilityIcon(Graphics g, int kind, int x, int y, Color color)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var p = new Pen(color, 1.65f))
            {
                p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                if (kind == 0)
                {
                    g.DrawEllipse(p, -9, -9, 18, 18);
                    g.DrawLines(p, new[] { new Point(0, -5), Point.Empty, new Point(4, 2) });
                }
                else if (kind == 1)
                {
                    using (var path = Round(new Rectangle(-8, -9, 16, 18), 5))
                        g.DrawPath(p, path);
                    g.DrawLine(p, -4, -4, 4, -4);
                    g.DrawLine(p, -4, 0, 4, 0);
                    g.DrawLine(p, -4, 4, 1, 4);
                }
                else if (kind == 2)
                {
                    using (var path = Round(new Rectangle(-11, -7, 22, 14), 5))
                        g.DrawPath(p, path);
                    for (int j = -3; j <= 0; j += 3)
                    for (int i = -7; i <= 7; i += 3)
                        g.DrawLine(p, i, j, i + .4f, j);
                    g.DrawLine(p, -4, 3, 4, 3);
                }
                else
                {
                    for (int i = 0; i < 4; i++)
                    {
                        g.DrawLines(p, new[] { new Point(-9, -4), new Point(-9, -9), new Point(-4, -9) });
                        g.RotateTransform(90);
                    }
                    g.DrawEllipse(p, -3, -3, 6, 6);
                }
            }
            g.Restore(state);
        }

        void ToolsPage(Graphics g)
        {
            var hub = app.toolsHub;
            for (int i = 0; i < 4; i++)
            {
                int n = i,
                    y = 91 + i * 65;
                var row = new Rectangle(234, y - 5, 558, 57);
                Fill(g, row, 15, card);
                Fill(g, new Rectangle(247, y + 5, 37, 37), 11, Color.FromArgb(26, accents[i]));
                UtilityIcon(g, i, 265, y + 23, accents[i]);
                Txt(g, ToolsHub.labels[i], new Rectangle(296, y, 266, 25), 15, white, true);
                Txt(g, ToolsHub.hints[i], new Rectangle(296, y + 23, 270, 22), 12, muted);
                bool on = i < 3 && hub.windows[i].Visible;
                if (i < 3)
                {
                    var gear = new Rectangle(572, y + 5, 38, 38);
                    Fill(g, gear, 11, gear.Contains(pointer) ? C(0x404c60) : C(0x2d3545));
                    Txt(g, "\uE713", gear, 17, white, false, 1, "Segoe MDL2 Assets");
                    Hit(
                        gear,
                        delegate
                        {
                            hub.windows[n].Customize(this);
                        }
                    );
                }
                Button(
                    g,
                    620,
                    y + 5,
                    156,
                    i == 3 ? "Выделить"
                        : on ? "Скрыть"
                        : "Показать",
                    delegate
                    {
                        hub.Run(n);
                    },
                    !on
                );
            }
            Section(g, 355, 246);
            Toggle(
                g,
                248,
                363,
                530,
                "Горячие клавиши · нажмите сочетание для смены",
                hub.enabled,
                delegate
                {
                    hub.Enable(!hub.enabled);
                    SetOption("ToolsKeys", hub.enabled);
                }
            );
            for (int i = 0; i < 5; i++)
            {
                int n = i;
                bool passive = hub.enabled && hub.bound[i] && !hub.native[i];
                Txt(g, ToolsHub.labels[i], new Rectangle(255, 412 + i * 35, 290, 31), 14, white);
                var r = new Rectangle(550, 412 + i * 35, 218, 30);
                Fill(g, r, 9, r.Contains(pointer) ? C(0x394659) : C(0x293142));
                string name = hub.binds[i].Name;
                Txt(g, (passive ? "• " : "") + name, r, 13, passive ? C(0xffbf7c) : white, true, 1);
                Hit(
                    r,
                    delegate
                    {
                        EditBinding(n);
                    }
                );
            }
        }
    }

    // A chord is an unordered set of virtual keyboard keys, not a sequence.
    // Generic modifiers intentionally accept either left or right physical key.
    sealed class HotkeyChord
    {
        public readonly Keys[] keys;
        public static readonly Keys[] modifiers = { Keys.ControlKey, Keys.ShiftKey, Keys.Menu, Keys.LWin };
        public static readonly Keys[] available = AvailableKeys();

        public HotkeyChord(IEnumerable<Keys> source)
        {
            var set = new HashSet<Keys>();
            foreach (Keys key in source)
            {
                var code = Normalize(key);
                if (Valid(code))
                    set.Add(code);
            }
            var ordered = new List<Keys>();
            foreach (var mod in modifiers)
                if (set.Remove(mod))
                    ordered.Add(mod);
            var rest = new List<Keys>(set);
            rest.Sort();
            ordered.AddRange(rest);
            keys = ordered.ToArray();
        }

        public static Keys Normalize(Keys key)
        {
            switch (key & Keys.KeyCode)
            {
                case Keys.LControlKey:
                case Keys.RControlKey:
                    return Keys.ControlKey;
                case Keys.LShiftKey:
                case Keys.RShiftKey:
                    return Keys.ShiftKey;
                case Keys.LMenu:
                case Keys.RMenu:
                    return Keys.Menu;
                case Keys.RWin:
                    return Keys.LWin;
                default:
                    return key & Keys.KeyCode;
            }
        }

        static bool Valid(Keys key)
        {
            return key == Keys.Cancel
                || (
                    (int)key >= 8
                    && (int)key <= 254
                    && key != Keys.Packet
                    && key != Keys.ProcessKey
                    && Enum.IsDefined(typeof(Keys), key)
                );
        }

        static Keys[] AvailableKeys()
        {
            var codes = new List<Keys>();
            foreach (Keys value in Enum.GetValues(typeof(Keys)))
                if (value == Normalize(value) && Valid(value) && !codes.Contains(value))
                    codes.Add(value);
            return new HotkeyChord(codes).keys;
        }

        public static HotkeyChord FromLegacy(Keys key)
        {
            var list = new List<Keys>();
            if ((key & Keys.Control) != 0)
                list.Add(Keys.ControlKey);
            if ((key & Keys.Shift) != 0)
                list.Add(Keys.ShiftKey);
            if ((key & Keys.Alt) != 0)
                list.Add(Keys.Menu);
            if ((key & Keys.KeyCode) != Keys.None)
                list.Add(key & Keys.KeyCode);
            return new HotkeyChord(list);
        }

        public static HotkeyChord Default(int i)
        {
            return FromLegacy(Keys.Control | Keys.Shift | (Keys)((int)Keys.F6 + i));
        }

        public static HotkeyChord Parse(string value)
        {
            var list = new List<Keys>();
            if (value != "")
                foreach (string part in value.Split(','))
                {
                    int code;
                    if (
                        !Int32.TryParse(part, out code)
                        || code != (int)Normalize((Keys)code)
                        || !Valid((Keys)code)
                    )
                        return null;
                    list.Add((Keys)code);
                }
            return new HotkeyChord(list);
        }

        public string Serialized
        {
            get
            {
                var parts = new string[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                    parts[i] = ((int)keys[i]).ToString();
                return String.Join(",", parts);
            }
        }

        public static string KeyName(Keys key)
        {
            switch (key)
            {
                case Keys.ControlKey:
                    return "Ctrl";
                case Keys.ShiftKey:
                    return "Shift";
                case Keys.Menu:
                    return "Alt";
                case Keys.LWin:
                    return "Win";
                case Keys.Back:
                    return "Backspace";
                case Keys.Escape:
                    return "Esc";
                case Keys.Space:
                    return "Space";
                case Keys.Return:
                    return "Enter";
                default:
                    if (key >= Keys.D0 && key <= Keys.D9)
                        return ((int)key - (int)Keys.D0).ToString();
                    return new KeysConverter().ConvertToString(key);
            }
        }

        public string Name
        {
            get
            {
                if (keys.Length == 0)
                    return "Не назначено";
                var names = new string[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                    names[i] = KeyName(keys[i]);
                return String.Join(" + ", names);
            }
        }

        public bool IsHeld(HashSet<Keys> down)
        {
            if (keys.Length == 0)
                return false;
            foreach (var key in keys)
                if (!down.Contains(key))
                    return false;
            return true;
        }

        public bool IsMatch(HashSet<Keys> down)
        {
            if (!IsHeld(down))
                return false;
            foreach (var mod in modifiers)
                if (down.Contains(mod) != (Array.IndexOf(keys, mod) >= 0))
                    return false;
            return true;
        }

        public bool SubsetOf(HotkeyChord other)
        {
            foreach (var key in keys)
                if (Array.IndexOf(other.keys, key) < 0)
                    return false;
            return true;
        }

        public bool NativeKey(out uint mods, out uint code)
        {
            mods = 0x4000;
            code = 0;
            foreach (var key in keys)
            {
                if (key == Keys.ControlKey)
                    mods |= 2;
                else if (key == Keys.ShiftKey)
                    mods |= 4;
                else if (key == Keys.Menu)
                    mods |= 1;
                else if (key == Keys.LWin)
                    mods |= 8;
                else
                {
                    if (code != 0)
                        return false;
                    code = (uint)key;
                }
            }
            // Never reserve ordinary standalone keys globally: they must still type normally.
            return code != 0 && (mods != 0x4000 || (code >= (uint)Keys.F1 && code <= (uint)Keys.F24));
        }

        public static HashSet<Keys> ReadDown(Keys[] codes, HashSet<Keys> down)
        {
            down.Clear();
            foreach (var key in codes)
                if (
                    GetAsyncKeyState((int)key) < 0
                    || (key == Keys.LWin && GetAsyncKeyState((int)Keys.RWin) < 0)
                )
                    down.Add(key);
            return down;
        }
    }

    // Match passive chords on release, so a shorter chord is not fired before
    // the user has a chance to complete a longer one. No key history is retained.
    sealed class ChordTracker
    {
        int pending = -1;
        readonly HashSet<Keys> blocked = new HashSet<Keys>();

        public void Reset(HashSet<Keys> down)
        {
            pending = -1;
            blocked.Clear();
            blocked.UnionWith(down);
        }

        public int Sample(HotkeyChord[] binds, bool[] active, HashSet<Keys> down)
        {
            blocked.IntersectWith(down);
            if (pending >= 0 && (!active[pending] || !binds[pending].IsHeld(down)))
            {
                int result = active[pending] ? pending : -1;
                pending = -1;
                blocked.UnionWith(down);
                return result;
            }
            int best = pending;
            for (int i = 0; i < binds.Length; i++)
            {
                if (!active[i] || !binds[i].IsMatch(down))
                    continue;
                bool fresh = false;
                foreach (var key in binds[i].keys)
                    if (!blocked.Contains(key))
                    {
                        fresh = true;
                        break;
                    }
                if (fresh && (best < 0 || binds[i].keys.Length > binds[best].keys.Length))
                    best = i;
            }
            pending = best;
            return -1;
        }
    }

    sealed class BindingEditor : Form
    {
        readonly int index;
        readonly HotkeyChord[] existing;
        readonly Label preview,
            note;
        readonly ComboBox picker;
        readonly Timer poll = new Timer { Interval = 15 };
        readonly HashSet<Keys> recordedKeys = new HashSet<Keys>();
        readonly HashSet<Keys> draftKeys = new HashSet<Keys>();
        bool recording,
            armed;
        public HotkeyChord Draft { get; private set; }

        public BindingEditor(int n, HotkeyChord initial, HotkeyChord[] binds)
        {
            index = n;
            existing = binds;
            Draft = initial;
            Text = ToolsHub.labels[n];
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size(500, 270);
            BackColor = C(0x202936);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10);
            preview = new Label
            {
                Bounds = new Rectangle(14, 12, 472, 50),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = C(0x293142),
                ForeColor = C(0x64e2c5),
                AutoEllipsis = true,
            };
            note = new Label { Bounds = new Rectangle(14, 68, 472, 44), ForeColor = Color.White };
            picker = new ComboBox
            {
                Bounds = new Rectangle(14, 158, 270, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
            };
            foreach (var key in HotkeyChord.available)
                picker.Items.Add(HotkeyChord.KeyName(key));
            picker.SelectedIndex = 0;
            Controls.AddRange(new Control[] { preview, note, picker });
            AddButton("Записать сочетание", 14, 116, 218, StartRecording);
            AddButton(
                "Очистить",
                240,
                116,
                118,
                delegate
                {
                    SetDraft(new HotkeyChord(new Keys[0]));
                }
            );
            AddButton(
                "По умолчанию",
                366,
                116,
                120,
                delegate
                {
                    SetDraft(HotkeyChord.Default(index));
                }
            );
            AddButton(
                "Добавить / убрать",
                292,
                154,
                194,
                delegate
                {
                    var list = new List<Keys>(Draft.keys);
                    var key = HotkeyChord.available[picker.SelectedIndex];
                    if (!list.Remove(key))
                        list.Add(key);
                    SetDraft(new HotkeyChord(list));
                }
            );
            AddButton(
                "Отмена",
                246,
                218,
                114,
                delegate
                {
                    DialogResult = DialogResult.Cancel;
                }
            );
            AddButton(
                "Сохранить",
                368,
                218,
                118,
                delegate
                {
                    StopRecording();
                    if (Draft.keys.Length > 0)
                        for (int i = 0; i < existing.Length; i++)
                            if (i != index && existing[i].Serialized == Draft.Serialized)
                            {
                                note.Text = "Это сочетание уже назначено другому действию.";
                                return;
                            }
                    DialogResult = DialogResult.OK;
                }
            );
            poll.Tick += delegate
            {
                RecordSample();
            };
            Deactivate += delegate
            {
                if (recording)
                    SetDraft(Draft);
            };
            SetDraft(initial);
        }

        void AddButton(string text, int x, int y, int w, Action action)
        {
            var b = new Button
            {
                Text = text,
                Bounds = new Rectangle(x, y, w, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(0x293142),
                ForeColor = Color.White,
            };
            b.FlatAppearance.BorderColor = C(0x485867);
            b.Click += delegate
            {
                action();
            };
            Controls.Add(b);
        }

        public void SetDraft(HotkeyChord chord)
        {
            StopRecording();
            Draft = chord;
            preview.Text = Draft.Name;
            note.Text =
                "Нажмите «Записать сочетание» или добавляйте клавиши из списка. Одиночные клавиши тоже допустимы.";
        }

        void StartRecording()
        {
            recording = true;
            armed = HotkeyChord.ReadDown(HotkeyChord.available, recordedKeys).Count == 0;
            draftKeys.Clear();
            note.Text =
                "Удержите все нужные клавиши одновременно, затем отпустите. Для отмены — кнопка «Отмена».";
            preview.Text = "Нажмите клавиши…";
            poll.Start();
        }

        void StopRecording()
        {
            recording = false;
            poll.Stop();
            preview.Text = Draft.Name;
        }

        void RecordSample()
        {
            var down = HotkeyChord.ReadDown(HotkeyChord.available, recordedKeys);
            if (!armed)
            {
                armed = down.Count == 0;
                return;
            }
            if (down.Count == 0)
            {
                if (draftKeys.Count > 0)
                    SetDraft(new HotkeyChord(draftKeys));
                return;
            }
            if (down.Count > draftKeys.Count)
            {
                draftKeys.Clear();
                draftKeys.UnionWith(down);
                preview.Text = new HotkeyChord(draftKeys).Name;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            return recording || base.ProcessCmdKey(ref msg, key);
        }

        protected override bool ProcessDialogKey(Keys key)
        {
            return recording || base.ProcessDialogKey(key);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                poll.Dispose();
            base.Dispose(disposing);
        }
    }

    sealed class ToolsHub : NativeWindow, IDisposable
    {
        public static readonly string[] labels =
        {
            "Часы, таймер и секундомер",
            "Заметки и задачи",
            "Раскладка и нажатия",
            "Снимок области",
            "Открыть утилиты",
        };
        public static readonly string[] hints =
        {
            "Переключайте режимы на виджете",
            "Список, чек-лист и бартер с закреплением",
            "Язык, Caps / Num и счётчики нажатий",
            "Папка из настроек и копия в буфере",
        };
        public readonly FloatPanel[] windows = { new TimePanel(), new NotesPanel(), new KeysPanel() };
        public bool enabled;
        public readonly bool[] bound = new bool[5],
            native = new bool[5];
        readonly bool[] passive = new bool[5];
        public readonly HotkeyChord[] binds = new HotkeyChord[5];
        readonly Timer keyTimer = new Timer { Interval = 15 };
        readonly ChordTracker tracker = new ChordTracker();
        readonly HashSet<Keys> pressedKeys = new HashSet<Keys>();
        Keys[] watchedKeys;
        public string shots;
        Island host;
        bool capturing;

        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr h, int id);

        public void Init(Island app)
        {
            host = app;
            using (var k = Registry.CurrentUser.OpenSubKey(prefs))
            {
                shots = k == null ? null : k.GetValue("ScreenFolder") as string;
                for (int i = 0; i < binds.Length; i++)
                {
                    string v = k == null ? null : k.GetValue("BindChord" + i) as string;
                    binds[i] =
                        (v == null ? null : HotkeyChord.Parse(v))
                        ?? HotkeyChord.FromLegacy(
                            (Keys)ToolInt(
                                "Bind" + i,
                                (int)(Keys.Control | Keys.Shift | (Keys)((int)Keys.F6 + i))
                            )
                        );
                }
            }
            if (String.IsNullOrWhiteSpace(shots))
                shots = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                    "All in Windows"
                );
#if !WINTOOL_TEST
            for (int i = 0; i < windows.Length; i++)
                if (ToolInt("WidgetShow" + i, 0) == 1)
                {
                    windows[i].Place(i);
                    windows[i].Show();
                }
#endif
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
            foreach (var w in windows)
                w.VisibleChanged += delegate
                {
                    if (host.panel != null && !host.panel.IsDisposed)
                        host.panel.Invalidate();
                };
            keyTimer.Tick += delegate
            {
                int n = tracker.Sample(binds, passive, HotkeyChord.ReadDown(watchedKeys, pressedKeys));
                if (n >= 0 && enabled && bound[n])
                    Run(n);
            };
            Enable(app.Read("ToolsKeys", 0, 0, 1) != 0);
        }

        public void SetBinding(int i, HotkeyChord chord)
        {
            StoreTool("BindChord" + i, chord.Serialized);
            binds[i] = chord;
        }

        bool Overlaps(int i)
        {
            for (int j = 0; j < binds.Length; j++)
                if (
                    i != j
                    && binds[j].keys.Length > 0
                    && (binds[i].SubsetOf(binds[j]) || binds[j].SubsetOf(binds[i]))
                )
                    return true;
            return false;
        }

        bool TryNative(int i)
        {
            uint mods,
                code;
            if (!binds[i].NativeKey(out mods, out code))
                return false;
#if WINTOOL_TEST
            return true;
#else
            return RegisterHotKey(Handle, i + 1, mods, code);
#endif
        }

        public void Suspend()
        {
            keyTimer.Stop();
            for (int i = 0; i < binds.Length; i++)
            {
#if !WINTOOL_TEST
                if (native[i])
                    UnregisterHotKey(Handle, i + 1);
#endif
                bound[i] = native[i] = passive[i] = false;
            }
            watchedKeys = null;
            pressedKeys.Clear();
        }

        public void Enable(bool value)
        {
            Suspend();
            enabled = value;
            if (!value)
                return;
            var watched = new HashSet<Keys>();
            for (int i = 0; i < binds.Length; i++)
            {
                if (binds[i].keys.Length == 0)
                    continue;
                native[i] = !Overlaps(i) && TryNative(i);
                passive[i] = !native[i];
                bound[i] = true;
                if (passive[i])
                    watched.UnionWith(binds[i].keys);
            }
            if (watched.Count > 0)
            {
                watched.UnionWith(HotkeyChord.modifiers);
                watchedKeys = new Keys[watched.Count];
                watched.CopyTo(watchedKeys);
#if !WINTOOL_TEST
                tracker.Reset(HotkeyChord.ReadDown(watchedKeys, pressedKeys));
                keyTimer.Start();
#endif
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312)
            {
                int n = m.WParam.ToInt32() - 1;
                if (n >= 0 && n < 5 && native[n])
                    Run(n);
                return;
            }
            base.WndProc(ref m);
        }

        public void Run(int n)
        {
            if (capturing)
                return;
            if (n < 3)
            {
                var w = windows[n];
                if (w.Visible)
                    w.Hide();
                else
                {
                    w.Place(n);
                    w.Show();
                }
            }
            else if (n == 4)
                host.Go(6);
            else
                CaptureArea();
        }

        void CaptureArea()
        {
#if !WINTOOL_TEST
            capturing = true;
            var panel = host.panel;
            bool restore = panel != null && panel.Visible && panel.WindowState != FormWindowState.Minimized;
            if (restore)
                panel.Hide();
            var delay = new Timer { Interval = 95 };
            delay.Tick += delegate
            {
                delay.Dispose();
                try
                {
                    if (host.exiting)
                        return;
                    using (var capture = new AreaPicker())
                    {
                        if (capture.ShowDialog() != DialogResult.OK)
                            return;
                        using (var image = capture.Selection())
                        {
                            var folder = shots;
                            Directory.CreateDirectory(folder);
                            string path = Path.Combine(
                                folder,
                                DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + ".png"
                            );
                            image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                            try
                            {
                                Clipboard.SetImage(image);
                            }
                            catch (ExternalException)
                            {
                                MessageBox.Show("Буфер обмена занят. Снимок сохранён в " + path);
                            }
                            host.tray.ShowBalloonTip(2200, "Снимок сохранён", path, ToolTipIcon.Info);
                        }
                    }
                }
                catch (Exception e)
                {
                    MessageBox.Show(e.Message, "Снимок области");
                }
                finally
                {
                    capturing = false;
                    if (restore && !host.exiting && !panel.IsDisposed)
                        panel.Show();
                }
            };
            delay.Start();
#endif
        }

        public void Dispose()
        {
            Enable(false);
            keyTimer.Dispose();
            DestroyHandle();
            foreach (var w in windows)
                w.Dispose();
        }
    }

    static int ToolInt(string key, int fallback)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(prefs))
        {
            object v = k == null ? null : k.GetValue(key);
            return v is int ? (int)v : fallback;
        }
    }

    static void StoreTool(string key, object value)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(prefs))
            k.SetValue(key, value);
    }

    sealed class SmoothLabel : Label
    {
        public SmoothLabel()
        {
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Txt(
                g,
                Text,
                ClientRectangle,
                (int)Math.Round(Font.SizeInPoints * 96 / 72),
                ForeColor,
                Font.Bold,
                TextAlign == ContentAlignment.MiddleCenter ? 1 : 0,
                Font.Name
            );
        }
    }

    sealed class ToolButton : Button
    {
        public ToolButton()
        {
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var widget = Parent as FloatPanel;
            if (widget != null)
                MeterSurface(g, new Rectangle(-Left, -Top, Parent.Width, Parent.Height), Parent.BackColor);
            else
                g.Clear(
                    Parent is UtilityDialog && Top >= 60 && Bottom <= Parent.Height - 72
                        ? C(0x1e2330)
                        : Parent.BackColor
                );
            bool hot = ClientRectangle.Contains(PointToClient(Cursor.Position));
            bool header = Parent is FloatPanel && Top < 10;
            if (widget == null || hot)
                Fill(
                    g,
                    new Rectangle(1, 1, Width - 2, Height - 2),
                    Parent is UtilityDialog ? 11 : Math.Max(6, (Height - 2) / 2),
                    hot ? ControlPaint.Light(BackColor, .18f) : BackColor
                );
            if (widget != null)
            {
                int d = Math.Max(4, Height / 4);
                if (Text == "▴" || Text == "▾")
                {
                    MeterChevron(g, Width / 2 + (Text == "▴" ? -2 : 2), Height / 2, d, 2, Text == "▾");
                    return;
                }
                if (!header)
                {
                    if (Left > 16)
                        using (var line = new Pen(Color.FromArgb(38, Color.White)))
                            g.DrawLine(line, 0, 6, 0, Height - 6);
                    if (ForeColor != Color.White)
                        using (var mark = new Pen(ForeColor, 2))
                            g.DrawLine(mark, Width / 4, Height - 2, Width * 3 / 4, Height - 2);
                }
            }
            if (Text == "↘" || Text == "↗")
            {
                float d = Math.Min(Width, Height) * .20f;
                g.TranslateTransform(Width / 2f, Height / 2f);
                if (Text == "↗")
                    g.ScaleTransform(1, -1);
                using (var p = new Pen(ForeColor, 1.65f))
                {
                    p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    g.DrawLine(p, -d, -d, d, d);
                    g.DrawLine(p, d, d, d, -d * .35f);
                    g.DrawLine(p, d, d, -d * .35f, d);
                }
                return;
            }
            Txt(
                g,
                Text,
                ClientRectangle,
                header ? 14
                    : Height < 27 ? 11
                    : 13,
                Enabled ? (widget != null && !header ? Color.White : ForeColor) : Color.Gray,
                true,
                1,
                Text == "\uE72E" || Text == "\uE785" ? "Segoe MDL2 Assets" : "Segoe UI"
            );
        }
    }

    sealed class UtilityDialog : Form
    {
        readonly string heading;
        readonly int body;
        public Action<Graphics> content;
        Point anchor;

        public UtilityDialog(string caption, int height)
        {
            Text = heading = caption;
            body = height;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(408, height + 132);
            StartPosition = FormStartPosition.CenterParent;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = C(0x12151c);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);
            ShapeIsland(this, 38);
            var close = ActionButton("×", 354, 14, 36, false, DialogResult.Cancel);
            CancelButton = close;
            Shown += delegate
            {
                var a = Screen.FromControl(this).WorkingArea;
                Location = new Point(
                    Math.Max(a.Left, Math.Min(Left, a.Right - Width)),
                    Math.Max(a.Top, Math.Min(Top, a.Bottom - Height))
                );
            };
        }

        public ToolButton ActionButton(string name, int x, int y, int w, bool primary, DialogResult result)
        {
            var b = new ToolButton
            {
                Text = name,
                Bounds = new Rectangle(x, y, w, 38),
                Cursor = Cursors.Hand,
                ForeColor = primary ? C(0x12151c) : Color.White,
                BackColor = primary ? accents[0] : C(0x2d3545),
                DialogResult = result,
            };
            Controls.Add(b);
            if (primary)
                AcceptButton = b;
            return b;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            anchor = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left && anchor.Y < 58)
                Location = new Point(Left + e.X - anchor.X, Top + e.Y - anchor.Y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Txt(g, heading, new Rectangle(21, 10, 330, 46), 21, Color.White, true);
            Fill(g, new Rectangle(16, 60, 376, body), 17, C(0x1e2330));
            if (content != null)
                content(g);
            Outline(g, this, 38, Color.FromArgb(50, Color.White));
        }
    }

    sealed class Swatch : Button
    {
        public bool selected;

        public Swatch()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(C(0x1e2330));
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(BackColor))
                g.FillEllipse(b, 5, 5, 28, 28);
            using (var p = new Pen(Color.FromArgb(70, Color.White)))
                g.DrawEllipse(p, 5, 5, 28, 28);
            if (selected || Focused || ClientRectangle.Contains(PointToClient(Cursor.Position)))
                using (var p = new Pen(selected ? Color.White : Color.Gray, 2))
                    g.DrawEllipse(p, 2, 2, 34, 34);
            if (selected)
                Txt(g, "✓", ClientRectangle, 15, ForeColor, true, 1);
        }
    }

    sealed class OpacityRail : Control
    {
        int value;
        public int Value
        {
            get { return value; }
            set
            {
                this.value = Math.Max(35, Math.Min(100, value));
                Invalidate();
                if (Parent != null)
                    Parent.Invalidate();
            }
        }

        public OpacityRail()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = "Непрозрачность";
        }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left)
                Value--;
            if (e.KeyCode == Keys.Right)
                Value++;
            base.OnKeyDown(e);
        }

        void Pick(int x)
        {
            Value = 35 + (int)Math.Round((x - 9) * 65.0 / (Width - 18));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                Capture = true;
                Pick(e.X);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left)
                Pick(e.X);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(C(0x1e2330));
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int x = 9 + (Width - 18) * (Value - 35) / 65;
            Fill(g, new Rectangle(9, 11, Width - 18, 6), 3, C(0x404c60));
            Fill(g, new Rectangle(9, 11, x - 9, 6), 3, accents[0]);
            g.FillEllipse(Brushes.White, x - 7, 7, 14, 14);
        }
    }

    class FloatPanel : Form
    {
        protected Color ink = Color.White,
            mintInk = C(0x64e2c5),
            field = C(0x164449);
        protected readonly Timer pulse = new Timer();
        public readonly Label title;
        protected float ratio = 1;
        bool locked,
            folded;
        Size natural;
        readonly System.Collections.Generic.Dictionary<Control, Rectangle> originals =
            new System.Collections.Generic.Dictionary<Control, Rectangle>();
        Button lockButton,
            foldButton,
            scaleButton;

        protected void SetupPanel()
        {
            natural = ClientSize;
            lockButton = Btn(
                "",
                Width - 31,
                9,
                24,
                20,
                delegate
                {
                    locked = !locked;
                    ApplyPanel();
                }
            );
            foldButton = Btn(
                "",
                6,
                9,
                18,
                20,
                delegate
                {
                    folded = !folded;
                    ApplyPanel();
                }
            );
            scaleButton = Btn(
                "",
                Width - 96,
                5,
                28,
                28,
                delegate
                {
                    ratio =
                        ratio == 1 ? .85f
                        : ratio < 1 ? 1.2f
                        : 1;
                    ApplyPanel();
                }
            );
            foreach (Control c in Controls)
                originals[c] = c.Bounds;
            locked = ToolInt(Text + "Locked", 0) == 1;
            folded = ToolInt(Text + "Fold", 0) == 1;
            ratio = Math.Max(85, Math.Min(120, ToolInt(Text + "Size", 100))) / 100f;
            ApplyPanel();
        }

        protected int U(int n)
        {
            return (int)Math.Round(n * ratio);
        }

        protected virtual void LayoutBody() { }

        protected bool Compact
        {
            get { return folded; }
        }
        protected virtual int BodyHeight
        {
            get { return natural.Height; }
        }

        protected void ApplyPanel()
        {
            SuspendLayout();
            foreach (var pair in originals)
            {
                var r = pair.Value;
                pair.Key.Bounds = new Rectangle(U(r.X), U(r.Y), U(r.Width), U(r.Height));
            }
            ClientSize = new Size(U(natural.Width), U(folded ? 39 : BodyHeight));
            ShapeIsland(this, U(36));
            title.Cursor = locked ? Cursors.Default : Cursors.SizeAll;
            lockButton.Text = locked ? "\uE72E" : "\uE785";
            lockButton.ForeColor = locked ? mintInk : ink;
            foldButton.Text = folded ? "▾" : "▴";
            scaleButton.Text =
                ratio == 1 ? "↘"
                : ratio < 1 ? "↗"
                : "1×";
            LayoutBody();
            ResumeLayout(true);
            if (Visible)
            {
                var r = Screen.FromControl(this).WorkingArea;
                Location = new Point(
                    Math.Max(r.Left, Math.Min(Left, r.Right - Width)),
                    Math.Max(r.Top, Math.Min(Top, r.Bottom - Height))
                );
                StoreTool(Text + "X", Left);
                StoreTool(Text + "Y", Top);
            }
            StoreTool(Text + "Locked", locked ? 1 : 0);
            StoreTool(Text + "Fold", folded ? 1 : 0);
            StoreTool(Text + "Size", U(100));
            Invalidate(true);
        }

        int theme,
            accent,
            opacity;

        public void Customize(Form owner)
        {
            string caption =
                this is TimePanel ? "Время"
                : this is NotesPanel ? "Заметки и задачи"
                : "Раскладка и нажатия";
            using (var dialog = new UtilityDialog("Оформление виджета", 302))
            {
                int t = theme,
                    a = accent;
                var slider = new OpacityRail { Bounds = new Rectangle(34, 315, 340, 28), Value = opacity };
                var buttons = new System.Collections.Generic.List<Swatch>();
                Action mark = delegate
                {
                    for (int j = 0; j < buttons.Count; j++)
                    {
                        buttons[j].selected = j == t || j == surfaces.Length + a;
                        buttons[j].Invalidate();
                    }
                    dialog.Invalidate();
                };
                for (int row = 0; row < 2; row++)
                {
                    var palette = row == 0 ? surfaces : accents;
                    for (int i = 0; i < palette.Length; i++)
                    {
                        int n = i;
                        bool bg = row == 0;
                        var b = new Swatch
                        {
                            Bounds = new Rectangle(33 + i * 43, 168 + row * 73, 38, 38),
                            BackColor = palette[i],
                            ForeColor = bg ? Color.White : Color.Black,
                        };
                        b.Click += delegate
                        {
                            if (bg)
                                t = n;
                            else
                                a = n;
                            mark();
                        };
                        buttons.Add(b);
                        dialog.Controls.Add(b);
                    }
                }
                mark();
                dialog.content = delegate(Graphics g)
                {
                    var r = new Rectangle(34, 77, 340, 48);
                    Fill(g, r, 17, C(0x586579));
                    Fill(g, r, 17, Color.FromArgb(slider.Value * 255 / 100, surfaces[t]));
                    using (var path = Round(r, 34))
                    using (var p = new Pen(Color.FromArgb(55, Color.White), 2))
                        g.DrawPath(p, path);
                    MeterChevron(g, 45, 101, 5, 2, false);
                    using (var dot = new SolidBrush(accents[a]))
                        g.FillEllipse(dot, 63, 98, 6, 6);
                    Txt(g, caption, new Rectangle(78, 77, 250, 48), 15, Color.White, true);
                    Txt(
                        g,
                        "\uE72E",
                        new Rectangle(332, 77, 34, 48),
                        14,
                        accents[a],
                        false,
                        1,
                        "Segoe MDL2 Assets"
                    );
                    Txt(g, "Цвет фона", new Rectangle(36, 136, 250, 28), 14, Color.White, true);
                    Txt(g, "Цвет акцента", new Rectangle(36, 211, 250, 28), 14, Color.White, true);
                    Txt(g, "Непрозрачность", new Rectangle(36, 287, 250, 26), 14, Color.White, true);
                    Txt(g, slider.Value + " %", new Rectangle(285, 287, 84, 26), 14, accents[0], true, 2);
                };
                dialog.Controls.Add(slider);
                dialog.ActionButton("Отмена", 16, 378, 139, false, DialogResult.Cancel);
                dialog.ActionButton("Применить", 165, 378, 227, true, DialogResult.OK);
                if (dialog.ShowDialog(owner) != DialogResult.OK)
                    return;
                theme = t;
                accent = a;
                opacity = slider.Value;
                StoreTool(Text + "Theme", theme);
                StoreTool(Text + "Accent", accent);
                StoreTool(Text + "Opacity", opacity);
                var old = mintInk;
                var oldField = field;
                ApplyColors();
                foreach (Control c in Controls)
                {
                    if (c.BackColor == oldField)
                        c.BackColor = field;
                    if (c.ForeColor == old)
                        c.ForeColor = mintInk;
                }
                ApplyPanel();
            }
        }

        void ApplyColors()
        {
            BackColor = surfaces[theme];
            field = ControlPaint.Light(BackColor, .12f);
            mintInk = accents[accent];
            Opacity = opacity / 100.0;
        }

        Point anchor;

        protected FloatPanel(string name, int w, int h)
        {
            Text = name;
            ClientSize = new Size(w, h);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            theme = Math.Max(
                0,
                Math.Min(surfaces.Length - 1, ToolInt(name + "Theme", ToolInt("StatsThemePalette", 2)))
            );
            accent = Math.Max(0, Math.Min(accents.Length - 1, ToolInt(name + "Accent", 0)));
            opacity = Math.Max(35, Math.Min(100, ToolInt(name + "Opacity", ToolInt("StatsOpacity", 91))));
            ApplyColors();
            ForeColor = ink;
            Font = new Font("Segoe UI", 10f);
            ShapeIsland(this, 36);
            title = Caption(name, 39, 4, w - 139, 31);
            title.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            title.ForeColor = ink;
            title.Cursor = Cursors.SizeAll;
            title.MouseDown += delegate(object o, MouseEventArgs e)
            {
                anchor = e.Location;
            };
            title.MouseMove += delegate(object o, MouseEventArgs e)
            {
                if (!locked && e.Button == MouseButtons.Left && title.Capture)
                    Location = new Point(Left + e.X - anchor.X, Top + e.Y - anchor.Y);
            };
            Btn("×", w - 64, 5, 28, 28, Hide);
            title.MouseUp += delegate
            {
                StoreTool(name + "X", Left);
                StoreTool(name + "Y", Top);
            };
            VisibleChanged += delegate
            {
                if (!Disposing && !IsDisposed)
                    StoreTool(
                        "WidgetShow"
                            + (
                                this is TimePanel ? 0
                                : this is NotesPanel ? 1
                                : 2
                            ),
                        Visible ? 1 : 0
                    );
            };
            FormClosing += delegate(object o, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var g = e.Graphics;

            if (!(this is KeysPanel))
                Outline(g, this, U(36), Color.FromArgb(55, 255, 255, 255));
            using (var dot = new SolidBrush(mintInk))
                g.FillEllipse(dot, U(29), U(17), U(6), U(6));
            using (var line = new Pen(Color.FromArgb(38, Color.White)))
            {
                for (int i = 1; i <= 3; i++)
                    g.DrawLine(line, Width - U(2 + 32 * i), U(10), Width - U(2 + 32 * i), U(29));
                if (!Compact)
                    g.DrawLine(line, U(14), U(38), Width - U(14), U(38));
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            MeterSurface(e.Graphics, ClientRectangle, BackColor);
        }

        public void Place(int n)
        {
            var saved = new Point(ToolInt(Text + "X", -100000), ToolInt(Text + "Y", -100000));
            if (Screen.FromPoint(saved).WorkingArea.Contains(new Rectangle(saved, Size)))
            {
                Location = saved;
                return;
            }
            if (
                Created
                && Screen.FromControl(this).WorkingArea.IntersectsWith(new Rectangle(Left, Top, Width, 30))
            )
                return;
            var r = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(
                r.Right - Width - 18,
                Math.Min(r.Bottom - Height, r.Top + 48 + new[] { 0, 206, 579 }[n])
            );
        }

        protected Label Caption(string text, int x, int y, int w, int h)
        {
            var l = new SmoothLabel
            {
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Text = text,
                Bounds = new Rectangle(x, y, w, h),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
            };
            Controls.Add(l);
            return l;
        }

        protected Button Btn(string name, int x, int y, int width, int height, Action click)
        {
            var b = new ToolButton
            {
                Text = name,
                Bounds = new Rectangle(x, y, width, height),
                FlatStyle = FlatStyle.Flat,
                BackColor = field,
                ForeColor = ink,
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += delegate
            {
                click();
            };
            Controls.Add(b);
            return b;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                pulse.Dispose();
            base.Dispose(disposing);
        }
    }

    sealed class TimePanel : FloatPanel
    {
        readonly Stopwatch[] watches = { new Stopwatch(), new Stopwatch(), new Stopwatch() };
        readonly Label face;
        readonly TextBox minuteEntry;
        int minutes;
        readonly Button less,
            more;
        readonly Button toggle,
            reset;
        readonly Button[] modes = new Button[3];
        int mode;
        readonly long[] savedMs = new long[3];
        bool finished;

        public TimePanel()
            : base("Время", 348, 186)
        {
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                modes[i] = Btn(
                    new[] { "Часы", "Таймер", "Секундомер" }[i],
                    12 + i * 109,
                    40,
                    105,
                    30,
                    delegate
                    {
                        SelectMode(n);
                    }
                );
            }
            face = Caption("", 10, 71, 328, 58);
            face.Font = new Font("Segoe UI", 25f, FontStyle.Bold);
            face.TextAlign = ContentAlignment.MiddleCenter;
            minutes = Math.Max(1, Math.Min(1440, ToolInt("TimerMinutes", 5)));
            minuteEntry = new TextBox
            {
                Text = minutes.ToString(),
                Bounds = new Rectangle(42, 141, 52, 25),
                MaxLength = 4,
                TextAlign = HorizontalAlignment.Center,
                BorderStyle = BorderStyle.None,
                BackColor = field,
                ForeColor = ink,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            };
            Controls.Add(minuteEntry);
            minuteEntry.KeyPress += delegate(object sender, KeyPressEventArgs e)
            {
                if (!Char.IsControl(e.KeyChar) && !Char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };
            minuteEntry.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    CommitMinutes();
                    toggle.Focus();
                    e.SuppressKeyPress = true;
                }
            };
            minuteEntry.Leave += delegate
            {
                CommitMinutes();
            };
            less = Btn(
                "−",
                8,
                134,
                29,
                34,
                delegate
                {
                    SetMinutes(minutes - 1);
                }
            );
            more = Btn(
                "+",
                99,
                134,
                29,
                34,
                delegate
                {
                    SetMinutes(minutes + 1);
                }
            );
            toggle = Btn(
                "Старт",
                132,
                134,
                99,
                34,
                delegate
                {
                    if (finished && mode == 1)
                    {
                        finished = false;
                        savedMs[1] = 0;
                        watches[1].Reset();
                    }
                    if (watches[mode].IsRunning)
                        watches[mode].Stop();
                    else
                        watches[mode].Start();
                    RefreshTime();
                }
            );
            reset = Btn(
                "Сброс",
                237,
                134,
                98,
                34,
                delegate
                {
                    savedMs[mode] = 0;
                    watches[mode].Reset();
                    if (mode == 1)
                        finished = false;
                    RefreshTime();
                }
            );

            for (int i = 1; i <= 2; i++)
                savedMs[i] = Math.Max(0, ToolInt("TimeMs" + i, 0));
            pulse.Interval = 100;
            pulse.Tick += delegate
            {
                RefreshTime();
            };
            SetupPanel();
            VisibleChanged += delegate
            {
                RefreshTime();
            };
            SelectMode(Math.Max(0, Math.Min(2, ToolInt("TimeMode", 0))));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
                for (int i = 1; i <= 2; i++)
                    StoreTool(
                        "TimeMs" + i,
                        (int)(
                            i == 1 && finished
                                ? 0
                                : Math.Min(int.MaxValue, savedMs[i] + watches[i].ElapsedMilliseconds)
                        )
                    );
            base.Dispose(disposing);
        }

        void CommitMinutes()
        {
            int n;
            SetMinutes(int.TryParse(minuteEntry.Text, out n) ? n : minutes);
        }

        void SetMinutes(int n)
        {
            minutes = Math.Max(1, Math.Min(1440, n));
            minuteEntry.Text = minutes.ToString();
            StoreTool("TimerMinutes", minutes);
            RefreshTime();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (mode != 1 || Compact)
                return;
            var g = e.Graphics;
            Fill(g, new Rectangle(U(39), U(134), U(58), U(34)), U(9), field);
            var track = new Rectangle(U(14), U(125), U(320), U(3));
            Fill(g, track, 2, field);
            track.Width = (int)(
                track.Width
                * Math.Max(0, 1 - (savedMs[1] + watches[1].ElapsedMilliseconds) / (minutes * 60000.0))
            );
            if (track.Width > 1)
                Fill(g, track, 2, mintInk);
        }

        void SelectMode(int n)
        {
            mode = n;
            StoreTool("TimeMode", n);
            for (int i = 0; i < 3; i++)
                modes[i].ForeColor = i == mode ? mintInk : ink;
            minuteEntry.Visible = less.Visible = more.Visible = n == 1;
            toggle.Visible = reset.Visible = n != 0;
            LayoutBody();
            RefreshTime();
            Invalidate();
        }

        protected override void LayoutBody()
        {
            minuteEntry.Top = U(151) - minuteEntry.Height / 2;
            if (Compact)
                title.Text = face.Text;
            face.Top = U(mode == 0 ? 89 : 71);
            if (Math.Abs(face.Font.Size - 25 * ratio) > .1f)
                face.Font = new Font("Segoe UI", 25 * ratio, FontStyle.Bold);
        }

        void RefreshTime()
        {
            pulse.Interval = Visible && mode == 2 && watches[2].IsRunning ? 16 : 100;
            var left =
                TimeSpan.FromMinutes(minutes) - watches[1].Elapsed - TimeSpan.FromMilliseconds(savedMs[1]);
            if (left <= TimeSpan.Zero && watches[1].IsRunning)
            {
                watches[1].Stop();
                finished = true;
                title.Text = "Время истекло";
                System.Media.SystemSounds.Exclamation.Play();
                if (!Visible)
                    Show();
            }
            if (!finished)
                title.Text = mode == 1 ? "Таймер · минуты" : "Время";
            less.Enabled =
                more.Enabled =
                minuteEntry.Enabled =
                    watches[1].ElapsedTicks == 0 && savedMs[1] == 0;
            var watch = watches[mode];
            toggle.Text = watch.IsRunning ? "Пауза" : "Старт";
            face.ForeColor = ink;
            var t =
                mode == 1
                    ? TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(left.TotalSeconds)))
                    : watch.Elapsed + TimeSpan.FromMilliseconds(savedMs[mode]);
            face.Text =
                mode == 0
                    ? DateTime.Now.ToString("HH:mm:ss")
                    : String.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                        + (mode == 2 ? "." + ((int)t.Milliseconds / 10).ToString("00") : "");
            if (Compact && !finished)
                title.Text = face.Text;
            if (mode == 1 && Visible && !Compact)
                Invalidate(new Rectangle(0, U(124), Width, U(6)));
            pulse.Enabled = Visible || watches[1].IsRunning;
        }
    }

    sealed class NotesPanel : FloatPanel
    {
        readonly TextBox memo,
            input,
            amount,
            discount,
            goal;
        readonly ListBox tasks,
            barter;
        readonly Button[] tabs = new Button[3];
        readonly Button add,
            remove,
            pin,
            plus,
            minus;
        readonly Label amountLabel,
            discountLabel;
        readonly Timer animate = new Timer { Interval = 16 };
        readonly Stopwatch age = new Stopwatch();
        object appearing;
        int view,
            percent;

        public sealed class Item
        {
            public string name;
            public int count,
                total;
            public bool pinned,
                done;

            public override string ToString()
            {
                return name;
            }

            public int Target(int pct)
            {
                return (int)Math.Ceiling(total * (100 - Math.Max(0, Math.Min(100, pct))) / 100m);
            }
        }

        TextBox Entry(string name, int x, int y, int w, string initial)
        {
            var box = new TextBox
            {
                Name = name,
                Text = initial,
                Bounds = new Rectangle(x, y, w, 25),
                BackColor = field,
                ForeColor = ink,
                Font = new Font("Segoe UI", 11f),
                BorderStyle = BorderStyle.None,
                MaxLength = name == "name" ? 180 : 7,
                TextAlign = name == "name" ? HorizontalAlignment.Left : HorizontalAlignment.Center,
            };
            if (name != "name")
                box.KeyPress += delegate(object sender, KeyPressEventArgs e)
                {
                    if (!Char.IsControl(e.KeyChar) && !Char.IsDigit(e.KeyChar))
                        e.Handled = true;
                };
            box.Enter += delegate
            {
                box.SelectAll();
            };
            Controls.Add(box);
            return box;
        }

        ListBox Rows(string name, int height)
        {
            var list = new ListBox
            {
                Name = name,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 46,
                Bounds = new Rectangle(14, 129, 374, height),
                IntegralHeight = false,
                BackColor = BackColor,
                ForeColor = ink,
                BorderStyle = BorderStyle.None,
            };
            list.DrawItem += PaintItem;
            Controls.Add(list);
            return list;
        }

        public NotesPanel()
            : base("Заметки и задачи", 402, 419)
        {
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                tabs[i] = Btn(
                    new[] { "Список", "Чек-лист", "Бартер" }[i],
                    14 + 126 * i,
                    42,
                    121,
                    32,
                    delegate
                    {
                        Switch(n);
                    }
                );
            }
            memo = new TextBox
            {
                Multiline = true,
                Bounds = new Rectangle(18, 92, 366, 306),
                Font = new Font("Segoe UI", 11f),
                ScrollBars = ScrollBars.Vertical,
                BackColor = field,
                ForeColor = ink,
                BorderStyle = BorderStyle.None,
                AcceptsReturn = true,
            };
            Controls.Add(memo);
            input = Entry("name", 24, 93, 175, "");
            goal = Entry("goal", 222, 93, 56, "1");
            tasks = Rows("tasks", 239);
            barter = Rows("barter", 190);
            add = Btn("Добавить", 293, 85, 95, 36, AddTask);
            amountLabel = Caption("Кол-во", 14, 323, 62, 36);
            amount = Entry("amount", 81, 331, 68, "1");
            minus = Btn(
                "−",
                163,
                323,
                38,
                36,
                delegate
                {
                    Step(-1);
                }
            );
            plus = Btn(
                "+",
                206,
                323,
                38,
                36,
                delegate
                {
                    Step(1);
                }
            );
            discountLabel = Caption("Скидка %", 253, 323, 77, 36);
            percent = Math.Max(0, Math.Min(100, ToolInt("Discount", 0)));
            discount = Entry("discount", 338, 331, 41, percent.ToString());
            discount.MaxLength = 3;
            discount.TextChanged += delegate
            {
                int v;
                if (!int.TryParse(discount.Text, out v))
                    return;
                percent = Math.Min(100, v);
                StoreTool("Discount", percent);
                barter.Invalidate();
            };
            discount.Leave += delegate
            {
                discount.Text = percent.ToString();
            };
            amount.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    Step(e.Shift ? -1 : 1);
                }
            };
            pin = Btn("Закрепить", 14, 371, 183, 34, Pin);
            remove = Btn(
                "Удалить",
                205,
                371,
                183,
                34,
                delegate
                {
                    var list = view == 1 ? tasks : barter;
                    if (list.SelectedIndex < 0)
                        return;
                    int index = list.SelectedIndex;
                    list.Items.RemoveAt(index);
                    list.SelectedIndex = Math.Min(index, list.Items.Count - 1);
                    SaveNotes();
                }
            );
            tasks.MouseDown += delegate(object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                    ToggleTask(tasks.IndexFromPoint(e.Location));
            };
            tasks.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Space)
                {
                    e.SuppressKeyPress = true;
                    ToggleTask(tasks.SelectedIndex);
                }
            };
            barter.SelectedIndexChanged += delegate
            {
                if (view == 2)
                    UpdatePin();
            };
            input.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    AddTask();
                }
            };
            using (var key = Registry.CurrentUser.OpenSubKey(prefs))
            {
                if (key != null)
                {
                    memo.Text = key.GetValue("Memo") as string ?? "";
                    foreach (string item in key.GetValue("Todo") as string[] ?? new string[0])
                        if (item.Length > 1)
                            tasks.Items.Add(new Item { name = item.Substring(1), done = item[0] == '1' });
                    foreach (string row in key.GetValue("Trades") as string[] ?? new string[0])
                    {
                        string[] f = row.Split(new[] { '|' }, 4);
                        int done,
                            max;
                        if (
                            f.Length == 4
                            && int.TryParse(f[1], out done)
                            && int.TryParse(f[2], out max)
                            && max > 0
                        )
                            barter.Items.Add(
                                new Item
                                {
                                    pinned = f[0] == "1",
                                    count = done,
                                    total = max,
                                    name = f[3],
                                }
                            );
                    }
                }
            }
            if (barter.Items.Count > 0)
                barter.SelectedIndex = 0;
            pulse.Interval = 400;
            pulse.Tick += delegate
            {
                SaveNotes();
            };
            memo.TextChanged += delegate
            {
                pulse.Stop();
                pulse.Start();
            };
            animate.Tick += delegate
            {
                if (age.ElapsedMilliseconds >= 180)
                {
                    animate.Stop();
                    appearing = null;
                }
                (view == 1 ? tasks : barter).Invalidate();
            };
            VisibleChanged += delegate
            {
                if (!Visible && !Disposing)
                    SaveNotes();
            };
            SetupPanel();
            Switch(Math.Max(0, Math.Min(2, ToolInt("NotesView", 0))));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Compact)
                return;
            foreach (var c in new[] { memo, input, amount, discount, goal })
                if (c.Visible)
                    Fill(e.Graphics, Rectangle.Inflate(c.Bounds, U(c == memo ? 4 : 9), U(7)), U(10), field);
        }

        void PaintItem(object sender, DrawItemEventArgs e)
        {
            var list = (ListBox)sender;
            if (e.Index < 0 || e.Index >= list.Items.Count)
                return;
            var item = (Item)list.Items[e.Index];
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var b = new SolidBrush(BackColor))
                g.FillRectangle(b, e.Bounds);
            var r = Rectangle.Inflate(e.Bounds, -1, -U(3));
            if (item == appearing)
            {
                int gap = U((int)(16 * Math.Pow(1 - Math.Min(1, age.ElapsedMilliseconds / 180.0), 3)));
                r.X += gap;
                r.Width -= gap;
            }
            bool trade = list == barter,
                selected = e.Index == list.SelectedIndex,
                done = trade ? item.count >= item.Target(percent) : item.done;
            Fill(g, r, U(14), field);
            if (selected)
                using (var p = new Pen(Color.FromArgb(160, mintInk)))
                using (var path = Round(r, U(28)))
                    g.DrawPath(p, path);
            if (trade)
            {
                int right = r.Right - U(14),
                    size = U(14);
                string now = item.count + " / " + item.Target(percent);
                string old = percent > 0 && item.Target(percent) != item.total ? item.total.ToString() : "";
                using (var font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    if (old.Length > 0)
                    {
                        int width = (int)Math.Ceiling(g.MeasureString(old, font).Width);
                        var muted = Color.FromArgb(185, ink);
                        using (var brush = new SolidBrush(muted))
                            g.DrawString(
                                old,
                                font,
                                brush,
                                right - width,
                                r.Y + (r.Height - font.GetHeight(g)) / 2f
                            );
                        using (var pen = new Pen(muted, 1.4f))
                            g.DrawLine(pen, right - width, r.Y + r.Height / 2, right, r.Y + r.Height / 2);
                        right -= width + U(6);
                    }
                    int span = Math.Min(
                        right - r.Left - U(72),
                        (int)Math.Ceiling(g.MeasureString(now, font).Width) + U(6)
                    );
                    Txt(g, now, new Rectangle(right - span, r.Y, span, r.Height), size, ink, true, 2);
                    Txt(
                        g,
                        (item.pinned ? "★  " : "") + item.name,
                        new Rectangle(
                            r.Left + U(14),
                            r.Y,
                            Math.Max(1, right - span - r.Left - U(20)),
                            r.Height
                        ),
                        U(15),
                        ink,
                        true
                    );
                }
                return;
            }
            int x = r.X + U(21),
                y = r.Y + r.Height / 2,
                d = U(9);
            using (var p = new Pen(mintInk, 1.5f))
                g.DrawEllipse(p, x - d, y - d, d * 2, d * 2);
            if (done)
            {
                Fill(g, new Rectangle(x - d, y - d, d * 2, d * 2), d, mintInk);
                using (var p = new Pen(BackColor, 2))
                    g.DrawLines(
                        p,
                        new[]
                        {
                            new Point(x - U(5), y),
                            new Point(x - U(1), y + U(4)),
                            new Point(x + U(5), y - U(4)),
                        }
                    );
            }
            Txt(
                g,
                (item.pinned ? "★  " : "") + item.name,
                new Rectangle(r.X + U(38), r.Y, r.Width - U(47), r.Height),
                U(15),
                ink,
                true
            );
        }

        void Switch(int n)
        {
            view = n;
            for (int i = 0; i < 3; i++)
                tabs[i].ForeColor = i == n ? mintInk : ink;
            memo.Visible = n == 0;
            tasks.Visible = n == 1;
            amountLabel.Visible =
                discountLabel.Visible =
                amount.Visible =
                discount.Visible =
                goal.Visible =
                barter.Visible =
                minus.Visible =
                plus.Visible =
                    n == 2;
            input.Visible = add.Visible = remove.Visible = pin.Visible = n != 0;
            LayoutBody();
            title.Text = n == 2 ? "Бартер · предмет и цель" : "Заметки и задачи";
            UpdatePin();
            StoreTool("NotesView", view);
            Invalidate();
        }

        void UpdatePin()
        {
            var item = barter.SelectedItem as Item;
            pin.Text =
                view == 1 ? "Наверх"
                : item != null && item.pinned ? "Открепить"
                : "Закрепить";
        }

        protected override void LayoutBody()
        {
            input.Width = U(view == 1 ? 254 : 175);
            tasks.ItemHeight = barter.ItemHeight = U(46);
            tasks.BackColor = barter.BackColor = BackColor;
        }

        void ToggleTask(int index)
        {
            if (index < 0)
                return;
            var t = (Item)tasks.Items[index];
            t.done = !t.done;
            tasks.Invalidate();
            SaveNotes();
        }

        void Step(int sign)
        {
            var item = barter.SelectedItem as Item;
            int delta;
            if (item == null || !int.TryParse(amount.Text, out delta) || delta < 1)
                return;
            item.count = (int)Math.Min(int.MaxValue, Math.Max(0L, item.count + (long)sign * delta));
            barter.Invalidate();
            SaveNotes();
        }

        void Pin()
        {
            var list = view == 1 ? tasks : barter;
            var item = list.SelectedItem as Item;
            if (item == null)
                return;
            if (view == 2)
                item.pinned = !item.pinned;
            list.Items.Remove(item);
            list.Items.Insert(view == 1 || item.pinned ? 0 : list.Items.Count, item);
            list.SelectedItem = item;
            SaveNotes();
        }

        void AddTask()
        {
            string text = input.Text.Trim();
            if (text == "")
                return;
            int total = 1;
            if (view == 2 && (!int.TryParse(goal.Text, out total) || total < 1))
            {
                goal.Focus();
                return;
            }
            var list = view == 1 ? tasks : barter;
            appearing = new Item { name = text, total = total };
            list.SelectedIndex = list.Items.Add(appearing);
            if (ToolInt("ReduceMotion", 0) == 0)
            {
                age.Restart();
                animate.Start();
            }
            else
                appearing = null;
            input.Clear();
            SaveNotes();
            input.Focus();
        }

        void SaveNotes()
        {
            pulse.Stop();
            try
            {
                var rows = new string[tasks.Items.Count];
                for (int i = 0; i < rows.Length; i++)
                {
                    var t = (Item)tasks.Items[i];
                    rows[i] = (t.done ? "1" : "0") + t.name;
                }
                var trades = new string[barter.Items.Count];
                for (int i = 0; i < trades.Length; i++)
                {
                    var t = (Item)barter.Items[i];
                    trades[i] = (t.pinned ? "1" : "0") + "|" + t.count + "|" + t.total + "|" + t.name;
                }
                using (var key = Registry.CurrentUser.CreateSubKey(prefs))
                {
                    key.SetValue("Memo", memo.Text);
                    key.SetValue("Todo", rows, RegistryValueKind.MultiString);
                    key.SetValue("Trades", trades, RegistryValueKind.MultiString);
                }
            }
            catch (Exception)
            {
                title.Text = "Не удалось сохранить заметки";
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed && tasks != null)
            {
                animate.Dispose();
                SaveNotes();
            }
            base.Dispose(disposing);
        }
    }

    sealed class KeysPanel : FloatPanel
    {
        [DllImport("user32.dll")]
        static extern IntPtr GetKeyboardLayout(uint threadId);

        readonly Label caps,
            num;

        // Only sample the displayed controls. No input events, history or text.
        readonly Keys[] keys =
        {
            Keys.Q,
            Keys.W,
            Keys.E,
            Keys.R,
            Keys.A,
            Keys.S,
            Keys.D,
            Keys.F,
            Keys.ShiftKey,
            Keys.Space,
            Keys.ControlKey,
            Keys.LButton,
            Keys.RButton,
            Keys.Z,
            Keys.X,
            Keys.C,
            Keys.V,
        };
        readonly string[] names =
        {
            "Q",
            "W",
            "E",
            "R",
            "A",
            "S",
            "D",
            "F",
            "Shift",
            "Space",
            "Ctrl",
            "ЛКМ",
            "ПКМ",
            "Z",
            "X",
            "C",
            "V",
        };
        readonly bool[] down = new bool[17];
        readonly int[] counts = new int[17];
        int ticks,
            mask = ToolInt("KeyMask", 131071);
        readonly int[] order = { 0, 1, 2, 3, 4, 5, 6, 7, 13, 14, 15, 16, 8, 9, 10, 11, 12 };

        void ConfigureKeys()
        {
            using (var dialog = new UtilityDialog("Отображаемые клавиши", 260))
            {
                int draft = mask;
                var buttons = new Button[keys.Length];
                Action refresh = delegate
                {
                    foreach (int i in order)
                    {
                        bool shown = (draft & (1 << i)) != 0;
                        buttons[i].BackColor = shown ? C(0x224541) : C(0x2d3545);
                        buttons[i].ForeColor = shown ? accents[0] : C(0xa6b1c6);
                    }
                };
                dialog.content = delegate(Graphics g)
                {
                    Txt(
                        g,
                        "Выберите клавиши для виджета",
                        new Rectangle(32, 69, 340, 32),
                        14,
                        Color.White,
                        true
                    );
                    Txt(g, "Мышь", new Rectangle(307, 115, 70, 26), 13, C(0xa6b1c6), true, 1);
                };
                for (int j = 0; j < rows.Length; j++)
                {
                    int x =
                        30
                        + (
                            j == 0 ? 26
                            : j == 1 ? 39
                            : 0
                        );
                    foreach (int i in rows[j])
                    {
                        int w =
                            i == 8 ? 60
                            : i == 10 ? 68
                            : i == 9 ? 198
                            : 46;
                        buttons[i] = dialog.ActionButton(
                            names[i],
                            x,
                            111 + j * 49,
                            w,
                            false,
                            DialogResult.None
                        );
                        x += w + 6;
                    }
                }
                foreach (int i in order)
                {
                    if (i == 11 || i == 12)
                        buttons[i] = dialog.ActionButton(
                            names[i],
                            310,
                            160 + (i - 11) * 49,
                            64,
                            false,
                            DialogResult.None
                        );
                    buttons[i].Click += delegate
                    {
                        draft ^= 1 << i;
                        refresh();
                    };
                }
                refresh();
                dialog.ActionButton("Все", 16, 336, 68, false, DialogResult.None).Click += delegate
                {
                    draft = (1 << keys.Length) - 1;
                    refresh();
                };
                dialog.ActionButton("Очистить", 92, 336, 110, false, DialogResult.None).Click += delegate
                {
                    draft = 0;
                    refresh();
                };
                dialog.ActionButton("Сохранить", 210, 336, 182, true, DialogResult.OK);
                configuring = true;
                try
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                        return;
                    mask = draft;
                    StoreTool("KeyMask", mask);
                    Array.Clear(down, 0, down.Length);
                    ApplyPanel();
                }
                finally
                {
                    configuring = false;
                }
            }
        }

        bool configuring;

        // Keep the physical positions even when individual keys are disabled.
        static readonly int[][] rows =
        {
            new[] { 0, 1, 2, 3 },
            new[] { 4, 5, 6, 7 },
            new[] { 8, 13, 14, 15, 16 },
            new[] { 10, 9 },
        };

        bool EnabledKey(int i)
        {
            return (mask & (1 << i)) != 0;
        }

        bool MouseShown
        {
            get { return EnabledKey(11) || EnabledKey(12); }
        }

        bool ActiveRow(int[] row)
        {
            foreach (int i in row)
                if (EnabledKey(i))
                    return true;
            return false;
        }

        protected override int BodyHeight
        {
            get
            {
                int n = 0;
                foreach (var row in rows)
                    if (ActiveRow(row))
                        n++;
                return Math.Max(MouseShown ? 176 : 39, n == 0 ? 39 : 54 + 51 * n);
            }
        }
        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000;
                return cp;
            }
        }

        public KeysPanel()
            : base("—", 390, 258)
        {
            title.Width = 33;
            caps = Caption("CAPS", 76, 4, 48, 31);
            num = Caption("NUM", 124, 4, 43, 31);
            Btn("⚙", 171, 5, 36, 28, ConfigureKeys);
            for (int i = 0; i < counts.Length; i++)
                counts[i] = ToolInt("KeyTotal" + i, 0);
            Btn(
                "Сброс",
                212,
                5,
                65,
                28,
                delegate
                {
                    Array.Clear(counts, 0, counts.Length);
                    SaveTotals();
                    Invalidate();
                }
            );
            SetupPanel();
            pulse.Interval = 16;
            pulse.Tick += delegate
            {
                Sample();
            };
            VisibleChanged += delegate
            {
                pulse.Enabled = Visible;
                if (Visible)
                {
                    ticks = 0;
                    Sample();
                }
                else
                    SaveTotals();
            };
        }

        void SaveTotals()
        {
            for (int i = 0; i < counts.Length; i++)
                StoreTool("KeyTotal" + i, counts[i]);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
                SaveTotals();
            base.Dispose(disposing);
        }

        public bool UpdateKey(int i, bool pressed)
        {
            if (Compact || (mask & (1 << i)) == 0 || down[i] == pressed)
                return false;
            down[i] = pressed;
            if (pressed)
                counts[i]++;
            return true;
        }

        void Sample()
        {
            pulse.Interval = Compact || mask == 0 ? 200 : 16;
            if (Compact || mask == 0 || ticks++ % 12 == 0)
                ReadKeys();
            if (Compact || mask == 0 || configuring)
                return;
#if !WINTOOL_TEST
            bool changed = false;
            for (int i = 0; i < keys.Length; i++)
                if ((mask & (1 << i)) != 0)
                    changed |= UpdateKey(i, GetAsyncKeyState((int)keys[i]) < 0);
            if (changed)
                Invalidate();
#endif
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (Compact || mask == 0)
                return;
            g.ScaleTransform(ratio, ratio);
            int n = 0;
            foreach (var row in rows)
                if (ActiveRow(row))
                    n++;
            int y = 46 + (BodyHeight - 54 - 51 * n) / 2;
            int x = MouseShown ? 12 : 60;
            for (int j = 0; j < rows.Length; j++)
            {
                if (!ActiveRow(rows[j]))
                    continue;
                int left =
                    x
                    + (
                        j == 0 ? 26
                        : j == 1 ? 39
                        : 0
                    );
                foreach (int i in rows[j])
                {
                    int width =
                        i == 8 ? 60
                        : i == 10 ? 68
                        : i == 9 ? 198
                        : 46;
                    if (EnabledKey(i))
                        Keycap(g, i, new Rectangle(left, y, width, 45));
                    left += width + 6;
                }
                y += 51;
            }
            if (MouseShown)
                DrawMouse(g, n == 0 ? 151 : 291, (BodyHeight + 38) / 2 - 58);
        }

        void Keycap(Graphics g, int i, Rectangle r)
        {
            bool held = down[i],
                move = i == 1 || (i >= 4 && i <= 6);
            r.Height -= 3;
            if (held)
                r.Y += 3;
            Fill(
                g,
                r,
                16,
                held ? ControlPaint.Dark(mintInk, .55f) : ControlPaint.Light(BackColor, move ? .22f : .10f)
            );
            Txt(
                g,
                names[i],
                new Rectangle(r.X, r.Y + 1, r.Width, 23),
                i == 8 || i == 9 || i == 10 ? 13 : 16,
                ink,
                true,
                1
            );
            CountLabel(g, i, new Rectangle(r.X + 1, r.Y + 22, r.Width - 2, 17));
            if (i == 6 || i == 9)
                Fill(
                    g,
                    new Rectangle(r.X + r.Width / 2 - 6, r.Bottom - 3, 12, 2),
                    1,
                    Color.FromArgb(130, Color.White)
                );
        }

        void CountLabel(Graphics g, int i, Rectangle box)
        {
            string value = counts[i].ToString();
            if (value.Length > 6)
                value = (counts[i] / 1000000.0).ToString("0.#") + "M";
            Txt(g, value, box, value.Length > 5 ? 9 : 11, ink, false, 1);
        }

        void DrawMouse(Graphics g, int x, int y)
        {
            var shell = new Rectangle(x, y, 86, 116);
            Fill(g, shell, 76, field);
            using (var path = Round(shell, 76))
            {
                var state = g.Save();
                g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
                for (int k = 0; k < 2; k++)
                {
                    int i = 11 + k,
                        left = x + k * 43;
                    if (!EnabledKey(i))
                        continue;
                    using (
                        var b = new SolidBrush(
                            down[i] ? ControlPaint.Dark(mintInk, .55f) : ControlPaint.Light(BackColor, .18f)
                        )
                    )
                        g.FillRectangle(b, left, y, 43, 62);
                    var box = new Rectangle(left + (k == 0 ? -2 : 2), y + 18, 43, 21);
                    Txt(g, names[i], box, 11, ink, true, 1);
                    box.Y += 19;
                    CountLabel(g, i, box);
                }
                using (var p = new Pen(BackColor, 2))
                {
                    g.DrawLine(p, x + 43, y, x + 43, y + 62);
                    g.DrawLine(p, x, y + 62, x + 86, y + 62);
                }
                g.Restore(state);
            }
            Fill(g, new Rectangle(x + 37, y + 18, 12, 29), 12, BackColor);
            Fill(g, new Rectangle(x + 40, y + 21, 6, 21), 6, mintInk);
            Fill(g, new Rectangle(x + 41, y + 83, 4, 14), 4, Color.FromArgb(140, mintInk));
        }

        IntPtr lastLayout;

        void ReadKeys()
        {
            uint pid;
            var layout = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out pid));
            if (layout != lastLayout || title.Text.Length == 0)
            {
                lastLayout = layout;
                try
                {
                    title.Text = System
                        .Globalization.CultureInfo.GetCultureInfo((int)(layout.ToInt64() & 65535))
                        .TwoLetterISOLanguageName.ToUpperInvariant();
                }
                catch (ArgumentException)
                {
                    title.Text = "—";
                }
            }
            caps.ForeColor = Control.IsKeyLocked(Keys.CapsLock) ? mintInk : C(0x8995ac);
            num.ForeColor = Control.IsKeyLocked(Keys.NumLock) ? mintInk : C(0x8995ac);
        }
    }

    sealed class AreaPicker : Form
    {
        Bitmap frame,
            shade;
        Point origin;
        Rectangle area;
        bool selecting;

        public AreaPicker()
        {
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            var bounds = SystemInformation.VirtualScreen;
            MaximumSize = bounds.Size;
            Bounds = bounds;
            frame = new Bitmap(bounds.Width, bounds.Height);
            try
            {
                using (var g = Graphics.FromImage(frame))
                    g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }
            catch
            {
                frame.Dispose();
                throw;
            }
            shade = (Bitmap)frame.Clone();
            using (var g = Graphics.FromImage(shade))
            using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                g.FillRectangle(b, 0, 0, shade.Width, shade.Height);
            Shown += delegate
            {
                Bounds = bounds;
                Activate();
            };
            KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                    DialogResult = DialogResult.Cancel;
            };
            MouseDown += delegate(object o, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left)
                {
                    DialogResult = DialogResult.Cancel;
                    return;
                }
                origin = e.Location;
                selecting = true;
                Capture = true;
            };
            MouseMove += delegate(object o, MouseEventArgs e)
            {
                if (selecting)
                {
                    var old = area;
                    area = Box(origin, e.Location, ClientRectangle);
                    if (old == area)
                        return;
                    if (old.Width == 0 || old.Height == 0 || area.Width == 0 || area.Height == 0)
                    {
                        Invalidate();
                        return;
                    }
                    using (var dirty = new Region(Rectangle.Inflate(old, 3, 3)))
                    {
                        dirty.Union(Rectangle.Inflate(area, 3, 3));
                        var same = Rectangle.Intersect(old, area);
                        if (same.Width > 6 && same.Height > 6)
                            dirty.Exclude(Rectangle.Inflate(same, -3, -3));
                        Invalidate(dirty);
                    }
                }
            };
            MouseUp += delegate(object o, MouseEventArgs e)
            {
                if (!selecting)
                    return;
                area = Box(origin, e.Location, ClientRectangle);
                selecting = false;
                Capture = false;
                if (area.Width > 1 && area.Height > 1)
                    DialogResult = DialogResult.OK;
            };
        }

        public static Rectangle Box(Point a, Point b, Rectangle bounds)
        {
            return Rectangle.Intersect(
                bounds,
                Rectangle.FromLTRB(
                    Math.Min(a.X, b.X),
                    Math.Min(a.Y, b.Y),
                    Math.Max(a.X, b.X),
                    Math.Max(a.Y, b.Y)
                )
            );
        }

        public Bitmap Selection()
        {
            return frame.Clone(area, frame.PixelFormat);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var clip = e.ClipRectangle;
            g.DrawImage(shade, clip, clip, GraphicsUnit.Pixel);
            if (area.Width > 0 && area.Height > 0)
            {
                var part = Rectangle.Intersect(area, clip);
                if (part.Width > 0 && part.Height > 0)
                    g.DrawImage(frame, part, part, GraphicsUnit.Pixel);
                using (var p = new Pen(accents[0], 2))
                    g.DrawRectangle(p, area);
            }
            else
            {
                var r = Screen.FromPoint(Cursor.Position).Bounds;
                var tip = new Rectangle(r.Left - Left + r.Width / 2 - 195, r.Top - Top + 35, 390, 44);
                Fill(g, tip, 13, C(0x191d27));
                Txt(g, "Выделите область мышью   ·   Esc — отмена", tip, 15, Color.White, true, 1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && shade != null)
            {
                shade.Dispose();
                shade = null;
            }
            if (disposing && frame != null)
            {
                frame.Dispose();
                frame = null;
            }
            base.Dispose(disposing);
        }
    }
}
