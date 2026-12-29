using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

partial class Island
{
    sealed class QualityReport
    {
        public readonly Dictionary<string, int> scores = new Dictionary<string, int>(
            StringComparer.OrdinalIgnoreCase
        );
        public string best,
            stamp;

        public static QualityReport Parse(string[] lines, string[] known)
        {
            var report = new QualityReport();
            var allowed = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
            var row = new Regex(
                @"^\s*(general.*?\.bat)\s*:\s*HTTP OK:\s*(\d{1,6}),\s*ERR:\s*(\d{1,6}),\s*UNSUP:\s*\d+,\s*Ping OK:\s*(\d{1,6}),\s*Fail:\s*(\d{1,6})\s*$",
                RegexOptions.IgnoreCase
            );
            foreach (string line in lines)
            {
                if (line.StartsWith("Best strategy: "))
                    report.best = line.Substring(15).Trim();
                var m = row.Match(line);
                if (!m.Success || !allowed.Contains(m.Groups[1].Value))
                    continue;
                int ok = int.Parse(m.Groups[2].Value),
                    total = ok + int.Parse(m.Groups[3].Value);
                if (total > 0)
                    report.scores[m.Groups[1].Value] = 100 * ok / total;
            }
            if (String.IsNullOrEmpty(report.best) || !report.scores.ContainsKey(report.best))
                report.best = null;
            return report;
        }

        public static QualityReport Latest(FlowOptions options, DateTime since)
        {
            if (options == null)
                return new QualityReport();
            try
            {
                var dir = new DirectoryInfo(Path.Combine(options.root, @"utils\test results"));
                if (dir.Exists)
                {
                    var reports = dir.GetFiles("test_results_*.txt");
                    Array.Sort(reports, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                    foreach (var f in reports)
                    {
                        if (f.LastWriteTimeUtc < since || f.Length > 4194304)
                            continue;
                        var r = Parse(File.ReadAllLines(f.FullName), options.strategies);
                        if (r.scores.Count == 0)
                            continue;
                        r.stamp = f.LastWriteTime.ToString("dd.MM HH:mm");
                        return r;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new QualityReport();
        }
    }

    // service.bat opens the test in a separate console. Use its external
    // filter command and run the same standard test with redirected input.
    static string QualityArgs(string root)
    {
        string dir = root.Replace("'", "''");
        return "-NoProfile -Command \"Set-Location -LiteralPath '"
            + dir
            + "' -ErrorAction Stop; "
            + "if(Get-Service -Name zapret -ErrorAction SilentlyContinue){exit 11}; "
            + "if(!(Test-Path -LiteralPath (Join-Path $env:SystemRoot 'System32\\curl.exe'))){exit 12}; "
            + "& '.\\service.bat' load_game_filter; "
            + "@('1','1','') | & (Join-Path $PSHOME 'powershell.exe') -NoProfile -ExecutionPolicy Bypass -File '.\\utils\\test zapret.ps1'; exit $LASTEXITCODE\"";
    }

    static string QualityError(int exit)
    {
        if (exit == 11)
            return "Установлена служба Zapret. Flowseal не допускает тест со службой.";
        if (exit == 12)
            return "Для теста Flowseal нужен curl.exe.";
        if (exit == 0)
            return "Тест завершён без отчёта HTTP. Проверьте версию Flowseal.";
        return "Ошибка теста Flowseal (" + exit + "). Проверьте доступ и версию скрипта.";
    }

    bool testingFlow;
    string testStatus = "";

    void RunQuality(FlowOptions options)
    {
#if !WINTOOL_TEST
        if (testingFlow || ZapBusy || options == null)
            return;
        var script = Path.Combine(options.root, @"utils\test zapret.ps1");
        if (!File.Exists(script))
        {
            testStatus = "Нет utils\\test zapret.ps1. Обновите Flowseal.";
            return;
        }
        try
        {
            string service = File.ReadAllText(Path.Combine(options.root, "service.bat"));
            if (
                !service.Contains("load_game_filter")
                || service.IndexOf("test zapret.ps1", StringComparison.OrdinalIgnoreCase) < 0
            )
            {
                testStatus = "Нужна версия Flowseal с тестом стратегий и игровым фильтром.";
                return;
            }
            foreach (string file in Directory.GetFiles(options.root, "*.bat"))
            {
                var name = Path.GetFileName(file);
                if (
                    !name.StartsWith("service", StringComparison.OrdinalIgnoreCase)
                    && Array.IndexOf(options.strategies, name) < 0
                )
                {
                    testStatus = "В папке есть посторонние BAT. Проверка отменена.";
                    return;
                }
            }
            if (
                MessageBox.Show(
                    panel,
                    "Запустить service.bat и штатный тест Flowseal от администратора?\n"
                        + script
                        + "\n\nБудут запущены все general*.bat из этой папки. Тест может быть неподписанным. Как в service.bat, проверка подписи отключается только для его процесса. Продолжайте только для доверенной сборки. Связь может прерваться на несколько минут. Тест временно остановит Zapret и восстановит прежний режим. Лучшая стратегия будет выбрана для следующего запуска.",
                    "All in Windows",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2
                ) != DialogResult.Yes
            )
                return;
            var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var args = QualityArgs(options.root);
            var start = DateTime.UtcNow;
            var proc = Process.Start(
                new ProcessStartInfo(shell, args)
                {
                    WorkingDirectory = options.root,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                }
            );
            testingFlow = true;
            testStatus = "Проверка всех BAT в фоне…";
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    var report = new QualityReport();
                    int code = -1;
                    try
                    {
                        using (proc)
                        {
                            proc.WaitForExit();
                            code = proc.ExitCode;
                        }
                        report = QualityReport.Latest(options, start);
                    }
                    catch (Exception) { }
                    try
                    {
                        BeginInvoke(
                            (Action)
                                delegate
                                {
                                    testingFlow = false;
                                    testStatus = QualityError(code);
                                    if (report.scores.Count > 0)
                                        testStatus =
                                            "Проверено BAT · "
                                            + report.scores.Count
                                            + " из "
                                            + options.strategies.Length;
                                    if (
                                        report.best != null
                                        && String.Equals(
                                            Path.GetDirectoryName(zap),
                                            options.root,
                                            StringComparison.OrdinalIgnoreCase
                                        )
                                    )
                                    {
                                        string path = Path.Combine(options.root, report.best);
                                        if (ValidFile(path, false))
                                        {
                                            zap = path;
                                            SaveExtras();
                                            testStatus =
                                                "Проверено "
                                                + report.scores.Count
                                                + " из "
                                                + options.strategies.Length
                                                + " · "
                                                + report.scores[report.best]
                                                + "% HTTP · "
                                                + report.best;
                                        }
                                    }
                                    var home = panel as Home;
                                    if (home != null && !home.IsDisposed)
                                        home.ReloadQuality();
                                }
                        );
                    }
                    catch (InvalidOperationException) { }
                }
            );
        }
        catch (Exception ex)
        {
            testStatus = ex.Message;
        }
#endif
    }

    sealed partial class Home
    {
        QualityReport quality = new QualityReport();

        public void ReloadQuality()
        {
            quality = QualityReport.Latest(flow, DateTime.MinValue);
            Invalidate();
        }

        void Strategy(Graphics g, int i, Rectangle r)
        {
            if (flow == null || i >= flow.strategies.Length)
                return;
            string name = flow.strategies[i];
            int score;
            bool ok = quality.scores.TryGetValue(name, out score);
            Color tone =
                !ok ? muted
                : score >= 80 ? C(0x61df96)
                : score >= 50 ? C(0xffc258)
                : C(0xff637c);
            Fill(g, new Rectangle(r.X, r.Y + r.Height / 2 - 5, 10, 10), 5, tone);
            Txt(g, name, new Rectangle(r.X + 16, r.Y, r.Width - 63, r.Height), 13, ok ? tone : white);
            Txt(g, ok ? score + "%" : "—", new Rectangle(r.Right - 48, r.Y, 48, r.Height), 13, tone, true, 2);
        }
    }
}
