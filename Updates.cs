using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Forms;

partial class Island
{
    static readonly Version RunningVersion = typeof(Island).Assembly.GetName().Version;
    const string ReleaseApi = "https://api.github.com/repos/Lorin33/All-in-Windows/releases/latest";

    sealed class ReleaseFile
    {
        public string name { get; set; }
        public string digest { get; set; }
        public long size { get; set; }
    }

    sealed class ReleaseInfo
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public ReleaseFile[] assets { get; set; }
    }

    sealed class UpdateResult
    {
        public Version available;
        public string message;
        public bool installed;
    }

    volatile bool autoUpdate;
    bool updated,
        updateBusy;
    string updateStatus = "Проверка обновлений…";
    Version latest;
    bool Outdated
    {
        get { return latest != null && latest > RunningVersion; }
    }
    volatile UpdateResult updateResult;
    DateTime nextCheck = DateTime.UtcNow.AddSeconds(3);

    static Version ReleaseVersion(string tag)
    {
        if (String.IsNullOrEmpty(tag))
            return null;
        if (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            tag = tag.Substring(1);
        Version v;
        if (!Version.TryParse(tag, out v) || v.Build < 0 || v.ToString() != tag)
            return null;
        return new Version(v.Major, v.Minor, v.Build, Math.Max(0, v.Revision));
    }

    static void DownloadTo(string url, Stream output, long limit)
    {
        if ((int)ServicePointManager.SecurityProtocol != 0)
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = "WinTool/" + RunningVersion.ToString(3);
        req.Timeout = req.ReadWriteTimeout = 20000;
        req.MaximumAutomaticRedirections = 4;
        using (var response = (HttpWebResponse)req.GetResponse())
        {
            if (response.ResponseUri.Scheme != "https" || response.ContentLength > limit)
                throw new IOException();
            using (var src = response.GetResponseStream())
            {
                var buf = new byte[65536];
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    if (output.Length + n > limit)
                        throw new IOException();
                    output.Write(buf, 0, n);
                }
            }
        }
    }

    static ReleaseInfo ReadLatest()
    {
        using (var stream = new MemoryStream())
        {
            DownloadTo(ReleaseApi, stream, 1048576);
            return new JavaScriptSerializer().Deserialize<ReleaseInfo>(
                System.Text.Encoding.UTF8.GetString(stream.ToArray())
            );
        }
    }

    static bool VerifyRelease(string path, ReleaseFile asset, Version version)
    {
        if (asset == null || asset.size <= 0 || asset.size > 67108864 || version == null)
            return false;
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create())
        {
            if (stream.Length != asset.size)
                return false;
            var digest = "sha256:" + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            if (!String.Equals(digest, asset.digest, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        var v = FileVersionInfo.GetVersionInfo(path);
        return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart) == version;
    }

    static bool FetchVerified(string temp, string tag, ReleaseFile file, Version version)
    {
        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            DownloadTo(
                "https://github.com/Lorin33/All-in-Windows/releases/download/" + tag + "/WinTool.exe",
                output,
                file.size
            );
        return VerifyRelease(temp, file, version);
    }

    void CheckReleases(bool manualInstall)
    {
        if (updateBusy || updated || exiting)
            return;
        string exe = Application.ExecutablePath;
        Version requested = latest;
        updateBusy = true;
        updateStatus = "Проверка GitHub…";
        nextCheck = DateTime.UtcNow.AddHours(6);
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                var result = new UpdateResult();
                string temp = null;
                try
                {
                    var rel = ReadLatest();
                    Version version = ReleaseVersion(rel.tag_name);
                    if (rel.draft || rel.prerelease || version == null)
                        throw new InvalidDataException();
                    result.available = version;
                    if (version <= RunningVersion)
                    {
                        result.message = "Установлена версия " + RunningVersion.ToString(3);
                        return;
                    }
                    result.message = "Доступна версия " + version.ToString(3);
                    if (!autoUpdate && (!manualInstall || requested != version))
                        return;
                    var file = Array.Find(rel.assets ?? new ReleaseFile[0], x => x.name == "WinTool.exe");
                    if (
                        file == null
                        || file.size <= 0
                        || file.size > 67108864
                        || String.IsNullOrEmpty(file.digest)
                    )
                    {
                        result.message = "Нет EXE или контрольной суммы";
                        return;
                    }
                    temp = exe + "." + Guid.NewGuid().ToString("N") + ".download";
                    updateStatus = "Загрузка All in Windows " + version.ToString(3) + "…";
                    if (!FetchVerified(temp, rel.tag_name, file, version))
                    {
                        result.message = "Ошибка проверки файла обновления";
                        return;
                    }
                    if (exiting || (!autoUpdate && !manualInstall))
                        return;
                    // Replace in place. The running image stays mapped until normal exit.
                    File.Replace(temp, exe, exe + ".previous");
                    temp = null;
                    result.installed = true;
                    result.message = version.ToString(3) + " установлена · перезапустите All in Windows";
                }
                catch (WebException)
                {
                    result.message = "GitHub недоступен · повторите позже";
                }
                catch (Exception)
                {
                    result.message = "Не удалось проверить или обновить";
                }
                finally
                {
                    if (temp != null)
                        try
                        {
                            File.Delete(temp);
                        }
                        catch (Exception) { }
                    updateResult = result;
                }
            }
        );
    }

    void UpdatePulse()
    {
        var status = updateResult;
        if (status != null)
        {
            updateResult = null;
            updateBusy = false;
            if (status.available != null)
                latest = status.available;
            updated = status.installed;
            updateStatus = status.message;
            if (panel != null && !panel.IsDisposed)
                panel.Invalidate();
        }
        if (!updated && !updateBusy && DateTime.UtcNow >= nextCheck)
            CheckReleases(false);
    }
}
