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
                if (SvgName(floor) == null && !plan.Grid)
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
                    floor == 0 ? "base3" : "level3-" + LevelAt(floor).Source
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
                if (SvgName(floor) != null)
                    result.Images.Add(Point.Empty, VectorImage(floor));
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
            if (next != 0)
                upper = ReadLayer(next);
            UpdateSpots();
            Invalidate();
        }

        sealed class MapFile
        {
            public string Path,
                Url;
            public int Limit;
            public List<string> Groups = new List<string>();

            public void Validate(Stream input)
            {
                if (input.Length > Limit)
                    throw new InvalidDataException("Слишком большой файл");
                if (Groups.Count == 0)
                {
                    using (var tile = ReadTile(input))
                        tile.GetPixel(0, 0);
                    return;
                }
                var doc = new System.Xml.XmlDocument { XmlResolver = null };
                using (
                    var r = System.Xml.XmlReader.Create(
                        input,
                        new System.Xml.XmlReaderSettings
                        {
                            XmlResolver = null,
                            DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                            MaxCharactersInDocument = Limit,
                        }
                    )
                )
                    doc.Load(r);
                if (
                    doc.DocumentElement.LocalName != "svg"
                    || doc.DocumentElement.GetAttribute("viewBox").Split(' ').Length < 4
                )
                    throw new InvalidDataException("Ошибка SVG");
                foreach (var id in Groups)
                    if (doc.SelectSingleNode("//*[@id='" + id + "']") == null)
                        throw new InvalidDataException("Нет этажа " + id);
            }

            public bool EnsureCached()
            {
                if (File.Exists(Path))
                {
                    try
                    {
                        using (var input = File.OpenRead(Path))
                            Validate(input);
                        return false;
                    }
                    catch (Exception ex)
                    {
                        if (
                            !(
                                ex is IOException
                                || ex is InvalidDataException
                                || ex is ArgumentException
                                || ex is OutOfMemoryException
                                || ex is System.Xml.XmlException
                            )
                        )
                            throw;
                    }
                }
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                using (var data = new MemoryStream())
                {
                    DownloadTo(Url, data, Limit);
                    data.Position = 0;
                    Validate(data);
                    string temp = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllBytes(temp, data.ToArray());
                        if (File.Exists(Path))
                            File.Replace(temp, Path, null);
                        else
                            File.Move(temp, Path);
                    }
                    finally
                    {
                        if (File.Exists(temp))
                            File.Delete(temp);
                    }
                }
                return true;
            }
        }

        sealed class MapBatch
        {
            public string Name;
            public List<MapFile> Files = new List<MapFile>();
            public int Cached,
                Added,
                Errors;
            public string Error;
        }

        List<MapBatch> QueueMap()
        {
            var list = new List<MapBatch>();
            var shared = new Dictionary<string, MapFile>();
            var floors = new List<Level>(Available);
            floors.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var floor in floors)
            {
                int target = floor.Id;
                var batch = new MapBatch { Name = floor.Label };
                if (SvgName(target) != null)
                {
                    string path = VectorFile(target);
                    MapFile file;
                    if (!shared.TryGetValue(path, out file))
                    {
                        file = new MapFile
                        {
                            Path = path,
                            Url = LevelUrl(target),
                            Limit = plan.Vector ? 18000000 : 2000000,
                        };
                        shared.Add(path, file);
                        batch.Files.Add(file);
                    }
                    else
                        foreach (var previous in list)
                            if (previous.Files.Contains(file))
                                previous.Name += " / " + floor.Label;
                    file.Groups.Add(target == 0 ? (plan.Vector ? "ground" : "Ground_Level") : floor.Source);
                }
                else
                    foreach (var id in Tiles(target))
                    {
                        string prefix =
                            plan != null
                                ? LevelUrl(target) + "/3/"
                                : "https://assets.tarkov.dev/maps/"
                                    + (
                                        woods
                                            ? "woods/main_0.16/3/"
                                            : MapVersion + "/" + Layers[target] + "/4/"
                                    );
                        batch.Files.Add(
                            new MapFile
                            {
                                Path = CacheFile(target, id),
                                Url = prefix + id.X + "/" + id.Y + ".png",
                                Limit = MaxTileSize,
                            }
                        );
                    }
                if (batch.Files.Count > 0)
                    list.Add(batch);
            }
            return list;
        }

        volatile int generation;
        List<MapBatch> batches = new List<MapBatch>();
        string loadError = "";

        void StartCache()
        {
#if !WINTOOL_TEST
            if (!fetching)
                FetchLayer();
#endif
        }

        async void FetchLayer()
        {
            if (fetching)
                return;
            int run = ++generation;
            fetching = true;
            failed = false;
            completed = total = 0;
            loadError = "";
            try
            {
                batches = QueueMap();
                foreach (var batch in batches)
                    total += batch.Files.Count;
                Invalidate();
                int count = 0;
                IProgress<int> progress = new Progress<int>(n =>
                {
                    if (run == generation && !IsDisposed && n > completed)
                    {
                        completed = n;
                        Invalidate();
                    }
                });
                foreach (var batch in batches)
                {
                    await Task.Run(
                        () =>
                            Parallel.ForEach(
                                batch.Files,
                                new ParallelOptions { MaxDegreeOfParallelism = 3 },
                                (file, state) =>
                                {
                                    if (run != generation)
                                    {
                                        state.Stop();
                                        return;
                                    }
                                    try
                                    {
                                        if (file.EnsureCached())
                                            System.Threading.Interlocked.Increment(ref batch.Added);
                                        else
                                            System.Threading.Interlocked.Increment(ref batch.Cached);
                                    }
                                    catch (Exception ex)
                                    {
                                        System.Threading.Interlocked.Increment(ref batch.Errors);
                                        batch.Error = Path.GetFileName(file.Path) + " · " + ex.Message;
                                    }
                                    progress.Report(System.Threading.Interlocked.Increment(ref count));
                                }
                            )
                    );
                    if (run != generation || IsDisposed)
                        return;
                    completed = count;
                    if (batch.Errors > 0)
                    {
                        failed = true;
                        loadError = batch.Error;
                    }
                    if (terrain == null)
                        terrain = ReadLayer(0);
                    if (layer != 0 && upper == null)
                        SetLayer(layer);
                    Invalidate();
                }
                if (terrain == null || (layer != 0 && upper == null))
                {
                    failed = true;
                    if (loadError == "")
                        loadError = "Не удалось отрисовать выбранный слой";
                }
            }
            catch (Exception ex)
            {
                if (run == generation)
                {
                    failed = true;
                    loadError = ex.Message;
                }
            }
            finally
            {
                if (run == generation && !IsDisposed)
                {
                    fetching = false;
                    Invalidate();
                }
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
                DrawVector(g, terrain);
            else
                DrawTiles(g, terrain);
            if (layer != 0 && upper != null)
            {
                using (
                    var dim = new SolidBrush(Color.FromArgb(MapKey == "icebreaker" ? 255 : 135, 11, 15, 12))
                )
                    g.FillRectangle(dim, viewport);
                if (SvgName(layer) != null)
                    DrawVector(g, upper);
                else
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
                        : plan != null && plan.Vector ? "Загрузить с Tarkov Map Pro"
                        : "Загрузить с Tarkov.dev",
                    "Сохранить слой в кэш AIW для просмотра без сети",
                    FetchLayer,
                    amber
                );
            }
            if (terrain != null)
            {
                Fill(g, new Rectangle(305, 399, 176, 20), 4, Color.FromArgb(182, panel));
                Txt(
                    g,
                    plan == null ? "Shebuka  /  Tarkov.dev"
                        : plan.Vector ? "Tarkov Map Pro"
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
