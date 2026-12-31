using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

partial class Island
{
    static GraphicsPath MapOutline(Size bounds, int inset)
    {
        int a = inset,
            b = bounds.Width - inset,
            c = bounds.Height - inset;
        var path = new GraphicsPath();
        path.AddPolygon(
            new[]
            {
                new Point(a + 13, a),
                new Point(b - 13, a),
                new Point(b, a + 13),
                new Point(b, c - 13),
                new Point(b - 13, c),
                new Point(a + 13, c),
                new Point(a, c - 13),
                new Point(a, a + 13),
            }
        );
        return path;
    }

    RaidMap raidMap;

    void OpenRaidMap()
    {
        if (raidMap == null || raidMap.IsDisposed)
            raidMap = new RaidMap();
        raidMap.Reveal();
    }

    sealed partial class RaidMap : Form
    {
        const int MapWidth = 476,
            MapHeight = 318;
        static readonly Rectangle viewport = new Rectangle(12, 106, MapWidth, MapHeight);
        static readonly Color amber = C(0xf0bf68),
            paper = C(0xf4f1e4),
            muted = C(0xb6b8ab),
            panel = C(0x171b1a);
        static readonly Color[] colors = { C(0x81edb4), C(0xffc566), C(0xff8a82), C(0xbda6ff), C(0x91dcff) };
        static readonly string[] categories = { "Выходы", "Лут", "Медицина", "Ключи" };

        sealed class Spot
        {
            public readonly PointF Position;
            public readonly int Group;
            public readonly string Name;

            public readonly Side Role;
            public readonly float Detail;
            public readonly int Floor;
            public readonly Guide Info;
            public readonly int Feature;

            public Spot(
                float x,
                float y,
                int group,
                string name,
                Side side = Side.Both,
                float detail = 1,
                int floor = 0,
                Guide info = null,
                int feature = 0
            )
            {
                Position = new PointF(x, y);
                Group = group;
                Role = side;
                Detail = detail;
                Floor = floor;
                Info = info;
                Feature = feature;
                Name = name;
            }
        }

        // Rounded public reference positions, with Big Red on the left and dorms at the top.
        // Coordinates are fixed offline, never obtained from a running game.
        enum Side
        {
            Both,
            Pmc,
            Scav,
        }

        bool scav;

        static Spot Poi(
            int x,
            int z,
            int group,
            string name,
            Side side = Side.Both,
            float detail = 1,
            int floor = 0
        )
        {
            var p = Project(x, z);
            return new Spot(p.X, p.Y, group, name, side, detail, floor);
        }

        static readonly Spot[] locations =
        {
            Exit(
                -336,
                -86,
                "Перекрёсток",
                "Западный край карты, у развилки за гаражами.",
                "В сезоне 2 у блокпоста ООН нужен нейтралитет.",
                Side.Pmc
            ),
            Exit(
                -336,
                -86,
                "Перекрёсток",
                "Развилка на западном краю, за гаражами.",
                "Подойдите к заграждению на дороге.",
                Side.Scav
            ),
            Exit(
                -316,
                -233,
                "Трейлерный парк",
                "У края стоянки за красным складом.",
                "В сезоне 2 для ЧВК может требоваться GPS.",
                Side.Pmc
            ),
            Exit(
                -316,
                -232,
                "Трейлерный парк",
                "У края стоянки за красным складом.",
                "Идите вдоль ограждения к концу стоянки.",
                Side.Scav
            ),
            Exit(
                -10,
                -138,
                "Блокпост ВС РФ",
                "У реки, возле бронетехники на блокпосту.",
                "Проверьте доступность выхода в списке рейда."
            ),
            Exit(
                489,
                221,
                "ЖД к Резерву",
                "Следуйте по путям за новой АЗС к краю карты.",
                "В сезоне 2 — только соло, через 10 минут от старта.",
                Side.Pmc
            ),
            Exit(
                489,
                221,
                "ЖД к Резерву",
                "Следуйте по путям за новой АЗС к краю карты.",
                "Остановитесь у границы на железной дороге.",
                Side.Scav
            ),
            Exit(
                622,
                -126,
                "ЗБ-1011",
                "Спуститесь в бункер на дальнем краю промзоны.",
                "В сезоне 2 для ЧВК может открыться с задержкой.",
                Side.Pmc,
                floor: 1
            ),
            Exit(
                626,
                -128,
                "ЗБ-1011",
                "На дальнем краю промзоны, за складами.",
                "Спуститесь к двери бункера.",
                Side.Scav,
                floor: 1
            ),
            Exit(
                310,
                -174,
                "Старая заправка",
                "Нужен зелёный дым у здания старой АЗС.",
                "Зайдите внутрь и спуститесь по лестнице в подвал.",
                Side.Pmc,
                floor: 1
            ),
            Exit(
                311,
                -175,
                "Старая заправка",
                "За старой АЗС, со стороны ограды.",
                "Выход Дикого снаружи, у ворот.",
                Side.Scav
            ),
            Exit(
                107,
                -44,
                "Подвал котельной",
                "Встаньте в зоне выхода вместе с другим игроком.",
                "Нужны ЧВК и Дикий под управлением игрока.",
                Side.Both,
                Fare.Coop,
                1
            ),
            Exit(
                181,
                213,
                "Авто у общаги",
                "Базовая цена — 20 000 ₽ с игрока. Проверьте тариф.",
                "Сезон 2 — авто ООН за 150 € при нейтралитете ООН.",
                Side.Pmc,
                Fare.Paid
            ),
            Exit(
                201,
                -153,
                "ЗБ-1013",
                "Нужен ключ ЗБ-1013 и питание со склада 4.",
                "Включите рубильник и откройте бункер под Крепостью.",
                Side.Pmc,
                Fare.Item,
                1,
                Glyph.Key
            ),
            Exit(
                462,
                -112,
                "ЗБ-1012",
                "Нужна записка с кодовым словом «Ворон».",
                "Передайте её в бункере за складами в промзоне.",
                Side.Pmc,
                Fare.Item,
                1
            ),
            Exit(
                -42,
                123,
                "Лодка контрабандистов",
                "Нужна записка с кодовым словом «Ворон».",
                "Передайте её у лодки на берегу реки, выше моста.",
                Side.Pmc,
                Fare.Item
            ),
            Exit(
                141,
                -323,
                "Проход через ЖД",
                "Нужна зелёная сигнальная ракета.",
                "В зоне сигнала выстрелите вверх и идите по путям.",
                Side.Pmc,
                Fare.Item,
                icon: Glyph.Flare
            ),
            Exit(
                665,
                -55,
                "Административные ворота",
                "Идите вдоль внешней стены за складами.",
                "Остановитесь у ворот на восточной границе.",
                Side.Scav
            ),
            Exit(
                182,
                214,
                "Ворота на старой дороге",
                "У дороги за трёхэтажным общежитием.",
                "Стойте у ворот. Оплата машины не нужна.",
                Side.Scav
            ),
            Exit(
                15,
                126,
                "Блокпост снайперов",
                "У конца дороги вдоль реки со стороны общежитий.",
                "Подойдите к заграждению у края карты.",
                Side.Scav
            ),
            Exit(
                206,
                3,
                "Заводские времянки",
                "У строительных бытовок возле основной дороги.",
                "Зайдите в зону между времянками.",
                Side.Scav
            ),
            Exit(
                342,
                -26,
                "Склад 4",
                "В промзоне между новой и старой заправками.",
                "Подойдите к складу 4 со стороны путей.",
                Side.Scav
            ),
            Exit(
                -149,
                47,
                "ЖД к порту",
                "На берегу красного склада, со стороны моста.",
                "Следуйте по рельсам до края локации.",
                Side.Scav
            ),
            Exit(
                62,
                -174,
                "Ворота у медблока",
                "У внешней стены возле лаборатории.",
                "Остановитесь у ворот за медблоком.",
                Side.Scav
            ),
            Exit(
                -153,
                -218,
                "ЖД до Таркова",
                "На стороне красного склада, ближе к трейлерам.",
                "Идите по путям до внешней ограды.",
                Side.Scav
            ),
            Exit(
                645,
                127,
                "КПП к Резерву",
                "На восточном краю у военного КПП.",
                "Пройдите по дороге до заграждения.",
                Side.Scav
            ),
            Exit(
                539,
                200,
                "Проход между скалами",
                "В лесу между железной дорогой и военным КПП.",
                "Ищите проход в скалах у края карты.",
                Side.Scav
            ),
            Poi(-206, -110, 3, "Дверь офиса директора Tarcone", floor: 2),
            Poi(181, 184, 3, "Трёхэтажка · меченая комната 314", floor: 3),
            Poi(194, 175, 3, "Трёхэтажка · комната 220", Side.Both, 4f, 2),
            Poi(176, 150, 3, "Трёхэтажка · комната 203", Side.Both, 4f, 2),
            Poi(178, 184, 3, "Трёхэтажка · комната 214", Side.Both, 4f, 2),
            Poi(190, 175, 3, "Трёхэтажка · комната 218", Side.Both, 4f, 2),
            Poi(173, 150, 3, "Трёхэтажка · комната 204", Side.Both, 4f, 2),
            Poi(231, 139, 3, "Двухэтажка · комната 206", Side.Both, 4f, 2),
            Poi(179, 175, 3, "Трёхэтажка · комната 315", Side.Both, 4f, 3),
            Poi(177, 178, 3, "Трёхэтажка · комната 308", Side.Both, 4f, 3),
            Poi(176, 150, 3, "Трёхэтажка · комната 303", Side.Both, 4f, 3),
            Poi(175, 157, 3, "Трёхэтажка · комната 306", Side.Both, 4f, 3),
            Poi(578, 4, 3, "Дверь военного КПП"),
            Poi(417, 36, 2, "Новая АЗС · медицинская сумка"),
            Poi(84, -145, 2, "Лаборатория · аптечка", floor: 2),
            Poi(-205, -34, 2, "Аптечка у таможенного терминала"),
            Poi(97, 45, 1, "Сейф у дороги"),
            Poi(278, 73, 1, "Тайник у автостанции"),
            Poi(555, 193, 1, "Лесной тайник"),
            Poi(184, -227, 1, "Тайник у железной дороги"),
            Poi(569, -51, 3, "Дверь тайника USEC", Side.Both, 1.35f),
            Poi(234, 160, 3, "Двухэтажка · комната 114", Side.Both, 1.35f),
            Poi(503, 94, 2, "Аптечка у скал", Side.Both, 1.35f),
            Poi(331, -63, 2, "Склад 4 · аптечка", Side.Both, 1.35f, floor: 1),
            Poi(-260, -167, 2, "Гаражи · медицинская сумка", Side.Both, 1.35f),
            Poi(187, -103, 2, "Крепость · аптечка", Side.Both, 1.35f),
            Poi(295, -191, 2, "Старая АЗС · медицинская сумка", Side.Both, 1.35f),
            Poi(567, -89, 2, "Медицинские сумки у склада", Side.Both, 1.35f, floor: 2),
            Poi(114, -61, 2, "Ящик с медикаментами", Side.Both, 1.35f),
            Poi(235, 159, 2, "Двухэтажка · аптечка", Side.Both, 1.35f),
            Poi(210, -140, 2, "Крепость · аптечка", Side.Both, 1.35f, floor: 2),
            Poi(226, 138, 3, "Двухэтажка · пост охраны", Side.Both, 1.35f),
            Poi(415, 36, 3, "Новая АЗС · склад и кабинет", Side.Both, 1.35f),
            Poi(96, -58, 3, "Кабинет директора компании", Side.Both, 1.35f),
            Poi(-195, -207, 3, "Бытовка в трейлерном парке", Side.Both, 1.35f),
            Poi(370, -50, 3, "Бытовка · неизвестный ключ", Side.Both, 1.35f),
            Poi(203, 12, 3, "Времянка на стройке", Side.Both, 1.35f),
            Poi(199, -146, 3, "Дверь ЗБ-1013", Side.Both, 1.35f, floor: 1),
            Poi(87, -107, 3, "Бытовка Решалы", Side.Both, 1.35f),
            Poi(356, -15, 3, "Пост охраны", Side.Both, 1.35f),
            Poi(102, -6, 3, "Грузовик · ключ спецтехники", Side.Both, 1.35f),
            Poi(171, 149, 1, "Трёхэтажка · сейф", Side.Both, 1.35f, floor: 2),
            Poi(227, 137, 1, "Двухэтажка · сейф", Side.Both, 1.35f),
            Poi(-201, -102, 1, "Красный склад · сейф", Side.Both, 1.35f, floor: 2),
            Poi(417, 41, 1, "Новая АЗС · сейф", Side.Both, 1.35f),
            Poi(220, -8, 1, "Ящик технического снабжения", Side.Both, 1.35f),
            Poi(233, -62, 1, "Ящик технического снабжения", Side.Both, 1.35f),
            Poi(561, 115, 1, "Тайник у вышки", Side.Both, 1.35f),
            Poi(-40, -77, 1, "Тайник у реки", Side.Both, 1.35f),
            Poi(428, -11, 1, "Тайник у промзоны", Side.Both, 1.35f),
            Poi(607, -37, 1, "Тайник у административных ворот", Side.Both, 1.35f),
            Poi(657, -150, 1, "Тайник у стены", Side.Both, 1.35f),
            Poi(204, 71, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(212, 39, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(152, 48, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(162, 15, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(258, 33, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(218, 18, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(315, 27, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(336, 76, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(342, 79, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(368, 32, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(418, 56, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(410, 81, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(392, 205, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(407, 211, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(430, 208, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(453, 220, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(404, 64, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(376, 23, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(403, -8, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(437, 29, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(429, -85, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(425, -92, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(439, -101, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(465, -103, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(516, 127, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(505, 132, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(459, 101, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(523, 117, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(661, 126, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(643, 118, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(617, 74, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(589, 139, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(616, -120, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(584, -130, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(580, -78, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(648, -65, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(-46, -103, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(-41, -75, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(-79, -47, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(-49, -26, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(96, -86, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(74, -102, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(89, -71, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(86, -84, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(227, -242, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(212, -270, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(177, -232, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(170, -208, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(286, -206, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(294, -191, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(290, -175, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(252, -193, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(227, -54, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(232, -46, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(242, -38, 1, "Тайник-бочка", Side.Both, 2.4f),
            Poi(211, 12, 1, "Тайник-бочка", Side.Both, 2.4f),
        };

        // At overview scale keep exits readable. Zooming or isolating a filter reveals nearby points.
        readonly List<Spot> visibleSpots = new List<Spot>();

        bool exitsOnly;
        readonly List<Rectangle> occupied = new List<Rectangle>();
        int placedExits;

        void ToggleExitView()
        {
            exitsOnly = !exitsOnly;
            fare = Fare.All;
            selected = null;
            if (exitsOnly && layer != 0)
                SetLayer(0);
            UpdateSpots();
        }

        // Keep text away from control buttons and markers, including when zoomed.
        void StartLabels()
        {
            occupied.Clear();
            placedExits = 0;
            if (!exitsOnly)
            {
                if (!woods && zoom >= 1.4f)
                    occupied.Add(new Rectangle(83, 389, 216, 29));
            }
            occupied.Add(new Rectangle(305, 399, 176, 20));
            occupied.Add(new Rectangle(444, 111, 40, 52));
            occupied.Add(new Rectangle(443, 286, 40, 120));
            occupied.Add(new Rectangle(15, 392, 62, 28));
            foreach (var s in visibleSpots)
                ReserveSpot(s);
            foreach (var s in manual)
                ReserveSpot(s);
        }

        void ReserveSpot(Spot s)
        {
            var p = Pixel(s.Position);
            occupied.Add(new Rectangle((int)p.X - 8, (int)p.Y - 8, 17, 17));
        }

        bool CanPlace(Rectangle r)
        {
            if (!viewport.Contains(r))
                return false;
            foreach (var area in occupied)
                if (area.IntersectsWith(r))
                    return false;
            return true;
        }

        void ExitNames(Graphics g)
        {
            foreach (var s in visibleSpots)
            {
                var anchor = Point.Round(Pixel(s.Position));
                if (!viewport.Contains(anchor))
                    continue;
                string name = s.Name.Split('·')[0].Trim();
                if (name == "Лодка контрабандистов")
                    name = "Лодка";
                if (name == "Подвал котельной")
                    name = "Котельная";
                if (name == "Административные ворота")
                    name = "Адм. ворота";
                if (name == "Ворота на старой дороге")
                    name = "Ст. дорога";
                if (name == "Авто у общаги")
                    name = "Авто · 20 000 ₽";
                if (name == "Проход через ЖД")
                    name = "ЖД · сигнал";
                if (name == "Заводские времянки")
                    name = "Времянки";
                if (name == "Проход между скалами")
                    name = "Скалы";
                if (name == "Ворота у медблока")
                    name = "Медблок";
                if (name == "ЖД до Таркова")
                    name = "ЖД Тарков";
                int w = name.Length * 7 + 11;
                foreach (
                    var shift in new[]
                    {
                        new Point(name == "Медблок" ? 14 : -w / 2, name == "Медблок" ? -10 : -34),
                        new Point(-w / 2, 14),
                        new Point(14, -10),
                        new Point(-w - 14, -10),
                        new Point(-9, 14),
                        new Point(9 - w, 14),
                        new Point(-9, -34),
                        new Point(9 - w, -34),
                        new Point(14, -4),
                        new Point(-14 - w, -4),
                        new Point(14, 4),
                        new Point(-14 - w, 4),
                        new Point(14, -24),
                        new Point(-14 - w, -24),
                    }
                )
                {
                    var r = new Rectangle(anchor.X + shift.X, anchor.Y + shift.Y, w, 20);
                    if (!CanPlace(r))
                        continue;
                    occupied.Add(r);
                    placedExits++;
                    Fill(g, r, 5, Color.FromArgb(238, 14, 32, 28));
                    Txt(g, name, r, 11, Ink(s), true, 1, "Consolas");
                    LabelHit(r, s);
                    break;
                }
            }
        }

        IEnumerable<Spot> CurrentLocations()
        {
            if (plan != null)
            {
                foreach (var s in extra)
                    if (s.Group != SpawnGroup)
                        yield return s;
                yield break;
            }
            if (!woods)
            {
                foreach (var s in locations)
                    if (!s.Name.Contains("меченая комната 314"))
                        yield return s;
                yield break;
            }
            foreach (var s in forestExits)
                yield return s;
            foreach (var s in forestPoints)
                if (s.Group != SpawnGroup)
                    yield return s;
        }

        void UpdateSpots()
        {
            visibleSpots.Clear();
            int floor = layer == 13 ? 0 : layer;
            if (showBosses && !exitsOnly)
                foreach (
                    var z in (
                        plan != null ? extraZones.ToArray()
                        : woods ? forestZones
                        : zones
                    )
                )
                    if (z.Floor == floor)
                        visibleSpots.Add(z);
            if (!exitsOnly && showMarked)
                foreach (var s in marked)
                    if (s.Floor == floor)
                        visibleSpots.Add(s);
            int filters = 0;
            foreach (bool value in shown)
                if (value)
                    filters++;
            if (showStarts && !exitsOnly)
                foreach (
                    var start in (
                        plan != null ? extra.ToArray()
                        : woods ? forestPoints
                        : customsPoints
                    )
                )
                {
                    if (
                        start.Floor != floor
                        || start.Group != SpawnGroup
                        || start.Role == (scav ? Side.Pmc : Side.Scav)
                    )
                        continue;
                    bool near = false;
                    foreach (var s in visibleSpots)
                    {
                        float dx = (s.Position.X - start.Position.X) * zoom,
                            dy = (s.Position.Y - start.Position.Y) * zoom;
                        if (dx * dx + dy * dy < 144)
                        {
                            near = true;
                            break;
                        }
                    }
                    if (!near)
                        visibleSpots.Add(start);
                }
            foreach (var spot in CurrentLocations())
            {
                if (
                    (
                        exitsOnly ? spot.Group != 0 || (fare != Fare.All && spot.Info.Kind != fare)
                        : spot.Feature == 11 ? !division
                        : spot.Feature == 16 ? !labNotes
                        : spot.Feature == 8 ? !cards
                        : !shown[spot.Group]
                    )
                    || spot.Role == (scav ? Side.Pmc : Side.Scav)
                )
                    continue;
                if (
                    layer == 0
                    && !exitsOnly
                    && (spot.Group != 0 || MapKey == "end-of-the-line")
                    && spot.Floor != 0
                    && Available.Length > 1
                    && LevelAt(0).Order != 0
                )
                    continue;
                if (layer != 0 && spot.Floor != (layer == 13 ? 0 : layer))
                    continue;
                if (
                    (woods || plan != null)
                    && spot.Feature == 0
                    && spot.Group == 1
                    && filters > 1
                    && zoom < 1.6f
                )
                    continue;
                if (layer == 0 && filters > 1 && spot.Detail > zoom)
                    continue;
                bool crowded = false;
                foreach (var other in visibleSpots)
                {
                    float dx = (spot.Position.X - other.Position.X) * zoom,
                        dy = (spot.Position.Y - other.Position.Y) * zoom;
                    int gap =
                        spot.Feature != 0 ? (zoom >= 4 ? 7 : 13)
                        : (woods || plan != null) && landmarks && filters > 1 && spot.Group == 1 && zoom < 4f
                            ? 36
                        : layer >= 2 && zoom >= 4 ? 8
                        : 15;
                    if (dx * dx + dy * dy < gap * gap && spot.Group != 0)
                    {
                        crowded = true;
                        break;
                    }
                }
                if (!crowded)
                    visibleSpots.Add(spot);
            }
            if (
                selected != null
                && selected.Group != 4
                && !visibleSpots.Contains(selected)
                && !(
                    StoryActive
                    && (story.Contains(selected) || (selected.Feature == 17 && zoom >= 2))
                    && !exitsOnly
                    && layer == 0
                )
            )
                selected = null;
        }

        readonly bool[] shown = { true, true, true, true };
        List<Spot> manual = new List<Spot>();
        List<Waypoint> route = new List<Waypoint>();

        readonly ToolTip hint = new ToolTip { InitialDelay = 380, ReshowDelay = 100 };
        readonly List<ButtonArea> buttons = new List<ButtonArea>();

        struct ButtonArea
        {
            public Rectangle Bounds;
            public string Hint;
            public Action Click;
        }

        enum Mode
        {
            Explore,
            Pin,
            Route,
        }

        Mode mode;
        Spot selected;
        bool folded,
            passThrough,
            moving,
            panning,
            moved;
        int opacityStep;
        readonly int[] opacities = { 98, 80, 60, 40 };
        float zoom = 1,
            offsetX,
            offsetY;
        Point hover = new Point(-1, -1),
            grip,
            origin;
        float startX,
            startY;
        string tip = "";
        public bool Locked
        {
            get { return passThrough; }
        }

        public RaidMap()
        {
            ConfigureFeatures();
            LoadFields();
            terrain = ReadLayer(0);
            Text = "AIW · Таможня";
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = panel;
            Opacity = .98;
            Size = new Size(632, 512);
            var screen = Screen.FromPoint(Control.MousePosition).WorkingArea;
            Location = new Point(screen.Right - Width - 24, screen.Top + 36);
            UpdateSpots();
            Shape();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80000;
                if (passThrough)
                    p.ExStyle |= 0x20;
                return p;
            }
        }

        public void ShowSighting(int id)
        {
            SwitchMap(id);
            debugMap = choosing = exitsOnly = false;
            showBosses = true;
            zoom = 1;
            offsetX = offsetY = 0;
            SetMode(Mode.Explore);
            SetLayer(0);
            Invalidate();
        }

        public void Reveal()
        {
            if (passThrough)
                SetPassThrough(false);
            if (mapOnly)
                OnlyMap();
            if (folded)
                Fold();
            if (!Visible)
                Show();
            StartCache();
            BringToFront();
            Activate();
        }

        void SetPassThrough(bool enabled)
        {
            passThrough = enabled;
            hint.RemoveAll();
            tip = "";
            UpdateStyles();
            Invalidate();
        }

        void Fold()
        {
            folded = !folded;
            UpdateSpots();
            Shape();
            Invalidate();
        }

        bool mapOnly,
            debugMap;

        void OnlyMap()
        {
            mapOnly = !mapOnly;
            debugMap = choosing = false;
            if (mapOnly)
            {
                Region = new Region(viewport);
                hint.RemoveAll();
                tip = "";
            }
            else
                Shape();
            Invalidate();
        }

        void DebugPanel(Graphics g)
        {
            buttons.RemoveAll(b => viewport.IntersectsWith(b.Bounds));
            Fill(g, viewport, 0, panel);
            int ready = 0,
                cached = 0,
                errors = 0;
            foreach (var batch in batches)
            {
                cached += batch.Cached;
                ready += batch.Added + batch.Cached;
                errors += batch.Errors;
            }
            Txt(
                g,
                MapTitle + "   /   " + LevelAt(layer).Name,
                new Rectangle(29, 117, 405, 28),
                16,
                amber,
                true
            );
            Button(
                g,
                new Rectangle(443, 115, 31, 30),
                "×",
                "Закрыть",
                delegate
                {
                    debugMap = false;
                },
                muted
            );
            Txt(
                g,
                (
                    fetching ? "Проверка и загрузка"
                    : failed ? "Есть ошибки"
                    : "Проверка завершена"
                )
                    + "   ·   "
                    + ready
                    + " / "
                    + total
                    + " файлов",
                new Rectangle(29, 149, 435, 23),
                14,
                Color.White,
                true
            );
            Fill(g, new Rectangle(29, 177, 441, 4), 2, muted);
            if (ready > 0)
                Fill(g, new Rectangle(29, 177, Math.Max(4, 441 * ready / total), 4), 2, amber);
            Txt(
                g,
                "Из кэша  " + cached + "     Скачано  " + (ready - cached) + "     Ошибок  " + errors,
                new Rectangle(29, 186, 435, 23),
                13,
                muted
            );
            int i = 0;
            foreach (var b in batches)
            {
                Txt(
                    g,
                    b.Name + "    " + (b.Cached + b.Added) + " / " + b.Files.Count,
                    new Rectangle(29 + 219 * (i % 2), 214 + 22 * (i / 2), 216, 22),
                    13,
                    b.Errors > 0 ? amber : Color.White
                );
                i++;
            }
            Txt(
                g,
                "Метки  "
                    + visibleSpots.Count
                    + "     Этажей  "
                    + Available.Length
                    + "     Масштаб  "
                    + zoom.ToString("0.0")
                    + "×",
                new Rectangle(29, 303, 441, 24),
                13,
                muted
            );
            Txt(
                g,
                loadError == ""
                    ? (
                        terrain != null && (layer == 0 || upper != null)
                            ? "Выбранный слой загружен"
                            : "Ожидание слоя"
                    )
                    : loadError,
                new Rectangle(29, 330, 441, 36),
                13,
                amber
            );
            Button(
                g,
                new Rectangle(29, 373, 440, 36),
                fetching ? "Загрузка…" : "Проверить и докачать",
                "Проверить кэш всех этажей",
                FetchLayer,
                amber
            );
        }

        void Shape()
        {
            Size = folded ? new Size(262, 58) : new Size(632, 512);
            using (var path = Frame(0))
                Region = new Region(path);
            Place(Left, Top);
        }

        void Place(int x, int y)
        {
            var area = mapOnly ? viewport : ClientRectangle;
            var bounds = Screen
                .FromPoint(new Point(x + area.Left + area.Width / 2, y + area.Top + 26))
                .WorkingArea;
            Location = new Point(
                Math.Max(bounds.Left - area.Left, Math.Min(bounds.Right - area.Right, x)),
                Math.Max(bounds.Top - area.Top, Math.Min(bounds.Bottom - area.Bottom, y))
            );
        }

        GraphicsPath Frame(int inset)
        {
            return MapOutline(Size, inset);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                if (terrain != null)
                    terrain.Dispose();
                if (upper != null)
                    upper.Dispose();
                hint.Dispose();
            }
            generation++;
            base.Dispose(disposing);
        }

        PointF World(Point p)
        {
            return new PointF((p.X - viewport.X - offsetX) / zoom, (p.Y - viewport.Y - offsetY) / zoom);
        }

        PointF Pixel(PointF p)
        {
            return new PointF(viewport.X + offsetX + p.X * zoom, viewport.Y + offsetY + p.Y * zoom);
        }

        void ClampView()
        {
            offsetX = Math.Max(MapWidth * (1 - zoom), Math.Min(0, offsetX));
            offsetY = Math.Max(MapHeight * (1 - zoom), Math.Min(0, offsetY));
        }

        void ScaleAt(Point p, float scale)
        {
            var anchor = World(p);
            zoom = Math.Min(8, Math.Max(1, scale));

            offsetX = p.X - viewport.X - anchor.X * zoom;
            offsetY = p.Y - viewport.Y - anchor.Y * zoom;
            UpdateSpots();
            ClampView();
            Invalidate();
        }

        Spot Near(Point point)
        {
            if (!viewport.Contains(point))
                return null;
            Spot best = null;
            float nearest = 14 * 14;
            for (int i = 0; i < visibleSpots.Count + manual.Count; i++)
            {
                var s = i < visibleSpots.Count ? visibleSpots[i] : manual[i - visibleSpots.Count];
                {
                    var p = Pixel(s.Position);
                    float dx = p.X - point.X,
                        dy = p.Y - point.Y,
                        d = dx * dx + dy * dy;
                    if (d <= nearest)
                    {
                        nearest = d;
                        best = s;
                    }
                }
            }
            return best;
        }

        void SetMode(Mode next)
        {
            if (next == Mode.Route)
                RestoreRoute();
            bool finish = mode == Mode.Route;
            mode = mode == next ? Mode.Explore : next;
            if (finish && mode == Mode.Explore && route.Count > 0)
                Follow(0);
            selected = null;
            Invalidate();
        }

        void Undo()
        {
            if (mode == Mode.Route && route.Count > 0)
            {
                route.RemoveAt(route.Count - 1);
                if (route.Count > 0)
                    Follow(route.Count - 1);
                else
                    step = 0;
            }
            else if (mode == Mode.Pin && manual.Count > 0)
                manual.RemoveAt(manual.Count - 1);
            selected = null;
            Invalidate();
        }

        void UseMap(Point p)
        {
            var w = World(p);
            if (mode == Mode.Pin)
            {
                manual.Add(new Spot(w.X, w.Y, 4, "Своя метка"));
                selected = manual[manual.Count - 1];
            }
            else if (mode == Mode.Route)
            {
                if (route.Count > 0 && route[route.Count - 1].Floor != layer)
                {
                    var anchor = route[route.Count - 1].Position;
                    var a = Pixel(anchor);
                    if (Math.Abs(a.X - p.X) < 9 && Math.Abs(a.Y - p.Y) < 9)
                        w = anchor;
                }
                route.Add(new Waypoint(w, layer));
                step = route.Count - 1;
                selected = null;
            }
            else
                selected = Near(p);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (passThrough)
                return;
            if (mapOnly && e.Button == MouseButtons.Left && e.Clicks >= 2)
            {
                OnlyMap();
                return;
            }
            if (mapOnly && e.Button == MouseButtons.Right)
            {
                moving = true;
                grip = e.Location;
                Capture = true;
                return;
            }
            if (debugMap && viewport.Contains(e.Location) && e.Button != MouseButtons.Left)
                return;
            if (e.Button == MouseButtons.Right)
            {
                if (viewport.Contains(e.Location))
                {
                    var s = Near(e.Location);
                    if (s != null && s.Group == 4)
                    {
                        manual.Remove(s);
                        selected = null;
                        Invalidate();
                    }
                    else
                        SetMode(Mode.Explore);
                }
                return;
            }
            if (e.Button != MouseButtons.Left)
                return;
            foreach (var button in buttons)
                if (button.Bounds.Contains(e.Location))
                {
                    if (button.Click != null)
                        button.Click();
                    Invalidate();
                    return;
                }
            if (e.Y < 58)
            {
                moving = true;
                grip = e.Location;
                Capture = true;
            }
            else if (!debugMap && viewport.Contains(e.Location))
            {
                origin = e.Location;
                startX = offsetX;
                startY = offsetY;
                panning = true;
                moved = false;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (moving)
            {
                Place(Left + e.X - grip.X, Top + e.Y - grip.Y);
                return;
            }
            if (panning)
            {
                int dx = e.X - origin.X,
                    dy = e.Y - origin.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 4)
                    moved = true;
                if (moved)
                {
                    offsetX = startX + dx;
                    offsetY = startY + dy;
                    ClampView();
                    Invalidate();
                }
                return;
            }
            var previousSpot = Near(hover);
            hover = e.Location;
            string next = "";
            foreach (var b in buttons)
                if (b.Bounds.Contains(hover))
                {
                    next = b.Hint;
                    break;
                }
            bool over = viewport.Contains(hover);
            Cursor =
                next != "" ? Cursors.Hand
                : e.Y < 58 ? Cursors.SizeAll
                : over && mode != Mode.Explore ? Cursors.Cross
                : over && Near(hover) != null ? Cursors.Hand
                : over && zoom > 1 ? Cursors.SizeAll
                : Cursors.Default;
            if (mode != Mode.Route && next == tip && previousSpot == Near(hover))
                return;
            if (next != tip)
            {
                tip = next;
                hint.SetToolTip(this, next);
            }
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
            if (moving && e.Button == MouseButtons.Right)
            {
                moving = false;
                Capture = false;
                return;
            }
            if (e.Button != MouseButtons.Left)
                return;
            if (panning && !moved && viewport.Contains(e.Location))
                UseMap(e.Location);
            moving = panning = false;
            Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
                moving = panning = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!debugMap && !folded && viewport.Contains(e.Location))
                ScaleAt(e.Location, zoom * (e.Delta > 0 ? 1.25f : .8f));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape && mapOnly)
            {
                OnlyMap();
                return;
            }
            if (e.KeyCode == Keys.Escape && debugMap)
            {
                debugMap = false;
                Invalidate();
                return;
            }
            if (e.KeyCode == Keys.Escape && choosing)
            {
                choosing = false;
                Invalidate();
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                if (mode != Mode.Explore || selected != null)
                    SetMode(Mode.Explore);
                else
                    Hide();
            }
            if (e.Control && e.KeyCode == Keys.Z)
                Undo();
        }

        void Button(
            Graphics g,
            Rectangle r,
            string label,
            string help,
            Action action,
            Color ink,
            bool active = false,
            string face = "Segoe UI",
            int px = 14
        )
        {
            buttons.Add(
                new ButtonArea
                {
                    Bounds = r,
                    Hint = help,
                    Click = action,
                }
            );
            bool over = r.Contains(hover);
            Fill(
                g,
                r,
                7,
                active ? Color.FromArgb(over ? 73 : 42, ink)
                    : over ? C(0x424740)
                    : C(0x292f2c)
            );
            Txt(g, label, r, px, ink, true, 1, face);
        }

        const string Icons = "Segoe MDL2 Assets";

        void Header(Graphics g)
        {
            Fill(g, new Rectangle(14, 12, 35, 35), 8, C(0x393326));
            Txt(g, "\uE909", new Rectangle(14, 12, 35, 35), 21, amber, false, 1, Icons);
            Txt(
                g,
                (MapTitle.Split('·')[0].Trim()) + (folded ? "" : "  ▾"),
                new Rectangle(56, 6, 112, 26),
                MapTitle.Length > 9 ? 12 : 17,
                paper,
                true
            );
            if (!folded)
                buttons.Add(
                    new ButtonArea
                    {
                        Bounds = new Rectangle(13, 6, 151, 46),
                        Hint = MapTitle + " · Выбрать карту",
                        Click = delegate
                        {
                            debugMap = false;
                            choosing = !choosing;
                        },
                    }
                );
            Txt(
                g,
                new[]
                {
                    "CUSTOMS",
                    "WOODS",
                    "FACTORY",
                    "GROUND ZERO",
                    "LIGHTHOUSE",
                    "STREETS OF TARKOV",
                    "INTERCHANGE",
                    "RESERVE",
                    "SHORELINE",
                    "THE LAB",
                    "THE LABYRINTH",
                    "TERMINAL",
                    "ICEBREAKER",
                    "END OF THE LINE",
                }[mapId],
                new Rectangle(56, 30, 112, 18),
                10,
                amber,
                true,
                0,
                "Consolas"
            );
            if (folded)
            {
                Button(
                    g,
                    new Rectangle(215, 11, 34, 35),
                    "\uE74B",
                    "Развернуть карту",
                    Fold,
                    paper,
                    false,
                    Icons
                );
                return;
            }
            Button(
                g,
                new Rectangle(169, 12, 96, 34),
                scav ? "Дикий ⇄" : "ЧВК ⇄",
                "Переключить выходы ЧВК и Диких",
                delegate
                {
                    RestoreRoute();
                    scav = !scav;
                    fare = Fare.All;
                    shown[0] = true;
                    selected = null;
                    UpdateSpots();
                },
                amber,
                true
            );
            Button(
                g,
                new Rectangle(273, 12, 65, 34),
                opacities[opacityStep] + "%",
                "Изменить непрозрачность",
                delegate
                {
                    opacityStep = (opacityStep + 1) % opacities.Length;
                    Opacity = opacities[opacityStep] / 100.0;
                },
                paper
            );
            Button(
                g,
                new Rectangle(345, 12, 42, 34),
                passThrough ? "\uE72E" : "\uE785",
                "Пропускать клики. Разблокировка через меню AIW в трее",
                delegate
                {
                    SetPassThrough(true);
                },
                passThrough ? amber : paper,
                passThrough,
                Icons
            );
            Button(
                g,
                new Rectangle(394, 12, 42, 34),
                "\uE74A",
                "Свернуть до вкладки",
                Fold,
                paper,
                false,
                Icons
            );
            Button(g, new Rectangle(443, 12, 42, 34), "\uE8BB", "Скрыть карту", Hide, paper, false, Icons);
        }

        static readonly Point center = new Point(250, 265);

        void DrawMap(Graphics g)
        {
            var state = g.Save();
            g.SetClip(viewport, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            DrawTerrain(g);
            DrawFields(g);
            StartLabels();

            if (showBosses && !exitsOnly)
                DrawZones(g);
            if (woods)
                WoodsLabels(g);
            if (plan == null && !woods && !exitsOnly && layer == 0 && zoom < 4f)
            {
                LabelAt(g, "ОБЩАГИ", 241, 88);
                LabelAt(g, "КРАСНЫЙ", 78, 201);
                LabelAt(g, "МОСТ", 144, 121);
                LabelAt(g, "НОВАЯ АЗС", 327, 93);
                LabelAt(g, "СТАРАЯ АЗС", 285, 226);
                LabelAt(g, "КРЕПОСТЬ", 240, 191);
                LabelAt(g, "КПП", 391, 114);
                LabelAt(g, "СКЛАДЫ", 372, 221);
                if (zoom >= 1.4f)
                {
                    LabelAt(g, "ГАРАЖИ", 51, 192);
                    LabelAt(g, "ПАРК", 71, 248);
                    LabelAt(g, "ЛАБОРАТОРИЯ", 191, 218);
                    LabelAt(g, "СТРОЙКА", 185, 134);
                    LabelAt(g, "АВТОБУСЫ", 249, 106);
                    LabelAt(g, "СКЛАД 4", 293, 179);
                    LabelAt(g, "СКЛАД 7", 377, 197);
                    LabelAt(g, "СКАЛЫ", 355, 86);
                    LabelAt(g, "ДЕПО", 343, 153);
                    LabelAt(g, "РЕКА", 127, 216);
                }
                if (zoom >= 2.4f)
                {
                    LabelAt(g, "3 ЭТ.", 218, 66);
                    LabelAt(g, "2 ЭТ.", 269, 74);
                    LabelAt(g, "СКЕЛЕТ", 239, 152);
                    LabelAt(g, "СКЛАД 17", 178, 153);
                    LabelAt(g, "СКЛАД 3", 312, 188);
                    LabelAt(g, "РЕМЦЕХ", 200, 187);
                }
            }
            for (int i = 0; i < 6; i++)
                GridText(
                    g,
                    ((char)('A' + i)).ToString(),
                    (int)Pixel(new PointF((i + .5f) * MapWidth / 6, 0)).X,
                    116
                );
            for (int i = 0; i < 4; i++)
                GridText(g, (i + 1).ToString(), 23, (int)Pixel(new PointF(0, (i + .5f) * MapHeight / 4)).Y);
            if (exitsOnly)
                ExitNames(g);
            if (mapId == 0 && layer >= 2)
                foreach (var s in visibleSpots)
                    RoomLabel(g, s);
            var under = Near(hover);
            foreach (var s in visibleSpots)
                Marker(g, s, s == under || s == selected);
            foreach (var s in manual)
                Marker(g, s, s == under || s == selected);
            if (mapOnly)
            {
                TransitLabels(g);
                DrawPath(g);
                g.Restore(state);
                return;
            } // North and corner controls stay in screen space during pan and zoom.
            if (plan == null || plan.Rotation == 180)
            {
                Fill(g, new Rectangle(449, 116, 29, 44), 8, panel);
                Txt(g, "С", new Rectangle(449, 117, 29, 17), 12, paper, true, 1);
                using (var arrow = new SolidBrush(amber))
                    g.FillPolygon(
                        arrow,
                        new[]
                        {
                            new Point(463, 155),
                            new Point(471, 136),
                            new Point(463, 140),
                            new Point(456, 136),
                        }
                    );
            }
            Button(
                g,
                new Rectangle(446, 290, 34, 34),
                "+",
                "Приблизить",
                delegate
                {
                    ScaleAt(center, zoom * 1.25f);
                },
                paper,
                false,
                "Segoe UI",
                21
            );
            Button(
                g,
                new Rectangle(446, 329, 34, 34),
                "−",
                "Отдалить",
                delegate
                {
                    ScaleAt(center, zoom * .8f);
                },
                paper,
                false,
                "Segoe UI",
                21
            );
            Button(
                g,
                new Rectangle(446, 368, 34, 34),
                "\uE81E",
                "Показать всю карту",
                delegate
                {
                    ScaleAt(center, 1);
                },
                paper,
                false,
                Icons,
                17
            );
            Fill(g, new Rectangle(19, 394, 55, 23), 6, panel);
            Txt(
                g,
                zoom.ToString("0.0") + "×",
                new Rectangle(19, 394, 55, 23),
                13,
                paper,
                true,
                1,
                "Consolas"
            );
            if (woods && !exitsOnly)
                WoodsScale(g);
            TransitLabels(g);
            DrawPath(g);
            LayerControls(g);
            Details(g);
            g.Restore(state);
            using (var border = new Pen(C(0x69705d)))
                g.DrawRectangle(border, 12, 106, 476, 318);
            using (var line = new Pen(amber, 2))
                foreach (int x in new[] { 12, 488 })
                foreach (int y in new[] { 106, 424 })
                {
                    g.DrawLine(line, x, y, x + (x == 12 ? 11 : -11), y);
                    g.DrawLine(line, x, y, x, y + (y == 106 ? 11 : -11));
                }
        }

        void GridText(Graphics g, string value, int x, int y)
        {
            Fill(g, new Rectangle(x - 7, y - 7, 14, 14), 3, Color.FromArgb(155, panel));
            Txt(g, value, new Rectangle(x - 7, y - 7, 14, 14), 10, paper, true, 1, "Consolas");
        }

        void LabelAt(Graphics g, string text, int x, int y)
        {
            var p = Pixel(new PointF(x, y));
            int w = text.Length * 7 + 9;
            var r = new Rectangle((int)p.X - w / 2, (int)p.Y - 8, w, 16);
            if (!CanPlace(r))
            {
                bool fits = false;
                foreach (var delta in new[] { -10, 10, -19, 19 })
                {
                    var trial = r;
                    trial.Offset(0, delta);
                    if (CanPlace(trial))
                    {
                        r = trial;
                        fits = true;
                        break;
                    }
                }
                if (!fits)
                    return;
            }
            occupied.Add(r);
            Fill(g, r, 3, Color.FromArgb(205, 16, 21, 19));
            Txt(g, text, r, 11, C(0xf1eddc), true, 1, "Consolas");
        }

        void RoomLabel(Graphics g, Spot spot)
        {
            if (layer < 2 || zoom < 4 || spot.Group != 3)
                return;
            string room = spot.Name.Substring(spot.Name.Length - 3);
            int number;
            if (!int.TryParse(room, out number))
                return;
            var p = Point.Round(Pixel(spot.Position));
            if (!viewport.Contains(p))
                return;
            foreach (int dy in new[] { 0, -15, 15, -30, 30 })
            foreach (int direction in new[] { -1, 1 })
            {
                var rect = new Rectangle(p.X + (direction < 0 ? -42 : 12), p.Y - 8 + dy, 30, 16);
                if (!CanPlace(rect))
                    continue;
                occupied.Add(rect);
                using (var line = new Pen(colors[3], 1))
                    g.DrawLine(line, p.X, p.Y, p.X + direction * 12, p.Y + dy);
                Fill(g, rect, 4, Color.FromArgb(230, panel));
                Txt(g, room, rect, 11, paper, true, 1, "Consolas");
                return;
            }
        }

        void Marker(Graphics g, Spot spot, bool hot)
        {
            var p = Pixel(spot.Position);
            var color = Ink(spot);
            int x = (int)p.X,
                y = (int)p.Y;
            if (spot.Feature == 0 && mapId == 0 && layer >= 2 && zoom >= 4 && spot.Group == 3 && !hot)
            {
                g.FillEllipse(Brushes.Black, x - 5, y - 5, 10, 10);
                using (var pin = new SolidBrush(color))
                    g.FillEllipse(pin, x - 4, y - 4, 8, 8);
                return;
            }
            if (hot)
                using (var halo = new Pen(Color.FromArgb(168, color), 3))
                    g.DrawEllipse(halo, x - 10, y - 10, 20, 20);
            int radius =
                spot.Group == BossGroup ? 9
                : spot.Group == SpawnGroup ? 5
                : 7;
            g.FillEllipse(Brushes.Black, x - radius - 1, y - radius - 1, radius * 2 + 2, radius * 2 + 2);
            using (var b = new SolidBrush(color))
                g.FillEllipse(b, x - radius, y - radius, radius * 2, radius * 2);
            DrawGlyph(
                g,
                Symbol(spot),
                x,
                y,
                spot.Group == BossGroup ? 16
                    : spot.Group == SpawnGroup ? 10
                    : 13,
                panel
            );
        }

        static string Sector(PointF p)
        {
            return ((char)('A' + Math.Min(5, (int)(p.X * 6 / MapWidth)))).ToString()
                + (1 + Math.Min(3, (int)(p.Y * 4 / MapHeight)));
        }

        void Footer(Graphics g)
        {
            Button(
                g,
                new Rectangle(12, 435, 118, 35),
                "Метка  " + manual.Count,
                "Ставить метки на карте",
                delegate
                {
                    SetMode(Mode.Pin);
                },
                colors[4],
                mode == Mode.Pin
            );
            Button(
                g,
                new Rectangle(137, 435, 133, 35),
                "Маршрут  " + route.Count,
                "Добавлять точки маршрута",
                delegate
                {
                    SetMode(Mode.Route);
                },
                amber,
                mode == Mode.Route
            );
            if (mode != Mode.Explore)
            {
                Button(
                    g,
                    new Rectangle(277, 435, 96, 35),
                    "Отменить",
                    "Убрать последнюю точку · Ctrl+Z",
                    Undo,
                    paper
                );
                Button(
                    g,
                    new Rectangle(380, 435, 108, 35),
                    "Готово",
                    "Завершить разметку",
                    delegate
                    {
                        SetMode(Mode.Explore);
                    },
                    amber,
                    true
                );
            }
            else
            {
                Button(
                    g,
                    new Rectangle(277, 435, 211, 35),
                    exitsOnly ? "Вернуть фильтры" : "Выходы и условия",
                    "Выходы по типу и условиям эвакуации",
                    ToggleExitView,
                    colors[0],
                    exitsOnly
                );
            }
            var spot = Near(hover) ?? selected;
            string status;
            if (passThrough)
                status = "Клики проходят сквозь карту. Включите управление в трее AIW.";
            else if (terrain == null || (layer != 0 && upper == null))
                status = "Загрузка слоя и проверка файлов — в разделе «Дебаг».";
            else if (mode == Mode.Route)
                status = RouteHint();
            else if (mode == Mode.Pin)
                status = "Клик — поставить метку. Правая кнопка по метке — убрать.";
            else if (spot != null && spot.Info != null)
                status =
                    spot.Name
                    + "  ·  "
                    + (SpotType(spot))
                    + (spot == selected ? "  ·  Esc — закрыть" : "  ·  Подробнее по клику");
            else if (spot == null && exitsOnly)
                status =
                    "Выходов: "
                    + visibleSpots.Count
                    + "   ·   Базовые условия. Нажмите на выход для деталей.";
            else if (spot == null && showBosses)
                status = "Возможные зоны появления по справочным данным.";
            else if (spot != null)
                status =
                    Sector(spot.Position)
                    + "   /   "
                    + spot.Name
                    + (spot.Group == 4 ? "   ·   ПКМ — убрать" : "");
            else
                status =
                    layer == 0
                        ? woods
                            ? "Север внизу · Запад справа · Ориентиры видны при приближении."
                            : "Нажмите на выход для условий. Сверяйте список в рейде."
                        : LevelAt(layer).Name + "  ·  Выберите другой уровень вверху";
            if (terrain != null && (layer == 0 || upper != null) && RouteStatus(g))
                return;
            if (
                mines
                && fields.Count != 0
                && layer == 0
                && mode == Mode.Explore
                && spot == null
                && !passThrough
                && terrain != null
            )
                status = "Штриховка — известные минные поля. Данные могут быть неполными.";
            Txt(
                g,
                status,
                new Rectangle(13, 474, 474, 30),
                13,
                routeDanger && mode == Mode.Route ? mineInk
                    : passThrough || spot != null ? amber
                    : muted
            );
        }

#if WINTOOL_TEST
        public void TestControls()
        {
            ClickTest(this, 555, 347);
            Pump(50);
            Check(
                visibleSpots.Exists(s => s.Group == SpawnGroup && s.Role == Side.Pmc),
                "Player spawns visible"
            );
            Snap(this, "customs-starts");
            ClickTest(this, 100, 26);
            Pump(45);
            Snap(this, "atlas-choice");
            ClickTest(this, 330, 75);
            Pump(90);
            Check(woods && !visibleSpots.Exists(s => s.Name.Contains("ЗБ-1013")), "Switch to Woods");
            Snap(this, "woods");
            CheckPlans();
            if (terrain != null)
            {
                Check(namedPlaces == 0, "Passive landmarks hidden at overview");
                ClickTest(this, 555, 400);
                Pump(50);
                Check(transit && stops.Count == 5, "Five Woods BTR stops");
                Snap(this, "woods-btr");
                ClickTest(this, 555, 400);
                ClickTest(this, 555, 347);
                ScaleAt(center, 2.5f);
                Pump(60);
                Check(
                    namedPlaces > 0 && !buttons.Exists(b => b.Hint.StartsWith("Приблизить ·")),
                    "Zoom labels do not intercept clicks"
                );
                Snap(this, "woods-detail");
                ScaleAt(center, 1);
                Pump(45);
                ClickTest(this, 555, 347);
                Pump(45);
            }
            ClickTest(this, 555, 293);
            Pump(50);
            Check(visibleSpots.Contains(forestZones[0]), "Woods bosses");
            ClickTest(this, 555, 293);
            Pump(50);
            ClickTest(this, 210, 29);
            Pump(50);
            Check(
                visibleSpots.Exists(s => s.Group == SpawnGroup && s.Role == Side.Scav),
                "Woods scav spawns"
            );
            ClickTest(this, 210, 29);
            Pump(40);
            ClickTest(this, 100, 26);
            Pump(40);
            ClickTest(this, 100, 75);
            Pump(80);
            Check(!woods, "Return to Customs");
            for (int i = 2; i < atlas.Length + 2; i++)
            {
                SwitchMap(i);
                Pump(40);
                Check(
                    extra.Count + extraZones.Count > 0 && mapId == i,
                    "Atlas " + MapTitle + " " + (terrain != null ? "cached" : "offline")
                );
                if (HasStops)
                {
                    transit = true;
                    Check(stops.Count == StopNames.Length, "Named BTR stops " + MapTitle);
                }
                Snap(this, "plan" + i);
                CheckFeatures();
                CheckPlans();
                if (i == 2)
                    CheckRouteLevels();
            }
            SwitchMap(0);
            Refresh();
            Pump(40);
            ClickTest(this, 555, 347);
            Pump(45);
            CheckPlans();
            var corner = TileCorner(8, 11);
            Check(
                Math.Abs(corner.X - 228f) < .1f && Math.Abs(corner.Y - 73.66f) < .1f,
                "Customs: tile origin at dorms"
            );
            var cached = terrain;
            terrain = null;
            try
            {
                Refresh();
                Pump(45);
                Check(
                    buttons.Exists(b => b.Hint.Contains("кэш AIW")),
                    "Map download offered with empty cache"
                );
                Snap(this, "customs-empty");
            }
            finally
            {
                terrain = cached;
                Refresh();
                Pump(40);
            }
            Check(Near(new Point(49, 280)) != null, "Small markers keep their wider click target");

            Check(
                visibleSpots.FindAll(s => s.Group == 0).Count == 12,
                "Customs PMC and joint exits, shared vehicle position grouped"
            );
            ClickTest(this, 210, 29);
            Pump(50);
            Check(
                scav && visibleSpots.FindAll(s => s.Group == 0).Count == 17,
                "Customs scav and joint exits"
            );
            ClickTest(this, 365, 452);
            Pump(70);
            Check(exitsOnly && visibleSpots.Count == 17, "Scav exit view");
            Snap(this, "customs-scav");
            Check(placedExits == 17, "All 17 scav exit labels fit on overview");
            Check(
                visibleSpots.TrueForAll(s =>
                    s.Info != null && (s.Info.Kind == Fare.Free || s.Info.Kind == Fare.Coop)
                ),
                "Scav exits are free or cooperative"
            );
            ClickTest(this, 210, 29);
            Pump(50);
            Check(
                !scav && visibleSpots.TrueForAll(s => s.Role != Side.Scav),
                "No scav-only points in PMC mode"
            );
            Snap(this, "customs-exits");
            Check(placedExits == 12, "All 12 PMC exit labels fit on overview");
            ClickTest(this, 242, 80);
            Pump(50);
            Check(
                fare == Fare.Paid && visibleSpots.Count == 1 && visibleSpots[0].Info.First.Contains("20 000"),
                "Paid vehicle, base rate"
            );
            ClickTest(this, 244, 161);
            Pump(50);
            Check(selected != null && selected.Info.Kind == Fare.Paid, "Select vehicle and view cost");
            Snap(this, "customs-car");
            ClickTest(this, 340, 80);
            Pump(45);
            Check(fare == Fare.Item && visibleSpots.Count == 4 && selected == null, "Show only item exits");
            ClickTest(this, 252, 307);
            Pump(45);
            Check(selected != null && selected.Info.First.Contains("1013"), "Bunker key and power");
            Snap(this, "customs-key");
            Check(
                Symbol(selected) == Glyph.Key && visibleSpots.Exists(s => Symbol(s) == Glyph.Flare),
                "Distinct key and flare icons"
            );
            ClickTest(this, 443, 80);
            Pump(45);
            Check(fare == Fare.Coop && visibleSpots.Count == 1, "Joint exit filter");
            ClickTest(this, 139, 80);
            Pump(45);
            Check(fare == Fare.Free && visibleSpots.Count == 6, "Free PMC exits");
            ClickTest(this, 242, 80);
            Pump(35);
            ClickTest(this, 211, 28);
            Pump(40);
            Check(
                scav && fare == Fare.All && visibleSpots.Count == 17,
                "Switching side resets payment filter"
            );
            ClickTest(this, 211, 28);
            Pump(40);
            ClickTest(this, 365, 452);
            Pump(50);
            Check(!exitsOnly && visibleSpots.Count > 12, "Restore filters after exit view");
            ClickTest(this, 555, 293);
            Pump(50);
            Check(
                showBosses && visibleSpots.FindAll(s => s.Group == BossGroup).Count == 3,
                "Show three static boss areas"
            );
            Snap(this, "customs-bosses");
            Check(placedZones == 3, "All boss areas captioned at overview");
            ClickTest(this, 254, 291);
            Pump(40);
            Check(selected == zones[2], "Inspect Stronghold boss area");
            Snap(this, "customs-fort");
            ClickTest(this, 555, 293);
            Pump(50);
            Check(!showBosses && selected == null, "Hiding boss zones clears selection");
            int overview = visibleSpots.Count;
            ScaleAt(new Point(253, 183), 2.6f);
            Pump(50);
            Check(visibleSpots.Count > overview, "Zoom reveals more containers and locked doors");
            Snap(this, "customs-dorms");
            if (terrain != null)
            {
                ScaleAt(new Point(245, 174), 8f);
                offsetY += 80;
                ClampView();
                Invalidate();
                Pump(60);
                ClickTest(this, 142, 79);
                Pump(80);
                Check(
                    layer == 2 && visibleSpots.Count > 0 && visibleSpots.TrueForAll(s => s.Floor == 2),
                    "Filter rooms by floor"
                );
                if (upper != null)
                    Snap(this, "customs-floor");
                ClickTest(this, 193, 79);
                Pump(60);
                Check(
                    layer == 3 && visibleSpots.Exists(s => s.Name.Contains("314")),
                    "Dorms marked room on third floor"
                );
                Snap(this, "customs-third");
                ClickTest(this, 244, 79);
                Pump(50);
                Check(layer == 4, "Fourth floor plan");
                ClickTest(this, 34, 79);
                Pump(50);
                Check(
                    layer == 1 && visibleSpots.Exists(s => s.Name.Contains("ЗБ-1013")),
                    "Customs basement exits"
                );
            }
            SetLayer(0);
            ScaleAt(center, 1);
            Pump(50);
            ClickTest(this, 555, 80);
            Pump(45);
            Check(!shown[0] && Near(new Point(42, 280)) == null, "Exit filter hides its markers");
            ClickTest(this, 555, 80);
            Pump(40);
            ClickTest(this, 42, 280);
            Pump(40);
            Check(selected != null && selected.Group == 0, "Select map exit");
            ClickTest(this, 460, 306);
            Pump(45);
            Check(zoom > 1, "Zoom map");
            var beforePan = World(center);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 250, 265, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, 275, 285, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 275, 285, 0));
            var movedPoint = World(new Point(275, 285));
            Check(
                Math.Abs(movedPoint.X - beforePan.X) < .01 && Math.Abs(movedPoint.Y - beforePan.Y) < .01,
                "Pan retains the geographic position"
            );
            OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 275, 285, 120));
            Check(World(new Point(275, 285)) == movedPoint, "Wheel keeps the map anchored to the cursor");
            ClickTest(this, 460, 380);
            Pump(45);
            Check(layer == 0 && zoom == 1 && offsetX == 0 && offsetY == 0, "Reset map zoom");
            ClickTest(this, 60, 452);
            Pump(50);
            ClickTest(this, 198, 180);
            Pump(50);
            Check(manual.Count == 1, "Manual map pin");
            ClickTest(this, 182, 451);
            Pump(40);
            foreach (
                var p in new[]
                {
                    new Point(91, 273),
                    new Point(115, 241),
                    new Point(176, 236),
                    new Point(210, 224),
                    new Point(220, 179),
                }
            )
            {
                ClickTest(this, p.X, p.Y);
                Pump(30);
            }
            Check(route.Count == 5, "Manual map route");
            Snap(this, "raid-route");
            ClickTest(this, 322, 449);
            Pump(45);
            Check(route.Count == 4, "Undo route waypoint");
            ClickTest(this, 436, 451);
            Pump(45);
            Check(mode == Mode.Explore, "Finish map route");
            OnMouseDown(new MouseEventArgs(MouseButtons.Right, 1, 198, 180, 0));
            Check(manual.Count == 0 && route.Count == 4, "Removing a pin preserves the route");
            ClickTest(this, 292, 30);
            Pump(45);
            Check(Opacity < .9, "Overlay opacity");
            Check(QueueMap().Count == Available.Length, "Customs cache includes every floor");
            var local = QueueMap()[0].Files[0];
            if (System.IO.File.Exists(local.Path))
            {
                using (var stream = System.IO.File.OpenRead(local.Path))
                    local.Validate(stream);
                Check(true, "Validate existing Customs tile");
            }
            ClickTest(this, 530, 30);
            Pump(50);
            Check(debugMap, "Open cache diagnostics");
            ClickTest(this, 593, 30);
            Pump(50);
            Check(
                mapOnly && !debugMap && !Region.IsVisible(20, 30) && Region.IsVisible(220, 180),
                "Map only clipping"
            );
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 2, 220, 180, 0));
            Pump(50);
            Check(!mapOnly && Region.IsVisible(20, 30), "Return from map only");
            ClickTest(this, 412, 30);
            Pump(50);
            Check(folded && Height == 58, "Fold to a tab");
            Snap(this, "raid-tab");
            ClickTest(this, 233, 29);
            Pump(50);
            Check(!folded && Height == 512, "Restore map tab");
            ClickTest(this, 363, 28);
            Pump(50);
            Check(
                passThrough && (MapStyles(Handle, -20) & 0x80020) == 0x80020,
                "Window passes clicks through"
            );
            Reveal();
            Pump(45);
            Check(!passThrough && (MapStyles(Handle, -20) & 0x20) == 0, "Tray can restore interactivity");
            ClickTest(this, 465, 28);
            Pump(45);
            Check(!Visible, "Hide overlay");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        static extern int MapStyles(IntPtr hwnd, int index);
#endif

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            buttons.Clear();
            if (mapOnly)
            {
                DrawMap(g);
                return;
            }
            using (var p = new Pen(C(0x666653), 1.2f))
            using (var frame = Frame(2))
                g.DrawPath(p, frame);
            using (var p = new Pen(amber, 3))
                g.DrawLine(p, 18, 2, 91, 2);
            Header(g);
            if (!folded)
            {
                Filters(g);
                DrawMap(g);
                Footer(g);
                if (debugMap)
                    DebugPanel(g);
                if (choosing)
                    Picker(g);
            }
        }
    }
}
