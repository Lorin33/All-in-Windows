using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;

partial class Island
{
    sealed partial class RaidMap
    {
        // Static Tarkov.dev cartography (Shebuka). Source and projection:
        // https://github.com/the-hideout/tarkov-dev/blob/main/src/data/maps.json
        // Do not mix versions: the tile origin and the coordinate transform are paired.
        const string MapVersion = "customs_26-12-18";
        const int TileSize = 256,
            Columns = 16,
            FirstRow = 3,
            LastRow = 12;
        const float PixelsPerMetre = .4f,
            OriginX = 160,
            OriginY = 140;
        const float RasterScale = .23896557775529176f * 16,
            RasterX = 168.6241482183996f * 16,
            RasterY = 136.3617596092633f * 16;
        static readonly string CacheRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinTool",
            "Maps",
            MapVersion,
            "4"
        );
        static readonly string[] Layers = { "main", "underground", "2nd", "3rd", "4th" };

        // Each hexadecimal pair encodes one (column,row) from the published floor bounds.
        static readonly string[] Coverage =
        {
            "",
            "16 36 55 57 58 76 87 97",
            "16 17 18 26 27 37 57 58 66 67 68 6A 6B 76 77 78 7A 7B 85 86 87 88 8A 8B 95 96 97 98 99 A7 A8 A9 D6 D7",
            "67 68 6A 6B 7A 7B 87 88 8A 8B 97 98 A7",
            "67 68",
        };

        IEnumerable<Point> Tiles(int floor)
        {
            if (plan != null)
            {
                if (!plan.Vector && !plan.Grid)
                    for (int y = 0; y < 8; y++)
                    for (
                        int x = 0;
                        x
                            < (
                                plan.Key == "terminal" ? 7
                                : plan.Key == "icebreaker" ? 2
                                : 8
                            );
                        x++
                    )
                        yield return new Point(x, y);
                yield break;
            }
            if (woods)
            {
                for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    yield return new Point(x, y);
                yield break;
            }
            if (floor == 0)
            {
                for (int y = FirstRow; y <= LastRow; y++)
                for (int x = 0; x < Columns; x++)
                    yield return new Point(x, y);
            }
            else
                foreach (string code in Coverage[floor].Split(' '))
                {
                    int n = Convert.ToInt32(code, 16);
                    yield return new Point(n >> 4, n & 15);
                }
        }

        string LayerFolder(int floor)
        {
            if (plan != null)
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WinTool",
                    "Maps",
                    plan.Key,
                    "base3"
                );
            return woods
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WinTool",
                    "Maps",
                    "woods",
                    "3",
                    "main_0.16"
                )
                : Path.Combine(CacheRoot, Layers[floor]);
        }

        string CacheFile(int floor, Point id)
        {
            return Path.Combine(LayerFolder(floor), id.X + "-" + id.Y + ".png");
        }

        static PointF Project(float x, float z)
        {
            return new PointF(OriginX + x * PixelsPerMetre, OriginY - z * PixelsPerMetre);
        }

        const int MaxTileSize = 524288;

        static Bitmap ReadTile(Stream source)
        {
            var header = new byte[24];
            if (
                source.Length > MaxTileSize
                || source.Read(header, 0, 24) != 24
                || BitConverter.ToUInt32(header, 0) != 0x474e5089
                || BitConverter.ToUInt32(header, 16) != 0x00010000
                || BitConverter.ToUInt32(header, 20) != 0x00010000
            )
                throw new InvalidDataException("Invalid map tile");
            source.Position = 0;
            return new Bitmap(source);
        }

        sealed class TileSet : IDisposable
        {
            public readonly Dictionary<Point, Bitmap> Images = new Dictionary<Point, Bitmap>();

            public void Dispose()
            {
                foreach (var tile in Images.Values)
                    tile.Dispose();
                Images.Clear();
            }
        }

        TileSet ReadLayer(int floor)
        {
            var result = new TileSet();
            try
            {
                if (plan != null && plan.Vector)
                    result.Images.Add(Point.Empty, VectorImage());
                foreach (var id in Tiles(floor))
                {
                    using (var stream = File.OpenRead(CacheFile(floor, id)))
                    using (var source = ReadTile(stream))
                    {
                        var tile = new Bitmap(TileSize, TileSize, PixelFormat.Format32bppPArgb);
                        result.Images.Add(id, tile);
                        using (var g = Graphics.FromImage(tile))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.DrawImageUnscaled(source, 0, 0);
                        }
                        tile.RotateFlip(RotateFlipType.Rotate180FlipNone);
                    }
                }
                return result;
            }
            catch
            {
                result.Dispose();
                return null;
            }
        }

        TileSet terrain,
            upper;
        int layer,
            completed,
            total;
        bool fetching,
            failed;

        void SetLayer(int next)
        {
            if (upper != null)
            {
                upper.Dispose();
                upper = null;
            }
            layer = next;
            failed = false;
            if (next != 0)
                upper = ReadLayer(next);
            UpdateSpots();
            Invalidate();
        }

        async void FetchLayer()
        {
            if (fetching)
                return;
            fetching = true;
            failed = false;
            Invalidate();
            int target = terrain == null ? 0 : layer;
            try
            {
                completed = 0;
                total = 0;
                foreach (var id in Tiles(target))
                    total++;
                IProgress<int> progress = new Progress<int>(
                    delegate(int n)
                    {
                        if (!IsDisposed)
                        {
                            completed = n;
                            Invalidate();
                        }
                    }
                );
                await Task.Run(
                    delegate
                    {
                        int count = 0;
                        Directory.CreateDirectory(LayerFolder(target));
                        if (plan != null && plan.Vector)
                        {
                            using (var buffer = new MemoryStream())
                            {
                                DownloadTo(plan.Url, buffer, 2000000);
                                File.WriteAllBytes(plan.FileName, buffer.ToArray());
                            }
                            return;
                        }
                        foreach (var id in Tiles(target))
                        {
                            progress.Report(count++);
                            string file = CacheFile(target, id);
                            if (File.Exists(file))
                            {
                                try
                                {
                                    using (var fs = File.OpenRead(file))
                                    using (var tile = ReadTile(fs))
                                        continue;
                                }
                                catch (InvalidDataException) { }
                                catch (ArgumentException) { }
                                catch (OutOfMemoryException) { }
                            }
                            using (var data = new MemoryStream())
                            {
                                DownloadTo(
                                    (
                                        plan != null
                                            ? plan.Url + "/3/"
                                            : "https://assets.tarkov.dev/maps/"
                                                + (
                                                    woods
                                                        ? "woods/main_0.16/3/"
                                                        : MapVersion + "/" + Layers[target] + "/4/"
                                                )
                                    )
                                        + id.X
                                        + "/"
                                        + id.Y
                                        + ".png",
                                    data,
                                    MaxTileSize
                                );
                                data.Position = 0;
                                using (var tile = ReadTile(data))
                                    File.WriteAllBytes(file, data.ToArray());
                            }
                        }
                    }
                );
                if (IsDisposed)
                    return;
                if (target == 0)
                    terrain = ReadLayer(0);
                else if (target == layer)
                    SetLayer(target);
                failed = terrain == null || (target == layer && layer != 0 && upper == null);
            }
            catch (Exception)
            {
                failed = true;
            }
            finally
            {
                fetching = false;
                if (!IsDisposed)
                    Invalidate();
            }
        }

        // Rotate around the source origin. Shared rounded edges prevent seams when panning.
        PointF TileCorner(int x, int y)
        {
            if (plan != null)
                return plan.Corner(x, y);
            if (woods)
                return Forest((112.95f - x * 32) / .1855f, (y * 32 - 167.85f) / .1855f);
            return Project((RasterX - x * TileSize) / RasterScale, (y * TileSize - RasterY) / RasterScale);
        }

        void DrawTiles(Graphics g, TileSet set)
        {
            using (var edges = new ImageAttributes())
            {
                edges.SetWrapMode(WrapMode.TileFlipXY);
                foreach (var entry in set.Images)
                {
                    var id = entry.Key;
                    var a = Point.Round(Pixel(TileCorner(id.X + 1, id.Y + 1)));
                    var b = Point.Round(Pixel(TileCorner(id.X, id.Y)));
                    var r = Rectangle.FromLTRB(a.X, a.Y, b.X, b.Y);
                    if (viewport.IntersectsWith(r))
                        g.DrawImage(entry.Value, r, 0, 0, TileSize, TileSize, GraphicsUnit.Pixel, edges);
                }
            }
        }

        void DrawTerrain(Graphics g)
        {
            using (var bg = new SolidBrush(C(0x252b27)))
                g.FillRectangle(bg, viewport);
            if (terrain == null)
                return;
            if (plan != null && plan.Vector)
                DrawVector(g);
            else
                DrawTiles(g, terrain);
            if (layer != 0 && upper != null)
            {
                using (var dim = new SolidBrush(Color.FromArgb(108, 11, 15, 12)))
                    g.FillRectangle(dim, viewport);
                DrawTiles(g, upper);
            }
            using (var grid = new Pen(Color.FromArgb(47, 227, 233, 206), .6f))
            {
                grid.DashPattern = new float[] { 4, 5 };
                for (int i = 1; i < 6; i++)
                {
                    float x = Pixel(new PointF(i * MapWidth / 6f, 0)).X;
                    g.DrawLine(grid, x, viewport.Top, x, viewport.Bottom);
                }
                for (int i = 1; i < 4; i++)
                {
                    float y = Pixel(new PointF(0, i * MapHeight / 4f)).Y;
                    g.DrawLine(grid, viewport.Left, y, viewport.Right, y);
                }
            }
        }

        static readonly string[] FloorLabels = { "Карта", "−1", "2", "3", "4" };

        void LayerControls(Graphics g)
        {
            if (terrain == null || (layer != 0 && upper == null))
            {
                Fill(g, new Rectangle(101, 114, 298, 40), 7, panel);
                Button(
                    g,
                    new Rectangle(106, 117, 288, 34),
                    fetching ? "Загрузка  " + completed + " / " + total
                        : failed ? "Повторить загрузку"
                        : "Загрузить с Tarkov.dev",
                    "Сохранить слой в кэш AIW для просмотра без сети",
                    FetchLayer,
                    amber
                );
            }
            if (plan == null && !woods && terrain != null && !exitsOnly && zoom >= 1.4f)
            {
                Fill(g, new Rectangle(80, 386, 222, 35), 7, panel);
                for (int i = 0; i < FloorLabels.Length; i++)
                {
                    int k = i;
                    var r = new Rectangle(i == 0 ? 83 : 158 + (i - 1) * 36, 389, i == 0 ? 71 : 32, 29);
                    Button(
                        g,
                        r,
                        FloorLabels[i],
                        i == 0 ? "Основная карта"
                            : i == 1 ? "Подземелья"
                            : "Этаж " + i,
                        delegate
                        {
                            SetLayer(k);
                        },
                        i == layer ? amber : paper,
                        i == layer,
                        "Segoe UI",
                        13
                    );
                }
            }
            if (terrain != null)
            {
                Fill(g, new Rectangle(305, 399, 176, 20), 4, Color.FromArgb(182, panel));
                Txt(
                    g,
                    plan == null ? "Shebuka  /  Tarkov.dev"
                        : plan.Grid ? "Схема  /  Tarkov.dev"
                        : "Tarkov.dev",
                    new Rectangle(305, 399, 176, 20),
                    11,
                    muted,
                    false,
                    1
                );
            }
        }
    }
}
