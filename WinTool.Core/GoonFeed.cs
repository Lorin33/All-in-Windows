using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace WinTool.Core
{
    // Reports are community sightings, newest first. Only the map and UTC time are retained.
    sealed class GoonReport
    {
        public readonly string Map;
        public readonly DateTimeOffset Seen;

        public GoonReport(string map, DateTimeOffset seen)
        {
            Map = map;
            Seen = seen.ToUniversalTime();
        }
    }

    static class GoonFeed
    {
        public const string Url = "https://www.tarkov-goon-tracker.com/ru/pve";

        public static GoonReport[] Fetch(Action<string, Stream, long> download)
        {
            using (var output = new MemoryStream())
            {
                download(Url, output, 1048576);
                return Parse(Encoding.UTF8.GetString(output.ToArray()), DateTimeOffset.UtcNow);
            }
        }

        public static GoonReport[] Parse(string page, DateTimeOffset now)
        {
            var block = Regex.Match(
                page,
                @"<script\b[^>]*\bid=[""']__NEXT_DATA__[""'][^>]*>(.*?)</script>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase,
                TimeSpan.FromSeconds(1)
            );
            if (!block.Success)
                throw new InvalidDataException();
            var serializer = new JavaScriptSerializer { MaxJsonLength = 1048576, RecursionLimit = 48 };
            var root = (Dictionary<string, object>)serializer.DeserializeObject(block.Groups[1].Value);
            if ((string)root["page"] != "/pve")
                throw new InvalidDataException();
            var props = (Dictionary<string, object>)root["props"];
            var data = (Dictionary<string, object>)props["pageProps"];
            var reports = new List<GoonReport>();
            foreach (var entry in (object[])data["trackings"])
            {
                var record = entry as Dictionary<string, object>;
                object m,
                    d,
                    k;
                if (
                    record == null
                    || !record.TryGetValue("map", out m)
                    || !record.TryGetValue("currentDate", out d)
                )
                    continue;
                var map = m as Dictionary<string, object>;
                if (map == null || !map.TryGetValue("slug", out k))
                    continue;
                string slug = k as string;
                if (slug != "shoreline" && slug != "customs" && slug != "lighthouse" && slug != "woods")
                    continue;
                DateTimeOffset date;
                if (
                    !DateTimeOffset.TryParse(
                        d as string,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out date
                    )
                    || date > now.AddMinutes(2)
                )
                    continue;
                if (!reports.Any(r => r.Map == slug && r.Seen == date))
                    reports.Add(new GoonReport(slug, date));
            }
            return reports.OrderByDescending(r => r.Seen).Take(6).ToArray();
        }
    }
}
