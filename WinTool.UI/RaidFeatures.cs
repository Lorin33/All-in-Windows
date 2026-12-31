using System;
using System.Collections.Generic;
using System.Drawing;

partial class Island
{
    sealed partial class RaidMap
    {
        // Static guide only. References: Tarkov.dev, Tarkov Map Pro and tarkov.help/en/article/guide-terminal.
        readonly List<Spot> marked = new List<Spot>(),
            story = new List<Spot>();
        bool showMarked = true,
            cards = true,
            division;
        List<Waypoint> savedRoute;
        bool StoryActive
        {
            get { return savedRoute != null; }
        }
        bool DefaultMines
        {
            get { return mapId == 4 || mapId == 5; }
        }
        bool Compact
        {
            get { return HasStops || marked.Count > 0 || mapId == 9 || mapId == 10 || mapId == 11; }
        }

        static string SpotType(Spot s)
        {
            switch (s.Feature)
            {
                case 8:
                    return "Спавн";
                case 9:
                    return "Лут";
                case 10:
                    return "Доступ";
                case 11:
                    return "Отряд";
                case 12:
                    return "Меченая";
                case 15:
                    return "Ключ";
                case 16:
                    return "Документ";
                case 17:
                    return "Щиток";
                case 14:
                    return "Медицина";
                case 13:
                    return "Ориентир";
            }
            return s.Group == BossGroup ? "Зона боссов" : fares[(int)s.Info.Kind];
        }

        static Color CardColor(string name)
        {
            return C(
                name.StartsWith("Крас") ? 0xff6566
                : name.StartsWith("Зел") ? 0x70ed97
                : name.StartsWith("Чёр") ? 0xb7bdc8
                : name.StartsWith("Син") ? 0x73acff
                : name.StartsWith("Жёл") ? 0xffe26b
                : name.StartsWith("Фио") ? 0xd593ff
                : 0xeeeeee
            );
        }

        static Spot Reference(PointF p, int floor, int kind, string title)
        {
            string first =
                kind == 8 ? "Здесь может появиться карта доступа."
                : kind == 9 ? "Возможное место появления ценного лута."
                : kind == 10 ? "Точка доступа или управления."
                : "Возможная позиция Black Division.";
            string second =
                kind == 8 ? "Значок ключа указывает на дверь или выключатель."
                : kind == 10 ? "Сверьте условия открытия в рейде."
                : "По справочным данным. Появление не гарантировано.";
            if (title == "Цветные карты")
            {
                first = "Красная, синяя, зелёная, жёлтая,";
                second = "фиолетовая или чёрная. Спавн не гарантирован.";
            }
            return new Spot(
                p.X,
                p.Y,
                kind == 9 ? 1 : 3,
                title,
                Side.Both,
                1,
                floor,
                new Guide(Fare.All, first, second),
                kind
            );
        }

        void Zone(int x, int z, int floor, string title, string first, string second)
        {
            var p = plan.ProjectAt(x, z);
            extraZones.Add(
                new Spot(p.X, p.Y, BossGroup, title, Side.Both, 1, floor, new Guide(Fare.All, first, second))
            );
        }

        void Marked(int x, int z, int floor, string title, string key)
        {
            var p = plan == null ? Project(x, z) : plan.ProjectAt(x, z);
            marked.Add(
                new Spot(
                    p.X,
                    p.Y,
                    3,
                    title,
                    Side.Both,
                    1,
                    floor,
                    new Guide(Fare.Item, "Ключ · " + key, LevelAt(floor).Name + "  ·  " + MapTitle),
                    12
                )
            );
        }

        void Tagilla(double x, double z, int floor)
        {
            var p = plan.ProjectAt(x, z);
            extraZones.Add(
                new Spot(
                    p.X,
                    p.Y,
                    BossGroup,
                    "Тагилла",
                    Side.Both,
                    1,
                    floor,
                    new Guide(
                        Fare.All,
                        "Возможная точка появления · " + LevelAt(floor).Name,
                        "На первом этаже шесть точек, на втором — одна."
                    )
                )
            );
        }

        bool labNotes = true;

        void Labyrinth()
        {
            extra.RemoveAll(s => s.Group == 3);
            LabKey(
                "Ключ 01",
                -31.01,
                58.91,
                -23.73,
                64.65,
                -33.49,
                70.51,
                -45.19,
                60.36,
                -42.57,
                64.85,
                -34.39,
                59.98
            );
            LabKey("Ключ 02", -2.48, -34.2, 3.51, -36.33, .04, -31.43, -1.08, -35.73, 7.25, -31.91);
            LabKey("Ключ 03", -30.08, -15.52, -43.87, -14.98, -30.63, -15.29, -50.45, -13.38);
            LabKey(
                "Ключ 04",
                17.14,
                62.86,
                22.58,
                58.46,
                22.97,
                62.41,
                19.08,
                60.37,
                24.33,
                58.94,
                18.36,
                61.93
            );
            LabKey("Комната наблюдения", 9.37, 7.66, -4.73, 10.18, -7.2, 30.81, -15.03, 51.26, 11.27, 31.41);
            LabKey(
                "Помещение с телами",
                9.65,
                -11.13,
                .26,
                54.58,
                3.73,
                28.7,
                -17.22,
                48.16,
                -2.42,
                4.48,
                -6.83,
                14.97,
                5.35,
                40.97
            );
            LabKey("Комната пыток", 17.53, 6.93);
            LabKey("Выход из Лабиринта", -10.4, 39.66);
            double[] docs =
            {
                -6.51,
                35.67,
                -9.11,
                30.45,
                -5.45,
                26.64,
                9.44,
                2.97,
                -10.93,
                22.62,
                -9.04,
                28.19,
                -11.2,
                30.12,
                -9.21,
                36.28,
                -8.45,
                26.32,
            };
            for (int i = 0; i < docs.Length; i += 2)
            {
                var p = plan.ProjectAt(docs[i], docs[i + 1]);
                extra.Add(
                    new Spot(
                        p.X,
                        p.Y,
                        3,
                        "Лабрис · " + (i / 2 + 1),
                        Side.Both,
                        1,
                        0,
                        new Guide(
                            Fare.All,
                            "Исследовательские записи «Лабрис».",
                            "Возможное место появления документа."
                        ),
                        16
                    )
                );
            }
        }

        void LabKey(string name, double x, double z, params double[] coords)
        {
            var door = plan.ProjectAt(x, z);
            extra.Add(
                new Spot(
                    door.X,
                    door.Y,
                    3,
                    name,
                    Side.Both,
                    1,
                    0,
                    new Guide(
                        Fare.All,
                        "Запертая дверь · " + name,
                        "Золотые ключи показывают возможные места находок."
                    ),
                    10
                )
            );
            for (int i = 0; i < coords.Length; i += 2)
            {
                var p = plan.ProjectAt(coords[i], coords[i + 1]);
                extra.Add(
                    new Spot(
                        p.X,
                        p.Y,
                        3,
                        name,
                        Side.Both,
                        1,
                        0,
                        new Guide(
                            Fare.All,
                            "Здесь может появиться ключ · " + name,
                            "Точка "
                                + (i / 2 + 1)
                                + " из "
                                + coords.Length / 2
                                + " · наличие не гарантировано."
                        ),
                        15
                    )
                );
            }
        }

        void ConfigureFeatures()
        {
            marked.Clear();
            story.Clear();
            division = false;
            switch (MapKey)
            {
                case "customs":
                    Marked(181, 184, 3, "Общежитие · 314", "от меченой комнаты 314");
                    break;
                case "factory":
                    extraZones.Clear();
                    // Static Factory spawn points from Tarkov.dev and Tarkov Map Pro.

                    Tagilla(31.813, 21.202, 0);
                    Tagilla(15.249, 41.209, 2);
                    Tagilla(15, 3.79, 0);
                    Tagilla(26.47, 6.13, 0);
                    Tagilla(2.78, -21.63, 0);
                    Tagilla(46.67, 20.08, 0);
                    Tagilla(-11.86, 46.22, 0);
                    break;
                case "the-labyrinth":
                    Labyrinth();
                    break;
                case "interchange":
                    extraZones.RemoveAll(z => z.Name == "Килла");
                    Zone(27, -50, 2, "Килла", "ТЦ «Ультра» · центральный зал.", "Нижний торговый этаж.");
                    Zone(0, 147, 2, "Килла", "ТЦ «Ультра» · OLI.", "Нижний торговый этаж.");
                    Zone(-22, -233, 2, "Килла", "ТЦ «Ультра» · IDEA.", "Нижний торговый этаж.");
                    Zone(-117, -49, 2, "Килла", "ТЦ «Ультра» · Гошан.", "Нижний торговый этаж.");
                    Zone(
                        35,
                        -59,
                        3,
                        "Килла",
                        "ТЦ «Ультра» · верхний торговый этаж.",
                        "Возможная зона у центральных эскалаторов."
                    );
                    break;
                case "shoreline":
                    Zone(
                        -239,
                        -88,
                        0,
                        "Санитар",
                        "Санаторий «Лазурный берег».",
                        "Проверьте оба крыла и переход между ними."
                    );
                    break;
                case "reserve":
                    Marked(-158, 73, 1, "Казармы", "РБ-БК");
                    Marked(190, -225, 0, "Западные казармы", "РБ-ВО");
                    Marked(-120, 28, 1, "Бункер", "РБ-ПКПМ");
                    break;
                case "lighthouse":
                    Marked(-51, -647, 0, "Подстанция", "от меченой комнаты на подстанции");
                    break;
                case "streets-of-tarkov":
                    Marked(-133, 273, 3, "Заброшенный завод", "от меченой комнаты завода");
                    Marked(186, 227, 0, "Странная комната", "от странной комнаты");
                    break;
                case "the-lab":
                    // Collapse shared loot pools at the same coordinate into a single readable card.
                    var pools = new Dictionary<PointF, int>();
                    foreach (var s in extra)
                        if (s.Feature == 8)
                            pools[s.Position] = pools.ContainsKey(s.Position) ? pools[s.Position] + 1 : 1;
                    extra.RemoveAll(s => s.Feature == 8 && pools[s.Position] > 1);
                    foreach (var pair in pools)
                        if (pair.Value > 1)
                            extra.Add(Reference(pair.Key, 2, 8, "Цветные карты"));
                    break;
                case "terminal":
                    TerminalGuide();
                    break;
            }
            extra.RemoveAll(s =>
                s.Group == 3
                && s.Feature == 0
                && marked.Exists(m => m.Floor == s.Floor && m.Position == s.Position)
            );
            // Keep doors, cards and quest markers above anonymous containers when zoomed out.
            extra.Sort((a, b) => Priority(b).CompareTo(Priority(a)));
        }

        static int Priority(Spot s)
        {
            return s.Group == 0 ? 100
                : s.Feature == 16 ? 96
                : s.Feature == 15 ? 95
                : s.Feature == 8 ? 90
                : s.Feature == 11 ? 89
                : s.Feature == 13 ? 88
                : s.Feature == 10 ? 87
                : s.Feature == 9 ? 86
                : s.Group == 3 ? 50
                : s.Group == 2 ? 40
                : 10;
        }

        void Stage(int x, int z, string name, string first, string second, bool exit = false)
        {
            var p = plan.ProjectAt(x, z);
            var s = new Spot(
                p.X,
                p.Y,
                exit ? 0 : 3,
                name,
                Side.Pmc,
                1,
                0,
                new Guide(exit ? Fare.Item : Fare.All, first, second),
                exit ? 0 : 13
            );
            story.Add(s);
            extra.Add(s);
        }

        void TerminalGuide()
        {
            extraZones.Clear();
            Zone(
                -73,
                191,
                0,
                "Боссы порта",
                "Решала, Глухарь, Килла, Санитар и Тагилла.",
                "Возможные противники в порту. Состав меняется."
            );
            extra.RemoveAll(s => s.Group == 3 && s.Feature == 0);
            // Quest zones projected from the Terminal chart. Item searches are area hints.
            foreach (
                var point in new[]
                {
                    new Point(123, -408),
                    new Point(-12, -62),
                    new Point(-133, 101),
                    new Point(-20, 346),
                    new Point(60, 71),
                    new Point(281, -255),
                    new Point(129, -406),
                    new Point(282, -297),
                    new Point(-250, 344),
                    new Point(50, 134),
                    new Point(-126, 250),
                    new Point(-296, 64),
                }
            )
            {
                var p = plan.ProjectAt(point.X, point.Y);
                extra.Add(
                    new Spot(
                        p.X,
                        p.Y,
                        2,
                        "Стимуляторы",
                        Side.Pmc,
                        1,
                        0,
                        new Guide(Fare.All, "Возможный спавн инъекторов.", "Состав и наличие меняются."),
                        14
                    )
                );
            }

            Stage(
                127,
                -419,
                "Старт · КПП",
                "Выйдите со двора и идите вдоль складов.",
                "Первый поворот ведёт к арсеналу."
            );
            Stage(
                189,
                -244,
                "Арсенал",
                "Ключ на теле или на столе. Откройте арсенал.",
                "Лут в дальнем левом шкафу, компромат на столе."
            );
            Stage(
                279,
                -253,
                "Морвокзал · карта BD",
                "Проверьте оружейный ящик в здании вокзала.",
                "Картой BD откройте дверь D3 на пути к ангарам."
            );
            Stage(
                183,
                -37,
                "Заряд · СЗ-1",
                "У палатки проверьте бочки, стол и ящик.",
                "Вернитесь с зарядом к воротам между ангарами."
            );
            Stage(
                120,
                6,
                "Ворота · электрощитки",
                "Установите заряд. Красные кресты — щитки.",
                "Для ремонта щитка с красным огнём нужен набор."
            );
            Stage(
                182,
                258,
                "Насосная · ключ",
                "Включите откачку после ремонта щитка.",
                "Заберите ключ из сейфа и выйдите к мосту."
            );
            Stage(
                -259,
                341,
                "Проход на пирс",
                "Откройте проход ключом из насосной.",
                "До эвакуации на «Зубре» остаётся 3 минуты."
            );
            Stage(
                -299,
                72,
                "Зубр · эвакуация",
                "На дальнем углу сверните вдоль пирса.",
                "Дойдите до судна у конца причала.",
                true
            );
            var d = Pier(918, 1172);
            extra.Add(
                new Spot(
                    d.X,
                    d.Y,
                    3,
                    "Дверь D3",
                    Side.Pmc,
                    1,
                    0,
                    new Guide(
                        Fare.Item,
                        "Откройте картой BD с морвокзала.",
                        "За дверью идите вдоль ангаров."
                    ),
                    13
                )
            );
        }

        // Satellite grid at two pixels per metre. Intermediate turns do not count as tasks.
        PointF Pier(int x, int y)
        {
            return plan.ProjectAt((x - 780) * .5, (860 - y) * .5);
        }

        readonly int[][] bends =
        {
            new[] { 1068, 1668, 1128, 1631, 1130, 1380, 1143, 1360 },
            new[] { 1150, 1363, 1236, 1366, 1236, 1260, 1283, 1260, 1283, 1350 },
            new[]
            {
                1283,
                1350,
                1283,
                1260,
                1236,
                1260,
                1177,
                1261,
                1160,
                1241,
                1157,
                1202,
                1138,
                1194,
                935,
                1194,
                935,
                1171,
                918,
                1171,
                901,
                1171,
                901,
                1123,
                918,
                1065,
                921,
                850,
                1139,
                850,
                1143,
                902,
            },
            new[] { 1143, 850, 1104, 850 },
            new[]
            {
                1019,
                844,
                1016,
                759,
                1034,
                748,
                1146,
                748,
                1147,
                607,
                1120,
                607,
                1141,
                588,
                1141,
                553,
                1118,
                535,
                1100,
                534,
                1131,
                524,
                1142,
                498,
                1137,
                475,
                1115,
                458,
                1100,
                457,
                1131,
                446,
                1141,
                422,
                1135,
                396,
                1116,
                380,
                1096,
                380,
                1095,
                358,
            },
            new[]
            {
                1128,
                357,
                1146,
                355,
                1146,
                340,
                1045,
                339,
                1046,
                573,
                873,
                574,
                873,
                521,
                845,
                521,
                845,
                567,
                784,
                566,
                741,
                550,
                728,
                532,
                637,
                190,
                576,
                165,
                280,
                239,
            },
            new[] { 185, 201, 146, 209, 139, 171, 67, 191, 205, 733 },
        };

        void DrawPier(Graphics g)
        {
            var green = C(0x55fa91);
            using (var line = new Pen(green, zoom >= 3 ? 3 : 2))
            using (var shadow = new Pen(C(0x09221c), zoom >= 3 ? 6 : 4))
            {
                line.LineJoin = shadow.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                for (int i = 0; i < bends.Length; i++)
                {
                    var v = bends[i];
                    var pts = new PointF[v.Length / 2 + 2];
                    pts[0] = Pixel(route[i].Position);
                    for (int j = 0; j < v.Length; j += 2)
                        pts[j / 2 + 1] = Pixel(Pier(v[j], v[j + 1]));
                    pts[pts.Length - 1] = Pixel(route[i + 1].Position);
                    line.Color = i == step ? amber : green;
                    g.DrawLines(shadow, pts);
                    g.DrawLines(line, pts);
                    for (int j = 1; j < pts.Length; j++)
                    {
                        var a = pts[j - 1];
                        var b = pts[j];
                        float x = b.X - a.X,
                            y = b.Y - a.Y,
                            l = (float)Math.Sqrt(x * x + y * y);
                        if (l < 32)
                            continue;
                        var state = g.Save();
                        g.TranslateTransform(a.X + x / 2, a.Y + y / 2);
                        g.RotateTransform((float)(Math.Atan2(y, x) * 180 / Math.PI));
                        g.DrawLines(line, new[] { new Point(-4, -4), new Point(2, 0), new Point(-4, 4) });
                        g.Restore(state);
                    }
                }
            }
            if (zoom >= 2)
            {
                int[] boxes =
                {
                    1145,
                    351,
                    1134,
                    573,
                    1108,
                    819,
                    1117,
                    954,
                    921,
                    930,
                    903,
                    1129,
                    850,
                    1246,
                    974,
                    1380,
                    835,
                    1422,
                    892,
                    1624,
                };
                for (int k = 0; k < boxes.Length; k += 2)
                {
                    var pos = Pier(boxes[k], boxes[k + 1]);
                    int number = k / 2 + 1;
                    var a = Point.Round(Pixel(pos));
                    var r = new Rectangle(a.X - 8, a.Y - 8, 16, 16);
                    Fill(g, r, 5, C(0x371614));
                    Txt(g, "×", r, 15, mineInk, true, 1);
                    buttons.Add(
                        new ButtonArea
                        {
                            Bounds = r,
                            Hint = "Щиток · красный огонь — нужен набор инструментов",
                            Click = delegate
                            {
                                selected = new Spot(
                                    pos.X,
                                    pos.Y,
                                    3,
                                    "№" + number,
                                    Side.Both,
                                    1,
                                    0,
                                    new Guide(
                                        Fare.All,
                                        "Красный индикатор указывает на неисправный щиток.",
                                        "Для ремонта потребуется набор инструментов."
                                    ),
                                    17
                                );
                            },
                        }
                    );
                }
            }
            for (int i = 0; i < route.Count; i++)
            {
                var pt = Point.Round(Pixel(route[i].Position));
                if (!viewport.Contains(pt))
                    continue;
                var r = new Rectangle(pt.X - 10, pt.Y - 10, 21, 21);
                Fill(g, r, 10, panel);
                Fill(g, Rectangle.Inflate(r, -2, -2), 9, i == step ? amber : green);
                Txt(
                    g,
                    i == 0 ? "С"
                        : i == 7 ? "Ф"
                        : i.ToString(),
                    r,
                    12,
                    panel,
                    true,
                    1
                );
                StoryPoint(r, i);
            }
        }

        float savedZoom,
            savedX,
            savedY;
        int savedStep;
        bool savedSide;

        void RestoreRoute()
        {
            if (!StoryActive)
                return;
            route = savedRoute;
            savedRoute = null;
            zoom = savedZoom;
            offsetX = savedX;
            offsetY = savedY;
            step = savedStep;
            scav = savedSide;
        }

        void ToggleStory()
        {
            mode = Mode.Explore;
            selected = null;
            exitsOnly = false;
            if (StoryActive)
            {
                RestoreRoute();
                UpdateSpots();
                return;
            }
            savedZoom = zoom;
            savedX = offsetX;
            savedY = offsetY;
            savedStep = step;
            savedSide = scav;
            savedRoute = route;
            route = new List<Waypoint>();
            foreach (var s in story)
                route.Add(new Waypoint(s.Position, 0));
            scav = false;
            shown[3] = shown[0] = true;
            Follow(0);
        }

        void FeatureControls(Graphics g)
        {
            if (mapId == 10)
                Button(
                    g,
                    new Rectangle(505, 376, 110, 45),
                    "Лабрис",
                    "Записи исследований",
                    delegate
                    {
                        labNotes = !labNotes;
                        exitsOnly = false;
                        UpdateSpots();
                    },
                    labNotes ? spawnInk : muted,
                    labNotes,
                    "Segoe UI",
                    13
                );
            if (marked.Count > 0)
                Button(
                    g,
                    new Rectangle(505, HasStops ? 400 : 376, 110, HasStops ? 22 : 45),
                    "☆  Меченые",
                    "Меченые комнаты",
                    delegate
                    {
                        showMarked = !showMarked;
                        exitsOnly = false;
                        if (showMarked && !marked.Exists(s => s.Floor == layer))
                            SetLayer(marked[0].Floor);
                        UpdateSpots();
                    },
                    showMarked ? C(0xff89bf) : muted,
                    showMarked,
                    "Segoe UI",
                    12
                );
            if (mapId == 9)
                Button(
                    g,
                    new Rectangle(505, 376, 110, 45),
                    "Карты доступа",
                    "Возможные места появления карт",
                    delegate
                    {
                        cards = !cards;
                        exitsOnly = false;
                        UpdateSpots();
                    },
                    cards ? amber : muted,
                    cards,
                    "Segoe UI",
                    12
                );
            if (mapId != 11)
                return;
            Button(
                g,
                new Rectangle(505, 376, 110, 22),
                "Black Division",
                "Возможные позиции отрядов",
                delegate
                {
                    division = !division;
                    exitsOnly = false;
                    UpdateSpots();
                },
                division ? bossInk : muted,
                division,
                "Segoe UI",
                12
            );
            Button(
                g,
                new Rectangle(505, 400, 110, 22),
                StoryActive ? "Скрыть путь" : "Путь к Зубру",
                "Путь по схеме · нажмите номер этапа",
                ToggleStory,
                amber,
                StoryActive,
                "Segoe UI",
                12
            );
        }

        void StoryPoint(Rectangle dot, int i)
        {
            if (!StoryActive || mode != Mode.Explore || exitsOnly)
                return;
            buttons.Add(
                new ButtonArea
                {
                    Bounds = dot,
                    Hint = story[i].Name,
                    Click = delegate
                    {
                        Follow(i);
                        selected = story[i];
                    },
                }
            );
        }

        string[] StopNames
        {
            get
            {
                if (woods)
                    return new[]
                    {
                        "Бункер Диких",
                        "Развилка",
                        "Старая лесопилка",
                        "Депо",
                        "Затопленная деревня",
                    };
                if (mapId == 4)
                    return new[]
                    {
                        "Северный КПП",
                        "Очистные",
                        "Промзона",
                        "Деревня",
                        "Трасса",
                        "Шале",
                        "Южная трасса",
                        "Южная дорога",
                    };
                return new[]
                {
                    "Кинотеатр «Родина»",
                    "Трамвай",
                    "Отель «Пайнвуд»",
                    "Бывший БП Диких",
                    "Упавший кран",
                    "Центр города",
                };
            }
        }

        void DrawStopNames(Graphics g)
        {
            var names = StopNames;
            var color = C(0x90ffd1);
            using (var line = new Pen(color, 1.3f))
            using (var dot = new SolidBrush(color))
                for (int i = 0; i < stops.Count; i++)
                {
                    var p = Point.Round(Pixel(stops[i]));
                    if (!viewport.Contains(p))
                        continue;
                    g.FillEllipse(Brushes.Black, p.X - 5, p.Y - 5, 10, 10);
                    g.FillEllipse(dot, p.X - 3, p.Y - 3, 6, 6);
                    string name = i < names.Length ? names[i] : "БТР";
                    int w = Math.Max(54, name.Length * 7 + 14);
                    bool placed = false;
                    foreach (int dy in new[] { 0, -22, 22, -44, 44, -66, 66 })
                    {
                        foreach (int dx in new[] { 14, 48, 88, 126 })
                        {
                            foreach (int side in new[] { p.X < 250 ? -1 : 1, p.X < 250 ? 1 : -1 })
                            {
                                var r = new Rectangle(p.X + (side < 0 ? -w - dx : dx), p.Y - 10 + dy, w, 20);
                                if (!CanPlace(r))
                                    continue;
                                g.DrawLine(line, p, new Point(side < 0 ? r.Right : r.Left, r.Y + 10));
                                Fill(g, r, 5, C(0x102e28));
                                Txt(g, name, r, 11, color, true, 1);
                                occupied.Add(r);
                                placed = true;
                                break;
                            }
                            if (placed)
                                break;
                        }
                        if (placed)
                            break;
                    }
                }
        }

        static Color ChartColor(string c)
        {
            return C(
                c.Contains("water") ? 0x254967
                : c.Contains("stair") ? 0xffc356
                : c.Contains("asphalt") ? 0x616668
                : c.Contains("grassy") ? 0x43583d
                : c.Contains("tree") || c.Contains("forest") ? 0x273b2c
                : c.Contains("sand") ? 0x8e8467
                : c.Contains("rail") ? 0x878888
                : c.Contains("gbuilding") ? 0x8e8879
                : c.Contains("struct") || c.Contains("wall") ? 0xb7ae94
                : c.Contains("bridge") ? 0x978367
                : c.Contains("fence") ? 0xa9a592
                : c.Contains("cont") ? 0x996c49
                : c.Contains("veh") ? 0x494541
                : c.Contains("rock") || c.Contains("stone") ? 0x756f60
                : c.Contains("gravel") ? 0x626055
                : c.Contains("ground") ? 0x35473c
                : c.Contains("earth") || c.Contains("dirt") ? 0x665f4e
                : 0x544e42
            );
        }

#if WINTOOL_TEST
        void CheckFeatures()
        {
            if (DefaultMines)
            {
                ScaleAt(center, 4);
                Refresh();
                Snap(this, "detail-" + mapId);
                ScaleAt(center, 1);
                Refresh();
            }
            if (DefaultMines)
                Check(mines && fields.Count > 0, "Minefields enabled " + MapTitle);
            if (mapId == 3)
                Check(!extraZones.Exists(z => z.Name == "Коллонтай"), "No speculative boss pin");
            if (mapId == 2 || mapId == 3)
            {
                showBosses = true;
                UpdateSpots();
                Refresh();
                Snap(this, "boss-" + mapId);
                if (mapId == 2)
                    Check(
                        visibleSpots.FindAll(s => s.Name == "Тагилла").Count == 6
                            && extraZones.FindAll(s => s.Floor == 2).Count == 1,
                        "Tagilla points"
                    );
                showBosses = false;
                UpdateSpots();
            }
            if (mapId == 10)
            {
                Check(
                    extra.FindAll(s => s.Feature == 15).Count == 27
                        && extra.FindAll(s => s.Feature == 16).Count == 9
                        && extra.Exists(s => s.Name == "Ключ Ариадны"),
                    "Labyrinth keys and notes"
                );
                Snap(this, "labrys");
            }
            if (mapId == 4)
                Check(
                    extra.FindAll(s => s.Role == Side.Pmc && s.Group == 6).Count == 78
                        && extra.FindAll(s => s.Role == Side.Scav && s.Group == 6).Count == 106
                        && extra.FindAll(s => s.Group == 0).Count == 18,
                    "Lighthouse factions and extracts"
                );
            if (mapId == 6)
            {
                ClickTest(this, 555, 323);
                Pump(50);
                Check(layer == 2 && visibleSpots.Exists(s => s.Name == "Килла"), "Boss filter enters ULTRA");
                Snap(this, "ultra");
                ClickTest(this, 555, 323);
                SetLayer(0);
            }
            if (mapId == 6)
                Check(
                    !extraZones.Exists(s => s.Name == "Килла" && s.Floor == 0)
                        && extraZones.Exists(s => s.Name == "Килла" && s.Floor == 2),
                    "Killa inside ULTRA"
                );
            if (mapId == 8)
                Check(extraZones.FindAll(s => s.Name == "Санитар").Count >= 3, "Sanitar resort");
            if (mapId == 9)
                Check(
                    extra.Exists(s => s.Feature == 8)
                        && extra.Exists(s => s.Feature == 9)
                        && extra.Exists(s => s.Feature == 10),
                    "Labs keycards, loot and doors"
                );
            if (mapId == 11)
            {
                Check(
                    extraZones.Count == 1
                        && extra.Exists(s => s.Feature == 11)
                        && extra.Exists(s => s.Group == 0),
                    "Terminal bosses, squads and extraction"
                );
                var old = route;
                ToggleStory();
                Follow(4);
                Refresh();
                Snap(this, "pier-detail");
                var cross = buttons.Find(b =>
                    b.Hint != null && b.Hint.StartsWith("Щиток") && viewport.Contains(b.Bounds)
                );
                ClickTest(this, cross.Bounds.X + 8, cross.Bounds.Y + 8);
                Pump(50);
                Check(selected != null && selected.Feature == 17, "Terminal switch click");
                Snap(this, "switch-hint");
                selected = null;
                ScaleAt(center, 1);
                Refresh();
                Snap(this, "terminal-route");
                ClickTest(
                    this,
                    Point.Round(Pixel(story[4].Position)).X,
                    Point.Round(Pixel(story[4].Position)).Y
                );
                Pump(40);
                Check(selected == story[4], "Open Terminal item hint");
                Snap(this, "terminal-item");
                Check(route.Count == story.Count && step == 4, "Terminal guide");
                ToggleStory();
                Check(old == route, "Custom route restored");
                showBosses = division = true;
                Refresh();
                UpdateSpots();
                var bossAt = Point.Round(Pixel(extraZones[0].Position));
                ClickTest(this, bossAt.X, bossAt.Y);
                Pump(50);
                Check(selected == extraZones[0], "Terminal boss list by click");
                Refresh();
                Snap(this, "terminal-bosses");
                selected = null;
                division = showBosses = false;
                UpdateSpots();
            }
            if (mapId == 13)
                Check(
                    Available.Length == 6 && plan.Vector && extra.Exists(s => s.Floor == 6),
                    "Depot six levels"
                );
        }
#endif
    }
}
